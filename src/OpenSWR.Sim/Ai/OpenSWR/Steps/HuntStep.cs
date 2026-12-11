using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Both sides: own fleets that idle together at one base go after an enemy fleet the
/// views show in a system nearby.
/// The swarm groups avoid enemy fleets, so the enemy's main fleet is never fought although the side's navy is larger;
/// that fleet is the one that carries the enemy's landings. A strike goes only when the fleets of one base, arriving
/// together, are clearly stronger than the enemy fleets and fighters known in the target system (a beaten fleet is
/// destroyed or driven off); nothing is held back to wait for a target. After the strike the fleets go home and swarm
/// again. Views and own data only; the existing Move order path; no draws.
/// Run by the attack, before the blockades and the swarm; its scouts run in the mission step.
/// </summary>
internal sealed class HuntStep(OpenSWRController ai) : IAiPersisted
{
    /// <summary>
    /// A strike is this many times the known strength of the enemy fleets and fighters in the target system.
    /// </summary>
    public const double HuntFactor = 1.5;

    /// <summary>A hunted enemy fleet was seen within this many days.</summary>
    public const int HuntSeenDays = 60;
    /// <summary>A strike is at most this many travel days away.</summary>
    public const int HuntTravelDays = 30;
    /// <summary>Of the side's fleets at most one in this many is on a strike.</summary>
    public const int HuntShare = 3;

    /// <summary>
    /// A strike stays this many days in the target's orbit (the battle is fought after the arrival, not on it) before
    /// it goes home.
    /// </summary>
    public const int HuntStayDays = 3;

    /// <summary>
    /// A fleet called to a rally base waits there this many days after its arrival for a strike before it swarms again.
    /// </summary>
    public const int HuntRallyDays = 15;

    /// <summary>Enemy systems not seen for this many days get a scout.</summary>
    public const int HuntScoutDays = 30;
    /// <summary>Scouts running at once at most.</summary>
    public const int HuntScoutsMax = 6;

    /// <summary>The fleets on a strike (saved as "hunters").</summary>
    readonly SortedSet<uint> _hunters = [];
    /// <summary>Per target system ref, the day until which no new strike goes there (one is on its way).</summary>
    readonly SortedDictionary<uint, int> _huntBusy = [];
    /// <summary>
    /// The rally: fleets called to one base for a strike none of the bases could make alone, each with the day its wait
    /// ends (saved as "rallied").
    /// </summary>
    readonly SortedDictionary<uint, int> _rallied = [];
    /// <summary>Per fleet on a strike, the first decision day it was seen in orbit away from home.</summary>
    readonly SortedDictionary<uint, int> _huntArrived = [];

    /// <summary>The fleets on a strike now (the blockades leave them alone; tests).</summary>
    internal IReadOnlyCollection<uint> FleetHunters => _hunters;

    /// <summary>
    /// The fleets called to a rally base, each with the day its wait ends (the blockades leave them alone).
    /// </summary>
    internal IReadOnlyDictionary<uint, int> Rallied => _rallied;

    /// <summary>
    /// The known strength of the strongest single enemy fleet the view shows in a system (0: none with a known ship).
    /// </summary>
    int StrongestEnemyFleet(Known known, StarSystem system) =>
        known.Fleets(system, ai.Enemy).Select(f => known.Strength(f, ai.Enemy)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// What a strike has to beat in space: the known enemy fleets in the system and the enemy fighters based there
    /// (troops and facilities do not fight in orbit).
    /// </summary>
    internal int SpaceStrength(Known known, StarSystem system) =>
        known.Fleets(system, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy))
        + known.Contents(system)
            .Where(v => v.Owner == ai.Enemy && Family.IsFighter(v.Object.Type))
            .Sum(v => known.Value(v.Object.Type));

