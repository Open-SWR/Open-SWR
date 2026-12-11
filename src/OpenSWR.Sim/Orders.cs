namespace OpenSWR.Sim;

/// <summary>
/// A player or computer order (command object). Targets are (object, selection mode) pairs in list order. ArgRef is the
/// destination or location (null = none). Fields are the class fields as u32 (ProduceFacility to ProduceTroop: product
/// type SdRef, count; CreateMission / CreateMoveMission: A, B, mission type SdRef).
/// </summary>
public sealed class Command(CommandType type, Owner side)
{
    /// <summary>Kind of the command.</summary>
    public CommandType Type { get; } = type;
    /// <summary>Side that gives the command.</summary>
    public Owner Side { get; } = side;
    /// <summary>Target objects with their selection modes, in list order.</summary>
    public List<(GameObject Target, GroupMode Mode)> Targets { get; init; } = [];
    /// <summary>Destination or location argument (null = none).</summary>
    public GameObject? ArgRef { get; init; }
    /// <summary>Integer argument of the command.</summary>
    public uint ArgInt { get; init; }
    /// <summary>Class fields as numbers: product type and count, or mission type.</summary>
    public uint[] Fields { get; init; } = [];
    /// <summary>CreateMission / CreateMoveMission: the second list, the mission's decoys.</summary>
    public List<GameObject> Decoys { get; init; } = [];
    /// <summary>Serial, set on successful execution.</summary>
    public uint Serial { get; set; }
    /// <summary>
    /// Controller sequence: outbox and pending-list order; 0 = unnumbered (tests, replays, immediate UI orders).
    /// </summary>
    public uint Sequence { get; set; }
    /// <summary>
    /// Rename / SetProductName: the name string (the command's string object); null = unnamed. No sim effect.
    /// </summary>
    public string? Text { get; init; }
}

/// <summary>
/// Command (order) types, in the original's type order. Their install numbers (the object menu's row ids) are in
/// <see cref="CommandIds"/>.
/// </summary>
public enum CommandType
{
    /// <summary>Controller tick token: records the side's finished tick; no sim state, no serial.</summary>
    TickToken,
    /// <summary>Menu row only: open the encyclopedia.</summary>
    Encyclopedia,
    /// <summary>Menu row only: open the status window.</summary>
    Status,
    /// <summary>Scrap objects.</summary>
    Scrap,
    /// <summary>Move objects.</summary>
    Move,
    /// <summary>Move variant. Meaning in the original is unknown.</summary>
    MoveVariant,
    /// <summary>Rename an object.</summary>
    Rename,
    /// <summary>Move one object to the destination (a sub-command of Move).</summary>
    MoveObject,
    /// <summary>Acknowledge that an object was destroyed.</summary>
    AcknowledgeDestroyed,
    /// <summary>Produce a facility.</summary>
    ProduceFacility,
    /// <summary>Produce a ship.</summary>
    ProduceShip,
    /// <summary>Produce a troop.</summary>
    ProduceTroop,
    /// <summary>Cancel a production order.</summary>
    CancelProduction,
    /// <summary>Set the production target system of a manager.</summary>
    SetProductionTarget,
    /// <summary>Set the name of a product.</summary>
    SetProductName,
    /// <summary>Set the manager's Reserved value; no sim reader.</summary>
    SetReserved,
    /// <summary>Bombard (first of four types that differ in validation only).</summary>
    Bombard,
    /// <summary>
    /// Bombard order variant; the strike setup tests it apart from Bombard. Meaning in the original is unknown.
    /// </summary>
    BombardVariant1,
    /// <summary>
    /// Bombard order variant; the strike setup treats it like BombardDestroy. Meaning in the original is unknown.
    /// </summary>
    BombardVariant2,
    /// <summary>Bombard; with a Death Star in the fleet, destroy the planet.</summary>
    BombardDestroy,
    /// <summary>Assault a system.</summary>
    Assault,
    /// <summary>Create a mission.</summary>
    CreateMission,
    /// <summary>Create a Move mission for agents (a sub-command of Move).</summary>
    CreateMoveMission,
    /// <summary>Character order (computer only). Meaning in the original is unknown.</summary>
    CharacterOrder,
    /// <summary>Mission order (Inferred: abort / recall).</summary>
    MissionOrder,
    /// <summary>Clear the character's command kind (see <see cref="CommandTypes.CommandKindOf"/>).</summary>
    ClearCommand,
    /// <summary>Make a character a commander.</summary>
    MakeCommander,
    /// <summary>Make a character an admiral.</summary>
    MakeAdmiral,
    /// <summary>Make a character a general.</summary>
    MakeGeneral,
    /// <summary>Character manager order. Meaning in the original is unknown.</summary>
    CharacterManagerOrder,
    /// <summary>Move ships out of a fleet into a new fleet (Create Fleet).</summary>
    CreateFleet,
    /// <summary>Game speed; not a command-base class, takes no serial.</summary>
    GameSpeed,
    /// <summary>Placement check type for an object whose parent was destroyed; not a command.</summary>
    DestroyedParentPlacement,
}

