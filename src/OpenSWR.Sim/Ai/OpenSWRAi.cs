using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// openswr's own computer opponent, selectable instead of <see cref="ComputerController"/>. Not the original's
/// behaviour. It reads only what its side knows: own objects, the side's views (<see cref="Knowledge"/>, <see
/// cref="ScreenViews"/>) and the player-side queries; it acts only through outbox commands that pass <see
/// cref="Orders.Validate"/>, at most <see cref="OrderDesk.Budget"/> per day, and draws nothing. Called every tick
/// (stage 8); it decides once per day, on the day's first think, so the commands of one decision have run before the
/// next. Steps in order: setup (troop need), garrisons, defence (hold or evacuate, threatened systems,
/// counter-intelligence), production, bombardment, rim drops, attack (fleet hunt, blockades, swarm groups), carriers,
/// character missions, idle generals, the idle probe (measurement), and the closing step (guarded rest, chat lines).
/// Never takes tactical command; research and the Death Star are left alone.
/// </summary>
public sealed partial class OpenSWRController : Controller
{
    /// <summary>
    /// A controller for <paramref name="side"/>; its shared services are created here, once, and live as long as it
    /// does.
    /// </summary>
    public OpenSWRController(Owner side) : base(side)
    {
        Settings = new AiSettings();
        Desk = new OrderDesk(this);
        Queries = new AiQueries(this);
        SystemValues = new SystemValues(this);
        Predictor = new SpacePredictor(this);
        Doctrine = new DoctrineService(this);
        Board = new AttackBoard();
        Memory = new CovertMemory(this);
        Chat = new ChatLines(this);
        Sightings = new AssaultSightings(this);
        Defences = new DefenceStep(this);
        Bombards = new BombardStep(this);
        RimDrop = new RimDropStep(this);
        Hunt = new HuntStep(this);
        Blockades = new BlockadeStep(this);
        Swarm = new SwarmStep(this);
        Attacks = new AttackStep(this);
        IdleGenerals = new IdleGeneralStep(this);
        Productions = new ProductionStep(this);
        CharacterMissions = new MissionStep(this);
        After = new AfterStep(this);
        _steps =
        [
            new SetupStep(this), new GarrisonStep(this), Defences, Productions, Bombards,
            RimDrop, Attacks, new CarrierStep(this), CharacterMissions, IdleGenerals,
            new IdleProbeStep(this), After,
        ];
    }

    /// <summary>The steps of a decision, in the order they run.</summary>
    readonly IAiStep[] _steps;

    /// <summary>The run settings (features, hunt gate).</summary>
    internal AiSettings Settings { get; }

    /// <summary>The order desk: validation, refusal memory, the day's budget, the outbox.</summary>
    internal OrderDesk Desk { get; }

    /// <summary>The stateless queries over own objects and the side's views.</summary>
    internal AiQueries Queries { get; }

    /// <summary>The own system values of the current decision and the one before.</summary>
    internal SystemValues SystemValues { get; }

    /// <summary>The space battle predictor and its cache.</summary>
    internal SpacePredictor Predictor { get; }

    /// <summary>Doctrine: unit roles, role shortfall, the production plan, with their caches.</summary>
    internal DoctrineService Doctrine { get; }

    /// <summary>The attack groups.</summary>
    internal AttackBoard Board { get; }

    /// <summary>The covert memory: seen days, foils, foil marks, experience, the kind gate.</summary>
    internal CovertMemory Memory { get; }

    /// <summary>The chat lines to a human opponent and their state.</summary>
    internal ChatLines Chat { get; }

    /// <summary>The assault sightings measurement (aimatch only; no effect on play).</summary>
    internal AssaultSightings Sightings { get; }

    /// <summary>The defence step: hold or evacuate, the defence rule, the watch starts.</summary>
    internal DefenceStep Defences { get; }

    /// <summary>The bombard step and its bombardment days.</summary>
    internal BombardStep Bombards { get; }

    /// <summary>The rim drop step.</summary>
    internal RimDropStep RimDrop { get; }

    /// <summary>The fleet hunt (run by the attack) and its strikes and rallies.</summary>
    internal HuntStep Hunt { get; }

