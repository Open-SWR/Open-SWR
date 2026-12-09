using System.Diagnostics;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>One side's numbers at a checkpoint (real state: the runner is an observer, not a player).</summary>
public sealed record SideStats(int Systems, int Fleets, int CapitalShips, int Troops, int BattlesWon, int BattlesLost,
    int Commands,
    int Shipyards = 0, int ProductionFacilities = 0, int Capacity = 0, int Allocated = 0, TroopSplit? Split = null,
    EconomyStats? Economy = null,
    int Fighters = 0, int FighterRoom = 0, int FighterCapacity = 0, RoleMix? Roles = null);

/// <summary>
/// Role mix (version 8), by each unit's main role from the definitions (OpenSWR.Sim.Ai.Roles, the side's own types):
/// capital-ship maintenance in fleets by main role line / screen / carrier / transport, interdictor (any ship with
/// interdiction), and the ships with bombardment (a capability: also counted in their main role); fighters by
/// interceptor / bomber / superiority; troops by garrison / assault; Usable planetary guns and shields; high-value
/// border systems (value above 60, an enemy system within ReachDays) and those of them holding an own gun.
/// </summary>
public sealed record RoleMix(int Line, int Screen, int Carrier, int Transport, int Interdictor, int Bombard,
    int Interceptor, int Bomber, int Superiority,
    int Garrison, int Assault, int Guns, int Shields, int HighValueBorder, int GunnedHighValueBorder);

/// <summary>
/// Where a side's existing troops are (version 7): in own systems, split into the openswr side's defended garrisons
/// (its covered defence targets), its attack staging systems and the other garrisons (the original side has only
/// these); aboard fleets; Enroute.
/// </summary>
public sealed record TroopSplit(int Defended, int Staging, int Garrisons, int Fleets, int Enroute);

/// <summary>
/// Economy (version 7): Usable mines and refineries, their allocation pairs (capacity / allocated), and the free
/// raw-material and energy slots of the side's own systems (raw - used raw, energy - used energy).
/// </summary>
public sealed record EconomyStats(int Mines, int Refineries, int MineCapacity, int MineAllocated, int RefineryCapacity,
    int RefineryAllocated, int FreeRaw, int FreeEnergy);

/// <summary>One checkpoint row of one game.</summary>
public sealed record Checkpoint(int Game, int Seed, Owner OpenSWR, int Day, SideStats Alliance, SideStats Empire);

/// <summary>
/// One mission kind of the openswr side: missions started, attempts that succeeded (task Succeeded) and failed (task
/// Failed), and missions that ended otherwise: foiled (completion FoiledEnRoute / Foiled) or ended early without a
/// success (any completion other than None and Done while the task has not Succeeded, e.g. no valid member, target
/// gone, diplomacy at full support; a rescue that freed its captive ends with ObjectiveInvalid after its task
/// Succeeded and is not counted), as seen while the mission is registered.
/// </summary>
public sealed record MissionCount(int Started, int Succeeded, int Failed, int Ended = 0)
{
    /// <summary>Adds the counts of two mission kinds field by field.</summary>
    public static MissionCount operator +(MissionCount a, MissionCount b) => new(a.Started + b.Started,
        a.Succeeded + b.Succeeded, a.Failed + b.Failed, a.Ended + b.Ended);
}

/// <summary>
/// Why a system changed owner (observed by the runner around the change; Inferred classification, see
/// <see cref="Match.Cause"/>).
/// </summary>
public enum ChangeCause
{
    /// <summary>Troops took the system.</summary>
    Troops,
    /// <summary>An uprising turned the system.</summary>
    Uprising,
    /// <summary>Support won through diplomacy.</summary>
    Diplomacy,
    /// <summary>The owner abandoned the system.</summary>
    Abandonment,
    /// <summary>The system was destroyed.</summary>
    Destruction,
    /// <summary>None of the other causes.</summary>
    Other
}

/// <summary>One system owner change: day, system, old and new owner, cause.</summary>
public sealed record OwnerChange(int Day, uint System, Owner From, Owner To, ChangeCause Cause);

