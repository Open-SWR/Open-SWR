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

    /// <summary>The Alliance HQ: the first object of families 32 and 33 by key (as Victory.Recompute; the real registry, its view is read through Knowledge).</summary>
    internal static GameObject? HqObject(GameState game) => game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon).MinBy(o => o.Key);

    /// <summary>An objective abduction goes only at this estimated success or more (benchmark variants 0.25 and 0.4: <see cref="HuntGate"/>).</summary>
    public const double MinHuntSuccess = 0.25;

    /// <summary>The gate in use (default <see cref="MinHuntSuccess"/>). Not saved (a run setting).</summary>
    public double HuntGate { get => Settings.HuntGate; set => Settings.HuntGate = value; }

    /// <summary>Vader's abduction: the longest travel to the target's system (a target that sits still is still there when Vader arrives).</summary>
    public const int MaxVaderDays = 15;

    /// <summary>Vader's abduction: the least estimated success for an order.</summary>
    public const double MinVaderSuccess = 0.5;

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
    bool SiegeBombard(GameState game, Known k, StarSystem target, Claims used)
    {
        var there = Fleets(game).Where(f => f.Container == target && f.Usable && !f.Enroute && !used.Contains(f)).OrderBy(f => f.Key).ToList();
        if (there.Count == 0 || EnemyFleetBars(k, target) || !EnemyGarrisonSeen(k, target)) return false;
        if (Recorder is not null) Recorder.SiegeBombardTries++;
        // the military bombard aims at troops, defences and the HQ, not at the production facilities and slots
        bool ok = Bombards.IssueBombard(game, target, there, used, CommandType.Bombard);
        if (ok && Recorder is not null) Recorder.SiegeBombards++;
        return ok;
    }

    void SaveObjectives(JsonObject j)
    {
        if (_lastSiege is { } siege) j["lastSiege"] = siege;
        if (_ruinsAt is { } ruinsAt) j["ruinsAt"] = ruinsAt;
        if (_ruinsFellDay is { } ruinsFellDay) j["ruinsFellDay"] = ruinsFellDay;
    }

    void LoadObjectives(JsonObject j)
    {
        if (j["lastSiege"] is { } siege) _lastSiege = (uint)siege;
        if (j["ruinsAt"] is { } ruinsAt) _ruinsAt = (uint)ruinsAt;
        if (j["ruinsFellDay"] is { } ruinsFellDay) _ruinsFellDay = (int)ruinsFellDay;
    }
}
