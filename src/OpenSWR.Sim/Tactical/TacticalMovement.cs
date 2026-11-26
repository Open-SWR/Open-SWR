namespace OpenSWR.Sim;

/// <summary>A tactical world vector (x, y, z; y up). Normalising leaves a zero vector unchanged.</summary>
public readonly record struct V3(double X, double Y, double Z)
{
    /// <summary>The zero vector.</summary>
    public static readonly V3 Zero = new(0, 0, 0);
    /// <summary>Component-wise sum.</summary>
    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    /// <summary>Component-wise difference.</summary>
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    /// <summary>Component-wise negation.</summary>
    public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
    /// <summary>Scales every component by a factor.</summary>
    public static V3 operator *(V3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    /// <summary>Converts an (x, y, z) tuple to a vector.</summary>
    public static implicit operator V3((double X, double Y, double Z) t) => new(t.X, t.Y, t.Z);
    /// <summary>Dot product.</summary>
    public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
    /// <summary>Squared length.</summary>
    public double LengthSquared => Dot(this);
    /// <summary>Length.</summary>
    public double Length => Math.Sqrt(LengthSquared);
    /// <summary>Whether all components are 0.</summary>
    public bool IsZero => X == 0 && Y == 0 && Z == 0;
    /// <summary>The unit vector in the same direction; a zero vector stays zero.</summary>
    public V3 Normalised() => IsZero ? this : this * (1 / Length);
    /// <summary>Rotation about y by theta: (x, z) to (x cos theta - z sin theta, x sin theta + z cos theta).</summary>
    public V3 RotateY(double theta)
        => new(X * Math.Cos(theta) - Z * Math.Sin(theta), Y, X * Math.Sin(theta) + Z * Math.Cos(theta));
}

/// <summary>Tactical unit part: key, facing, size and movement state.</summary>
public sealed partial class TacticalUnit
{
    /// <summary>
    /// Unit key of the tactical world: the engine key (1, 2, ... per side), side index 1's + 1000000 (Inferred: keys
    /// >= 1000000 belong to side index 1). Orders the spatial trees and the vertical tie-break.
    /// </summary>
    public int Key { get; internal set; }
    /// <summary>Facing (unit vector; a capital ship's has y = 0).</summary>
    public V3 Facing { get; set; }
    /// <summary>
    /// Half height and size: from the model's _MEDIUM box (<see cref="TacticalBattle.SetBox"/>), else the constructor
    /// defaults.
    /// </summary>
    public double HalfHeight { get; internal set; }
    /// <summary>Size of the unit footprint.</summary>
    public double Size { get; internal set; }
    /// <summary>
    /// The _MEDIUM model box extents (dx, dy, dz; used by the follow camera and the selection box); before
    /// <see cref="TacticalBattle.SetBox"/> Inferred (size, 2 * half height, size).
    /// </summary>
    public V3 Box { get; internal set; }
    /// <summary>Turn rate (x component of (r, 0, 0), rad/s), set once at construction.</summary>
    public double TurnRate { get; internal set; }
    /// <summary>TractorBeamPower (capital ships).</summary>
    internal double TractorPower;
    /// <summary>The units holding this one in a tractor beam (a dead or withdrawn holder stays, as read).</summary>
    internal List<TacticalUnit> Holders { get; } = [];
    /// <summary>Desired facing (the last result of the facing step).</summary>
    public V3 DesiredFacing { get; internal set; }
    /// <summary>Desired vector (the last result of the desired-vector step).</summary>
    public V3 Desired { get; internal set; }
    /// <summary>Velocity (units per second).</summary>
    public V3 Velocity { get; internal set; }
    /// <summary>Floor and ceiling of the last frame update.</summary>
    internal double Floor;
    /// <summary>Floor and ceiling of the last frame update.</summary>
    internal double Ceiling;
    /// <summary>Blocked in the last frame update.</summary>
    internal bool Blocked;
    /// <summary>Sidestep time (world clock) and override index.</summary>
    internal double SideTimer;
    internal int OverrideIndex;
    /// <summary>Hyperspace timer (ms in state 7).</summary>
    internal double JumpTimer;
}

/// <summary>Formation navigator of a group: sphere, line or fighter.</summary>
internal sealed class Navigator
{
    /// <summary>Creates a navigator founded by a unit key; the key decides the initial heading.</summary>
    // Inferred: keys >= 1000000 = side index 1.
    public Navigator(TacticalFormation kind, int founderKey) =>
        (Kind, Heading) = (kind, founderKey < 1000000 ? new V3(0, 0, 1) : new V3(0, 0, -1));
    /// <summary>The formation kind.</summary>
    public TacticalFormation Kind;
    /// <summary>Heading and desired heading.</summary>
    public V3 Heading;
    /// <summary>Heading and desired heading.</summary>
    public V3 Desired;
    /// <summary>Nav point, the previous turn's nav point, its velocity, last move direction.</summary>
    public V3 Point;
    /// <summary>Nav point, the previous turn's nav point, its velocity, last move direction.</summary>
    public V3 Previous;
    /// <summary>Nav point, the previous turn's nav point, its velocity, last move direction.</summary>
    public V3 Velocity;
    /// <summary>Nav point, the previous turn's nav point, its velocity, last move direction.</summary>
    public V3 LastMove;
    /// <summary>Turn-rate vector (its length is the turn rate of the formation).</summary>
    public V3 TurnRate;
    /// <summary>Slot records and override records (sidesteps): offset per member.</summary>
    public readonly Dictionary<TacticalUnit, V3> Slots = [];
    /// <summary>Slot records and override records (sidesteps): offset per member.</summary>
    public readonly Dictionary<TacticalUnit, V3> Overrides = [];
    /// <summary>The unit leading the formation.</summary>
    public TacticalUnit? Leader;
    /// <summary>Group speed, member count, largest count seen, stuck counter, slot spacing.</summary>
    public double GroupSpeed;
    /// <summary>Group speed, member count, largest count seen, stuck counter, slot spacing.</summary>
    public double Spacing = 12.0;
    /// <summary>Member count, largest count seen and stuck counter.</summary>
    public int Count;
    /// <summary>Member count, largest count seen and stuck counter.</summary>
    public int MaxCount;
    /// <summary>Member count, largest count seen and stuck counter.</summary>
    public int Stuck;

    /// <summary>Slot offset of a member (none: 0).</summary>
    public V3 Slot(TacticalUnit u) => Slots.TryGetValue(u, out V3 o) ? o : V3.Zero;

    /// <summary>Rotation of every slot and override offset about y.</summary>
    public void Rotate(double theta)
    {
        foreach (TacticalUnit? k in Slots.Keys.ToList())
        {
            Slots[k] = Slots[k].RotateY(theta);
        }

        foreach (TacticalUnit? k in Overrides.Keys.ToList())
        {
            Overrides[k] = Overrides[k].RotateY(theta);
        }
    }
}

/// <summary>Range object of a group: mode 1 or mode 2 = the weapon band.</summary>
internal sealed class RangeBand(TacticalTactic mode)
{
    /// <summary>The tactic the band belongs to.</summary>
    public TacticalTactic Mode { get; } = mode;
    /// <summary>Distance, band low and high, value.</summary>
    public double Distance = 5.0;
    /// <summary>Distance, band low and high, value.</summary>
    public double Lo;
    /// <summary>Distance, band low and high, value.</summary>
    public double Hi = 5.0;
    /// <summary>Distance, band low and high, value.</summary>
    public double Value;
}

/// <summary>Tactical group part: navigation, nav points and movement state.</summary>
public sealed partial class TacticalGroup
{
    internal Navigator? Nav;
    /// <summary>Simulation nav-point list (nav objects; their position).</summary>
    internal List<TacticalNavPoint> NavPoints { get; } = [];
    /// <summary>The nav points of the group in order.</summary>
    public IReadOnlyList<TacticalNavPoint> Waypoints => NavPoints;
    /// <summary>The formation anchor (the navigator's nav point).</summary>
    public V3 NavPoint => Nav?.Point ?? V3.Zero;
    /// <summary>Formation: sphere, line or fighter.</summary>
    public TacticalFormation Formation => Nav?.Kind ?? TacticalFormation.None;
    /// <summary>Requested and applied acceleration mode (stand off at creation).</summary>
    internal TacticalTactic RequestedMode = TacticalTactic.StandOff;
    /// <summary>Requested and applied acceleration mode (stand off at creation).</summary>
    internal TacticalTactic AppliedMode = TacticalTactic.StandOff;
    // Inferred: the stand-off object at creation (both modes stand off).
    internal RangeBand Range = new(TacticalTactic.StandOff);
    /// <summary>
    /// Remote-group flag (the single-player registration writes 0), and the target-lost notification flag.
    /// </summary>
    internal bool Hold;
    /// <summary>
    /// Remote-group flag (the single-player registration writes 0), and the target-lost notification flag.
    /// </summary>
    internal bool Notified;
    /// <summary>Fighter group orbit angle.</summary>
    internal double Orbit;
}

/// <summary>Tactical battle part: unit kinematics, frame update and spatial trees.</summary>
public sealed partial class TacticalBattle
{
    /// <summary>
    /// Unit sizes before the model box: capital ship half height 3.0, size 3.6 (19.0 for the Star Destroyer type);
    /// fighter 0.3 / 1.2.
    /// </summary>
    void Kinematics(GameState game, TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        // Inferred.
        t.Key = u.Key + 1000000 * u.Side;
        bool ssd = u.Type == TacticalUnitType.CapitalShip && u.TypeIndex == StarDestroyerTypeIndex;
        (t.HalfHeight, t.Size) = u.Type == TacticalUnitType.Fighter ? (0.3, 1.2) : (3.0, ssd ? 19.0 : 3.6);
        t.Box = new V3(t.Size, 2 * t.HalfHeight, t.Size);
        if (u.Type == TacticalUnitType.CapitalShip)
        {
            double Sd(Data.Dat.SdField field) => game.Definitions.Resolve(u.Object.Type) is { } r
                ? Data.Dat.SdFields.GetOrZero(r, field) : 0;
            (t.TractorPower, t.TractorRange, t.DamageControl) =
                (Sd(Data.Dat.SdField.TractorBeamPower), Sd(Data.Dat.SdField.TractorBeamRange),
                Sd(Data.Dat.SdField.DamageControl));
            // Without WeaponCH.
            t.CritTotal = u.SpeedCh + u.ShieldCh + u.HyperCh + u.TractorCh;
        }
        // Turn rate: M evaluated once with the bonus 1.0 (Inferred: the officer records are registered after the ship's
        // ctor).
        double m = Maneuverability(t, 1.0);
        t.TurnRate = m > 1 ? m * Math.PI / 18 : Math.PI / 12;
        if (ssd)
        {
            t.TurnRate = Math.Min(t.TurnRate, Math.PI / 60);
        }
    }

    /// <summary>
    /// The model box at battle start (GetBox of mesh id + 1): half height max(0.5 * dy, 0.5), size
    /// max(sqrt(dx^2 + dz^2), 0.5). The front end calls it with the _MEDIUM mesh's extents before the first frame.
    /// </summary>
    public void SetBox(TacticalUnit t, double dx, double dy, double dz) =>
        (t.HalfHeight, t.Size, t.Box) =
        (Math.Max(0.5 * Math.Abs(dy), 0.5), Math.Max(Math.Sqrt(dx * dx + dz * dz), 0.5),
        new V3(Math.Abs(dx), Math.Abs(dy), Math.Abs(dz)));

    /// <summary>Unit active: state 2, 4 or 6.</summary>
    static bool IsActive(BattleEngine.Unit? u)
        => u is { State: TacticalUnitState.Active or TacticalUnitState.Recovering or TacticalUnitState.JumpOrdered };

    /// <summary>
    /// Admiral bonus A: the side's admiral value while the admiral's ship is active (2, 4 or 6), else 1.0.
    /// </summary>
    double Admiral(int side) => IsActive(Sides[side].AdmiralShip) ? Sides[side].AdmiralValue : 1.0;

    /// <summary>Commander bonus C: the side's commander value while the commander's ship is active, else 1.0.</summary>
    double Commander(int side) => IsActive(Sides[side].CommanderShip) ? Sides[side].Commander : 1.0;

    /// <summary>
    /// Speed: 0 while the engines are down (engine-down value not zero); else
    /// v = bonus + base speed, speed = v - (v * 0.25 * SpeedCH + drag), 0 unless &gt; 0. Drag = sum over the holders of
    /// max(0, P * hf - P * 0.25 * TractorCH).
    /// </summary>
    public double Speed(TacticalUnit t) => Speed(t, t.Fighter ? Commander(t.Side) : Admiral(t.Side));

    double Speed(TacticalUnit t, double bonus)
    {
        BattleEngine.Unit u = t.U;
        if (u.EngineDown != 0)
        {
            return 0;
        }

        double drag = 0;
        foreach (TacticalUnit h in t.Holders)
        {
            // No state test on the holders.
            drag += TractorPowerOf(h);
        }

        double v = bonus + u.BaseSpeed;
        double speed = v - (v * 0.25 * u.SpeedCh + drag);
        return speed > 0 ? speed : 0;
    }

    /// <summary>
    /// Maneuverability: 1.0 at speed 0; capital ship min(9, A + SD Maneuverability), fighter
    /// min(9, SD Maneuverability + 1) (the commander bonus is computed and discarded).
    /// </summary>
    public double Maneuverability(TacticalUnit t)
        => Maneuverability(t, t.Fighter ? Commander(t.Side) : Admiral(t.Side));

    double Maneuverability(TacticalUnit t, double bonus) =>
        Speed(t, bonus) == 0 ? 1.0 : Math.Min(9, t.U.Maneuverability + (t.Fighter ? 1 : bonus));

    /// <summary>Can jump: hyperdrive count - hyperdrive crits &gt; 0 and speed != 0.</summary>
    public bool CanJump(TacticalUnit t) => t.U.Hyperdrives - t.U.HyperCh > 0 && Speed(t) != 0;
}
