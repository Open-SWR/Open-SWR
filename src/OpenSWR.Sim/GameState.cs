namespace OpenSWR.Sim;

/// <summary>Object owner: side 1, side 2, or 3 = neutral / galaxy.</summary>
public enum Owner
{
    /// <summary>No owner.</summary>
    None = 0,
    /// <summary>The Alliance side.</summary>
    Alliance = 1,
    /// <summary>The Empire side.</summary>
    Empire = 2,
    /// <summary>Neutral or galaxy.</summary>
    Neutral = 3
}

/// <summary>
/// Observable state event, as the trace tool logs it. Kind is a notification run (Existing, Usable, owner,
/// HyperdriveActive, Completed, mission ready, phase, parent, role mission key; Old / New as carried: parent SdRef (no
/// parent = the staging container), agent mission SdRef (none = 2)).
/// Mission TaskStatus or CompletionStatus change: Old and New as carried.
/// Travel timer start: Old = Base, New = fire day.
/// </summary>
public readonly record struct Fact(int Day, FactKind Kind, uint Object, long Old, long New);

/// <summary>
/// Observable state event kinds: the original's notification ids, plus the mission status changes and travel starts.
/// </summary>
public enum FactKind
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>A mission task status changed.</summary>
    TaskStatus,
    /// <summary>A mission completion status changed.</summary>
    CompletionStatus,
    /// <summary>An object started or stopped existing.</summary>
    ExistingChanged,
    /// <summary>An object became usable or unusable.</summary>
    UsableChanged,
    /// <summary>The owner changed.</summary>
    OwnerChanged,
    /// <summary>The hyperdrive state changed.</summary>
    HyperdriveChanged,
    /// <summary>An object was completed.</summary>
    Completed,
    /// <summary>A mission became ready.</summary>
    MissionReady,
    /// <summary>A mission phase changed.</summary>
    MissionPhase,
    /// <summary>The parent changed.</summary>
    ParentChanged,
    /// <summary>An agent's mission changed.</summary>
    AgentMission,
    /// <summary>Travel timer start (Old = Base, New = fire day).</summary>
    TravelStart,
}

/// <summary>
/// The computer side's controller (openswr option, not in the original): the original-faithful AI or openswr's own AI.
/// </summary>
public enum ComputerOpponent
{
    /// <summary>The original-faithful computer opponent.</summary>
    Original,
    /// <summary>OpenSWR's own computer opponent.</summary>
    OpenSWR
}

/// <summary>New-game options, including the OpenSWR opponent and optional campaign rules.</summary>
public sealed record GameSettings(Owner PlayerSide, int GalaxySize, int Difficulty, int VictoryFlag, int Seed,
    bool HeadToHead = false, ComputerOpponent Opponent = ComputerOpponent.Original, bool NoNaturalDisasters = false,
    bool NoResourceDepletion = false, bool NoResourceDiscoveries = false, bool NoBountyHunters = false,
    bool NoRandomPrisonerEscapes = false)
{
    /// <summary>TB settings column: 1 + 3*(side - 1) + difficulty; head to head = 7.</summary>
    public int Column => HeadToHead ? 7 : 1 + 3 * ((int)PlayerSide - 1) + Difficulty;
}

/// <summary>A yes / no per side: which sides observe an object, see it live, or acknowledged it.</summary>
public readonly record struct SideSet(bool Alliance, bool Empire)
{
    /// <summary>The empty set of sides.</summary>
    public static readonly SideSet None = default;
    /// <summary>The set of both sides.</summary>
    public static readonly SideSet Both = new(true, true);
    /// <summary>The value of a side; false for any other owner.</summary>
    public bool this[Owner side] => side == Owner.Alliance ? Alliance : side == Owner.Empire && Empire;
    /// <summary>This set with the value of one side replaced (other owners change nothing).</summary>
    public SideSet With(Owner side, bool value) =>
        side == Owner.Alliance ? this with { Alliance = value } : side == Owner.Empire ? this with
        { Empire = value } : this;
    /// <summary>Only the given side (none for neutral).</summary>
    public static SideSet Only(Owner side) => None.With(side, true);
}

