namespace OpenSWR.Sim;

/// <summary>One engine unit of a tactical battle as the front end sees it.</summary>
public sealed partial class TacticalUnit
{
    internal TacticalUnit(BattleEngine.Unit u) => U = u;
    internal BattleEngine.Unit U { get; }
    /// <summary>The game object of the unit.</summary>
    public GameObject Object => U.Object;
    /// <summary>Engine side index: 0 = side 1 (Alliance), 1 = side 2 (Empire).</summary>
    public int Side => U.Side;
    /// <summary>Whether the unit is a fighter.</summary>
    public bool Fighter => U.Type == TacticalUnitType.Fighter;
    /// <summary>
    /// The class's place in the engine type table (models, pictures 2001 + i); a class not in the table gets 0.
    /// </summary>
    public int TypeIndex => U.TypeIndex;
    /// <summary>State: TacticalUnitState.Docked docked, 2 active, 6-8 jumping, 9 withdrawn, 11 dead, ...</summary>
    public TacticalUnitState State => U.State;
    /// <summary>Current hull.</summary>
    public double Hull => U.Hull;
    /// <summary>Maximum hull.</summary>
    public double HullMax => U.HullMax;
    /// <summary>Current shield.</summary>
    public double Shield => U.Shield;
    /// <summary>Maximum shield.</summary>
    public double ShieldMax => U.ShieldMax;
    /// <summary>Position (x, y, z; y up).</summary>
    public V3 Position { get; set; }
    /// <summary>The position at the start of the last frame step (the display interpolates from it).</summary>
    public V3 Previous { get; internal set; }
    /// <summary>Heading (x and z components of the facing).</summary>
    public (double X, double Z) Heading { get => (Facing.X, Facing.Z); set => Facing = new V3(value.X, 0, value.Z); }
    /// <summary>
    /// Its group in the simulation, written by the task-force create, join and leave message handlers.
    /// </summary>
    public TacticalGroup? Group { get; internal set; }
    /// <summary>
    /// Its task force as the UI knows it, written at once by the orders; a fighter's: its fighter group. A deleted
    /// group reads as none (the key stays stale in the unit, readers resolve it through the registry; Inferred
    /// that no reader dereferences it).
    /// </summary>
    public TacticalGroup? UiGroup
    {
        get => UiGroupKey is { Deleted: false } g ? g : null;
        internal set => UiGroupKey = value;
    }
    /// <summary>The raw task force key (a deleted group's key stays).</summary>
    internal TacticalGroup? UiGroupKey;
    /// <summary>A weapon in some arc.</summary>
    public bool Armed => Enumerable.Range(0, 4).Any(a => U.ArcCapacity(a) > 0);
    /// <summary>Active: state Active, Recovering or JumpOrdered.</summary>
    public bool Active => TacticalBattle.IsActive(U.State);
}

/// <summary>
/// A tactical group (task force or fighter group): the simulation side (members in key order,
/// the current target (the shared group's target holder) and the further entries of the target list,
/// the nav list, the mission) and the UI side (members, targets, nav points, UI mission).
/// </summary>
public sealed partial class TacticalGroup
{
    internal TacticalGroup(BattleEngine.Group g, int side, int colour) => (G, Side, Colour) = (g, side, colour);
    internal BattleEngine.Group G { get; }
    internal List<TacticalUnit> Members { get; } = [];
    /// <summary>Simulation members.</summary>
    public IReadOnlyList<TacticalUnit> Units => Members;
    /// <summary>Engine side index of the group.</summary>
    public int Side { get; }
    /// <summary>Fighter group colour (0-3: Red, Blue, Green, Gold; its HUD slot); -1 for a task force.</summary>
    public int Colour { get; }
    /// <summary>Whether the group is a fighter formation.</summary>
    public bool Fighters => G.Formation;
    /// <summary>Simulation mission (set-mission message; 3 / 2 set by the withdraw).</summary>
    public TacticalMissionNumber Mission { get; internal set; }
    /// <summary>
    /// Target list entries after the current target (Inferred: the list's first entry is the current target).
    /// </summary>
    internal List<TacticalUnit> More { get; } = [];
    /// <summary>
    /// Simulation leader: the setup founder (task-force create message) or the first simulation join while none; the
    /// simulation leave hands it to the lowest other member key, else none. Readers: launch nav point, formation
    /// change, delete test.
    /// </summary>
    public TacticalUnit? SimLeader { get; internal set; }
    /// <summary>
    /// UI leader: the constructor's unit; the UI leave hands it to the lowest remaining UI member key, else none.
    /// Reader: the info-unit fallback.
    /// </summary>
    public TacticalUnit? UiLeader { get; internal set; }
    /// <summary>Deleted: out of the registry; stale UI keys resolve to none.</summary>
    public bool Deleted { get; internal set; }
}

