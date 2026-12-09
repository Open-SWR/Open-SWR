namespace OpenSWR.Sim;

/// <summary>Tactical battle part: group per-frame update.</summary>
public sealed partial class TacticalBattle
{
    // Group per frame.

    /// <summary>
    /// Task force per frame: withdraw (mission 3); else the first nav point (mover r = 1, removed on
    /// arrival); else the first target unless on hold (mission 11): stop inside the band (lo &lt;= L + 2 &lt;= hi);
    /// outside in mode 2 too close, hold while the target's group targets one of ours, else back off along -forward *
    /// lo * 1.1, and the computer side's groups of more than 7 switch to mode 1; then the mover toward nav + v * d (r =
    /// 2).
    /// </summary>
    void TaskForceFrame(TacticalGroup g, double dt)
    {
        Navigator n = g.Nav!;
        if (g.Mission == TacticalMissionNumber.Withdraw)
        { WithdrawFrame(g, dt); return; }
        if (g.NavPoints.Count > 0)
        {
            TacticalNavPoint np = g.NavPoints[0];
            n.Desired = (np.Position - n.Point).Normalised();
            if (!Move(n, np.Position, dt, 1))
            {
                Reached(g, np);
            }

            return;
        }
        if (Current(g) is not { } target || g.Mission == TacticalMissionNumber.Stop)
        {
            return;
        }

        if (!target.Active && !g.Notified)
        {
            // One-time notification; movement goes on.
            TargetLost(g, target);
        }

        V3 fwd = Forward(g.Side);
        V3 v = target.Position - n.Point;
        if (v.IsZero)
        { n.Desired = fwd; v = fwd * -5; }
        else
        {
            n.Desired = v.Normalised();
        }

        double l = v.Length;
        RangeBand r = g.Range;
        if (r.Lo <= l + 2 && l + 2 <= r.Hi)
        { n.Velocity = V3.Zero; return; }
        if (g.AppliedMode == TacticalTactic.StandOff)
        {
            if (l < r.Lo)
            {
                if (target.Group is { } tg && Current(tg) is { } tt && g.Members.Contains(tt))
                { n.Velocity = V3.Zero; return; }
                v = fwd * (r.Lo * -1.1);
            }
            if (g.RequestedMode == TacticalTactic.StandOff && Computer[g.Side] && g.Members.Count > BattleEngine.SplitAbove)
            {
                RequestMode(g, TacticalTactic.Surround);
            }
        }
        int c = g.Members.Count;
        double d = g.AppliedMode == TacticalTactic.Surround ? r.Distance
            : Math.Max(2.0, r.Lo + (c < 3 ? 0.5 : c < 6 ? 0.75 : 0.9) * (r.Hi - r.Lo));
        Move(n, n.Point + v.Normalised() * d, dt, 2.0);
    }

    /// <summary>
    /// Fighter group per frame: withdraw (mission 3); mission 6 (Death Star run: TacticalDeathStar.cs); nav points with
    /// the fighter mover (r = 1, the nav point set exactly to the waypoint on arrival; an emptied list falls through);
    /// else the first target unless on hold or the notification flag set (target found dead: no movement until the
    /// remove-target or replace-targets message): the mover toward nav + v * distance without band test (r = 2),
    /// arrived: orbit the target at 36 deg/s (side index 1 negates the stored angle every frame, as read).
    /// </summary>
    void FighterGroupFrame(TacticalGroup g, double dt)
    {
        Navigator n = g.Nav!;
        if (g.Mission == TacticalMissionNumber.Withdraw)
        { WithdrawFrame(g, dt); return; }
        if (g.Mission == TacticalMissionNumber.AttackDeathStar)
        { RunFrame(g, dt); return; }
        if (g.NavPoints.Count > 0)
        {
            TacticalNavPoint np = g.NavPoints[0];
            n.Desired = (np.Position - n.Point).Normalised();
            if (FighterMove(n, np.Position, dt, 1))
            {
                return;
            }

            n.Point = np.Position;
            Reached(g, np);
            if (g.NavPoints.Count > 0)
            {
                // The list empty after it falls through into the target step.
                return;
            }
        }
        if (Current(g) is not { } target || g.Mission == TacticalMissionNumber.Stop)
        {
            return;
        }

        if (g.Notified)
        {
            // Notification flag set: no movement until the remove-target or replace-targets message clears it.
            return;
        }

        if (!target.Active)
        {
            // The movement below runs for this one frame.
            TargetLost(g, target);
        }

        V3 v = target.Position - n.Point;
        if (v.IsZero)
        {
            v = Forward(g.Side);
        }

        n.Desired = v.Normalised();
        if (FighterMove(n, n.Point + v.Normalised() * g.Range.Distance, dt, 2.0))
        {
            return;
        }

        g.Orbit += dt * Math.PI * 0.0002;
        if (g.Orbit >= 2 * Math.PI)
        {
            g.Orbit -= 2 * Math.PI;
        }

        if (g.Side == 1)
        {
            g.Orbit = -g.Orbit;
        }

        double rho = Math.Max(target.Size * 2.4, 1.5);
        double th = g.Orbit;
        n.Point = target.Position
            + new V3(rho * (Math.Cos(th) - Math.Sin(th)), rho / 2, rho * (Math.Cos(th) + Math.Sin(th)));
    }

