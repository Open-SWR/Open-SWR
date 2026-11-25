using OpenSWR.Data.Dat;
using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Own system value, threat and priority.
/// Inferred: openswr's starting weights, to be tuned with aimatch.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The home sector of a side (forwards to <see cref="Ai.SystemValues.HomeSector"/>).</summary>
    public static Sector? HomeSector(GameState game, Owner side) => Ai.SystemValues.HomeSector(game, side);

    /// <summary>The value of an own system (forwards to <see cref="Ai.SystemValues.SystemValue"/>).</summary>
    public static int SystemValue(GameState game, Owner side, StarSystem s, Sector? home, Func<StarSystem, (Owner Owner, bool Populated)> see) =>
        Ai.SystemValues.SystemValue(game, side, s, home, see);

    /// <summary>The value of an own system as the side knows it (forwards to <see cref="Ai.SystemValues.Value"/>).</summary>
    internal int Value(GameState game, StarSystem s, Sector? home) => SystemValues.Value(game, s, home);

    // ---- defence by value ----

    /// <summary>Own system values of the current decision, by system ref (the values service's map).</summary>
    Dictionary<uint, int> _values => SystemValues.Values;

    /// <summary>The values of the decision before (the values service's map).</summary>
    Dictionary<uint, int> _previousValues => SystemValues.PreviousValues;

    /// <summary>Refreshes the own system values at the start of a decision (forwards to <see cref="Ai.SystemValues.RefreshValues"/>).</summary>
    internal void RefreshValues(GameState game) => SystemValues.RefreshValues(game);

    /// <summary>A high-value own system (forwards to <see cref="Ai.SystemValues.HighValue"/>).</summary>
    internal bool HighValue(StarSystem s) => SystemValues.HighValue(s);

    /// <summary>Threat of an own system (forwards to <see cref="Ai.SystemValues.Threat"/>).</summary>
    internal double Threat(GameState game, Known k, StarSystem s, List<StarSystem> enemyPlaces) => SystemValues.Threat(game, k, s, enemyPlaces);

    /// <summary>The places of known enemy troops and fleets: systems the views show an enemy system or an enemy fleet at.</summary>
    internal List<StarSystem> EnemyPlaces(GameState game, Known k) =>
        [.. game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy || k.Fleets(s, Enemy).Count > 0)];

    /// <summary>
    /// Defence by value: every high-value own system with threat &gt; 0 gets a target garrison of ceil(threat x 1.2 + 1), in priority
    /// order (value x (1 + threat)); the side's troops cover them in that order after the uprising garrisons of rule 1 (a system they
    /// cannot cover is skipped, the next one tried). Returns all targets and the covered ones (both in priority order).
    /// </summary>
    internal (Dictionary<StarSystem, int> Targets, Dictionary<StarSystem, int> Covered) Defence(GameState game, Known k)
    {
        var places = EnemyPlaces(game, k);
        var targets = new Dictionary<StarSystem, int>();
        // a held system first, with at least the incoming troop capacity + 1; an evacuated one gets no target
        foreach (var x in Incomings.Values.Where(x => x.Hold && x.System.Populated).OrderByDescending(x => _values.GetValueOrDefault(x.System.Ref)).ThenBy(x => x.System.Key))
            targets[x.System] = x.Troops + 1;
        // threat garrisons only while the cheapest buildable troop costs at most LeanTroopMaintenance (dear troops do
        // more as attack troops than as garrisons)
        bool lean = CheapestTroopMaintenance(game) > LeanTroopMaintenance;
        foreach (var (s, threat) in Own(game).Where(s => !lean && s.Populated && HighValue(s) && !Incomings.ContainsKey(s))
                     .Select(s => (s, threat: Threat(game, k, s, places)))
                     .Where(x => x.threat > 0)
                     .OrderByDescending(x => _values.GetValueOrDefault(x.s.Ref) * (1 + x.threat)).ThenBy(x => x.s.Key))
        {
            int target = threat > 0 ? (int)Math.Ceiling(threat * 1.2 + 1) : 0;
            targets[s] = target;
        }
        int available = OwnTroops(game) - Own(game).Where(AtRisk).Sum(Garrison);
        var covered = new Dictionary<StarSystem, int>();
        foreach (var (s, target) in targets)
            if (available >= target)
            {
                covered[s] = target;
                available -= target;
            }
        return (targets, covered);
    }

    /// <summary>Threat garrisons are kept only with troops of at most this maintenance.</summary>
    public const int LeanTroopMaintenance = 1;

    /// <summary>The maintenance of the side's cheapest buildable troop (int.MaxValue when none is buildable).</summary>
    internal int CheapestTroopMaintenance(GameState game) =>
        Research.Buildable(game, Side, Families.TrainingFacility).Where(r => Family.IsTroop(r.Common.Ref)).Select(r => game.MaintenanceCost(r.Common.Ref)).DefaultIfEmpty(int.MaxValue).Min();

    /// <summary>
    /// The systems that want a shield or battery: of the top 3 own systems by priority with
    /// threat &gt; 0, each without an own shield (family 36) gets one, else each without an own battery (family 35) one, when the
    /// construction yards can build it. In priority order.
    /// </summary>
    internal List<(StarSystem? Site, Data.Dat.SdRecord? Product)> DefenceSites(GameState game, Known k)
    {
        var places = EnemyPlaces(game, k);
        var buildable = Research.Buildable(game, Side, Families.ConstructionYard);
        var result = new List<(StarSystem?, Data.Dat.SdRecord?)>();
        foreach (var (s, _) in Own(game).Select(s => (s, threat: Threat(game, k, s, places))).Where(x => x.threat > 0)
                     .OrderByDescending(x => _values.GetValueOrDefault(x.s.Ref) * (1 + x.threat)).ThenBy(x => x.s.Key).Take(3))
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                if (s.Contents.Any(x => x.Owner == Side && x.Existing && Family.Of(x.Type) == family)) continue;
                if (buildable.FirstOrDefault(r => Family.Of(r.Common.Ref) == family) is { } product && s.Energy > s.UsedEnergy) result.Add((s, product));
                break;
            }
        return result;
    }
}