    /// <summary>The blockades (run by the attack).</summary>
    internal BlockadeStep Blockades { get; }

    /// <summary>
    /// The attack step: rule 4, its counter-attack and passed-over targets, each group's turn and the launch.
    /// </summary>
    internal AttackStep Attacks { get; }

    /// <summary>
    /// The swarm (run by the attack): idle days, enemy fleet strengths, the troop fit, the generals and the siege.
    /// </summary>
    internal SwarmStep Swarm { get; }

    /// <summary>The idle general step and the generals it made.</summary>
    internal IdleGeneralStep IdleGenerals { get; }

    /// <summary>The closing step: the guarded rest and the chat lines.</summary>
    internal AfterStep After { get; }

    /// <summary>The production step: rule 3, the fighter wings, the agent training and the late-economy flag.</summary>
    internal ProductionStep Productions { get; }

    /// <summary>
    /// The mission step: rule 5, the covert missions, the agent pool and the objective abductions, with their state.
    /// </summary>
    internal MissionStep CharacterMissions { get; }

    /// <summary>The controller kind number of the OpenSWR AI.</summary>
    public override int Kind => 4;

    /// <summary>
    /// Attack targets within this many travel days at <see cref="ReachSpeed"/> of the staging system.
    /// </summary>
    public const int ReachDays = 60;

    /// <summary>
    /// The speed every reach test measures travel days at: the slowest speed, so a test does not depend on which
    /// fleet would go (real fleets are faster).
    /// </summary>
    public const int ReachSpeed = 100;

    /// <summary>The most days a fresh view is old.</summary>
    public const int FreshDays = 30;

    /// <summary>
    /// An objective abduction goes only at this estimated success or more (benchmark variants 0.25 and 0.4:
    /// <see cref="HuntGate"/>).
    /// </summary>
    public const double MinHuntSuccess = 0.25;

    /// <summary>The lowest win chance at which a troop-free fleet fights a fighters-only defence.</summary>
    public const double FighterFightWin = 0.25;

    /// <summary>
    /// A system's display name for the chat lines (set by the strategy screen; null = "that system").
    /// </summary>
    public Func<SdCommon, string>? Names { get; set; }
    /// <summary>
    /// The chat lines (<see cref="OpenSWRTaunts.Parse"/>, supplied by the front end; null = no chat lines). Not saved.
    /// </summary>
    public OpenSWRTaunts? Taunts { get; set; }

    /// <summary>Counted commands of the current day (the order desk's count).</summary>
    public int Issued { get => Desk.Issued; private set => Desk.Issued = value; }
    /// <summary>The day of the last decision (0 = none yet).</summary>
    public int Decided { get; private set; }

    /// <summary>Remembered refusals (the order desk's count).</summary>
    public int Refusals => Desk.Refusals;

    /// <summary>
    /// The measurement recorder (null in the game: nothing is recorded; aimatch and tests attach one). Not saved; no
    /// effect on play.
    /// </summary>
    public IAiRecorder? Recorder { get; set; }

    /// <summary>The opposing side.</summary>
    internal Owner Enemy => Side == Owner.Alliance ? Owner.Empire : Owner.Alliance;

    /// <summary>
    /// The steps that act only for the Empire side (benchmarked there; the Alliance plays without them).
    /// </summary>
    internal bool IsEmpire => Side == Owner.Empire;

    /// <summary>
    /// The steps the OpenSWR AI plays with in the game: counter-intelligence for both sides, and the kept Alliance steps
    /// (they act only for the Alliance). A run that names its own list plays with that list only.
    /// </summary>
    public static readonly ImmutableHashSet<V7> DefaultFeatures =
    [
        V7.CounterIntel,
        V7.GuardedRest,
        V7.LineFleet,
        V7.AllianceBombard,
        V7.LastSweep,
        V7.LastScout,
        V7.OpenSwarm,
        V7.UsableHangar,
        V7.BombardAdmirals,
        V7.NeutralRelease,
        V7.AllianceBlockade,
        V7.AllianceHunt
    ];

    /// <summary>
    /// The experimental steps in use (default <see cref="DefaultFeatures"/>). Not saved (a run setting).
    /// </summary>
    public ImmutableHashSet<V7> Features { get => Settings.Features; set => Settings.Features = value; }

