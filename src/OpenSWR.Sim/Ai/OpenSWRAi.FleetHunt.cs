using OpenSWR.Data.Dat;
using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// FleetHunt: own fleets that idle together at one base go after an enemy fleet the views show in a system nearby. The swarm
/// groups avoid enemy fleets, so the enemy's main fleet is never fought although the side's navy is larger; that fleet is the
/// one that carries the enemy's landings. A strike goes only when the fleets of one base, arriving together, are clearly
/// stronger than the enemy fleets and fighters known in the target system (a beaten fleet is destroyed or driven off); nothing
/// is held back to wait for a target. After the strike the fleets go home and swarm again.
/// Views and own data only; the existing Move order path; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>FleetHunt: a strike is this many times the known strength of the enemy fleets and fighters in the target system.</summary>
    public const double HuntFactor = 1.5;
    /// <summary>FleetHunt: the enemy fleet was seen within this many days; the strike is at most this many days away; of the side's fleets at most one in this many is on a strike.</summary>
    public const int HuntSeenDays = 60, HuntTravelDays = 30, HuntShare = 3;
    /// <summary>FleetHunt: a strike stays this many days in the target's orbit (the battle is fought after the arrival, not on it) before it goes home.</summary>
    public const int HuntStayDays = 3;

    /// <summary>The fleets on a strike, each with its target system (saved as "hunters").</summary>
    readonly SortedDictionary<uint, StarSystem> _hunters = [];
    /// <summary>Per target system ref, the day until which no new strike goes there (one is on its way).</summary>
    readonly SortedDictionary<uint, int> _huntBusy = [];
    /// <summary>FleetHunt: a fleet called to a rally base waits there this many days after its arrival for a strike before it swarms again.</summary>
    public const int HuntRallyDays = 15;
    /// <summary>The rally: fleets called to one base for a strike none of the bases could make alone, each with the day its wait ends (saved as "rallied").</summary>
    readonly SortedDictionary<uint, int> _rallied = [];
    /// <summary>Per fleet on a strike, the first decision day it was seen in orbit away from home.</summary>
    readonly SortedDictionary<uint, int> _huntArrived = [];

    /// <summary>Measurement: strikes launched and the fleets on a strike now.</summary>
    public int FleetHuntLaunches { get; private set; }
    internal IReadOnlyCollection<uint> FleetHunters => _hunters.Keys;

    /// <summary>The known strength of the strongest single enemy fleet the view shows in a system (0: none with a known ship).</summary>
    int StrongestEnemyFleet(Known k, StarSystem s) => k.Fleets(s, Enemy).Select(f => k.Strength(f, Enemy)).DefaultIfEmpty(0).Max();

    /// <summary>What a strike has to beat in space: the known enemy fleets in the system and the enemy fighters based there (troops and facilities do not fight in orbit).</summary>
    int SpaceStrength(Known k, StarSystem s) => k.Fleets(s, Enemy).Sum(f => k.Strength(f, Enemy))
        + k.Contents(s).Where(v => v.Owner == Enemy && v.In(Families.Fighter, Families.Headquarters)).Sum(v => k.Value(v.Object.Type));

    /// <summary>FleetHunt: enemy systems not seen for this many days get a scout; scouts running at once at most.</summary>
    public const int HuntScoutDays = 30, HuntScoutsMax = 6;

    /// <summary>
    /// The scouts of the hunt (in the mission step): idle special forces the reconnaissance mission accepts go to the enemy
    /// systems seen longest ago, so that the enemy fleets stay in view.
    /// </summary>
    void HuntScouts(GameState game, List<Mission> running, ISet<GameObject?> targeted, HashSet<GameObject> used)
    {
        if (!On(V7.FleetHunt) || TypeOf(game, MissionKind.Reconnaissance) is not { } type) return;
        int left = HuntScoutsMax - running.Count(m => m.Kind == MissionKind.Reconnaissance && m.TargetLocation is StarSystem at && Knowledge.See(game, at, Side).Owner == Enemy);
        foreach (var s in game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy && !Knowledge.IsLive(s, Side)
                     && ViewAge(game, s) > HuntScoutDays && !targeted.Contains(s)).OrderByDescending(s => ViewAge(game, s)).ThenBy(s => s.Key))
        {
            if (left <= 0 || !Room) break;
            var scout = FreeSpecialForces(game, used).Where(a => MissionEligibility.Validate(game, CommandType.CreateMission, Side, type.Common.Ref, [a], [], s) is null)
                .OrderBy(a => game.MaintenanceCost(a.Type)).ThenBy(a => a.Key).FirstOrDefault();
            if (scout is null) break;
            if (!Issue(game, new Command(CommandType.CreateMission, Side) { Targets = [(scout, GroupMode.Object)], ArgRef = s, Fields = [0, 0, type.Common.Ref] }, used)) continue;
            targeted.Add(s);
            left--;
        }
    }

    /// <summary>
    /// The strikes' turn, before the swarm (fleets on a strike are put in <paramref name="used"/>, so the swarm leaves them
    /// alone). First the fleets that have been in their target's orbit for <see cref="HuntStayDays"/> are ordered to the nearest base. Then the
    /// targets, the strongest known enemy fleet first: per base within <see cref="HuntTravelDays"/> the idle fleets there that
    /// take the same number of days (they arrive together); the first such wave with <see cref="HuntFactor"/> times the
    /// target's <see cref="SpaceStrength"/> goes in one move. Last the rally for the strongest target
    /// when no base could strike it.
    /// </summary>
    void HuntFleets(GameState game, Known k, HashSet<GameObject> used, List<StarSystem> bases)
    {
        if (!On(V7.FleetHunt)) return;
        var all = Fleets(game).Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        foreach (var r in _hunters.Keys.Where(r => all.All(f => f.Ref != r)).ToList()) _hunters.Remove(r);
        foreach (var r in _huntArrived.Keys.Where(r => !_hunters.ContainsKey(r)).ToList()) _huntArrived.Remove(r);
        foreach (var r in _huntBusy.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList()) _huntBusy.Remove(r);

        // after the strike: home to the nearest base, then back to the swarm
        foreach (var f in all.Where(f => _hunters.ContainsKey(f.Ref)).OrderBy(f => f.Key).ToList())
        {
            if (f.Enroute) { used.Add(f); continue; }
            if (f.Container is StarSystem { } at && at.Owner == Side) { _hunters.Remove(f.Ref); continue; }
            _huntArrived.TryAdd(f.Ref, game.Day);
            if (game.Day - _huntArrived[f.Ref] >= HuntStayDays && Idle(game, f, used) && bases.OrderBy(b => Orders.Distance(b, (StarSystem)f.Container!)).ThenBy(b => b.Key).FirstOrDefault() is { } back) Issue(game, Move(Side, f, back), used);
            used.Add(f);
        }

        int Strength(IEnumerable<Fleet> list) => list.Sum(f => k.Strength(f, Side));
        // CapitalHunt: the strikes go first at the known enemy fleets near the side's Coruscant that could land more troops than it holds
        bool CapitalThreat(GameState game, Known k, StarSystem s)
        {
            if (!On(V7.CapitalHunt) || game.Known.Coruscant is not { } cor || cor.Owner != Side || Orders.TravelDays(game, s, cor, 100) > ReachDays) return false;
            int held = cor.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == Side);
            return k.Fleets(s, Enemy).Any(f =>
            {
                var ships = k.Contents(f).Where(v => Family.IsCapitalShip(v.Object.Type)).ToList();
                int capacity = ships.Sum(v => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0));
                int aboard = ships.Sum(v => k.Contents(v.Object).Count(x => x.In(Families.Troop, Families.CapitalShip)));
                return Math.Max(capacity, aboard) > held;
            });
        }
        int limit = all.Count / HuntShare;
        var targets = game.Systems.Where(s => !_huntBusy.ContainsKey(s.Ref) && !Unscouted(game, s) && ViewAge(game, s) <= HuntSeenDays && StrongestEnemyFleet(k, s) > 0 && !Pinned(game, s))
            .OrderBy(s => CapitalThreat(game, k, s) ? 0 : 1).ThenBy(s => CapitalThreat(game, k, s) && game.Known.Coruscant is { } cor ? Orders.TravelDays(game, s, cor, 100) : 0)
            .ThenByDescending(s => StrongestEnemyFleet(k, s)).ThenBy(s => s.Key).ToList();
        foreach (var target in targets)
        {
            if (!Room) break;
            double needed = HuntFactor * SpaceStrength(k, target);
            var wave = bases.Where(b => b != target).SelectMany(b => all
                    .Where(f => f.Container == b && !_hunters.ContainsKey(f.Ref) && Idle(game, f, used))
                    .GroupBy(f => Orders.TravelDays(game, b, target, Orders.Speed(game, f)))
                    .Where(g => g.Key <= HuntTravelDays).Select(g => (Days: g.Key, Fleets: g.OrderBy(f => f.Key).ToList())))
                .Where(w => Strength(w.Fleets) >= needed)
                .OrderBy(w => w.Days).ThenByDescending(w => Strength(w.Fleets)).FirstOrDefault();
            if (wave.Fleets is null) continue;
            // no more fleets than the strike needs, the strongest first
            var strike = new List<Fleet>();
            foreach (var f in wave.Fleets.OrderByDescending(f => k.Strength(f, Side)).ThenBy(f => f.Key))
            {
                if (Strength(strike) >= needed) break;
                strike.Add(f);
            }
            if (_hunters.Count + strike.Count > limit) continue;
            if (!Issue(game, new Command(CommandType.Move, Side) { Targets = [.. strike.Select(f => ((GameObject)f, GroupMode.Object))], ArgRef = target }, used)) continue;
            foreach (var f in strike)
            {
                _hunters[f.Ref] = target;
                _groups.RemoveAll(g => g.Fleet == f.Ref); // it leaves its swarm group
                used.Add(f);
            }
            _huntBusy[target.Ref] = game.Day + wave.Days + HuntSeenDays;
            FleetHuntLaunches++;
        }

        // the rally: no base can strike the strongest target alone, so idle fleets of other bases are called to the base
        // near it that already holds the most strength; they wait there and stay out of the swarm until the strike or the end of the wait
        foreach (var r in _rallied.Where(e => e.Value <= game.Day || _hunters.ContainsKey(e.Key) || all.All(f => f.Ref != e.Key)).Select(e => e.Key).ToList()) _rallied.Remove(r);
        var waiting = all.Where(f => _rallied.ContainsKey(f.Ref)).ToList();
        if (targets.FirstOrDefault() is { } first && Room)
        {
            double needed = HuntFactor * SpaceStrength(k, first);
            bool Free(Fleet f) => !_hunters.ContainsKey(f.Ref) && (_rallied.ContainsKey(f.Ref) || Idle(game, f, used)) && f.Container is StarSystem { } at && at.Owner == Side;
            var near = bases.Where(b => b != first && Orders.TravelDays(game, b, first, 100) <= HuntTravelDays && !Pinned(game, b)).ToList();
            var rally = waiting.Select(f => f.Container).OfType<StarSystem>().FirstOrDefault(near.Contains)
                ?? near.OrderByDescending(b => Strength(all.Where(f => f.Container == b && Free(f)))).ThenBy(b => Orders.Distance(b, first)).ThenBy(b => b.Key).FirstOrDefault();
            // CapitalRally: against a threat to the side's Coruscant the fleets gather in its orbit, where an arriving enemy fleet must
            // fight them before it can land
            if (On(V7.CapitalRally) && CapitalThreat(game, k, first) && game.Known.Coruscant is { } cor && cor.Owner == Side && cor != first) rally = cor;
            // only when the strike can be made at all: the free fleets together are strong enough
            var free = all.Where(Free).ToList();
            if (rally is not null && Strength(free) >= needed)
            {
                var there = all.Where(f => f.Container == rally && Free(f)).ToList();
                int speed = there.Where(f => !f.Enroute).GroupBy(f => Orders.Speed(game, f)).OrderByDescending(g => Strength(g)).Select(g => g.Key).FirstOrDefault();
                foreach (var f in all.Where(f => f.Container != rally && Free(f) && !_rallied.ContainsKey(f.Ref) && Idle(game, f, used))
                             .OrderBy(f => speed == 0 || Orders.Speed(game, f) == speed ? 0 : 1)
                             .ThenBy(f => Orders.Distance((StarSystem)f.Container!, rally)).ThenBy(f => f.Key).ToList())
                {
                    if (!Room || _hunters.Count + _rallied.Count >= limit || Strength(there) >= needed) break;
                    int days = Orders.TravelDays(game, (StarSystem)f.Container!, rally, Orders.Speed(game, f));
                    if (!Issue(game, Move(Side, f, rally), used)) continue;
                    _rallied[f.Ref] = game.Day + days + HuntRallyDays;
                    _groups.RemoveAll(g => g.Fleet == f.Ref); // it leaves its swarm group
                    there.Add(f);
                }
            }
        }
        foreach (var f in all.Where(f => _rallied.ContainsKey(f.Ref))) used.Add(f);
    }

    void SaveHunt(JsonObject j)
    {
        static JsonArray Days(SortedDictionary<uint, int> map) => new([.. map.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
        if (_hunters.Count > 0) j["hunters"] = new JsonArray([.. _hunters.Select(e => (JsonNode)new JsonArray(e.Key, e.Value.Ref))]);
        if (_huntBusy.Count > 0) j["huntBusy"] = Days(_huntBusy);
        if (_huntArrived.Count > 0) j["huntArrived"] = Days(_huntArrived);
        if (_rallied.Count > 0) j["rallied"] = Days(_rallied);
    }

    void LoadHunt(GameState game, JsonObject j)
    {
        static void Days(JsonNode? node, SortedDictionary<uint, int> map) { if (node is JsonArray a) foreach (var e in a) map[(uint)e![0]!] = (int)e[1]!; }
        if (j["hunters"] is JsonArray hunters) foreach (var e in hunters) _hunters[(uint)e![0]!] = game.Systems.First(s => s.Ref == (uint)e[1]!);
        Days(j["huntBusy"], _huntBusy);
        Days(j["huntArrived"], _huntArrived);
        Days(j["rallied"], _rallied);
    }
}