    /// <summary>
    /// The scouts of the hunt (in the mission step): idle special forces the reconnaissance mission accepts go to the
    /// enemy systems seen longest ago, so that the enemy fleets stay in view.
    /// </summary>
    internal void HuntScouts(GameState game, List<Mission> running, ISet<GameObject?> targeted, Claims used)
    {
        if (!ai.IsEmpire || TypeOf(game, MissionKind.Reconnaissance) is not { } type)
        {
            return;
        }

        int left = HuntScoutsMax - running.Count(m => m.Kind == MissionKind.Reconnaissance
            && m.TargetLocation is StarSystem at
            && Knowledge.See(game, at, ai.Side).Owner == ai.Enemy);
        foreach (StarSystem? system in ai.Queries.EnemySystems(game)
            .Where(s => !Knowledge.IsLive(s, ai.Side)
                && ai.Queries.ViewAge(game, s) > HuntScoutDays
                && !targeted.Contains(s))
            .OrderByDescending(s => ai.Queries.ViewAge(game, s))
            .ThenBy(s => s.Key))
        {
            if (left <= 0 || !ai.Desk.Room)
            {
                break;
            }

            Agent? scout = ai.CharacterMissions.FreeSpecialForces(game, used)
                .Where(a => ai.Queries.MissionValid(game, type.Common.Ref, [a], [], system))
                .OrderBy(a => game.MaintenanceCost(a.Type))
                .ThenBy(a => a.Key)
                .FirstOrDefault();
            if (scout is null)
            {
                break;
            }

            if (!ai.Desk.Issue(game, OrderDesk.CreateMission(ai.Side, [scout], system, type.Common.Ref), used))
            {
                continue;
            }

            targeted.Add(system);
            left--;
        }
    }

    /// <summary>
    /// The strikes' turn, before the swarm (fleets on a strike are put in <paramref name="used"/>, so the swarm leaves
    /// them alone). First the fleets that have been in their target's orbit for <see cref="HuntStayDays"/> are ordered
    /// to the nearest base. Then the targets, the strongest known enemy fleet first: per base within
    /// <see cref="HuntTravelDays"/> the idle fleets there that take the same number of days (they arrive together); the
    /// first such wave with <see cref="HuntFactor"/> times the target's <see cref="SpaceStrength"/> goes in one move.
    /// Last the rally for the strongest target when no base could strike it.
    /// </summary>
    internal void HuntFleets(GameState game, Known known, Claims used, List<StarSystem> bases)
    {
        List<Fleet> all = ai.Queries.WarFleets(game);
        ReturnStrikes(game, used, bases, all);
        List<StarSystem> targets = RankTargets(game, known);
        int limit = all.Count / HuntShare;
        Strike(game, known, used, bases, all, targets, limit);
        Rally(game, known, used, bases, all, targets, limit);
        foreach (Fleet? fleet in all.Where(f => _rallied.ContainsKey(f.Ref)))
        {
            used.Claim(fleet);
        }
    }

    /// <summary>The own strength of these fleets as the side knows it.</summary>
    int Strength(Known known, IEnumerable<Fleet> list) => list.Sum(f => known.Strength(f, ai.Side));

    /// <summary>
    /// A fleet the strikes may take. The Alliance keeps the fleets of its attack groups and of its blockades and the
    /// fleets carrying Luke or Mon Mothma out of the strikes.
    /// </summary>
    bool Takes(Fleet fleet) => ai.IsEmpire
        || (ai.Board.Groups.All(g => g.Fleet != fleet.Ref) && !ai.Blockades.FleetRefs.Contains(fleet.Ref)
            && !BlockadeStep.CarriesLeader(fleet));

