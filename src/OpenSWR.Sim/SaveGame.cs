using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpenSWR.Sim;

/// <summary>
/// OpenSWR's own save format (original saves are not read): JSON {"format": "openswr-save", "version": 4, ...} holding
/// the complete live state: every object (class, ids, flags, fields, contents in key order; references as object refs:
/// family and id), the game lists, sides, views, timer slots, the timed queue's timer events, pending commands, the
/// clock, the id counter and the generator state, the event log (optional), the side controllers (optional; with them
/// the UI generator state, which a load discards). Definitions are not saved:
/// <see cref="Load(Stream, GameDefinitions)"/> takes them from the install and resolves records by SdRef. A save is
/// taken between host-loop ticks (<see cref="Clock.Step"/> drains the priority and FIFO queues, so the timed queue
/// holds only timer events); queued notifications refuse the save. Not saved: trace hooks
/// (<see cref="GameState.FactTrace"/>, <see cref="GameRandom.Trace"/>, <see cref="Clock.TimerTrace"/>), the replay
/// input <see cref="GameState.BattleResults"/>, the result callbacks of pending commands, the distance-list cache
/// (recomputed, no draw).
/// </summary>
public static partial class SaveGame
{
    /// <summary>Saved format.</summary>
    public const string Format = "openswr-save";
    // Version 4: message categories, helper kind, group modes, prisoner states and window kinds are enum names (version
    // 3 stored numbers).
    /// <summary>Saved version.</summary>
    public const int Version = 4;

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        // Internal codes have no fixed numbers: enums are saved and read by name only, so a number is refused instead
        // of misread.
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    // DTOs.

    sealed class SaveDto
    {
        /// <summary>Saved format.</summary>
        public string Format { get; set; } = "";
        /// <summary>Saved version.</summary>
        public int Version { get; set; }
        /// <summary>Game settings of the saved game.</summary>
        public SettingsDto Settings { get; set; } = new();
        /// <summary>Game generator state.</summary>
        public int RngState { get; set; }
        /// <summary>Number of generator draws so far.</summary>
        public long RngDraws { get; set; }
        /// <summary>Clock tick.</summary>
        public int Tick { get; set; }
        /// <summary>Game day.</summary>
        public int Day { get; set; }
        /// <summary>Ticks that make one day.</summary>
        public int TicksPerDay { get; set; }
        /// <summary>Tick within the current day.</summary>
        public int SubTick { get; set; }
        /// <summary>Saved day due.</summary>
        public bool DayDue { get; set; }
        /// <summary>Serial counter of commands.</summary>
        public uint Serial { get; set; }
        /// <summary>Next object id to hand out.</summary>
        public uint NextId { get; set; }
        /// <summary>Game-ready flag.</summary>
        public bool Ready { get; set; }
        /// <summary>Saved battle required.</summary>
        public bool BattleRequired { get; set; }
        /// <summary>Victory state of the last recompute.</summary>
        public VictoryStatus VictoryState { get; set; }
        /// <summary>Manager 248 story flags.</summary>
        public StoryFlags? StoryFlags { get; set; }
        /// <summary>Saved wave tick.</summary>
        public int WaveTick { get; set; }
        /// <summary>Saved wave counts.</summary>
        public List<int[]> WaveCounts { get; set; } = [];
        /// <summary>Reference of the headquarters facility.</summary>
        public uint? Headquarters { get; set; }
        /// <summary>References of the sectors, in list order.</summary>
        public List<uint> Sectors { get; set; } = [];
        /// <summary>References of the systems, in list order.</summary>
        public List<uint> Systems { get; set; } = [];
        /// <summary>References of the characters, in list order.</summary>
        public List<uint> Characters { get; set; } = [];
        /// <summary>References of the created objects, in list order.</summary>
        public List<uint> Created { get; set; } = [];
        /// <summary>References of the fleets, in list order.</summary>
        public List<uint> Fleets { get; set; } = [];
        /// <summary>References of the facilities, in list order.</summary>
        public List<uint> Facilities { get; set; } = [];
        /// <summary>References of the missions, in list order.</summary>
        public List<uint> Missions { get; set; } = [];
        /// <summary>References of the abodes, in list order.</summary>
        public List<uint> Abodes { get; set; } = [];
        /// <summary>Side states.</summary>
        public List<SideDto> Sides { get; set; } = [];
        /// <summary>Every side view.</summary>
        public List<ViewDto> Views { get; set; } = [];
        /// <summary>Timer slots.</summary>
        public List<TimerDto> Timers { get; set; } = [];
        /// <summary>Timer events of the timed queue.</summary>
        public List<EventDto> Events { get; set; } = [];
        /// <summary>Pending commands.</summary>
        public List<CommandDto> Commands { get; set; } = [];
        /// <summary>Every object with its fields.</summary>
        public List<ObjectDto> Objects { get; set; } = [];
        /// <summary>Message store.</summary>
        public List<GameMessage>? Log { get; set; }
        /// <summary>Side controllers (optional: absent without controllers).</summary>
        public List<ControllerDto>? Controllers { get; set; }
        /// <summary>Active mods in load order. A load needs the same list.</summary>
        public List<ModDto>? Mods { get; set; }
        /// <summary>Map filter mode (optional: absent for the off value 128).</summary>
        public int? FilterMode { get; set; }
        /// <summary>Open strategy-screen windows.</summary>
        public List<SavedWindow>? Windows { get; set; }
    }