/// <summary>
/// One system lost to troop assault (version 6 measurement): day, loser, the system's value for the loser at the start
/// of the day before (real state), the loser's troops there then, the attacker's troops there after the change, an
/// attacker fleet in orbit for 1 day or more before the loss, border (an attacker system within ReachDays at speed 100)
/// or interior.
/// </summary>
public sealed record AssaultLoss(int Day, Owner Loser, int Value, int TroopsBefore, int Landed, bool Orbit, bool Border,
    bool Defended = false,
    int FightersBefore = 0, int GunsBefore = 0, bool BattleBefore = false);

/// <summary>Production categories of the mix table.</summary>
public enum ProductCategory
{
    /// <summary>Capital ships.</summary>
    CapitalShips,
    /// <summary>Fighters.</summary>
    Fighters,
    /// <summary>Troop units.</summary>
    Troops,
    /// <summary>Special forces.</summary>
    SpecialForces,
    /// <summary>Production facilities.</summary>
    ProductionFacilities,
    /// <summary>Mines.</summary>
    Mines,
    /// <summary>Refineries.</summary>
    Refineries,
    /// <summary>Defence facilities.</summary>
    DefenceFacilities
}

/// <summary>
/// One finished game: the last day, the result ("openswr victory" / "original victory" when the game is over, else
/// "openswr ahead" / "original ahead" by systems owned, else "draw"), the openswr side's share of the owned systems,
/// the wall time, the player settings side, the openswr side's missions per kind.
/// </summary>
public sealed record GameResult(int Game, int Seed, Owner OpenSWR, int Day, string Result, int Score,
    double OpenSWRShare, TimeSpan Wall, List<Checkpoint> Checkpoints,
    Owner PlayerSide, SortedDictionary<MissionKind, MissionCount> Missions, List<OwnerChange> Changes,
    List<AssaultLoss> AssaultLosses,
    Dictionary<(Owner Side, int Period, ProductCategory Category), (int Units, int Maintenance)> Production,
    List<Slice>? Slices = null,
    List<(int Day, double Ms)>? Ticks = null, MaintenanceProbe? Maintenance = null,
    List<ShipTypeCount>? ShipTypes = null,
    Dictionary<string, List<double>>? Parts = null)
{
    /// <summary>+1 openswr won (victory or ahead), -1 lost, 0 draw.</summary>
    public bool Won => Score > 0;
    /// <summary>The openswr side lost: the score is negative.</summary>
    public bool Lost => Score < 0;
}

/// <summary>
/// Headless matches of the OpenSWR AI against the original AI, both sides computer controllers, run through the clock
/// (12 ticks per day) with the automatic battle engine, as the soak test does (without its forced battles and save
/// checkpoints).
/// </summary>
public static partial class Match
{
    /// <summary>Clock ticks per game day.</summary>
    public const int TicksPerDay = 12;
    /// <summary>
    /// GameSettings.PlayerSide of every game: the side whose difficulty column of the TB settings applies
    /// (GameSettings.Column), as in the soak test. Both sides are computer controllers here; the other side plays with
    /// that column too.
    /// </summary>
    public const Owner PlayerSide = Owner.Alliance;

    /// <summary>Default seeds (the soak test's), so runs without --seed are reproducible.</summary>
    public static readonly int[] DefaultSeeds = [874334749, 401859171, 532947196, 445898697, 12345, 99991, 260732950,
        421765374];