    /// <summary>
    /// Forgets the strikes of fleets gone, and sends the fleets that have stayed <see cref="HuntStayDays"/> in their
    /// target's orbit home to the nearest base; a strike fleet stays claimed until it is home.
    /// </summary>
    void ReturnStrikes(GameState game, Claims used, List<StarSystem> bases, List<Fleet> all)
    {
        foreach (uint fleetRef in _hunters.Where(r => all.All(f => f.Ref != r)).ToList())
        {
            _hunters.Remove(fleetRef);
        }

        foreach (uint fleetRef in _huntArrived.Keys.Where(r => !_hunters.Contains(r)).ToList())
        {
            _huntArrived.Remove(fleetRef);
        }

        foreach (uint systemRef in _huntBusy.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList())
        {
            _huntBusy.Remove(systemRef);
        }

        // After the strike: home to the nearest base, then back to the swarm.
        foreach (Fleet? fleet in all.Where(f => _hunters.Contains(f.Ref)).OrderBy(f => f.Key).ToList())
        {
            if (fleet.Enroute)
            {
                used.Claim(fleet);
                continue;
            }
            if (fleet.Container is StarSystem { } at && at.Owner == ai.Side)
            {
                _hunters.Remove(fleet.Ref);
                continue;
            }
            _huntArrived.TryAdd(fleet.Ref, game.Day);
            if (game.Day - _huntArrived[fleet.Ref] >= HuntStayDays
                && ai.Queries.Idle(game, fleet, used)
                && AiQueries.NearestBase(bases, (StarSystem)fleet.Container!) is { } back)
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, back), used);
            }

            used.Claim(fleet);
        }
    }

    /// <summary>
    /// The strike targets: the systems not struck lately, scouted and seen within <see cref="HuntSeenDays"/> with a
    /// known enemy fleet; first those threatening the capital (nearest first), then the strongest enemy fleet.
    /// </summary>
    List<StarSystem> RankTargets(GameState game, Known known)
    {
        // The system the strikes guard first: the Empire's Coruscant, the Alliance's HQ system; none when the side
        // does not hold it.
        StarSystem? capital = ai.IsEmpire
            ? game.Known.Coruscant
            : ai.Queries.HqObject(game) is { Existing: true, Container: StarSystem hq } ? hq : null;
        if (capital is not null && capital.Owner != ai.Side)
        {
            capital = null;
        }

        // The strikes go first at the known enemy fleets near that system that could land more troops than it holds.
        bool CapitalThreat(StarSystem system)
        {
            if (capital is not { } capitalSystem
                || Orders.TravelDays(game, system, capitalSystem, ReachSpeed) > ReachDays)
            {
                return false;
            }

            int held = capitalSystem.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == ai.Side);
            return known.Fleets(system, ai.Enemy).Any(f =>
            {
                var ships = known.Contents(f).Where(v => Family.IsCapitalShip(v.Object.Type)).ToList();
                int capacity = ships.Sum(v => (int)(game.Definitions.CapitalShip(v.Object.Type)?.TroopCapacity ?? 0));
                int aboard = ships.Sum(v =>
                    known.Contents(v.Object).Count(x => x.In(Families.Troop, Families.CapitalShip)));
                return Math.Max(capacity, aboard) > held;
            });
        }
        return [.. game.Systems
            .Where(s => !_huntBusy.ContainsKey(s.Ref)
                && !ai.Queries.Unscouted(game, s)
                && ai.Queries.ViewAge(game, s) <= HuntSeenDays
                && StrongestEnemyFleet(known, s) > 0)
            .Select(s => (System: s, Threat: CapitalThreat(s)))
            .OrderBy(x => x.Threat ? 0 : 1)
            .ThenBy(x => x.Threat && capital is { } capitalSystem
                ? Orders.TravelDays(game, x.System, capitalSystem, ReachSpeed)
                : 0)
            .ThenByDescending(x => StrongestEnemyFleet(known, x.System))
            .ThenBy(x => x.System.Key)
            .Select(x => x.System)];
    }

    /// <summary>
    /// The strikes: per target the first wave of idle fleets from one base, arriving together, with
    /// <see cref="HuntFactor"/> times its strength; no more fleets than it needs and at most <paramref name="limit"/>
    /// strike fleets at once.
    /// </summary>
    void Strike(
        GameState game,
        Known known,
        Claims used,
        List<StarSystem> bases,
        List<Fleet> all,
        List<StarSystem> targets,
        int limit)
    {
        foreach (StarSystem? target in targets)
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            double needed = HuntFactor * SpaceStrength(known, target);
            (int Days, List<Fleet> Fleets) wave = bases.Where(b => b != target).SelectMany(b => all
                    .Where(f => f.Container == b && !_hunters.Contains(f.Ref) && ai.Queries.Idle(game, f, used)
                        && Takes(f))
                    .GroupBy(f => Orders.TravelDays(game, b, target, Orders.Speed(game, f)))
                    .Where(g => g.Key <= HuntTravelDays)
                    .Select(g => (Days: g.Key, Fleets: g.OrderBy(f => f.Key).ToList())))
                .Where(w => Strength(known, w.Fleets) >= needed)
                .OrderBy(w => w.Days)
                .ThenByDescending(w => Strength(known, w.Fleets))
                .FirstOrDefault();
            if (wave.Fleets is null)
            {
                continue;
            }
            // No more fleets than the strike needs, the strongest first.
            var strike = new List<Fleet>();
            foreach (Fleet? fleet in wave.Fleets.OrderByDescending(f => known.Strength(f, ai.Side)).ThenBy(f => f.Key))
            {
                if (Strength(known, strike) >= needed)
                {
                    break;
                }

                strike.Add(fleet);
            }
            if (_hunters.Count + strike.Count > limit)
            {
                continue;
            }

            if (!ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side)
            {
                Targets = [.. strike.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = target,
            }, used))
            {
                continue;
            }

            foreach (Fleet fleet in strike)
            {
                _hunters.Add(fleet.Ref);
                // It leaves its swarm group.
                ai.Board.Release(fleet);
                used.Claim(fleet);
            }
            _huntBusy[target.Ref] = game.Day + wave.Days + HuntSeenDays;
            if (ai.Recorder is not null)
            {
                ai.Recorder.FleetHuntLaunches++;
            }
        }
    }

    /// <summary>
    /// The rally: no base can strike the strongest target alone, so idle fleets of other bases are called to the base
    /// near it that already holds the most strength; they wait there and stay out of the swarm until the strike or the
    /// end of the wait.
    /// </summary>
    void Rally(
        GameState game,
        Known known,
        Claims used,
        List<StarSystem> bases,
        List<Fleet> all,
        List<StarSystem> targets,
        int limit)
    {
        foreach (uint fleetRef in _rallied
            .Where(e => e.Value <= game.Day || _hunters.Contains(e.Key) || all.All(f => f.Ref != e.Key))
            .Select(e => e.Key)
            .ToList())
        {
            _rallied.Remove(fleetRef);
        }

        var waiting = all.Where(f => _rallied.ContainsKey(f.Ref)).ToList();
        if (targets.FirstOrDefault() is { } first && ai.Desk.Room)
        {
            double needed = HuntFactor * SpaceStrength(known, first);
            bool Free(Fleet fleet) => !_hunters.Contains(fleet.Ref)
                && (_rallied.ContainsKey(fleet.Ref) || ai.Queries.Idle(game, fleet, used))
                && Takes(fleet)
                && fleet.Container is StarSystem { } at
                && at.Owner == ai.Side;
            var near = bases
                .Where(b => b != first && Orders.TravelDays(game, b, first, ReachSpeed) <= HuntTravelDays)
                .ToList();
            StarSystem? rally = waiting.Select(f => f.Container).OfType<StarSystem>().FirstOrDefault(near.Contains)
                ?? near.OrderByDescending(b => Strength(known, all.Where(f => f.Container == b && Free(f))))
                    .ThenBy(b => Orders.Distance(b, first))
                    .ThenBy(b => b.Key)
                    .FirstOrDefault();
            // Only when the strike can be made at all: the free fleets together are strong enough.
            var free = all.Where(Free).ToList();
            if (rally is not null && Strength(known, free) >= needed)
            {
                var there = all.Where(f => f.Container == rally && Free(f)).ToList();
                int speed = there
                    .Where(f => !f.Enroute)
                    .GroupBy(f => Orders.Speed(game, f))
                    .OrderByDescending(g => Strength(known, g))
                    .Select(g => g.Key)
                    .FirstOrDefault();
                foreach (Fleet? fleet in all
                    .Where(f => f.Container != rally
                        && Free(f)
                        && !_rallied.ContainsKey(f.Ref)
                        && ai.Queries.Idle(game, f, used))
                    .OrderBy(f => speed == 0 || Orders.Speed(game, f) == speed ? 0 : 1)
                    .ThenBy(f => Orders.Distance((StarSystem)f.Container!, rally))
                    .ThenBy(f => f.Key)
                    .ToList())
                {
                    if (!ai.Desk.Room || _hunters.Count + _rallied.Count >= limit || Strength(known, there) >= needed)
                    {
                        break;
                    }

                    int days = Orders.TravelDays(game, (StarSystem)fleet.Container!, rally, Orders.Speed(game, fleet));
                    if (!ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, rally), used))
                    {
                        continue;
                    }

                    _rallied[fleet.Ref] = game.Day + days + HuntRallyDays;
                    // It leaves its swarm group.
                    ai.Board.Release(fleet);
                    there.Add(fleet);
                }
            }
        }
    }

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        static JsonArray Days(SortedDictionary<uint, int> map) =>
            new([.. map.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
        if (_hunters.Count > 0)
        {
            json["hunters"] = new JsonArray([.. _hunters.Select(e => (JsonNode)e)]);
        }

        if (_huntBusy.Count > 0)
        {
            json["huntBusy"] = Days(_huntBusy);
        }

        if (_huntArrived.Count > 0)
        {
            json["huntArrived"] = Days(_huntArrived);
        }

        if (_rallied.Count > 0)
        {
            json["rallied"] = Days(_rallied);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        static void Days(JsonNode? node, SortedDictionary<uint, int> map)
        {
            if (node is JsonArray array)
            {
                foreach (JsonNode? e in array)
                {
                    map[(uint)e![0]!] = (int)e[1]!;
                }
            }
        }
        if (json["hunters"] is JsonArray hunters)
        {
            foreach (JsonNode? e in hunters)
            {
                // Older saves hold each fleet with its target system.
                _hunters.Add(e is JsonArray pair ? (uint)pair[0]! : (uint)e!);
            }
        }

        Days(json["huntBusy"], _huntBusy);
        Days(json["huntArrived"], _huntArrived);
        Days(json["rallied"], _rallied);
    }
}