    /// <summary>The gate in use (default <see cref="MinHuntSuccess"/>). Not saved (a run setting).</summary>
    public double HuntGate { get => Settings.HuntGate; set => Settings.HuntGate = value; }

    /// <summary>The troop need of the current decision (<see cref="SetupStep.TroopNeed"/>); not saved.</summary>
    internal TroopNeeds Need { get; set; } = TroopNeeds.None;

    /// <summary>The lists of the decision in progress (null outside a decision); not saved.</summary>
    DecisionLists? _lists;

    /// <summary>
    /// The lists of the decision in progress for this game; null outside a decision, where every query computes its
    /// answer afresh (tests and battle answers run between decisions, after the game has changed).
    /// </summary>
    internal DecisionLists? ListsFor(GameState game) => _lists is { } lists && lists.Game == game ? lists : null;

    // Read-outs for aimatch and the tests.

    /// <summary>Forwards to <see cref="AttackBoard.Staging"/>.</summary>
    public StarSystem? Staging => Board.Staging;

    /// <summary>Forwards to <see cref="AttackBoard.StagingSystems"/>.</summary>
    public IEnumerable<StarSystem> StagingSystems => Board.StagingSystems;

    /// <summary>The defence targets the troops cover at the last decision (for the aimatch measurement).</summary>
    public IEnumerable<StarSystem> DefendedSystems => Need.Defend.Keys;

    /// <summary>Forwards to <see cref="AttackBoard.Target"/>.</summary>
    public StarSystem? Target => Board.Target;

    /// <summary>Forwards to <see cref="AttackBoard.Targets"/>.</summary>
    public IEnumerable<StarSystem> AttackTargets => Board.Targets();

    /// <summary>The fleets on a blockade now (aimatch and tests).</summary>
    public IReadOnlyCollection<uint> BlockadeFleetRefs => Blockades.FleetRefs;

    /// <summary>The home sector of a side (forwards to <see cref="Ai.SystemValues.HomeSector"/>).</summary>
    public static Sector? HomeSector(GameState game, Owner side) => Ai.SystemValues.HomeSector(game, side);

    /// <summary>The value of an own system (forwards to <see cref="Ai.SystemValues.SystemValue"/>).</summary>
    public static int SystemValue(
        GameState game,
        Owner side,
        StarSystem system,
        Sector? home,
        Func<StarSystem, (Owner Owner, bool Populated)> see) =>
        Ai.SystemValues.SystemValue(game, side, system, home, see);

    /// <summary>
    /// Measurement (aimatch): the side's known enemy systems in reach and how many of them have a fresh view.
    /// </summary>
    public static (int Fresh, int Total) FreshShare(GameState game, Owner side)
    {
        var controller = new OpenSWRController(side);
        List<StarSystem> reach = controller.CharacterMissions.IntelReach(game, controller.Queries.Sectors(game));
        return (reach.Count(s => controller.Queries.Fresh(game, s)), reach.Count);
    }

    // The decision.

    /// <summary>Nothing to set up at the game start.</summary>
    protected override void Start(GameState game) { }

    /// <summary>A new day: the command budget starts again.</summary>
    internal override void DayDue() => Issued = 0;

    /// <summary>
    /// One decision a day: runs the steps in their fixed order, announcing each part to the recorder.
    /// </summary>
    internal override void Think(GameState game)
    {
        if (game.Day == Decided || game.GameOver)
        {
            return;
        }

        Decided = game.Day;
        var context = new DecisionContext(game);
        _lists = new DecisionLists(game);
        try
        {
            string? part = null;
            foreach (IAiStep step in _steps)
            {
                // A part is announced once, by the first step in it.
                if (step.Part != part)
                {
                    part = step.Part;
                    Recorder?.Part(part);
                }
                if (step.ShouldRun(context))
                {
                    step.Run(context);
                }
            }
        }
        finally
        {
            _lists = null;
        }

        Recorder?.Part(null);
    }

    /// <summary>The battle answer that fights on: never withdraw.</summary>
    const double FightOn = 0.0;

    /// <summary>The battle answer that withdraws at once.</summary>
    const double WithdrawAtOnce = 10000.0;