    sealed class ModDto
    {
        /// <summary>Mod id.</summary>
        public string Id { get; set; } = "";
        /// <summary>Mod version.</summary>
        public string Version { get; set; } = "";
    }

    sealed class ControllerDto
    {
        /// <summary>Saved side.</summary>
        public Owner Side { get; set; }
        /// <summary>Kind of the controller.</summary>
        public Ai.ControllerKind Kind { get; set; }
        /// <summary>Next command sequence number.</summary>
        public uint NextSequence { get; set; }
        /// <summary>Saved outbox.</summary>
        public List<CommandDto> Outbox { get; set; } = [];
        /// <summary>Saved issued.</summary>
        public int Issued { get; set; }
        /// <summary>Saved days since reset.</summary>
        public int DaysSinceReset { get; set; }
        /// <summary>The human controller's advisor.</summary>
        public Advisor.State? Advisor { get; set; }
        /// <summary>
        /// The computer controller's AI: think state, cursors, world model with every record, the planners, operations
        /// and tasks. Absent before game start: the model and planners are built on the first think.
        /// </summary>
        public JsonObject? Computer { get; set; }
        /// <summary>The OpenSWR AI's state: decision day, staging / target system, refusal memory.</summary>
        public JsonObject? OpenSWR { get; set; }
    }

    sealed class SettingsDto
    {
        /// <summary>Side the player plays.</summary>
        public Owner PlayerSide { get; set; }
        /// <summary>Galaxy size, 1 to 3.</summary>
        public int GalaxySize { get; set; }
        /// <summary>Saved difficulty.</summary>
        public int Difficulty { get; set; }
        /// <summary>Saved victory flag.</summary>
        public int VictoryFlag { get; set; }
        /// <summary>Saved seed.</summary>
        public int Seed { get; set; }
        /// <summary>Saved head to head.</summary>
        public bool HeadToHead { get; set; }
        /// <summary>The computer opponent choice.</summary>
        public ComputerOpponent Opponent { get; set; }
        /// <summary>Omitted in standard games and older saves.</summary>
        public bool NoNaturalDisasters { get; set; }
        /// <summary>Suppress ordinary resource losses.</summary>
        public bool NoResourceDepletion { get; set; }
        /// <summary>Suppress new resource discoveries.</summary>
        public bool NoResourceDiscoveries { get; set; }
        /// <summary>Suppress bounty hunter attacks.</summary>
        public bool NoBountyHunters { get; set; }
        /// <summary>Suppress timed escapes and escapes during uprisings.</summary>
        public bool NoRandomPrisonerEscapes { get; set; }
    }