/// <summary>
/// The critical-hit counters of a capital ship, in counter order (the repair pick walks them in this order).
/// </summary>
public enum CriticalSlot
{
    /// <summary>ShieldRechargeRateCH.</summary>
    ShieldRecharge,
    /// <summary>WeaponRechargeRateCH.</summary>
    WeaponRecharge,
    /// <summary>TractorBeamPowerCH.</summary>
    TractorBeam,
    /// <summary>SpeedCH.</summary>
    Speed,
    /// <summary>PrimaryHyperdriveModifier: the primary hyperdrive is out.</summary>
    PrimaryHyperdrive,
    /// <summary>BackupHyperdriveModifier: the backup hyperdrive is out.</summary>
    BackupHyperdrive,
}

/// <summary>Capital ship critical-hit counters, one per <see cref="CriticalSlot"/>.</summary>
public readonly record struct CriticalHitCounts(int ShieldRecharge, int WeaponRecharge, int TractorBeam, int Speed,
    int PrimaryHyperdrive, int BackupHyperdrive)
{
    /// <summary>Every counter slot in counter order.</summary>
    public static readonly CriticalSlot[] Slots = Enum.GetValues<CriticalSlot>();

    /// <summary>The counter of one slot.</summary>
    public int this[CriticalSlot k] => k switch
    {
        CriticalSlot.ShieldRecharge => ShieldRecharge,
        CriticalSlot.WeaponRecharge => WeaponRecharge,
        CriticalSlot.TractorBeam => TractorBeam,
        CriticalSlot.Speed => Speed,
        CriticalSlot.PrimaryHyperdrive => PrimaryHyperdrive,
        CriticalSlot.BackupHyperdrive => BackupHyperdrive,
        _ => throw new ArgumentOutOfRangeException(nameof(k)),
    };
    /// <summary>This set of counters with the counter of one slot replaced.</summary>
    public CriticalHitCounts With(CriticalSlot k, int value) => k switch
    {
        CriticalSlot.ShieldRecharge => this with { ShieldRecharge = value },
        CriticalSlot.WeaponRecharge => this with { WeaponRecharge = value },
        CriticalSlot.TractorBeam => this with { TractorBeam = value },
        CriticalSlot.Speed => this with { Speed = value },
        CriticalSlot.PrimaryHyperdrive => this with { PrimaryHyperdrive = value },
        CriticalSlot.BackupHyperdrive => this with { BackupHyperdrive = value },
        _ => throw new ArgumentOutOfRangeException(nameof(k)),
    };
}

/// <summary>
/// A system's control: the owner, the support control and the military control (<see cref="Systems.Control"/>).
/// </summary>
public readonly record struct SystemControl(Owner Owner, Owner Support, Owner Military);

/// <summary>Family helpers; the family constants are <see cref="Families"/>.</summary>
public static class Family
{
    /// <summary>Family of an SdRef.</summary>
    public static uint Of(uint sdRef) => SdRef.FamilyOf(sdRef);
    /// <summary>True for troop families.</summary>
    public static bool IsTroop(uint sdRef) => Of(sdRef) is >= Families.Troop and < Families.CapitalShip;
    /// <summary>True for capital ship families.</summary>
    public static bool IsCapitalShip(uint sdRef) => Of(sdRef) is >= Families.CapitalShip and < Families.Fighter;
    /// <summary>True for fighter squadron families.</summary>
    public static bool IsFighter(uint sdRef) => Of(sdRef) is >= Families.Fighter and < Families.Headquarters;
    /// <summary>True for facility families.</summary>
    public static bool IsFacility(uint sdRef) => Of(sdRef) is >= Families.Headquarters and < Families.MajorCharacter;
    /// <summary>True for special force families.</summary>
    public static bool IsSpecialForce(uint sdRef) => Of(sdRef) is >= Families.SpecialForce and < Families.Mission;
}

/// <summary>
/// An open strategy-screen window: window kind and index (the object or dialog the window is for, 0 for the single
/// windows), position, minimise slot (-1 when not minimised; slot Inferred).
/// </summary>
public sealed record SavedWindow(WindowKind Kind, int Index, int X, int Y, int Slot);

