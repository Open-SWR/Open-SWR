namespace OpenSWR.Sim;

/// <summary>Processing facility state.</summary>
public enum FacilityState
{
    /// <summary>No state.</summary>
    None,
    /// <summary>Waiting for the manager.</summary>
    Waiting,
    /// <summary>Working on a product.</summary>
    Processing,
    /// <summary>The product is finished.</summary>
    Done,
    /// <summary>Nothing to do.</summary>
    Idle
}

/// <summary>
/// Processing facility (families 40-47): shipyard, training facility, construction yard, Mine, Refinery.
/// </summary>
public sealed class Facility(uint type, Owner owner, uint id, int processingRate) : GameObject(type, owner, id)
{
    /// <summary>ProcessingRate.</summary>
    public int ProcessingRate { get; } = processingRate;
    /// <summary>True for a mine or a refinery.</summary>
    public bool IsMineOrRefinery => Family.Of(Type) is Families.Mine or Families.Refinery;
    /// <summary>The capacity a Mine or Refinery gets once active (and back on an owner change).</summary>
    public const int MineCapacity = 50;
    /// <summary>Capacity of the allocation pair: MineCapacity once active (Mine/Refinery).</summary>
    public int Capacity { get; set; }
    /// <summary>Maintenance points allocated to the facility.</summary>
    public int Allocated { get; set; }
    /// <summary>Production modifier percent, initial 100.</summary>
    public int Modifier { get; set; } = 100;
    /// <summary>Cycle length in days.</summary>
    public int CycleLength { get; set; }
    /// <summary>Production state of the facility.</summary>
    public FacilityState State { get; set; } = FacilityState.Idle;
    /// <summary>The facility is suspended (changed through the <see cref="Economy"/> setters).</summary>
    public bool Suspended { get; set; }
    /// <summary>The facility has a production point waiting.</summary>
    public bool PointPresent { get; set; }
    /// <summary>The production point was processed.</summary>
    public bool PointProcessed { get; set; }
    /// <summary>The facility is processing.</summary>
    public bool Processing { get; set; }
    /// <summary>The facility is in its first (startup) cycle.</summary>
    public bool OnStartupCycle { get; set; }
    /// <summary>ETC: completion day while processing, else 0.</summary>
    public int CompletionDay { get; set; }
    /// <summary>Wait counter: +1 on every state change into or out of WAITING.</summary>
    public int WaitCounter { get; set; }
}

/// <summary>
/// Side object (family 243): maintenance pair, demand, stocks, wait lists, speed.
/// </summary>
public sealed class SideState(uint sdRef)
{
    /// <summary>Side object reference (Refs.AllianceSide Alliance, Refs.EmpireSide Empire).</summary>
    public uint Ref { get; } = sdRef;
    /// <summary>Maintenance points the side can pay.</summary>
    public int MaintenanceCapacity { get; set; }
    /// <summary>Maintenance points allocated.</summary>
    public int MaintenanceAllocated { get; set; }
    /// <summary>Maintenance points demanded.</summary>
    public int Demand { get; set; }
    /// <summary>Maintenance exceeded flag.</summary>
    public bool Exceeded { get; set; }
    /// <summary>Ticks per day chosen by this side, default 1.</summary>
    public int Speed { get; set; } = 1;
    /// <summary>Raw material stock.</summary>
    public int RawStock { get; set; }
    /// <summary>Refined material stock.</summary>
    public int RefinedStock { get; set; }
    /// <summary>Refineries waiting for raw material, FIFO.</summary>
    public List<WaitEntry> RefineryWaitList { get; } = [];
    /// <summary>Manufacturing facilities waiting for refined material.</summary>
    public List<WaitEntry> ManufacturingWaitList { get; } = [];
    /// <summary>Side number from the side's own SdRef (the Alliance side object gives 1, the Empire one 2).</summary>
    public Owner Owner => Ref == Refs.AllianceSide ? Owner.Alliance : Owner.Empire;
    /// <summary>
    /// Research lines by mission kind k (0 ship, 1 facility, 2 troop): points, current
    /// order, and exhausted flag per kind; all 0 at start.
    /// </summary>
    public int[] ResearchPoints { get; } = new int[3];
    /// <summary>Current research order per kind.</summary>
    public int[] ResearchOrder { get; } = new int[3];
    /// <summary>Research of the kind is exhausted.</summary>
    public bool[] ResearchExhausted { get; } = new bool[3];
    /// <summary>Research cost scale: 100, set to the number of systems placed in new-game step 11.</summary>
    public int CostScale { get; set; } = 100;
    /// <summary>Recruitment exhausted: set by the recruit pick taking the last candidate, never cleared.</summary>
    public bool RecruitmentDone { get; set; }
}

