using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The swarm: one attack group per fleet idle longer than <see cref="IdleDays"/>, the nearest free target, at
/// least <see cref="SwarmTroops"/> troops, and moving on after a won assault; with the enemy down to its last systems, targets within
/// the fleet's troop room and reloads where spare troops are; fleet generals for the groups that land against troops. Run by the
/// attack after the hunt and the blockades. Views and own data only; no draws.
/// </summary>
internal sealed partial class SwarmStep(OpenSWRController ai) : IAiPersisted
{
    /// <summary>The attack groups (the attack board's list; the steps add and remove groups).</summary>
    List<AttackGroup> _groups => ai.Board.Groups;

    /// <summary>Rule 1: per own fleet ref, the first decision day it was seen idle at an own system (saved).</summary>
    readonly SortedDictionary<uint, int> _idleSince = [];

    /// <summary>Rule 2: the known enemy fleet strengths seen per decision day, kept <see cref="SwarmMemoryDays"/> (saved).</summary>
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

    /// <summary>This decision's last-systems test (see <see cref="LastReloadSystems"/>).</summary>
    internal bool LastReload => _lastReload;

    /// <summary>Rule 2: the median known enemy fleet strength of the last <see cref="SwarmMemoryDays"/> (0 when none seen).</summary>
    internal int MedianEnemyFleet
    {
        get
        {
            var all = _enemyStrengths.Values.SelectMany(x => x).Order().ToList();
            return all.Count == 0 ? 0 : all[all.Count / 2];
        }
    }

    /// <summary>Test hook: a swarm group of one fleet.</summary>
    internal void AddSwarmGroup(StarSystem target, StarSystem staging, Fleet fleet) => _groups.Add(new(target) { Staging = staging, Fleet = fleet.Ref });

    /// <summary>Test hook: the troops a swarm base gives (rule 4).</summary>
    internal List<GameObject> SwarmSpareForTest(GameState game, StarSystem s) => SwarmSpare(game, s, new Claims());

    /// <summary>Test hook: enemy fleet strengths seen on a day.</summary>
    internal void SawEnemyFleets(int day, params int[] strengths) => _enemyStrengths[day] = [.. strengths];

    /// <summary>Rule 2: a stale target (view older than <see cref="FreshDays"/>) is accepted at the median enemy fleet strength.</summary>
    internal bool SwarmStaleAccept(int strength) => strength >= MedianEnemyFleet;

