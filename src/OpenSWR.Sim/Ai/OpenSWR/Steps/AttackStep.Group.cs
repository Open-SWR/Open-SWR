using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// One attack group's turn (landing, gathering, troops aboard, launch, patience clock), the launch rule, the bare-view landing need
/// and the landing measurement (aimatch only, no effect on play).
/// </summary>
internal sealed partial class AttackStep
{
    /// <summary>One group's turn: landing at the target, gathering its fleets, troops aboard, the launch, the patience clock.</summary>
    internal void Run(GameState game, Known k, Claims used, AttackGroup g, List<Fleet> fleets)
    {
        StarSystem target = g.Target;
        if (g.Staging is not { } staging)
        {
            return;
        }

        bool committed = ai.Queries.Fleets(game).Any(f => f.Container == target);

        // at the target: the fleets with troops aboard land them once no known enemy fleet is left; the others gather again
        var there = ai.Queries.Fleets(game).Where(f => f.Container == target && f.Usable && !f.Enroute && !used.Contains(f) && ai.Queries.Carrying(f)).OrderBy(f => f.Key).ToList();
        int landing = ai.Recorder?.TroopRoomLog is null ? 0 : ai.Queries.TroopsAboard(there); // measurement only
        bool clear = there.Count > 0 && !ai.Swarm.EnemyFleetBars(k, target);
        bool siege = g.Fleet is not null && ai.Swarm.Siege == target; // the siege target: bombard until the defence and troops are gone, then land
        if (siege && ai.Recorder?.SiegeAtTarget is { } atTarget && committed) // measurement only: why a siege decision at the target lands or not
        {
            var probe = new Command(CommandType.Assault, ai.Side) { Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))], ArgRef = target };
            int enemyShips = k.Fleets(target, ai.Enemy).Sum(f => k.Contents(f).Count(v => Family.IsCapitalShip(v.Object.Type)));
            string why = there.Count == 0 ? (ai.Queries.Fleets(game).Any(f => f.Container == target && ai.Queries.Carrying(f)) ? "fleet with troops at or bound for the target, not usable or already ordered" : "own fleets at or bound for the target carry no troops")
                : !clear ? $"enemy fleet seen ({(enemyShips == 0 ? "no known ships" : "with ships")}), assault {(Orders.Validate(game, probe) is { Success: false } r ? $"refused ({r.Category}, {r.Code})" : "valid")}"
                : ai.EnemyGarrisonSeen(k, target) ? "bombard"
                : Orders.Validate(game, probe) is { Success: false } refused ? $"assault refused ({refused.Category}, {refused.Code})" : "assault";
            atTarget[why] = atTarget.GetValueOrDefault(why) + 1;
        }
        if (siege && ai.Swarm.SiegeBombard(game, k, target, used))
        { }
        else if (clear && ai.Desk.Issue(game, new Command(CommandType.Assault, ai.Side) { Targets = [.. there.Select(f => ((GameObject)f, GroupMode.Object))], ArgRef = target }, used))
        {
            ai.RecordAge(game, "assault", target);
            RecordOwnLanding(game, target, landing, ai.Queries.AttackTroopsFor(k, target)); // measurement only
        }

        // gather
        foreach (Fleet? f in fleets.Where(f => f.Container != staging && !there.Contains(f) && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
        {
            if (!ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, staging), used) && !ai.Desk.Room)
            {
                return;
            }
        }

        // troops aboard
        var gathered = fleets.Where(f => f.Container == staging && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList();
        var ships = gathered.SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key)).ToList();
        var room = ships.ToDictionary(x => x, x => TroopRoom(game, x));
        if (g.Fleet is not null && ai.Recorder is not null)
        {
            ai.Recorder.Step = "swarm re-embark"; // measurement only
        }

        foreach (GameObject troop in g.Fleet is null ? ai.Queries.Spare(staging, used, game) : ai.Swarm.SwarmSpare(game, staging, used)) // rule 4: 2 troops stay
        {
            if (ships.FirstOrDefault(x => room[x] > 0) is { } ship && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, ship.Container!), used))
            {
                room[ship]--;
            }
        }

        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "attack loading";
        }

        int wanted = room.Values.Sum() - staging.Contents.Count(x => AiQueries.OwnTroop(x, ai.Side) && x.Enroute);
        var sources = ai.Queries.Own(game).Where(x => x != staging && !ai.Queries.AtRisk(x)).OrderBy(x => Orders.Distance(x, staging)).ThenBy(x => x.Key)
            .SelectMany(x => ai.Queries.Spare(x, used, game)).ToList();
        // the strongest spare troops of all own systems first, the nearest among equals
        foreach (GameObject? troop in sources.OrderByDescending(x => AiQueries.TroopAttack(game, x)).ToList())
        {
            if (wanted > 0 && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, staging), used))
            {
                wanted--;
            }
        }

        // launch; a target the gathered fleets stay too weak for during TargetPatienceDays is passed over for PassDays
        // swarm groups: rule 3's troops, rule 2's stale-view acceptance at the median enemy fleet
        int troops = g.Fleet is not null && fleets.Count > 0 ? ai.Swarm.SwarmTroopsFor(game, k, fleets[0], target) : ai.Queries.AttackTroopsFor(k, target);
        // Empire side: one troop takes a target the view shows bare
        bool lowered = ai.IsEmpire && troops == 2 && BareView(k, target);
        if (lowered)
        {
            troops = 1;
        }

        bool single = lowered && ai.Queries.TroopsAboard(gathered) == 1; // measurement
        // an unscouted target with no enemy fleet seen yet (median 0) waits for a look (GitHub issue 1)
        Func<List<Fleet>, bool>? accept = g.Fleet is not null && !ai.Fresh(game, target)
            ? group => ai.Swarm.SwarmStaleAccept(group.Sum(f => k.Strength(f, ai.Side))) && (ai.Swarm.MedianEnemyFleet > 0 || !ai.Unscouted(game, target)) : null;
        if (siege)
        {
            accept = group => group.Sum(f => k.Strength(f, ai.Side)) >= 1.5 * k.Strength(target, ai.Enemy); // the siege groups together
        }
        // rule 1: attack troops + requirement; with the enemy down to its last systems only the attack troops (taking the HQ system
        // destroys the HQ, holding it after matters less)
        if (siege && ai.Side == Owner.Empire && !ai.Swarm.LastReload)
        {
            troops = Math.Max(troops, ai.Swarm.SiegeTroopsFor(game, k, target));
        }

        if (Launch(game, gathered, target, k.Strength(target, ai.Enemy), f => k.Strength(f, ai.Side), used, troops, k, accept))
        {
            ai.RecordAge(game, "attack", target);
            if (siege)
            {
                ai.Recorder?.SiegeLaunches?.Add((game.Day, gathered.Sum(f => k.Strength(f, ai.Side)), k.Strength(target, ai.Enemy))); // measurement
            }

            (g.HeldSince, ai.Chat.LaunchedAt) = (null, target.Ref);
            if (ai.Recorder is not null)
            {
                ai.Recorder.AttackLaunches++; // measurement
            }

            if (single && ai.Recorder is not null)
            {
                ai.Recorder.BareSingleUses++; // measurement
            }

            if (g.Fleet is not null && fleets.Count > 0)
            {
                RecordSwarmTroops(game, g, fleets[0], staging, troops, false, used); // measurement
            }

            return;
        }
        string reason = ai.Recorder?.NoLaunchLog is null && ai.Recorder?.TroopRoomLog is null ? "" : LaunchReason(k, gathered, target, troops); // measurement
        if (ai.Recorder?.NoLaunchLog is not null)
        {
            NoLaunchWhy(game, true, reason);
        }

        if (g.Fleet is not null && fleets.Count > 0)
        {
            RecordSwarmTroops(game, g, fleets[0], staging, troops, reason == "not enough troops loaded", used); // measurement
        }

        if (gathered.Count == 0)
        {
            return; // nothing gathered: no patience clock
        }

        g.HeldSince ??= game.Day;
        if (game.Day - g.HeldSince >= TargetPatienceDays && !committed && !ai.Swarm.SweepTargets.Contains(target))
        {
            _passed[target.Ref] = game.Day + PassDays;
            _groups.Remove(g);
        }
    }

    /// <summary>
    /// The launch: the group (value >= 1.5 x <paramref name="defence"/>, a troop aboard) in one move. Refused as one order: every
    /// fleet's own move is validated first, the refused ones drop out, and the rest go only if they still meet both conditions and
    /// the day's budget covers all of them (no piecemeal launch, no lead fleet sent alone by accident).
    /// </summary>
    internal bool Launch(GameState game, List<Fleet> gathered, StarSystem target, int defence, Func<Fleet, int> value, Claims used, int troops = 1, Known? k = null,
        Func<List<Fleet>, bool>? accept = null)
    {
        bool Predicted(List<Fleet> group) => group.Sum(value) >= 1.5 * defence;
        bool Ready(List<Fleet> group) => group.Count > 0 && group.Any(ai.Queries.Carrying) && ai.Queries.TroopsAboard(group) >= troops && (accept ?? Predicted)(group);
        if (!Ready(gathered) || !ai.Desk.Room)
        {
            return false;
        }

        if (ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side) { Targets = [.. gathered.Select(f => ((GameObject)f, GroupMode.Object))], ArgRef = target }, used))
        {
            return true;
        }

        var valid = gathered.Where(f => ai.Desk.Valid(game, OrderDesk.Move(ai.Side, f, target))).ToList();
        if (!Ready(valid) || Budget - ai.Desk.Issued < valid.Count)
        {
            return false;
        }

        foreach (Fleet? f in valid)
        {
            ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, target), used);
        }

        return true;
    }

    /// <summary>The view shows the enemy system bare: no troops, defence facilities, yards or shields.</summary>
    bool BareView(Known k, StarSystem s) => !ai.EnemyGarrisonSeen(k, s) && ViewShields(k, s) == 0 && ViewYards(k, s) == 0;

    /// <summary>The troops a landing at an enemy system needs: its attack troops, one for the Empire side where the need is two and the view shows it bare.</summary>
    internal int LandingNeed(Known k, StarSystem s)
    {
        int need = ai.Queries.AttackTroopsFor(k, s);
        return ai.IsEmpire && need == 2 && BareView(k, s) ? 1 : need;
    }

    /// <summary>A send with this many troops aboard goes only because of the lowered need (measurement).</summary>
    internal bool BareSingleSend(Known k, StarSystem s, int aboard) => aboard == 1 && LandingNeed(k, s) < ai.Queries.AttackTroopsFor(k, s);

    /// <summary>The enemy shipyards, training facilities and construction yards the view shows in the system.</summary>
    int ViewYards(Known k, StarSystem s) => k.Contents(s).Count(v => v.Owner == ai.Enemy && v.In(Families.Shipyard, Families.ConstructionYard + 1));

    /// <summary>The planetary shields the view shows in a system.</summary>
    internal static int ViewShields(Known k, StarSystem s) => k.Contents(s).Count(v => Family.Of(v.Object.Type) == Families.PlanetaryShield);

    /// <summary>Records one decision's first reason a group or an idle fleet launched no assault (measurement).</summary>
    internal void NoLaunchWhy(GameState game, bool group, string reason) => ai.Recorder?.NoLaunchLog?.Add(new(game.Day, group, reason));

    /// <summary>The first reason a group's gathered fleets did not launch (measurement): gathering, strength, troops, escort, other.</summary>
    string LaunchReason(Known k, List<Fleet> gathered, StarSystem target, int troops)
    {
        if (gathered.Count == 0)
        {
            return "waiting to gather";
        }

        int mine = gathered.Sum(f => k.Strength(f, ai.Side)), theirs = k.Strength(target, ai.Enemy);
        if (mine < theirs)
        {
            return "target known strength above own";
        }

        if (!gathered.Any(ai.Queries.Carrying) || ai.Queries.TroopsAboard(gathered) < troops)
        {
            return "not enough troops loaded";
        }

        if (mine < 1.5 * theirs)
        {
            return "escort check";
        }

        return "other";
    }

    /// <summary>
    /// A swarm group's decision (measurement): (a) the fleet's room is below the troops it needs (it can never launch at that target),
    /// (b) room enough but no spare troops at its base, (c) other; null when the lack of troops was not the reason.
    /// </summary>
    void RecordSwarmTroops(GameState game, AttackGroup g, Fleet f, StarSystem staging, int need, bool shortOfTroops, Claims used)
    {
        if (ai.Recorder?.TroopRoomLog is not { } decisions)
        {
            return;
        }

        int room = ai.Swarm.FleetRoom(game, f), ships = f.Contents.Count(x => Family.IsCapitalShip(x.Type) && x.Existing);
        char? kind = !shortOfTroops ? null : room < need ? 'a' : ai.Swarm.SwarmSpare(game, staging, used).Count == 0 ? 'b' : 'c';
        decisions.Add(new(game.Day, f.Ref, g.Target.Ref, ships, room, need, kind, g.Target == ai.Swarm.Siege));
    }

    /// <summary>An own troop landing (measurement): the troops aboard the landing fleets against the target's need.</summary>
    void RecordOwnLanding(GameState game, StarSystem target, int landed, int need)
    {
        if (ai.Recorder?.TroopRoomLog is not null)
        {
            ai.Recorder.OwnLandings?.Add(new(game.Day, target.Ref, landed, need));
        }
    }

    /// <summary>The landings' outcomes (measurement): won when the target is the side's 3 days on (Inferred), else lost.</summary>
    void ResolveLandings(GameState game)
    {
        if (ai.Recorder is not { TroopRoomLog: not null, OwnLandings: { } landings })
        {
            return;
        }

        foreach (AssaultLanding? l in landings.Where(l => l.Won is null && game.Day - l.Day >= 3))
        {
            l.Won = game.Systems.First(s => s.Ref == l.Target).Owner == ai.Side;
        }
    }
}