/// <summary>Groups of command types and the command kind each character command sets.</summary>
public static class CommandTypes
{
    /// <summary>True for the four bombard types (Bombard, its two variants and BombardDestroy).</summary>
    public static bool IsBombard(this CommandType type) => type is CommandType.Bombard or CommandType.BombardVariant1
        or CommandType.BombardVariant2 or CommandType.BombardDestroy;

    /// <summary>True for the fleet strikes on their system: Assault and the bombard types.</summary>
    public static bool IsCombat(this CommandType type) => type == CommandType.Assault || type.IsBombard();

    /// <summary>True for the three produce types (ProduceFacility, ProduceShip, ProduceTroop).</summary>
    public static bool IsProduce(this CommandType type) => type is CommandType.ProduceFacility
        or CommandType.ProduceShip or CommandType.ProduceTroop;

    /// <summary>
    /// True for the orders a manufacturing manager takes: the produce types, CancelProduction, SetProductionTarget and
    /// SetReserved.
    /// </summary>
    public static bool IsManagerOrder(this CommandType type) => type.IsProduce()
        || type is CommandType.CancelProduction or CommandType.SetProductionTarget or CommandType.SetReserved;

    /// <summary>
    /// The command kind (<see cref="CommandKind"/>) a character command sets: ClearCommand none, MakeCommander
    /// commander (fighters), MakeAdmiral admiral, MakeGeneral general; null for every other type.
    /// </summary>
    public static int? CommandKindOf(this CommandType type) => type switch
    {
        CommandType.ClearCommand => CommandKind.None,
        CommandType.MakeCommander => CommandKind.Commander,
        CommandType.MakeAdmiral => CommandKind.Admiral,
        CommandType.MakeGeneral => CommandKind.General,
        _ => null,
    };
}

/// <summary>Result record {category, code}; the success result is <see cref="Refusal.Accepted"/>.</summary>
public readonly record struct OrderResult(int Category, int Code)
{
    /// <summary>The accepted result.</summary>
    public static readonly OrderResult Ok = Refusal.Accepted;
    /// <summary>True when the result is the accepted one.</summary>
    public bool Success => this == Ok;
}