/// <summary>The complete state of a running game: objects, sides, views, clock and generators.</summary>
public sealed class GameState(GameSettings settings, GameDefinitions definitions)
{
    /// <summary>Options of the game.</summary>
    public GameSettings Settings { get; } = settings;
    /// <summary>Definitions of the install and mods.</summary>
    public GameDefinitions Definitions { get; } = definitions;
    /// <summary>Rule parameters of the settings column.</summary>
    public Params Params { get; } = new(definitions, settings.Column);
    RuleSettings? _rules;
    /// <summary>Named values of the settings column; built on first use from Params.</summary>
    public RuleSettings Rules => _rules ??= new(Params);
    /// <summary>
    /// Research candidates per side and facility family, read once: they come from the definitions only, which do not
    /// change during a game.
    /// </summary>
    internal Dictionary<(Owner Side, uint Family), List<SdRecord>> ResearchCandidates { get; } = [];
    /// <summary>The game generator.</summary>
    public GameRandom Random { get; } = new(settings.Seed);

    /// <summary>Sectors of the galaxy.</summary>
    public List<Sector> Sectors { get; } = [];
    /// <summary>
    /// All placed systems in registry order: core family (144) by Index, then rim family (146) by Index.
    /// </summary>
    public List<StarSystem> Systems { get; } = [];
    /// <summary>All characters in registry order.</summary>
    public List<Character> Characters { get; } = [];
    /// <summary>Fleets incl. placeholders in creation order (= registry order: auto ids increase).</summary>
    public List<Fleet> Fleets { get; } = [];
    /// <summary>System with the Empire headquarters.</summary>
    public StarSystem? HeadquartersSystem { get; set; }
    /// <summary>
    /// Processing facilities in creation order (= registry order within a family: auto ids increase).
    /// </summary>
    public List<Facility> Facilities { get; } = [];
    /// <summary>
    /// Every object with an auto id (units, facilities, fleets, missions), in creation order; destroyed ones stay
    /// listed.
    /// </summary>
    public List<GameObject> Created { get; } = [];
    /// <summary>Missions (manager 248's contents) in creation order.</summary>
    public List<Mission> Missions { get; } = [];
    /// <summary>Fixed object id of the staging container, the original's.</summary>
    const uint StagingId = 3;
    /// <summary>Fixed object id of manager 248, the original's.</summary>
    const uint MissionManagerId = 6;
    /// <summary>First auto id: the id after the step-9 abodes (Index up to 1153).</summary>
    const uint FirstAutoId = 1154;

