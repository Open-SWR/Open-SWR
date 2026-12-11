namespace OpenSWR.Sim;

/// <summary>Tactical battle part: movers, turn function and the range band of a group.</summary>
public sealed partial class TacticalBattle
{
    // Movers and the turn function.

    /// <summary>
    /// Turn: sign -1 when h.x*d.z - h.z*d.x + h.y*d.y &lt; 0; f = R * dt / (angle * 1000); f &lt; 1 then h rotated
    /// about y by theta = sign * f * angle and renormalised; else h := d, theta = sign * angle.
    /// </summary>
    internal static (V3 H, double Theta) TurnStep(V3 h, V3 d, double angle, double rate, double dt)
    {
        double sign = h.X * d.Z - h.Z * d.X + h.Y * d.Y < 0 ? -1 : 1;
        double f = rate * dt / (angle * 1000);
        if (f < 1)
        {
            double theta = sign * f * angle;
            return (h.RotateY(theta).Normalised(), theta);
        }
        return (d, sign * angle);
    }

    static double Angle(V3 a, V3 b) => Math.Acos(Math.Clamp(a.Dot(b), -1, 1));

    /// <summary>The kind's mover (line, sphere, fighter): true while moving, false on arrival.</summary>
    internal static bool Move(Navigator n, V3 p, double dt, double r)
    {
        if (n.Kind == TacticalFormation.Fighter)
        {
            return FighterMove(n, p, dt, r);
        }

        bool moving = PointMove(n, p, dt, r);
        if (n.Kind == TacticalFormation.Line)
        {
            LineHeading(n, dt);
        }
        else
        {
            SphereHeading(n, dt);
        }

        return moving;
    }

    /// <summary>
    /// Line / sphere nav-point motion: s = 0.95 * group speed, y at 0.4 of it; arrival within r stops the nav point.
    /// </summary>
    static bool PointMove(Navigator n, V3 p, double dt, double r)
    {
        double s = 0.95 * n.GroupSpeed;
        V3 d = p - n.Point;
        if (!d.IsZero && d.Length > r)
        {
            V3 u = d.Normalised();
            n.Velocity = new V3(u.X * s, u.Y * s * 0.4, u.Z * s);
            n.Point += n.Velocity * (dt * 0.001);
            n.LastMove = u;
            return true;
        }
        n.Velocity = V3.Zero;
        return false;
    }

    /// <summary>
    /// Line heading step: if desired x and z are both 0, desired := heading; else both normalised, a negative dot
    /// reverses the heading at once, an angle >= pi/12 turns the formation (offsets rotate with it); no turn and a
    /// stopped nav point gives velocity := (0, 1, 0) (as read).
    /// </summary>
    static void LineHeading(Navigator n, double dt)
    {
        if (n.Desired.X == 0 && n.Desired.Z == 0)
        { n.Desired = n.Heading; return; }
        n.Heading = n.Heading.Normalised();
        n.Desired = n.Desired.Normalised();
        if (n.Heading.Dot(n.Desired) < 0)
        {
            n.Heading = -n.Heading;
        }

        double angle = Angle(n.Heading, n.Desired);
        if (angle != 0 && angle >= Math.PI / 12)
        {
            TurnFormation(n, angle, dt);
        }
        else if (n.Velocity.IsZero)
        {
            n.Velocity = new V3(0, 1, 0);
        }
    }

    /// <summary>
    /// Sphere heading step: desired := the last move direction with y := 0 (zero: the heading; still zero: the first
    /// member's side forward; no member: (0, 0, 1)); a negative dot negates the heading's x and z and recomputes it;
    /// always turns.
    /// </summary>
    static void SphereHeading(Navigator n, double dt)
    {
        V3 Desired()
        {
            V3 d = n.LastMove with { Y = 0 };
            if (d.IsZero)
            {
                d = n.Heading;
            }

            if (d.IsZero)
            {
                d = n.Leader is { } l ? Forward(l.Side) : new V3(0, 0, 1);
            }

            return d.Normalised();
        }
        n.Desired = Desired();
        if (n.Heading.Dot(n.Desired) < 0)
        {
            n.Heading = new V3(-n.Heading.X, n.Heading.Y, -n.Heading.Z);
            n.Desired = Desired();
        }
        TurnFormation(n, Angle(n.Heading, n.Desired), dt);
    }

    /// <summary>
    /// One turn step of the formation at the turn-rate length; slot and override offsets rotate by the same angle.
    /// </summary>
    static void TurnFormation(Navigator n, double angle, double dt)
    {
        (n.Heading, double theta) = TurnStep(n.Heading, n.Desired, angle, n.TurnRate.Length, dt);
        n.Rotate(theta);
    }

    /// <summary>
    /// Fighter mover: s = group speed, full 3-D; last move vector := d (not normalised); no heading step.
    /// </summary>
    static bool FighterMove(Navigator n, V3 p, double dt, double r)
    {
        double s = n.GroupSpeed;
        V3 d = p - n.Point;
        if (!d.IsZero && d.Length > r)
        {
            V3 u = d.Normalised();
            n.Point += u * (s * dt * 0.001);
            n.Velocity = u * s;
            n.LastMove = d;
            return true;
        }
        n.Velocity = V3.Zero;
        return false;
    }

    // Range band.

