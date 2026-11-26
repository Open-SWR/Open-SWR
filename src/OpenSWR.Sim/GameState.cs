using OpenSWR.Data.Dat;

namespace OpenSWR.Sim;

/// <summary>Object owner: side 1, side 2, or 3 = neutral / galaxy.</summary>
public enum Owner { None = 0, Alliance = 1, Empire = 2, Neutral = 3 }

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
    TaskStatus,
    CompletionStatus,
    ExistingChanged,
    UsableChanged,
    OwnerChanged,
    HyperdriveChanged,
    Completed,
    MissionReady,
    MissionPhase,
    ParentChanged,
    /// <summary>An agent's mission changed.</summary>
    AgentMission,
    /// <summary>Travel timer start (Old = Base, New = fire day).</summary>
    TravelStart,
}

/// <summary>
/// The computer side's controller (openswr option, not in the original): the original-faithful AI or openswr's own AI.
/// </summary>
public enum ComputerOpponent { Original, OpenSWR }

/// <summary>New-game options. <see cref="Opponent"/> is an openswr option, not in the original.</summary>
public sealed record GameSettings(Owner PlayerSide, int GalaxySize, int Difficulty, int VictoryFlag, int Seed,
bool HeadToHead = false,
    ComputerOpponent Opponent = ComputerOpponent.Original)
{
    /// <summary>TB settings column: 1 + 3*(side - 1) + difficulty; head to head = 7.</summary>
    public int Column => HeadToHead ? 7 : 1 + 3 * ((int)PlayerSide - 1) + Difficulty;
}

