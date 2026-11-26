namespace OpenSWR.Sim;

/// <summary>Tactical battle part: unit frame updates and the orders that move.</summary>
public sealed partial class TacticalBattle
{
    // Unit frame updates.

    /// <summary>
    /// Desired vector: no group gives 0; mission 3 gives (0, 0, edge - z) (0 within 4.0 of the line); a fighter of
    /// a mission-2 group with a carrier whose hangar exists gives the hangar's point - position; else the override
    /// offset, or nav - slot - position (0 when its squared length &lt;= 1.0; a fighter's &lt;= 4.0 gives the nav-point
    /// velocity instead).
    /// </summary>
    internal V3 DesiredVector(TacticalUnit t)
    {
        if (t.Group is not { Nav: { } n } g)
        {
            return V3.Zero;
        }

        if (g.Mission == TacticalMissionNumber.Withdraw)
        {
            double edge = Forward(t.Side).Z * Size * -0.5;
            double dz = edge - t.Position.Z;
            return Math.Abs(dz) <= 4.0 ? V3.Zero : new V3(0, 0, dz);
        }
        if (t.Fighter)
        {
            // Simulation mission 2, a carrier key and its hangar (no alive test) gives
            // the hangar's point (a ship's launch / docking point, the scene's (-W/2, 0, 0)).
            if (g.Mission == TacticalMissionNumber.Recover && t.U.Carrier is { } c && FindHangar(c) is { } h)
            {
                return LaunchPoint(h) - t.Position;
            }

            V3 f = n.Point - n.Slot(t) - t.Position;
            return f.LengthSquared <= 4.0 ? n.Velocity : f;
        }
        if (n.Overrides.TryGetValue(t, out V3 o))
        {
            return o;
        }

        V3 v = n.Point - n.Slot(t) - t.Position;
        return v.LengthSquared <= 1.0 ? V3.Zero : v;
    }

    /// <summary>
    /// Desired facing of a capital ship: mission 3 gives -forward; v != 0 gives v; v = 0 gives the current facing
    /// unless the formation is settled (nav velocity 0, stuck >= 5) on a ship target: then broadside, the target
    /// direction turned about y by a * pi/2 (a = the arc choice against ships, 4 gives 0); y := 0, zero gives current
    /// facing, normalised.
    /// </summary>
    V3 ShipFacing(TacticalUnit t, V3 v)
    {
        TacticalGroup? g = t.Group;
        V3 d;
        if (g?.Mission == TacticalMissionNumber.Withdraw)
        {
            d = -Forward(t.Side);
        }
        else if (!v.IsZero)
        {
            d = v;
        }
        else if (g?.Nav is not { } n || Current(g) is not { } target || !n.Velocity.IsZero || n.Stuck < 5
            || target.Fighter)
        {
            d = t.Facing;
        }
        else
        {
            int a = BattleEngine.Arc(t.U, true);
            d = (target.Position - t.Position).RotateY((a == 4 ? 0 : a) * Math.PI / 2);
        }
        d = d with { Y = 0 };
        return d.IsZero ? t.Facing.Normalised() : d.Normalised();
    }