    /// <summary>Staging container Refs.Staging: destroyed objects end here by their final move notification.</summary>
    public GameObject Staging { get; } = new(Refs.Staging, Owner.Neutral, StagingId);
    /// <summary>
    /// Manager 248 (fixed id MissionManagerId): the container missions are created in; Created, Completed, Existing
    /// and Usable from setup step 9.
    /// </summary>
    public GameObject MissionManager { get; } = new(Refs.MissionManager, Owner.Neutral, MissionManagerId);
    /// <summary>
    /// Manager 250 flag "Emperor at Coruscant": Palpatine Refs.Palpatine is Usable, not Captured, his parent
    /// is Coruscant itself, and Coruscant's owner is 2. Empire characters get LeadershipAdjustment G
    /// EmperorLeadershipBonus while it is set. Evaluated on read (the original recomputes it in manager 250 hooks).
    /// </summary>
    public bool EmperorAtCoruscant => Known.Palpatine is { Usable: true, Captured: false } p
        && p.Container is StarSystem { Type: Refs.Coruscant, Owner: Owner.Empire };
    /// <summary>Sector-wave gate: tick of the counters and per-side counts.</summary>
    public int WaveTick { get; set; }
    /// <summary>Sector wave counts per side.</summary>
    public Dictionary<Owner, int> WaveCounts { get; } = [];
    /// <summary>
    /// Owner changes per system in <see cref="WavedTick"/>, for the cap on the sector waves they start. Not saved:
    /// saves fall between ticks.
    /// </summary>
    public Dictionary<StarSystem, int> WavedSystems { get; } = [];
    /// <summary>The tick of <see cref="WavedSystems"/>.</summary>
    public int WavedTick { get; set; }
    /// <summary>State of the Alliance and the Empire side objects.</summary>
    public Dictionary<Owner, SideState> Sides { get; } = new()
    { [Owner.Alliance] = new(Refs.AllianceSide), [Owner.Empire] = new(Refs.EmpireSide) };
    /// <summary>Well-known game objects by fixed ref (<see cref="KnownObjects"/>).</summary>
    KnownObjects? _known;
    /// <summary>Well-known objects such as the major characters.</summary>
    public KnownObjects Known => _known ??= new(this);
    /// <summary>Event clock of the game.</summary>
    public Clock Clock { get; } = new();
    /// <summary>Timer slots by (type, target reference).</summary>
    public Dictionary<(TimerType Type, uint Target), TimerSlot> Timers { get; } = [];
    /// <summary>Clock day; setup runs on day 1.</summary>
    public int Day => Clock.Day;
    /// <summary>
    /// "battle management required" flag, set by battle pending notification (BattlePending set); read by host stage
    /// 13.
    /// </summary>
    public bool BattleRequired { get; set; }
    /// <summary>
    /// The system picked by the battle start walk while a controller has not answered (host state 6; not saved: a save
    /// is refused then).
    /// </summary>
    public StarSystem? HostedBattle { get; internal set; }
    /// <summary>
    /// Space battle results (replay input): asked for each battle start; null = no recorded result, the battle is run
    /// by the automatic engine or, when a side took command, as a tactical battle.
    /// </summary>
    public Func<StarSystem, BattleResult?>? BattleResults { get; set; }
    /// <summary>
    /// The running tactical battle (host states 7 / 20) while the host waits for it with
    /// <see cref="HostedBattle"/> set; the front end runs its turns until <see cref="TacticalBattle.Done"/>. Not saved
    /// (a save is refused then).
    /// </summary>
    public TacticalBattle? Tactical { get; internal set; }
    /// <summary>The tactical battle's units for its report (taken at the battle start).</summary>
    internal List<GameObject>? TacticalUnits { get; set; }
    /// <summary>Game-ready flag = (init step = 26), set after step 25; no notification is created before.</summary>
    public bool Ready { get; set; }
    /// <summary>
    /// Optional log of observable state events (differential tests, <see cref="Fact"/>); no behaviour change.
    /// </summary>
    public List<Fact>? FactTrace { get; set; }
    /// <summary>Test hook: a lock decrement that hit the floor at 0 (a lost lock). Not saved.</summary>
    public Action<GameObject>? LockFloor { get; set; }
    /// <summary>The attached debug log of commands and battles; null = none. Not saved.</summary>
    public GameLog? DebugLog { get; internal set; }
    /// <summary>
    /// When set, every hosted space battle appends its report (<see cref="Messages"/>, battle windows; not saved).
    /// </summary>
    public List<BattleReport>? BattleTrace { get; set; }
    /// <summary>
    /// When set, every bombardment / assault appends its record (<see cref="Messages"/> type Strike; not saved).
    /// </summary>
    public List<StrikeReport>? StrikeTrace { get; set; }
    /// <summary>When set, every assault appends its duel detail (measurement only; not saved, no draw).</summary>
    public List<AssaultDetail>? AssaultTrace { get; set; }
    /// <summary>
    /// When set, every InformantIncident pulse appends its record (<see cref="Messages"/> type Informants; not saved).
    /// </summary>
    public List<InformantReport>? InformantTrace { get; set; }
    /// <summary>
    /// When set, every galaxy event timer Disaster / timer ResourceEvent that changes the system appends its record
    /// (<see cref="Messages"/> type ResourceEvent; not saved).
    /// </summary>
    public List<ResourceReport>? ResourceTrace { get; set; }
    /// <summary>
    /// When set, every story / Force UI notification appends its record (<see cref="Messages"/> story and Force message
    /// types; not saved).
    /// </summary>
    public List<StoryEvent>? StoryTrace { get; set; }
    /// <summary>
    /// The context of the running duel pairing / resolution (kind-4 groups of type 36); 0 outside one. Not saved.
    /// </summary>
    internal int StoryGroup { get; set; }
    int _storyGroups;
    internal int NextStoryGroup() => ++_storyGroups;
    /// <summary>
    /// Posts a story / Force UI notification (only after game-ready): <paramref name="live"/> = the sides whose
    /// views post it (default: the key's live views at the post); key none = a manager (248 / 250). No sim effect.
    /// </summary>
    internal void StoryPost(StoryPostKind kind, GameObject? key, long old, long now, GameObject? other = null,
        SideSet? live = null)
    {
        if (StoryTrace is null || !Ready)
        {
            return;
        }

        StoryTrace.Add(new(Day, kind, key, live ?? Combat.LiveSides(key!), old, now, other, StoryGroup));
    }
    /// <summary>
    /// Open strike: every object destroyed meanwhile with its live views and Completed at the destroy.
    /// </summary>
    internal List<(GameObject Unit, SideSet Live, bool Completed)>? StrikeDestroys { get; set; }
    internal void Record(FactKind kind, uint obj, long old, long now) => FactTrace?.Add(new(Day, kind, obj, old, now));
    /// <summary>
    /// Side controllers by side (side 1 first; <see cref="Ai.Controller"/>): human or computer. Empty = no controller
    /// stages (tests, command replays inject the recorded commands instead).
    /// </summary>
    public SortedDictionary<Owner, Ai.Controller> Controllers { get; } = [];
    /// <summary>
    /// Controller messages: their own type space, posted by side views on a field change and routed by side; queued
    /// during the tick and delivered in stage 6 of the same tick (<see cref="Ai.Controller.Deliver"/>). Only sides with
    /// a controller and a live view of the object get one (a frozen view does not change). shortcut: not saved (a save
    /// taken after a mid-day UI order before the next tick drops them); save them when saves can happen inside a tick.
    /// </summary>
    internal List<(Owner Side, ViewMessageType Type, GameObject Object, GameObject? A, GameObject? B)> Messages
    { get; } = [];