/// <summary>A yes / no per side: which sides observe an object, see it live, or acknowledged it.</summary>
public readonly record struct SideSet(bool Alliance, bool Empire)
{
    /// <summary>The empty set and the set of both sides.</summary>
    public static readonly SideSet None = default;
    /// <summary>The empty set and the set of both sides.</summary>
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
/// Capital ship critical-hit counters, in counter order: 0 ShieldRechargeRateCH, 1 WeaponRechargeRateCH, 2
/// TractorBeamPowerCH, 3 SpeedCH, 4 PrimaryHyperdriveModifier, 5 BackupHyperdriveModifier.
/// </summary>
public readonly record struct CriticalHitCounts(int ShieldRecharge, int WeaponRecharge, int TractorBeam, int Speed,
    int PrimaryHyperdrive, int BackupHyperdrive)
{
    /// <summary>Counter k in counter order.</summary>
    public int this[int k] => k switch
    {
        0 => ShieldRecharge,
        1 => WeaponRecharge,
        2 => TractorBeam,
        3 => Speed,
        4 => PrimaryHyperdrive,
        5 => BackupHyperdrive,
        _ => throw new ArgumentOutOfRangeException(nameof(k)),
    };
    /// <summary>This set of counters with counter k replaced.</summary>
    public CriticalHitCounts With(int k, int value) => k switch
    {
        0 => this with { ShieldRecharge = value },
        1 => this with { WeaponRecharge = value },
        2 => this with
        { TractorBeam = value },
        3 => this with { Speed = value },
        4 => this with { PrimaryHyperdrive = value },
        5 => this with
        { BackupHyperdrive = value },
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
    /// <summary>True for facility families.</summary>
    public static bool IsFacility(uint sdRef) => Of(sdRef) is >= Families.Headquarters and < Families.MajorCharacter;
    /// <summary>True for special force families.</summary>
    public static bool IsSpecialForce(uint sdRef) => Of(sdRef) is >= Families.SpecialForce and < Families.Mission;
}

/// <summary>
/// Unit, facility, fleet, system or character: an instance of an SD definition, possibly containing other objects.
/// Contents are kept in key order (family class, object id) ascending, never insertion order.
/// </summary>
public class GameObject(uint type, Owner owner, uint id)
{
    /// <summary>SdRef of the definition (its family and Index).</summary>
    public uint Type { get; } = type;
    /// <summary>
    /// Object id: SD Index for characters, sectors, systems, abodes; otherwise auto-assigned
    /// (<see cref="GameState.NextId"/>).
    /// </summary>
    public uint Id { get; } = id;
    /// <summary>
    /// Owner side. Changes after setup go through <see cref="Objects.SetOwner"/> (owner notification).
    /// </summary>
    public virtual Owner Owner { get; set; } = owner;
    /// <summary>
    /// Autoscrap request flag. Set on one unit per firing of timer Maintenance while the side's maintenance is
    /// exceeded.
    /// </summary>
    public bool AutoscrapRequested { get; set; }
    // Object flags (names from the debug notifications), all stored, the derived ones (Usable, Enroute, Existing)
    // included.
    // Objects created by setup steps 9-18 start Created, Completed, Constructed and so Existing and Usable
    // (SetSetupFlags).
    // Changes after setup go through the Objects setters, which run the flag hooks and post the notifications.
    /// <summary>Derived: the object can act and be used (Existing and not otherwise blocked).</summary>
    public bool Usable { get; set; } = true;
    /// <summary>The object was created.</summary>
    public bool Created { get; set; } = true;
    /// <summary>The object is complete (a queued unit stays incomplete until built).</summary>
    public bool Completed { get; set; } = true;
    /// <summary>The object was destroyed.</summary>
    public bool Destroyed { get; set; }
    /// <summary>The object is in travel.</summary>
    public bool Enroute { get; set; }
    /// <summary>The travel is active.</summary>
    public bool EnrouteActive { get; set; }
    /// <summary>Derived: the object exists in the game world.</summary>
    public bool Existing { get; set; } = true;
    /// <summary>The unit is damaged and can be repaired.</summary>
    public bool Damaged { get; set; }
    /// <summary>The hyperdrive is active.</summary>
    public bool HyperdriveActive { get; set; }
    /// <summary>The unit is moving by autorouting.</summary>
    public bool Autorouting { get; set; }
    /// <summary>The object is locked by a pending operation (see the lock counter).</summary>
    public bool Locked { get; set; }
    /// <summary>The object waits for its delete notification.</summary>
    public bool ReadyForDelete { get; set; }
    /// <summary>The object is fully constructed.</summary>
    public bool Constructed { get; set; } = true;

    /// <summary>Clears every object flag (objects before their creation, unplaced characters).</summary>
    public void ClearFlags() =>
        (Usable, Created, Completed, Destroyed, Enroute, EnrouteActive, Existing, Damaged, HyperdriveActive,
            Autorouting, Locked, ReadyForDelete, Constructed) =
        (false, false, false, false, false, false, false, false, false, false, false, false, false);

    /// <summary>
    /// The setup flags: Created, Completed, Constructed, Existing and Usable, every other flag clear.
    /// </summary>
    public void SetSetupFlags()
    {
        ClearFlags();
        (Created, Completed, Constructed, Existing, Usable) = (true, true, true, true, true);
    }
    /// <summary>DestroyedReason: Scrapped or ProductionCancelled. Set through <see cref="Objects.Destroy"/>.</summary>
    public DestroyedReason DestroyedReason { get; set; }
    /// <summary>ObservedBy per side.</summary>
    public SideSet Observed { get; set; }
    /// <summary>
    /// The sides whose view of the object is live; null = not yet computed (then live for the owner's side).
    /// </summary>
    public SideSet? LiveSides { get; set; }
    /// <summary>Lock counter; Locked = counter != 0. Changed through <see cref="Objects.Lock"/>.</summary>
    public int LockCount { get; set; }
    /// <summary>BuilderKey: the manufacturing manager that queued this unit.</summary>
    public ManufacturingManager? BuilderKey { get; set; }
    /// <summary>DestinationLocationAtDepartureKey ("DepDest") and ETA of a travel.</summary>
    public GameObject? Destination { get; set; }
    /// <summary>Arrival day of the travel.</summary>
    public int Eta { get; set; }
    /// <summary>
    /// Troop flag "DestroyedRunningBlockade": set by a failed withdraw draw; its hook gives DestroyedReason
    /// RanBlockade.
    /// </summary>
    public bool DestroyedRunningBlockade { get; set; }
    /// <summary>
    /// Systems: TroopRegWithdrawPercent; troops: their copy, drawn on departure. Initial 100
    /// (Inferred: every traced departure drew chance(100); step 23 computes 100 without a blockade).
    /// </summary>
    public int WithdrawPercent { get; set; } = 100;
    /// <summary>Unit flag DetectorIsDecoyed: set by a successful decoy check of a mission encounter.</summary>
    public bool DetectorIsDecoyed { get; set; }
    /// <summary>Capital ships: HullDamage; fighters: SquadSizeDamage.</summary>
    public int HullDamage { get; set; }
    /// <summary>Fighter squadron losses.</summary>
    public int SquadSizeDamage { get; set; }
    /// <summary>
    /// Unit flags RepairActive (Damaged and Usable, timer Repair, Active) and FastRepair (timer Base).
    /// </summary>
    public bool RepairActive { get; set; }
    /// <summary>Fast repair is active (timer Base).</summary>
    public bool FastRepair { get; set; }
    /// <summary>Capital ship critical-hit counters (<see cref="CriticalHitCounts"/>).</summary>
    public CriticalHitCounts CriticalHits { get; set; }
    /// <summary>Critical-hit counter k in the order of <see cref="CriticalHitCounts"/>.</summary>
    public int Critical(int k) => CriticalHits[k];
    /// <summary>Sets critical-hit counter k.</summary>
    public void SetCritical(int k, int value) => CriticalHits = CriticalHits.With(k, value);
    /// <summary>Capital ship combat block: ion and turbolaser accumulators, shields absorbed.</summary>
    public int IonAccumulator { get; set; }
    /// <summary>Turbolaser damage accumulated.</summary>
    public int LaserAccumulator { get; set; }
    /// <summary>Damage the shields absorbed.</summary>
    public int ShieldsAbsorbed { get; set; }
    /// <summary>
    /// Acknowledged instances: the real object, and the side views (<see cref="Objects.Acknowledge"/>).
    /// </summary>
    public bool AckedReal { get; set; }
    /// <summary>The side views that acknowledged the object.</summary>
    public SideSet AckedViews { get; set; }
    /// <summary>
    /// Deleted by its delete notification run: out of every game list, its container and the views; readers still
    /// holding the object see it as the original sees a missing key. A save holds ReadyForDelete only for deleted
    /// objects (the delete notification runs in the same tick), so a load derives it.
    /// </summary>
    public bool Deleted { get; internal set; }
    /// <summary>The object holding this one, or null.</summary>
    public GameObject? Container { get; private set; }
    readonly List<GameObject> _contents = [];
    /// <summary>Contents in key order: ascending family, then ascending id.</summary>
    public IReadOnlyList<GameObject> Contents => _contents;

    /// <summary>
    /// Container key: familyClass, then id. familyClass is taken as the SD record family; the original's class
    /// constants (family 144 and 146 systems, 8 fleets, family 20 capital ships, families 48-53 majors, 56 minors)
    /// equal it in shipped data (Inferred for classes it does not list, e.g. the one capital ship of family 24).
    /// </summary>
    public ulong Key => (ulong)Family.Of(Type) * 4294967296 + Id;

    /// <summary>Moves the item into this container at its key position.</summary>
    public T Add<T>(T item) where T : GameObject
    {
        item.Container?._contents.Remove(item);
        item.Container = this;
        // Equal keys go right.
        int i = _contents.FindLastIndex(o => o.Key <= item.Key);
        _contents.Insert(i + 1, item);
        return item;
    }

    /// <summary>Takes the object out of its container (destroyed objects leave play).</summary>
    public void Remove()
    {
        Container?._contents.Remove(this);
        Container = null;
    }

    /// <summary>
    /// Location: the system of the parent chain; a system returns itself, a manager its system; null outside systems.
    /// </summary>
    public virtual StarSystem? System => this as StarSystem ?? Container?.System;

    /// <summary>Object reference as events hold it: family and object id.</summary>
    public uint Ref => SdRef.Make(Family.Of(Type), Id);

    /// <summary>Readable form for debugging: family, index, id and owner.</summary>
    public override string ToString() => $"{Family.Of(Type)}:{SdRef.IndexOf(Type)}#{Id} ({Owner})";
}

/// <summary>
/// Fleet (family 8): real fleet or placeholder. Flag names Inferred except Battle, Blockade, Bombard, Assault.
/// </summary>
public sealed class Fleet(uint type, Owner owner, uint id) : GameObject(type, owner, id)
{
    /// <summary>A real fleet (it has held a capital ship of its owner), not a placeholder.</summary>
    public bool Real { get; set; }
    /// <summary>The reserve placeholder of its side in a system.</summary>
    public bool Reserve { get; set; }
    /// <summary>The new-fleet placeholder of its side in a system.</summary>
    public bool NewFleet { get; set; }
    /// <summary>The placeholder takes part in a battle.</summary>
    public bool Battle { get; set; }
    /// <summary>The placeholder takes part in a blockade.</summary>
    public bool Blockade { get; set; }
    /// <summary>The placeholder takes part in a bombardment.</summary>
    public bool Bombard { get; set; }
    /// <summary>The placeholder takes part in an assault.</summary>
    public bool Assault { get; set; }
}

/// <summary>
/// Characters and special forces: rolled skills and mission membership. Skill order = Skills record order.
/// </summary>
public class Agent(uint type, Owner owner, uint id) : GameObject(type, owner, id)
{
    /// <summary>Base skills, see <see cref="SkillIndex"/>.</summary>
    public int[] Skills { get; } = new int[8];
    /// <summary>RoleMissionKey.</summary>
    public Mission? Mission { get; set; }
    /// <summary>Agent OnMission (= mission ref set or MovingBetweenMissions).</summary>
    public bool OnMission { get; set; }
    /// <summary>
    /// Agent MissionResignRequest: set by an evasion of a foiled mission; the member leaves at clean-up.
    /// </summary>
    public bool ResignRequest { get; set; }
    /// <summary>
    /// Agent flag: the mission record's ResignOnInjury at the join, cleared on leaving; gates the injury and evasion
    /// resignations.
    /// </summary>
    public bool ResignOnInjury { get; set; }
    /// <summary>
    /// Agent MissionRemoveRequest: set through <see cref="Prisoners.SetRemoveRequest"/> (remove request notification).
    /// </summary>
    public bool RemoveRequest { get; set; }
    /// <summary>Removed from its mission (member filter, leader, phase check).</summary>
    public bool Removed => ResignRequest || RemoveRequest;
    /// <summary>
    /// Agent Adrift: set through <see cref="Prisoners.SetAdrift"/> when the parent is destroyed (adrift notification).
    /// </summary>
    public bool Adrift { get; set; }
    /// <summary>Agent IsDecoying: set by a successful decoy check. The clearing rule is not known.</summary>
    public bool IsDecoying { get; set; }
    /// <summary>ParentAtMissionKey (Inferred name): the parent when OnMission became set, cleared with it.</summary>
    public GameObject? ParentAtMission { get; set; }
    /// <summary>LocationAtMission (Inferred name): the location copy of <see cref="ParentAtMission"/>.</summary>
    public StarSystem? LocationAtMission { get; set; }
}

/// <summary>
/// Skill indexes into <see cref="Agent.Skills"/> (record order; character role block names in brackets).
/// </summary>
public static class SkillIndex
{
    /// <summary>
    /// Skill indexes; ShipDesign, TroopTraining and FacilityDesign are the ShipyardRD, TrainingFacilRD and
    /// ConstructionYardRD role blocks.
    /// </summary>
    public const int Diplomacy = 0, Espionage = 1, ShipDesign = 2, TroopTraining = 3,
        FacilityDesign = 4, Combat = 5, Leadership = 6, Loyalty = 7;
}

/// <summary>
/// Character command kinds (<see cref="Character.CommandKind"/>): 0 none, then commander, admiral, general.
/// </summary>
public static class CommandKind
{
    /// <summary>Command kind numbers of a character.</summary>
    public const int Commander = 1;
    /// <summary>Command kind numbers of a character.</summary>
    public const int Admiral = 2;
    /// <summary>Command kind numbers of a character.</summary>
    public const int General = 3;
}

/// <summary>A character: a major, minor or special-force person with skills, Force and captivity state.</summary>
public sealed class Character(CharacterRecord definition, Owner owner) : Agent(definition.Common.Ref, owner,
    definition.Common.Index)
{
    /// <summary>The SD record of the character.</summary>
    public CharacterRecord Definition { get; } = definition;
    /// <summary>
    /// Placed = Created (object flag); characters get it at placement. Unplaced characters have no flags.
    /// </summary>
    public bool Placed => Created;
    /// <summary>
    /// ForceTraining, 0 at placement, written only by Jedi training (<see cref="Jedi.SetForceTraining"/>); Force = rank
    /// + training.
    /// </summary>
    public int ForceBonus { get; set; }
    /// <summary>
    /// Character State: captured, escaped, released, rescued, free (constructor value); changed only through
    /// <see cref="Prisoners.SetState"/>.
    /// </summary>
    public PrisonerState State { get; set; } = PrisonerState.Free;
    /// <summary>Character Captured = (State = Captured), recomputed by the state hook.</summary>
    public bool Captured { get; set; }
    /// <summary>CanEscape (= Captured, drives timer Escape), EscapeRequest.</summary>
    public bool CanEscape { get; set; }
    /// <summary>The character asked to escape.</summary>
    public bool EscapeRequest { get; set; }
    /// <summary>CanHeal, Healing (drives timer Heal), FastHeal (Force >= G FastHealForce).</summary>
    public bool CanHeal { get; set; }
    /// <summary>The character is healing.</summary>
    public bool Healing { get; set; }
    /// <summary>The character heals fast because of a high Force.</summary>
    public bool FastHeal { get; set; }
    /// <summary>Captor: the capturing object, or none.</summary>
    public GameObject? Captor { get; set; }
    /// <summary>
    /// Injury: lowers EnhancedCombat; healed by timer Heal. Changes after setup go through
    /// <see cref="Prisoners.SetInjury"/>.
    /// </summary>
    public int Injury { get; set; }
    /// <summary>Force = ForceExperience (rank) + ForceTraining (bonus).</summary>
    public int Force => ForceRank + ForceBonus;
    /// <summary>
    /// ForceAware (rolled at the stat roll; later through discovery, <see cref="Jedi.SetForceAware"/>).
    /// </summary>
    public bool KnownJedi { get; set; }
    /// <summary>ForcePotential (a chance roll at the stat roll).</summary>
    public bool JediPotential { get; set; }
    /// <summary>ForceRank: rolled at placement; changes after setup through <see cref="Jedi.SetForceRank"/>.</summary>
    public int ForceRank { get; set; }
    // Story flags, class-specific (Han's BountyAttack pulses within the Bounty attempt and is never stored).
    /// <summary>Luke / Leia KnowsHeritage.</summary>
    public bool KnowsHeritage { get; set; }
    /// <summary>Luke FinalBattleReady.</summary>
    public bool FinalBattleReady { get; set; }
    /// <summary>Luke DagobahCompleted.</summary>
    public bool DagobahCompleted { get; set; }
    /// <summary>Han CapturedByBountyHunters: stored in the same flag as Luke's FinalBattleReady.</summary>
    public bool CapturedByBountyHunters { get => FinalBattleReady; set => FinalBattleReady = value; }
    /// <summary>EncounterKey and the encounter serial: a pending Force duel.</summary>
    public Character? EncounterKey { get; set; }
    /// <summary>Serial of the pending Force duel.</summary>
    public uint EncounterSerial { get; set; }
    /// <summary>ForceUserDiscoveredKey on the discoverer: the Force user it discovered last.</summary>
    public Character? DiscoveredForceUser { get; set; }
    /// <summary>Character flag that drives timer ForceDiscovery Active.</summary>
    public bool ForceActive { get; set; }
    /// <summary>
    /// MissionHyperdriveModifier, the character's speed; null = the initial G HyperdriveModifier. Set on mission phase
    /// 2 (Han rule).
    /// </summary>
    public int? MissionHyperdriveModifier { get; set; }
    /// <summary>
    /// CommandKind, set by the ClearCommand to MakeGeneral commands (kind = type minus the ClearCommand value); 0
    /// initially (Inferred).
    /// </summary>
    public int CommandKind { get; set; }
}

/// <summary>Processing facility state.</summary>
public enum FacilityState { None, Waiting, Processing, Done, Idle }

/// <summary>
/// Processing facility (families 40-47): shipyard, training facility, construction yard, Mine, Refinery.
/// </summary>
public sealed class Facility(uint type, Owner owner, uint id, int processingRate) : GameObject(type, owner, id)
{
    /// <summary>ProcessingRate.</summary>
    public int ProcessingRate { get; } = processingRate;
    /// <summary>True for a mine or a refinery.</summary>
    public bool IsMineOrRefinery => Family.Of(Type) is Families.Mine or Families.Refinery;
    /// <summary>Allocation pair: capacity 50 once active, allocated maintenance points (Mine/Refinery).</summary>
    public int Capacity { get; set; }
    /// <summary>Maintenance points allocated to the facility.</summary>
    public int Allocated { get; set; }
    /// <summary>Production modifier percent, initial 100.</summary>
    public int Modifier { get; set; } = 100;
    /// <summary>Cycle length in days.</summary>
    public int CycleLength { get; set; }
    /// <summary>Production state of the facility.</summary>
    public FacilityState State { get; set; } = FacilityState.Idle;
    /// <summary>Facility flags, changed through the <see cref="Economy"/> setters.</summary>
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
    /// <summary>Raw and refined material stock.</summary>
    public int RawStock { get; set; }
    /// <summary>Refined material stock.</summary>
    public int RefinedStock { get; set; }
    /// <summary>Refineries waiting for raw, manufacturing facilities waiting for refined, FIFO.</summary>
    public List<WaitEntry> RefineryWaitList { get; } = [];
    /// <summary>Manufacturing facilities waiting for refined material.</summary>
    public List<WaitEntry> ManufacturingWaitList { get; } = [];
    /// <summary>Side number from the side's own SdRef (index 15 gives 1, 16 gives 2).</summary>
    public Owner Owner => SdRef.IndexOf(Ref) == 15 ? Owner.Alliance : Owner.Empire;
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
public enum ManufacturingKind { Ship, Construction, Training }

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
    /// <summary>The system's owner; 3 once destroyed.</summary>
    public override Owner Owner { get => Destroyed ? Owner.Neutral : System.Owner; set { } }
    /// <summary>Queue: queued units in key order; the head's type is ProductKey.</summary>
    public List<GameObject> Orders { get; } = [];
    /// <summary>CompletedPointCount, OverflowPointCount.</summary>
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
    public bool IsCore => Definition.Group == 1;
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
    /// <summary>Creation position in step 12 (lists A-E, rim, Coruscant, Yavin, HQ).</summary>
    public int InitIndex { get; init; }
    /// <summary>The system is disloyal.</summary>
    public bool Disloyal { get; set; }
    /// <summary>The system is populated.</summary>
    public bool Populated { get; set; }
    /// <summary>Alliance share of popular support, 0-100; the Empire share is 100 - Support.</summary>
    public int Support { get; set; }
    /// <summary>Energy of the system.</summary>
    public int Energy { get; set; }
    /// <summary>Raw materials of the system.</summary>
    public int RawMaterials { get; set; }
    /// <summary>System used energy / raw material, recomputed only by the facilities / Mines checks.</summary>
    public int UsedEnergy { get; set; }
    /// <summary>Raw material in use.</summary>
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
    /// <summary>System flags Uprising and Suppressing (set through <see cref="Systems"/>).</summary>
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
    /// <summary>Uprising totals (incite, subdue, incident support delta), 0 initially (Inferred).</summary>
    public int InciteTotal { get; set; }
    /// <summary>Total subdue points of the uprising.</summary>
    public int SubdueTotal { get; set; }
    /// <summary>Support change caused by incidents.</summary>
    public int IncidentSupportDelta { get; set; }
    /// <summary>Garrison requirement and surplus. Inferred: computed by the setup's final init (step 23).</summary>
    public int GarrisonRequirement { get; set; }
    /// <summary>Troops above the garrison requirement.</summary>
    public int GarrisonSurplus { get; set; }
    /// <summary>System flags BattlePending, Blockade, Battle.</summary>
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
    public int SupportFor(Owner side) => side == Owner.Alliance ? Support : 100 - Support;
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
    /// <summary>Staging container Refs.Staging: destroyed objects end here by their final move notification.</summary>
    public GameObject Staging { get; } = new(Refs.Staging, Owner.Neutral, 3);
    /// <summary>
    /// Manager 248 (fixed id 6): the container missions are created in; Created, Completed, Existing and Usable from
    /// setup step 9.
    /// </summary>
    public GameObject MissionManager { get; } = new(Refs.MissionManager, Owner.Neutral, 6);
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
                Story.Dagobah or Story.Hermitage => Owner.Neutral,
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

    uint _nextId = 1154;
    /// <summary>
    /// Auto id for objects not keyed by SD Index: one global counter in creation order, starting at 1154 after the
    /// step-9 abodes (Index up to 1153).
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
