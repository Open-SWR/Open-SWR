using OpenSWR.Data.Dat;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SpacePrediction = OpenSWR.Sim.Ai.OpenSWRController.SpacePrediction;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The space battle predictor of one OpenSWR controller: battle engine runs on a sandbox, cached per (system, day, forces) for the
/// controller's lifetime; the cache is cleared on the first prediction of a new day.
/// </summary>
internal sealed class SpacePredictor(OpenSWRController ai)
{
    readonly Dictionary<(uint System, int Day, int Forces), SpacePrediction> _spaceCache = [];
    int _cacheDay = -1;

    static int RunSeed(GameState game, int day, uint system, int forces, int run)
    {
        long h = (uint)game.Settings.Seed;
        foreach (long x in new long[] { day, system, (uint)forces, run })
        {
            h = (h * 1_000_003 + x) % 2147483645;
        }

        return (int)h + 1;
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
    /// Space prediction at <paramref name="s"/>: the own fleets given (real contents: Usable capital ships, their Usable fighters,
    /// their damage) plus the own Usable fighters directly in the system, against the enemy fleets given (view contents: capital
    /// ships, their fighters) plus the enemy fighters the view shows directly in the system.
    /// </summary>
    internal SpacePrediction PredictSpace(GameState game, Known k, StarSystem s, IEnumerable<Fleet> own, IEnumerable<GameObject> enemy)
    {
        ClearCaches(game.Day);
        var ownList = own.Distinct().OrderBy(f => f.Key).ToList();
        var enemyList = enemy.Distinct().OrderBy(f => f.Key).ToList();
        // a fixed hash (HashCode.Combine is seeded per process: predictions would differ between runs)
        int forces = unchecked(ownList.Aggregate(17, (h, f) => h * 31 + (int)f.Ref) * 1_000_003 + enemyList.Aggregate(19, (h, f) => h * 31 + (int)f.Ref));
        if (_spaceCache.TryGetValue((s.Ref, game.Day, forces), out SpacePrediction hit))
        {
            return hit;
        }

        var sandbox = new StarSystem(s.Definition, s.Sector);
        uint id = 8323072;
        var values = new Dictionary<GameObject, (bool Own, int Value, int Size)>();
        GameObject Copy(GameObject real, Owner owner, GameObject into, bool damage)
        {
            GameObject o = Family.Of(real.Type) is >= Families.Fleet and < Families.Troop ? new Fleet(real.Type, owner, ++id) : new GameObject(real.Type, owner, ++id);
            if (damage)
            {
                (o.HullDamage, o.SquadSizeDamage, o.CriticalHits) = (real.HullDamage, real.SquadSizeDamage, real.CriticalHits);
            }
            into.Add(o);
            bool fighter = Family.Of(real.Type) is >= Families.Fighter and < Families.Headquarters;
            if (fighter || Family.IsCapitalShip(real.Type))
            {
                values[o] = (owner == ai.Side, k.Value(real.Type), fighter ? 0 : (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == real.Type)?.Hull ?? 0));
            }

            return o;
        }
        foreach (Fleet? f in ownList)
        {
            GameObject fleet = Copy(f, ai.Side, sandbox, false);
            foreach (GameObject? ship in f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable && Family.Of(x.Type) < Families.DeathStar))
            {
                GameObject copy = Copy(ship, ai.Side, fleet, true);
                foreach (GameObject? fighter in ship.Contents.Where(y => Family.Of(y.Type) is >= Families.Fighter and < Families.Headquarters && y.Usable))
                {
                    Copy(fighter, ai.Side, copy, true);
                }
            }
        }
        foreach (GameObject? fighter in s.Contents.Where(y => Family.Of(y.Type) is >= Families.Fighter and < Families.Headquarters && y.Usable && y.Owner == ai.Side))
        {
            Copy(fighter, ai.Side, sandbox, true);
        }

        foreach (GameObject? f in enemyList)
        {
            GameObject fleet = Copy(f, ai.Enemy, sandbox, false);
            foreach (ViewObject ship in k.Contents(f).Where(v => Family.IsCapitalShip(v.Object.Type) && Family.Of(v.Object.Type) < Families.DeathStar))
            {
                GameObject copy = Copy(ship.Object, ai.Enemy, fleet, false);
                foreach (ViewObject fighter in k.Contents(ship.Object).Where(v => v.In(Families.Fighter, Families.Headquarters)))
                {
                    Copy(fighter.Object, ai.Enemy, copy, false);
                }
            }
        }
        foreach (ViewObject fighter in k.Contents(s).Where(v => v.Owner == ai.Enemy && v.In(Families.Fighter, Families.Headquarters)))
        {
            Copy(fighter.Object, ai.Enemy, sandbox, false);
        }

        double wins = 0, ownLost = 0, enemyLost = 0;
        bool anyOwn = values.Values.Any(v => v.Own), anyEnemy = values.Values.Any(v => !v.Own);
        if (!anyEnemy)
        {
            (wins, ownLost, enemyLost) = (OpenSWRController.PredictRuns, 0, 0);
        }
        else if (!anyOwn)
        {
            (wins, ownLost, enemyLost) = (0, 0, 0);
        }
        else
        {
            for (int run = 0; run < OpenSWRController.PredictRuns; run++)
            {
                BattleResult r = BattleEngine.Predict(game, sandbox, RunSeed(game, game.Day, s.Ref, forces, run));
                // S[1]: side 2 (Empire) has no active unit; S[3]: side 1 (Alliance) has none
                bool won = ai.Side == Owner.Alliance ? r.S[1] != 0 : r.S[3] != 0;
                if (won)
                {
                    wins++;
                }

                foreach ((GameObject? o, (bool isOwn, int value, int size)) in values)
                {
                    double lost = r.Ships.TryGetValue(o, out ShipResult sr) ? (size <= 0 ? (sr.Hull <= 0 ? 1 : 0) : Math.Clamp(1 - (double)sr.Hull / size, 0, 1))
                        : r.Fighters.TryGetValue(o, out FighterResult fr) ? (fr.Left <= 0 ? 1 : 0) : 0;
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

        var p = new SpacePrediction(wins / OpenSWRController.PredictRuns, ownLost / OpenSWRController.PredictRuns, enemyLost / OpenSWRController.PredictRuns);
        _spaceCache[(s.Ref, game.Day, forces)] = p;
        return p;
    }
}