    /// <summary>
    /// Posts a view message to every side with a controller whose view of the object is live (only while the game
    /// runs).
    /// </summary>
    internal void ViewMessage(ViewMessageType type, GameObject o, GameObject? a = null, GameObject? b = null)
    {
        if (Controllers.Count == 0 || !Ready)
        {
            return;
        }

        foreach (Owner side in Controllers.Keys)
        {
            if (Knowledge.IsLive(o, side))
            {
                Messages.Add((side, type, o, a, b));
            }
        }
    }

    /// <summary>
    /// A refresh of a frozen view (it became live) posts one message per field that differs from the view:
    /// view field parent; view fields owner, Usable, Created, Completed, Destroyed (view Destroyed with a parent),
    /// Enroute, Damaged, system fields Support / Populated / Explored / Uprising / NeverBeenControlled / Battle /
    /// Blockade, manager queue count, mission TaskStatus / CompletionStatus. Only the fields the views keep are
    /// compared; base order verified, class-field order Inferred.
    /// </summary>
    internal void ViewRefreshed(GameObject o, Owner side)
    {
        if (!Controllers.ContainsKey(side) || !Ready)
        {
            return;
        }
        // None = a fresh view: owner 3, no parent, no flags set.
        Views.TryGetValue((o, side), out View? v);
        void Post(bool differs, ViewMessageType type, GameObject? a = null, GameObject? b = null)
        {
            if (differs)
            {
                Messages.Add((side, type, o, a, b));
            }
        }
        // Copy order: parent, owner, flags, Damaged, class fields
        // a fresh view sits in the side's staging view: its first real parent posts old = Refs.Staging;
        // roots without a real container (systems) keep none (Inferred, as Knowledge.InStaging).
        GameObject? oldParent = v?.Parent ?? (o.Container is null ? null : Staging);
        Post(o.Container != oldParent, ViewMessageType.Parent, o.Container, oldParent);
        Post(o.Owner != (v?.Owner ?? Owner.Neutral), ViewMessageType.Owner);
        Post(o.Usable != (v?.Usable ?? false), ViewMessageType.Usable);
        Post(o.Created != (v?.Created ?? false), ViewMessageType.Created);
        Post(o.Completed != (v?.Completed ?? false), ViewMessageType.Completed);
        Post(o.Destroyed != (v?.Destroyed ?? false) && o.Container is not null, ViewMessageType.Destroyed, o.Container);
        Post(o.Enroute != (v?.Enroute ?? false), ViewMessageType.Enroute);
        Post(o.Damaged != (v?.Damaged ?? false), ViewMessageType.Damaged);
        if (o is StarSystem s)
        {
            Post(s.Support != (v?.Support ?? 0), ViewMessageType.Support);
            Post(s.Populated != (v?.Populated ?? false), ViewMessageType.Populated);
            Post(s.Explored != (v?.Explored ?? false), ViewMessageType.Explored);
            Post(s.Uprising != (v?.Uprising ?? false), ViewMessageType.Uprising);
            // NeverBeenControlled copy between the Uprising and Battle copies; A = the system when the new value is
            // set.
            Post(s.NeverBeenControlled != (v?.NeverBeenControlled ?? false), ViewMessageType.NeverBeenControlled,
                s.NeverBeenControlled ? s : null);
            // Full refresh.
            Post(s.Battle != (v?.Battle ?? false), ViewMessageType.Battle);
            Post(s.Blockade != (v?.Blockade ?? false), ViewMessageType.Blockade);
        }
        // Queue count of the manager view.
        if (o is ManufacturingManager m)
        {
            Post(m.Orders.Count != (v?.QueueCount ?? 0), ViewMessageType.QueueCount);
        }
        // Mission refresh: TaskStatus before CompletionStatus.
        if (o is Mission ms)
        {
            Post(ms.TaskStatus != (v?.TaskStatus ?? 0), ViewMessageType.TaskStatus);
            Post(ms.CompletionStatus != (v?.CompletionStatus ?? 0), ViewMessageType.CompletionStatus);
        }
    }
    /// <summary>The player's message store (built by <see cref="Messages"/>; UI only; saved).</summary>
    public List<GameMessage> Log { get; } = [];
    /// <summary>The strategy screen's map filter mode (UI only; saved, re-applied on load).</summary>
    public int FilterMode { get; set; } = MapFilter.Off;
    /// <summary>
    /// The strategy screen's open windows (window count, then one descriptor per window); UI only, filled by
    /// the screen before a save, re-opened by it after a load. Stacking order bottom gives top, then the minimised ones
    /// in minimise order.
    /// </summary>
    public List<SavedWindow> Windows { get; } = [];
    /// <summary>Manager F9 distance lists, per system: the systems by ascending distance in CRT qsort order.</summary>
    public Dictionary<StarSystem, IReadOnlyList<StarSystem>> DistanceLists { get; } = [];
    /// <summary>
    /// Abodes used as mission targets (jails, story abodes), created on first use (<see cref="Abode"/>).
    /// </summary>
    public Dictionary<uint, GameObject> Abodes { get; } = [];

