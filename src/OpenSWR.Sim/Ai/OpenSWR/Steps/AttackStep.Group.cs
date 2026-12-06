using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// One attack group's turn (landing, gathering, troops aboard, launch, patience clock), the launch rule, the bare-view
/// landing need and the landing measurement (aimatch only, no effect on play).
/// </summary>
internal sealed partial class AttackStep
{
    /// <summary>
    /// One group's turn: landing at the target, gathering its fleets, troops aboard, the launch, the patience clock.
    /// </summary>
    internal void Run(GameState game, Known known, Claims used, AttackGroup attackGroup, List<Fleet> fleets)
    {
        StarSystem target = attackGroup.Target;
        if (attackGroup.Staging is not { } staging)
        {
            return;
        }

        bool committed = ai.Queries.Fleets(game).Any(f => f.Container == target);

        // At the target: the fleets with troops aboard land them once no known enemy fleet is left; the others gather
        // again.
        var there = ai.Queries.Fleets(game)
            .Where(f => f.Container == target && f.Usable && !f.Enroute && !used.Contains(f) && ai.Queries.Carrying(f))
            .OrderBy(f => f.Key)
            .ToList();
        // Measurement only.
        int landing = ai.Recorder?.TroopRoomLog is null ? 0 : ai.Queries.TroopsAboard(there);
        bool clear = there.Count > 0 && !ai.Swarm.EnemyFleetBars(known, target);
        // The siege target: bombard until the defence and troops are gone, then land.
        bool siege = attackGroup.Fleet is not null && ai.Swarm.Siege == target;
        bool coruscantSiege = siege && ai.Swarm.CoruscantSiege;
        List<Fleet> orbit = coruscantSiege
            ? [.. ai.Queries.Fleets(game).Where(f => f.Container == target && f.Usable && !f.Enroute)]
            : [];
        // Measurement only: why a siege decision at the target lands or not.
        if (siege && ai.Recorder?.SiegeAtTarget is { } atTarget && committed)
        {
            var probe = new Command(CommandType.Assault, ai.Side)
            {
                Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = target,
            };
            int enemyShips = known.Fleets(target, ai.Enemy)
                .Sum(f => known.Contents(f).Count(v => Family.IsCapitalShip(v.Object.Type)));
            string why = there.Count == 0
                ? (ai.Queries.Fleets(game).Any(f => f.Container == target && ai.Queries.Carrying(f))
                    ? "fleet with troops at or bound for the target, not usable or already ordered"
                    : "own fleets at or bound for the target carry no troops")
                : !clear
                    ? $"enemy fleet seen ({(enemyShips == 0 ? "no known ships" : "with ships")}), assault {(
                        Orders.Validate(game, probe) is { Success: false } r
                            ? $"refused ({r.Category}, {r.Code})"
                            : "valid")}"
                : coruscantSiege && ai.Queries.EnemyTroops(known, target) > 0
                    ? (ai.Swarm.BombardReaches(game, known, target, orbit) ? "bombard" : "bombardment below the shields")
                : !coruscantSiege && ai.Queries.EnemyGarrisonSeen(known, target) ? "bombard"
                : Orders.Validate(game, probe) is { Success: false } refused
                    ? $"assault refused ({refused.Category}, {refused.Code})"
                    : "assault";
            atTarget[why] = atTarget.GetValueOrDefault(why) + 1;
        }
        bool Land()
        {
            if (!clear || !ai.Desk.Issue(game, new Command(CommandType.Assault, ai.Side)
            {
                Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = target,
            }, used))
            {
                return false;
            }

            ai.Queries.RecordAge(game, "assault", target);
            // Measurement only.
            RecordOwnLanding(game, target, landing, ai.Queries.AttackTroopsFor(known, target));
            if (ai.Swarm.LastSystems && ai.Recorder is not null)
            {
                ai.Recorder.SweepLandings++;
            }

            return true;
        }

        // The Coruscant siege's fleets that can neither land nor bombard through the shields go home.
        bool stalled = false;
        if (coruscantSiege)
        {
            // A landing into live troops is held and the empty fleets go home, so the Coruscant siege lands only into
            // an empty garrison and bombards from orbit otherwise.
            if (ai.Queries.EnemyTroops(known, target) > 0 || !Land())
            {
                stalled = !ai.Swarm.BombardReaches(game, known, target, orbit);
                if (!stalled)
                {
                    ai.Swarm.SiegeBombard(game, known, target, used);
                }
            }
        }
        else if (!(siege && ai.Swarm.SiegeBombard(game, known, target, used)))
        {
            Land();
        }

        // Gather.
        foreach (Fleet? fleet in fleets
            .Where(f => f.Container != staging && (stalled || !there.Contains(f)) && ai.Queries.Idle(game, f, used))
            .OrderBy(f => f.Key)
            .ToList())
        {
            if (!ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, staging), used) && !ai.Desk.Room)
            {
                return;
            }
        }

        // Troops aboard.
        var gathered = fleets
            .Where(f => f.Container == staging && ai.Queries.Idle(game, f, used))
            .OrderBy(f => f.Key)
            .ToList();
        var ships = gathered
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key))
            .ToList();
        var room = ships.ToDictionary(x => x, x => AiQueries.TroopRoom(game, x));
        // The assault corps at a target the view shows defended: garrison troops aboard go back to the staging
        // garrison and none load, so the holds take assault troops.
        bool corps = ai.On(V7.AssaultCorps) && ai.Queries.EnemyTroops(known, target) > 0;
        bool Loads(GameObject troop) => !corps || ai.Doctrine.RolesOf(game, troop.Type)?.Main == UnitRole.Assault;
        if (corps)
        {
            foreach (GameObject troop in ships.SelectMany(x => x.Contents)
                .Where(x => AiQueries.OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x) && !Loads(x))
                .ToList())
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, staging), used);
            }
        }

        if (attackGroup.Fleet is not null && ai.Recorder is not null)
        {
            // Measurement only.
            ai.Recorder.Step = "swarm re-embark";
        }

        // Rule 4: 2 troops stay.
        foreach (GameObject troop in (attackGroup.Fleet is null
            ? ai.Queries.Spare(staging, used, game)
            : ai.Swarm.SwarmSpare(game, staging, used)).Where(Loads))
        {
            if (ships.FirstOrDefault(x => room[x] > 0) is { } ship
                && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, ship.Container!), used))
            {
                room[ship]--;
            }
        }

        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "attack loading";
        }

        int wanted = room.Values.Sum() - staging.Contents.Count(x => AiQueries.OwnTroop(x, ai.Side) && x.Enroute);
        var sources = ai.Queries.Own(game)
            .Where(x => x != staging && !ai.Queries.AtRisk(x))
            .OrderBy(x => Orders.Distance(x, staging))
            .ThenBy(x => x.Key)
            .SelectMany(x => ai.Queries.Spare(x, used, game))
            .ToList();
        // The strongest spare troops of all own systems first, the nearest among equals.
        foreach (GameObject? troop in sources.Where(Loads).OrderByDescending(x => AiQueries.TroopAttack(game, x)).ToList())
        {
            if (wanted > 0 && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, staging), used))
            {
                wanted--;
            }
        }

        // Launch; a target the gathered fleets stay too weak for during TargetPatienceDays is passed over for PassDays.
        // Swarm groups: rule 3's troops, rule 2's stale-view acceptance at the median enemy fleet.
        int troops = attackGroup.Fleet is not null && fleets.Count > 0
            ? ai.Swarm.SwarmTroopsFor(game, known, fleets[0], target)
            : ai.Queries.AttackTroopsFor(known, target);
        // Empire side: one troop takes a target the view shows bare.
        bool lowered = ai.IsEmpire && troops == 2 && BareView(known, target);
        if (lowered)
        {
            troops = 1;
        }

        // Measurement.
        bool single = lowered && ai.Queries.TroopsAboard(gathered) == 1;
        // An unscouted target with no enemy fleet seen yet (median 0) waits for a look (GitHub issue 1).
        Func<List<Fleet>, bool>? accept = attackGroup.Fleet is not null && !ai.Queries.Fresh(game, target)
            ? group => ai.Swarm.SwarmStaleAccept(group.Sum(f => known.Strength(f, ai.Side)))
                && (ai.Swarm.MedianEnemyFleet > 0 || !ai.Queries.Unscouted(game, target))
            : null;
        if (siege)
        {
            // The siege groups together.
            accept = group =>
                group.Sum(f => known.Strength(f, ai.Side)) >= LaunchMargin * known.Strength(target, ai.Enemy);
        }
        // Rule 1: attack troops + requirement; with the enemy down to its last systems only the attack troops (taking
        // the HQ system destroys the HQ, holding it after matters less).
        if (siege && ai.Side == Owner.Empire && !ai.Swarm.LastReload)
        {
            troops = Math.Max(troops, ai.Swarm.SiegeTroopsFor(game, known, target));
        }

        if (coruscantSiege)
        {
            troops = ai.Swarm.CoruscantSiegeTroops(game, known, target, gathered.Sum(f => ai.Swarm.FleetRoom(game, f)));
            // The group also needs the bombardment to get through the shields, or it could neither bombard nor land.
            accept = group =>
                group.Sum(f => known.Strength(f, ai.Side)) >= LaunchMargin * known.Strength(target, ai.Enemy)
                && ai.Swarm.BombardReaches(game, known, target, group);
        }

        if (Launch(
            game,
            gathered,
            target,
            known.Strength(target, ai.Enemy),
            f => known.Strength(f, ai.Side),
            used,
            troops,
            known,
            accept))
        {
            ai.Queries.RecordAge(game, "attack", target);
            if (siege)
            {
                // Measurement.
                ai.Recorder?.SiegeLaunches?.Add(
                    (game.Day, gathered.Sum(f => known.Strength(f, ai.Side)), known.Strength(target, ai.Enemy)));
            }

            (attackGroup.HeldSince, ai.Chat.LaunchedAt) = (null, target.Ref);
            if (ai.Recorder is not null)
            {
                // Measurement.
                ai.Recorder.AttackLaunches++;
                if (ai.Swarm.LastSystems)
                {
                    ai.Recorder.SweepLaunches++;
                }
            }

            if (single && ai.Recorder is not null)
            {
                // Measurement.
                ai.Recorder.BareSingleUses++;
            }

            if (attackGroup.Fleet is not null && fleets.Count > 0)
            {
                // Measurement.
                RecordSwarmTroops(game, attackGroup, fleets[0], staging, troops, false, used);
            }

            return;
        }
        // Measurement.
        string reason = ai.Recorder?.NoLaunchLog is null && ai.Recorder?.TroopRoomLog is null
            ? ""
            : LaunchReason(game, known, gathered, target, troops);
        if (ai.Recorder?.NoLaunchLog is not null)
        {
            NoLaunchWhy(game, true, reason);
        }

        if (attackGroup.Fleet is not null && fleets.Count > 0)
        {
            // Measurement.
            RecordSwarmTroops(
                game, attackGroup, fleets[0], staging, troops, reason == "not enough troops loaded", used);
        }

        if (gathered.Count == 0)
        {
            // Nothing gathered: no patience clock.
            return;
        }

        attackGroup.HeldSince ??= game.Day;
        if (game.Day - attackGroup.HeldSince >= TargetPatienceDays
            && !committed
            && !ai.Swarm.SweepTargets.Contains(target)
            && !coruscantSiege)
        {
            _passed[target.Ref] = game.Day + PassDays;
            _groups.Remove(attackGroup);
        }
    }

    /// <summary>
    /// The launch: the group (value >= <see cref="LaunchMargin"/> x <paramref name="defence"/>, a troop aboard) in one
    /// move. Refused as one order: every fleet's own move is validated first, the refused ones drop out, and the rest
    /// go only if they still meet both conditions and the day's budget covers all of them (no piecemeal launch, no lead
    /// fleet sent alone by accident).
    /// </summary>
    internal bool Launch(
        GameState game,
        List<Fleet> gathered,
        StarSystem target,
        int defence,
        Func<Fleet, int> value,
        Claims used,
        int troops = 1,
        Known? known = null,
        Func<List<Fleet>, bool>? accept = null)
    {
        bool Predicted(List<Fleet> group) => group.Sum(value) >= LaunchMargin * defence;
        bool Ready(List<Fleet> group) => group.Count > 0
            && group.Any(ai.Queries.Carrying)
            && (known is null ? ai.Queries.TroopsAboard(group) : ai.Queries.LandingTroops(game, known, target, group))
                >= troops
            && (accept ?? Predicted)(group);
        if (!Ready(gathered) || !ai.Desk.Room)
        {
            return false;
        }

        if (ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side)
        {
            Targets = [.. gathered.Select(f => ((GameObject)f, GroupMode.Object))],
            ArgRef = target,
        }, used))
        {
            return true;
        }

        var valid = gathered.Where(f => ai.Desk.Valid(game, OrderDesk.Move(ai.Side, f, target))).ToList();
        if (!Ready(valid) || OrderDesk.Budget - ai.Desk.Issued < valid.Count)
        {
            return false;
        }

        foreach (Fleet? fleet in valid)
        {
            ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, target), used);
        }

        return true;
    }

    /// <summary>The view shows the enemy system bare: no troops, defence facilities, yards or shields.</summary>
    bool BareView(Known known, StarSystem system) =>
        !ai.Queries.EnemyGarrisonSeen(known, system) && ViewShields(known, system) == 0
            && ViewYards(known, system) == 0;

    /// <summary>
    /// The troops a landing at an enemy system needs: its attack troops, one for the Empire side where the need is two
    /// and the view shows it bare.
    /// </summary>
    internal int LandingNeed(Known known, StarSystem system)
    {
        int need = ai.Queries.AttackTroopsFor(known, system);
        return ai.IsEmpire && need == 2 && BareView(known, system) ? 1 : need;
    }

    /// <summary>A send with this many troops aboard goes only because of the lowered need (measurement).</summary>
    internal bool BareSingleSend(Known known, StarSystem system, int aboard) =>
        aboard == 1 && LandingNeed(known, system) < ai.Queries.AttackTroopsFor(known, system);

    /// <summary>The enemy shipyards, training facilities and construction yards the view shows in the system.</summary>
    int ViewYards(Known known, StarSystem system) =>
        known.Contents(system)
            .Count(v => v.Owner == ai.Enemy && v.In(Families.Shipyard, Families.ManufacturingEnd));

    /// <summary>The planetary shields the view shows in a system.</summary>
    internal static int ViewShields(Known known, StarSystem system) =>
        known.Contents(system).Count(v => Family.Of(v.Object.Type) == Families.PlanetaryShield);

    /// <summary>
    /// Records one decision's first reason a group or an idle fleet launched no assault (measurement).
    /// </summary>
    internal void NoLaunchWhy(GameState game, bool group, string reason) =>
        ai.Recorder?.NoLaunchLog?.Add(new(game.Day, group, reason));

    /// <summary>
    /// The first reason a group's gathered fleets did not launch (measurement): gathering, strength, troops, escort,
    /// other.
    /// </summary>
    string LaunchReason(GameState game, Known known, List<Fleet> gathered, StarSystem target, int troops)
    {
        if (gathered.Count == 0)
        {
            return "waiting to gather";
        }

        int mine = gathered.Sum(f => known.Strength(f, ai.Side)), theirs = known.Strength(target, ai.Enemy);
        if (mine < theirs)
        {
            return "target known strength above own";
        }

        if (!gathered.Any(ai.Queries.Carrying) || ai.Queries.LandingTroops(game, known, target, gathered) < troops)
        {
            return "not enough troops loaded";
        }

        if (mine < LaunchMargin * theirs)
        {
            return "escort check";
        }

        return "other";
    }

    /// <summary>
    /// A swarm group's decision (measurement): (a) the fleet's room is below the troops it needs (it can never launch
    /// at that target), (b) room enough but no spare troops at its base, (c) other; null when the lack of troops was
    /// not the reason.
    /// </summary>
    void RecordSwarmTroops(
        GameState game,
        AttackGroup attackGroup,
        Fleet fleet,
        StarSystem staging,
        int need,
        bool shortOfTroops,
        Claims used)
    {
        if (ai.Recorder?.TroopRoomLog is not { } decisions)
        {
            return;
        }

        int room = ai.Swarm.FleetRoom(game, fleet);
        int ships = fleet.Contents.Count(x => Family.IsCapitalShip(x.Type) && x.Existing);
        char? kind = !shortOfTroops
            ? null
            : room < need ? 'a' : ai.Swarm.SwarmSpare(game, staging, used).Count == 0 ? 'b' : 'c';
        decisions.Add(new(
            game.Day,
            fleet.Ref,
            attackGroup.Target.Ref,
            ships,
            room,
            need,
            kind,
            attackGroup.Target == ai.Swarm.Siege));
    }

    /// <summary>
    /// An own troop landing (measurement): the troops aboard the landing fleets against the target's need.
    /// </summary>
    void RecordOwnLanding(GameState game, StarSystem target, int landed, int need)
    {
        if (ai.Recorder?.TroopRoomLog is not null)
        {
            ai.Recorder.OwnLandings?.Add(new(game.Day, target.Ref, landed, need));
        }
    }

    /// <summary>
    /// The landings' outcomes (measurement): won when the target is the side's 3 days on (Inferred), else lost.
    /// </summary>
    void ResolveLandings(GameState game)
    {
        if (ai.Recorder is not { TroopRoomLog: not null, OwnLandings: { } landings })
        {
            return;
        }

        foreach (AssaultLanding? landing in landings.Where(l => l.Won is null && game.Day - l.Day >= 3))
        {
            landing.Won = game.Systems.First(s => s.Ref == landing.Target).Owner == ai.Side;
        }
    }
}