/// <summary>
/// A shot display message (laser, turbolaser, ion, torpedo) at the turn it ran, with the shot value as its payload.
/// </summary>
public readonly record struct TacticalShot(int Turn, TacticalMessage Kind, TacticalUnit From, TacticalUnit To,
    double Value);

/// <summary>
/// Tactical space battle ("take command"): the world object of the interactive branch on the units of the shared setup
/// (<see cref="BattleEngine.Build"/>), placement and groups, the 1000 ms lockstep turns with the stamped message
/// queue, the side turn, fire decision and execution, hits incl. ion effects and critical hits,
/// recharge (the shared engine recharge plus the arc energy queue), the end test and S, abort and the records.
/// Missions and the computer side's tactical AI: TacticalAi.cs; hangars, launch, withdraw, tractor beams and damage
/// control: TacticalHangars.cs; the Death Star: TacticalDeathStar.cs. Draws: an own generator
/// (lo + rand() % (hi - lo + 1) = <see cref="GameRandom.Between"/>, seeded from the clock; injectable for tests), never
/// the game generator.
/// </summary>
public sealed partial class TacticalBattle
{
    const double TurnMs = 1000;
    const double EndMs = 4000;
    // Turns between two targeting passes of a side.
    const double TargetingPeriod = 6.0;
    // Withdraw countdowns (ms): side index 1 while the Death Star scene lives, else.
    const double WithdrawSceneMs = 150000;
    const double WithdrawMs = 30000;
    // Damage-control repair period (ms).
    const double RepairPeriodMs = 50000;
    // Acceleration to the hyperspace jump (ms).
    const double JumpMs = 4000;
    internal readonly BattleEngine.Side[] Sides;
    readonly List<TacticalUnit> _units = [];
    readonly Dictionary<BattleEngine.Unit, TacticalUnit> _byUnit = [];
    readonly Dictionary<BattleEngine.Group, TacticalGroup> _byGroup = [];
    readonly List<TacticalGroup> _groups = [];
    readonly Func<int, int, int> _between;
    readonly List<Message> _queue = [];
    // Side state, one per engine side (fighting until a withdraw is ordered).
    readonly TacticalSideState[] _state = new TacticalSideState[2];
    // Side countdown (ms).
    readonly double[] _countdown = new double[2];
    // Side targeting countdown.
    readonly double[] _targeting = new double[2];
    double _clock;
    double _next;
    double _frameAt;
    double _end = -1;

    /// <summary>A queued message: stamp, kind, the action its handler runs; the key of an inserted message.</summary>
    sealed record Message(int Stamp, TacticalMessage Kind, Action Run, object? Key = null);

    /// <summary>Active state: Active, Recovering or JumpOrdered.</summary>
    internal static bool IsActive(TacticalUnitState state)
        => state is TacticalUnitState.Active or TacticalUnitState.Recovering or TacticalUnitState.JumpOrdered;

    /// <summary>Still in the battle: an active state, accelerating to the jump or in hyperspace.</summary>
    internal static bool InBattle(TacticalUnitState state)
        => IsActive(state) || state is TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace;

    /// <summary>The star system of the battle.</summary>
    public StarSystem System { get; }
    /// <summary>The local player's engine side index.</summary>
    public int Local { get; }
    /// <summary>Computer-controlled (not the local side; the local side while observing).</summary>
    public bool[] Computer { get; } = new bool[2];
    /// <summary>Battlefield size W.</summary>
    public double Size { get; }
    /// <summary>Current turn.</summary>
    public int Turn { get; private set; }
    /// <summary>Stamp base: the latency 3 at the start, + 1 after each turn's logic.</summary>
    public int Stamp { get; private set; } = 3;
    /// <summary>Done: the host applies <see cref="Result"/>.</summary>
    public bool Done { get; private set; }
    /// <summary>World state 5: the end countdown runs.</summary>
    public bool Ending => _end >= 0;
    /// <summary>Paused (pause counter not zero): only the display runs.</summary>
    public bool Paused { get; set; }
    /// <summary>The result words S[0..6].</summary>
    public int[] S { get; } = new int[7];
    /// <summary>Every unit of the battle in world order.</summary>
    public IReadOnlyList<TacticalUnit> Units => _units;
    /// <summary>Every group of the battle.</summary>
    public IReadOnlyList<TacticalGroup> Groups => _groups;
    /// <summary>Shot display messages as they ran (the front end draws the beams).</summary>
    public List<TacticalShot> Shots { get; } = [];
    /// <summary>State of engine side <paramref name="side"/>.</summary>
    public TacticalSideState SideState(int side) => _state[side];
    /// <summary>
    /// Fraction of the frame step since the last frame (display interpolation between
    /// <see cref="TacticalUnit.Previous"/> and the position).
    /// </summary>
    public double FrameFraction => Math.Clamp((_clock - _frameAt) / FrameMs, 0, 1);