    /// <summary>
    /// An abode by SdRef with its step-9 owner (Alliance Jail 1; Dagobah, Hermitage 3; Empire Jail, Jabba's Palace 2),
    /// created on first use. Abodes are direct contents of the game object (no system, no coordinates; not modelled as
    /// a container here); their location is the abode itself (<see cref="Missions.Location"/>), legs to or from one
    /// take 1 day.
    /// </summary>
    public GameObject Abode(uint sdRef)
    {
        if (!Abodes.TryGetValue(sdRef, out GameObject? abode))
        {
            Abodes[sdRef] = abode = new GameObject(sdRef, sdRef switch
            {
                Prisoners.AllianceJail => Owner.Alliance,
                Refs.DagobahAbode or Refs.Hermitage => Owner.Neutral,
                _ => Owner.Empire
            }, SdRef.IndexOf(sdRef));
        }

        return abode;
    }

    /// <summary>Frozen side views (snapshots) by (object, side).</summary>
    public ViewTable Views { get; } = new();

    /// <summary>Victory state (<see cref="Victory"/>).</summary>
    public VictoryStatus VictoryState { get; set; }
    /// <summary>Game over (the victory state's GameOver): the clock stops, commands are refused.</summary>
    public bool GameOver => VictoryState.GameOver;
    /// <summary>The winner once the game is over, else none.</summary>
    public Owner Winner => VictoryState.AllianceWins ? Owner.Alliance : VictoryState.EmpireWins ? Owner.Empire
        : Owner.None;

