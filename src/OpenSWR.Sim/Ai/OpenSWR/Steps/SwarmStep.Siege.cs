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
    /// view shows it enemy-held.
    /// </summary>
    internal StarSystem? SiegeTarget(GameState game)
    {
        StarSystem? target = AiQueries.HqObject(game) is { } hq && !Knowledge.See(game, hq, ai.Side).Destroyed
            ? Knowledge.Location(game, hq, ai.Side) as StarSystem
            : null;
        // Once the view shows the HQ gone while its last system is still the enemy's, that system stays the target for
        // at most HqRuinsDays, so the siege groups there go on to land and catch the characters left in it.
        bool hqDown = AiQueries.HqObject(game) is not { } fallen || Knowledge.See(game, fallen, ai.Side).Destroyed;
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

    /// <summary>The Coruscant siege: the fewest own systems for the siege to start.</summary>
    public const int CoruscantSiegeSystems = 30;

    /// <summary>The Coruscant siege: own systems against the systems the view shows Empire-held, at least.</summary>
    public const int CoruscantSiegeRatio = 2;

    /// <summary>
    /// The Alliance siege target under the Coruscant finish: Coruscant, while the Alliance holds both Vader and
    /// Palpatine (or, with the Coruscant siege, while <see cref="CoruscantSiegeHolds"/>) and the view shows Coruscant
    /// Empire-held and not destroyed; the last victory condition left.
    /// </summary>
    internal StarSystem? FinishTarget(GameState game) =>
        ((ai.On(V7.CoruscantFinish) && LeadersHeld(game)) || CoruscantSiegeHolds(game))
        && game.Known.Coruscant is { } coruscant
        && Knowledge.See(game, coruscant, ai.Side) is { Owner: var owner, Destroyed: false }
        && owner == ai.Enemy
            ? coruscant
            : null;

    /// <summary>
    /// Vader and Palpatine are both prisoners of the Alliance (a captured character takes the captor's side).
    /// </summary>
    internal static bool LeadersHeld(GameState game) =>
        game.Known.Vader is { Captured: true, Owner: Owner.Alliance }
        && game.Known.Palpatine is { Captured: true, Owner: Owner.Alliance };

    /// <summary>
    /// The Coruscant siege's trigger (Alliance): the side owns at least <see cref="CoruscantSiegeSystems"/> systems and
    /// at least <see cref="CoruscantSiegeRatio"/> times the systems its view shows Empire-held, so its fleets can spare
    /// the strength for the capital.
    /// </summary>
    internal bool CoruscantSiegeHolds(GameState game)
    {
        if (!ai.On(V7.CoruscantSiege))
        {
            return false;
        }

        int own = ai.Queries.Own(game).Count;
        int enemy = game.Systems.Count(s =>
            Knowledge.See(game, s, ai.Side) is { Owner: var owner, Destroyed: false } && owner == ai.Enemy);
        return own >= CoruscantSiegeSystems && own >= CoruscantSiegeRatio * enemy;
    }

    /// <summary>This decision's siege target came from the Coruscant siege's trigger.</summary>
    bool _coruscantSiege;

    /// <summary>This decision's siege target came from the Coruscant siege's trigger.</summary>
    internal bool CoruscantSiege => _coruscantSiege;

    /// <summary>
    /// The troops a Coruscant siege launches with: the target's attack troops, at most the siege fleets' troop room
    /// (the bombardment clears the garrison before the landing, so the full attack troops need not wait at home), at
    /// least the garrison requirement at the side's share there so the system holds after the landing, and never above
    /// the room (a need the fleets cannot carry would keep the groups at their staging system for ever).
    /// </summary>
    internal int CoruscantSiegeTroops(GameState game, Known known, StarSystem target, int room)
    {
        int support = Knowledge.See(game, target, ai.Side).Support;
        int floor = Systems.BaseRequirement(game, ai.Side == Owner.Alliance ? support : 100 - support);
        return Math.Min(Math.Max(ai.Queries.AttackTroopsFor(known, target), floor), room);
    }

    /// <summary>
    /// The Coruscant siege: the fleets' bombardment gets through the planetary shields the view shows. A bombardment
    /// at or below the shields does no damage, while the planet's defences still fire on the ships.
    /// </summary>
    internal bool BombardReaches(GameState game, Known known, StarSystem target, IEnumerable<Fleet> fleets) =>
        fleets.Sum(f => Combat.FleetBombard(game, f)) >= ai.Doctrine.BombardNeed(game, known, target);

    /// <summary>This decision's siege target.</summary>
    StarSystem? _siege;

    /// <summary>This decision's siege target (null: none).</summary>
    internal StarSystem? Siege => _siege;

    /// <summary>
    /// A known enemy fleet at the target holds back a landing or a siege bombard.
    /// </summary>
    internal bool EnemyFleetBars(Known known, StarSystem target) => known.Fleets(target, ai.Enemy).Count > 0;

    /// <summary>The previous decision's siege target (the siege follows the HQ). Saved.</summary>
    uint? _lastSiege;

    /// <summary>The HQ's last known system. Saved.</summary>
    uint? _ruinsAt;

    /// <summary>The day the view first showed the HQ gone. Saved.</summary>
    int? _ruinsFellDay;

    /// <summary>
    /// Siege rule 1 (Empire side, the HQ system): the troops a siege group carries at launch: the target's attack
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
    /// Siege rule 2: when the siege target changes (the HQ moved and the view knows the new system), the groups on the
    /// old one take the new one; with no new one they choose again.
    /// </summary>
    void FollowSiege(IEnumerable<AttackGroup> groups)
    {
        if (_lastSiege is { } old && old != _siege?.Ref)
        {
            foreach (AttackGroup? group in groups.Where(g => g.Target?.Ref == old))
            {
                group.Target = _siege!;
            }
        }

        _lastSiege = _siege?.Ref;
    }

    /// <summary>
    /// A swarm group's fleet within <see cref="ReachDays"/> (speed 100) of the siege target takes it, whatever other
    /// groups hold.
    /// </summary>
    bool SiegeReach(GameState game, StarSystem from) =>
        _siege is { } siege && Orders.TravelDays(game, from, siege, 100) <= ReachDays;

    /// <summary>Test hook: the siege target a fleet at <paramref name="from"/> takes (null: none in reach).</summary>
    internal StarSystem? SiegeTargetFor(GameState game, StarSystem from)
    {
        _siege = ai.IsEmpire ? SiegeTarget(game) : FinishTarget(game);
        _coruscantSiege = _siege is not null && !ai.IsEmpire && CoruscantSiegeHolds(game);
        return SiegeReach(game, from) ? _siege : null;
    }

    /// <summary>
    /// Siege at the target: while own fleets hold the orbit with no known enemy fleet and the view shows enemy troops
    /// or defence facilities (families 34 to 39) there, they bombard.
    /// True when a bombardment went out (no landing this decision).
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
        bool ok = ai.Bombards.IssueBombard(game, target, there, used, CommandType.Bombard);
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