    sealed class SideDto
    {
        /// <summary>Saved side.</summary>
        public Owner Side { get; set; }
        /// <summary>Maintenance capacity of the side.</summary>
        public int MaintenanceCapacity { get; set; }
        /// <summary>Maintenance already allocated.</summary>
        public int MaintenanceAllocated { get; set; }
        /// <summary>Saved demand.</summary>
        public int Demand { get; set; }
        /// <summary>Saved exceeded.</summary>
        public bool Exceeded { get; set; }
        /// <summary>Saved speed.</summary>
        public int Speed { get; set; }
        /// <summary>Saved raw stock.</summary>
        public int RawStock { get; set; }
        /// <summary>Saved refined stock.</summary>
        public int RefinedStock { get; set; }
        /// <summary>References waiting for refinery capacity.</summary>
        public List<long[]> RefineryWaitList { get; set; } = [];
        /// <summary>References waiting for manufacturing capacity.</summary>
        public List<long[]> ManufacturingWaitList { get; set; } = [];
        /// <summary>Accumulated research points.</summary>
        public int[] ResearchPoints { get; set; } = [];
        /// <summary>Saved research order.</summary>
        public int[] ResearchOrder { get; set; } = [];
        /// <summary>Research is exhausted.</summary>
        public bool[] ResearchExhausted { get; set; } = [];
        /// <summary>Saved cost scale.</summary>
        public int CostScale { get; set; }
        /// <summary>Recruitment is done.</summary>
        public bool RecruitmentDone { get; set; }
    }

    sealed class ViewDto
    {
        /// <summary>Saved object.</summary>
        public uint Object { get; set; }
        /// <summary>Saved side.</summary>
        public Owner Side { get; set; }
        /// <summary>Saved owner.</summary>
        public Owner Owner { get; set; }
        /// <summary>Saved parent.</summary>
        public uint? Parent { get; set; }
        /// <summary>Saved destroyed.</summary>
        public bool Destroyed { get; set; }
        /// <summary>Saved enroute.</summary>
        public bool Enroute { get; set; }
        /// <summary>Saved uprising.</summary>
        public bool Uprising { get; set; }
        /// <summary>Saved populated.</summary>
        public bool Populated { get; set; }
        /// <summary>Saved explored.</summary>
        public bool Explored { get; set; }
        /// <summary>Saved captured.</summary>
        public bool Captured { get; set; }
        /// <summary>Saved support.</summary>
        public int Support { get; set; }
        /// <summary>Saved completed.</summary>
        public bool Completed { get; set; }
        /// <summary>View Created.</summary>
        public bool Created { get; set; }
        /// <summary>View Usable.</summary>
        public bool Usable { get; set; }
        /// <summary>Reference of the object that builds this one.</summary>
        public uint? BuilderKey { get; set; }
        /// <summary>The en route state is active.</summary>
        public bool EnrouteActive { get; set; }
        /// <summary>Reference of the mission the agent plays a role in.</summary>
        public uint? RoleMission { get; set; }
        /// <summary>Saved blockade.</summary>
        public bool Blockade { get; set; }
        /// <summary>Saved battle.</summary>
        public bool Battle { get; set; }
        /// <summary>Saved damaged.</summary>
        public bool Damaged { get; set; }
        /// <summary>Saved speed.</summary>
        public int Speed { get; set; }
        /// <summary>System view control.</summary>
        public SystemControl Control { get; set; }
        /// <summary>Manager view queue count, mission view TaskStatus / CompletionStatus.</summary>
        public int QueueCount { get; set; }
        /// <summary>Mission task status.</summary>
        public MissionTaskStatus TaskStatus { get; set; }
        /// <summary>Mission completion status.</summary>
        public MissionCompletion CompletionStatus { get; set; }
        /// <summary>OpenSWR view update day.</summary>
        public int Updated { get; set; }
        /// <summary>OpenSWR defense report day, absent from older saves.</summary>
        public int DefensesUpdated { get; set; }
        /// <summary>System view NeverBeenControlled.</summary>
        public bool NeverBeenControlled { get; set; }
    }

    sealed class TimerDto
    {
        /// <summary>Timer type.</summary>
        public TimerType Type { get; set; }
        /// <summary>Saved target.</summary>
        public uint Target { get; set; }
        /// <summary>Subject: an object ref, or a side (<see cref="SubjectSide"/>), or neither.</summary>
        public uint? Subject { get; set; }
        /// <summary>Saved subject side.</summary>
        public Owner SubjectSide { get; set; }
        /// <summary>Serial of the timer slot.</summary>
        public uint Serial { get; set; }
        /// <summary>Saved base.</summary>
        public int Base { get; set; }
        /// <summary>Saved variance.</summary>
        public int Variance { get; set; }
        /// <summary>Saved active.</summary>
        public bool Active { get; set; }
    }

