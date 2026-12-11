using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SpacePrediction = OpenSWR.Sim.Ai.OpenSWRController.SpacePrediction;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The space battle predictor of one OpenSWR controller: battle engine runs on a sandbox, cached per (system, day, tick,
/// forces) for the controller's lifetime (the tick: damage taken earlier the same day changes the forces); the cache is
/// cleared on the first prediction of a new day and never saved.
/// </summary>
internal sealed class SpacePredictor(OpenSWRController ai)
{
    /// <summary>Runs per prediction.</summary>
    public const int PredictRuns = 5;

    /// <summary>
    /// The sandbox copies' ids count up from here: a fixed start gives the copies the same ids, and so the battle the
    /// same order, on every run. The copies never enter the game.
    /// </summary>
    const uint SandboxFirstId = 8323072;

    readonly Dictionary<(uint System, int Day, int Tick, int Forces), SpacePrediction> _spaceCache = [];
    int _cacheDay = -1;

    static int RunSeed(GameState game, int day, uint system, int forces, int run)
    {
        long hash = (uint)game.Settings.Seed;
        foreach (long part in new long[] { day, system, (uint)forces, run })
        {
            hash = (hash * 1_000_003 + part) % 2147483645;
        }

        return (int)hash + 1;
    }

    void ClearCaches(int day)
    {
        if (day == _cacheDay)
        {
            return;
        }

        _cacheDay = day;
        _spaceCache.Clear();
    }

    /// <summary>
    /// Space prediction at <paramref name="system"/>: the own fleets given (real contents: Usable capital ships, their
    /// Usable fighters, their damage) plus the own Usable fighters directly in the system, against the enemy fleets
    /// given (view contents: capital ships, their fighters) plus the enemy fighters the view shows directly in the
    /// system.
    /// </summary>
    internal SpacePrediction PredictSpace(
        GameState game, Known known, StarSystem system, IEnumerable<Fleet> own, IEnumerable<GameObject> enemy)
    {
        ClearCaches(game.Day);
        var ownList = own.Distinct().OrderBy(f => f.Key).ToList();
        var enemyList = enemy.Distinct().OrderBy(f => f.Key).ToList();
        // A fixed hash (HashCode.Combine is seeded per process: predictions would differ between runs).
        int forces = unchecked(ownList.Aggregate(17, (h, f) => h * 31 + (int)f.Ref) * 1_000_003
            + enemyList.Aggregate(19, (h, f) => h * 31 + (int)f.Ref));
        if (_spaceCache.TryGetValue((system.Ref, game.Day, game.Clock.Tick, forces), out SpacePrediction hit))
        {
            return hit;
        }

        (StarSystem sandbox, Dictionary<GameObject, (bool Own, int Value, int Size)> values) =
            BuildSandbox(game, known, system, ownList, enemyList);
        SpacePrediction prediction = RunPredictions(game, system, forces, sandbox, values);
        _spaceCache[(system.Ref, game.Day, game.Clock.Tick, forces)] = prediction;
        return prediction;
    }

    /// <summary>
    /// The sandbox system of a prediction: copies of the own fleets (real contents, with damage) and own fighters in the
    /// system, and of the enemy fleets and fighters as the view shows them; with each copied ship and fighter's side,
    /// value and hull (0 for a fighter).
    /// </summary>
    (StarSystem Sandbox, Dictionary<GameObject, (bool Own, int Value, int Size)> Values) BuildSandbox(
        GameState game, Known known, StarSystem system, List<Fleet> ownList, List<GameObject> enemyList)
    {
        var sandbox = new StarSystem(system.Definition, system.Sector);
        uint id = SandboxFirstId;
        var values = new Dictionary<GameObject, (bool Own, int Value, int Size)>();
        GameObject Copy(GameObject real, Owner owner, GameObject into, bool damage)
        {
            GameObject clone = Family.Of(real.Type) is >= Families.Fleet and < Families.Troop
                ? new Fleet(real.Type, owner, ++id)
                : new GameObject(real.Type, owner, ++id);
            if (damage)
            {
                (clone.HullDamage, clone.SquadSizeDamage, clone.CriticalHits) =
                    (real.HullDamage, real.SquadSizeDamage, real.CriticalHits);
            }
            into.Add(clone);
            bool fighter = Family.IsFighter(real.Type);
            if (fighter || Family.IsCapitalShip(real.Type))
            {
                values[clone] = (
                    owner == ai.Side,
                    known.Value(real.Type),
                    fighter
                        ? 0
                        : (int)(game.Definitions.CapitalShip(real.Type)?.Hull ?? 0));
            }

            return clone;
        }
        foreach (Fleet? fleet in ownList)
        {
            GameObject fleetCopy = Copy(fleet, ai.Side, sandbox, false);
            foreach (GameObject? ship in fleet.Contents
                .Where(x => Family.IsCapitalShip(x.Type) && x.Usable && Family.Of(x.Type) < Families.DeathStar))
            {
                GameObject shipCopy = Copy(ship, ai.Side, fleetCopy, true);
                foreach (GameObject? fighter in ship.Contents
                    .Where(y => Family.IsFighter(y.Type) && y.Usable))
                {
                    Copy(fighter, ai.Side, shipCopy, true);
                }
            }
        }
        foreach (GameObject? fighter in system.Contents.Where(y =>
            Family.IsFighter(y.Type) && y.Usable && y.Owner == ai.Side))
        {
            Copy(fighter, ai.Side, sandbox, true);
        }

        foreach (GameObject? enemyFleet in enemyList)
        {
            GameObject fleetCopy = Copy(enemyFleet, ai.Enemy, sandbox, false);
            foreach (ViewObject ship in known.Contents(enemyFleet)
                .Where(v => Family.IsCapitalShip(v.Object.Type) && Family.Of(v.Object.Type) < Families.DeathStar))
            {
                GameObject shipCopy = Copy(ship.Object, ai.Enemy, fleetCopy, false);
                foreach (ViewObject fighter in known.Contents(ship.Object)
                    .Where(v => Family.IsFighter(v.Object.Type)))
                {
                    Copy(fighter.Object, ai.Enemy, shipCopy, false);
                }
            }
        }
        foreach (ViewObject fighter in known.Contents(system)
            .Where(v => v.Owner == ai.Enemy && Family.IsFighter(v.Object.Type)))
        {
            Copy(fighter.Object, ai.Enemy, sandbox, false);
        }

        return (sandbox, values);
    }

    /// <summary>
    /// The engine's <see cref="PredictRuns"/> runs over the sandbox: the win share and the mean value lost per side
    /// (a ship by its hull lost, a fighter squadron when wiped out).
    /// </summary>
    SpacePrediction RunPredictions(
        GameState game,
        StarSystem system,
        int forces,
        StarSystem sandbox,
        Dictionary<GameObject, (bool Own, int Value, int Size)> values)
    {
        double wins = 0;
        double ownLost = 0;
        double enemyLost = 0;
        bool anyOwn = values.Values.Any(v => v.Own);
        bool anyEnemy = values.Values.Any(v => !v.Own);
        if (!anyEnemy)
        {
            (wins, ownLost, enemyLost) = (PredictRuns, 0, 0);
        }
        else if (!anyOwn)
        {
            (wins, ownLost, enemyLost) = (0, 0, 0);
        }
        else
        {
            for (int run = 0; run < PredictRuns; run++)
            {
                BattleResult result =
                    BattleEngine.Predict(game, sandbox, RunSeed(game, game.Day, system.Ref, forces, run));
                bool won = ai.Side == Owner.Alliance ? result.AllianceWon : result.EmpireWon;
                if (won)
                {
                    wins++;
                }

                foreach ((GameObject? unit, (bool isOwn, int value, int size)) in values)
                {
                    double lost = result.Ships.TryGetValue(unit, out ShipResult shipResult)
                        ? (size <= 0
                            ? (shipResult.Hull <= 0 ? 1 : 0)
                            : Math.Clamp(1 - (double)shipResult.Hull / size, 0, 1))
                        : result.Fighters.TryGetValue(unit, out FighterResult fighterResult)
                            ? (fighterResult.Left <= 0 ? 1 : 0)
                            : 0;
                    if (isOwn)
                    {
                        ownLost += lost * value;
                    }
                    else
                    {
                        enemyLost += lost * value;
                    }
                }
            }
        }

        return new SpacePrediction(
            wins / PredictRuns,
            ownLost / PredictRuns,
            enemyLost / PredictRuns);
    }
}