    /// <summary>Rule 3: the troops a swarm group loads: its target's attack troops, and at least <see cref="SwarmTroops"/> within its room.</summary>
    internal int SwarmTroopsFor(GameState game, Known k, Fleet f, StarSystem target)
    {
        int room = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
            .Sum(x => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == x.Type)?.TroopCapacity ?? 0));
        // late in the game the Empire's target takes only its attack troops, so a load can take two bare systems (with known enemy
        // troops there the attack troops already cover them)
        if (ai.IsEmpire && ai.Queries.LateGame(game))
        {
            return ai.Queries.AttackTroopsFor(k, target);
        }

        return Math.Max(ai.Queries.AttackTroopsFor(k, target), Math.Min(SwarmTroops, room));
    }

    /// <summary>
    /// Rules 1-4: idle-day bookkeeping, one group per fleet idle longer than
    /// <see cref="IdleDays"/> with the nearest free target (ties: the higher value), the won-assault move-on (2 troops stay, Inferred:
    /// the troops beyond <see cref="SwarmGarrison"/> re-embark), the return to the nearest own base without troops; then each group's turn.
    /// </summary>
    internal void SwarmAttack(GameState game, Known k, Claims used, List<StarSystem> enemies, List<StarSystem> candidates, Func<StarSystem, StarSystem?> stage)
    {
        // rule 2's memory
        _enemyStrengths[game.Day] = [.. game.Systems.SelectMany(s => k.Fleets(s, ai.Enemy)).Distinct().Select(f => k.Strength(f, ai.Enemy)).Where(x => x > 0)];
        foreach (int d in _enemyStrengths.Keys.Where(d => game.Day - d >= SwarmMemoryDays).ToList())
        {
            _enemyStrengths.Remove(d);
        }
        // rule 1: idle days (not held by the defence: the defence steps put their fleets in used)
        var fleets = ai.Queries.Fleets(game).Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        foreach (var r in _idleSince.Keys.Where(r => fleets.All(f => f.Ref != r || !(ai.Queries.Idle(game, f, used) && f.Container is StarSystem { } at && at.Owner == ai.Side))).ToList())
        {
            _idleSince.Remove(r);
        }

        foreach (Fleet? f in fleets.Where(f => ai.Queries.Idle(game, f, used) && f.Container is StarSystem { } at && at.Owner == ai.Side))
        {
            _idleSince.TryAdd(f.Ref, game.Day);
        }
        // groups whose fleet is gone end; a won assault moves the group on from the taken system (rule 4)
        _groups.RemoveAll(g => g.Fleet is not { } r || fleets.All(f => f.Ref != r));
        foreach (AttackGroup? g in _groups.Where(g => !enemies.Contains(g.Target)).ToList())
        {
            if (g.Target.Owner == ai.Side)
            {
                (g.Staging, g.HeldSince) = (g.Target, null);
            }

            g.Target = null!;
        }
        Sector? home = HomeSector(game, ai.Side);
        // the Empire's sweep: late in the game, with at most SweepSystems enemy systems left and none of them defended, the last
        // targets take up to SweepGroups groups and are never passed over
        _lastReload = ai.IsEmpire && enemies.Count <= LastReloadSystems;
        bool Bare(StarSystem s) => !ai.EnemyGarrisonSeen(k, s) && AttackStep.ViewShields(k, s) == 0;
        _sweep = ai.IsEmpire && ai.Queries.LateGame(game) && enemies.Count > 0 && enemies.Count <= SweepSystems && enemies.All(Bare);
        _sweepTargets = _sweep ? [.. enemies] : [];
        // with the enemy down to its last systems, only targets whose attack troops fit the fleet's troop room
        _siege = ai.IsEmpire ? SiegeTarget(game) : null;
        // with no siege target and the view showing one enemy system left, that system is the siege target: the groups
        // gather at one staging system and launch together, strong enough for the defence left there
        if (_siege is null && _lastReload && enemies.Count == 1)
        {
            _siege = enemies[0];
        }

        if (_siege is not null && ai.Recorder is not null)
        {
            ai.Recorder.SiegeDays++; // measurement
        }

        if (ai.IsEmpire)
        {
            FollowSiege(_groups); // the groups follow the siege target
        }

        StarSystem? Nearest(StarSystem from, Fleet f) => SiegeReach(game, from) ? _siege : (candidates.Where(c => _groups.Count(g => g.Target == c) < (_sweepTargets.Contains(c) ? SweepGroups : 1) && (!_lastReload || FitsRoom(game, k, f, c)))
            .OrderBy(c => Orders.Distance(from, c)).ThenByDescending(c => ai.SystemValues.Value(game, c, home)).ThenBy(c => c.Key).FirstOrDefault()
            ?? (ai.IsEmpire ? Shared(from, f) : null));
        // with no free target, a fleet whose troop room fits a target may share it with at most one group whose fleets do not
        StarSystem? Shared(StarSystem from, Fleet f) => candidates.Where(c => FitsRoom(game, k, f, c) && _groups.Count(g => g.Target == c) < MaxShareGroups
                && _groups.Count(g => g.Target == c) > 0
                && _groups.Where(g => g.Target == c).All(g => fleets.FirstOrDefault(x => x.Ref == g.Fleet) is not { } holder || !FitsRoom(game, k, holder, c)))
            .OrderBy(c => Orders.Distance(from, c)).ThenBy(c => c.Key).FirstOrDefault();
        // a group not yet at or on the way to its target, in reach of the siege target, takes it
        if (_siege is { } siege)
        {
            foreach (AttackGroup? g in _groups.Where(g => g.Target is not null && g.Target != siege))
            {
                if (fleets.First(x => x.Ref == g.Fleet) is { Enroute: false, Container: StarSystem from } f && from != g.Target && SiegeReach(game, from))
                {
                    g.Target = siege;
                }
            }
        }
        // Empire side: a group whose fleet's troop room can never carry its target's attack troops, with no own fleet at or bound for it,
        // takes the nearest free target its fleet fits that has no known enemy troops (a landing on no defenders always takes it)
        if (ai.IsEmpire)
        {
            foreach (AttackGroup? g in _groups.Where(g => g.Target is not null && g.Target != _siege).ToList())
            {
                if (fleets.First(x => x.Ref == g.Fleet) is { Enroute: false, Container: StarSystem from } f && from == g.Staging && !FitsRoom(game, k, f, g.Target)
                    && fleets.All(x => x.Container != g.Target)
                    && candidates.Where(c => c != g.Target && _groups.All(o => o.Target != c) && ai.Queries.EnemyTroops(k, c) == 0 && FitsRoom(game, k, f, c))
                        .OrderBy(c => Orders.Distance(from, c)).ThenBy(c => c.Key).FirstOrDefault() is { } empty)
                {
                    (g.Target, g.HeldSince) = (empty, null);
                }
            }
        }

        foreach (AttackGroup? g in _groups.Where(g => g.Target is null).ToList())
        {
            Fleet f = fleets.First(x => x.Ref == g.Fleet);
            if ((f.Container as StarSystem ?? g.Staging) is { } from && Nearest(from, f) is { } next)
            {
                g.Target = next;
            }
            else
            {
                _groups.Remove(g);
            }
        }
        // rule 1: new groups for the fleets idle past IdleDays
        foreach (Fleet? f in fleets.Where(f => _idleSince.TryGetValue(f.Ref, out int since) && game.Day - since > IdleDays && _groups.All(g => g.Fleet != f.Ref)).OrderBy(f => f.Key))
        {
            if (Nearest((StarSystem)f.Container!, f) is not { } target)
            {
                ai.Attacks.NoLaunchWhy(game, false, candidates.Count == 0 ? "no target in reach"
                    : _lastReload && candidates.Any(c => _groups.All(g => g.Target != c)) ? "no target fits room" : "target taken by another group");
                continue;
            }
            _groups.Add(new(target) { Staging = (StarSystem)f.Container!, Fleet = f.Ref });
        }
        // generals go only to the groups whose target holds known enemy troops, where landing troops duel and a general's
        // leadership counts; an undefended landing needs none, and the character stays free for missions
        AssignGenerals(game, used, [.. _groups.Where(g => g.Target is { } t && ai.Queries.EnemyTroops(k, t) > 0)
            .Select(g => fleets.First(f => f.Ref == g.Fleet))]);
        // rule 4: a group without troops aboard and none spare at its base returns to the nearest own base
        foreach (AttackGroup g in _groups)
        {
            Fleet f = fleets.First(x => x.Ref == g.Fleet);
            // with the enemy down to its last systems, a short group with no spare at its base reloads where the spare troops are
            if (_lastReload && f.Container == g.Staging && ReloadBase(game, k, g, f, used) is { } reload)
            {
                g.Staging = reload;
            }
            else if (f.Container == g.Staging && !ai.Queries.Carrying(f) && g.Staging is { } s && SwarmSpare(game, s, used).Count == 0 && stage(g.Target) is { } back && back != s)
            {
                g.Staging = back;
            }
        }
        // the siege groups share one staging system and gather there
        if (_siege is { } sieged && stage(sieged) is { } common)
        {
            foreach (AttackGroup? g in _groups.Where(g => g.Target == sieged))
            {
                g.Staging = common;
                // with the enemy down to its last systems, a siege group short of troops with none spare at the common staging system reloads where the spare troops are
                if (_lastReload && fleets.FirstOrDefault(f => f.Ref == g.Fleet) is { Enroute: false } waiting && waiting.Container == common && ReloadBase(game, k, g, waiting, used) is { } reload)
                {
                    g.Staging = reload;
                }

                if (g.Fleet is { } joined)
                {
                    ai.Recorder?.SiegeJoined?.Add((joined, sieged.Ref)); // measurement
                }
            }
        }
        // Empire side: late in the game a group waiting at its staging system whose fleet lacks the troop room for its target takes the
        // ships, fighters and troops of other idle own fleets there that lead no group, until the room fits; the same before the late
        // game, from EarlyMergeDay, but only fleets already idle past IdleDays give their cargo
        bool earlyMerge = ai.IsEmpire && !ai.Queries.LateGame(game) && game.Day >= EarlyMergeDay;
        if ((ai.IsEmpire && ai.Queries.LateGame(game)) || earlyMerge)
        {
            foreach (AttackGroup? g in _groups.Where(g => g.Target is not null && g.Target != _siege))
            {
                if (fleets.First(x => x.Ref == g.Fleet) is not { Enroute: false } host || host.Container != g.Staging || FitsRoom(game, k, host, g.Target))
                {
                    continue;
                }

                int room = FleetRoom(game, host), need = ai.Queries.AttackTroopsFor(k, g.Target);
                foreach (Fleet? donor in fleets.Where(d => d != host && d.Container == host.Container && ai.Queries.Idle(game, d, used) && _groups.All(o => o.Fleet != d.Ref)
                             && (!earlyMerge || (_idleSince.TryGetValue(d.Ref, out int idleFrom) && game.Day - idleFrom > IdleDays))).OrderBy(d => d.Key).ToList())
                {
                    if (room >= need)
                    {
                        break;
                    }

                    var cargo = donor.Contents.Where(x => x is not Character && x.Existing && !x.Enroute).ToList();
                    if (cargo.Count > 0 && ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side) { Targets = [.. cargo.Select(x => (x, GroupMode.Object))], ArgRef = host }, used))
                    {
                        room += FleetRoom(game, donor);
                    }
                }
            }
        }

        foreach (AttackGroup? g in _groups.ToList())
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            ai.Attacks.Run(game, k, used, g, (_siege is { } at && g.Target == at) ? [.. _groups.Where(x => x.Target == g.Target).Select(x => fleets.First(f => f.Ref == x.Fleet))]
                : [fleets.First(x => x.Ref == g.Fleet)]);
        }
    }

    /// <summary>Rule 4: the own troops at a swarm base beyond <see cref="SwarmGarrison"/> (and the system's own keep).</summary>
    internal List<GameObject> SwarmSpare(GameState game, StarSystem s, Claims used)
    {
        List<GameObject> ready = ai.Queries.Leaving(game, s.Contents.Where(x => AiQueries.OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)));
        int extra = ai.Queries.Extra(s, used, Math.Max(ai.Queries.Keep(s), SwarmGarrison));
        return [.. ready.Take(Math.Clamp(extra, 0, ready.Count))];
    }

    /// <summary>The target's attack troops fit the fleet's troop room.</summary>
    internal bool FitsRoom(GameState game, Known k, Fleet f, StarSystem target) => ai.Queries.AttackTroopsFor(k, target) <= FleetRoom(game, f);

    /// <summary>
    /// For a group short of troops with no spare at its base, the nearest own system whose spare troops cover
    /// what it lacks (null: none, keep today's behaviour). Lack = the group's troops - the troops aboard its fleet.
    /// </summary>
    internal StarSystem? ReloadBase(GameState game, Known k, AttackGroup g, Fleet f, Claims used)
    {
        if (g.Staging is not { } s || SwarmSpare(game, s, used).Count > 0)
        {
            return null;
        }

        int lack = SwarmTroopsFor(game, k, f, g.Target) - ai.Queries.TroopsAboard([f]);
        if (lack <= 0)
        {
            return null;
        }

        return ai.Queries.Own(game).Where(x => x != s && SwarmSpare(game, x, used).Count >= lack).OrderBy(x => Orders.Distance(s, x)).ThenBy(x => x.Key).FirstOrDefault();
    }

    /// <summary>A fleet's troop room: the troop capacity of its existing capital ships.</summary>
    internal int FleetRoom(GameState game, Fleet f) => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
        .Sum(x => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == x.Type)?.TroopCapacity ?? 0));

    /// <summary>The fleet carries an own general aboard one of its capital ships.</summary>
    internal static bool HasGeneral(Fleet f) => Combat.Commander(f, (StarSystem)f.Container!, CommandKind.General) is not null;

    /// <summary>A free minor character that can be a general and whose leadership is not below its diplomacy and espionage.</summary>
    bool GeneralCandidate(GameState game, Character c, Claims used)
    {
        if (!ai.Queries.Free(c, used) || c.Definition.CanBeGeneral == 0 || Family.Of(c.Type) < Families.MinorCharacter)
        {
            return false;
        }

        int lead = Missions.Enhanced(game, c, SkillIndex.Leadership);
        return lead >= Missions.Enhanced(game, c, SkillIndex.Diplomacy) && lead >= Missions.Enhanced(game, c, SkillIndex.Espionage);
    }

    /// <summary>Each attack group fleet at a system without a general takes the nearest free general candidate, made general once aboard.</summary>
    internal void AssignGenerals(GameState game, Claims used, List<Fleet> fleets)
    {
        foreach (Fleet? f in fleets.Where(f => !f.Enroute && f.Container is StarSystem && !HasGeneral(f)).Distinct().OrderBy(f => f.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            var at = (StarSystem)f.Container!;
            if (f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault() is not { } ship)
            {
                continue;
            }
            // a general candidate already aboard (arrived, or still on its way) becomes the fleet's general
            var aboard = f.Contents.Where(x => Family.IsCapitalShip(x.Type)).SelectMany(x => x.Contents).OfType<Character>()
                .Where(c => c.Owner == ai.Side && c.Existing && c.Definition.CanBeGeneral != 0 && Family.Of(c.Type) >= Families.MinorCharacter).ToList();
            if (aboard.Count > 0)
            {
                if (aboard.FirstOrDefault(c => !c.Enroute && GeneralCandidate(game, c, used)) is { } ready)
                {
                    ai.Desk.Issue(game, new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(ready, GroupMode.Object)] }, used);
                }

                continue;
            }
            Character? pick = game.Characters.Where(c => GeneralCandidate(game, c, used))
                .OrderBy(c => Orders.Distance((StarSystem)Missions.Location(c)!, at)).ThenByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key).FirstOrDefault();
            if (pick is null || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, pick, ship), used))
            {
                continue;
            }

            if (Missions.Location(pick) == at)
            {
                ai.Desk.Issue(game, new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(pick, GroupMode.Object)] }, used);
            }
        }
    }

    /// <summary>Writes the idle days and the enemy fleet strengths ("idleSince", "enemyStrengths").</summary>
    public void Save(JsonObject j)
    {
        if (_idleSince.Count > 0)
        {
            j["idleSince"] = new JsonArray([.. _idleSince.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }

        if (_enemyStrengths.Count > 0)
        {
            j["enemyStrengths"] = new JsonArray([.. _enemyStrengths.Select(e => (JsonNode)new JsonArray([e.Key, .. e.Value.Select(v => (JsonNode)v)]))]);
        }
    }

    /// <summary>Restores <see cref="Save"/>.</summary>
    public void Load(GameState game, JsonObject j)
    {
        if (j["idleSince"] is JsonArray a)
        {
            foreach (JsonNode? e in a)
            {
                _idleSince[(uint)e![0]!] = (int)e[1]!;
            }
        }

        if (j["enemyStrengths"] is JsonArray b)
        {
            foreach (JsonNode? e in b)
            {
                _enemyStrengths[(int)e![0]!] = [.. e.AsArray().Skip(1).Select(v => (int)v!)];
            }
        }
    }
}
