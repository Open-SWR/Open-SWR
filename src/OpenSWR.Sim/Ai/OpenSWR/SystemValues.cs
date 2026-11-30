using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Own system value, threat and priority of one OpenSWR controller: the values of the current decision and of the one
/// before, and the high-value systems, refreshed at the start of each decision.
/// Inferred: openswr's starting weights, to be tuned with aimatch.
/// </summary>
internal sealed class SystemValues(OpenSWRController ai)
{
    /// <summary>
    /// Own system values of the current decision, by system ref, and the high-value systems (the top third by value).
    /// </summary>
    readonly Dictionary<uint, int> _values = [];
    readonly HashSet<uint> _high = [];

    /// <summary>
    /// The values of the decision before (a system lost since then is no longer own when the values refresh).
    /// </summary>
    readonly Dictionary<uint, int> _previousValues = [];

    /// <summary>Own system values of the current decision, by system ref.</summary>
    internal Dictionary<uint, int> Values => _values;

    /// <summary>The values of the decision before, by system ref.</summary>
    internal Dictionary<uint, int> PreviousValues => _previousValues;

    /// <summary>
    /// The home sector of a side: the Empire's is Coruscant's sector, the Alliance's its HQ system's (else its first
    /// own system's).
    /// </summary>
    public static Sector? HomeSector(GameState game, Owner side) =>
        side == Owner.Empire ? game.Known.Coruscant?.Sector
        : game.HeadquartersSystem is { Owner: var o } hq && o == side ? hq.Sector
        : game.Systems.Where(s => s.Owner == side && !s.Destroyed).OrderBy(s => s.Key).FirstOrDefault()?.Sector;

    /// <summary>
    /// The value of an own system: HQ (Alliance: a system holding an own headquarters facility) or Coruscant (Empire)
    /// 100; each own shipyard, training facility, construction yard 20; each Mine and Refinery 5; each defence facility
    /// (families 34 to 39) 5; each free energy or raw-material slot 1, at most 10 in all; in the home sector + 10; + 10
    /// when losing it costs the side its majority of the populated systems in its sector. <paramref name="see"/> gives
    /// the side's knowledge of another system (owner, populated): the side's views for the AI, the real state for an
    /// observer.
    /// </summary>
    public static int SystemValue(
        GameState game,
        Owner side,
        StarSystem system,
        Sector? home,
        Func<StarSystem, (Owner Owner, bool Populated)> see)
    {
        int value = 0;
        var mine = system.Contents.Where(x => x.Owner == side && x.Existing).ToList();
        bool hq = side == Owner.Empire
            ? system.Type == Refs.Coruscant
            : mine.Any(x => Family.Of(x.Type) is Families.Headquarters or Families.SecondHeadquarters);
        if (hq)
        {
            value += 100;
        }

        foreach (GameObject? unit in mine)
        {
            value += Family.Of(unit.Type) switch
            {
                Families.Shipyard or Families.TrainingFacility or Families.ConstructionYard => 20,
                Families.Mine or Families.Refinery => 5,
                >= Families.IonCannon and < Families.Shipyard => 5,
                _ => 0,
            };
        }

        // Free slots: 1 each, at most 10.
        value += Math.Min(
            10,
            Math.Max(0, system.Energy - system.UsedEnergy) + Math.Max(0, system.RawMaterials - system.UsedRaw));
        if (system.Sector == home)
        {
            value += 10;
        }

        // The populated systems of the sector and the side's share of them.
        int populated = 0;
        int owned = 0;
        foreach (StarSystem x in game.Systems)
        {
            if (x.Sector != system.Sector)
            {
                continue;
            }

            (Owner owner, bool isPopulated) = x == system ? (side, system.Populated) : see(x);
            if (isPopulated)
            {
                populated++;
                if (owner == side)
                {
                    owned++;
                }
            }
        }

        if (system.Populated && 2 * owned > populated && 2 * (owned - 1) <= populated)
        {
            value += 10;
        }

        return value;
    }

    /// <summary>
    /// The value of an own system as the side knows it (its views for the other systems of the sector).
    /// </summary>
    internal int Value(GameState game, StarSystem system, Sector? home) =>
        SystemValue(
            game,
            ai.Side,
            system,
            home,
            x => Knowledge.See(game, x, ai.Side) is var v ? (v.Owner, v.Populated) : default);

    /// <summary>
    /// The values and the top third of the own systems by value (ties: the lower Key), at the start of each decision.
    /// </summary>
    internal void RefreshValues(GameState game)
    {
        Sector? home = HomeSector(game, ai.Side);
        _previousValues.Clear();
        foreach ((uint systemRef, int value) in _values)
        {
            _previousValues[systemRef] = value;
        }

        _values.Clear();
        _high.Clear();
        List<StarSystem> own = ai.Queries.Own(game);
        foreach (StarSystem system in own)
        {
            _values[system.Ref] = Value(game, system, home);
        }

        foreach (StarSystem? system in own.OrderByDescending(s => _values[s.Ref]).ThenBy(s => s.Key)
            .Take((own.Count + 2) / 3))
        {
            _high.Add(system.Ref);
        }
    }

    /// <summary>A high-value own system: in the top third by value.</summary>
    internal bool HighValue(StarSystem system) => _high.Contains(system.Ref);

    /// <summary>
    /// Threat of an own system: over the known enemy systems within <see cref="OpenSWRController.ReachDays"/> (speed
    /// 100), the known enemy troops there and the troop capacity of the known enemy fleets there, each weighted by
    /// nearness 1 - travel days / ReachDays; a fleet with known troops aboard counts in full.
    /// </summary>
    internal double Threat(GameState game, Known known, StarSystem system, List<StarSystem> enemyPlaces)
    {
        double threat = 0;
        foreach (StarSystem place in enemyPlaces)
        {
            int days = Orders.TravelDays(game, place, system, 100);
            if (days > OpenSWRController.ReachDays)
            {
                continue;
            }

            double near = 1 - (double)days / OpenSWRController.ReachDays;
            threat += ai.Queries.EnemyTroops(known, place) * near;
            foreach (GameObject fleet in known.Fleets(place, ai.Enemy))
            {
                int capacity = 0;
                bool aboard = false;
                foreach (ViewObject v in known.Contents(fleet))
                {
                    if (!Family.IsCapitalShip(v.Object.Type))
                    {
                        continue;
                    }

                    capacity += (int)(game.Definitions.CapitalShips
                        .FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0);
                    aboard = aboard || known.Contents(v.Object).Any(x => x.In(Families.Troop, Families.CapitalShip));
                }

                threat += capacity * (aboard ? 1 : near);
            }
        }
        return threat;
    }
}
