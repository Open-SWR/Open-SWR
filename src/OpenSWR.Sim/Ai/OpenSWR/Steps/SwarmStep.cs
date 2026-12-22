using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The swarm: one attack group per fleet idle longer than <see cref="IdleDays"/>, the nearest free target, at
/// least <see cref="SwarmTroops"/> troops, and moving on after a won assault; with the enemy down to its last systems,
/// targets within the fleet's troop room and reloads where spare troops are; fleet generals for the groups that land
/// against troops. Run by the attack after the hunt and the blockades. Views and own data only; no draws.
/// </summary>
internal sealed partial class SwarmStep(OpenSWRController ai) : IAiPersisted
{
    /// <summary>The days the HQ's last system stays the siege target after the HQ is gone.</summary>
    public const int HqRuinsDays = 90;

    /// <summary>The first day the merge acts before the late game.</summary>
    public const int EarlyMergeDay = 250;

    /// <summary>Days a fleet idles before it forms a group.</summary>
    public const int IdleDays = 10;
    /// <summary>The troops a group loads at least.</summary>
    public const int SwarmTroops = 4;
    /// <summary>The troops a taken system keeps.</summary>
    public const int SwarmGarrison = 2;
    /// <summary>The days enemy fleet strengths are remembered.</summary>
    public const int SwarmMemoryDays = 60;

    /// <summary>The most groups sharing one target.</summary>
    public const int MaxShareGroups = 2;

    /// <summary>The sweep: the most enemy systems left.</summary>
    public const int SweepSystems = 6;
    /// <summary>The sweep: the most groups on one enemy system.</summary>
    public const int SweepGroups = 3;

    /// <summary>The most enemy systems the view shows for the troop-room rules to act.</summary>
    public const int LastReloadSystems = 2;

    /// <summary>The attack groups (the attack board's list; the steps add and remove groups).</summary>
    List<AttackGroup> _groups => ai.Board.Groups;

    /// <summary>Per own fleet ref, the first decision day it was seen idle at an own system (saved).</summary>
    readonly SortedDictionary<uint, int> _idleSince = [];

    /// <summary>
    /// The known enemy fleet strengths seen per decision day, kept <see cref="SwarmMemoryDays"/> (saved).
    /// </summary>
    readonly SortedDictionary<int, List<int>> _enemyStrengths = [];

    /// <summary>This decision's targets that take several groups and are never passed over.</summary>
    internal HashSet<StarSystem> SweepTargets { get; private set; } = [];

    /// <summary>
    /// This decision's test of the Alliance's last-systems endgame for the recorder (measurement only; false while no
    /// recorder is attached).
    /// </summary>
    internal bool LastSystems { get; private set; }

    /// <summary>
    /// This decision's last-systems test: the view shows the enemy owning at most <see cref="LastReloadSystems"/>
    /// systems. Groups at the last enemy systems otherwise wait for ever at a base with no spare troops, short of the
    /// troops a landing needs.
    /// </summary>
    internal bool LastReload { get; private set; }

    /// <summary>
    /// The median known enemy fleet strength of the last <see cref="SwarmMemoryDays"/> (0 when none seen).
    /// </summary>
    internal int MedianEnemyFleet
    {
        get
        {
            var all = _enemyStrengths.Values.SelectMany(x => x).Order().ToList();
            return all.Count == 0 ? 0 : all[all.Count / 2];
        }
    }

    /// <summary>Test hook: a swarm group of one fleet.</summary>
    internal void AddSwarmGroup(StarSystem target, StarSystem staging, Fleet fleet) =>
        _groups.Add(new(target) { Staging = staging, Fleet = fleet.Ref });

    /// <summary>Test hook: the troops a swarm base gives.</summary>
    internal List<GameObject> SwarmSpareForTest(GameState game, StarSystem system) =>
        SwarmSpare(game, system, new Claims());

    /// <summary>Test hook: enemy fleet strengths seen on a day.</summary>
    internal void SawEnemyFleets(int day, params int[] strengths) => _enemyStrengths[day] = [.. strengths];

    /// <summary>
    /// A stale target (view older than <see cref="FreshDays"/>) is accepted at the median enemy fleet strength.
    /// </summary>
    internal bool SwarmStaleAccept(int strength) => strength >= MedianEnemyFleet;