/// <summary>
/// Order results of validation, by name. Install table: the category is an object family (DAT family value, the
/// Families constants) and the code is the refusal code of the original's result record. Values are kept as the
/// original gives them.
/// </summary>
public static class Refusal
{
    /// <summary>The command is accepted (the success result).</summary>
    public static readonly OrderResult Accepted = new(1, -1);
    /// <summary>The target class does not accept the command.</summary>
    public static readonly OrderResult WrongClass = new(1, 1);
    /// <summary>The target is not completed yet.</summary>
    public static readonly OrderResult NotCompleted = new(1, 16);
    /// <summary>The target is en route.</summary>
    public static readonly OrderResult Enroute = new(1, 17);
    /// <summary>A target or the destination is missing or destroyed.</summary>
    public static readonly OrderResult Missing = new(1, 18);
    /// <summary>The target belongs to another side.</summary>
    public static readonly OrderResult NotOwner = new(1, 20);
    /// <summary>Rename with more than one target.</summary>
    public static readonly OrderResult SeveralTargets = new(1, 21);
    /// <summary>The target has no location.</summary>
    public static readonly OrderResult NoLocation = new(1, 22);
    /// <summary>The target class cannot be renamed.</summary>
    public static readonly OrderResult CannotRename = new(1, 23);
    /// <summary>The target cannot travel.</summary>
    public static readonly OrderResult CannotTravel = new(1, 24);
    /// <summary>The unit has no placement category.</summary>
    public static readonly OrderResult NotPlaceable = new(1, 25);
    /// <summary>The target has not been created yet.</summary>
    public static readonly OrderResult NotCreated = new(1, 26);
    /// <summary>The destination is not completed yet.</summary>
    public static readonly OrderResult DestinationNotCompleted = new(1, 32);
    /// <summary>The destination is en route.</summary>
    public static readonly OrderResult DestinationEnroute = new(1, 33);
    /// <summary>The destination is missing or destroyed.</summary>
    public static readonly OrderResult NoDestination = new(1, 34);
    /// <summary>The destination belongs to another side.</summary>
    public static readonly OrderResult DestinationOtherOwner = new(1, 36);
    /// <summary>The target is not inside a system.</summary>
    public static readonly OrderResult NotInSystem = new(1, 37);
    /// <summary>The destination is not a kind this order can go to.</summary>
    public static readonly OrderResult WrongDestinationKind = new(1, 39);
    /// <summary>The destination refuses the move.</summary>
    public static readonly OrderResult DestinationRefused = new(1, 40);
    /// <summary>The destination is closed to the move.</summary>
    public static readonly OrderResult DestinationClosed = new(1, 41);
    /// <summary>The selection holds no ships.</summary>
    public static readonly OrderResult NoShips = new(8, 1);
    /// <summary>No troops are available for the assault.</summary>
    public static readonly OrderResult NoTroops = new(8, 5);
    /// <summary>The ships have no bombardment strength.</summary>
    public static readonly OrderResult NoBombardStrength = new(8, 6);
    /// <summary>The selection cannot blockade.</summary>
    public static readonly OrderResult NoBlockade = new(8, 7);
    /// <summary>No Death Star is available.</summary>
    public static readonly OrderResult NoDeathStar = new(8, 8);
    /// <summary>The target has no room for the fighters.</summary>
    public static readonly OrderResult NoFighterRoom = new(20, 1);
    /// <summary>The target has no room for the troops.</summary>
    public static readonly OrderResult NoTroopRoom = new(20, 2);
    /// <summary>The character is already on a mission.</summary>
    public static readonly OrderResult OnMission = new(48, 1);
    /// <summary>The character is captured.</summary>
    public static readonly OrderResult Captured = new(48, 2);
    /// <summary>The character is injured.</summary>
    public static readonly OrderResult Injured = new(48, 3);
    /// <summary>The mission does not take this kind of agent.</summary>
    public static readonly OrderResult AgentNotAllowed = new(64, 1);
    /// <summary>The agents are not at one location.</summary>
    public static readonly OrderResult NotTogether = new(64, 3);
    /// <summary>A team member lacks the skill the mission needs.</summary>
    public static readonly OrderResult NoSkill = new(64, 4);
    /// <summary>A team member lacks the Force the mission needs.</summary>
    public static readonly OrderResult NoForce = new(64, 5);
    /// <summary>Only major characters can take this mission.</summary>
    public static readonly OrderResult MajorsOnly = new(64, 6);
    /// <summary>Dagobah / Vacation: the team must be Luke.</summary>
    public static readonly OrderResult NotLukeTeam = new(64, 7);
    /// <summary>The mission takes no decoys.</summary>
    public static readonly OrderResult DecoyNotAllowed = new(64, 8);
    /// <summary>A team member is captured.</summary>
    public static readonly OrderResult CapturedMember = new(64, 9);
    /// <summary>Palace: Luke, Leia or Chewbacca only.</summary>
    public static readonly OrderResult NotPalaceTeam = new(64, 10);
    /// <summary>Only bounty hunters can take this mission.</summary>
    public static readonly OrderResult BountyHuntersOnly = new(64, 11);
    /// <summary>Pickup: the team must be Vader.</summary>
    public static readonly OrderResult NotVaderTeam = new(64, 12);
    /// <summary>Another team member has at least the teacher's Force.</summary>
    public static readonly OrderResult TeacherNotStrongest = new(64, 13);
    /// <summary>The mission target is unexplored.</summary>
    public static readonly OrderResult TargetUnexplored = new(64, 17);
    /// <summary>The mission target is destroyed.</summary>
    public static readonly OrderResult TargetDestroyed = new(64, 18);
    /// <summary>The mission target is en route.</summary>
    public static readonly OrderResult TargetEnroute = new(64, 19);
    /// <summary>The target is not Jabba's Palace.</summary>
    public static readonly OrderResult NotJabbasPalace = new(64, 21);
    /// <summary>The target system is not populated.</summary>
    public static readonly OrderResult TargetNotPopulated = new(64, 22);
    /// <summary>The target has no location.</summary>
    public static readonly OrderResult NoTargetLocation = new(64, 32);
    /// <summary>The location of the target is destroyed.</summary>
    public static readonly OrderResult TargetLocationDestroyed = new(64, 33);
    /// <summary>The mission objective is en route.</summary>
    public static readonly OrderResult ObjectiveEnroute = new(64, 34);
    /// <summary>The objective's owner is not allowed for this mission.</summary>
    public static readonly OrderResult ObjectiveOwnerRefused = new(64, 35);
    /// <summary>The objective is not a system.</summary>
    public static readonly OrderResult ObjectiveNotSystem = new(64, 36);
    /// <summary>Sabotage cannot target a character.</summary>
    public static readonly OrderResult SabotageCharacter = new(64, 37);
    /// <summary>The objective is not a character.</summary>
    public static readonly OrderResult ObjectiveNotCharacter = new(64, 38);
    /// <summary>The objective is not a unit.</summary>
    public static readonly OrderResult ObjectiveNotUnit = new(64, 39);
    /// <summary>Plain sabotage cannot target a Death Star.</summary>
    public static readonly OrderResult SabotageDeathStar = new(64, 40);
    /// <summary>The objective of a Death Star sabotage is not a Death Star.</summary>
    public static readonly OrderResult NotDeathStar = new(64, 41);
    /// <summary>The target is a captured character and the mission does not take captured characters.</summary>
    public static readonly OrderResult CapturedCharacterRefused = new(64, 42);
    /// <summary>The target is a free character and the mission does not take free characters.</summary>
    public static readonly OrderResult FreeCharacterRefused = new(64, 43);
    /// <summary>The system has no research facility.</summary>
    public static readonly OrderResult NoResearchFacility = new(64, 44);
    /// <summary>The target is not an abode.</summary>
    public static readonly OrderResult NotAbode = new(64, 45);
    /// <summary>The vacation target is not the hermitage.</summary>
    public static readonly OrderResult NotHermitage = new(64, 46);
    /// <summary>The target is not Dagobah.</summary>
    public static readonly OrderResult NotDagobah = new(64, 47);
    /// <summary>The palace mission target is not Han.</summary>
    public static readonly OrderResult NotHan = new(64, 48);
    /// <summary>The pickup target is not Jabba's Palace.</summary>
    public static readonly OrderResult PickupNotAtPalace = new(64, 49);
    /// <summary>The research lines of the side are exhausted.</summary>
    public static readonly OrderResult ResearchExhausted = new(64, 50);
    /// <summary>The system already gives the full support to the side.</summary>
    public static readonly OrderResult FullSupport = new(64, 51);
    /// <summary>The objective is not completed yet.</summary>
    public static readonly OrderResult ObjectiveNotCompleted = new(64, 52);
    /// <summary>The recruitment is done.</summary>
    public static readonly OrderResult RecruitmentDone = new(64, 53);
    /// <summary>Mission order before the mission reached its target phase.</summary>
    public static readonly OrderResult MissionNotStarted = new(64, 64);
    /// <summary>The mission is not at its target.</summary>
    public static readonly OrderResult MissionNotAtTarget = new(64, 65);
    /// <summary>The team has no teacher.</summary>
    public static readonly OrderResult NoTeacher = new(64, 144);
    /// <summary>No free agent is available.</summary>
    public static readonly OrderResult NoFreeAgent = new(64, 145);
    /// <summary>No mission type fits the team.</summary>
    public static readonly OrderResult NoMissionType = new(64, 146);
    /// <summary>The team has fewer than two members.</summary>
    public static readonly OrderResult TeamTooSmall = new(64, 148);
    /// <summary>The system has not enough energy.</summary>
    public static readonly OrderResult NoEnergy = new(144, 1);
    /// <summary>The system has not enough raw material.</summary>
    public static readonly OrderResult NoRawMaterials = new(144, 2);
    /// <summary>The Death Star limit is reached.</summary>
    public static readonly OrderResult DeathStarLimit = new(144, 3);
    /// <summary>The system is blockaded.</summary>
    public static readonly OrderResult Blockaded = new(144, 4);
    /// <summary>Planetary shields block the bombardment.</summary>
    public static readonly OrderResult ShieldsBlockBombard = new(144, 5);
    /// <summary>The system is not blockaded.</summary>
    public static readonly OrderResult SystemNotBlockaded = new(144, 6);
    /// <summary>The manager has an empty queue.</summary>
    public static readonly OrderResult EmptyQueue = new(160, 1);
    /// <summary>Every producer is suspended.</summary>
    public static readonly OrderResult AllSuspended = new(160, 3);
    /// <summary>
    /// Manager refusal code 2; meaning in the original is unknown (Inferred). No sim path returns it yet; the advisor
    /// answers it with its UnknownManager line.
    /// </summary>
    public static readonly OrderResult UnknownManager = new(160, 2);
    /// <summary>
    /// What the MoveObject wrapper rewrites NotInSystem and WrongDestinationKind to (Inferred); the advisor stays
    /// silent on it. The rewrite is not modelled yet.
    /// </summary>
    public static readonly OrderResult RewrittenDestination = new(1, 38);
    /// <summary>The side has no free maintenance capacity.</summary>
    public static readonly OrderResult NoMaintenance = new(243, 1);
}