/// <summary>Wait-list entry: facility and its wait counter when it joined; stale once the counter moved.</summary>
public readonly record struct WaitEntry(Facility Facility, int Counter);

/// <summary>Manufacturing manager kind.</summary>
public enum ManufacturingKind
{
    /// <summary>Shipyard manager.</summary>
    Ship,
    /// <summary>Construction manager.</summary>
    Construction,
    /// <summary>Training manager.</summary>
    Training
}

/// <summary>
/// Per-system manufacturing manager (MANMGRSD 160 construction, 162 shipyard, 164 training), created at system init;
/// not in the system's contents; counter ids at system creation. Its owner is the system's owner (Inferred).
/// </summary>
public sealed class ManufacturingManager(StarSystem system, ManufacturingKind kind, uint id)
    : GameObject(kind switch
    {
        ManufacturingKind.Construction => Refs.ConstructionManager,
        ManufacturingKind.Ship => Refs.ShipyardManager,
        _ => Refs.TrainingManager
    }, Owner.Neutral, id)
{
    /// <summary>The system of the manager.</summary>
    public override StarSystem System { get; } = system;
    /// <summary>Kind of production the manager runs.</summary>
    public ManufacturingKind Kind { get; } = kind;
    /// <summary>The system's owner; Neutral once destroyed.</summary>
    public override Owner Owner { get => Destroyed ? Owner.Neutral : System.Owner; set { } }
    /// <summary>Queue: queued units in key order; the head's type is ProductKey.</summary>
    public List<GameObject> Orders { get; } = [];
    /// <summary>CompletedPointCount: points completed on the current order.</summary>
    public int CompletedPoints { get; set; }
    /// <summary>Points carried over to the next order.</summary>
    public int Overflow { get; set; }
    /// <summary>
    /// TargetKey: the manager's own system until order SetProductionTarget; reset to it by another routine.
    /// </summary>
    public GameObject TargetKey { get; set; } = system;
    /// <summary>
    /// TargetKey of each side's frozen view (index = side) at its last refresh: setup step 24 and the knowledge updates
    /// that refresh managers copy it; null = never refreshed. Live views mirror the real value.
    /// </summary>
    public GameObject?[] ViewTargetKey { get; } = new GameObject?[3];
    /// <summary>
    /// Reserved: toggled by SetReserved, cleared by the owner and Existing hooks; read only by the advisor model (no
    /// delegated producer here).
    /// </summary>
    public bool Reserved { get; set; }
}

/// <summary>A sector of the galaxy.</summary>
public sealed class Sector(SectorRecord definition)
{
    /// <summary>The SD record of the sector.</summary>
    public SectorRecord Definition { get; } = definition;
    /// <summary>SdRef of the sector.</summary>
    public uint Ref => Definition.Common.Ref;
    /// <summary>True for a core sector.</summary>
    public bool IsCore => Definition.Group == SectorRecord.CoreGroup;
}

