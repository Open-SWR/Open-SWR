using OpenSWR.Data.Dat;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Own system value, threat and priority of one OpenSWR controller: the values of the current decision and of the one before,
/// and the high-value systems, refreshed at the start of each decision.
/// Inferred: openswr's starting weights, to be tuned with aimatch.
/// </summary>
internal sealed class SystemValues(OpenSWRController ai)
{
    /// <summary>Own system values of the current decision, by system ref, and the high-value systems (the top third by value).</summary>
    readonly Dictionary<uint, int> _values = [];
    readonly HashSet<uint> _high = [];

    /// <summary>The values of the decision before (a system lost since then is no longer own when the values refresh).</summary>
    readonly Dictionary<uint, int> _previousValues = [];

    /// <summary>Own system values of the current decision, by system ref.</summary>
    internal Dictionary<uint, int> Values => _values;

    /// <summary>The values of the decision before, by system ref.</summary>
    internal Dictionary<uint, int> PreviousValues => _previousValues;

    /// <summary>The home sector of a side: the Empire's is Coruscant's sector, the Alliance's its HQ system's (else its first own system's).</summary>
    public static Sector? HomeSector(GameState game, Owner side) =>
        side == Owner.Empire ? game.Known.Coruscant?.Sector
        : game.HeadquartersSystem is { Owner: var o } hq && o == side ? hq.Sector
        : game.Systems.Where(s => s.Owner == side && !s.Destroyed).OrderBy(s => s.Key).FirstOrDefault()?.Sector;

    /// <summary>
    /// The value of an own system: HQ (Alliance: a system holding an own headquarters
    /// facility) or Coruscant (Empire) 100; each own shipyard, training facility, construction yard 20; each Mine and Refinery 5; each
    /// defence facility (families 34 to 39) 5; each free energy or raw-material slot 1, at most 10 in all; in the home sector + 10; + 10 when losing it
    /// costs the side its majority of the populated systems in its sector. <paramref name="see"/> gives the side's knowledge of another
    /// system (owner, populated): the side's views for the AI, the real state for an observer.
    /// </summary>
    public static int SystemValue(GameState game, Owner side, StarSystem s, Sector? home, Func<StarSystem, (Owner Owner, bool Populated)> see)
    {
        int v = 0;
        var mine = s.Contents.Where(x => x.Owner == side && x.Existing).ToList();
        bool hq = side == Owner.Empire ? s.Type == Refs.Coruscant : mine.Any(x => Family.Of(x.Type) is Families.Headquarters or Families.SecondHeadquarters);
        if (hq)
        {
            v += 100;
        }

        foreach (GameObject? x in mine)
        {
            v += Family.Of(x.Type) switch { Families.Shipyard or Families.TrainingFacility or Families.ConstructionYard => 20, Families.Mine or Families.Refinery => 5, >= Families.IonCannon and < Families.Shipyard => 5, _ => 0 };
        }

        v += Math.Min(10, Math.Max(0, s.Energy - s.UsedEnergy) + Math.Max(0, s.RawMaterials - s.UsedRaw)); // free slots: 1 each, at most 10
        if (s.Sector == home)
        {
            v += 10;
        }

        var sector = game.Systems.Where(x => x.Sector == s.Sector).Select(x => x == s ? (Owner: side, s.Populated) : see(x)).Where(x => x.Populated).ToList();
        int owned = sector.Count(x => x.Owner == side);
        if (s.Populated && 2 * owned > sector.Count && 2 * (owned - 1) <= sector.Count)
        {
            v += 10;
        }

        return v;
    }

    /// <summary>The value of an own system as the side knows it (its views for the other systems of the sector).</summary>
    internal int Value(GameState game, StarSystem s, Sector? home) =>
        SystemValue(game, ai.Side, s, home, x => Knowledge.See(game, x, ai.Side) is var v ? (v.Owner, v.Populated) : default);

    /// <summary>The values and the top third of the own systems by value (ties: the lower Key), at the start of each decision.</summary>
    internal void RefreshValues(GameState game)
    {
        Sector? home = HomeSector(game, ai.Side);
        _previousValues.Clear();
        foreach ((uint r, int v) in _values)
        {
            _previousValues[r] = v;
        }

        _values.Clear();
        _high.Clear();
        List<StarSystem> own = ai.Queries.Own(game);
        foreach (StarSystem s in own)
        {
            _values[s.Ref] = Value(game, s, home);
        }

        foreach (StarSystem? s in own.OrderByDescending(s => _values[s.Ref]).ThenBy(s => s.Key).Take((own.Count + 2) / 3))
        {
            _high.Add(s.Ref);
        }
    }

    /// <summary>A high-value own system: in the top third by value.</summary>
    internal bool HighValue(StarSystem s) => _high.Contains(s.Ref);

    /// <summary>
    /// Threat of an own system: over the known enemy systems within <see cref="ReachDays"/> (speed 100), the
    /// known enemy troops there and the troop capacity of the known enemy fleets there, each weighted by nearness 1 - travel days /
    /// ReachDays; a fleet with known troops aboard counts in full.
    /// </summary>
    internal double Threat(GameState game, Known k, StarSystem s, List<StarSystem> enemyPlaces)
    {
        double threat = 0;
        foreach (StarSystem e in enemyPlaces)
        {
            int days = Orders.TravelDays(game, e, s, 100);
            if (days > OpenSWRController.ReachDays)
            {
                continue;
            }

            double near = 1 - (double)days / OpenSWRController.ReachDays;
            threat += ai.Queries.EnemyTroops(k, e) * near;
            foreach (GameObject f in k.Fleets(e, ai.Enemy))
            {
                var ships = k.Contents(f).Where(v => Family.IsCapitalShip(v.Object.Type)).ToList();
                int capacity = ships.Sum(v => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0));
                bool aboard = ships.Any(v => k.Contents(v.Object).Any(x => x.In(Families.Troop, Families.CapitalShip)));
                threat += capacity * (aboard ? 1 : near);
            }
        }
        return threat;
    }
}
