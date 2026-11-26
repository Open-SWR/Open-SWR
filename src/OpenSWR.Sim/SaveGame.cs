using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim;

/// <summary>
/// OpenSWR's own save format (original saves are not read): JSON {"format": "openswr-save", "version": 4, ...} holding
/// the complete live state: every object (class, ids, flags, fields, contents in key order; references as object refs:
/// family and id), the game lists, sides, views, timer slots, the timed queue's timer events, pending commands, the
/// clock, the id counter and the generator state, the event log (optional), the side controllers (optional; with them
/// the UI generator state, which a load discards). Definitions are not saved: <see cref="Load"/> takes them from the
/// install and resolves records by SdRef. A save is taken between host-loop ticks (<see cref="Clock.Step"/> drains the
/// priority and FIFO queues, so the timed queue holds only timer events); queued notifications refuse the save. Not
/// saved: trace hooks (<see cref="GameState.FactTrace"/>, <see cref="GameRandom.Trace"/>,
/// <see cref="Clock.TimerTrace"/>), the replay input <see cref="GameState.BattleResults"/>, the result callbacks of
/// pending commands, the distance-list cache (recomputed, no draw).
/// </summary>
public static class SaveGame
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

    // ---- DTOs ----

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
        /// <summary>Side controllers (optional: absent without controllers and in older version-1 saves).</summary>
        public List<ControllerDto>? Controllers { get; set; }
        /// <summary>UI generator state, written with controllers; a load discards it (never restored).</summary>
        public int? UiRngState { get; set; }
        /// <summary>Active mods in load order. A load needs the same list.</summary>
        public List<ModDto>? Mods { get; set; }
        /// <summary>Map filter mode (optional: absent for the off value 128 and in older saves, version 1).</summary>
        public int? FilterMode { get; set; }
        /// <summary>Open strategy-screen windows.</summary>
        public List<SavedWindow>? Windows { get; set; }
    }

    sealed class ModDto
    {
        /// <summary>Object id.</summary>
        public string Id { get; set; } = "";
        /// <summary>Saved version.</summary>
        public string Version { get; set; } = "";
    }

    sealed class ControllerDto
    {
        /// <summary>Saved side.</summary>
        public Owner Side { get; set; }
        /// <summary>1 human, 3 computer, 4 OpenSWR AI.</summary>
        public int Kind { get; set; }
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
        /// and tasks. Absent in older saves: the model and planners are rebuilt on the first think.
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
        /// <summary>System view NeverBeenControlled.</summary>
        public bool NeverBeenControlled { get; set; }
    }

    sealed class TimerDto
    {
        /// <summary>Type (SdRef).</summary>
        public TimerType Type { get; set; }
        /// <summary>Saved target.</summary>
        public uint Target { get; set; }
        /// <summary>Subject: an object ref, or a side (<see cref="SubjectSide"/>), or neither.</summary>
        public uint? Subject { get; set; }
        /// <summary>Saved subject side.</summary>
        public Owner SubjectSide { get; set; }
        /// <summary>Serial counter of commands.</summary>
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
        /// <summary>Type (SdRef).</summary>
        public TimerType Type { get; set; }
        /// <summary>Saved target.</summary>
        public uint Target { get; set; }
        /// <summary>Saved fire day.</summary>
        public int FireDay { get; set; }
        /// <summary>Serial counter of commands.</summary>
        public uint Serial { get; set; }
        /// <summary>Saved base.</summary>
        public int Base { get; set; }
        /// <summary>Saved variance.</summary>
        public int Variance { get; set; }
    }

    sealed class CommandDto
    {
        /// <summary>Type (SdRef).</summary>
        public int Type { get; set; }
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
        /// <summary>Serial counter of commands.</summary>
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
        /// <summary>References of the created objects, in list order.</summary>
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
        /// <summary>
        /// Pre-round-a123 saves only: ForceUserDiscoveredKey stored on the discovered character (its discoverer); read,
        /// never written.
        /// </summary>
        public uint? DiscoveredBy { get; set; }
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

    // ---- save ----

    /// <summary>
    /// Writes the game to <paramref name="stream"/>. Throws if notifications are queued (not a tick boundary).
    /// <paramref name="compact"/>: leave out the staged objects nothing can reach again (<see cref="Compactable"/>;
    /// false for A/B checks).
    /// </summary>
    public static void Save(GameState game, Stream stream, bool compact = true)
    {
        HashSet<GameObject> omit = compact ? Compactable(game) : [];
        while (true)
        {
            (SaveDto? d, List<GameObject>? table) = ToDto(game, omit);
            // A candidate some saved field still names (a mission list, a command, a view, another object...) stays in
            // the save.
            var named = table.Where(omit.Contains).ToList();
            if (named.Count == 0)
            { JsonSerializer.Serialize(stream, d, Options); return; }
            omit.ExceptWith(named);
        }
    }

    /// <summary>
    /// OpenSWR deviation, Inferred: the exact deletion rule keeps forever the staged objects the other side never saw
    /// (fresh view) or whose frozen view stayed outside staging; the original keeps them too. The save leaves out a
    /// staged object that is Destroyed, deletable, empty (real and views), not Locked, without a queued timer event
    /// naming it (its slots, even Active ones, are then dead: a Destroyed target's event acts never again; they are
    /// left out with it), whose every view is fresh (not Created) or Destroyed and Acknowledged and has no view parent
    /// outside staging, and whose key no message of the log names; a candidate any written field still references stays
    /// (checked on the written table). The running game keeps them, so a save changes nothing in it; a reload sees a
    /// game without them (no code path re-parents a staged destroyed object, Inferred).
    /// </summary>
    static HashSet<GameObject> Compactable(GameState game)
    {
        var timed = game.Clock.TimedEvents.OfType<TimerEvent>().Select(e => e.Slot.Target).ToHashSet();
        var logged = game.Log.SelectMany(m => new[] { m.Subject, m.Mission, m.Encyclopedia }).ToHashSet();
        bool Seen(GameObject x, Owner side)
        {
            GameObject? parent = Knowledge.ViewParent(game, x, side);
            if (parent is not null && parent != game.Staging || Knowledge.HasContentViews(game, x, side))
            {
                return false;
            }

            return !Knowledge.ViewCreated(game, x, side) || Knowledge.ViewDestroyed(game, x, side) == true
                && x.AckedViews[side];
        }
        return [.. game.Staging.Contents.Where(x => x.Destroyed && Objects.Deletable(x) && x.Contents.Count == 0
            && !x.Locked
            && !x.Deleted && !timed.Contains(x.Ref) && !logged.Contains(x.Ref) && Seen(x, Owner.Alliance)
            && Seen(x, Owner.Empire))];
    }

    static (SaveDto, List<GameObject>) ToDto(GameState game, HashSet<GameObject> omit)
    {
        if (game.HostedBattle is not null)
        {
            throw new InvalidOperationException("A battle request is open: answer it first.");
        }

        if (game.Clock.HasQueuedNotifications)
        {
            throw new InvalidOperationException("Notifications are queued: save between host-loop ticks.");
        }

        var table = new List<GameObject>();
        var index = new Dictionary<uint, GameObject>();
        uint R(GameObject o)
        {
            if (!index.TryGetValue(o.Ref, out GameObject? known))
            { index[o.Ref] = o; table.Add(o); }
            else if (known != o)
            {
                throw new InvalidOperationException(
                $"Two objects share the reference {Family.Of(o.Ref)}:{SdRef.IndexOf(o.Ref)}.");
            }

            return o.Ref;
        }
        uint? N(GameObject? o) => o is null ? null : R(o);
        List<uint> L(IEnumerable<GameObject> list) => [.. list.Select(R)];

        Clock c = game.Clock;
        var d = new SaveDto
        {
            Format = Format,
            Version = Version,
            Settings = new()
            {
                PlayerSide = game.Settings.PlayerSide,
                GalaxySize = game.Settings.GalaxySize,
                Difficulty = game.Settings.Difficulty,
                VictoryFlag = game.Settings.VictoryFlag,
                Seed = game.Settings.Seed,
                HeadToHead = game.Settings.HeadToHead,
                Opponent = game.Settings.Opponent,
            },
            RngState = game.Random.State,
            RngDraws = game.Random.Draws,
            Tick = c.Tick,
            Day = c.Day,
            TicksPerDay = c.TicksPerDay,
            SubTick = c.SubTick,
            DayDue = c.DayDue,
            Serial = c.Serial,
            NextId = game.IdCounter,
            Ready = game.Ready,
            BattleRequired = game.BattleRequired,
            VictoryState = game.VictoryState,
            StoryFlags = game.StoryFlags,
            WaveTick = game.WaveTick,
            WaveCounts = [.. game.WaveCounts.Select(e => new[] { (int)e.Key, e.Value })],
            Sectors = [.. game.Sectors.Select(s => s.Definition.Common.Index)],
        };
        R(game.Staging);
        R(game.MissionManager);
        d.Headquarters = N(game.HeadquartersSystem);
        d.Systems = L(game.Systems);
        d.Characters = L(game.Characters);
        IEnumerable<GameObject> Kept(IEnumerable<GameObject> list) => list.Where(o => !omit.Contains(o));
        d.Created = L(Kept(game.Created));
        d.Fleets = L(Kept(game.Fleets));
        d.Facilities = L(Kept(game.Facilities));
        d.Missions = L(Kept(game.Missions));
        d.Abodes = L(game.Abodes.Values);
        foreach ((Owner owner, SideState? s) in game.Sides)
        {
            d.Sides.Add(new()
            {
                Side = owner,
                MaintenanceCapacity = s.MaintenanceCapacity,
                MaintenanceAllocated = s.MaintenanceAllocated,
                Demand = s.Demand,
                Exceeded = s.Exceeded,
                Speed = s.Speed,
                RawStock = s.RawStock,
                RefinedStock = s.RefinedStock,
                RefineryWaitList = [.. s.RefineryWaitList.Select(w => new long[] { R(w.Facility), w.Counter })],
                ManufacturingWaitList = [.. s.ManufacturingWaitList.Select(w => new long[] { R(w.Facility),
                w.Counter })],
                ResearchPoints = [.. s.ResearchPoints],
                ResearchOrder = [.. s.ResearchOrder],
                ResearchExhausted = [.. s.ResearchExhausted],
                CostScale = s.CostScale,
                RecruitmentDone = s.RecruitmentDone,
            });
        }

        foreach (((GameObject? o, Owner side), View? v) in game.Views.Where(e => !omit.Contains(e.Key.Item1)))
        {
            d.Views.Add(new()
            {
                Object = R(o),
                Side = side,
                Owner = v.Owner,
                Parent = N(v.Parent),
                Destroyed = v.Destroyed,
                Enroute = v.Enroute,
                Uprising = v.Uprising,
                Populated = v.Populated,
                Explored = v.Explored,
                Captured = v.Captured,
                Support = v.Support,
                Completed = v.Completed,
                Created = v.Created,
                Usable = v.Usable,
                BuilderKey = N(v.BuilderKey),
                EnrouteActive = v.EnrouteActive,
                RoleMission = N(v.RoleMission),
                Blockade = v.Blockade,
                Battle = v.Battle,
                Damaged = v.Damaged,
                Speed = v.Speed,
                Control = v.Control,
                QueueCount = v.QueueCount,
                TaskStatus = v.TaskStatus,
                CompletionStatus = v.CompletionStatus,
                NeverBeenControlled = v.NeverBeenControlled,
                Updated = v.Updated,
            });
        }
        // Dead slots are not written (audit 2026-10-26 #16: saves grew ~1 MB per 300 days): an inactive slot of an
        // object in staging (destroyed, final move made) that no queued event names never acts again; a later start on
        // it makes a fresh slot (same draws, only its serial restarts). The game itself keeps them, so a save changes
        // nothing in the running game.
        var named = c.TimedEvents.OfType<TimerEvent>().Select(e => e.Slot).ToHashSet();
        var staged = game.Staging.Contents.Select(o => o.Ref).ToHashSet();
        // A deleted object's slot left in the game is dead the same way
        // their slots go with them (Compactable).
        var omitted = omit.Select(o => o.Ref).ToHashSet();
        foreach (TimerSlot? slot in game.Timers.Values.Where(t => (t.Active || named.Contains(t) || !staged.Contains(t.Target)
            && t.Subject is not GameObject { Deleted: true })
            && !omitted.Contains(t.Target)))
        {
            d.Timers.Add(new()
            {
                Type = slot.Type,
                Target = slot.Target,
                Serial = slot.Serial,
                Base = slot.Base,
                Variance = slot.Variance,
                Active = slot.Active,
                Subject = slot.Subject switch
                {
                    null or SideState => null,
                    GameObject o => R(o),
                    var x => throw new InvalidOperationException($"Timer {slot.Type} subject {x} cannot be saved."),
                },
                SubjectSide = slot.Subject is SideState side ? side.Owner : Owner.None,
            });
        }

        foreach (GameEvent e in c.TimedEvents)
        {
            if (e is not TimerEvent t)
            {
                throw new InvalidOperationException($"Timed event {e} cannot be saved.");
            }

            (uint serial, int @base, int variance) = t.Copy;
            d.Events.Add(new()
            {
                Type = t.Slot.Type,
                Target = t.Slot.Target,
                FireDay = t.FireDay,
                Serial = serial,
                Base = @base,
                Variance = variance
            });
        }
        CommandDto C(Command x) => new()
        {
            Type = (int)x.Type,
            Side = x.Side,
            Targets = [.. x.Targets.Select(t => R(t.Target))],
            Modes = [.. x.Targets.Select(t => t.Mode)],
            ArgRef = N(x.ArgRef),
            ArgInt = x.ArgInt,
            Fields = [.. x.Fields],
            Decoys = L(x.Decoys),
            Serial = x.Serial,
            Sequence = x.Sequence,
            Text = x.Text,
        };
        foreach (Command x in c.PendingCommands)
        {
            d.Commands.Add(C(x));
        }
        // Controllers: counters and outbox; the computer's whole AI.
        if (game.Controllers.Count > 0)
        {
            d.Controllers = [.. game.Controllers.Values.Select(k => new ControllerDto
            {
                Side = k.Side, Kind = k.Kind, NextSequence = k.NextSequence, Outbox = [.. k.Outbox.Select(C)],
                Issued = k switch { Ai.ComputerController x => x.Issued, Ai.OpenSWRController x => x.Issued, _ => 0 },
                DaysSinceReset = (k as Ai.ComputerController)?.DaysSinceReset ?? 0,
                Advisor = (k as Ai.HumanController)?.Advisor?.Save(),
                // Before game start: nothing to keep.
                Computer = k is Ai.ComputerController { Started: true } computer ? computer.Save(R) : null,
                OpenSWR = (k as Ai.OpenSWRController)?.Save(),
            })];
            d.UiRngState = UiRandom.Shared.State;
        }
        // The table grows with the references met.
        for (int i = 0; i < table.Count; i++)
        {
            d.Objects.Add(ToDto(game, table[i], R, N, L, omit));
        }

        d.Log = game.Log.Count == 0 ? null : [.. game.Log];
        d.Mods = game.Definitions.Mods.Count == 0 ? null
            : [.. game.Definitions.Mods.Select(m => new ModDto { Id = m.Id, Version = m.Version })];
        d.FilterMode = game.FilterMode == MapFilter.Off ? null : game.FilterMode;
        d.Windows = game.Windows.Count == 0 ? null : [.. game.Windows];
        return (d, table);
    }

    static ObjectDto ToDto(GameState game, GameObject o, Func<GameObject, uint> R, Func<GameObject?, uint?> N,
        Func<IEnumerable<GameObject>, List<uint>> L,
        HashSet<GameObject> omit)
    {
        var d = new ObjectDto
        {
            Kind = o switch
            {
                _ when o == game.Staging || o == game.MissionManager => "fixed",
                Mission => "mission",
                StarSystem => "system",
                ManufacturingManager => "manager",
                Facility => "facility",
                Character => "character",
                Agent => "agent",
                Fleet => "fleet",
                _ => "object",
            },
            Type = o.Type,
            Id = o.Id,
            Owner = o.Owner,
            Usable = o.Usable,
            Created = o.Created,
            Completed = o.Completed,
            Destroyed = o.Destroyed,
            Enroute = o.Enroute,
            EnrouteActive = o.EnrouteActive,
            Existing = o.Existing,
            Damaged = o.Damaged,
            HyperdriveActive = o.HyperdriveActive,
            Autorouting = o.Autorouting,
            Locked = o.Locked,
            ReadyForDelete = o.ReadyForDelete,
            Constructed = o.Constructed,
            AutoscrapRequested = o.AutoscrapRequested,
            DestroyedReason = o.DestroyedReason,
            Observed = o.Observed,
            LiveSides = o.LiveSides,
            LockCount = o.LockCount,
            AckedReal = o.AckedReal,
            AckedViews = o.AckedViews,
            BuilderKey = N(o.BuilderKey),
            Destination = N(o.Destination),
            Eta = o.Eta,
            DestroyedRunningBlockade = o.DestroyedRunningBlockade,
            WithdrawPercent = o.WithdrawPercent,
            DetectorIsDecoyed = o.DetectorIsDecoyed,
            HullDamage = o.HullDamage,
            SquadSizeDamage = o.SquadSizeDamage,
            CriticalHits = o.CriticalHits,
            RepairActive = o.RepairActive,
            FastRepair = o.FastRepair,
            IonAccumulator = o.IonAccumulator,
            LaserAccumulator = o.LaserAccumulator,
            ShieldsAbsorbed = o.ShieldsAbsorbed,
            Contents = L(o.Contents.Where(x => !omit.Contains(x))),
        };
        if (o is Fleet f)
        {
            d.Fleet = new FleetDto
            {
                Real = f.Real,
                Reserve = f.Reserve,
                NewFleet = f.NewFleet,
                Battle = f.Battle,
                Blockade = f.Blockade,
                Bombard = f.Bombard,
                Assault = f.Assault
            };
        }

        if (o is Agent a)
        {
            d.Agent = new()
            {
                Skills = [.. a.Skills],
                Mission = N(a.Mission),
                OnMission = a.OnMission,
                ResignRequest = a.ResignRequest,
                ResignOnInjury = a.ResignOnInjury,
                RemoveRequest = a.RemoveRequest,
                Adrift = a.Adrift,
                IsDecoying = a.IsDecoying,
                ParentAtMission = N(a.ParentAtMission),
                LocationAtMission = N(a.LocationAtMission),
            };
        }

        if (o is Character c)
        {
            d.Character = new()
            {
                ForceBonus = c.ForceBonus,
                State = c.State,
                Captured = c.Captured,
                CanEscape = c.CanEscape,
                EscapeRequest = c.EscapeRequest,
                CanHeal = c.CanHeal,
                Healing = c.Healing,
                FastHeal = c.FastHeal,
                Captor = N(c.Captor),
                Injury = c.Injury,
                KnownJedi = c.KnownJedi,
                JediPotential = c.JediPotential,
                ForceRank = c.ForceRank,
                KnowsHeritage = c.KnowsHeritage,
                FinalBattleReady = c.FinalBattleReady,
                DagobahCompleted = c.DagobahCompleted,
                EncounterKey = N(c.EncounterKey),
                EncounterSerial = c.EncounterSerial,
                DiscoveredForceUser = N(c.DiscoveredForceUser),
                ForceActive = c.ForceActive,
                MissionHyperdriveModifier = c.MissionHyperdriveModifier,
                CommandKind = c.CommandKind,
            };
        }

        if (o is Facility x)
        {
            d.Facility = new()
            {
                ProcessingRate = x.ProcessingRate,
                Capacity = x.Capacity,
                Allocated = x.Allocated,
                Modifier = x.Modifier,
                CycleLength = x.CycleLength,
                State = x.State,
                Suspended = x.Suspended,
                PointPresent = x.PointPresent,
                PointProcessed = x.PointProcessed,
                Processing = x.Processing,
                OnStartupCycle = x.OnStartupCycle,
                CompletionDay = x.CompletionDay,
                WaitCounter = x.WaitCounter,
            };
        }

        if (o is ManufacturingManager m)
        {
            d.Manager = new()
            {
                System = R(m.System),
                Kind = m.Kind,
                Orders = L(m.Orders),
                CompletedPoints = m.CompletedPoints,
                Overflow = m.Overflow,
                TargetKey = R(m.TargetKey),
                ViewTargetKey = m.ViewTargetKey.Any(x => x is not null) ? [.. m.ViewTargetKey.Select(N)] : null,
                Reserved = m.Reserved ? true : null,
            };
        }

        if (o is StarSystem s)
        {
            d.System = new()
            {
                InitIndex = s.InitIndex,
                Disloyal = s.Disloyal,
                Populated = s.Populated,
                Support = s.Support,
                Energy = s.Energy,
                RawMaterials = s.RawMaterials,
                UsedEnergy = s.UsedEnergy,
                UsedRaw = s.UsedRaw,
                ProductionModifier = s.ProductionModifier,
                SmugglingPercent = s.SmugglingPercent,
                Garrisoned = s.Garrisoned,
                Control = s.Control,
                NeverBeenControlled = s.NeverBeenControlled,
                Uprising = s.Uprising,
                Suppressing = s.Suppressing,
                DeathStarNearby = s.DeathStarNearby,
                CombatUnitFastRepair = s.CombatUnitFastRepair,
                InciteTotal = s.InciteTotal,
                SubdueTotal = s.SubdueTotal,
                IncidentSupportDelta = s.IncidentSupportDelta,
                GarrisonRequirement = s.GarrisonRequirement,
                GarrisonSurplus = s.GarrisonSurplus,
                BattlePending = s.BattlePending,
                BattleToHost = s.BattleToHost,
                Blockade = s.Blockade,
                Battle = s.Battle,
                Explored = s.Explored,
                BattleReady = s.BattleReady,
                BattleWon = s.BattleWon,
                ControlBattleWon = s.ControlBattleWon,
                BattleWithdrew = s.BattleWithdrew,
                Blockader = s.Blockader,
                BattleLoss = [.. s.BattleLoss],
                AssaultLoss = [.. s.AssaultLoss],
                BombardLoss = [.. s.BombardLoss],
                Managers = L(s.Managers),
            };
        }

        if (o is Mission n)
        {
            d.Mission = new()
            {
                UserId = n.UserId,
                TaskStatus = n.TaskStatus,
                CompletionStatus = n.CompletionStatus,
                Phase = n.Phase,
                LastPhase = n.LastPhase,
                Ready = n.Ready,
                ImpliedTeam = n.ImpliedTeam,
                Mandatory = n.Mandatory,
                Origin = N(n.Origin),
                Objective = N(n.Objective),
                TargetKey = N(n.TargetKey),
                TargetLocation = N(n.TargetLocation),
                Leader = N(n.Leader),
                Team = L(n.Team),
                Decoys = L(n.Decoys),
                Captured = L(n.Captured),
                Recruited = N(n.Recruited),
                Teacher = N(n.Teacher),
                StartDay = n.StartDay,
                Accumulator = n.Accumulator,
                LevelsGained = n.LevelsGained,
                Encounters = n.Encounters,
            };
        }

        return d;
    }

    // ---- load ----

    /// <summary>
    /// Reads a save written by <see cref="Save"/> with the install's definitions. Throws
    /// <see cref="InvalidDataException"/> for another format or version, or a save that does not fit the definitions.
    /// Plain or gzip-compressed JSON.
    /// </summary>
    public static GameState Load(Stream stream, GameDefinitions definitions) => Load(stream, definitions, null);

    /// <summary>
    /// <see cref="Load(Stream, GameDefinitions)"/> with the controllers' UI-generator source per side (tests; default
    /// the process-wide generator).
    /// </summary>
    public static GameState Load(Stream stream, GameDefinitions definitions, Func<Owner, Func<int, int>>? rand)
    {
        if (!stream.CanSeek)
        { var copy = new MemoryStream(); stream.CopyTo(copy); copy.Position = 0; stream = copy; }
        long start = stream.Position;
        bool gzip = stream.ReadByte() == 31 && stream.ReadByte() == 139;
        stream.Position = start;
        using GZipStream? unzipped = gzip
            ? new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, true)
            : null;
        JsonNode? root;
        try
        { root = JsonNode.Parse(unzipped ?? stream); }
        catch (JsonException e) { throw new InvalidDataException("Not a save game: " + e.Message, e); }
        // A hand-edited or damaged save: every failure is a clean InvalidDataException, never a crash of the load path.
        try
        {
            string? format = root?["format"]?.GetValueKind() == JsonValueKind.String ? (string?)root["format"] : null;
            if (format != Format)
            {
                throw new InvalidDataException("Not an Open-SWR save game.");
            }

            int version = root!["version"]?.GetValueKind() == JsonValueKind.Number ? (int)root["version"]! : 0;
            if (version is 1 or 2 or 3)
            {
                throw new InvalidDataException("This save was made by an older version and can't be loaded.");
            }

            if (version != Version)
            {
                throw new InvalidDataException($"Save game version {version} is not supported (expected {Version}).");
            }

            SaveDto d = root.Deserialize<SaveDto>(Options)!;
            // The save names the mods it was played with; the definitions must come from the same mods, in order.
            static string List(IEnumerable<(string Id, string Version)> mods) => mods.Any()
                ? string.Join(", ", mods.Select(m => $"{m.Id} {m.Version}")) : "none";
            var saved = (d.Mods ?? []).Select(m => (m.Id, m.Version)).ToList();
            if (!saved.SequenceEqual(definitions.Mods))
            {
                throw new InvalidDataException(
                    $"Save game was played with mods: {List(saved)}; active mods: {List(definitions.Mods)}. Enable the same mods in the same order.");
            }

            return FromDto(d, definitions, rand);
        }
        catch (Exception e) when (e is not InvalidDataException)
        {
            throw new InvalidDataException("Save game does not fit the game data: " + e.Message, e);
        }
    }

    static GameState FromDto(SaveDto d, GameDefinitions defs, Func<Owner, Func<int, int>>? rand)
    {
        SettingsDto st = d.Settings;
        var game = new GameState(new GameSettings(st.PlayerSide, st.GalaxySize, st.Difficulty, st.VictoryFlag, st.Seed,
            st.HeadToHead, st.Opponent), defs);
        foreach (uint i in d.Sectors)
        {
            game.Sectors.Add(new Sector(defs.Sectors.First(r => r.Common.Index == i)));
        }

        var sectors = game.Sectors.ToDictionary(s => s.Definition.Common.Index);

        // Pass 1: instances (managers after their systems).
        var map = new Dictionary<uint, GameObject>();
        GameObject O(uint r) => map[r];
        T? N<T>(uint? r) where T : GameObject => r is { } x ? (T)map[x] : null;
        foreach (ObjectDto? o in d.Objects.Where(o => o.Kind != "manager"))
        {
            map[SdRef.Make(Family.Of(o.Type), o.Id)] = o.Kind switch
            {
                "fixed" => new[] { game.Staging, game.MissionManager }.Single(x => x.Type == o.Type && x.Id == o.Id),
                "mission" => new Mission(defs.Missions.First(r => r.Common.Ref == o.Type), o.Id)
                {
                    FactSink = game,
                    UserId = o.Mission!.UserId,
                    ImpliedTeam = o.Mission.ImpliedTeam,
                    Mandatory = o.Mission.Mandatory,
                },
                "system" => Check(new StarSystem(defs.Systems.First(r => r.Common.Ref == o.Type),
                sectors[defs.Systems.First(r => r.Common.Ref == o.Type).SectorIndex])
                { InitIndex = o.System!.InitIndex }, o),
                "facility" => new Facility(Typed(o, defs), o.Owner, o.Id, o.Facility!.ProcessingRate),
                "character" => Check(new Character(defs.MajorCharacters.Concat(defs.MinorCharacters)
                .First(r => r.Common.Ref == o.Type), o.Owner), o),
                "agent" => new Agent(Typed(o, defs), o.Owner, o.Id),
                "fleet" => new Fleet(Typed(o, defs), o.Owner, o.Id),
                "object" => new GameObject(Typed(o, defs), o.Owner, o.Id),
                var k => throw new InvalidDataException($"Unknown object kind {k}."),
            };
        }

        foreach (ObjectDto? o in d.Objects.Where(o => o.Kind == "manager"))
        {
            map[SdRef.Make(Family.Of(o.Type), o.Id)] = Check(new ManufacturingManager((StarSystem)O(o.Manager!.System),
                o.Manager.Kind, o.Id), o);
        }

        // Pass 2: fields and references.
        foreach (ObjectDto o in d.Objects)
        {
            GameObject x = O(SdRef.Make(Family.Of(o.Type), o.Id));
            x.Owner = o.Owner;
            (x.Usable, x.Created, x.Completed, x.Destroyed, x.Enroute, x.EnrouteActive, x.Existing, x.Damaged,
                x.HyperdriveActive, x.Autorouting, x.Locked, x.ReadyForDelete, x.Constructed) =
                (o.Usable, o.Created, o.Completed, o.Destroyed, o.Enroute, o.EnrouteActive, o.Existing, o.Damaged,
                o.HyperdriveActive, o.Autorouting, o.Locked, o.ReadyForDelete, o.Constructed);
            x.AutoscrapRequested = o.AutoscrapRequested;
            x.DestroyedReason = o.DestroyedReason;
            x.Observed = o.Observed;
            x.LiveSides = o.LiveSides;
            x.LockCount = o.LockCount;
            x.AckedReal = o.AckedReal;
            x.AckedViews = o.AckedViews;
            x.BuilderKey = N<ManufacturingManager>(o.BuilderKey);
            x.Destination = N<GameObject>(o.Destination);
            x.Eta = o.Eta;
            x.DestroyedRunningBlockade = o.DestroyedRunningBlockade;
            x.WithdrawPercent = o.WithdrawPercent;
            x.DetectorIsDecoyed = o.DetectorIsDecoyed;
            x.HullDamage = o.HullDamage;
            x.SquadSizeDamage = o.SquadSizeDamage;
            x.CriticalHits = o.CriticalHits;
            (x.RepairActive, x.FastRepair) = (o.RepairActive, o.FastRepair);
            x.IonAccumulator = o.IonAccumulator;
            x.LaserAccumulator = o.LaserAccumulator;
            x.ShieldsAbsorbed = o.ShieldsAbsorbed;
            foreach (uint r in o.Contents)
            {
                x.Add(O(r));
            }

            if (x is Fleet f && o.Fleet is { } fl)
            {
                (f.Real, f.Reserve, f.NewFleet, f.Battle, f.Blockade, f.Bombard, f.Assault) = (fl.Real, fl.Reserve,
                    fl.NewFleet, fl.Battle, fl.Blockade, fl.Bombard, fl.Assault);
            }

            if (x is Agent a && o.Agent is { } ad)
            {
                ad.Skills.CopyTo(a.Skills, 0);
                a.Mission = N<Mission>(ad.Mission);
                a.OnMission = ad.OnMission;
                a.ResignRequest = ad.ResignRequest;
                a.ResignOnInjury = ad.ResignOnInjury;
                a.RemoveRequest = ad.RemoveRequest;
                a.Adrift = ad.Adrift;
                a.IsDecoying = ad.IsDecoying;
                a.ParentAtMission = N<GameObject>(ad.ParentAtMission);
                a.LocationAtMission = N<StarSystem>(ad.LocationAtMission);
            }
            if (x is Character c && o.Character is { } cd)
            {
                c.ForceBonus = cd.ForceBonus;
                c.State = cd.State;
                c.Captured = cd.Captured;
                c.CanEscape = cd.CanEscape;
                c.EscapeRequest = cd.EscapeRequest;
                c.CanHeal = cd.CanHeal;
                c.Healing = cd.Healing;
                c.FastHeal = cd.FastHeal;
                c.Captor = N<GameObject>(cd.Captor);
                c.Injury = cd.Injury;
                c.KnownJedi = cd.KnownJedi;
                c.JediPotential = cd.JediPotential;
                c.ForceRank = cd.ForceRank;
                (c.KnowsHeritage, c.FinalBattleReady, c.DagobahCompleted) = (cd.KnowsHeritage, cd.FinalBattleReady,
                    cd.DagobahCompleted);
                c.EncounterKey = N<Character>(cd.EncounterKey);
                c.EncounterSerial = cd.EncounterSerial;
                if (cd.DiscoveredForceUser is { } dk)
                {
                    c.DiscoveredForceUser = N<Character>(dk);
                }
                // An old save kept the key on the discovered character: reverse it (one discoverer with several
                // discovered characters keeps the one loaded last; no sim reader.
                if (N<Character>(cd.DiscoveredBy) is { } by)
                {
                    by.DiscoveredForceUser = c;
                }

                c.ForceActive = cd.ForceActive;
                c.MissionHyperdriveModifier = cd.MissionHyperdriveModifier;
                c.CommandKind = cd.CommandKind;
            }
            if (x is Facility fa && o.Facility is { } fd)
            {
                fa.Capacity = fd.Capacity;
                fa.Allocated = fd.Allocated;
                fa.Modifier = fd.Modifier;
                fa.CycleLength = fd.CycleLength;
                fa.State = fd.State;
                (fa.Suspended, fa.PointPresent, fa.PointProcessed, fa.Processing, fa.OnStartupCycle) = (fd.Suspended,
                    fd.PointPresent, fd.PointProcessed, fd.Processing, fd.OnStartupCycle);
                fa.CompletionDay = fd.CompletionDay;
                fa.WaitCounter = fd.WaitCounter;
            }
            if (x is ManufacturingManager m && o.Manager is { } md)
            {
                m.Orders.AddRange(md.Orders.Select(O));
                m.CompletedPoints = md.CompletedPoints;
                m.Overflow = md.Overflow;
                m.TargetKey = O(md.TargetKey);
                for (int i = 0; i < (md.ViewTargetKey?.Length ?? 0); i++)
                {
                    m.ViewTargetKey[i] = md.ViewTargetKey![i] is { } k ? O(k) : null;
                }

                m.Reserved = md.Reserved == true;
            }
            if (x is StarSystem s && o.System is { } sd)
            {
                s.Disloyal = sd.Disloyal;
                s.Populated = sd.Populated;
                s.Support = sd.Support;
                s.Energy = sd.Energy;
                s.RawMaterials = sd.RawMaterials;
                (s.UsedEnergy, s.UsedRaw) = (sd.UsedEnergy, sd.UsedRaw);
                s.ProductionModifier = sd.ProductionModifier;
                s.SmugglingPercent = sd.SmugglingPercent;
                s.Garrisoned = sd.Garrisoned;
                s.Control = sd.Control;
                s.NeverBeenControlled = sd.NeverBeenControlled;
                s.Uprising = sd.Uprising;
                s.Suppressing = sd.Suppressing;
                s.DeathStarNearby = sd.DeathStarNearby;
                s.CombatUnitFastRepair = sd.CombatUnitFastRepair;
                s.InciteTotal = sd.InciteTotal;
                s.SubdueTotal = sd.SubdueTotal;
                s.IncidentSupportDelta = sd.IncidentSupportDelta;
                s.GarrisonRequirement = sd.GarrisonRequirement;
                s.GarrisonSurplus = sd.GarrisonSurplus;
                s.BattlePending = sd.BattlePending;
                s.BattleToHost = sd.BattleToHost;
                s.Blockade = sd.Blockade;
                s.Battle = sd.Battle;
                s.Explored = sd.Explored;
                s.BattleReady = sd.BattleReady;
                s.BattleWon = sd.BattleWon;
                s.BattleWithdrew = sd.BattleWithdrew;
                s.Blockader = sd.Blockader;
                s.ControlBattleWon = sd.ControlBattleWon;
                sd.BattleLoss.CopyTo(s.BattleLoss, 0);
                sd.AssaultLoss.CopyTo(s.AssaultLoss, 0);
                sd.BombardLoss.CopyTo(s.BombardLoss, 0);
                for (int i = 0; i < sd.Managers.Count; i++)
                {
                    s.Managers[i] = (ManufacturingManager)O(sd.Managers[i]);
                }
            }
            if (x is Mission n && o.Mission is { } nd)
            {
                n.TaskStatus = nd.TaskStatus;
                n.CompletionStatus = nd.CompletionStatus;
                n.Phase = nd.Phase;
                n.LastPhase = nd.LastPhase;
                n.Ready = nd.Ready;
                n.Origin = N<GameObject>(nd.Origin);
                n.Objective = N<GameObject>(nd.Objective);
                n.TargetKey = N<GameObject>(nd.TargetKey);
                n.TargetLocation = N<GameObject>(nd.TargetLocation);
                n.Leader = N<Agent>(nd.Leader);
                n.Team.AddRange(nd.Team.Select(r => (Agent)O(r)));
                n.Decoys.AddRange(nd.Decoys.Select(r => (Agent)O(r)));
                n.Captured.AddRange(nd.Captured.Select(r => (Agent)O(r)));
                n.Recruited = N<Character>(nd.Recruited);
                n.Teacher = N<Character>(nd.Teacher);
                n.StartDay = nd.StartDay;
                n.Accumulator = nd.Accumulator;
                n.LevelsGained = nd.LevelsGained;
                n.Encounters = nd.Encounters;
            }
        }

        // Game lists and fields.
        game.HeadquartersSystem = N<StarSystem>(d.Headquarters);
        game.Systems.AddRange(d.Systems.Select(r => (StarSystem)O(r)));
        game.Characters.AddRange(d.Characters.Select(r => (Character)O(r)));
        game.Created.AddRange(d.Created.Select(O));
        game.Fleets.AddRange(d.Fleets.Select(r => (Fleet)O(r)));
        game.Facilities.AddRange(d.Facilities.Select(r => (Facility)O(r)));
        game.Missions.AddRange(d.Missions.Select(r => (Mission)O(r)));
        foreach (uint r in d.Abodes)
        {
            game.Abodes[O(r).Type] = O(r);
        }
        // A save holds ReadyForDelete only on deleted objects (their delete handling ran in the same tick); they are in
        // no container.
        foreach (GameObject x in map.Values)
        {
            x.Deleted = x.ReadyForDelete && x.Container is null;
        }

        game.IdCounter = d.NextId;
        game.Ready = d.Ready;
        // Saves before this change kept manager F8 without both live sides.
        if (game.Ready)
        {
            (game.MissionManager.Observed, game.MissionManager.LiveSides) = (SideSet.Both, SideSet.Both);
        }

        game.BattleRequired = d.BattleRequired;
        game.VictoryState = d.VictoryState;
        game.StoryFlags = d.StoryFlags ?? new();
        game.WaveTick = d.WaveTick;
        foreach (int[] e in d.WaveCounts)
        {
            game.WaveCounts[(Owner)e[0]] = e[1];
        }

        foreach (SideDto sd in d.Sides)
        {
            SideState s = game.Sides[sd.Side];
            s.MaintenanceCapacity = sd.MaintenanceCapacity;
            s.MaintenanceAllocated = sd.MaintenanceAllocated;
            s.Demand = sd.Demand;
            s.Exceeded = sd.Exceeded;
            s.Speed = sd.Speed;
            s.RawStock = sd.RawStock;
            s.RefinedStock = sd.RefinedStock;
            s.RefineryWaitList.AddRange(sd.RefineryWaitList.Select(w => new WaitEntry((Facility)O((uint)w[0]),
                (int)w[1])));
            s.ManufacturingWaitList.AddRange(sd.ManufacturingWaitList.Select(w => new WaitEntry((Facility)O((uint)w[0]),
                (int)w[1])));
            sd.ResearchPoints.CopyTo(s.ResearchPoints, 0);
            sd.ResearchOrder.CopyTo(s.ResearchOrder, 0);
            sd.ResearchExhausted.CopyTo(s.ResearchExhausted, 0);
            s.CostScale = sd.CostScale;
            s.RecruitmentDone = sd.RecruitmentDone;
        }
        foreach (ViewDto v in d.Views)
        {
            game.Views[(O(v.Object), v.Side)] = new View
            {
                Owner = v.Owner,
                Parent = N<GameObject>(v.Parent),
                Destroyed = v.Destroyed,
                Enroute = v.Enroute,
                Uprising = v.Uprising,
                Populated = v.Populated,
                Explored = v.Explored,
                Captured = v.Captured,
                Support = v.Support,
                Completed = v.Completed,
                Created = v.Created,
                Usable = v.Usable,
                BuilderKey = N<ManufacturingManager>(v.BuilderKey),
                EnrouteActive = v.EnrouteActive,
                RoleMission = N<Mission>(v.RoleMission),
                Blockade = v.Blockade,
                Battle = v.Battle,
                Damaged = v.Damaged,
                Speed = v.Speed,
                Control = v.Control,
                QueueCount = v.QueueCount,
                TaskStatus = v.TaskStatus,
                CompletionStatus = v.CompletionStatus,
                NeverBeenControlled = v.NeverBeenControlled,
                Updated = v.Updated,
            };
        }

        foreach (TimerDto t in d.Timers)
        {
            object? subject = t.Subject is { } r ? O(r) : t.SubjectSide != Owner.None ? game.Sides[t.SubjectSide]
                : null;
            TimerCatalogue.Slot(game, t.Type, t.Target, subject).Restore(t.Serial, t.Base, t.Variance, t.Active);
        }
        foreach (EventDto e in d.Events)
        {
            game.Clock.RestoreTimed(new TimerEvent(game.Timers[(e.Type, e.Target)], e.Serial, e.Base,
                e.Variance)
            { FireDay = e.FireDay });
        }

        Command C(CommandDto c) => new((CommandType)c.Type, c.Side)
        {
            Targets = [.. c.Targets.Select((r, i) => (O(r), c.Modes[i]))],
            ArgRef = N<GameObject>(c.ArgRef),
            ArgInt = c.ArgInt,
            Fields = c.Fields,
            Decoys = [.. c.Decoys.Select(O)],
            Serial = c.Serial,
            Sequence = c.Sequence,
            Text = c.Text,
        };
        foreach (CommandDto c in d.Commands)
        {
            game.Clock.Submit(C(c));
        }

        foreach (ControllerDto k in d.Controllers ?? [])
        {
            Ai.Controller controller = k.Kind switch
            {
                1 => rand is null ? new Ai.HumanController(k.Side)
                    : new Ai.HumanController(k.Side) { Rand = rand(k.Side) },
                3 => rand is null ? new Ai.ComputerController(k.Side)
                : new Ai.ComputerController(k.Side) { Rand = rand(k.Side) },
                // Draws nothing.
                4 => new Ai.OpenSWRController(k.Side),
                _ => throw new InvalidDataException($"Controller of side {k.Side} has the unknown kind {k.Kind}."),
            };
            controller.NextSequence = k.NextSequence;
            foreach (CommandDto c in k.Outbox)
            {
                controller.Append(C(c));
            }

            if (controller is Ai.ComputerController computer)
            {
                computer.Restore(k.Issued, k.DaysSinceReset);
            }

            if (controller is Ai.OpenSWRController openswr)
            {
                openswr.Load(game, k.Issued, k.OpenSWR);
            }

            if (controller is Ai.HumanController human && k.Advisor is { } advisor)
            {
                human.Advisor = Advisor.Load(game, k.Side, advisor, () => game.Clock.Tick);
            }

            game.Controllers[k.Side] = controller;
        }
        game.Clock.Restore(d.Tick, d.Day, d.TicksPerDay, d.SubTick, d.DayDue, d.Serial);
        game.Random.Restore(d.RngState, d.RngDraws);
        if (d.Log is not null)
        {
            game.Log.AddRange(d.Log);
        }

        game.FilterMode = d.FilterMode ?? MapFilter.Off;
        if (d.Windows is not null)
        {
            game.Windows.AddRange(d.Windows);
        }

        Messages.Migrate(game);
        // The computer AI continues: restored, then the original's load effects with their draws (side 1, side 2). An
        // older save without it keeps the rebuild path: game start on the first tick (not the original's behaviour).
        if (d.Controllers?.Any(k => k.Computer is not null) == true)
        {
            foreach (ControllerDto k in d.Controllers)
            {
                if (k.Computer is { } ai && game.Controllers[k.Side] is Ai.ComputerController computer)
                {
                    computer.Load(ai, game, O);
                }
            }

            Ai.Controller.AfterLoad(game);
        }
        return game;
    }

    // Kinds whose type comes straight from the save: it must name a record of the game data (readers resolve it).
    /// <summary>An object whose id comes from its definition must have the saved id.</summary>
    static uint Typed(ObjectDto d, GameDefinitions defs) =>
        defs.Resolve(d.Type) is not null ? d.Type
        : throw new InvalidDataException(
        $"Object {d.Id} has type {Family.Of(d.Type)}:{SdRef.IndexOf(d.Type)}, not in the game data.");

    static T Check<T>(T o, ObjectDto d) where T : GameObject =>
        o.Id == d.Id ? o
        : throw new InvalidDataException(
        $"Object {Family.Of(d.Type)}:{SdRef.IndexOf(d.Type)} has id {o.Id}, saved {d.Id}.");
}