/// <summary>A star system.</summary>
public sealed class StarSystem(SystemRecord definition, Sector sector) : GameObject(definition.Common.Ref,
    Owner.Neutral, definition.Common.Index)
{
    /// <summary>The SD record of the system.</summary>
    public SystemRecord Definition { get; } = definition;
    /// <summary>The sector the system belongs to.</summary>
    public Sector Sector { get; } = sector;
    /// <summary>Core = parent sector Group 1.</summary>
    public bool IsCore => Sector.IsCore;
    /// <summary>Creation position in step 12 (control buckets, rim, Coruscant, Yavin, HQ).</summary>
    public int InitIndex { get; init; }
    /// <summary>The system is disloyal.</summary>
    public bool Disloyal { get; set; }
    /// <summary>The system is populated.</summary>
    public bool Populated { get; set; }
    /// <summary>The full support share in per cent; the two sides' shares add up to it.</summary>
    public const int FullSupport = 100;
    /// <summary>Alliance share of popular support, 0-100; the Empire share is 100 - Support.</summary>
    public int Support { get; set; }
    /// <summary>Energy of the system.</summary>
    public int Energy { get; set; }
    /// <summary>Raw materials of the system.</summary>
    public int RawMaterials { get; set; }
    /// <summary>Energy in use, recomputed only by the facilities check.</summary>
    public int UsedEnergy { get; set; }
    /// <summary>Raw material in use, recomputed only by the Mines check.</summary>
    public int UsedRaw { get; set; }
    /// <summary>Production modifier percent, initial 100.</summary>
    public int ProductionModifier { get; set; } = 100;
    /// <summary>SmugglingPercent (-100...100).</summary>
    public int SmugglingPercent { get; set; }
    /// <summary>Garrisoned (system flag): >= 1 troop directly in the system; drives timer GarrisonSupport.</summary>
    public bool Garrisoned { get; set; }
    /// <summary>
    /// Control: owner, support control and military control (<see cref="SystemControl"/>). Inferred: computed by the
    /// setup's final init (step 23), as the run-3 values fit.
    /// </summary>
    public SystemControl Control { get; set; }
    /// <summary>System flag NeverBeenControlled: set by the base init, cleared by the core class init.</summary>
    public bool NeverBeenControlled { get; set; }
    /// <summary>The system is in uprising (set through <see cref="Systems"/>).</summary>
    public bool Uprising { get; set; }
    /// <summary>An uprising is being suppressed.</summary>
    public bool Suppressing { get; set; }
    /// <summary>
    /// System flag DeathStarNearby (<see cref="DeathStar.RecomputeNearby"/>): read by the requirement, support change,
    /// smuggling and incident formulas.
    /// </summary>
    public bool DeathStarNearby { get; set; }
    /// <summary>
    /// System flag CombatUnitFastRepair: the ship manager has >= 1 non-suspended member
    /// (<see cref="Repair.SetCombatUnitFastRepair"/>).
    /// </summary>
    public bool CombatUnitFastRepair { get; set; }
    /// <summary>Total incite points of the uprising, 0 initially (Inferred).</summary>
    public int InciteTotal { get; set; }
    /// <summary>Total subdue points of the uprising.</summary>
    public int SubdueTotal { get; set; }
    /// <summary>Support change caused by incidents.</summary>
    public int IncidentSupportDelta { get; set; }
    /// <summary>Garrison requirement. Inferred: computed by the setup's final init (step 23).</summary>
    public int GarrisonRequirement { get; set; }
    /// <summary>Troops above the garrison requirement.</summary>
    public int GarrisonSurplus { get; set; }
    /// <summary>A battle is pending in the system.</summary>
    public bool BattlePending { get; set; }
    /// <summary>
    /// BattleToHost: set when BattlePending turns on, cleared when the battle start walk examines the system.
    /// </summary>
    public bool BattleToHost { get; set; }
    /// <summary>The system is blockaded.</summary>
    public bool Blockade { get; set; }
    /// <summary>A battle is under way in the system.</summary>
    public bool Battle { get; set; }
    /// <summary>System flag Explored: set when the system is created, never cleared.</summary>
    public bool Explored { get; set; }
    /// <summary>
    /// ControlKind BattleReady: owner of the last fleet / fighter reported Usable directly here; 0 initially.
    /// </summary>
    public Owner BattleReady { get; set; }
    /// <summary>BattleWon record and ControlKind BattleWon side.</summary>
    public Owner BattleWon { get; set; }
    /// <summary>Side that won the battle, as the control kind records it.</summary>
    public Owner ControlBattleWon { get; set; }
    /// <summary>
    /// ControlKind BattleWithdrew: the first side whose fleet / fighter left the BattlePending system.
    /// </summary>
    public Owner BattleWithdrew { get; set; }
    /// <summary>Stored blockading side; set when Blockade is set with a blockading side 1 or 2.</summary>
    public Owner Blockader { get; set; }
    /// <summary>
    /// Per-side loss records, index side - 1 (sides 1-3): battle losses (DestroyedReason Battle), assault
    /// losses (DestroyedReason Assault), bombardment losses (DestroyedReason Bombardment).
    /// </summary>
    public int[] BattleLoss { get; } = new int[3];
    /// <summary>Assault losses per side.</summary>
    public int[] AssaultLoss { get; } = new int[3];
    /// <summary>Bombardment losses per side.</summary>
    public int[] BombardLoss { get; } = new int[3];
    /// <summary>Manufacturing managers by kind (created at system init).</summary>
    public ManufacturingManager[] Managers { get; } = new ManufacturingManager[3];

    /// <summary>Support share of a side in per cent.</summary>
    public int SupportFor(Owner side) => ShareOf(side, Support);

    /// <summary>Support share of a side in per cent, from the Alliance share.</summary>
    public static int ShareOf(Owner side, int allianceSupport) =>
        side == Owner.Alliance ? allianceSupport : FullSupport - allianceSupport;
}