    /// <summary>
    /// Plays one game until the clock reaches day <paramref name="days"/> or the game is over: openswr on
    /// <paramref name="openswr"/>'s side, the original AI on the other (its own UI generator, seeded from the seed and
    /// side as in the soak test). A row every <paramref name="every"/> days and at the end. <paramref name="salt"/>
    /// shifts the original AI's UI generator seed only (0 = as before): same galaxy and setup, another draw of the
    /// original's decisions, for measuring a baseline's noise.
    /// </summary>
    public static GameResult Play(GameDefinitions definitions, int game, int seed, Owner openswr, int galaxy,
        int difficulty, int days, int every = 50,
        Action<Checkpoint>? row = null,
        System.Collections.Immutable.ImmutableHashSet<OpenSWRController.V7>? features = null,
        SliceRecorder? slices = null,
        double huntGate = OpenSWRController.MinHuntSuccess, int salt = 0, GameReplay? replay = null,
        bool liveAi = false)
    {
        var watch = Stopwatch.StartNew();
        // The OpenSWR AI's measurement lists.
        OpenSWRController Probed(OpenSWRController c)
        {
            c.Recorder = new MatchRecorder(slices is not null);
            return c;
        }
        // A replay: the logged game's settings and commands; with liveAi its computer side decides again.
        GameState state = replay?.Create(definitions,
            c => !liveAi ? null
            : replay.LiveController(c) switch { OpenSWRController ai => Probed(ai), var other => other })
            ?? NewGame.Create(new GameSettings(PlayerSide, galaxy, difficulty, 0, seed,
            Opponent: ComputerOpponent.OpenSWR), definitions);
        foreach (Owner side in replay is null ? new[] { Owner.Alliance, Owner.Empire } : [])
        {
            // Only the original AI reads it.
            int ui = SideSeed(seed, side) + salt;
            var rand = new UiRandom(() => ui);
            state.Controllers[side] = side == openswr
                ? Probed(new OpenSWRController(side)
                {
                    Features = features ?? OpenSWRController.DefaultFeatures,
                    HuntGate = huntGate
                })
                : new ComputerController(side) { Rand = n => rand.Rand(n) };
            state.Sides[side].Speed = TicksPerDay;
        }
        var commands = new Dictionary<Owner, int> { [Owner.Alliance] = 0, [Owner.Empire] = 0 };
        state.Clock.Executed += (c, r) =>
        {
            if (r.Success && c.Type is not (CommandType.TickToken or CommandType.GameSpeed)
                && commands.ContainsKey(c.Side))
            {
                commands[c.Side]++;
            }

            if (r.Success && c.Type is >= CommandType.Bombard and <= CommandType.BombardDestroy
                && c.ArgRef is StarSystem at)
            {
                slices?.Bombard.Order(c.Side, c.Type, at);
            }
        };
        // The engine runs every battle (a replay feeds the logged commanded battles).
        state.BattleResults ??= _ => null;
        // Battle reports (won side per battle).
        state.BattleTrace = [];
        // Strike records and assault duels (no draw): bombardment and assault measurement.
        if (slices is not null)
        {
            (state.StrikeTrace, state.AssaultTrace) = ([], []);
            // Story and Force posts (no sim effect): the Jedi path measurement reads Luke's duels from them.
            state.StoryTrace = [];
        }
        // Mission TaskStatus changes; read and cleared every tick.
        state.FactTrace = [];
        var owners = new Dictionary<uint, (Owner Owner, MissionKind Kind)>();
        var missions = new SortedDictionary<MissionKind, MissionCount>();
        void Count(MissionKind kind, MissionCount add) =>
            missions[kind] = missions.GetValueOrDefault(kind, new(0, 0, 0)) + add;
        var ended = new HashSet<uint>();
        void Missions()
        {
            foreach (Mission m in state.Missions.Where(m => !owners.ContainsKey(m.Ref)))
            {
                owners[m.Ref] = (m.Owner, m.Kind);
                if (m.Owner == openswr)
                {
                    Count(m.Kind, new(1, 0, 0));
                }
            }
            // Foiled (FoiledEnRoute / Foiled), or ended early without a success (a rescue that succeeded ends with
            // ObjectiveInvalid after its task Succeeded: not counted).
            foreach (Mission m in state.Missions.Where(m => m.Owner == openswr
                && (m.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled
                || m.CompletionStatus is not (MissionCompletion.None or MissionCompletion.Done)
                && m.TaskStatus != MissionTaskStatus.Succeeded)
                         && ended.Add(m.Ref)))
            {
                Count(m.Kind, new(0, 0, 0, 1));
            }

            foreach (Fact f in state.FactTrace!.Where(f => f.Kind == FactKind.TaskStatus
                && (MissionTaskStatus)f.New is MissionTaskStatus.Failed or MissionTaskStatus.Succeeded))
            {
                if (owners.TryGetValue(f.Object, out (Owner Owner, MissionKind Kind) o) && o.Owner == openswr)
                {
                    Count(o.Kind,
                    (MissionTaskStatus)f.New == MissionTaskStatus.Succeeded ? new(0, 1, 0) : new(0, 0, 1));
                }
            }

            state.FactTrace!.Clear();
        }
        // Owner changes: each tick compared with the state before it (owner, Uprising, the owner's Usable troops
        // there).
        var changes = new List<OwnerChange>();
        var before = state.Systems.ToDictionary(s => s, Snapshot);
        // Version 6: assault losses and the production mix.
        var assaults = new List<AssaultLoss>();
        // The owner's troops and the system's value for its owner at the start of the previous day (facilities change
        // owner with the system, so the value is taken before the loss).
        var yesterday = state.Systems.ToDictionary(s => s, s => (Troops: 0, Value: 0, Fighters: 0, Guns: 0));
        Dictionary<StarSystem, (int Troops, int Value, int Fighters, int Guns)> today = yesterday;
        // Version 7: the openswr side's covered defence targets at the start of the previous day.
        HashSet<StarSystem> defendedYesterday = [];
        HashSet<StarSystem> defendedToday = [];
        int troopDay = state.Day;
        // First day of a continuous foreign fleet presence.
        var orbitSince = new Dictionary<StarSystem, int>();
        int OwnTroops(StarSystem s,
            Owner o) => s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == o);
        var production = new Dictionary<(Owner, int, ProductCategory), (int, int)>();
        int created = state.Created.Count;
        int startObjects = created;
        void Owners()
        {
            if (state.Day != troopDay)
            {
                (yesterday, troopDay) = (today, state.Day);
                (defendedYesterday, defendedToday) = (defendedToday,
                    (state.Controllers[openswr] as OpenSWRController)?.DefendedSystems.ToHashSet() ?? []);
                Dictionary<Owner, Sector?> homes = new[] { Owner.Alliance, Owner.Empire }.ToDictionary(o => o,
                    o => OpenSWRController.HomeSector(state, o));
                today = state.Systems.ToDictionary(s => s, s => (OwnTroops(s, s.Owner),
                    s.Owner is Owner.Alliance or Owner.Empire
                    ? OpenSWRController.SystemValue(state, s.Owner, s, homes[s.Owner], x => (x.Owner, x.Populated)) : 0,
                    s.Contents.Count(x => x.Owner == s.Owner && x.Usable
                    && Family.Of(x.Type) is >= Families.Fighter and < Families.Headquarters),
                    s.Contents.Count(x => x.Owner == s.Owner && x.Usable
                    && Family.Of(x.Type) is >= Families.IonCannon and < Families.PlanetaryShield)));
            }
            foreach (StarSystem s in state.Systems)
            {
                bool foreign = false;
                foreach (GameObject x in s.Contents)
                {
                    if (x is Fleet f && f.Usable && f.Existing && f.Owner is Owner.Alliance or Owner.Empire
                        && f.Owner != s.Owner)
                    {
                        foreign = true;
                        break;
                    }
                }
                if (!foreign)
                {
                    orbitSince.Remove(s);
                }
                else
                {
                    orbitSince.TryAdd(s, state.Day);
                }
            }
            foreach (StarSystem s in state.Systems)
            {
                (Owner Owner, bool Uprising, int OwnerTroops) was = before[s];
                if (s.Owner != was.Owner)
                {
                    ChangeCause cause = Cause(s, was.Uprising, was.OwnerTroops);
                    changes.Add(new(state.Day, s.Ref, was.Owner, s.Owner, cause));
                    if (cause == ChangeCause.Troops && was.Owner is Owner.Alliance or Owner.Empire)
                    {
                        Owner loser = was.Owner;
                        bool border = state.Systems.Any(x => x.Owner == s.Owner && x != s
                            && Orders.TravelDays(state, x, s, 100) <= OpenSWRController.ReachDays);
                        bool orbit = orbitSince.TryGetValue(s, out int since) && state.Day - since >= 1;
                        (int troopsBefore, int value, int fighters, int guns) = yesterday.GetValueOrDefault(s);
                        bool battle = (state.BattleTrace ?? []).Any(b => b.System == s && state.Day - b.Day <= 3);
                        assaults.Add(new(state.Day, loser, value, troopsBefore, OwnTroops(s, s.Owner), orbit, border,
                            loser == openswr && defendedYesterday.Contains(s),
                            fighters, guns, battle));
                    }
                }
                before[s] = Snapshot(s);
            }
            for (; created < state.Created.Count; created++)
            {
                GameObject o = state.Created[created];
                if (o.Owner is not (Owner.Alliance or Owner.Empire) || Category(o.Type) is not { } category)
                {
                    continue;
                }

                (Owner Owner, int, ProductCategory category) key = (o.Owner, (state.Day - 1) / 100, category);
                (int n, int m) = production.GetValueOrDefault(key);
                production[key] = (n + 1, m + state.MaintenanceCost(o.Type));
            }
        }
        // Wall time of each clock step (sim and both controllers; probes excluded): the Godot screen runs the step on
        // its main thread.
        var ticks = new List<(int Day, double Ms)>();
        var maintenance = new MaintenanceProbe(state);
        var checkpoints = new List<Checkpoint>();
        void Check()
        {
            var c = new Checkpoint(game, seed, openswr, state.Day, Stats(state, Owner.Alliance, commands),
                Stats(state, Owner.Empire, commands));
            checkpoints.Add(c);
            row?.Invoke(c);
        }
        // A replay ends with its log.
        bool Logged() => replay is null || state.Clock.Tick < replay.LastTick;
        // Ends when the clock reaches day `days` (or at game over).
        while (state.Day < days && !state.GameOver && Logged())
        {
            int day = state.Day;
            int start = state.Clock.Tick;
            while (state.Day == day && !state.GameOver && Logged())
            {
                replay?.BeforeStep();
                long stepStart = Stopwatch.GetTimestamp();
                state.Clock.Step(state);
                ticks.Add((day, Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds));
                Missions();
                Owners();
                // An observer: no draw, no write.
                slices?.Objectives.Tick(state);
                // A logged game runs at the player's speed.
                int limit = 3 * Math.Max(TicksPerDay, state.Clock.TicksPerDay);
                if (state.Clock.Tick
                    - start > limit)
                {
                    throw new InvalidOperationException(
                    $"seed {seed}: day {day} did not finish in {limit} ticks");
                }
            }
            // Version 9: time slices (an observer: no draw, no write).
            if (state.Day != day)
            {
                slices?.Day(state, changes);
            }

            if (state.Day != day)
            {
                maintenance.Day(state, changes);
            }

            if (state.Day % every == 0 && state.Day != day)
            {
                Check();
            }
        }
        // A victory ends the game inside a day, after that day's slices: score the final state.
        if (state.GameOver)
        {
            slices?.Objectives.Score(state, changes);
        }