    /// <summary>
    /// The troops a swarm group loads: its target's landing need (the Empire side: one troop takes a target the
    /// view shows bare), and at least <see cref="SwarmTroops"/> within its room.
    /// </summary>
    internal int SwarmTroopsFor(GameState game, Known known, Fleet fleet, StarSystem target)
    {
        // Late in the game the Empire's target takes only its attack troops, so a load can take two bare systems (with
        // known enemy troops there the attack troops already cover them).
        if (ai.IsEmpire && ai.Queries.LateGame(game))
        {
            return ai.Attacks.LandingNeed(known, target);
        }

        return Math.Max(ai.Attacks.LandingNeed(known, target), Math.Min(SwarmTroops, FleetRoom(game, fleet)));
    }

    /// <summary>
    /// The swarm: idle-day bookkeeping, one group per fleet idle longer than
    /// <see cref="IdleDays"/> with the nearest free target (ties: the higher value), the won-assault move-on (2 troops
    /// stay, Inferred: the troops beyond <see cref="SwarmGarrison"/> re-embark), the return to the nearest own base
    /// without troops; then each group's turn.
    /// </summary>
    internal void SwarmAttack(
        GameState game,
        Known known,
        Claims used,
        List<StarSystem> enemies,
        List<StarSystem> candidates,
        Func<StarSystem, StarSystem?> stage)
    {
        RememberEnemyFleets(game, known);
        // Idle days (not held by the defence: the defence steps put their fleets in used).
        var round = new SwarmRound(game, known, used, candidates, stage, ai.Queries.WarFleets(game));
        CountIdleDays(round);
        // Groups whose fleet is gone end; a won assault moves the group on from the taken system.
        _groups.RemoveAll(g => g.Fleet is not { } r || round.Fleets.All(f => f.Ref != r));
        foreach (AttackGroup? group in _groups.Where(g => !enemies.Contains(g.Target)).ToList())
        {
            if (group.Target.Owner == ai.Side)
            {
                (group.Staging, group.HeldSince) = (group.Target, null);
            }

            group.Target = null!;
        }
        round.Home = HomeSector(game, ai.Side);
        // The Alliance's last sweep: in the last-systems endgame the Empire's last-systems rules below act for it too.
        round.Sweeping = ai.IsAlliance && ai.Queries.LastSystems(game);
        round.LastSystemsRules = ai.IsEmpire || round.Sweeping;
        UpdateEndgame(round, enemies);
        // The open swarm: the groups beyond the main ones take only targets with no known enemy fleet whose attack
        // troops fit their fleet's troop room, so the main fleets alone meet the enemy's fleets.
        round.OpenSwarm = ai.IsAlliance && !round.Sweeping;
        round.MainGroups = round.OpenSwarm ? [.. ai.Doctrine.MainGroups(game, known)] : [];
        RetargetGroups(round);
        if (game.Settings.Difficulty == 2)
        {
            foreach (AttackGroup group in _groups)
            {
                TryPair(round, group);
            }
        }
        round.LineFleet = ai.IsAlliance;
        FormGroups(round);
        // Generals go only to the groups whose target holds known enemy troops, where landing troops duel and a
        // general's leadership counts; an undefended landing needs none, and the character stays free for missions.
        AssignGenerals(game, used, [.. _groups.Where(g => g.Target is { } t && ai.Queries.EnemyTroops(known, t) > 0)
            .Select(g => round.FleetOf(g))]);
        AssignAdmirals(game, known, used, round.Fleets);
        ChooseStaging(round);
        MergeCargo(round);
        RunGroups(round);
        // After the groups' turn, so the joining fleets do not use up the order budget the groups need.
        if (round.LineFleet && _groups.Count >= DoctrineService.MainFleets)
        {
            GatherMainFleets(game, used, round.Fleets);
        }
    }

    /// <summary>The memory: the known enemy fleet strengths seen today; older days beyond the memory go.</summary>
    void RememberEnemyFleets(GameState game, Known known)
    {
        _enemyStrengths[game.Day] = [.. game.Systems
            .SelectMany(s => known.Fleets(s, ai.Enemy))
            .Distinct()
            .Select(f => known.Strength(f, ai.Enemy))
            .Where(x => x > 0)];
        foreach (int day in _enemyStrengths.Keys.Where(d => game.Day - d >= SwarmMemoryDays).ToList())
        {
            _enemyStrengths.Remove(day);
        }
    }

