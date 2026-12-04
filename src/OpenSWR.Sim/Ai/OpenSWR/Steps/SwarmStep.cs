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

    /// <summary>
    /// Days a fleet idles before it forms a group, the troops a group loads at least, the troops a taken system keeps,
    /// and the days enemy fleet strengths are remembered.
    /// </summary>
    public const int IdleDays = 10;
    /// <summary>
    /// Days a fleet idles before it forms a group, the troops a group loads at least, the troops a taken system keeps,
    /// and the days enemy fleet strengths are remembered.
    /// </summary>
    public const int SwarmTroops = 4;
    /// <summary>
    /// Days a fleet idles before it forms a group, the troops a group loads at least, the troops a taken system keeps,
    /// and the days enemy fleet strengths are remembered.
    /// </summary>
    public const int SwarmGarrison = 2;
    /// <summary>
    /// Days a fleet idles before it forms a group, the troops a group loads at least, the troops a taken system keeps,
    /// and the days enemy fleet strengths are remembered.
    /// </summary>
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

    /// <summary>Rule 1: per own fleet ref, the first decision day it was seen idle at an own system (saved).</summary>
    readonly SortedDictionary<uint, int> _idleSince = [];

    /// <summary>
    /// Rule 2: the known enemy fleet strengths seen per decision day, kept <see cref="SwarmMemoryDays"/> (saved).
    /// </summary>
    readonly SortedDictionary<int, List<int>> _enemyStrengths = [];

    /// <summary>This decision's sweep test.</summary>
    bool _sweep;

    /// <summary>This decision's targets that take several groups and are never passed over.</summary>
    HashSet<StarSystem> _sweepTargets = [];

    /// <summary>
    /// This decision's test (the view shows the enemy owning at most LastReloadSystems systems). Groups at the last
    /// enemy systems otherwise wait for ever at a base with no spare troops, short of the troops a landing needs.
    /// </summary>
    bool _lastReload;

    /// <summary>This decision's targets that take several groups and are never passed over.</summary>
    internal HashSet<StarSystem> SweepTargets => _sweepTargets;

    /// <summary>
    /// This decision's test of the Alliance's last-systems endgame, worked out while the last sweep is on or a recorder
    /// is attached (false otherwise).
    /// </summary>
    internal bool LastSystems { get; private set; }

    /// <summary>This decision's last-systems test (see <see cref="LastReloadSystems"/>).</summary>
    internal bool LastReload => _lastReload;

    /// <summary>
    /// Rule 2: the median known enemy fleet strength of the last <see cref="SwarmMemoryDays"/> (0 when none seen).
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

    /// <summary>Test hook: the troops a swarm base gives (rule 4).</summary>
    internal List<GameObject> SwarmSpareForTest(GameState game, StarSystem system) =>
        SwarmSpare(game, system, new Claims());

    /// <summary>Test hook: enemy fleet strengths seen on a day.</summary>
    internal void SawEnemyFleets(int day, params int[] strengths) => _enemyStrengths[day] = [.. strengths];

    /// <summary>
    /// Rule 2: a stale target (view older than <see cref="FreshDays"/>) is accepted at the median enemy fleet strength.
    /// </summary>
    internal bool SwarmStaleAccept(int strength) => strength >= MedianEnemyFleet;

    /// <summary>
    /// Rule 3: the troops a swarm group loads: its target's attack troops, and at least <see cref="SwarmTroops"/>
    /// within its room.
    /// </summary>
    internal int SwarmTroopsFor(GameState game, Known known, Fleet fleet, StarSystem target)
    {
        int room = fleet.Contents
            .Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
            .Sum(x => (int)(game.Definitions.CapitalShips
                .FirstOrDefault(r => r.Common.Ref == x.Type)?.TroopCapacity ?? 0));
        // Late in the game the Empire's target takes only its attack troops, so a load can take two bare systems (with
        // known enemy troops there the attack troops already cover them).
        if (ai.IsEmpire && ai.Queries.LateGame(game))
        {
            return ai.Queries.AttackTroopsFor(known, target);
        }

        return Math.Max(ai.Queries.AttackTroopsFor(known, target), Math.Min(SwarmTroops, room));
    }

    /// <summary>
    /// Rules 1-4: idle-day bookkeeping, one group per fleet idle longer than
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
        // Rule 2's memory.
        _enemyStrengths[game.Day] = [.. game.Systems
            .SelectMany(s => known.Fleets(s, ai.Enemy))
            .Distinct()
            .Select(f => known.Strength(f, ai.Enemy))
            .Where(x => x > 0)];
        foreach (int day in _enemyStrengths.Keys.Where(d => game.Day - d >= SwarmMemoryDays).ToList())
        {
            _enemyStrengths.Remove(day);
        }
        // Rule 1: idle days (not held by the defence: the defence steps put their fleets in used).
        var fleets = ai.Queries.Fleets(game)
            .Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing))
            .ToList();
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
        // Groups whose fleet is gone end; a won assault moves the group on from the taken system (rule 4).
        _groups.RemoveAll(g => g.Fleet is not { } r || fleets.All(f => f.Ref != r));
        foreach (AttackGroup? group in _groups.Where(g => !enemies.Contains(g.Target)).ToList())
        {
            if (group.Target.Owner == ai.Side)
            {
                (group.Staging, group.HeldSince) = (group.Target, null);
            }

            group.Target = null!;
        }
        Sector? home = HomeSector(game, ai.Side);
        // The Alliance's last sweep: in the last-systems endgame the Empire's last-systems rules below act for it too.
        // With the early sweep they act already in the state just before that endgame.
        LastSystems = (ai.Recorder is not null || ai.On(V7.LastSweep)) && ai.Queries.LastSystems(game);
        bool sweeping = ai.On(V7.LastSweep)
            && (LastSystems || (ai.On(V7.EarlySweep) && ai.Queries.EarlySweep(game)));
        if (LastSystems && ai.Recorder is not null)
        {
            // Measurement.
            ai.Recorder.SweepDecisions++;
        }
        else if (sweeping && ai.Recorder is not null)
        {
            // Measurement.
            ai.Recorder.EarlySweepDecisions++;
        }
        // The Empire's sweep: late in the game, with at most SweepSystems enemy systems left and none of them defended,
        // the last targets take up to SweepGroups groups and are never passed over.
        _lastReload = (ai.IsEmpire && enemies.Count <= LastReloadSystems) || sweeping;
        bool Bare(StarSystem system) =>
            !ai.Queries.EnemyGarrisonSeen(known, system) && AttackStep.ViewShields(known, system) == 0;
        _sweep = ai.IsEmpire
            && ai.Queries.LateGame(game)
            && enemies.Count > 0
            && enemies.Count <= SweepSystems
            && enemies.All(Bare);
        // The last sweep takes every known enemy system, defended or not.
        _sweep = _sweep || (sweeping && enemies.Count > 0);
        _sweepTargets = _sweep ? [.. enemies] : [];
        // With the enemy down to its last systems, only targets whose attack troops fit the fleet's troop room.
        _siege = ai.IsEmpire ? SiegeTarget(game) : FinishTarget(game);
        _coruscantSiege = _siege is not null && !ai.IsEmpire && CoruscantSiegeHolds(game);
        // With no siege target and the view showing one enemy system left, that system is the siege target: the groups
        // gather at one staging system and launch together, strong enough for the defence left there.
        if (_siege is null && _lastReload && enemies.Count == 1)
        {
            _siege = enemies[0];
        }

        if (_siege is not null && ai.Recorder is not null)
        {
            // Measurement.
            ai.Recorder.SiegeDays++;
        }

        if (ai.IsEmpire)
        {
            // The groups follow the siege target.
            FollowSiege(_groups);
        }

        // The open swarm: the groups beyond the main ones take only targets with no known enemy fleet whose attack
        // troops fit their fleet's troop room, so the main fleets alone meet the enemy's fleets.
        bool openSwarm = ai.On(V7.OpenSwarm) && ai.On(V7.LineFleet) && !sweeping;
        HashSet<AttackGroup> mainGroups = openSwarm ? [.. ai.Doctrine.MainGroups(game, known)] : [];
        StarSystem? Nearest(StarSystem from, Fleet fleet, bool extra = false) => SiegeReach(game, from)
            ? _siege
            : (candidates
                .Where(c => _groups.Count(g => g.Target == c) < (_sweepTargets.Contains(c) ? SweepGroups : 1)
                    && (!_lastReload || FitsRoom(game, known, fleet, c))
                    && (!extra || (known.Fleets(c, ai.Enemy).Count == 0 && FitsRoom(game, known, fleet, c))))
                .OrderBy(c => Orders.Distance(from, c))
                .ThenByDescending(c => ai.SystemValues.Value(game, c, home))
                .ThenBy(c => c.Key)
                .FirstOrDefault()
                ?? (ai.IsEmpire || sweeping ? Shared(from, fleet) : null));
        // With no free target, a fleet whose troop room fits a target may share it with at most one group whose fleets
        // do not.
        StarSystem? Shared(StarSystem from, Fleet fleet) => candidates
            .Where(c => FitsRoom(game, known, fleet, c)
                && _groups.Count(g => g.Target == c) < MaxShareGroups
                && _groups.Count(g => g.Target == c) > 0
                && _groups.Where(g => g.Target == c)
                    .All(g => fleets.FirstOrDefault(x => x.Ref == g.Fleet) is not { } holder
                        || !FitsRoom(game, known, holder, c)))
            .OrderBy(c => Orders.Distance(from, c))
            .ThenBy(c => c.Key)
            .FirstOrDefault();
        // A group not yet at or on the way to its target, in reach of the siege target, takes it.
        if (_siege is { } siege)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target is not null && g.Target != siege))
            {
                if (fleets.First(x => x.Ref == group.Fleet) is { Enroute: false, Container: StarSystem from } fleet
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
        if (ai.IsEmpire || sweeping)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target is not null && g.Target != _siege).ToList())
            {
                if (fleets.First(x => x.Ref == group.Fleet) is { Enroute: false, Container: StarSystem from } fleet
                    && from == group.Staging
                    && !FitsRoom(game, known, fleet, group.Target)
                    && fleets.All(x => x.Container != group.Target)
                    && candidates
                        .Where(c => c != group.Target
                            && _groups.All(o => o.Target != c)
                            && ai.Queries.EnemyTroops(known, c) == 0
                            && FitsRoom(game, known, fleet, c))
                        .OrderBy(c => Orders.Distance(from, c))
                        .ThenBy(c => c.Key)
                        .FirstOrDefault() is { } empty)
                {
                    (group.Target, group.HeldSince) = (empty, null);
                }
            }
        }

        foreach (AttackGroup? group in _groups.Where(g => g.Target is null).ToList())
        {
            Fleet fleet = fleets.First(x => x.Ref == group.Fleet);
            if ((fleet.Container as StarSystem ?? group.Staging) is { } from
                && Nearest(from, fleet, openSwarm && !mainGroups.Contains(group)) is { } next)
            {
                group.Target = next;
            }
            else
            {
                _groups.Remove(group);
            }
        }
        // Rule 1: new groups for the fleets idle past IdleDays.
        bool lineFleet = ai.On(V7.LineFleet);
        bool dominant = openSwarm && ai.Queries.Dominant(game);
        foreach (Fleet? fleet in fleets
            .Where(f => _idleSince.TryGetValue(f.Ref, out int since)
                && game.Day - since > IdleDays
                && _groups.All(g => g.Fleet != f.Ref))
            .OrderBy(f => f.Key))
        {
            // The last sweep sends every idle fleet: the last systems need more groups than the main fleets. So does
            // the open swarm while the side dominates, as extra groups.
            bool beyondMain = lineFleet && !sweeping && _groups.Count >= DoctrineService.MainFleets;
            if (beyondMain && !dominant)
            {
                break;
            }

            if (Nearest((StarSystem)fleet.Container!, fleet, beyondMain) is not { } target)
            {
                ai.Attacks.NoLaunchWhy(game, false, candidates.Count == 0 ? "no target in reach"
                    : beyondMain ? "no open target for an extra group"
                    : _lastReload && candidates.Any(c => _groups.All(g => g.Target != c)) ? "no target fits room"
                    : "target taken by another group");
                continue;
            }
            _groups.Add(new(target) { Staging = (StarSystem)fleet.Container!, Fleet = fleet.Ref });
        }
        // Generals go only to the groups whose target holds known enemy troops, where landing troops duel and a
        // general's leadership counts; an undefended landing needs none, and the character stays free for missions.
        AssignGenerals(game, used, [.. _groups.Where(g => g.Target is { } t && ai.Queries.EnemyTroops(known, t) > 0)
            .Select(g => fleets.First(f => f.Ref == g.Fleet))]);
        AssignAdmirals(game, known, used, fleets);
        // Rule 4: a group without troops aboard and none spare at its base returns to the nearest own base.
        foreach (AttackGroup group in _groups)
        {
            Fleet fleet = fleets.First(x => x.Ref == group.Fleet);
            // With the enemy down to its last systems, a short group with no spare at its base reloads where the spare
            // troops are.
            if (_lastReload
                && fleet.Container == group.Staging
                && ReloadBase(game, known, group, fleet, used) is { } reload)
            {
                group.Staging = reload;
            }
            else if (fleet.Container == group.Staging
                && !ai.Queries.Carrying(fleet)
                && group.Staging is { } staging
                && SwarmSpare(game, staging, used).Count == 0
                && stage(group.Target) is { } back
                && back != staging)
            {
                group.Staging = back;
            }
        }
        // The siege groups share one staging system and gather there.
        if (_siege is { } sieged && stage(sieged) is { } common)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target == sieged))
            {
                group.Staging = common;
                // With the enemy down to its last systems, a siege group short of troops with none spare at the common
                // staging system reloads where the spare troops are.
                if (_lastReload
                    && fleets.FirstOrDefault(f => f.Ref == group.Fleet) is { Enroute: false } waiting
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
        // Empire side: late in the game a group waiting at its staging system whose fleet lacks the troop room for its
        // target takes the ships, fighters and troops of other idle own fleets there that lead no group, until the room
        // fits; the same before the late game, from EarlyMergeDay, but only fleets already idle past IdleDays give
        // their cargo.
        bool earlyMerge = (ai.IsEmpire || sweeping) && !ai.Queries.LateGame(game) && game.Day >= EarlyMergeDay;
        if (((ai.IsEmpire || sweeping) && ai.Queries.LateGame(game)) || earlyMerge)
        {
            foreach (AttackGroup? group in _groups.Where(g => g.Target is not null && g.Target != _siege))
            {
                if (fleets.First(x => x.Ref == group.Fleet) is not { Enroute: false } host
                    || host.Container != group.Staging
                    || FitsRoom(game, known, host, group.Target))
                {
                    continue;
                }

                int room = FleetRoom(game, host);
                int need = ai.Queries.AttackTroopsFor(known, group.Target);
                foreach (Fleet? donor in fleets
                    .Where(d => d != host
                        && d.Container == host.Container
                        && ai.Queries.Idle(game, d, used)
                        && _groups.All(o => o.Fleet != d.Ref)
                        && (!earlyMerge
                            || (_idleSince.TryGetValue(d.Ref, out int idleFrom) && game.Day - idleFrom > IdleDays)))
                    .OrderBy(d => d.Key)
                    .ToList())
                {
                    if (room >= need)
                    {
                        break;
                    }

                    var cargo = donor.Contents
                        .Where(x => x is not Character && x.Existing && !x.Enroute)
                        .ToList();
                    if (cargo.Count > 0 && ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side)
                    {
                        Targets = [.. cargo.Select(x => (x, GroupMode.Object))],
                        ArgRef = host,
                    }, used))
                    {
                        room += FleetRoom(game, donor);
                    }
                }
            }
        }

        foreach (AttackGroup? group in _groups.ToList())
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            ai.Attacks.Run(game, known, used, group, (_siege is { } at && group.Target == at)
                ? [.. _groups.Where(x => x.Target == group.Target).Select(x => fleets.First(f => f.Ref == x.Fleet))]
                : [fleets.First(x => x.Ref == group.Fleet)]);
        }

        // After the groups' turn, so the joining fleets do not use up the order budget the groups need.
        if (lineFleet && _groups.Count >= DoctrineService.MainFleets)
        {
            GatherMainFleets(game, used, fleets);
        }
    }

    /// <summary>
    /// Rule 4: the own troops at a swarm base beyond <see cref="SwarmGarrison"/> (and the system's own keep).
    /// </summary>
    internal List<GameObject> SwarmSpare(GameState game, StarSystem system, Claims used)
    {
        List<GameObject> ready = ai.Queries.Leaving(
            game,
            system.Contents.Where(x => AiQueries.OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)));
        int extra = ai.Queries.Extra(system, used, Math.Max(ai.Queries.Keep(system), SwarmGarrison));
        return [.. ready.Take(Math.Clamp(extra, 0, ready.Count))];
    }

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

        int lack = SwarmTroopsFor(game, known, fleet, group.Target)
            - ai.Queries.LandingTroops(game, known, group.Target, [fleet]);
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
        .Sum(x => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == x.Type)?.TroopCapacity ?? 0));

    /// <summary>The fleet carries an own general aboard one of its capital ships.</summary>
    internal static bool HasGeneral(Fleet fleet) =>
        Combat.Commander(fleet, (StarSystem)fleet.Container!, CommandKind.General) is not null;

    /// <summary>
    /// A free minor character that can be a general and whose leadership is not below its diplomacy and espionage.
    /// </summary>
    bool GeneralCandidate(GameState game, Character character, Claims used)
    {
        if (!ai.Queries.Free(character, used)
            || character.Definition.CanBeGeneral == 0
            || Family.Of(character.Type) < Families.MinorCharacter)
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
        bool admirals = ai.On(V7.BombardAdmirals);
        foreach (Fleet? fleet in fleets
            .Where(f => !f.Enroute && f.Container is StarSystem && !HasGeneral(f))
            .Distinct()
            .OrderBy(f => f.Key))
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
            // A general candidate already aboard (arrived, or still on its way) becomes the fleet's general.
            var aboard = fleet.Contents
                .Where(x => Family.IsCapitalShip(x.Type))
                .SelectMany(x => x.Contents)
                .OfType<Character>()
                .Where(c => c.Owner == ai.Side
                    && c.Existing
                    && c.Definition.CanBeGeneral != 0
                    && Family.Of(c.Type) >= Families.MinorCharacter
                    && !(admirals && c.CommandKind == CommandKind.Admiral))
                .ToList();
            if (aboard.Count > 0)
            {
                if (aboard.FirstOrDefault(c => !c.Enroute && GeneralCandidate(game, c, used)) is { } ready)
                {
                    ai.Desk.Issue(
                        game,
                        new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(ready, GroupMode.Object)] },
                        used);
                }

                continue;
            }
            Character? pick = game.Characters
                .Where(c => GeneralCandidate(game, c, used))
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
                ai.Desk.Issue(
                    game,
                    new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(pick, GroupMode.Object)] },
                    used);
            }
        }
    }

    /// <summary>The fleet carries an own admiral aboard one of its capital ships.</summary>
    internal static bool HasAdmiral(Fleet fleet) =>
        Combat.Commander(fleet, (StarSystem)fleet.Container!, CommandKind.Admiral) is not null;

    /// <summary>A free minor character with no command post that can be an admiral.</summary>
    bool AdmiralCandidate(Character character, Claims used) =>
        ai.Queries.Free(character, used)
        && character.CommandKind == 0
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
        if (!ai.On(V7.BombardAdmirals) || !ai.Queries.Dominant(game))
        {
            return;
        }

        foreach (Fleet fleet in _groups
            .Where(g => known.Contents(g.Target)
                .Any(v => v.Owner == ai.Enemy && v.In(Families.PlanetaryShield, Families.DeathStarShield)))
            .Select(g => fleets.FirstOrDefault(f => f.Ref == g.Fleet))
            .OfType<Fleet>()
            .Where(f => !f.Enroute && f.Container is StarSystem && !HasAdmiral(f) && Combat.FleetBombard(game, f) > 0)
            .Distinct()
            .OrderBy(f => f.Key))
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
            // An admiral candidate already aboard (arrived, or still on its way) becomes the fleet's admiral.
            var aboard = fleet.Contents
                .Where(x => Family.IsCapitalShip(x.Type))
                .SelectMany(x => x.Contents)
                .OfType<Character>()
                .Where(c => c.Owner == ai.Side
                    && c.Existing
                    && c.CommandKind == 0
                    && c.Definition.CanBeAdmiral != 0
                    && Family.Of(c.Type) >= Families.MinorCharacter)
                .ToList();
            if (aboard.Count > 0)
            {
                if (aboard.FirstOrDefault(c => !c.Enroute && AdmiralCandidate(c, used)) is { } ready)
                {
                    MakeAdmiral(game, ready, used);
                }

                continue;
            }
            Character? pick = game.Characters
                .Where(c => AdmiralCandidate(c, used))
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
                MakeAdmiral(game, pick, used);
            }
        }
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