    /// <summary>
    /// Capital-ship frame update: speed e capped at the group speed; vertical avoidance (neighbours,
    /// key tie-break, half-gap rule, overlap restore); snap onto the slot; desired facing (broadside when settled);
    /// turn above pi/48; move along the facing at e * c (c = cos of the previous desired-facing error, >= 0);
    /// horizontal contact cancels the move.
    /// </summary>
    void ShipFrame(TacticalUnit t, double dt)
    {
        t.Blocked = false;
        double s = Speed(t);
        if (s == 0)
        {
            return;
        }

        double e = t.Group?.Nav is { } gn ? Math.Min(s, gn.GroupSpeed) : s;
        t.Floor = double.MinValue;
        t.Ceiling = double.MaxValue;
        V3 v = t.Desired = DesiredVector(t);
        bool blocked = false;
        var near = new List<TacticalUnit>();
        var vert = new Vertical();
        if (!v.IsZero)
        {
            near = Neighbours(t, e * dt * 0.001);
            vert = Classify(t, near);
            (t.Floor, t.Ceiling) = (vert.Floor, vert.Ceiling);
        }
        // 3. vertical step.
        double q = 0.4 * e * dt * 0.001;
        double y0 = t.Position.Y;
        double y = y0;
        double h = t.HalfHeight;
        if (vert.CV && vert.FV)
        {
            if (vert.Ceiling - vert.Floor < 2 * h)
            {
                blocked = true;
            }
            else
            {
                // As written: half the gap from 0, not from the floor.
                double m = (vert.Ceiling - vert.Floor) * 0.5 - y;
                y += Math.Sign(m) * Math.Min(Math.Abs(m), q);
            }
        }
        else if (vert.CV)
        {
            y -= Math.Min(y - vert.Ceiling, q);
        }
        else if (vert.FV)
        {
            y += Math.Min(vert.Floor - y, q);
        }
        else if (v.Y != 0)
        {
            double step = Math.Min(Math.Abs(v.Y), q);
            if (v.Y > 0 && vert.A)
            {
                step = Math.Min(step, vert.Ceiling - y);
            }

            if (v.Y < 0 && vert.B)
            {
                step = Math.Min(step, y - vert.Floor);
            }

            if (step == 0)
            {
                blocked = true;
            }
            else
            {
                y += Math.Sign(v.Y) * step;
            }
        }
        if (y != y0)
        {
            t.Position = t.Position with { Y = y };
            blocked = Overlaps(t, near);
            if (blocked)
            {
                t.Position = t.Position with { Y = y0 };
            }
        }
        // 4. forward factor from the previous frame's desired facing; the position noted.
        double c = Math.Max(0, t.Facing.X * t.DesiredFacing.X + t.Facing.Z * t.DesiredFacing.Z);
        V3 noted = t.Position;
        bool moved = false;
        // 5. snap onto the slot.
        var xz = new V3(v.X, 0, v.Z);
        if (!xz.IsZero && xz.Length <= e * dt * 0.001 && c >= 0.707)
        {
            t.Position += xz;
            moved = true;
            v = t.Desired = DesiredVector(t);
        }
        // 6. desired facing, 7. turn (none within pi/48; the constant is pi * 0.0208333).
        t.DesiredFacing = ShipFacing(t, v);
        double angle = Angle(t.Facing, t.DesiredFacing);
        if (dt != 0 && angle > Math.PI * 0.0208333)
        {
            t.Facing = TurnStep(t.Facing, t.DesiredFacing, angle, t.TurnRate, dt).H;
        }
        // 8. move along the facing (the velocity is kept when this is skipped).
        if (c != 0 && !t.Desired.IsZero)
        {
            t.Velocity = new V3(t.Facing.X * e * c, 0, t.Facing.Z * e * c);
            t.Position += t.Velocity * (dt * 0.001);
            moved = true;
        }
        // 9. horizontal contact cancels the frame's move (blocked stays).
        if (moved && Overlaps(t, near))
        {
            t.Position = noted;
        }

        t.Blocked = blocked;
    }

