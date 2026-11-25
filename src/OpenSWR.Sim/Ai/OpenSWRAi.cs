using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// openswr's own computer opponent, selectable instead of <see cref="ComputerController"/>. Not the
/// original's behaviour. It reads only what its side knows: own objects, the side's views (<see cref="Knowledge"/>,
/// <see cref="ScreenViews"/>) and the player-side queries; it acts only through outbox commands that pass
/// <see cref="Orders.Validate"/>, at most <see cref="Budget"/> per day, and draws nothing. Called every tick (stage 8); it decides
/// once per day, on the day's first think, so the commands of one decision have run before the next. Rules in order: garrisons,
/// defence, production, attack. Never takes tactical command; characters, missions, research and the Death Star are left alone.
/// </summary>
public sealed partial class OpenSWRController : Controller
{
    /// <summary>A controller for <paramref name="side"/>; its shared services are created here, once, and live as long as it does.</summary>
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
        IdleGenerals = new IdleGeneralStep(this);
        _steps =
        [
            new SetupStep(this), new GarrisonStep(this), Defences, new ProductionStep(this), Bombards,
            RimDrop, new AttackStep(this), new CarrierStep(this), new MissionStep(this), IdleGenerals,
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

    /// <summary>The idle general step and the generals it made.</summary>
    internal IdleGeneralStep IdleGenerals { get; }

    public override int Kind => 4;

    /// <summary>Counted commands per day.</summary>
    public const int Budget = 10;
    /// <summary>Days a refused command (type, first target, argument) is not issued again.</summary>
    public const int RefusalDays = 5;
    /// <summary>Attack targets within this many travel days at speed 100 (the slowest speed; real fleets are faster) of the staging system.</summary>
    public const int ReachDays = 60;
    /// <summary>Support share below which an own system counts as at risk: the map filter's support glyph threshold (the PopularSupport filter, level 2 starts at 60).</summary>
    public const int SafeShare = 60;
    /// <summary>Days between two chat lines to a human opponent (<see cref="OpenSWRTaunts"/>); an occasion inside the pause gets none.</summary>
    public const int TauntCooldownDays = 10;
    /// <summary>Days a target may stay too strong for the gathered fleets before it is passed over, and how long it then stays passed over.</summary>
    public const int TargetPatienceDays = 10, PassDays = 30;

    /// <summary>A system's display name for the chat lines (set by the strategy screen; null = "that system").</summary>
    public Func<SdCommon, string>? Names { get; set; }
    /// <summary>The chat lines (<see cref="OpenSWRTaunts.Parse"/>, supplied by the front end; null = no chat lines). Not saved.</summary>
    public OpenSWRTaunts? Taunts { get; set; }

    /// <summary>Counted commands of the current day (the order desk's count).</summary>
    public int Issued { get => Desk.Issued; private set => Desk.Issued = value; }
    /// <summary>The day of the last decision (0 = none yet).</summary>
    public int Decided { get; private set; }
    readonly SortedDictionary<uint, int> _passed = []; // targets passed over: per system ref, the first day they count again

    /// <summary>Remembered refusals (the order desk's count).</summary>
    public int Refusals => Desk.Refusals;

    /// <summary>The measurement recorder (null in the game: nothing is recorded; aimatch and tests attach one). Not saved; no effect on play.</summary>
    public IAiRecorder? Recorder { get; set; }

    internal Owner Enemy => Side == Owner.Alliance ? Owner.Empire : Owner.Alliance;

    /// <summary>The steps that act only for the Empire side (benchmarked there; the Alliance plays without them).</summary>
    internal bool IsEmpire => Side == Owner.Empire;

    /// <summary>The experimental steps the OpenSWR AI plays with by default: none while no step is being tested.</summary>
    public static readonly ImmutableHashSet<V7> DefaultFeatures = [];

    /// <summary>The experimental steps in use (default <see cref="DefaultFeatures"/>). Not saved (a run setting).</summary>
    public ImmutableHashSet<V7> Features { get => Settings.Features; set => Settings.Features = value; }

    /// <summary>The battle this side takes part in, until its result is read (the chat lines' state).</summary>
    (GameState, StarSystem)? _battle { get => Chat.Battle; set => Chat.Battle = value; }
    /// <summary>The target of the last launch, until an own fleet is there (the chat lines' state).</summary>
    uint? _launchedAt { get => Chat.LaunchedAt; set => Chat.LaunchedAt = value; }

    // ---- own objects (own data: real values) ----

    /// <summary>The troop need of the current decision (<see cref="TroopNeed"/>); not saved.</summary>
    internal TroopNeeds Need { get; set; } = TroopNeeds.None;

    /// <summary>Late economy: construction yards order only Mines and Refineries (set below 10 % free maintenance, cleared above 25 %; saved).</summary>
    internal bool EconomyOnly { get; private set; }

    /// <summary>The production plan of the current decision; not saved.</summary>
    internal ProductionPlan CurrentPlan { get; private set; } = new("expansion", 0, 0, 0, 0, 0);

    /// <summary>
    /// Rule 3. Construction yards first, then the other managers by their category's weighted shortfall (training: troops
    /// or special forces; shipyards: capital ships or fighters), highest first. Construction yards: a training facility when the side
    /// has none; else a shield or battery for a system that wants one (<see cref="DefenceSites"/>); else, with the free
    /// maintenance at 25 % of the capacity or more, a production facility (<see cref="ProductionFacility"/>) at the safe own system
    /// with room, interior before border, highest value first; else, below 25 %, whichever of Mine / Refinery has the lower total
    /// capacity, nearest the yard. Training facilities: troops for the garrisons still missing at the systems at risk, then the higher
    /// shortfall of scouting units and troops. Shipyards: the higher shortfall of capital ships (the strongest that fits) and fighters
    /// (for an own carrier in its system with room). Every order fits the free maintenance (the production window's estimate).
    /// </summary>
    /// <summary>Why the last <see cref="Build"/> placed nothing (measurement).</summary>
    string _buildFail = "";

    /// <summary>
    /// What the side knows of contents and strength, for one decision: the side's view contents of a container (real contents it
    /// sees plus frozen views parented to it, Existing and not Destroyed: <see cref="ScreenViews.Existing"/>'s reading, indexed once).
    /// </summary>
    internal sealed class Known
    {
        readonly GameState _game;
        readonly Owner _side;
        readonly Dictionary<uint, int> _values = [];
        readonly Dictionary<GameObject, List<ViewObject>> _contents = []; // per container, read once (the views do not change while a Known is in use)

        public Known(GameState game, Owner side)
        {
            (_game, _side) = (game, side);
        }

        public IReadOnlyList<ViewObject> Contents(GameObject container)
        {
            if (!_contents.TryGetValue(container, out var seen)) _contents[container] = seen = Collect(container);
            return seen;
        }

        List<ViewObject> Collect(GameObject container)
        {
            var objects = new List<GameObject>();
            foreach (var o in container.Contents)
                if (ScreenViews.Sees(o, _side)) objects.Add(o);
            foreach (var o in _game.Views.ParentedTo(container, _side))
                if (!ScreenViews.Sees(o, _side) && !objects.Contains(o)) objects.Add(o);
            var seen = new List<ViewObject>(objects.Count);
            foreach (var o in objects)
                if (ScreenViews.View(_game, o, _side) is { Existing: true, Destroyed: false } v) seen.Add(v);
            return [.. seen.OrderBy(v => v.Object.Key)];
        }

        /// <summary>Fleets of <paramref name="owner"/> in the side's view of a system (Enroute ones included).</summary>
        public List<GameObject> Fleets(StarSystem s, Owner owner) => [.. Contents(s).Where(v => v.Object is Fleet && v.Owner == owner).Select(v => v.Object)];

        /// <summary>Known combat value of <paramref name="owner"/>'s units in a container and in its fleets and ships, from the definitions.</summary>
        public int Strength(GameObject container, Owner owner)
        {
            int sum = 0;
            foreach (var v in Contents(container).Where(v => v.Owner == owner))
            {
                sum += Value(v.Object.Type);
                if (v.Object is Fleet || Family.IsCapitalShip(v.Object.Type)) sum += Strength(v.Object, owner);
            }
            return sum;
        }

        /// <summary>
        /// Unit value: capital ships total attack + shield + hull, fighters total
        /// attack + shield, troops attack + defence, defence facilities attack + shield; others 0.
        /// </summary>
        public int Value(uint type)
        {
            if (_values.TryGetValue(type, out int v)) return v;
            var d = _game.Definitions;
            v = Family.Of(type) switch
            {
                >= Families.CapitalShip and < Families.Fighter => d.CapitalShips.FirstOrDefault(r => r.Common.Ref == type) is { } c ? (int)(c.TotalAttackStrength + c.ShieldStrength + c.Hull) : 0,
                >= Families.Fighter and < Families.Headquarters => d.Fighters.FirstOrDefault(r => r.Common.Ref == type) is { } f ? (int)(f.TotalAttackStrength + f.ShieldStrength) : 0,
                >= Families.Troop and < Families.CapitalShip => d.Troops.FirstOrDefault(r => r.Common.Ref == type) is { } t ? (int)(t.AttackStrength + t.DefenseStrength) : 0,
                >= Families.IonCannon and < Families.Shipyard => d.DefenseFacilities.FirstOrDefault(r => r.Common.Ref == type) is { } x ? (int)(x.AttackStrength + x.ShieldStrength) : 0,
                _ => 0,
            };
            return _values[type] = v;
        }
    }
}
