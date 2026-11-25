using OpenSWR.Data.Dat;
using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Objective play: the abductions of the enemy objective characters (Mon Mothma's for the Empire, and Vader's targets) and the
/// siege (the known enemy HQ open to every swarm group, bombardment before the landing). Views and own data only; the existing order paths
/// (CreateMission missions, Move commands, the military Bombard, Assault commands); no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>A character location older than this many days counts as lost.</summary>
    public const int HuntAgeDays = 30;
    const uint MonMothma = Refs.Mothma;

    /// <summary>The objective characters of a side: Alliance Luke and Mon Mothma, Empire Vader and Palpatine.</summary>
    static uint[] ObjectiveRefs(Owner side) => side == Owner.Alliance ? [Refs.Luke, MonMothma] : [Refs.Vader, Refs.Palpatine];

    bool EnemyObjective(GameObject o) => o is Character c && ObjectiveRefs(Enemy).Contains(c.Ref);

    /// <summary>The Alliance HQ: the first object of families 32 and 33 by key (as Victory.Recompute; the real registry, its view is read through Knowledge).</summary>
    static GameObject? HqObject(GameState game) => game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon).MinBy(o => o.Key);

    /// <summary>Measurement (aimatch): the HQ search and the hunt's espionage, which no step runs now, so these keep their start values.</summary>
    public int? HqFoundDay { get; private set; }
    public int HqRelocationsSeen { get; private set; }
    public int HuntSpiesSent { get; private set; }
    public int HqSearchesSent { get; private set; }
    public List<(uint Character, int Days)> TrackGaps { get; } = [];

    /// <summary>An objective abduction goes only at this estimated success or more (benchmark variants 0.25 and 0.4: <see cref="HuntGate"/>).</summary>
    public const double MinHuntSuccess = 0.25;

    /// <summary>The gate in use (default <see cref="MinHuntSuccess"/>). Not saved (a run setting).</summary>
    public double HuntGate { get; set; } = MinHuntSuccess;

    /// <summary>
    /// Travel days of a team to <paramref name="to"/>: the slowest member, each as a travel start (Fleets.Travel) from its location
    ///.
    /// </summary>
    internal static int HuntDays(GameState game, IEnumerable<Agent> team, StarSystem to) =>
        team.Max(a => Missions.Location(a) is not { } from || from == to ? 0 : from is StarSystem s ? Orders.TravelDays(game, s, to, Orders.Speed(game, a)) : 1);

    /// <summary>A target that failed the gate waits while the view shows it in that system: per character ref, the system ref. Saved.</summary>
    readonly SortedDictionary<uint, uint> _huntWait = [];

    /// <summary>Measurement (aimatch): the hunt's objective abductions with their estimates; no step sends them now, so it stays empty.</summary>
    public List<(int Day, uint Target, double Estimate, int AssumedCombat, bool Seen)> HuntEstimates { get; } = [];

    /// <summary>
    /// The gate's estimate: the attempt chance T(ABDCMSTB, best member's EnhCombat - target's EnhCombat) (<see cref="Attempt"/>)
    /// times the no-foil chance at the target's location (<see cref="FoilChance"/>: every known enemy unit of the resolver's walk,
    /// after the decoy pass).
    /// </summary>
    internal double HuntEstimate(GameState game, Known k, List<Agent> team, List<Agent> decoys, Character target, CovertKnown known) =>
        (1 - FoilChance(game, team, known, decoys))
        * Math.Clamp(Missions.Table(game, "ABDCMSTB", team.Max(a => Missions.Enhanced(game, a, SkillIndex.Combat)) - TargetCombat(game, target)) ?? 0, 0, 100) / 100.0;

    /// <summary>
    /// The target's EnhCombat for the estimate: live, the real value; else from the definition (Inferred, as CharacterValue: base +
    /// variance / 2), with the Force bonus (Missions.Enhanced's b + b * Force / 100) at the definition's Jedi level (base + variance / 2)
    /// for a definition-known Jedi (Vader 220, as the definitions give it).
    /// </summary>
    internal int TargetCombat(GameState game, Character c)
    {
        if (ScreenViews.Sees(c, Side)) return Missions.Enhanced(game, c, SkillIndex.Combat);
        var d = c.Definition;
        int b = (int)(d.Skills.Combat.Base + d.Skills.Combat.Variance / 2);
        return d.IsKnownJedi != 0 ? b + GameMath.Pct(b, (int)(d.JediLevel.Base + d.JediLevel.Variance / 2)) : b;
    }

    /// <summary>
    /// The objective abductions with the gate: per found enemy objective character (the view places it in a system, not
    /// older than <see cref="HuntAgeDays"/>, not captured) the abductor is the free character or special force the list offers there
    /// with the highest EnhCombat (Jedi with their Force bonus, <see cref="Missions.Enhanced"/>), then the decoys;
    /// it goes when <see cref="HuntEstimate"/> reaches <see cref="HuntGate"/>, else the target waits until the view shows it
    /// elsewhere. Highest estimate first.
    /// </summary>
    internal List<Covert> HuntAbductions(GameState game, Known k, List<Character> free, ISet<GameObject?> targeted, HashSet<GameObject> used)
    {
        var result = new List<Covert>();
        if (TypeOf(game, MissionKind.Abduction) is not { } type) return result;
        var median = MedianSystem(game, k);
        var forces = FreeSpecialForces(game, used);
        foreach (var c in game.Characters.Where(EnemyObjective).OrderBy(c => c.Key))
        {
            var seen = Knowledge.See(game, c, Side);
            if (targeted.Contains(c) || seen.Captured || seen.Destroyed || seen.Location is not StarSystem at || game.Day - Knowledge.UpdatedDay(game, c, Side) > HuntAgeDays) continue;
            if (_huntWait.TryGetValue(c.Ref, out uint waitAt))
            {
                if (waitAt == at.Ref) continue;
                _huntWait.Remove(c.Ref);
            }
            var known = Assume(game, k, at, KnownAt(game, k, at, Knowledge.ViewParent(game, c, Side) is StarSystem, median), median);
            var pool = free.Cast<Agent>().Concat(forces).Where(a => !used.Contains(a) && result.All(x => !x.Team.Contains(a) && !(x.Decoys ?? []).Contains(a))).ToList();
            bool Valid(List<Agent> team, List<Agent> decoys) => MissionEligibility.Validate(game, CommandType.CreateMission, Side, type.Common.Ref, team, [.. decoys], c) is null;
            var agent = pool.Where(a => Valid([a], [])).OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Combat)).ThenBy(a => a.Key).FirstOrDefault();
            if (agent is null) continue;
            List<Agent> team = [agent], decoys = [];
            if (AgentDecoys(game, MissionKind.Abduction, c, known, team, [], pool.Where(a => a != agent), Valid, out _, k) is { } planned) (team, decoys) = planned;
            double estimate = HuntEstimate(game, k, team, decoys, c, known);
            if (estimate < HuntGate)
            {
                _huntWait[c.Ref] = at.Ref;
                continue;
            }
            result.Add(new(MissionKind.Abduction, c, team, 0, estimate, decoys));
        }
        return [.. result.OrderByDescending(x => x.Success).ThenBy(x => x.Target.Key)];
    }

    /// <summary>
    /// The abduction of Mon Mothma (the gate and estimate of <see cref="HuntAbductions"/>), one running at a time.
    /// </summary>
    void HuntMothma(GameState game, Known k, List<Character> free, List<Mission> running, ISet<GameObject?> targeted, HashSet<GameObject> used,
        Action<IEnumerable<Covert>> sendCovert)
    {
        if (running.Any(m => m.Kind == MissionKind.Abduction && m.Objective is Character { Ref: MonMothma })) return;
        sendCovert(HuntAbductions(game, k, free, targeted, used).Where(x => x.Target.Ref == MonMothma).Take(1));
    }

    /// <summary>Vader's abduction targets (Han and Chewbacca, and Luke while his Force is seen below the Force encounter minimum).</summary>
    static readonly uint[] VaderTargets = [Refs.Han, Refs.Chewbacca, Refs.Luke];

    /// <summary>Vader's abduction: the longest travel to the target's system (a target that sits still is still there when Vader arrives).</summary>
    public const int MaxVaderDays = 15;

    /// <summary>Vader's abduction: the least estimated success for an order.</summary>
    public const double MinVaderSuccess = 0.5;

    /// <summary>
    /// A free Vader (with decoys) abducts the best of <see cref="VaderTargets"/> the view places directly in a system,
    /// seen at most <see cref="HuntAgeDays"/> ago, at most <see cref="MaxVaderDays"/> away, at an estimate of at least
    /// <see cref="MinVaderSuccess"/>. Han and Chewbacca have no Force, so they never detect him; Luke is a target only while seen with
    /// Force below the Force encounter minimum, since from it his detection pairs the two in a duel Vader can lose.
    /// </summary>
    void VaderAbduct(GameState game, Known k, List<Character> free, ISet<GameObject?> targeted, HashSet<GameObject> used, Action<IEnumerable<Covert>> sendCovert)
    {
        if (free.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader || used.Contains(vader) || TypeOf(game, MissionKind.Abduction) is not { } type) return;
        var median = MedianSystem(game, k);
        var forces = FreeSpecialForces(game, used);
        Covert? best = null;
        double bestValue = 0;
        foreach (var c in game.Characters.Where(c => VaderTargets.Contains(c.Ref)).OrderBy(c => c.Key))
        {
            var seen = Knowledge.See(game, c, Side);
            if (targeted.Contains(c) || seen.Captured || seen.Destroyed || seen.Location is not StarSystem at || game.Day - Knowledge.UpdatedDay(game, c, Side) > HuntAgeDays) continue;
            if (Knowledge.ViewParent(game, c, Side) != at || HuntDays(game, [vader], at) > MaxVaderDays) continue;
            if (c.Ref == Refs.Luke && !(ScreenViews.Sees(c, Side) && c.Force < game.Rules.ForceEncounterMinForce)) continue;
            bool Valid(List<Agent> team, List<Agent> decoys) => MissionEligibility.Validate(game, CommandType.CreateMission, Side, type.Common.Ref, team, [.. decoys], c) is null;
            if (!Valid([vader], [])) continue;
            var known = Assume(game, k, at, KnownAt(game, k, at, true, median), median);
            var pool = free.Cast<Agent>().Concat(forces).Where(a => a != vader && !used.Contains(a));
            var (team, decoys) = AgentDecoys(game, MissionKind.Abduction, c, known, [vader], [], pool, Valid, out _, k) is { } planned ? planned : ([vader], []);
            double estimate = HuntEstimate(game, k, team, decoys, c, known);
            if (estimate >= MinVaderSuccess && (best is null || estimate > bestValue))
            {
                best = new(MissionKind.Abduction, c, team, 0, estimate, decoys);
                bestValue = estimate;
            }
        }
        if (best is { } order) sendCovert([order]);
    }

    // ---- Siege ----

    /// <summary>
    /// The siege target (Empire side): the known enemy HQ system (the HQ's view location while not Destroyed), when the view shows it
    /// enemy-held.
    /// </summary>
    internal StarSystem? SiegeTarget(GameState game)
    {
        StarSystem? s = HqObject(game) is { } hq && !Knowledge.See(game, hq, Side).Destroyed ? Knowledge.Location(game, hq, Side) as StarSystem : null;
        // once the view shows the HQ gone while its last system is still the enemy's, that system stays the target for at
        // most HqRuinsDays, so the siege groups there go on to land and catch the characters left in it
        bool hqDown = HqObject(game) is not { } fallen || Knowledge.See(game, fallen, Side).Destroyed;
        if (!hqDown && s is not null) { _ruinsAt = s.Ref; _ruinsFellDay = null; }
        else if (s is null && hqDown && _ruinsAt is { } ruinsRef && game.Systems.FirstOrDefault(x => x.Ref == ruinsRef) is { } ruins)
        {
            _ruinsFellDay ??= game.Day;
            if (game.Day - _ruinsFellDay <= HqRuinsDays && Knowledge.See(game, ruins, Side).Owner == Enemy) s = ruins;
            else _ruinsAt = null;
        }
        if (s is null || Knowledge.See(game, s, Side) is not { Owner: var o, Destroyed: false } || o != Enemy) return null;
        return s;
    }

    StarSystem? _siege; // this decision's siege target

    /// <summary>
    /// A known enemy fleet at the target holds back a landing or a siege bombard.
    /// </summary>
    bool EnemyFleetBars(Known k, StarSystem target) => k.Fleets(target, Enemy).Count > 0;

    uint? _lastSiege; // the previous decision's siege target (the siege follows the HQ). Saved.
    uint? _ruinsAt; // the HQ's last known system. Saved.
    int? _ruinsFellDay; // the day the view first showed the HQ gone. Saved.

    /// <summary>The days the HQ's last system stays the siege target after the HQ is gone.</summary>
    public const int HqRuinsDays = 90;

    /// <summary>Measurement: siege groups formed (fleet, target pairs) and each siege launch's combined strength against the known defence.</summary>
    public int SiegeGroupsFormed => _siegeJoined.Count;
    readonly HashSet<(uint, uint)> _siegeJoined = [];
    public List<(int Day, int Strength, int Defence)> SiegeLaunches { get; } = [];

    /// <summary>
    /// Siege rule 1 (Empire side, the HQ system): the troops a siege group carries at launch: the target's attack troops plus
    /// the garrison requirement the side would have there (Systems.BaseRequirement at the side's share in its view of the system).
    /// </summary>
    internal int SiegeTroopsFor(GameState game, Known k, StarSystem target)
    {
        int support = Knowledge.See(game, target, Side).Support;
        return AttackTroopsFor(k, target) + Systems.BaseRequirement(game, Side == Owner.Alliance ? support : 100 - support);
    }

    /// <summary>
    /// Siege rule 2: when the siege target changes (the HQ moved and the view knows the new system), the groups on the old
    /// one take the new one; with no new one they choose again.
    /// </summary>
    void FollowSiege(IEnumerable<AttackGroup> groups)
    {
        if (_lastSiege is { } old && old != _siege?.Ref)
            foreach (var g in groups.Where(g => g.Target?.Ref == old)) g.Target = _siege!;
        _lastSiege = _siege?.Ref;
    }

    /// <summary>Measurement: decisions with a siege target, bombardments tried and issued.</summary>
    public int SiegeDays { get; private set; }
    public int SiegeBombardTries { get; private set; }
    public int SiegeBombards { get; private set; }
    /// <summary>Measurement (null = off): decisions with own fleets at the siege target, by what the group did there.</summary>
    public SortedDictionary<string, int>? SiegeAtTarget { get; set; }

    /// <summary>A swarm group's fleet within <see cref="ReachDays"/> (speed 100) of the siege target takes it, whatever other groups hold.</summary>
    bool SiegeReach(GameState game, StarSystem from) => _siege is { } s && Orders.TravelDays(game, from, s, 100) <= ReachDays;

    /// <summary>Test hook: the siege target a fleet at <paramref name="from"/> takes (null: none in reach).</summary>
    internal StarSystem? SiegeTargetFor(GameState game, StarSystem from)
    {
        _siege = IsEmpire ? SiegeTarget(game) : null;
        return SiegeReach(game, from) ? _siege : null;
    }

    /// <summary>
    /// Siege at the target: while own fleets hold the orbit with no known enemy fleet and the view shows enemy troops or defence
    /// facilities (families 34 to 39) there, they bombard.
    /// True when a bombardment went out (no landing this decision).
    /// </summary>
    bool SiegeBombard(GameState game, Known k, StarSystem target, HashSet<GameObject> used)
    {
        var there = Fleets(game).Where(f => f.Container == target && f.Usable && !f.Enroute && !used.Contains(f)).OrderBy(f => f.Key).ToList();
        if (there.Count == 0 || EnemyFleetBars(k, target) || !EnemyGarrisonSeen(k, target)) return false;
        SiegeBombardTries++;
        // the military bombard aims at troops, defences and the HQ, not at the production facilities and slots
        bool ok = IssueBombard(game, target, there, used, CommandType.Bombard);
        if (ok) SiegeBombards++;
        return ok;
    }

    void SaveObjectives(JsonObject j)
    {
        if (_huntWait.Count > 0) j["huntWait"] = new JsonArray([.. _huntWait.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        if (_lastSiege is { } siege) j["lastSiege"] = siege;
        if (_ruinsAt is { } ruinsAt) j["ruinsAt"] = ruinsAt;
        if (_ruinsFellDay is { } ruinsFellDay) j["ruinsFellDay"] = ruinsFellDay;
    }

    void LoadObjectives(JsonObject j)
    {
        if (j["huntWait"] is JsonArray w) foreach (var e in w) _huntWait[(uint)e![0]!] = (uint)e[1]!;
        if (j["lastSiege"] is { } siege) _lastSiege = (uint)siege;
        if (j["ruinsAt"] is { } ruinsAt) _ruinsAt = (uint)ruinsAt;
        if (j["ruinsFellDay"] is { } ruinsFellDay) _ruinsFellDay = (int)ruinsFellDay;
    }
}