    /// <summary>Manager 248 story flags (<see cref="Story"/>).</summary>
    public StoryFlags StoryFlags { get; set; } = new();

    uint _nextId = FirstAutoId;
    /// <summary>
    /// Auto id for objects not keyed by SD Index: one global counter in creation order, starting at FirstAutoId.
    /// </summary>
    public uint NextId() => _nextId++;
    /// <summary>The id counter itself (save games).</summary>
    internal uint IdCounter { get => _nextId; set => _nextId = value; }
    /// <summary>Ids consumed by objects the sim does not model.</summary>
    public void SkipIds(int count) => _nextId += (uint)count;

    /// <summary>Lists an object with an auto id (and a processing facility in <see cref="Facilities"/>).</summary>
    public T Register<T>(T o) where T : GameObject
    {
        Created.Add(o);
        if (o is Facility f)
        {
            Facilities.Add(f);
        }

        if (o is Fleet fleet)
        {
            Fleets.Add(fleet);
        }

        return o;
    }

    /// <summary>The system of an SdRef.</summary>
    public StarSystem System(uint sdRef) => Systems.First(s => s.Type == sdRef);

    /// <summary>Systems of a side.</summary>
    public IEnumerable<StarSystem> SystemsOf(Owner side) => Systems.Where(s => s.Owner == side);
    /// <summary>Fleets of a side.</summary>
    public IEnumerable<Fleet> FleetsOf(Owner side) => Fleets.Where(f => f.Owner == side);

    /// <summary>MaintenanceCost of a unit or facility definition; 0 for anything else.</summary>
    public int MaintenanceCost(uint sdRef) =>
        Definitions.Resolve(sdRef) is { } r && r.Has(SdField.MaintenanceCost)
            && Family.Of(sdRef) is >= Families.Troop and < Families.Mission ? r.Get(SdField.MaintenanceCost) : 0;

    /// <summary>RefinedMaterialCost of a unit or facility definition; 0 for anything else.</summary>
    public int RefinedMaterialCost(uint sdRef) =>
        Definitions.Resolve(sdRef) is { } r && r.Has(SdField.MaintenanceCost)
            && Family.Of(sdRef) is >= Families.Troop and < Families.Mission ? r.Get(SdField.RefinedMaterialCost) : 0;
}

/// <summary>
/// Well-known game objects by their fixed ref. Each access looks the object up again (objects can be created, destroyed
/// or replaced, and a load reloads them); a property is null while the object is not in the game.
/// </summary>
public sealed class KnownObjects(GameState game)
{
    /// <summary>The Coruscant system (the Empire's capital).</summary>
    public StarSystem? Coruscant => game.Systems.FirstOrDefault(s => s.Type == Refs.Coruscant);
    /// <summary>The Yavin system (the Alliance's base).</summary>
    public StarSystem? Yavin => game.Systems.FirstOrDefault(s => s.Type == Refs.Yavin);
    /// <summary>The headquarters facility (fixed object ref).</summary>
    public GameObject? Headquarters => game.Created.FirstOrDefault(o => o.Ref == Refs.Headquarters);

    /// <summary>Luke Skywalker.</summary>
    public Character? Luke => CharacterOf(Refs.Luke);
    /// <summary>Princess Leia.</summary>
    public Character? Leia => CharacterOf(Refs.Leia);
    /// <summary>Han Solo.</summary>
    public Character? Han => CharacterOf(Refs.Han);
    /// <summary>Darth Vader.</summary>
    public Character? Vader => CharacterOf(Refs.Vader);
    /// <summary>Emperor Palpatine.</summary>
    public Character? Palpatine => CharacterOf(Refs.Palpatine);
    /// <summary>Mon Mothma.</summary>
    public Character? Mothma => CharacterOf(Refs.Mothma);

    Character? CharacterOf(uint type) => game.Characters.FirstOrDefault(c => c.Type == type);
}