    /// <summary>
    /// A reached nav point leaves the UI list (when present) and the simulation list at once, without a message (the
    /// original's handler there is an empty stub); leaving both: the reached voice.
    /// </summary>
    void Reached(TacticalGroup g, TacticalNavPoint p)
    {
        bool ui = g.UiNavList.Remove(p);
        if (g.NavPoints.Remove(p) && ui)
        {
            ReachedVoice(g);
        }
    }

    /// <summary>
    /// Withdraw movement: heading := desired := -forward; the nav point moves to the own start line (z = W * heading.z
    /// * 0.5, r = 1); arrived and the side's countdown &lt;= 0: the first member (task force) or every member (fighter
    /// group) that is active, can jump, within 8.0 of the line and not in state 6 / 7 / 8 faces the heading, state 6,
    /// jump-start message.
    /// </summary>
    void WithdrawFrame(TacticalGroup g, double dt)
    {
        Navigator n = g.Nav!;
        V3 fwd = Forward(g.Side);
        n.Heading = n.Desired = -fwd;
        double edge = Size * n.Heading.Z * 0.5;
        if (Move(n, new V3(n.Point.X, n.Point.Y, edge), dt, 1))
        {
            return;
        }

        if (_countdown[g.Side] > 0)
        {
            return;
        }

        foreach (TacticalUnit? u in (g.Fighters ? g.Members : g.Members.Take(1)).ToList())
        {
            if (!u.Active || u.State is TacticalUnitState.JumpOrdered or TacticalUnitState.Accelerating
                or TacticalUnitState.InHyperspace || !CanJump(u) || (u.Position.Z - edge) * fwd.Z > 8.0)
            {
                continue;
            }

            u.Facing = u.DesiredFacing = n.Heading;
            // The tractor effect hook when held: the front end draws the loop from the holder list.
            u.U.State = TacticalUnitState.JumpOrdered;
            Post(Stamp, TacticalMessage.JumpStart, () => JumpOut(u));
        }
    }

    /// <summary>
    /// Jump-start message: active and can jump (re-tested) gives state 7 (hyperspace timer from 0); active but cannot
    /// jump gives the scuttle handler at once; not active gives nothing.
    /// </summary>
    void JumpOut(TacticalUnit u)
    {
        if (!u.Active)
        {
            return;
        }

        if (CanJump(u))
        {
            (u.U.State, u.JumpTimer) = (TacticalUnitState.Accelerating, 0);
            // First jump frame.
            Sounds.Add(u.Fighter ? TacticalEffectSound.FighterJumpOut : TacticalEffectSound.CapitalJumpOut);
        }
        else
        {
            Scuttle(u);
        }
    }

    /// <summary>
    /// State 7 per frame: facing := -forward, timer += dt up to 4000 ms; then state 8 and the retreat message (which
    /// leads to: out of its group, state 9; a carrier takes its launchable fighters along). The drawn push-back is
    /// presentation (the front end).
    /// </summary>
    void Hyperspace(TacticalUnit u, double dt)
    {
        u.Facing = -Forward(u.Side);
        u.JumpTimer = Math.Min(JumpMs, u.JumpTimer + dt);
        if (u.JumpTimer < JumpMs)
        {
            return;
        }

        u.U.State = TacticalUnitState.InHyperspace;
        Post(Stamp, TacticalMessage.Retreat, () => Retreat(u));
    }
}