/// <summary>
/// Selection (group) mode of a target node, one value per mode, never combined: Object (the object itself, AI), Picture
/// (a system's picture: the object itself), or one group of a system: Facilities (facilities / managers), Ground
/// (troops, fighters, characters on the planet), Fleets, Missions. The original encodes these as bit-like values; the
/// picture mode shares the object's group (Inferred).
/// </summary>
public enum GroupMode
{
    /// <summary>The object itself (the AI).</summary>
    Object,
    /// <summary>A system's picture (the object itself).</summary>
    Picture,
    /// <summary>Facilities and managers of a system.</summary>
    Facilities,
    /// <summary>Troops, fighters and characters on the planet.</summary>
    Ground,
    /// <summary>Fleets of a system.</summary>
    Fleets,
    /// <summary>Missions of a system.</summary>
    Missions
}

/// <summary>Helpers on selection modes.</summary>
public static class GroupModes
{
    /// <summary>The group a mode selects: the picture selects the object itself.</summary>
    public static GroupMode Group(GroupMode mode) => mode == GroupMode.Picture ? GroupMode.Object : mode;
}

/// <summary>
/// Command execution: the sim's only input after setup. Commands wait in the clock's pending list and run only when the
/// priority, timed and FIFO queues are empty; a successful command takes a serial and posts one order event per target
/// to the FIFO queue.
/// </summary>
public static partial class Orders
{
    /// <summary>
    /// Appends a command to the pending list; <paramref name="done"/> receives the result when it runs.
    /// </summary>
    public static void Submit(GameState game, Command command, Action<OrderResult>? done = null) =>
        game.Clock.Submit(command, done);