        if (checkpoints.Count == 0 || checkpoints[^1].Day != state.Day)
        {
            Check();
        }

        Checkpoint last = checkpoints[^1];
        Owner other = openswr == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        int Systems(Owner side) => (side == Owner.Alliance ? last.Alliance : last.Empire).Systems;
        int mine = Systems(openswr);
        int theirs = Systems(other);
        (string result, int score) = state.GameOver && state.Winner == openswr ? ("openswr victory", 1)
            : state.GameOver && state.Winner == other ? ("original victory", -1)
            : mine > theirs ? ("openswr ahead", 1) : mine < theirs ? ("original ahead", -1) : ("draw", 0);
        var measured = (state.Controllers[openswr] as OpenSWRController)?.Recorder as MatchRecorder;
        if (slices is not null
            && measured is { RefusedEstimates: { } refused })
        {
            slices.RefusedAttempts.AddRange(refused);
        }

        if (slices is not null && measured is { IntelAges: { } ages })
        {
            slices.IntelAges.AddRange(ages);
        }

        if (slices is not null && measured is { TroopRoomLog: { } room } roomer)
        {
            slices.TroopRoom.Add([.. room]);
            slices.OwnLandings.AddRange(roomer.OwnLandings);
        }
        if (slices is not null && measured is { NoLaunchLog: { } why } launcher)
        {
            slices.NoLaunch.AddRange(why);
            slices.AttackLaunches += launcher.AttackLaunches;
        }
        if (slices is not null && measured is { AssaultLossesSeen: { } seen })
        {
            slices.AssaultLossesSeen.AddRange(seen);
        }
        // Hunt measurement.
        if (slices is not null && measured is { } hunter)
        {
            slices.Objectives.Hunted(hunter);
        }

