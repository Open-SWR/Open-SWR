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

        bool committed = CommittedAt(game, target);
        (List<Fleet> there, bool siege) = LandAtTarget(game, known, used, target, committed);
        if (game.Settings.Difficulty == 2 && Passed(target))
        {
            return;
        }
        if (game.Settings.Difficulty == 2 && !ai.Queries.FreshDefenses(game, target)
            && fleets.Any(f => f.Container != target && ai.Queries.Idle(game, f, used)))
        {
            if (ai.Desk.Room && !ai.CharacterMissions.ScoutAssault(game, known, used, target))
            {
                PassAssault(game, target);
            }
            return;
        }
        if (!Gather(game, used, fleets, staging, there))
        {
            return;
        }

        List<Fleet> gathered = LoadTroops(game, used, fleets, staging);
        if (TryLaunch(game, known, used, attackGroup, fleets, staging, gathered, siege, out int troops))
        {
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

        if (fleets.Count > 0)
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
            && !ai.Swarm.SweepTargets.Contains(target))
        {
            _passed[target.Ref] = game.Day + PassDays;
            Groups.Remove(attackGroup);
        }
    }

    bool CommittedAt(GameState game, StarSystem target) =>
        ai.Queries.Fleets(game).Any(f => f.Container == target);

    /// <summary>
    /// At the target: the fleets with troops aboard land them once no known enemy fleet is left (the siege target
    /// is bombarded first); returns those fleets and whether the target is the siege target.
    /// </summary>
    (List<Fleet> There, bool Siege) LandAtTarget(
        GameState game, Known known, Claims used, StarSystem target, bool committed)
    {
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
        bool siege = ai.Swarm.Siege == target;
        // A second planning pass can run before the first landing or bombardment is dispatched.
        if (game.Settings.Difficulty == 2 && ai.Outbox.Concat(game.Clock.PendingCommands).Any(c =>
            c.Side == ai.Side && c.ArgRef == target && (c.Type == CommandType.Assault || c.Type.IsBombard())))
        {
            return (there, siege);
        }
        // Measurement only: why a siege decision at the target lands or not.
        if (siege && ai.Recorder?.SiegeAtTarget is { } atTarget && committed)
        {
            string why = SiegeAtTargetWhy(game, known, target, there, clear);
            atTarget[why] = atTarget.GetValueOrDefault(why) + 1;
        }
        void Land()
        {
            if (!clear || !ai.Desk.Issue(game, new Command(CommandType.Assault, ai.Side)
            {
                Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = target,
            }, used))
            {
                return;
            }

            ai.Queries.RecordAge(game, "assault", target);
            // Measurement only.
            RecordOwnLanding(game, target, landing, ai.Queries.AttackTroopsFor(known, target));
            if (ai.Swarm.LastSystems && ai.Recorder is not null)
            {
                ai.Recorder.SweepLandings++;
            }
        }

        if (!(siege && ai.Swarm.SiegeBombard(game, known, target, used)))
        {
            Land();
        }

        return (there, siege);
    }

    internal void PassAssault(GameState game, StarSystem target)
    {
        if (Groups.Any(g => g.Target == target) && !Passed(target))
        {
            _passed[target.Ref] = game.Day + PassDays;
            // Keep the existing saved group responsible for fleets already bound for this target.
            var committed = ai.Queries.Fleets(game).Where(f => f.Container == target).Select(f => f.Ref).ToHashSet();
            Groups.RemoveAll(g => g.Target == target && (g.Fleet is not { } fleet || !committed.Contains(fleet)));
        }
    }

    internal bool Passed(StarSystem target) => _passed.ContainsKey(target.Ref);

    /// <summary>
    /// The group's idle fleets elsewhere gather at the staging system; false when the day's budget ran out.
    /// </summary>
    bool Gather(GameState game, Claims used, List<Fleet> fleets, StarSystem staging, List<Fleet> there)
    {
        foreach (Fleet? fleet in fleets
            .Where(f => f.Container != staging && !there.Contains(f) && ai.Queries.Idle(game, f, used))
            .OrderBy(f => f.Key)
            .ToList())
        {
            if (!ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, staging), used) && !ai.Desk.Room)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Troops aboard the gathered fleets: the swarm base's spare troops embark, and spare troops of other own systems
    /// move to the staging system for the room left; returns the gathered fleets.
    /// </summary>
    List<Fleet> LoadTroops(GameState game, Claims used, List<Fleet> fleets, StarSystem staging)
    {
        var gathered = fleets
            .Where(f => f.Container == staging && ai.Queries.Idle(game, f, used))
            .OrderBy(f => f.Key)
            .ToList();
        var ships = gathered
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key))
            .ToList();
        var room = ships.ToDictionary(x => x, x => AiQueries.TroopRoom(game, x));
        if (ai.Recorder is not null)
        {
            // Measurement only.
            ai.Recorder.Step = "swarm re-embark";
        }

        // The swarm garrison of 2 troops stays.
        foreach (GameObject troop in ai.Swarm.SwarmSpare(game, staging, used))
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
        if (wanted > 0)
        {
            var sources = ai.Queries.Own(game)
                .Where(x => x != staging && !ai.Queries.AtRisk(x))
                .OrderBy(x => Orders.Distance(x, staging))
                .ThenBy(x => x.Key)
                .SelectMany(x => ai.Queries.AssaultSpare(game, x, used))
                .ToList();
            // The strongest spare troops of all own systems first, the nearest among equals.
            foreach (GameObject? troop in sources.OrderByDescending(x => AiQueries.TroopAttack(game, x)).ToList())
            {
                if (wanted > 0 && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, staging), used))
                {
                    wanted--;
                }
            }
        }

        return gathered;
    }

    /// <summary>
    /// The launch of the gathered fleets with their troops (<paramref name="troops"/>: the troops the launch asks
    /// for); true when launched.
    /// </summary>
    bool TryLaunch(
        GameState game,
        Known known,
        Claims used,
        AttackGroup attackGroup,
        List<Fleet> fleets,
        StarSystem staging,
        List<Fleet> gathered,
        bool siege,
        out int troops)
    {
        StarSystem target = attackGroup.Target;
        // Launch; a target the gathered fleets stay too weak for during TargetPatienceDays is passed over for PassDays.
        // Swarm groups: the swarm's troops, and a stale view accepted at the median enemy fleet.
        troops = fleets.Count > 0
            ? ai.Swarm.SwarmTroopsFor(game, known, fleets[0], target)
            : LandingNeed(known, target);
        // Measurement.
        bool single = troops == 1 && BareSingleSend(known, target, ai.Queries.TroopsAboard(gathered));
        // An unscouted target with no enemy fleet seen yet (median 0) waits for a look.
        Func<List<Fleet>, bool>? accept = !ai.Queries.Fresh(game, target)
            ? group => AcceptStale(game, target, group.Sum(f => known.Strength(f, ai.Side)))
            : null;
        if (siege)
        {
            // The siege groups together.
            accept = group =>
                group.Sum(f => known.Strength(f, ai.Side)) >= LaunchMargin * known.Strength(target, ai.Enemy);
        }
        // Siege troops: attack troops + requirement; with the enemy down to its last systems only the attack troops (taking
        // the HQ system destroys the HQ, holding it after matters less).
        if (siege && ai.Side == Owner.Empire && !ai.Swarm.LastReload)
        {
            troops = Math.Max(troops, ai.Swarm.SiegeTroopsFor(game, known, target));
        }

        if (!Launch(
            game,
            gathered,
            target,
            known.Strength(target, ai.Enemy),
            f => known.Strength(f, ai.Side),
            used,
            troops,
            accept,
            jointOnly: attackGroup.Partner is not null))
        {
            return false;
        }

        ai.Queries.RecordAge(game, "attack", target);
        if (siege)
        {
            // Measurement.
            ai.Recorder?.SiegeLaunches?.Add(
                (game.Day, gathered.Sum(f => known.Strength(f, ai.Side)), known.Strength(target, ai.Enemy)));
        }

        (attackGroup.HeldSince, ai.Chat.LaunchedAt) = (null, target.Ref);
        attackGroup.Partner = null;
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

        if (fleets.Count > 0)
        {
            // Measurement.
            RecordSwarmTroops(game, attackGroup, fleets[0], staging, troops, false, used);
        }

        return true;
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
        Func<List<Fleet>, bool>? accept = null,
        bool jointOnly = false)
    {
        bool Predicted(List<Fleet> group) => group.Sum(value) >= LaunchMargin * defence;
        bool Ready(List<Fleet> group) => group.Count > 0
            && HasLaunchTroops(group, troops)
            && (accept ?? Predicted)(group);
        if ((jointOnly && gathered.Count != 2) || !Ready(gathered) || !ai.Desk.Room)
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

        if (jointOnly)
        {
            return false;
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

    bool HasLaunchTroops(List<Fleet> fleets, int troops) =>
        fleets.Any(ai.Queries.Carrying) && ai.Queries.TroopsAboard(fleets) >= troops;

    bool AcceptStale(GameState game, StarSystem target, int strength) =>
        ai.Swarm.SwarmStaleAccept(strength)
        && (ai.Swarm.MedianEnemyFleet > 0 || !ai.Queries.Unscouted(game, target));

    internal bool CanLaunchSolo(GameState game, Known known, Fleet fleet, StarSystem target, double required)
    {
        int strength = known.Strength(fleet, ai.Side);
        return strength >= required
            && HasLaunchTroops([fleet], ai.Swarm.SwarmTroopsFor(game, known, fleet, target))
            && (ai.Queries.Fresh(game, target) || AcceptStale(game, target, strength))
            && ai.Desk.Valid(game, OrderDesk.Move(ai.Side, fleet, target));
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
    /// Why a siege decision at the target lands or not (measurement only): validates the assault directly, so no
    /// refusal is remembered.
    /// </summary>
    string SiegeAtTargetWhy(GameState game, Known known, StarSystem target, List<Fleet> there, bool clear)
    {
        var probe = new Command(CommandType.Assault, ai.Side)
        {
            Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))],
            ArgRef = target,
        };
        int enemyShips = known.Fleets(target, ai.Enemy)
            .Sum(f => known.Contents(f).Count(v => Family.IsCapitalShip(v.Object.Type)));
        return there.Count == 0
            ? (ai.Queries.Fleets(game).Any(f => f.Container == target && ai.Queries.Carrying(f))
                ? "fleet with troops at or bound for the target, not usable or already ordered"
                : "own fleets at or bound for the target carry no troops")
            : !clear
                ? $"enemy fleet seen ({(enemyShips == 0 ? "no known ships" : "with ships")}), assault {(
                    Orders.Validate(game, probe) is { Success: false } r
                        ? $"refused ({r.Category}, {r.Code})"
                        : "valid")}"
            : ai.Queries.EnemyGarrisonSeen(known, target) ? "bombard"
            : Orders.Validate(game, probe) is { Success: false } refused
                ? $"assault refused ({refused.Category}, {refused.Code})"
                : "assault";
    }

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

        if (!gathered.Any(ai.Queries.Carrying) || ai.Queries.TroopsAboard(gathered) < troops)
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
    /// The landings' outcomes (measurement): won when the target is the side's 3 days on, else lost.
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