    /// <summary>The idle days of the fleets idle at an own system; the others are forgotten.</summary>
    void CountIdleDays(SwarmRound round)
    {
        (GameState game, Claims used, List<Fleet> fleets) = (round.Game, round.Used, round.Fleets);
        foreach (uint fleetRef in _idleSince.Keys
            .Where(r => fleets.All(f => f.Ref != r
                || !(ai.Queries.Idle(game, f, used) && f.Container is StarSystem { } at && at.Owner == ai.Side)))
            .ToList())
        {
            _idleSince.Remove(fleetRef);
        }

        foreach (Fleet? fleet in fleets.Where(f =>
            ai.Queries.Idle(game, f, used) && f.Container is StarSystem { } at && at.Owner == ai.Side))
        {
            _idleSince.TryAdd(fleet.Ref, game.Day);
        }
    }

    /// <summary>This decision's endgame tests: the last systems, the sweep and the siege target.</summary>
    void UpdateEndgame(SwarmRound round, List<StarSystem> enemies)
    {
        (GameState game, Known known) = (round.Game, round.Known);
        // Measurement only: the endgame as the recorder counts it, with or without the last sweep.
        LastSystems = ai.Recorder is not null && (round.Sweeping || ai.Queries.LastSystems(game));
        if (LastSystems && ai.Recorder is not null)
        {
            ai.Recorder.SweepDecisions++;
        }
        // The Empire's sweep: late in the game, with at most SweepSystems enemy systems left and none of them defended,
        // the last targets take up to SweepGroups groups and are never passed over.
        LastReload = (ai.IsEmpire && enemies.Count <= LastReloadSystems) || round.Sweeping;
        bool Bare(StarSystem system) =>
            !ai.Queries.EnemyGarrisonSeen(known, system) && AttackStep.ViewShields(known, system) == 0;
        bool sweep = ai.IsEmpire
            && ai.Queries.LateGame(game)
            && enemies.Count > 0
            && enemies.Count <= SweepSystems
            && enemies.All(Bare);
        // The last sweep takes every known enemy system, defended or not.
        sweep = sweep || (round.Sweeping && enemies.Count > 0);
        SweepTargets = sweep ? [.. enemies] : [];
        // With the enemy down to its last systems, only targets whose attack troops fit the fleet's troop room.
        Siege = ai.IsEmpire ? UpdateSiegeTarget(game) : null;
        // With no siege target and the view showing one enemy system left, that system is the siege target: the groups
        // gather at one staging system and launch together, strong enough for the defence left there.
        if (Siege is null && LastReload && enemies.Count == 1)
        {
            Siege = enemies[0];
        }

        if (Siege is not null && ai.Recorder is not null)
        {
            // Measurement.
            ai.Recorder.SiegeDays++;
        }

        if (ai.IsEmpire)
        {
            // The groups follow the siege target.
            FollowSiege(round, SiegePassed(game) ? null : Siege);
        }
    }

    bool ExposedShipyard(SwarmRound round, StarSystem system) =>
        round.Game.Settings.Difficulty is 1 or 2
        && ai.Queries.FreshDefenses(round.Game, system)
        && round.Known.Contents(system).Any(v => v.Owner == ai.Enemy && Family.Of(v.Object.Type) == Families.Shipyard)
        && !round.Known.HasFleets(system, ai.Enemy)
        && !ai.Queries.EnemyGarrisonSeen(round.Known, system)
        && round.Known.Strength(system, ai.Enemy) == 0;

    /// <summary>
    /// The nearest free target for a fleet at a system: the siege target in its reach; else the nearest candidate with
    /// room for another group (an extra group: also no known enemy fleet and its attack troops fit the troop room).
    /// </summary>
    StarSystem? Nearest(SwarmRound round, StarSystem from, Fleet fleet, bool extra = false)
    {
        (GameState game, Known known) = (round.Game, round.Known);
        return SiegeReach(game, from)
            ? Siege
            : (round.Candidates
                .Where(c => _groups.Count(g => g.Target == c) < (SweepTargets.Contains(c) ? SweepGroups : 1)
                    && (!LastReload || FitsRoom(game, known, fleet, c))
                    && (!extra || (!known.HasFleets(c, ai.Enemy) && FitsRoom(game, known, fleet, c))))
                .OrderBy(c => Orders.Distance(from, c))
                .ThenByDescending(c => ExposedShipyard(round, c))
                .ThenByDescending(c => ai.SystemValues.Value(game, c, round.Home))
                .ThenBy(c => c.Key)
                .FirstOrDefault()
                ?? (round.LastSystemsRules ? Shared(round, from, fleet) : null));
    }