    /// <summary>
    /// Execute (composites included): build events, validate, then serial and FIFO posts. GameSpeed (speed message) is
    /// not a command-base class: it sets the side's ticks per day (ignored when 0) and takes no serial.
    /// </summary>
    public static OrderResult Execute(GameState game, Command c)
    {
        switch (c.Type)
        {
            // Tick token: records the side's finished tick, no sim state, no serial.
            case CommandType.TickToken:
                return OrderResult.Ok;
            case CommandType.GameSpeed:
                if (c.ArgInt != 0)
                {
                    game.Sides[c.Side].Speed = (int)c.ArgInt;
                }

                return OrderResult.Ok;
            case CommandType.Move or CommandType.MoveVariant:
                return Move(game, c);
        }
        (List<Action<GameState>> events, OrderResult result) = BuildEvents(game, c);
        if (!result.Success)
        {
            return result;
        }

        c.Serial = game.Clock.NextSerial();
        foreach (Action<GameState> e in events)
        {
            game.Clock.PostFifo(new ActionEvent(0, e));
        }

        return OrderResult.Ok;
    }

    /// <summary>
    /// Move composite: the resolved targets form a list by ascending SdRef. Repeat: the Completed characters and
    /// special forces (48-63) are candidates; the first one's location is the group location; every candidate there
    /// forms one CreateMoveMission (mission type family 65 index 1, A = B = 0), executed at once; until no candidate is
    /// left. Then all remaining targets form one MoveObject (none left: no sub-command, Inferred). All with the
    /// composite's ArgRef; the composite takes no serial of its own.
    /// </summary>
    static OrderResult Move(GameState game, Command c)
    {
        (List<Command> subs, OrderResult result) = Expand(c);
        if (!result.Success)
        {
            return result;
        }

        foreach (Command sub in subs)
        {
            if (Execute(game, sub) is { Success: false } r)
            {
                return r;
            }
        }

        return OrderResult.Ok;
    }