    /// <summary>
    /// Fighter frame update: desired facing (v, the target, the group heading, side forward) in 3-D; the
    /// turn without minimum angle (yaw by f * the horizontal angle, Inferred, y eased by f); c = 3-D dot >= 0.25;
    /// vertical correction against capital ships only; velocity = facing * speed * c (no group cap, no snap, no overlap
    /// restore).
    /// </summary>
    void FighterFrame(TacticalUnit t, double dt)
    {
        t.Floor = double.MinValue;
        t.Ceiling = double.MaxValue;
        V3 v = t.Desired = DesiredVector(t);
        if (v.IsZero && t.Group?.Mission == TacticalMissionNumber.Withdraw)
        {
            return;
        }

        V3 fallback = t.Group?.Nav is { } gn && !gn.Heading.IsZero ? gn.Heading : Forward(t.Side);
        V3 d = !v.IsZero ? v : t.Group is { } g && Current(g) is { } target ? target.Position - t.Position : fallback;
        if (d.IsZero)
        {
            d = fallback;
        }

        t.DesiredFacing = d = d.Normalised();
        double speed = Speed(t);
        double angle = Angle(t.Facing, d);
        if (speed != 0 && angle != 0 && dt != 0)
        {
            double f = t.TurnRate * dt / (angle * 1000);
            if (f < 1)
            {
                V3 h = t.Facing;
                double hl = Math.Sqrt(h.X * h.X + h.Z * h.Z);
                double dl = Math.Sqrt(d.X * d.X + d.Z * d.Z);
                double yaw = hl == 0 || dl == 0 ? 0 : Math.Acos(Math.Clamp((h.X * d.X + h.Z * d.Z) / (hl * dl), -1, 1));
                double sign = d.X * -h.Z + d.Z * h.X < 0 ? -1 : 1;
                V3 r = h.RotateY(sign * f * yaw);
                t.Facing = (r with { Y = r.Y + (d.Y - r.Y) * f }).Normalised();
            }
            else
            {
                t.Facing = d;
            }
        }
        double c = Math.Max(0.25, t.Facing.Dot(d));
        Vertical vert = Classify(t, Neighbours(t, speed * c * dt * 0.001));
        (t.Floor, t.Ceiling) = (vert.Floor, vert.Ceiling);
        double rate = 0.4 * speed * dt * 0.001;
        double y = t.Position.Y;
        if (vert.CV && vert.FV)
        {
            if (vert.Ceiling - vert.Floor >= 2 * t.HalfHeight)
            {
                double m = (vert.Ceiling - vert.Floor) * 0.5 - y;
                y += Math.Sign(m) * Math.Min(Math.Abs(m), rate);
            }
        }
        else if (vert.CV)
        {
            y -= Math.Min(y - vert.Ceiling, rate);
        }
        else if (vert.FV)
        {
            y += Math.Min(vert.Floor - y, rate);
        }

        t.Velocity = t.Facing * (speed * c);
        t.Position = (t.Position with { Y = y }) + t.Velocity * (dt * 0.001);
    }

    // Orders that move.

    /// <summary>Type index of the SD class (its default size is 19.0 instead of 3.6).</summary>
    const int StarDestroyerTypeIndex = 21;

    /// <summary>
    /// Set-nav-point message (payload group, x, y, z) through the message queue: the nav point := (x, y, z) at once
    /// when it runs. No UI path posts it.
    /// </summary>
    public bool OrderPoint(TacticalGroup g, V3 p)
    {
        if (Done || !_groups.Contains(g))
        {
            return false;
        }

        Post(Stamp, TacticalMessage.SetNavPoint,
            () => { if (_groups.Contains(g) && g.Nav is not null) { g.Nav.Point = p; } });
        return true;
    }

    /// <summary>
    /// Set-formation message through the queue: the group's formation changes when it runs (a fighter formation with a
    /// fighter leader, else line).
    /// </summary>
    public bool OrderFormation(TacticalGroup g, TacticalFormation kind)
    {
        if (Done || !_groups.Contains(g))
        {
            return false;
        }

        Post(Stamp, TacticalMessage.SetFormation, () => ChangeFormation(g, kind));
        return true;
    }

    /// <summary>Set-mode message (acceleration mode): the request sets the requested mode at once.</summary>
    public bool OrderMode(TacticalGroup g, TacticalTactic mode)
    {
        if (Done || !_groups.Contains(g))
        {
            return false;
        }

        RequestMode(g, mode);
        return true;
    }
}
