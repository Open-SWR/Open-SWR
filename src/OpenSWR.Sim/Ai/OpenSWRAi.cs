using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// openswr's own computer opponent, selectable instead of <see cref="ComputerController"/>. Not the
/// original's behaviour. It reads only what its side knows: own objects, the side's views (<see cref="Knowledge"/>,
/// <see cref="ScreenViews"/>) and the player-side queries; it acts only through outbox commands that pass
/// <see cref="Orders.Validate"/>, at most <see cref="Budget"/> per day, and draws nothing. Called every tick (stage 8);
/// it decides
/// once per day, on the day's first think, so the commands of one decision have run before the next. Rules in order:
/// garrisons,
/// defence, production, attack. Never takes tactical command; characters, missions, research and the Death Star are
/// left alone.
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
        _steps =
        [
            new SetupStep(this), new GarrisonStep(this), Defences, Productions, Bombards,
            RimDrop, Attacks, new CarrierStep(this), CharacterMissions, IdleGenerals,
            new IdleProbeStep(this), new AfterStep(this),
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

    /// <summary>The production step: rule 3, the fighter wings, the agent training and the late-economy flag.</summary>
    internal ProductionStep Productions { get; }

    /// <summary>
    /// The mission step: rule 5, the covert missions, the agent pool and the objective abductions, with their state.
    /// </summary>
    internal MissionStep CharacterMissions { get; }

    /// <summary>The controller kind number of the OpenSWR AI.</summary>
    public override int Kind => 4;

    /// <summary>Counted commands per day.</summary>
    public const int Budget = 10;
    /// <summary>Days a refused command (type, first target, argument) is not issued again.</summary>
    public const int RefusalDays = 5;
    /// <summary>
    /// Attack targets within this many travel days at speed 100 (the slowest speed; real fleets are faster) of the
    /// staging system.
    /// </summary>
    public const int ReachDays = 60;
    /// <summary>
    /// Support share below which an own system counts as at risk: the map filter's support glyph threshold (the
    /// PopularSupport filter, level 2 starts at 60).
    /// </summary>
    public const int SafeShare = 60;
    /// <summary>
    /// Days between two chat lines to a human opponent (<see cref="OpenSWRTaunts"/>); an occasion inside the pause gets
    /// none.
    /// </summary>
    public const int TauntCooldownDays = 10;
    /// <summary>
    /// Days a target may stay too strong for the gathered fleets before it is passed over, and how long it then stays
    /// passed over.
    /// </summary>
    public const int TargetPatienceDays = 10, PassDays = 30;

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
    /// The experimental steps the OpenSWR AI plays with by default: none while no step is being tested.
    /// </summary>
    public static readonly ImmutableHashSet<V7> DefaultFeatures = [];

    /// <summary>
    /// The experimental steps in use (default <see cref="DefaultFeatures"/>). Not saved (a run setting).
    /// </summary>
    public ImmutableHashSet<V7> Features { get => Settings.Features; set => Settings.Features = value; }

    // Own objects (own data: real values).

    /// <summary>The troop need of the current decision (<see cref="TroopNeed"/>); not saved.</summary>
    internal TroopNeeds Need { get; set; } = TroopNeeds.None;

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
            foreach (GameObject content in container.Contents)
            {
                if (ScreenViews.Sees(content, _side))
                {
                    objects.Add(content);
                }
            }

            foreach (GameObject frozen in _game.Views.ParentedTo(container, _side))
            {
                if (!ScreenViews.Sees(frozen, _side) && !objects.Contains(frozen))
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

            return [.. seen.OrderBy(v => v.Object.Key)];
        }

        /// <summary>
        /// Fleets of <paramref name="owner"/> in the side's view of a system (Enroute ones included).
        /// </summary>
        public List<GameObject> Fleets(StarSystem system, Owner owner) =>
            [.. Contents(system).Where(v => v.Object is Fleet && v.Owner == owner).Select(v => v.Object)];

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
                    definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == type) is { } ship
                        ? (int)(ship.TotalAttackStrength + ship.ShieldStrength + ship.Hull)
                        : 0,
                >= Families.Fighter and < Families.Headquarters =>
                    definitions.Fighters.FirstOrDefault(r => r.Common.Ref == type) is { } fighter
                        ? (int)(fighter.TotalAttackStrength + fighter.ShieldStrength)
                        : 0,
                >= Families.Troop and < Families.CapitalShip =>
                    definitions.Troops.FirstOrDefault(r => r.Common.Ref == type) is { } troop
                        ? (int)(troop.AttackStrength + troop.DefenseStrength)
                        : 0,
                >= Families.IonCannon and < Families.Shipyard =>
                    definitions.DefenseFacilities.FirstOrDefault(r => r.Common.Ref == type) is { } facility
                        ? (int)(facility.AttackStrength + facility.ShieldStrength)
                        : 0,
                _ => 0,
            };
            return _values[type] = value;
        }
    }
}
