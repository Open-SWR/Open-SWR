namespace OpenSWR.Sim;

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
    /// <summary>The critical-hit counter of one slot.</summary>
    public int Critical(CriticalSlot k) => CriticalHits[k];
    /// <summary>Sets the critical-hit counter of one slot.</summary>
    public void SetCritical(CriticalSlot k, int value) => CriticalHits = CriticalHits.With(k, value);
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
    /// <summary>Command kind number of a character with no command post.</summary>
    public const int None = 0;
    /// <summary>Command kind number of a commander.</summary>
    public const int Commander = 1;
    /// <summary>Command kind number of an admiral.</summary>
    public const int Admiral = 2;
    /// <summary>Command kind number of a general.</summary>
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
    /// <summary>
    /// UI only: where the character was when State last changed (its system, abode, or the fleet of its ship). The
    /// captured and escaped messages name it, as the original stores it when the change happens, before the prisoner
    /// is moved. Not saved.
    /// </summary>
    public GameObject? StatePlace { get; set; }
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
    /// CommandKind (a <see cref="Sim.CommandKind"/> value), set by the ClearCommand to MakeGeneral commands
    /// (<see cref="CommandTypes.CommandKindOf"/>); none initially (Inferred).
    /// </summary>
    public int CommandKind { get; set; }
}