    sealed class EventDto
    {
        /// <summary>Timer type of the event's slot.</summary>
        public TimerType Type { get; set; }
        /// <summary>Saved target.</summary>
        public uint Target { get; set; }
        /// <summary>Saved fire day.</summary>
        public int FireDay { get; set; }
        /// <summary>Serial copied from the slot when the event was queued.</summary>
        public uint Serial { get; set; }
        /// <summary>Saved base.</summary>
        public int Base { get; set; }
        /// <summary>Saved variance.</summary>
        public int Variance { get; set; }
    }

    sealed class CommandDto
    {
        /// <summary>Command type.</summary>
        public CommandType Type { get; set; }
        /// <summary>Saved side.</summary>
        public Owner Side { get; set; }
        /// <summary>Target references.</summary>
        public List<uint> Targets { get; set; } = [];
        /// <summary>Selection modes of the targets.</summary>
        public List<GroupMode> Modes { get; set; } = [];
        /// <summary>Reference argument.</summary>
        public uint? ArgRef { get; set; }
        /// <summary>Integer argument.</summary>
        public uint ArgInt { get; set; }
        /// <summary>Class fields.</summary>
        public uint[] Fields { get; set; } = [];
        /// <summary>Decoy references.</summary>
        public List<uint> Decoys { get; set; } = [];
        /// <summary>Serial taken on successful execution.</summary>
        public uint Serial { get; set; }
        /// <summary>Saved sequence.</summary>
        public uint Sequence { get; set; }
        /// <summary>Saved text.</summary>
        public string? Text { get; set; }
    }

    sealed class ObjectDto
    {
        /// <summary>
        /// Class: object, fleet, agent, character, facility, manager, system, mission, fixed (staging / mission
        /// manager).
        /// </summary>
        public string Kind { get; set; } = "";
        /// <summary>Type (SdRef).</summary>
        public uint Type { get; set; }
        /// <summary>Object id.</summary>
        public uint Id { get; set; }
        /// <summary>Saved owner.</summary>
        public Owner Owner { get; set; }
        /// <summary>Saved usable.</summary>
        public bool Usable { get; set; }
        /// <summary>Saved created.</summary>
        public bool Created { get; set; }
        /// <summary>Saved completed.</summary>
        public bool Completed { get; set; }
        /// <summary>Saved destroyed.</summary>
        public bool Destroyed { get; set; }
        /// <summary>Saved enroute.</summary>
        public bool Enroute { get; set; }
        /// <summary>The en route state is active.</summary>
        public bool EnrouteActive { get; set; }
        /// <summary>Saved existing.</summary>
        public bool Existing { get; set; }
        /// <summary>Saved damaged.</summary>
        public bool Damaged { get; set; }
        /// <summary>Saved hyperdrive active.</summary>
        public bool HyperdriveActive { get; set; }
        /// <summary>Saved autorouting.</summary>
        public bool Autorouting { get; set; }
        /// <summary>Saved locked.</summary>
        public bool Locked { get; set; }
        /// <summary>Saved ready for delete.</summary>
        public bool ReadyForDelete { get; set; }
        /// <summary>Saved constructed.</summary>
        public bool Constructed { get; set; }
        /// <summary>Saved autoscrap requested.</summary>
        public bool AutoscrapRequested { get; set; }
        /// <summary>Saved destroyed reason.</summary>
        public DestroyedReason DestroyedReason { get; set; }
        /// <summary>Saved observed.</summary>
        public SideSet Observed { get; set; }
        /// <summary>Live sides; absent = not yet computed.</summary>
        public SideSet? LiveSides { get; set; }
        /// <summary>Saved lock count.</summary>
        public int LockCount { get; set; }
        /// <summary>Acknowledged instances: the real object and the side views.</summary>
        public bool AckedReal { get; set; }
        /// <summary>Saved acked views.</summary>
        public SideSet AckedViews { get; set; }
        /// <summary>Reference of the object that builds this one.</summary>
        public uint? BuilderKey { get; set; }
        /// <summary>Travel destination reference.</summary>
        public uint? Destination { get; set; }
        /// <summary>Day of arrival.</summary>
        public int Eta { get; set; }
        /// <summary>Saved destroyed running blockade.</summary>
        public bool DestroyedRunningBlockade { get; set; }
        /// <summary>Saved withdraw percent.</summary>
        public int WithdrawPercent { get; set; }
        /// <summary>Saved detector is decoyed.</summary>
        public bool DetectorIsDecoyed { get; set; }
        /// <summary>Saved hull damage.</summary>
        public int HullDamage { get; set; }
        /// <summary>Saved squad size damage.</summary>
        public int SquadSizeDamage { get; set; }
        /// <summary>Saved critical hits.</summary>
        public CriticalHitCounts CriticalHits { get; set; }
        /// <summary>Saved repair active.</summary>
        public bool RepairActive { get; set; }
        /// <summary>Saved fast repair.</summary>
        public bool FastRepair { get; set; }
        /// <summary>Saved ion accumulator.</summary>
        public int IonAccumulator { get; set; }
        /// <summary>Saved laser accumulator.</summary>
        public int LaserAccumulator { get; set; }
        /// <summary>Saved shields absorbed.</summary>
        public int ShieldsAbsorbed { get; set; }
        /// <summary>Contents of the object.</summary>
        public List<uint> Contents { get; set; } = [];
        /// <summary>Saved fleet.</summary>
        public FleetDto? Fleet { get; set; }
        /// <summary>Saved agent.</summary>
        public AgentDto? Agent { get; set; }
        /// <summary>Saved character.</summary>
        public CharacterDto? Character { get; set; }
        /// <summary>Saved facility.</summary>
        public FacilityDto? Facility { get; set; }
        /// <summary>Saved manager.</summary>
        public ManagerDto? Manager { get; set; }
        /// <summary>Saved system.</summary>
        public SystemDto? System { get; set; }
        /// <summary>Saved mission.</summary>
        public MissionDto? Mission { get; set; }
    }