    /// <param name="game">The strategic game the battle belongs to.</param>
    /// <param name="system">The system where the battle takes place.</param>
    /// <param name="local">The side the local player commands.</param>
    /// <param name="between">
    /// The C-rand draw lo + rand() % (hi - lo + 1); default an own <see cref="GameRandom"/> seeded from the clock.
    /// </param>
    public TacticalBattle(GameState game, StarSystem system, Owner local, Func<int, int, int>? between = null)
    {
        System = system;
        if (between is null)
        {
            // Seeded from the clock (srand(timeGetTime()) in the original).
            var rand = new GameRandom(Math.Max(1, (int)((uint)Environment.TickCount % 1073741824)));
            between = (lo, hi) => rand.Between(lo, hi);
        }
        _between = between;
        // Engine side index i = strategic side i + 1 (Inferred).
        Local = local == Owner.Empire ? 1 : 0;
        Sides = BattleEngine.Build(game, system);
        Ui = new TacticalUi(this)
        {
            // Shown with the main window.
            DeathStarPanel = Local == 1 && Sides[1].Scene is not null,
            // Inferred: the panel starts from the charge.
            PanelValue = (int)(Sides[1].Scene?.Charge ?? 0)
        };
        foreach (BattleEngine.Unit u in Sides[0].Battle)
        {
            _byUnit[u] = new TacticalUnit(u);
        }

        _units.AddRange(Sides[0].Battle.Select(u => _byUnit[u]));
        foreach (TacticalUnit t in _units.Where(t => t.State != TacticalUnitState.Docked))
        {
            // Every unit not docked.
            AddToWorld(t);
        }

        // The setup docks run in the engine add, before the placement.
        SetupDocks();
        foreach (TacticalUnit t in _units)
        {
            Kinematics(game, t);
        }
        // W = 100 + 3 * max(n0, n1) over the undocked units (state != 1).
        Size = 100 + 3 * Math.Max(Sides[0].Battle.Count(u => u.Side == 0 && u.State != TacticalUnitState.Docked),
            Sides[0].Battle.Count(u => u.Side == 1 && u.State != TacticalUnitState.Docked));
        foreach (BattleEngine.Side side in Sides)
        {
            double forward = side.Index == 0 ? 1 : -1;
            double back = -forward * Size / 2;
            Line(side.Ships, back, forward);
            Line(side.Fighters, back + forward * 20, forward);
            MakeGroups(side);
        }
        // Docked fighters: at their carrier (Inferred; hidden while docked).
        foreach (BattleEngine.Unit u in Sides[0].Pending)
        {
            if (u.Carrier is { } c && _byUnit.TryGetValue(c, out TacticalUnit? carrier))
            {
                (_byUnit[u].Position, _byUnit[u].Previous) = (carrier.Position, carrier.Position);
            }
        }

        foreach (TacticalGroup g in _groups)
        {
            // Navigators, nav point at the founding unit's position.
            Found(g);
        }
        // The placement ends by facing every unit of the battle list (docked and pending fighters, the scene hangar's
        // too) along its simulation group's heading, else its side's forward; launch writes no facing.
        foreach (TacticalUnit t in _units)
        {
            t.Facing = t.Group?.Nav is { } nav ? nav.Heading : Forward(t.Side);
        }

        // World init: the non-local side is computer-controlled.
        SetComputer(1 - Local, true);
        // After the placement.
        BuildNavGrid();
        // An arc with capacity > 0 (and WeaponCH < 4 for a capital ship) starts ready with full energy, else queued for
        // recharge.
        foreach (BattleEngine.Unit u in Sides[0].Battle)
        {
            for (int a = 0; a < 4; a++)
            {
                double cap = u.ArcCapacity(a);
                if (cap > 0 && (u.Type == TacticalUnitType.Fighter || u.WeaponCh < 4))
                {
                    (u.Energy[a], u.Ready[a]) = (cap, true);
                }
                else if (cap > 0)
                {
                    u.Queue.Add(a);
                }
            }
        }
    }
}
