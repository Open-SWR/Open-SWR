using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 2: hold or evacuate the own systems with an incoming force, then the defence; hands the threatened systems to
/// the attack and the carriers. Also keeps the watch starts of the espionage on the own high-value border systems (the
/// mission step sends the watches).
/// </summary>
internal sealed partial class DefenceStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>Days between two watches of one system.</summary>
    public const int WatchDays = 15;

    /// <summary>Systems watched: the top this many high-value border systems by priority.</summary>
    public const int WatchTop = 5;

    /// <summary>Hold when the defence reaches this many times the incoming force.</summary>
    public const double HoldFactor = 1.2;

    /// <summary>Per system ref, the decision day of its last watch start (saved as "watched").</summary>
    readonly SortedDictionary<uint, int> _watched = [];

    /// <inheritdoc/>
    public string Part => "defence";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "defence";
        }

        context.Used.Current = "defence";
        HoldOrEvacuate(context.Game, context.K, context.Used);
        context.Threatened = Defence(context.Game, context.K, context.Used);
        CounterIntel(context.Game, context.K, context.Used);
        // Measurement (aimatch only; no effect on play).
        ai.Sightings.WatchThreats(context.Game, context.K);
        if (ai.On(V7.DefenceGeneral))
        {
            PostDefenceGenerals(context.Game, ai.Sightings.Threats(context.Game, context.K), context.Used);
        }

        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "other";
        }
    }

    /// <summary>Forgets the watch starts older than <see cref="WatchDays"/>.</summary>
    internal void PruneWatched(GameState game)
    {
        foreach (uint key in _watched.Where(e => game.Day - e.Value >= WatchDays).Select(e => e.Key).ToList())
        {
            _watched.Remove(key);
        }
    }

    /// <summary>
    /// Hold or evacuate (after rule 1, before rule 2). Hold: the idle own fleets that arrive in time go there, nearest
    /// first, until the own known strength there reaches <see cref="HoldFactor"/> x the force (rule 2 and the garrison
    /// targets take the system first). Evacuate: the idle own fleets there, the free characters there and the troops
    /// beyond 1 leave for the nearest own system without an incoming force or known enemy fleets.
    /// </summary>
    internal void HoldOrEvacuate(GameState game, Known known, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        foreach (Incoming? incoming in Incomings.Values
            .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref)).ThenBy(x => x.System.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            StarSystem system = incoming.System;
            if (incoming.Hold)
            {
                int mine = ai.Queries.Fleets(game).Where(f => f.Container == system)
                    .Sum(f => known.Strength(f, ai.Side));
                foreach (Fleet? fleet in ai.Queries.Fleets(game)
                    .Where(f => f.Container is StarSystem at && at != system && !Incomings.ContainsKey(at)
                        && ai.Queries.Idle(game, f, used)
                        && Orders.TravelDays(game, at, system, Orders.Speed(game, f)) < incoming.Days)
                    .OrderBy(f => Orders.TravelDays(game, (StarSystem)f.Container!, system, Orders.Speed(game, f)))
                    .ThenBy(f => f.Key).ToList())
                {
                    if (known.Strength(system, ai.Side) + mine >= HoldFactor * incoming.Force || !ai.Desk.Room)
                    {
                        break;
                    }

                    if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, system), used))
                    {
                        mine += known.Strength(fleet, ai.Side);
                    }
                }
                foreach (Fleet? fleet in ai.Queries.Fleets(game).Where(f => f.Container == system))
                {
                    // The holders stay.
                    used.Claim(fleet);
                }

                continue;
            }
            // Measurement only: the own usable troops at the evacuate decision.
            int guards = ai.Recorder?.Evacuations is null
                ? 0
                : system.Contents.Count(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable && !t.Enroute);
            StarSystem? safe = own
                .Where(o => o != system && !Incomings.ContainsKey(o) && known.Fleets(o, ai.Enemy).Count == 0)
                .OrderBy(o => Orders.Distance(o, system)).ThenBy(o => o.Key).FirstOrDefault();
            if (safe is null)
            {
                ai.Recorder?.Evacuations?.Add((game.Day, system.Ref, ai.Side, guards, 0));
                continue;
            }

            foreach (Fleet? fleet in ai.Queries.Fleets(game)
                .Where(f => f.Container == system && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, safe), used))
                {
                    break;
                }
            }

            foreach (Character? character in system.Contents.OfType<Character>()
                .Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, character, safe), used))
                {
                    break;
                }
            }

            var troops = system.Contents
                .Where(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable && !t.Enroute && !used.Contains(t))
                .OrderBy(t => t.Key).Skip(1).ToList();
            int moved = 0;
            foreach (GameObject? troop in troops)
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, safe), used))
                {
                    break;
                }

                moved++;
            }

            ai.Recorder?.Evacuations?.Add((game.Day, system.Ref, ai.Side, guards, moved));
        }
    }

    /// <summary>
    /// The watch targets: own high-value border systems, top <see cref="WatchTop"/> by priority, not watched within
    /// <see cref="WatchDays"/>.
    /// </summary>
    internal List<StarSystem> WatchTargets(GameState game, Known known)
    {
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .ToList();
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        IEnumerable<StarSystem> border = ai.Queries.Own(game)
            .Where(s => ai.SystemValues.HighValue(s)
                && enemies.Any(e => Orders.TravelDays(game, s, e, 100) <= ReachDays))
            .Select(s => (s, p: ai.SystemValues.Values.GetValueOrDefault(s.Ref)
                * (1 + ai.SystemValues.Threat(game, known, s, places))))
            .OrderByDescending(x => x.p).ThenBy(x => x.s.Key).Take(WatchTop).Select(x => x.s);
        // Counter-intelligence: the systems with the headquarters or the key characters are watched first, so enemy
        // agents there are seen.
        IEnumerable<StarSystem> watch = ai.On(V7.CounterIntel) ? KeySystems(game).Concat(border).Distinct() : border;
        return [.. watch.Where(s => !_watched.TryGetValue(s.Ref, out int day) || game.Day - day >= WatchDays)];
    }

    /// <summary>Records the watch start of a system.</summary>
    internal void MarkWatched(StarSystem system, int day) => _watched[system.Ref] = day;

    /// <summary>
    /// Rule 2: an own system with known enemy fleets (seen there, or seen Enroute there: the FleetsEnroute map filter's
    /// reading) where the own fleets' known strength is below the enemy's gets the nearest idle own fleet that brings
    /// it level; if none would, the own idle fleets there leave for the nearest own system without known enemy fleets.
    /// Every own fleet at a threatened system is then committed for the day (rule 4 does not gather it); returns the
    /// threatened systems.
    /// </summary>
    internal List<StarSystem> Defence(GameState game, Known known, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        var threatened = own.Where(s => known.Fleets(s, ai.Enemy).Count > 0).ToList();
        return DefenceV6(game, known, used, own, threatened);
    }

    /// <summary>Rule 2 by the known strength sums.</summary>
    List<StarSystem> DefenceV6(
        GameState game, Known known, Claims used, List<StarSystem> own, List<StarSystem> threatened)
    {
        int Enemies(StarSystem at) => known.Fleets(at, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy));
        int Mine(StarSystem at) =>
            ai.Queries.Fleets(game).Where(f => f.Container == at).Sum(f => known.Strength(f, ai.Side));
        foreach (Fleet? fleet in ai.Queries.Fleets(game)
            .Where(f => f.Container is StarSystem x && threatened.Contains(x) && Mine(x) >= Enemies(x)).ToList())
        {
            used.Claim(fleet);
        }

        foreach (StarSystem system in threatened)
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            int enemy = Enemies(system);
            int mine = Mine(system);
            if (mine >= enemy)
            {
                continue;
            }

            Fleet? help = ai.Queries.Fleets(game)
                .Where(f => f.Container is StarSystem x && !threatened.Contains(x) && ai.Queries.Idle(game, f, used)
                    && mine + known.Strength(f, ai.Side) >= enemy)
                .OrderBy(f => Orders.Distance((StarSystem)f.Container!, system)).ThenBy(f => f.Key).FirstOrDefault();
            if (help is not null && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, help, system), used))
            {
                continue;
            }

            StarSystem? safe = own.Where(x => x != system && !threatened.Contains(x))
                .OrderBy(x => Orders.Distance(x, system)).ThenBy(x => x.Key).FirstOrDefault();
            if (safe is null)
            {
                continue;
            }

            foreach (Fleet? fleet in ai.Queries.Fleets(game)
                .Where(f => f.Container == system && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, safe), used);
            }
        }
        foreach (Fleet? fleet in ai.Queries.Fleets(game)
            .Where(f => f.Container is StarSystem x && threatened.Contains(x)))
        {
            used.Claim(fleet);
        }

        return threatened;
    }

    /// <summary>
    /// An incoming force at an own system: the enemy fleets seen Enroute there, their force, the estimated days to
    /// arrival.
    /// </summary>
    internal sealed record Incoming(
        StarSystem System, List<GameObject> Fleets, int Force, int Troops, int Days, int Defence, bool Hold);

    /// <summary>The incoming forces of the current decision (<see cref="RefreshIncoming"/>); not saved.</summary>
    internal Dictionary<StarSystem, Incoming> Incomings { get; private set; } = [];

    /// <summary>
    /// The incoming forces: every own system whose view shows enemy fleets Enroute there. Force = Known.Strength of
    /// those fleets +
    /// their troop capacity (view contents). Days to arrival: the views keep no arrival day, so the travel days (speed
    /// 100) from the
    /// nearest system seen as the enemy's (Inferred: the fleet's origin is unknown; at least 1). Defence = the side's
    /// known strength
    /// there (garrison, fleets, defence facilities) + the idle own fleets elsewhere that arrive in fewer days
    /// (reported). Hold:
    /// high value and a defence of at least <see cref="HoldFactor"/> x the force; otherwise evacuate.
    /// </summary>
    internal void RefreshIncoming(GameState game, Known known)
    {
        var result = new Dictionary<StarSystem, Incoming>();
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .ToList();
        var used = new Claims();
        foreach (StarSystem system in ai.Queries.Own(game))
        {
            var fleets = known.Contents(system)
                .Where(v => v.Object is Fleet && v.Owner == ai.Enemy && v.Enroute)
                .Select(v => v.Object)
                .ToList();
            if (fleets.Count == 0)
            {
                continue;
            }

            int troops = fleets.Sum(f => known.Contents(f)
                .Where(v => Family.IsCapitalShip(v.Object.Type))
                .Sum(v => (int)(game.Definitions.CapitalShips
                    .FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0)));
            int force = fleets.Sum(f => known.Strength(f, ai.Enemy)) + troops;
            int days = Math.Max(
                1, enemies.Select(e => Orders.TravelDays(game, e, system, 100)).DefaultIfEmpty(1).Min());
            int defence = known.Strength(system, ai.Side) + ai.Queries.Fleets(game)
                .Where(f => f.Container is StarSystem at
                    && at != system
                    && ai.Queries.Idle(game, f, used)
                    && Orders.TravelDays(game, at, system, Orders.Speed(game, f)) < days)
                .Sum(f => known.Strength(f, ai.Side));
            // The value sums.
            result[system] = new(
                system,
                fleets,
                force,
                troops,
                days,
                defence,
                ai.SystemValues.HighValue(system) && defence >= HoldFactor * force);
        }
        Incomings = result;
    }

    /// <summary>
    /// Defence by value: every high-value own system with threat &gt; 0 gets a target garrison of ceil(threat x 1.2 +
    /// 1), in priority
    /// order (value x (1 + threat)); the side's troops cover them in that order after the uprising garrisons of rule 1
    /// (a system they
    /// cannot cover is skipped, the next one tried). Returns all targets and the covered ones (both in priority order).
    /// Under the lean guard, while the side dominates, such a target is at most <see cref="LeanGuardExtra"/> troops
    /// above the system's garrison, except at the system with the side's headquarters.
    /// </summary>
    internal (Dictionary<StarSystem, int> Targets, Dictionary<StarSystem, int> Covered) Defence(
        GameState game, Known known)
    {
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        var targets = new Dictionary<StarSystem, int>();
        // A held system first, with at least the incoming troop capacity + 1; an evacuated one gets no target.
        foreach (Incoming? incoming in Incomings.Values
                     .Where(x => x.Hold && x.System.Populated)
                     .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref))
                     .ThenBy(x => x.System.Key))
        {
            targets[incoming.System] = incoming.Troops + 1;
        }
        // Threat garrisons only while the cheapest buildable troop costs at most LeanTroopMaintenance (dear troops do
        // more as attack troops than as garrisons).
        bool lean = CheapestTroopMaintenance(game) > LeanTroopMaintenance;
        // The lean guard: a dominant side's threat garrisons lock troops the attack needs, so they shrink to the
        // garrison and a small reserve. The headquarters system (where the headquarters is now) keeps its full target.
        bool leanGuard = ai.On(V7.LeanGuard) && ai.Queries.Dominant(game);
        GameObject? headquarters = leanGuard ? game.Known.Headquarters : null;
        foreach ((StarSystem? system, double threat) in ai.Queries.Own(game)
                     .Where(s => !lean && s.Populated && ai.SystemValues.HighValue(s) && !Incomings.ContainsKey(s))
                     .Select(s => (s, threat: ai.SystemValues.Threat(game, known, s, places)))
                     .Where(x => x.threat > 0)
                     .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.s.Ref) * (1 + x.threat))
                     .ThenBy(x => x.s.Key))
        {
            int target = threat > 0 ? (int)Math.Ceiling(threat * 1.2 + 1) : 0;
            if (leanGuard && headquarters?.Container != system)
            {
                target = LeanTarget(target, ai.Queries.Garrison(system));
            }

            targets[system] = target;
        }
        int available = ai.Queries.OwnTroops(game)
            - ai.Queries.Own(game).Where(ai.Queries.AtRisk).Sum(ai.Queries.Garrison);
        var covered = new Dictionary<StarSystem, int>();
        foreach ((StarSystem? system, int target) in targets)
        {
            if (available >= target)
            {
                covered[system] = target;
                available -= target;
            }
        }

        return (targets, covered);
    }

    /// <summary>Troops a lean threat garrison keeps above the system's garrison.</summary>
    public const int LeanGuardExtra = 2;

    /// <summary>
    /// The lean guard's threat garrison: the full target, at most <see cref="LeanGuardExtra"/> above the garrison.
    /// </summary>
    internal static int LeanTarget(int fullTarget, int garrison) => Math.Min(fullTarget, garrison + LeanGuardExtra);

    /// <summary>Threat garrisons are kept only with troops of at most this maintenance.</summary>
    public const int LeanTroopMaintenance = 1;

    /// <summary>The maintenance of the side's cheapest buildable troop (int.MaxValue when none is buildable).</summary>
    internal int CheapestTroopMaintenance(GameState game) =>
        Research.Buildable(game, ai.Side, Families.TrainingFacility)
            .Where(r => Family.IsTroop(r.Common.Ref))
            .Select(r => game.MaintenanceCost(r.Common.Ref))
            .DefaultIfEmpty(int.MaxValue)
            .Min();

    /// <summary>
    /// The systems that want a shield or battery: of the top 3 own systems by priority with
    /// threat &gt; 0, each without an own shield (family 36) gets one, else each without an own battery (family 35)
    /// one, when the
    /// construction yards can build it. In priority order.
    /// </summary>
    internal List<(StarSystem? Site, Data.Dat.SdRecord? Product)> DefenceSites(GameState game, Known known)
    {
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        List<SdRecord> buildable = Research.Buildable(game, ai.Side, Families.ConstructionYard);
        var result = new List<(StarSystem?, Data.Dat.SdRecord?)>();
        foreach ((StarSystem? system, double _) in ai.Queries.Own(game)
                     .Select(s => (s, threat: ai.SystemValues.Threat(game, known, s, places)))
                     .Where(x => x.threat > 0)
                     .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.s.Ref) * (1 + x.threat))
                     .ThenBy(x => x.s.Key)
                     .Take(3))
        {
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                if (system.Contents.Any(x => x.Owner == ai.Side && x.Existing && Family.Of(x.Type) == family))
                {
                    continue;
                }

                if (buildable.FirstOrDefault(r => Family.Of(r.Common.Ref) == family) is { } product
                    && system.Energy > system.UsedEnergy)
                {
                    result.Add((system, product));
                }

                break;
            }
        }

        return result;
    }

    /// <summary>
    /// The rim defence sites: each own unpopulated rim system wants a shield (family 36), then a gun (family 35), where
    /// its
    /// energy has room and the construction yards can build them. Appended after the threat-driven sites.
    /// </summary>
    internal List<(StarSystem? Site, Data.Dat.SdRecord? Product)> RimDefenceSites(GameState game)
    {
        List<SdRecord> buildable = Research.Buildable(game, ai.Side, Families.ConstructionYard);
        var result = new List<(StarSystem?, Data.Dat.SdRecord?)>();
        foreach (StarSystem? system in ai.Queries.Own(game).Where(s => !s.Populated && !s.Sector.IsCore))
        {
            int room = system.Energy - system.UsedEnergy;
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                if (room <= 0)
                {
                    break;
                }

                if (system.Contents.Any(x => x.Owner == ai.Side && x.Existing && Family.Of(x.Type) == family))
                {
                    continue;
                }

                if (buildable.FirstOrDefault(r => Family.Of(r.Common.Ref) == family) is not { } product)
                {
                    continue;
                }

                result.Add((system, product));
                room--;
            }
        }
        return result;
    }

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (_watched.Count > 0)
        {
            json["watched"] = new JsonArray([.. _watched.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }

        SaveGuarded(json);
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        if (json["watched"] is JsonArray watched)
        {
            foreach (JsonNode? entry in watched)
            {
                _watched[(uint)entry![0]!] = (int)entry[1]!;
            }
        }

        LoadGuarded(json);
    }
}