    /// <summary>
    /// The move composite's sub-commands, built once: the CreateMoveMission groups, then the MoveObject of the rest.
    /// </summary>
    internal static (List<Command> Subs, OrderResult Result) Expand(Command c)
    {
        (List<GameObject> resolved, OrderResult result) = Resolve(c);
        if (!result.Success)
        {
            return ([], result);
        }

        var subs = new List<Command>();
        var targets = resolved.OrderBy(t => t.Ref).ToList();
        while (targets.FirstOrDefault(IsCandidate) is { } first)
        {
            var group = targets.Where(t => IsCandidate(t) && t.System == first.System).ToList();
            targets.RemoveAll(group.Contains);
            subs.Add(new Command(CommandType.CreateMoveMission,
                c.Side)
            {
                Targets = [.. group.Select(t => (t, GroupMode.Object))],
                ArgRef = c.ArgRef,
                Fields = [0, 0, Refs.MoveMission]
            });
        }
        if (targets.Count > 0)
        {
            subs.Add(new Command(CommandType.MoveObject,
            c.Side)
            { Targets = [.. targets.Select(t => (t, GroupMode.Object))], ArgRef = c.ArgRef });
        }

        return (subs, OrderResult.Ok);

        static bool IsCandidate(GameObject t) => Family.Of(t.Type) is >= Families.MajorCharacter
            and < Families.Mission && t.Completed;
    }

    /// <summary>
    /// Validation without execution (the controllers' pre-check before the outbox): the execute path's checks on the
    /// current state, no serial, no events. Composites: each sub-command's validation in order, the first error stands
    /// (Move / MoveVariant). Tick tokens and GameSpeed pass.
    /// </summary>
    public static OrderResult Validate(GameState game, Command c)
    {
        if (c.Type is CommandType.TickToken or CommandType.GameSpeed)
        {
            return OrderResult.Ok;
        }

        if (c.Type is not (CommandType.Move or CommandType.MoveVariant))
        {
            return BuildEvents(game, c).Result;
        }

        (List<Command> subs, OrderResult result) = Expand(c);
        if (!result.Success)
        {
            return result;
        }

        foreach (Command sub in subs)
        {
            if (BuildEvents(game, sub).Result is { Success: false } r)
            {
                return r;
            }
        }

        return OrderResult.Ok;
    }

    // Target resolution.

    /// <summary>
    /// The resolved target set (<see cref="Resolve"/>) in key order; empty when refused (the scrap confirmation body).
    /// </summary>
    public static List<GameObject> Targets(Command c) => [.. Resolve(c).Targets.OrderBy(t => t.Ref)];