    /// <summary>
    /// With no free target, a fleet whose troop room fits a target may share it with at most one group whose fleets do
    /// not.
    /// </summary>
    StarSystem? Shared(SwarmRound round, StarSystem from, Fleet fleet)
    {
        (GameState game, Known known) = (round.Game, round.Known);
        return round.Candidates
            .Where(c => FitsRoom(game, known, fleet, c)
                && _groups.Count(g => g.Target == c) < MaxShareGroups
                && _groups.Count(g => g.Target == c) > 0
                && _groups.Where(g => g.Target == c)
                    .All(g => round.FleetOrNull(g) is not { } holder
                        || !FitsRoom(game, known, holder, c)))
            .OrderBy(c => Orders.Distance(from, c))
            .ThenByDescending(c => ExposedShipyard(round, c))
            .ThenBy(c => c.Key)
            .FirstOrDefault();
    }

    /// <summary>
    /// The groups' targets: the siege target for the groups in its reach, a target the fleet fits for the groups that
    /// never could carry theirs, the nearest free target for the groups without one (none: the group ends).
    /// </summary>
    void RetargetGroups(SwarmRound round)
    {
        (GameState game, Known known) = (round.Game, round.Known);
        // A group not yet at or on the way to its target, in reach of the siege target, takes it.
        if (Siege is { } siege)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target is not null && g.Target != siege))
            {
                if (round.FleetOf(group) is { Enroute: false, Container: StarSystem from }
                    && from != group.Target
                    && SiegeReach(game, from))
                {
                    group.Target = siege;
                }
            }
        }
        // Empire side and the last sweep: a group whose fleet's troop room can never carry its target's attack troops,
        // with no own fleet at or bound for it, takes the nearest free target its fleet fits that has no known enemy
        // troops (a landing on no defenders always takes it).
        if (round.LastSystemsRules)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target is not null && g.Target != Siege).ToList())
            {
                if (round.FleetOf(group) is { Enroute: false, Container: StarSystem from } fleet
                    && from == group.Staging
                    && !FitsRoom(game, known, fleet, group.Target)
                    && round.Fleets.All(x => x.Container != group.Target)
                    && round.Candidates
                        .Where(c => c != group.Target
                            && _groups.All(o => o.Target != c)
                            && ai.Queries.EnemyTroops(known, c) == 0
                            && FitsRoom(game, known, fleet, c))
                        .OrderBy(c => Orders.Distance(from, c))
                        .ThenByDescending(c => ExposedShipyard(round, c))
                        .ThenBy(c => c.Key)
                        .FirstOrDefault() is { } empty)
                {
                    (group.Target, group.HeldSince) = (empty, null);
                }
            }
        }

        foreach (AttackGroup? group in _groups.Where(g => g.Target is null).ToList())
        {
            Fleet fleet = round.FleetOf(group);
            if ((fleet.Container as StarSystem ?? group.Staging) is { } from
                && Nearest(round, from, fleet, round.OpenSwarm && !round.MainGroups.Contains(group)) is { } next)
            {
                group.Target = next;
            }
            else
            {
                _groups.Remove(group);
            }
        }
    }

    /// <summary>New groups for the fleets idle past <see cref="IdleDays"/>.</summary>
    void FormGroups(SwarmRound round)
    {
        GameState game = round.Game;
        bool dominant = round.OpenSwarm && ai.Queries.Dominant(game);
        foreach (Fleet? fleet in round.Fleets
            .Where(f => _idleSince.TryGetValue(f.Ref, out int since)
                && game.Day - since > IdleDays)
            .OrderBy(f => f.Key))
        {
            if (ai.Board.Assigned(fleet))
            {
                continue;
            }
            // The last sweep sends every idle fleet: the last systems need more groups than the main fleets. So does
            // the open swarm while the side dominates, as extra groups.
            bool beyondMain = round.LineFleet && !round.Sweeping && _groups.Count >= DoctrineService.MainFleets;
            if (beyondMain && !dominant)
            {
                break;
            }

            if (Nearest(round, (StarSystem)fleet.Container!, fleet, beyondMain) is not { } target)
            {
                ai.Attacks.NoLaunchWhy(game, false, NoTargetWhy(round, beyondMain));
                continue;
            }
            var group = new AttackGroup(target) { Staging = (StarSystem)fleet.Container!, Fleet = fleet.Ref };
            _groups.Add(group);
            if (game.Settings.Difficulty == 2)
            {
                TryPair(round, group);
            }
        }
    }

    /// <summary>Why an idle fleet found no target for a new group (measurement).</summary>
    string NoTargetWhy(SwarmRound round, bool beyondMain)
    {
        if (round.Candidates.Count == 0)
        {
            return "no target in reach";
        }

        if (beyondMain)
        {
            return "no open target for an extra group";
        }

        return LastReload && round.Candidates.Any(c => _groups.All(g => g.Target != c))
            ? "no target fits room"
            : "target taken by another group";
    }

    /// <summary>
    /// The groups' staging systems: a reload base or the nearest own base with spare troops for a group without
    /// troops; the siege groups' common staging system.
    /// </summary>
    void ChooseStaging(SwarmRound round)
    {
        (GameState game, Known known, Claims used) = (round.Game, round.Known, round.Used);
        // A group without troops aboard and none spare at its base returns to the nearest own base.
        foreach (AttackGroup group in _groups)
        {
            if (group.Partner is not null)
            {
                continue;
            }
            Fleet fleet = round.FleetOf(group);
            // With the enemy down to its last systems, a short group with no spare at its base reloads where the spare
            // troops are.
            if (LastReload
                && fleet.Container == group.Staging
                && ReloadBase(game, known, group, fleet, used) is { } reload)
            {
                group.Staging = reload;
            }
            else if (fleet.Container == group.Staging
                && !ai.Queries.Carrying(fleet)
                && group.Staging is { } staging
                && SwarmSpare(game, staging, used).Count == 0
                && round.Stage(group.Target) is { } back
                && back != staging)
            {
                group.Staging = back;
            }
        }
        // The siege groups share one staging system and gather there.
        if (Siege is { } sieged && round.Stage(sieged) is { } common)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target == sieged))
            {
                group.Staging = common;
                // With the enemy down to its last systems, a siege group short of troops with none spare at the common
                // staging system reloads where the spare troops are.
                if (LastReload
                    && round.FleetOrNull(group) is { Enroute: false } waiting
                    && waiting.Container == common
                    && ReloadBase(game, known, group, waiting, used) is { } reload)
                {
                    group.Staging = reload;
                }

                if (group.Fleet is { } joined)
                {
                    // Measurement.
                    ai.Recorder?.SiegeJoined?.Add((joined, sieged.Ref));
                }
            }
        }
    }

    /// <summary>
    /// Empire side: late in the game a group waiting at its staging system whose fleet lacks the troop room for its
    /// target takes the ships, fighters and troops of other idle own fleets there that lead no group, until the room
    /// fits; the same before the late game, from <see cref="EarlyMergeDay"/>, but only fleets already idle past
    /// <see cref="IdleDays"/> give their cargo.
    /// </summary>
    void MergeCargo(SwarmRound round)
    {
        (GameState game, Known known, Claims used) = (round.Game, round.Known, round.Used);
        bool earlyMerge = round.LastSystemsRules && !ai.Queries.LateGame(game) && game.Day >= EarlyMergeDay;
        if (!((round.LastSystemsRules && ai.Queries.LateGame(game)) || earlyMerge))
        {
            return;
        }

        foreach (AttackGroup? group in _groups.Where(g =>
            g.Target is not null && g.Target != Siege && g.Partner is null))
        {
            if (round.FleetOf(group) is not { Enroute: false } host
                || host.Container != group.Staging
                || FitsRoom(game, known, host, group.Target))
            {
                continue;
            }

            int room = FleetRoom(game, host);
            int need = ai.Queries.AttackTroopsFor(known, group.Target);
            foreach (Fleet? donor in round.Fleets
                .Where(d => d != host
                    && d.Container == host.Container
                    && ai.Queries.Idle(game, d, used)
                    && !ai.Board.Assigned(d)
                    && (!earlyMerge
                        || (_idleSince.TryGetValue(d.Ref, out int idleFrom) && game.Day - idleFrom > IdleDays)))
                .OrderBy(d => d.Key)
                .ToList())
            {
                if (room >= need)
                {
                    break;
                }

                if (HandOverCargo(game, donor, host, used))
                {
                    room += FleetRoom(game, donor);
                }
            }
        }
    }

    /// <summary>
    /// The fleet's ships, fighters and troops (its existing cargo not on the way, characters left out) move into the
    /// host fleet in one order; false when there is none or the order is refused.
    /// </summary>
    bool HandOverCargo(GameState game, Fleet fleet, Fleet host, Claims used)
    {
        var cargo = fleet.Contents.Where(x => x is not Character && x.Existing && !x.Enroute).ToList();
        return cargo.Count > 0 && ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side)
        {
            Targets = [.. cargo.Select(x => (x, GroupMode.Object))],
            ArgRef = host,
        }, used);
    }

    /// <summary>Each group's turn; the siege target runs once, with every siege group's fleet.</summary>
    void RunGroups(SwarmRound round)
    {
        bool siegeRun = false;
        foreach (AttackGroup? group in _groups.ToList())
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            if (round.Game.Settings.Difficulty == 2 && !_groups.Contains(group))
            {
                continue;
            }

            bool siegeGroup = Siege is { } at && group.Target == at;
            if (siegeGroup && siegeRun)
            {
                continue;
            }

            siegeRun |= siegeGroup;
            if (round.Game.Settings.Difficulty == 2 && !siegeGroup)
            {
                Fleet lead = round.FleetOf(group);
                if (group.Partner is { } partner)
                {
                    RunPair(round, group, lead, round.FleetByRef(partner));
                    continue;
                }
                if (PendingMove(round.Game, lead) is not null)
                {
                    continue;
                }
            }
            ai.Attacks.Run(round.Game, round.Known, round.Used, group, siegeGroup
                ? [.. _groups.Where(x => x.Target == group.Target).Select(x => round.FleetOf(x))]
                : [round.FleetOf(group)]);
        }
    }

    /// <summary>
    /// One swarm turn's inputs: the decision's game, views, claims, candidate targets and staging rule, the own fleets
    /// with a capital ship (the list does not change during the step) and the switches set at its start.
    /// </summary>
    sealed class SwarmRound
    {
        /// <summary>The groups look up their fleets many times.</summary>
        readonly Dictionary<uint, Fleet> _fleetByRef = [];

        public SwarmRound(
            GameState game,
            Known known,
            Claims used,
            List<StarSystem> candidates,
            Func<StarSystem, StarSystem?> stage,
            List<Fleet> fleets)
        {
            (Game, Known, Used, Candidates, Stage, Fleets) = (game, known, used, candidates, stage, fleets);
            foreach (Fleet f in fleets)
            {
                _fleetByRef.TryAdd(f.Ref, f);
            }
        }

        public GameState Game { get; }
        public Known Known { get; }
        public Claims Used { get; }
        public List<StarSystem> Candidates { get; }
        public Func<StarSystem, StarSystem?> Stage { get; }
        public List<Fleet> Fleets { get; }

        /// <summary>The side's home sector, for the target values.</summary>
        public Sector? Home { get; set; }

        /// <summary>The Alliance's last sweep acts this decision.</summary>
        public bool Sweeping { get; set; }

        /// <summary>
        /// The Empire side, or the last sweep: the last-systems rules (shared targets, retargets, merges) act.
        /// </summary>
        public bool LastSystemsRules { get; set; }

        /// <summary>The open swarm acts this decision.</summary>
        public bool OpenSwarm { get; set; }

        /// <summary>The main groups of the open swarm (empty without it).</summary>
        public HashSet<AttackGroup> MainGroups { get; set; } = [];

        /// <summary>The line fleet acts this decision.</summary>
        public bool LineFleet { get; set; }

        public Fleet FleetOf(AttackGroup group) => _fleetByRef[group.Fleet!.Value];
        public Fleet? FleetByRef(uint fleetRef) => _fleetByRef.GetValueOrDefault(fleetRef);

        public Fleet? FleetOrNull(AttackGroup group) =>
            group.Fleet is { } fleetRef ? FleetByRef(fleetRef) : null;
    }

    /// <summary>
    /// The own troops at a swarm base beyond <see cref="SwarmGarrison"/> (and the system's own keep).
    /// </summary>
    internal List<GameObject> SwarmSpare(GameState game, StarSystem system, Claims used) =>
        ai.Queries.BeyondKeep(
            system,
            used,
            Math.Max(ai.Queries.Keep(system), SwarmGarrison),
            AiQueries.LeavingForAssault(game, ai.Queries.ReadyTroops(system, used)));

    /// <summary>The target's attack troops fit the fleet's troop room.</summary>
    internal bool FitsRoom(GameState game, Known known, Fleet fleet, StarSystem target) =>
        ai.Queries.AttackTroopsFor(known, target) <= FleetRoom(game, fleet);

    /// <summary>
    /// For a group short of troops with no spare at its base, the nearest own system whose spare troops cover
    /// what it lacks (null: none, keep today's behaviour). Lack = the group's troops - the troops aboard its fleet.
    /// </summary>
    internal StarSystem? ReloadBase(GameState game, Known known, AttackGroup group, Fleet fleet, Claims used)
    {
        if (group.Staging is not { } staging || SwarmSpare(game, staging, used).Count > 0)
        {
            return null;
        }

        int lack = SwarmTroopsFor(game, known, fleet, group.Target) - ai.Queries.TroopsAboard([fleet]);
        if (lack <= 0)
        {
            return null;
        }

        return ai.Queries.Own(game)
            .Where(x => x != staging && SwarmSpare(game, x, used).Count >= lack)
            .OrderBy(x => Orders.Distance(staging, x))
            .ThenBy(x => x.Key)
            .FirstOrDefault();
    }

    /// <summary>A fleet's troop room: the troop capacity of its existing capital ships.</summary>
    internal int FleetRoom(GameState game, Fleet fleet) => fleet.Contents
        .Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
        .Sum(x => (int)(game.Definitions.CapitalShip(x.Type)?.TroopCapacity ?? 0));

    /// <summary>The fleet carries an own general aboard one of its capital ships.</summary>
    internal static bool HasGeneral(Fleet fleet) =>
        Combat.Commander(fleet, (StarSystem)fleet.Container!, CommandKind.General) is not null;

    /// <summary>
    /// A free minor character that can be a general and whose leadership is not below its diplomacy and espionage.
    /// </summary>
    bool GeneralCandidate(GameState game, Character character, Claims used)
    {
        if (!ai.Queries.Free(character, used) || !CanBeGeneral(character))
        {
            return false;
        }

        int lead = Missions.Enhanced(game, character, SkillIndex.Leadership);
        return lead >= Missions.Enhanced(game, character, SkillIndex.Diplomacy)
            && lead >= Missions.Enhanced(game, character, SkillIndex.Espionage);
    }

    /// <summary>
    /// Each attack group fleet at a system without a general takes the nearest free general candidate, made general
    /// once aboard.
    /// </summary>
    internal void AssignGenerals(GameState game, Claims used, List<Fleet> fleets)
    {
        // A bombard admiral aboard is no general on its way: the fleet still takes a general.
        bool admirals = ai.IsAlliance;
        AssignCommander(
            game,
            used,
            fleets.Where(f => !f.Enroute && f.Container is StarSystem && !HasGeneral(f)),
            c => CanBeGeneral(c) && !(admirals && c.CommandKind == CommandKind.Admiral),
            c => GeneralCandidate(game, c, used),
            c => ai.Desk.Issue(
                game,
                new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(c, GroupMode.Object)] },
                used));
    }

    /// <summary>
    /// Each fleet, in key order, takes a commander: a candidate already aboard one of its capital ships (arrived, or
    /// still on its way: only an arrived one is made commander now), else the nearest free candidate, the best leader
    /// first, moved aboard its first usable capital ship and made commander once there.
    /// </summary>
    void AssignCommander(
        GameState game,
        Claims used,
        IEnumerable<Fleet> fleets,
        Func<Character, bool> aboardFits,
        Func<Character, bool> candidate,
        Action<Character> make)
    {
        foreach (Fleet fleet in fleets.Distinct().OrderBy(f => f.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            var at = (StarSystem)fleet.Container!;
            if (fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault()
                is not { } ship)
            {
                continue;
            }

            var aboard = fleet.Contents
                .Where(x => Family.IsCapitalShip(x.Type))
                .SelectMany(x => x.Contents)
                .OfType<Character>()
                .Where(c => c.Owner == ai.Side && c.Existing && aboardFits(c))
                .ToList();
            if (aboard.Count > 0)
            {
                if (aboard.FirstOrDefault(c => !c.Enroute && candidate(c)) is { } ready)
                {
                    make(ready);
                }

                continue;
            }
            Character? pick = game.Characters
                .Where(candidate)
                .OrderBy(c => Orders.Distance((StarSystem)Missions.Location(c)!, at))
                .ThenByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership))
                .ThenBy(c => c.Key)
                .FirstOrDefault();
            if (pick is null || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, pick, ship), used))
            {
                continue;
            }

            if (Missions.Location(pick) == at)
            {
                make(pick);
            }
        }
    }

    /// <summary>The fleet carries an own admiral aboard one of its capital ships.</summary>
    internal static bool HasAdmiral(Fleet fleet) =>
        Combat.Commander(fleet, (StarSystem)fleet.Container!, CommandKind.Admiral) is not null;

    /// <summary>A free minor character with no command post that can be an admiral.</summary>
    bool AdmiralCandidate(Character character, Claims used) =>
        ai.Queries.Free(character, used) && CanBeAdmiral(character);

    /// <summary>A minor character (or special force) that can be a general.</summary>
    static bool CanBeGeneral(Character character) =>
        character.Definition.CanBeGeneral != 0 && Family.Of(character.Type) >= Families.MinorCharacter;

    /// <summary>A minor character (or special force) with no command post that can be an admiral.</summary>
    static bool CanBeAdmiral(Character character) =>
        character.CommandKind == CommandKind.None
        && character.Definition.CanBeAdmiral != 0
        && Family.Of(character.Type) >= Families.MinorCharacter;

    /// <summary>
    /// Bombard admirals (Alliance, while the side dominates): each attack group fleet with bombardment whose target the
    /// view shows with an enemy planetary shield and that has no admiral takes the nearest free admiral candidate, the
    /// best leader first, made admiral once aboard. The admiral multiplies the fleet's bombardment by its leadership,
    /// and a bombardment at or below the shields does no damage. The admiral keeps the post.
    /// </summary>
    internal void AssignAdmirals(GameState game, Known known, Claims used, List<Fleet> fleets)
    {
        if (!ai.IsAlliance || !ai.Queries.Dominant(game))
        {
            return;
        }

        AssignCommander(
            game,
            used,
            _groups
                .Where(g => known.Contents(g.Target)
                    .Any(v => v.Owner == ai.Enemy && v.In(Families.PlanetaryShield, Families.DeathStarShield)))
                .Select(g => fleets.FirstOrDefault(f => f.Ref == g.Fleet))
                .OfType<Fleet>()
                .Where(f => !f.Enroute
                    && f.Container is StarSystem
                    && !HasAdmiral(f)
                    && Combat.FleetBombard(game, f) > 0),
            CanBeAdmiral,
            c => AdmiralCandidate(c, used),
            c => MakeAdmiral(game, c, used));
    }

    /// <summary>Orders the character's admiral post and counts it.</summary>
    void MakeAdmiral(GameState game, Character character, Claims used)
    {
        if (ai.Desk.Issue(
            game,
            new Command(CommandType.MakeAdmiral, ai.Side) { Targets = [(character, GroupMode.Object)] },
            used))
        {
            if (ai.Recorder is not null)
            {
                ai.Recorder.BombardAdmiralPosts++;
            }
        }
    }

    /// <summary>Writes the idle days and the enemy fleet strengths ("idleSince", "enemyStrengths").</summary>
    public void Save(JsonObject json)
    {
        if (_idleSince.Count > 0)
        {
            json["idleSince"] =
                new JsonArray([.. _idleSince.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }

        if (_enemyStrengths.Count > 0)
        {
            json["enemyStrengths"] = new JsonArray([.. _enemyStrengths
                .Select(e => (JsonNode)new JsonArray([e.Key, .. e.Value.Select(v => (JsonNode)v)]))]);
        }
    }

    /// <summary>Restores <see cref="Save"/>.</summary>
    public void Load(GameState game, JsonObject json)
    {
        if (json["idleSince"] is JsonArray idle)
        {
            foreach (JsonNode? e in idle)
            {
                _idleSince[(uint)e![0]!] = (int)e[1]!;
            }
        }

        if (json["enemyStrengths"] is JsonArray strengths)
        {
            foreach (JsonNode? e in strengths)
            {
                _enemyStrengths[(int)e![0]!] = [.. e.AsArray().Skip(1).Select(v => (int)v!)];
            }
        }
    }
}