    sealed class FleetDto
    {
        /// <summary>Saved real.</summary>
        public bool Real { get; set; }
        /// <summary>Saved reserve.</summary>
        public bool Reserve { get; set; }
        /// <summary>Saved new fleet.</summary>
        public bool NewFleet { get; set; }
        /// <summary>Saved battle.</summary>
        public bool Battle { get; set; }
        /// <summary>Saved blockade.</summary>
        public bool Blockade { get; set; }
        /// <summary>Saved bombard.</summary>
        public bool Bombard { get; set; }
        /// <summary>Saved assault.</summary>
        public bool Assault { get; set; }
    }

    sealed class AgentDto
    {
        /// <summary>Skill values.</summary>
        public int[] Skills { get; set; } = [];
        /// <summary>Saved mission.</summary>
        public uint? Mission { get; set; }
        /// <summary>Saved on mission.</summary>
        public bool OnMission { get; set; }
        /// <summary>Saved resign request.</summary>
        public bool ResignRequest { get; set; }
        /// <summary>Saved resign on injury.</summary>
        public bool ResignOnInjury { get; set; }
        /// <summary>Saved remove request.</summary>
        public bool RemoveRequest { get; set; }
        /// <summary>Saved adrift.</summary>
        public bool Adrift { get; set; }
        /// <summary>Saved is decoying.</summary>
        public bool IsDecoying { get; set; }
        /// <summary>Saved parent at mission.</summary>
        public uint? ParentAtMission { get; set; }
        /// <summary>Saved location at mission.</summary>
        public uint? LocationAtMission { get; set; }
    }