    /// <summary>
    /// Target set in list order, duplicates collapsed (first occurrence keeps its place). A fleet (any mode): with a
    /// fleet ArgRef its direct Existing contents of the fleet's owner (key order; its capital ships), else itself.
    /// Object and picture modes: the object itself. A system expands the other modes by the group and the command type
    /// over its direct Existing contents (group iterators) owned by the issuing side (Inferred: no further filter; run
    /// 2 day 5 excludes the side's placeholder fleets, facts vector): facilities (Scrap) or its managers
    /// (SetProductionTarget, SetReserved); ground to troops, fighters, then further groups (Scrap: special forces,
    /// Inferred) / troops, fighters, characters (Move, MoveVariant) / characters (CreateMission, CharacterOrder);
    /// fleets to fleets; missions to characters with a listed mission (the record's listed-mission flag clear,
    /// <see cref="ScreenViews.Listed"/>; Inferred reading); else refused (Missing).
    /// </summary>
    static (List<GameObject> Targets, OrderResult Result) Resolve(Command c)
    {
        var set = new List<GameObject>();
        foreach ((GameObject o, GroupMode mode) in c.Targets)
        {
            // Missing key.
            if (o.Deleted)
            {
                return ([], Refusal.Missing);
            }

            IEnumerable<GameObject> add;
            if (o is Fleet fleet)
            {
                add = c.ArgRef is Fleet ? fleet.Contents.Where(x => x.Existing && x.Owner == fleet.Owner) : [o];
            }
            else if (GroupModes.Group(mode) == GroupMode.Object)
            {
                add = [o];
            }
            else if (o is StarSystem s)
            {
                // Mode-3 iterators: Existing (placeholder fleets are not).
                var own = s.Contents.Where(x => x.Owner == c.Side && x.Existing).ToList();
                IEnumerable<GameObject> Of(uint lo, uint hi) => own.Where(x => Family.Of(x.Type) >= lo
                    && Family.Of(x.Type) < hi);
                IEnumerable<GameObject>? expanded = (GroupModes.Group(mode), c.Type) switch
                {
                    (GroupMode.Facilities, CommandType.Scrap) => Of(Families.Headquarters, Families.MajorCharacter),
                    (GroupMode.Facilities, CommandType.SetProductionTarget or CommandType.SetReserved) => s.Managers,
                    (GroupMode.Ground, CommandType.Scrap) => Of(Families.Troop, Families.CapitalShip)
                    .Concat(Of(Families.Fighter, Families.Headquarters))
                    .Concat(Of(Families.SpecialForce, Families.Mission)),
                    (GroupMode.Ground, CommandType.Move
                    or CommandType.MoveVariant) => Of(Families.Troop, Families.CapitalShip)
                    .Concat(Of(Families.Fighter, Families.Headquarters))
                    .Concat(Of(Families.MajorCharacter, Families.SpecialForce)),
                    (GroupMode.Ground, CommandType.CreateMission
                    or CommandType.CharacterOrder) => Of(Families.MajorCharacter, Families.SpecialForce),
                    (GroupMode.Fleets, _) => Of(Families.Fleet, Families.Troop),
                    (GroupMode.Missions, _) => Of(Families.MajorCharacter, Families.SpecialForce)
                    .Where(x => x is Character { Mission: { } m } && ScreenViews.Listed(m)),
                    _ => null,
                };
                if (expanded is null)
                {
                    return ([], Refusal.Missing);
                }

                add = expanded;
            }
            else
            {
                return ([], Refusal.Missing);
            }

            foreach (GameObject x in add)
            {
                if (!set.Contains(x))
                {
                    set.Add(x);
                }
            }
        }
        return (set, OrderResult.Ok);
    }

    /// <summary>
    /// Generic object order check: owner not in {1, 2} or != issuing side (NotOwner); not Completed unless the type is
    /// Rename, MoveObject, SetProductName or CreateMoveMission (NotCompleted); Destroyed (Missing); Enroute (Enroute).
    /// The class-accepts-the-type test (WrongClass) is not modelled.
    /// </summary>
    static OrderResult Check(Command c, GameObject o)
    {
        if (o.Owner is not (Owner.Alliance or Owner.Empire) || o.Owner != c.Side)
        {
            return Refusal.NotOwner;
        }

        bool allowsUncompleted = c.Type is CommandType.Rename or CommandType.MoveObject or CommandType.SetProductName
            or CommandType.CreateMoveMission;
        if (!o.Completed && !allowsUncompleted)
        {
            return Refusal.NotCompleted;
        }

        if (o.Destroyed)
        {
            return Refusal.Missing;
        }

        return o.Enroute ? Refusal.Enroute : OrderResult.Ok;
    }

    static readonly OrderResult Fail = Refusal.WrongClass;
}