        if (slices is not null && measured is { PivotEvents: { } pivots, RetryRecords: { } retries })
        {
            slices.PivotEvents.AddRange(pivots);
            slices.RetryRecords.AddRange(retries);
            slices.FewerDecoys += measured.FewerDecoys;
        }
        // RimFirst measurement.
        if (measured is { RimDropped.Count: > 0 } rim)
        {
            var dropped = rim.RimDropped.Distinct().Select(r => state.Systems.First(s => s.Ref == r)).ToList();
            Console.WriteLine(
                $"  game {game}: rim drops {rim.RimDropped.Count} at {dropped.Count} systems, held at end {dropped.Count(s => s.Owner == openswr)}, enemy-held at end {dropped.Count(s => s.Owner == (openswr == Owner.Alliance ? Owner.Empire : Owner.Alliance))}, rim systems owned {state.Systems.Count(s => s.Owner == openswr && !s.Sector.IsCore)}");
        }
        return new(game, seed, openswr, state.Day, result, score,
            mine + theirs == 0 ? 0 : (double)mine / (mine + theirs), watch.Elapsed, checkpoints,
            state.Settings.PlayerSide, missions, changes, assaults, production, slices?.Slices, ticks, maintenance,
            ShipTypes.Count(state, startObjects),
            measured?.PartMs);
    }

    static SideStats Stats(GameState game, Owner side, Dictionary<Owner, int> commands)
    {
        var ai = game.Controllers.GetValueOrDefault(side) as OpenSWRController;
        Dictionary<uint, UnitRoles> roles = Roles.Compute(game, Roles.SideTypes(game, side));
        UnitRoles? R(GameObject o) => roles.GetValueOrDefault(o.Type);
        var fleetShips = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f.Owner == side && f.Existing)
            .SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type) && x.Existing).ToList();
        int Ships(Func<UnitRoles, bool> p) => fleetShips.Where(x => R(x) is { } r && p(r))
            .Sum(x => game.MaintenanceCost(x.Type));
        var units = game.Created.Where(o => o.Owner == side && o.Existing).ToList();
        int Count(UnitKind kind, UnitRole role) => units.Count(o => R(o) is { } r && r.Kind == kind && r.Main == role);
        var enemySystems = game.Systems.Where(s => s.Owner is Owner.Alliance or Owner.Empire && s.Owner != side)
            .ToList();
        Sector? home = OpenSWRController.HomeSector(game, side);
        var highBorder = game.Systems.Where(s => s.Owner == side && !s.Destroyed
            && OpenSWRController.SystemValue(game, side, s, home, x => (x.Owner, x.Populated)) > 60
            && enemySystems.Any(e => Orders.TravelDays(game, s, e, 100) <= OpenSWRController.ReachDays)).ToList();
        bool Gun(GameObject o) => o.Owner == side && o.Usable && R(o) is { Kind: UnitKind.Defence } r
            && r[UnitRole.Gun] > 0;
        var mix = new RoleMix(
            Ships(r => !r.Interdictor && r.Main == UnitRole.Line),
            Ships(r => !r.Interdictor && r.Main == UnitRole.Screen),
            Ships(r => !r.Interdictor && r.Main == UnitRole.Carrier),
            Ships(r => !r.Interdictor && r.Main == UnitRole.Transport),
            Ships(r => r.Interdictor), Ships(r => r[UnitRole.Bombard] > 0),
            Count(UnitKind.Fighter, UnitRole.Interceptor), Count(UnitKind.Fighter, UnitRole.Bomber),
            Count(UnitKind.Fighter, UnitRole.Superiority),
            Count(UnitKind.Troop, UnitRole.Garrison), Count(UnitKind.Troop, UnitRole.Assault),
            game.Systems.Sum(s => s.Contents.Count(Gun)),
            game.Systems.Sum(s => s.Contents.Count(f => f.Owner == side && f.Usable
            && R(f) is { Kind: UnitKind.Defence, Main: UnitRole.Shield })),
            highBorder.Count, highBorder.Count(s => s.Contents.Any(Gun)));
        HashSet<StarSystem> defended = ai?.DefendedSystems.ToHashSet() ?? [];
        HashSet<StarSystem> staging = ai?.StagingSystems.ToHashSet() ?? [];
        int d = 0;
        int st = 0;
        int g = 0;
        int fl = 0;
        int en = 0;
        foreach (GameObject t in game.Created.Where(o => Family.IsTroop(o.Type) && o.Owner == side && o.Existing))
        {
            if (t.Enroute)
            {
                en++;
            }
            else if (t.Container is StarSystem s)
            {
                if (staging.Contains(s))
                {
                    st++;
                }
                else if (defended.Contains(s))
                {
                    d++;
                }
                else
                {
                    g++;
                }
            }
            else
            {
                fl++;
            }
        }

        var own = game.Systems.Where(s => s.Owner == side && !s.Destroyed).ToList();
        var eco = game.Facilities.Where(f => f.Owner == side && f.Usable && f.IsMineOrRefinery).ToList();
        var mines = eco.Where(f => Family.Of(f.Type) == Families.Mine).ToList();
        var refineries = eco.Where(f => Family.Of(f.Type) == Families.Refinery).ToList();
        var economy = new EconomyStats(mines.Count, refineries.Count, mines.Sum(f => f.Capacity),
            mines.Sum(f => f.Allocated),
            refineries.Sum(f => f.Capacity), refineries.Sum(f => f.Allocated),
            own.Sum(s => Math.Max(0, s.RawMaterials - s.UsedRaw)), own.Sum(s => Math.Max(0, s.Energy - s.UsedEnergy)));
        var ships = game.Created.Where(o => Family.IsCapitalShip(o.Type) && o.Owner == side && o.Existing).ToList();
        int fighterCapacity = ships.Sum(x
            => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == x.Type)?.FighterCapacity ?? 0));
        int aboard = ships.Sum(x => x.Contents.Count(y => Family.Of(y.Type) is >= Families.Fighter
            and < Families.Headquarters && y.Existing));
        int fighters = game.Created.Count(o => Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters
            && o.Owner == side && o.Existing);
        var fleets = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).Where(f => f.Owner == side && f.Existing)
            .ToList();
        List<BattleReport> battles = game.BattleTrace ?? [];
        return new(
            game.Systems.Count(s => s.Owner == side && !s.Destroyed),
            fleets.Count(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)),
            fleets.Sum(f => f.Contents.Count(x => Family.IsCapitalShip(x.Type) && x.Existing)),
            game.Created.Count(o => Family.IsTroop(o.Type) && o.Owner == side && o.Existing),
            battles.Count(b => b.Sides.Contains(side) && b.Won == side),
            battles.Count(b => b.Sides.Contains(side) && b.Won is Owner.Alliance or Owner.Empire && b.Won != side),
            commands[side],
            game.Facilities.Count(f => f.Owner == side && f.Usable && Family.Of(f.Type) == Families.Shipyard),
            game.Facilities.Count(f => f.Owner == side && f.Usable
            && Family.Of(f.Type) is >= Families.Shipyard and < Families.ManufacturingEnd),
            game.Sides[side].MaintenanceCapacity, game.Sides[side].MaintenanceAllocated,
            new TroopSplit(d, st, g, fl, en), economy, fighters, Math.Max(0, fighterCapacity - aboard), fighterCapacity,
            mix);
    }

    /// <summary>
    /// The original AI's UI generator seed for one side: the game seed with the side's place value (1 or 2) flipped,
    /// added when the seed lacks it and taken away when it has it.
    /// </summary>
    static int SideSeed(int seed, Owner side)
    {
        uint place = (uint)side;
        bool has = (uint)seed / place % 2 == 1;
        return has ? seed - (int)place : seed + (int)place;
    }

    /// <summary>Header line of the checkpoint CSV.</summary>
    public const string CsvHeader =
        "game,seed,openswr,day,side,systems,fleets,capital_ships,troops,battles_won,battles_lost,commands,shipyards,"
        + "production_facilities,capacity,allocated,"
        + "troops_defended,troops_staging,troops_garrisons,troops_fleets,troops_enroute,mines,refineries,mine_capacity,"
        + "mine_allocated,refinery_capacity,refinery_allocated,free_raw,free_energy,fighters,fighter_room,"
        + "fighter_capacity";
}