    sealed class CharacterDto
    {
        /// <summary>Saved Force bonus.</summary>
        public int ForceBonus { get; set; }
        /// <summary>Saved state.</summary>
        public PrisonerState State { get; set; }
        /// <summary>Saved captured.</summary>
        public bool Captured { get; set; }
        /// <summary>Saved can escape.</summary>
        public bool CanEscape { get; set; }
        /// <summary>Saved escape request.</summary>
        public bool EscapeRequest { get; set; }
        /// <summary>Saved can heal.</summary>
        public bool CanHeal { get; set; }
        /// <summary>Saved healing.</summary>
        public bool Healing { get; set; }
        /// <summary>Saved fast heal.</summary>
        public bool FastHeal { get; set; }
        /// <summary>Saved captor.</summary>
        public uint? Captor { get; set; }
        /// <summary>Saved injury.</summary>
        public int Injury { get; set; }
        /// <summary>Saved known Jedi.</summary>
        public bool KnownJedi { get; set; }
        /// <summary>Saved Jedi potential.</summary>
        public bool JediPotential { get; set; }
        /// <summary>Saved Force rank.</summary>
        public int ForceRank { get; set; }
        /// <summary>Saved knows heritage.</summary>
        public bool KnowsHeritage { get; set; }
        /// <summary>Luke's FinalBattleReady, Han's CapturedByBountyHunters.</summary>
        public bool FinalBattleReady { get; set; }
        /// <summary>Saved Dagobah completed.</summary>
        public bool DagobahCompleted { get; set; }
        /// <summary>Saved encounter key.</summary>
        public uint? EncounterKey { get; set; }
        /// <summary>Saved encounter serial.</summary>
        public uint EncounterSerial { get; set; }
        /// <summary>ForceUserDiscoveredKey on the discoverer.</summary>
        public uint? DiscoveredForceUser { get; set; }
        /// <summary>Saved Force active.</summary>
        public bool ForceActive { get; set; }
        /// <summary>Saved mission hyperdrive modifier.</summary>
        public int? MissionHyperdriveModifier { get; set; }
        /// <summary>Saved command kind.</summary>
        public int CommandKind { get; set; }
    }

    sealed class FacilityDto
    {
        /// <summary>Saved processing rate.</summary>
        public int ProcessingRate { get; set; }
        /// <summary>Saved capacity.</summary>
        public int Capacity { get; set; }
        /// <summary>Saved allocated.</summary>
        public int Allocated { get; set; }
        /// <summary>Saved modifier.</summary>
        public int Modifier { get; set; }
        /// <summary>Saved cycle length.</summary>
        public int CycleLength { get; set; }
        /// <summary>Saved state.</summary>
        public FacilityState State { get; set; }
        /// <summary>Saved suspended.</summary>
        public bool Suspended { get; set; }
        /// <summary>Saved point present.</summary>
        public bool PointPresent { get; set; }
        /// <summary>Saved point processed.</summary>
        public bool PointProcessed { get; set; }
        /// <summary>Saved processing.</summary>
        public bool Processing { get; set; }
        /// <summary>Saved on startup cycle.</summary>
        public bool OnStartupCycle { get; set; }
        /// <summary>Saved completion day.</summary>
        public int CompletionDay { get; set; }
        /// <summary>Saved wait counter.</summary>
        public int WaitCounter { get; set; }
    }

    sealed class ManagerDto
    {
        /// <summary>Saved system.</summary>
        public uint System { get; set; }
        /// <summary>Saved kind.</summary>
        public ManufacturingKind Kind { get; set; }
        /// <summary>Saved orders.</summary>
        public List<uint> Orders { get; set; } = [];
        /// <summary>Saved completed points.</summary>
        public int CompletedPoints { get; set; }
        /// <summary>Saved overflow.</summary>
        public int Overflow { get; set; }
        /// <summary>Target key reference.</summary>
        public uint TargetKey { get; set; }
        /// <summary>Frozen side views' TargetKey by side.</summary>
        public uint?[]? ViewTargetKey { get; set; }
        /// <summary>Reserved.</summary>
        public bool? Reserved { get; set; }
    }

