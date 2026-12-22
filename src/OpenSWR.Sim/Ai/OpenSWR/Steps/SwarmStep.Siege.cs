using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The siege (Empire side): the known enemy HQ open to every swarm group, bombardment before the landing, and the HQ's
/// last system for <see cref="HqRuinsDays"/> after it is gone. Views and own data only; the military Bombard and
/// Assault commands; no draws.
/// </summary>
internal sealed partial class SwarmStep
{
    /// <summary>
    /// The siege target (Empire side): the known enemy HQ system (the HQ's view location while not Destroyed), when the
    /// view shows it enemy-held. Updates the remembered HQ system and the day it fell (saved).
    /// </summary>
    internal StarSystem? UpdateSiegeTarget(GameState game)
    {
        StarSystem? target = ai.Queries.HqObject(game) is { } hq && !Knowledge.See(game, hq, ai.Side).Destroyed
            ? Knowledge.Location(game, hq, ai.Side) as StarSystem
            : null;
        // Once the view shows the HQ gone while its last system is still the enemy's, that system stays the target for
        // at most HqRuinsDays, so the siege groups there go on to land and catch the characters left in it.
        bool hqDown = ai.Queries.HqDown(game);
        if (!hqDown && target is not null)
        {
            _ruinsAt = target.Ref;
            _ruinsFellDay = null;
        }
        else if (target is null
            && hqDown
            && _ruinsAt is { } ruinsRef
            && game.Systems.FirstOrDefault(x => x.Ref == ruinsRef) is { } ruins)
        {
            _ruinsFellDay ??= game.Day;
            if (game.Day - _ruinsFellDay <= HqRuinsDays && Knowledge.See(game, ruins, ai.Side).Owner == ai.Enemy)
            {
                target = ruins;
            }
            else
            {
                _ruinsAt = null;
            }
        }
        if (target is null
            || Knowledge.See(game, target, ai.Side) is not { Owner: var owner, Destroyed: false }
            || owner != ai.Enemy)
        {
            return null;
        }

        return target;
    }

    /// <summary>This decision's siege target (null: none).</summary>
    internal StarSystem? Siege { get; private set; }

    /// <summary>
    /// A known enemy fleet at the target holds back a landing or a siege bombard.
    /// </summary>
    internal bool EnemyFleetBars(Known known, StarSystem target) => known.HasFleets(target, ai.Enemy);

    /// <summary>The previous decision's siege target (the siege follows the HQ). Saved.</summary>
    uint? _lastSiege;

    /// <summary>The HQ's last known system. Saved.</summary>
    uint? _ruinsAt;

    /// <summary>The day the view first showed the HQ gone. Saved.</summary>
    int? _ruinsFellDay;

    /// <summary>
    /// Siege troops (Empire side, the HQ system): the troops a siege group carries at launch: the target's attack
    /// troops plus the garrison requirement the side would have there (Systems.BaseRequirement at the side's share in
    /// its view of the system).
    /// </summary>
    internal int SiegeTroopsFor(GameState game, Known known, StarSystem target)
    {
        int support = Knowledge.See(game, target, ai.Side).Support;
        return ai.Queries.AttackTroopsFor(known, target)
            + Systems.BaseRequirement(game, ai.Side == Owner.Alliance ? support : 100 - support);
    }

    /// <summary>
    /// Siege retarget: when the siege target changes (the HQ moved and the view knows the new system), the groups on the
    /// old one take the new one; with no new one they choose again.
    /// </summary>
    void FollowSiege(SwarmRound round, StarSystem? target)
    {
        if (_lastSiege is { } old && old != target?.Ref)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target?.Ref == old))
            {
                if (round.Game.Settings.Difficulty == 2 && round.FleetOf(group).Container == group.Target)
                {
                    continue;
                }

                group.Target = target!;
            }
        }

        _lastSiege = target?.Ref;
    }

    bool SiegePassed(GameState game) =>
        game.Settings.Difficulty == 2 && Siege is { } target && ai.Attacks.Passed(target);

    /// <summary>
    /// A swarm group's fleet within <see cref="ReachDays"/> (speed 100) of the siege target takes it, whatever other
    /// groups hold.
    /// </summary>
    bool SiegeReach(GameState game, StarSystem from) =>
        Siege is { } siege && !SiegePassed(game) && Orders.TravelDays(game, from, siege, ReachSpeed) <= ReachDays;

    /// <summary>Test hook: the siege target a fleet at <paramref name="from"/> takes (null: none in reach).</summary>
    internal StarSystem? SiegeTargetFor(GameState game, StarSystem from)
    {
        Siege = ai.IsEmpire ? UpdateSiegeTarget(game) : null;
        return SiegeReach(game, from) ? Siege : null;
    }

    /// <summary>
    /// Siege at the target: while own fleets hold the orbit with no known enemy fleet and the view shows enemy troops
    /// or defence facilities there, they bombard. True when a bombardment went out (no landing this decision).
    /// </summary>
    internal bool SiegeBombard(GameState game, Known known, StarSystem target, Claims used)
    {
        var there = ai.Queries.Fleets(game)
            .Where(f => f.Container == target && f.Usable && !f.Enroute && !used.Contains(f))
            .OrderBy(f => f.Key)
            .ToList();
        if (there.Count == 0 || EnemyFleetBars(known, target) || !ai.Queries.EnemyGarrisonSeen(known, target))
        {
            return false;
        }

        if (ai.Recorder is not null)
        {
            ai.Recorder.SiegeBombardTries++;
        }
        // The military bombard aims at troops, defences and the HQ, not at the production facilities and slots.
        bool ok = ai.Bombards.IssueBombard(game, target, there, used);
        if (ok && ai.Recorder is not null)
        {
            ai.Recorder.SiegeBombards++;
        }

        return ok;
    }

    /// <summary>Writes the siege state ("lastSiege", "ruinsAt", "ruinsFellDay").</summary>
    internal void SaveSiege(JsonObject json)
    {
        if (_lastSiege is { } siege)
        {
            json["lastSiege"] = siege;
        }

        if (_ruinsAt is { } ruinsAt)
        {
            json["ruinsAt"] = ruinsAt;
        }

        if (_ruinsFellDay is { } ruinsFellDay)
        {
            json["ruinsFellDay"] = ruinsFellDay;
        }
    }

    /// <summary>Restores <see cref="SaveSiege"/>.</summary>
    internal void LoadSiege(JsonObject json)
    {
        if (json["lastSiege"] is { } siege)
        {
            _lastSiege = (uint)siege;
        }

        if (json["ruinsAt"] is { } ruinsAt)
        {
            _ruinsAt = (uint)ruinsAt;
        }

        if (json["ruinsFellDay"] is { } ruinsFellDay)
        {
            _ruinsFellDay = (int)ruinsFellDay;
        }
    }
}