    /// <summary>
    /// Group range band per turn: mode 1 band [0, 2.5]; mode 2 = the weapon band: own members' intervals
    /// against the current target (positive) and the target's against the first member (negative), split into pieces; A
    /// from the pieces beyond the target's max range, best = the largest value among the pieces within the own max
    /// range (ties: the later).
    /// </summary>
    internal void UpdateBand(TacticalGroup g)
    {
        RangeBand r = g.Range;
        if (r.Mode == TacticalTactic.Surround)
        { (r.Lo, r.Hi) = (0, 2.5); return; }
        (r.Lo, r.Hi, r.Value, r.Distance) = (0, 0, 0, 5.0);
        if (Current(g) is not { } target || g.Members.Count == 0)
        {
            return;
        }

        List<(double Lo, double Hi, double V)> pieces = Pieces(g, target, out double rt, out double rm);
        double a = 0;
        (double Lo, double Hi, double V)? best = null;
        foreach ((double Lo, double Hi, double V) p in pieces)
        {
            if (p.Hi >= a && p.Hi > rt)
            {
                a = p.Hi - rt;
            }

            if (p.Hi <= rm && (best is null || p.V >= best.Value.V))
            {
                best = p;
            }
        }
        if (a > 0)
        {
            r.Distance = a;
            if (best is { } b)
            {
                (r.Lo, r.Hi, r.Value) = b;
            }
        }
        else if (best is { } b)
        {
            (r.Distance, r.Lo, r.Hi) = (b.Lo + (b.Hi - b.Lo) / 3, b.Lo, b.Hi);
        }

        if (rm == 0)
        {
            (r.Distance, r.Lo, r.Hi) = (Math.Max(rt * 1.2, 10), Math.Max(rt * 1.2, 10), 999999);
        }

        if (r.Hi == 0)
        {
            r.Hi = 10.0;
        }

        r.Lo = Math.Max(r.Lo, 5.0);
    }

    /// <summary>The interval pieces of the weapon band: [lo, hi] with the net value; RT, Rm.</summary>
    internal List<(double Lo, double Hi, double V)> Pieces(TacticalGroup g, TacticalUnit target, out double rt,
        out double rm)
    {
        var list = new List<(double Hi, double V)>();
        rt = BattleEngine.MaxRange(target.U);
        rm = 0;
        foreach (TacticalUnit m in g.Members)
        {
            Intervals(m, target, 1, list);
            rm = Math.Max(rm, BattleEngine.MaxRange(m.U));
        }
        Intervals(target, g.Members[0], -1, list);
        // An entry with hi <= lo is dropped.
        list.RemoveAll(e => e.Hi <= 0);
        var pieces = new List<(double, double, double)>();
        double lo = 0;
        foreach (double hi in list.Select(e => e.Hi).Distinct().Order())
        {
            pieces.Add((lo, hi, list.Where(e => e.Hi >= hi).Sum(e => e.V)));
            lo = hi;
        }
        return pieces;
    }

    /// <summary>
    /// Intervals of U against X: U's arc choice for X's type (4 means none); per weapon with count &gt; 0 in that arc
    /// ([0, range], insertion ion, turbolaser, laser): count * W(U) * base * (X ship ? vs-ship : vs-fighter).
    /// </summary>
    static void Intervals(TacticalUnit u, TacticalUnit x, double sign, List<(double Hi, double V)> list)
    {
        bool ship = !x.Fighter;
        int a = BattleEngine.Arc(u.U, ship);
        if (a == BattleEngine.NoArc)
        {
            return;
        }

        double w = BattleEngine.WeaponRate(u.U);
        void Add(double count, double range, double factor)
        {
            if (count > 0)
            {
                list.Add((range, sign * count * w * BattleEngine.Base * factor));
            }
        }
        Add(u.U.Arcs[a, 1], u.U.IonRange, ship ? 1.0 : 0.5);
        Add(u.U.Arcs[a, 2], u.U.TlRange, ship ? 1.0 : 0.5);
        Add(u.U.Arcs[a, 0], u.U.LaserRange, ship ? BattleEngine.LaserVsShip : 1.0);
    }

    /// <summary>
    /// FORMATION_ACCELERATE request: the requested mode := mode at once and the set-mode message; the range object, the
    /// applied mode and a task force's formation follow at its dispatch.
    /// </summary>
    void RequestMode(TacticalGroup g, TacticalTactic mode)
    {
        g.RequestedMode = mode;
        Post(Stamp, TacticalMessage.SetMode, () => Accelerate(g, mode));
    }

    /// <summary>
    /// Set-mode message: a new range object of the mode, applied mode := mode; a task force changes formation (1 to
    /// sphere, 2 to line; Inferred: only when different).
    /// </summary>
    void Accelerate(TacticalGroup g, TacticalTactic mode)
    {
        if (!_groups.Contains(g))
        {
            return;
        }

        g.Range = new RangeBand(mode);
        g.AppliedMode = mode;
        if (!g.Fighters && g.Nav is { } n
            && n.Kind != (mode == TacticalTactic.Surround ? TacticalFormation.Sphere : TacticalFormation.Line))
        {
            ChangeFormation(g, mode == TacticalTactic.Surround ? TacticalFormation.Sphere : TacticalFormation.Line);
        }
    }
}