    sealed class SystemDto
    {
        /// <summary>Saved init index.</summary>
        public int InitIndex { get; set; }
        /// <summary>Saved disloyal.</summary>
        public bool Disloyal { get; set; }
        /// <summary>Saved populated.</summary>
        public bool Populated { get; set; }
        /// <summary>Saved support.</summary>
        public int Support { get; set; }
        /// <summary>Saved energy.</summary>
        public int Energy { get; set; }
        /// <summary>Saved raw materials.</summary>
        public int RawMaterials { get; set; }
        /// <summary>Saved used energy.</summary>
        public int UsedEnergy { get; set; }
        /// <summary>Saved used raw.</summary>
        public int UsedRaw { get; set; }
        /// <summary>Saved production modifier.</summary>
        public int ProductionModifier { get; set; }
        /// <summary>Saved smuggling percent.</summary>
        public int SmugglingPercent { get; set; }
        /// <summary>Saved garrisoned.</summary>
        public bool Garrisoned { get; set; }
        /// <summary>Saved control.</summary>
        public SystemControl Control { get; set; }
        /// <summary>Saved never been controlled.</summary>
        public bool NeverBeenControlled { get; set; }
        /// <summary>Saved uprising.</summary>
        public bool Uprising { get; set; }
        /// <summary>Saved suppressing.</summary>
        public bool Suppressing { get; set; }
        /// <summary>Saved Death Star nearby.</summary>
        public bool DeathStarNearby { get; set; }
        /// <summary>Saved combat unit fast repair.</summary>
        public bool CombatUnitFastRepair { get; set; }
        /// <summary>Saved incite total.</summary>
        public int InciteTotal { get; set; }
        /// <summary>Saved subdue total.</summary>
        public int SubdueTotal { get; set; }
        /// <summary>Saved incident support delta.</summary>
        public int IncidentSupportDelta { get; set; }
        /// <summary>Saved garrison requirement.</summary>
        public int GarrisonRequirement { get; set; }
        /// <summary>Saved garrison surplus.</summary>
        public int GarrisonSurplus { get; set; }
        /// <summary>Saved battle pending.</summary>
        public bool BattlePending { get; set; }
        /// <summary>Saved battle to host.</summary>
        public bool BattleToHost { get; set; }
        /// <summary>Saved blockade.</summary>
        public bool Blockade { get; set; }
        /// <summary>Saved battle.</summary>
        public bool Battle { get; set; }
        /// <summary>Saved explored.</summary>
        public bool Explored { get; set; }
        /// <summary>Saved battle ready.</summary>
        public Owner BattleReady { get; set; }
        /// <summary>Saved battle won.</summary>
        public Owner BattleWon { get; set; }
        /// <summary>Saved control battle won.</summary>
        public Owner ControlBattleWon { get; set; }
        /// <summary>Saved battle withdrew.</summary>
        public Owner BattleWithdrew { get; set; }
        /// <summary>Saved blockader.</summary>
        public Owner Blockader { get; set; }
        /// <summary>Saved battle loss.</summary>
        public int[] BattleLoss { get; set; } = [];
        /// <summary>Saved assault loss.</summary>
        public int[] AssaultLoss { get; set; } = [];
        /// <summary>Saved bombard loss.</summary>
        public int[] BombardLoss { get; set; } = [];
        /// <summary>Saved managers.</summary>
        public List<uint> Managers { get; set; } = [];
    }

    sealed class MissionDto
    {
        /// <summary>Saved user id.</summary>
        public uint UserId { get; set; }
        /// <summary>Mission task status.</summary>
        public MissionTaskStatus TaskStatus { get; set; }
        /// <summary>Mission completion status.</summary>
        public MissionCompletion CompletionStatus { get; set; }
        /// <summary>Mission phase.</summary>
        public int Phase { get; set; }
        /// <summary>Last phase set.</summary>
        public int LastPhase { get; set; }
        /// <summary>Game-ready flag.</summary>
        public bool Ready { get; set; }
        /// <summary>Saved implied team.</summary>
        public bool ImpliedTeam { get; set; }
        /// <summary>Saved mandatory.</summary>
        public bool Mandatory { get; set; }
        /// <summary>Origin location reference.</summary>
        public uint? Origin { get; set; }
        /// <summary>Objective reference.</summary>
        public uint? Objective { get; set; }
        /// <summary>Target key reference.</summary>
        public uint? TargetKey { get; set; }
        /// <summary>Target location reference.</summary>
        public uint? TargetLocation { get; set; }
        /// <summary>Leader reference.</summary>
        public uint? Leader { get; set; }
        /// <summary>Team member references.</summary>
        public List<uint> Team { get; set; } = [];
        /// <summary>Decoy references.</summary>
        public List<uint> Decoys { get; set; } = [];
        /// <summary>Saved captured.</summary>
        public List<uint> Captured { get; set; } = [];
        /// <summary>Reference of the recruited character.</summary>
        public uint? Recruited { get; set; }
        /// <summary>Reference of the teacher.</summary>
        public uint? Teacher { get; set; }
        /// <summary>Start day.</summary>
        public int StartDay { get; set; }
        /// <summary>Accumulated points.</summary>
        public int Accumulator { get; set; }
        /// <summary>Levels gained by the last post.</summary>
        public int LevelsGained { get; set; }
        /// <summary>Encounter codes.</summary>
        public EncounterCodes Encounters { get; set; }
    }
}