    /// <summary>
    /// Fight (<see cref="FightOn"/>) when the own known strength is at least the enemy's, or (Empire side, before the
    /// late game) when a troop-free fleet against fighters only wins with at least <see cref="FighterFightWin"/>; else
    /// withdraw at once (<see cref="WithdrawAtOnce"/>).
    /// </summary>
    internal override double BattleFloat(GameState game, StarSystem s)
    {
        var known = new Known(game, Side);
        int own = known.Strength(s, Side);
        if (own > 0 || s.Owner == Side)
        {
            // Taking part: the result is read when the battle is done.
            Chat.Battle = (game, s);
        }
        // The fighter rule: the Empire side only, before the late game.
        bool fighterRule = IsEmpire && !Queries.LateGame(game);
        int enemy = known.Strength(s, Enemy);
        if (!fighterRule)
        {
            return own >= enemy ? FightOn : WithdrawAtOnce;
        }

        if (own >= enemy)
        {
            // The strength test first, then the fighter rule below.
            return FightOn;
        }

        List<Fleet> ownFleets = [.. s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable)];
        List<GameObject> enemyFleets = known.Fleets(s, Enemy);
        SpacePrediction prediction = Predictor.PredictSpace(game, known, s, ownFleets, enemyFleets);
        // A fleet with no troops aboard stays against fighters only (no capital ship known) from a win chance of 0.25,
        // trading ships for squadrons.
        bool fightFighters = fighterRule && prediction.Win >= FighterFightWin
            && Queries.TroopsAboard(ownFleets) == 0
            && !enemyFleets.Any(f => known.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type)));
        return fightFighters ? FightOn : WithdrawAtOnce;
    }

    /// <summary>A battle the side took part in has run (forwards to <see cref="ChatLines.BattleDone"/>).</summary>
    internal override void BattleDone() => Chat.BattleDone();

    /// <summary>
    /// Espionage and reconnaissance refresh only the side's frozen view of their system, so a success (the
    /// mission's TaskStatus message with TaskStatus 3) stamps its system as seen, and an espionage's extra system
    /// (EspionageExtraSystem message)
    /// too. Then the base acknowledgement.
    /// </summary>
    internal override void Receive(GameState game, ViewMessageType type, GameObject o, GameObject? a, GameObject? b)
    {
        if (type == ViewMessageType.TaskStatus
            && o is Mission
            {
                Kind: MissionKind.Espionage or MissionKind.Reconnaissance,
                TaskStatus: MissionTaskStatus.Succeeded,
                Objective: StarSystem system
            } mission
            && mission.Owner == Side)
        {
            Memory.Seen[system.Ref] = game.Day;
        }

        if (type is ViewMessageType.TaskStatus or ViewMessageType.CompletionStatus
            && o is Mission seen
            && seen.Owner == Side)
        {
            // The covert experience counts.
            Memory.ObserveMission(seen);
            // Measurement.
            CharacterMissions.ObserveRetry(seen);
        }

        if (type == ViewMessageType.TaskStatus
            && o is Mission { Kind: MissionKind.Recruitment, TaskStatus: MissionTaskStatus.Succeeded } recruited
            && recruited.Owner == Side)
        {
            // Counts against the characters left to recruit.
            CharacterMissions.Recruited++;
        }

        if (type == ViewMessageType.EspionageExtraSystem
            && o is Mission espionage
            && espionage.Owner == Side
            && a is StarSystem extra)
        {
            Memory.Seen[extra.Ref] = game.Day;
        }
        // Rule 4: every foiled own mission (espionage too) marks its objective.
        if (type == ViewMessageType.CompletionStatus
            && o is Mission
            {
                CompletionStatus: MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled,
                Objective: { } foiledAt
            } any
            && any.Owner == Side)
        {
            CharacterMissions.MarkFoiledTarget(foiledAt, game.Day);
        }
        // A covert mission foiled (CompletionStatus 3 / 4 in the CompletionStatus message): its kind and objective wait
        // CovertRetryDays.
        if (type == ViewMessageType.CompletionStatus
            && o is Mission
            {
                CompletionStatus: MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled,
                Objective: { } objective
            } foiled
            && foiled.Owner == Side
            && CovertKinds.Contains(foiled.Kind))
        {
            Memory.Foiled[(foiled.Kind, objective.Ref)] = game.Day;
            if ((foiled.TargetLocation ?? Knowledge.Location(game, objective, Side)) is StarSystem at)
            {
                Memory.MarkFoil(at, game.Day);
            }

            Memory.KindFoiled(foiled.Kind, game.Day);
        }
        base.Receive(game, type, o, a, b);
    }

    // Decision records.

    /// <summary>
    /// The troop need of one decision: the total, the defended systems' target garrisons (those the troops cover), the
    /// attack troops
    /// per target.
    /// </summary>
    internal sealed record TroopNeeds(int Total, Dictionary<StarSystem, int> Defend, Dictionary<StarSystem, int> Attack)
    {
        /// <summary>No need.</summary>
        public static readonly TroopNeeds None = new(0, [], []);
    }

    /// <summary>The production need of one decision: a weighted shortfall per category, and the phase.</summary>
    internal sealed record ProductionPlan(
        string Phase, double Troops, double CapitalShips, double Fighters, double SpecialForces);

    /// <summary>A space prediction: the own side's win chance and the expected value lost by each side.</summary>
    internal readonly record struct SpacePrediction(double Win, double OwnLost, double EnemyLost);

    /// <summary>
    /// The side's sector picture of one decision: home sector, ring per sector, power base, frontier.
    /// </summary>
    internal sealed record SectorMap(
        Sector? Home, Dictionary<Sector, int> Ring, HashSet<Sector> PowerBase, HashSet<Sector> Frontier)
    {
        /// <summary>The ring of the system's sector (int.MaxValue when the sector has no ring).</summary>
        public int RingOf(StarSystem system) => Ring.GetValueOrDefault(system.Sector, int.MaxValue);
    }

    // Measurement records (aimatch only; no effect on play).

    /// <summary>
    /// One own troop move order (measurement): day, troop, the system it left, the step that ordered it.
    /// </summary>
    public sealed record TroopMove(int Day, uint Troop, uint From, string Step);

    /// <summary>
    /// One production order turned down by the estimate (measurement, recorded only while
    /// <see cref="IAiRecorder.IdleReasons"/> is on): the
    /// validation result, whether the build-day estimate failed (no non-suspended member) while validation passed, the
    /// estimate's
    /// maintenance over the AI's free, the product and count, the AI's free against the side's real free maintenance,
    /// the manager's
    /// system against its TargetKey, the TargetKey's owner, and whether the queue was non-empty.
    /// </summary>
    public sealed record RefusedEstimate(
        int Day, ManufacturingManager Manager, uint Product, int Count, OrderResult Validation, bool EstimateNull,
        bool MaintenanceOver, int AiFree, int RealFree, bool SameSystem, Owner TargetOwner, bool QueueNonEmpty);

    /// <summary>
    /// One swarm group decision: its fleet's capital ships and troop room, when it lacked troops the split (a / b / c),
    /// and whether it holds the siege target.
    /// </summary>
    public sealed record SwarmTroopDecision(
        int Day, uint Fleet, uint Target, int Ships, int Room, int Need, char? Short, bool Siege);

    /// <summary>
    /// One own troop landing: troops landed against the target's need, and the outcome (null while open).
    /// </summary>
    public sealed class AssaultLanding(int day, uint target, int landed, int need)
    {
        /// <summary>The landing day.</summary>
        public int Day { get; } = day;

        /// <summary>The target system's ref.</summary>
        public uint Target { get; } = target;

        /// <summary>The troops landed.</summary>
        public int Landed { get; } = landed;

        /// <summary>The troops the target needed.</summary>
        public int Need { get; } = need;

        /// <summary>The assault won; null while it is open.</summary>
        public bool? Won { get; set; }
    }

    /// <summary>One decision's first reason a group or an idle fleet launched no assault (measurement).</summary>
    public sealed record NoLaunch(int Day, bool Group, string Reason);

    /// <summary>
    /// One openswr decision against a system and the side's view age there (measurement; aimatch only).
    /// </summary>
    public sealed record IntelDecision(int Day, string Decision, int Age);

    /// <summary>One own system lost to troop assault, as the side saw it coming (measurement).</summary>
    public sealed record AssaultSeen(
        int Day,
        uint System,
        bool Seen,
        int WarningDays,
        int AttackerStrength,
        int AttackerTroops,
        int FleetStrength,
        int FleetDays);

    /// <summary>
    /// Measurement (aimatch only): one mission order as the AI decided it: kind, target, team, the estimated
    /// chance (percent; -1 = no estimate for the kind) and worth (-1 = none), and the known enemy defences at the
    /// target's
    /// system (troops, special forces, characters, fleets) from the side's views.
    /// </summary>
    public sealed record MissionEstimate(
        int Day, MissionKind Kind, GameObject Target, IReadOnlyList<Agent> Team, double Chance, double Worth,
        int Troops, int SpecialForces, int Characters, int Fleets);

    /// <summary>One decision's probe; set by aimatch before the decision, filled by it.</summary>
    public sealed class IdleProbe
    {
        /// <summary>The decision day.</summary>
        public int Day { get; internal set; }
        /// <summary>
        /// Per idle special force: type, system ref (0: none), the reason letter (a-i) and its detail.
        /// </summary>
        public List<(uint Type, uint System, string Reason, string Detail)> Idle { get; } = [];
        /// <summary>
        /// Covert candidates per kind before the pivots, the decoy waits and the abduction / assassination band rule.
        /// </summary>
        public Dictionary<MissionKind, int> CandidatesBefore { get; } = [];
        /// <summary>Covert candidates per kind after the pivots, the decoy waits and the band rule.</summary>
        public Dictionary<MissionKind, int> CandidatesAfter { get; } = [];
        /// <summary>Missions sent per kind.</summary>
        public Dictionary<MissionKind, int> Sent { get; } = [];
        /// <summary>The maintenance of the side's special-force pool.</summary>
        public int PoolMaintenance { get; internal set; }
        /// <summary>The pool target in maintenance points.</summary>
        public double PoolTarget { get; internal set; }
        /// <summary>The espionage targets and their outcome in this decision.</summary>
        internal List<(StarSystem Target, string Outcome)> Espionage { get; } = [];
        /// <summary>The reconnaissance targets and their outcome in this decision.</summary>
        internal List<(StarSystem Target, string Outcome)> Recon { get; } = [];
        /// <summary>The covert targets considered and their outcome.</summary>
        public List<(MissionKind Kind, GameObject Target, string Outcome)> Considered { get; } = [];
        /// <summary>The covert candidates left after the band rule.</summary>
        internal List<Covert> Final { get; } = [];
        /// <summary>The covert candidates a cap dropped, with the cap's name.</summary>
        internal Dictionary<(MissionKind Kind, uint Target), string> Dropped { get; } = [];
        /// <summary>The special forces left out as decoys because they would lower the estimated success.</summary>
        internal HashSet<Agent> SuccessSkipped { get; } = [];
        /// <summary>Why the covert step did not run at this decision (null: it ran).</summary>
        internal string? CovertSkipped { get; set; }
    }

    /// <summary>
    /// What the side knows of contents and strength, for one decision: the side's view contents of a container (real
    /// contents it
    /// sees plus frozen views parented to it, Existing and not Destroyed: <see cref="ScreenViews.Existing"/>'s reading,
    /// indexed once).
    /// </summary>
    internal sealed class Known
    {
        readonly GameState _game;
        readonly Owner _side;
        readonly Dictionary<uint, int> _values = [];
        // Per container, read once (the views do not change while a Known is in use).
        readonly Dictionary<GameObject, List<ViewObject>> _contents = [];
        // Per owner, counted once from the contents above.
        readonly Dictionary<Owner, (int Ships, int Fighters)> _fleetUnits = [];

        /// <summary>The knowledge of <paramref name="side"/> in <paramref name="game"/>, read lazily.</summary>
        public Known(GameState game, Owner side)
        {
            (_game, _side) = (game, side);
        }

        /// <summary>The side's view contents of a container, by key.</summary>
        public IReadOnlyList<ViewObject> Contents(GameObject container)
        {
            if (!_contents.TryGetValue(container, out List<ViewObject>? seen))
            {
                _contents[container] = seen = Collect(container);
            }

            return seen;
        }

        List<ViewObject> Collect(GameObject container)
        {
            var objects = new List<GameObject>();
            var listed = new HashSet<GameObject>();
            foreach (GameObject content in container.Contents)
            {
                if (ScreenViews.Sees(content, _side))
                {
                    objects.Add(content);
                    listed.Add(content);
                }
            }

            foreach (GameObject frozen in _game.Views.ParentedTo(container, _side))
            {
                if (!ScreenViews.Sees(frozen, _side) && listed.Add(frozen))
                {
                    objects.Add(frozen);
                }
            }

            var seen = new List<ViewObject>(objects.Count);
            foreach (GameObject candidate in objects)
            {
                if (ScreenViews.View(_game, candidate, _side) is { Existing: true, Destroyed: false } view)
                {
                    seen.Add(view);
                }
            }

            return KeyOrder.Sorted(seen, v => v.Object.Key);
        }

        /// <summary>
        /// The capital ships and fighters known in <paramref name="owner"/>'s fleets over all systems: the fleets'
        /// direct contents, plus the fighters aboard those contents.
        /// </summary>
        public (int Ships, int Fighters) FleetUnits(Owner owner)
        {
            if (_fleetUnits.TryGetValue(owner, out (int Ships, int Fighters) counts))
            {
                return counts;
            }

            var units = _game.Systems.SelectMany(s => Fleets(s, owner)).SelectMany(Contents).ToList();
            int ships = units.Count(v => Family.IsCapitalShip(v.Object.Type));
            int fighters = units.Count(v => Family.IsFighter(v.Object.Type))
                + units.Sum(v => Contents(v.Object).Count(c => Family.IsFighter(c.Object.Type)));
            return _fleetUnits[owner] = (ships, fighters);
        }

        /// <summary>
        /// Fleets of <paramref name="owner"/> in the side's view of a system (Enroute ones included).
        /// </summary>
        public List<GameObject> Fleets(StarSystem system, Owner owner) =>
            [.. Contents(system).Where(v => v.Object is Fleet && v.Owner == owner).Select(v => v.Object)];

        /// <summary>Whether the side's view of a system holds any fleet of <paramref name="owner"/>.</summary>
        public bool HasFleets(StarSystem system, Owner owner) =>
            Contents(system).Any(v => v.Object is Fleet && v.Owner == owner);

        /// <summary>
        /// Known combat value of <paramref name="owner"/>'s units in a container and in its fleets and ships, from the
        /// definitions.
        /// </summary>
        public int Strength(GameObject container, Owner owner)
        {
            int sum = 0;
            foreach (ViewObject view in Contents(container).Where(v => v.Owner == owner))
            {
                sum += Value(view.Object.Type);
                if (view.Object is Fleet || Family.IsCapitalShip(view.Object.Type))
                {
                    sum += Strength(view.Object, owner);
                }
            }
            return sum;
        }

        /// <summary>
        /// Unit value: capital ships total attack + shield + hull, fighters total
        /// attack + shield, troops attack + defence, defence facilities attack + shield; others 0.
        /// </summary>
        public int Value(uint type)
        {
            if (_values.TryGetValue(type, out int value))
            {
                return value;
            }

            GameDefinitions definitions = _game.Definitions;
            value = Family.Of(type) switch
            {
                >= Families.CapitalShip and < Families.Fighter =>
                    definitions.CapitalShip(type) is { } ship
                        ? (int)(ship.TotalAttackStrength + ship.ShieldStrength + ship.Hull)
                        : 0,
                >= Families.Fighter and < Families.Headquarters =>
                    definitions.Fighter(type) is { } fighter
                        ? (int)(fighter.TotalAttackStrength + fighter.ShieldStrength)
                        : 0,
                >= Families.Troop and < Families.CapitalShip =>
                    definitions.Troop(type) is { } troop
                        ? (int)(troop.AttackStrength + troop.DefenseStrength)
                        : 0,
                >= Families.IonCannon and < Families.Shipyard =>
                    definitions.DefenseFacility(type) is { } facility
                        ? (int)(facility.AttackStrength + facility.ShieldStrength)
                        : 0,
                _ => 0,
            };
            return _values[type] = value;
        }
    }
}
