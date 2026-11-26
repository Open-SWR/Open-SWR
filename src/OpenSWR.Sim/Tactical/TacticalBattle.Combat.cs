namespace OpenSWR.Sim;

/// <summary>Tactical battle part: fire, hits, end test and result.</summary>
public sealed partial class TacticalBattle
{
    // Fire.

    /// <summary>One arc's three shot slots: (value, target) for turbolaser, laser and ion.</summary>
    sealed class Slots
    {
        /// <summary>Value per shot slot of the arc, for turbolaser, laser and ion.</summary>
        public readonly double[] Tl = new double[4];
        /// <summary>Value per shot slot of the arc, for turbolaser, laser and ion.</summary>
        public readonly double[] Laser = new double[4];
        /// <summary>Value per shot slot of the arc, for turbolaser, laser and ion.</summary>
        public readonly double[] Ion = new double[4];
        /// <summary>Target per shot slot of the arc, for turbolaser, laser and ion.</summary>
        public readonly TacticalUnit?[] TlT = new TacticalUnit?[4], LaserT = new TacticalUnit?[4],
            IonT = new TacticalUnit?[4];
    }

    static double Distance(TacticalUnit a, TacticalUnit b)
    {
        double dx = b.Position.X - a.Position.X;
        double dy = b.Position.Y - a.Position.Y;
        double dz = b.Position.Z - a.Position.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// Arc of a target: horizontal plane, the heading turned by +/- 45 deg; a fighter shooter (Inferred) gives arc 0.
    /// </summary>
    internal static int ArcOf(TacticalUnit a, TacticalUnit t)
    {
        if (a.Fighter)
        {
            return 0;
        }

        double dx = t.Position.X - a.Position.X;
        double dz = t.Position.Z - a.Position.Z;
        (double fx, double fz) = a.Heading;
        double c = Math.Cos(Math.PI / 4);
        double s = Math.Sin(Math.PI / 4);
        double A = dx * (fx * c - fz * s) + dz * (fz * c + fx * s);
        double B = dx * (fx * c + fz * s) + dz * (fz * c - fx * s);
        return A >= 0 ? (B >= 0 ? 0 : 3) : (B >= 0 ? 1 : 2);
    }

    // Weapon factor constants, read from the original bytes (single precision).
    const double Base = 0.26666668f;
    const double LaserVsShip = 0.167f;
    const double Torpedo = 0.53333336f;

    /// <summary>
    /// Fire decision: active, not jump-ordered, an arc ready; draw rand() % 3, only 0 goes on; the group's
    /// current target P (mission 1: no fire; no arc against P's type: stop) by an aimed shot, then, while r = 2 (also
    /// without P), the nearest-enemy list; opportunistic fire when the group is on mission 4 or (the unit
    /// has a laser and r = 2).
    /// </summary>
    void Fire(TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        if (!t.Active || u.State == TacticalUnitState.JumpOrdered || !u.Ready.Any(r => r))
        {
            return;
        }

        if (_between(0, 2) != 0)
        {
            return;
        }

        int r = 2;
        TacticalGroup? g = t.Group;
        if (g is not null)
        {
            if (g.Mission == TacticalMissionNumber.Escort)
            {
                return;
            }

            if (Current(g) is { } p)
            {
                if (BattleEngine.Arc(u, p.U.Type != TacticalUnitType.Fighter) == BattleEngine.NoArc)
                {
                    return;
                }

                r = Aimed(t, p);
            }
            foreach (TacticalUnit next in g.NearestList)
            {
                if (r != 2)
                {
                    break;
                }

                r = Aimed(t, next);
            }
        }
        // Tractor beam handling.
        Tractor(t, g is null ? null : Current(g));
        if (g is { Mission: TacticalMissionNumber.AttackFighters } || BattleEngine.HasLaser(u) && r == 2)
        {
            Opportunistic(t);
        }
    }

    /// <summary>Aimed shot at P, giving r: 1 arc not ready, 2 out of range, 3 nothing fired, 4 fired.</summary>
    int Aimed(TacticalUnit t, TacticalUnit p)
    {
        BattleEngine.Unit u = t.U;
        if (p.Fighter && !u.Ready[0])
        {
            return 1;
        }

        double d = Distance(t, p);
        if (d > BattleEngine.MaxRange(u))
        {
            return 2;
        }

        var slots = new Slots();
        int a = ArcOf(t, p);
        if (!u.Ready[a])
        {
            return 1;
        }

        bool ship = !p.Fighter;
        double laser = u.Arcs[a, 0];
        double ion = u.Arcs[a, 1];
        double tl = u.Arcs[a, 2];
        if (ion > 0 && d <= u.IonRange && p.U.Type == TacticalUnitType.CapitalShip)
        {
            (slots.Ion[a], slots.IonT[a]) = (ion * Base * 1.0, p);
        }

        if (tl > 0 && d <= u.TlRange)
        {
            (slots.Tl[a], slots.TlT[a]) = (tl * Base * (ship ? 1.0 : 0.5), p);
        }

        if (laser > 0 && d <= u.LaserRange)
        {
            (slots.Laser[a], slots.LaserT[a]) = (laser * (ship ? LaserVsShip : 1.0) * Base, p);
        }

        return Execute(t, slots) ? 4 : 3;
    }

    /// <summary>
    /// Opportunistic fire: the fire query over the fighter tree, then per candidate in its arc, when
    /// ready: turbolaser and laser slots with the anti-fighter factor, kept while the slot value is below the raw value
    /// (value = hull fraction * raw); no ion; then the execution.
    /// </summary>
    void Opportunistic(TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        List<TacticalUnit> candidates = FireQuery(t, BattleEngine.MaxRange(u));
        var slots = new Slots();
        double hf = u.HullMax > 0 ? u.Hull / u.HullMax : 0;
        foreach (TacticalUnit c in candidates)
        {
            int a = ArcOf(t, c);
            if (!u.Ready[a])
            {
                continue;
            }

            double d = Distance(t, c);
            double tl = u.Arcs[a, 2] * Base * 0.5;
            double laser = u.Arcs[a, 0] * 1.0 * Base;
            if (u.Arcs[a, 2] > 0 && d <= u.TlRange && slots.Tl[a] < tl)
            {
                (slots.Tl[a], slots.TlT[a]) = (hf * tl, c);
            }

            if (u.Arcs[a, 0] > 0 && d <= u.LaserRange && slots.Laser[a] < laser)
            {
                (slots.Laser[a], slots.LaserT[a]) = (hf * laser, c);
            }
        }
        Execute(t, slots);
    }

    /// <summary>
    /// Fire query: the fighter tree walked from the shooter's place first toward lower
    /// x, then toward higher x, each walk ending at the first entry whose |dx| exceeds the range; kept: active, not
    /// jump-ordered, the other side, |dy| and |dz| within the range.
    /// </summary>
    internal List<TacticalUnit> FireQuery(TacticalUnit t, double range) =>
        [.. Walk(t, true, x => Math.Abs(x.Position.X - t.Position.X) > range)
        .Where(x => x.Active && x.State != TacticalUnitState.JumpOrdered && x.Side != t.Side
            && Math.Abs(x.Position.Y - t.Position.Y) <= range && Math.Abs(x.Position.Z - t.Position.Z) <= range)];

    /// <summary>
    /// Fire execution: repeatedly the arc with the largest slot total (first on ties) fires ion, laser (+ a fighter's
    /// torpedo at an unshielded ship within torpedo range), turbolaser; each only with a value != 0, a target still
    /// active and the shooter not jump-ordered; display messages and hit messages with their stamps (T = the stamp
    /// base); energy -= the weapon count, ready := 0, the arc queued for recharge. Returns whether something fired.
    /// </summary>
    bool Execute(TacticalUnit t, Slots s)
    {
        BattleEngine.Unit u = t.U;
        bool fired = false;
        while (true)
        {
            int best = -1;
            double top = 0;
            for (int a = 0; a < 4; a++)
            {
                double total = s.Tl[a] + s.Laser[a] + s.Ion[a];
                if (total > top)
                {
                    (best, top) = (a, total);
                }
            }
            if (best < 0)
            {
                return fired;
            }

            int arc = best;
            int T = Stamp;
            bool Ok(TacticalUnit? x) => x is { Active: true } && u.State != TacticalUnitState.JumpOrdered;
            if (s.Ion[arc] != 0 && Ok(s.IonT[arc]))
            {
                (TacticalUnit p, double v) = (s.IonT[arc]!, s.Ion[arc]);
                Post(T + 1, TacticalMessage.IonShot, () => Show(TacticalMessage.IonShot, t, p, v));
                Post(T + 2, TacticalMessage.IonHit, () => { if (p.Active) { IonHit(p, v, t); } });
                Spend(arc, u.Arcs[arc, 1]);
            }
            if (s.Laser[arc] != 0 && Ok(s.LaserT[arc]))
            {
                (TacticalUnit p, double v) = (s.LaserT[arc]!, s.Laser[arc]);
                Post(T, TacticalMessage.LaserShot, () => Show(TacticalMessage.LaserShot, t, p, v));
                Post(T + 1, TacticalMessage.LaserHit,
                    () => { if (p.Active) { Hit(p, v, t, ratio: true, TacticalWeapon.Laser); } });
                double sf = p.ShieldMax > 0 ? p.Shield / p.ShieldMax : 0;
                if (t.Fighter && !p.Fighter && sf == 0 && Distance(t, p) <= u.TorpedoRange)
                {
                    double hf = u.HullMax > 0 ? u.Hull / u.HullMax : 0, torpedo = hf * u.Torpedo * Torpedo;
                    Post(T, TacticalMessage.TorpedoShot, () => Show(TacticalMessage.TorpedoShot, t, p, torpedo));
                    Post(T + 2, TacticalMessage.TorpedoHit,
                        () => { if (p.Active) { Hit(p, torpedo, t, ratio: false, TacticalWeapon.Torpedo); } });
                }
                Spend(arc, u.Arcs[arc, 0]);
            }
            if (s.Tl[arc] != 0 && Ok(s.TlT[arc]))
            {
                (TacticalUnit p, double v) = (s.TlT[arc]!, s.Tl[arc]);
                Post(T, TacticalMessage.TurbolaserShot, () => Show(TacticalMessage.TurbolaserShot, t, p, v));
                Post(T + 1, TacticalMessage.TurbolaserHit,
                    () => { if (p.Active) { Hit(p, v, t, ratio: true, TacticalWeapon.Turbolaser); } });
                Spend(arc, u.Arcs[arc, 2]);
            }
            (s.Tl[arc], s.Laser[arc], s.Ion[arc]) = (0, 0, 0);
        }

        void Spend(int arc, double count)
        {
            u.Energy[arc] -= count;
            u.Ready[arc] = false;
            Enqueue(u, arc);
            fired = true;
        }
    }

    /// <summary>
    /// Display handlers: nothing unless both units are active; then the shot
    /// sound (laser: capital ship 0, fighter 3 / 4 by side index; turbolaser and torpedo 1; ion: capital ship 2,
    /// fighter 5) and the bolt (<see cref="Shots"/>, drawn by the front end).
    /// </summary>
    void Show(TacticalMessage kind, TacticalUnit from, TacticalUnit to, double value)
    {
        if (!from.Active || !to.Active)
        {
            return;
        }

        Sounds.Add(kind switch
        {
            TacticalMessage.LaserShot => from.Fighter ? TacticalEffectSound.LaserFighter + from.Side
            : TacticalEffectSound.LaserCapital,
            TacticalMessage.IonShot => from.Fighter ? TacticalEffectSound.IonFighter : TacticalEffectSound.IonCapital,
            _ => TacticalEffectSound.TurbolaserShot,
        });
        Shots.Add(new TacticalShot(Turn, kind, from, to, value));
    }

    // Hits.

    /// <summary>
    /// Ratio of a fighter target: target / shooter maneuverability, at least 0.1; if the shooter is gone (Inferred:
    /// dead or withdrawn) it is the target's maneuverability alone.
    /// </summary>
    double Ratio(TacticalUnit p, TacticalUnit shooter)
    {
        double ta = Maneuverability(p);
        if (shooter.State is TacticalUnitState.Withdrawn or TacticalUnitState.Destroyed)
        {
            return ta;
        }

        return Math.Max(0.1, ta / Maneuverability(shooter));
    }

    /// <summary>
    /// Turbolaser / laser / torpedo hit: fighter target d / ratio (not torpedoes); d >= 1;
    /// shield held (ship target): crit 0 when rand 0...100 &lt;= max(1, 100 * d / s0); shield broken: the whole
    /// overflow on the hull; dead: destroy; else ship target: rand 0...100 + 100 * delta hull / hull, then crit bands.
    /// Crit messages stamped with the stamp base. Presentation (no draws): weapon <paramref name="w"/> (0 laser, 1
    /// turbolaser, 3 torpedo); shield held: sound laser shield hit / other shield hit and a spark; hull: sound laser
    /// hull hit / other hull hit, then either the kill voices, the death effect and the explosion sound, or the hull
    /// explosion.
    /// </summary>
    internal void Hit(TacticalUnit p, double d, TacticalUnit shooter, bool ratio,
        TacticalWeapon w = TacticalWeapon.Laser)
    {
        BattleEngine.Unit u = p.U;
        double s0 = u.Shield;
        double h0 = u.Hull;
        if (h0 <= 0)
        { u.Hull = 0; return; }
        if (ratio && p.Fighter)
        {
            d /= Ratio(p, shooter);
        }

        d = Math.Max(d, 1.0);
        u.Shield = s0 - d;
        if (u.Shield >= 0)
        {
            Sounds.Add(w == TacticalWeapon.Laser ? TacticalEffectSound.LaserShieldHit
                : TacticalEffectSound.OtherShieldHit);
            Effect(p, w, TacticalEffectKind.Spark);
            if (u.Type == TacticalUnitType.CapitalShip && _between(0, 100) <= Math.Max(1, 100 * d / s0))
            {
                CritMessage(p, 0);
            }

            return;
        }
        u.Shield = 0;
        u.Hull = h0 + (s0 - d);
        Sounds.Add(w == TacticalWeapon.Laser ? TacticalEffectSound.LaserHullHit : TacticalEffectSound.OtherHullHit);
        if (u.Hull <= 0)
        {
            // The kill statistics are not modelled.
            KillVoices(p, shooter);
            // Hull set to 0 also for a unit the destroy then leaves alive (state 7 / 8).
            u.Hull = 0;
            Death(p, w);
            Destroy(p);
            return;
        }
        Effect(p, w, TacticalEffectKind.HullExplosion);
        if (u.Type != TacticalUnitType.CapitalShip)
        {
            return;
        }

        double x = 100 * (u.Hull - h0) / h0 + _between(0, 100);
        CriticalKind? k = x > 95 ? CriticalKind.Hyperdrive : x > 90 ? CriticalKind.Speed : x > 80 ? CriticalKind.Tractor
            : x > 65 ? CriticalKind.Weapon : x > 50 ? CriticalKind.Shield : null;
        if (k is { } crit)
        {
            CritMessage(p, crit);
        }
    }

    /// <summary>
    /// Ion hit: as the shield part of a hit; the excess never reaches the hull: per whole point (not on a
    /// fighter) k = rand 1...10: 1 tractor-down += rand 30...50, 2 engine-down += rand 30...50, 3...10 arc (k - 3) div
    /// 2 down; then shield-overflow message stamped with the stamp base applies them. Presentation: shield held gives
    /// the ion shield hit sound and a spark; overflow gives the ion overflow hit sound and the hull explosion (w = 2).
    /// </summary>
    internal void IonHit(TacticalUnit p, double d, TacticalUnit shooter)
    {
        BattleEngine.Unit u = p.U;
        if (u.Hull <= 0)
        { u.Hull = 0; return; }
        if (p.Fighter)
        {
            d /= Ratio(p, shooter);
        }

        d = Math.Max(d, 1.0);
        double s0 = u.Shield;
        u.Shield = s0 - d;
        if (u.Shield >= 0)
        {
            Sounds.Add(TacticalEffectSound.IonShieldHit);
            Effect(p, TacticalWeapon.Ion, TacticalEffectKind.Spark);
            if (u.Type == TacticalUnitType.CapitalShip && _between(0, 100) <= Math.Max(1, 100 * d / s0))
            {
                CritMessage(p, 0);
            }

            return;
        }
        Sounds.Add(TacticalEffectSound.IonOverflowHit);
        Effect(p, TacticalWeapon.Ion, TacticalEffectKind.HullExplosion);
        double x = -u.Shield;
        u.Shield = 0;
        if (p.Fighter)
        {
            return;
        }

        double a = 0;
        double b = 0;
        bool[] arcs = new bool[4];
        while (x > 0)
        {
            int k = _between(1, 10);
            if (k == 1)
            {
                a += _between(30, 50);
            }
            else if (k == 2)
            {
                b += _between(30, 50);
            }
            else
            {
                arcs[(k - 3) / 2] = true;
            }

            x -= 1.0;
        }
        Post(Stamp, TacticalMessage.ShieldOverflow, () =>
        {
            u.EngineDown += b;
            u.TractorDown += a;
            for (int i = 0; i < 4; i++)
            {
                if (arcs[i])
                {
                    (u.Ready[i], u.Energy[i]) = (false, 0);
                }
            }

            for (int i = 0; i < 4; i++)
            {
                if (arcs[i])
                {
                    Enqueue(u, i);
                }
            }
        });
    }

    /// <summary>The critical-hit message kind of a critical kind.</summary>
    static TacticalMessage CriticalHitMessage(CriticalKind k) => k switch
    {
        CriticalKind.Shield => TacticalMessage.CriticalHitShield,
        CriticalKind.Weapon => TacticalMessage.CriticalHitWeapon,
        CriticalKind.Tractor => TacticalMessage.CriticalHitTractor,
        CriticalKind.Speed => TacticalMessage.CriticalHitSpeed,
        CriticalKind.Hyperdrive => TacticalMessage.CriticalHitHyperdrive,
        _ => throw new ArgumentOutOfRangeException(nameof(k)),
    };

    /// <summary>
    /// Critical-hit messages, one per kind k (stamped with the stamp base): the shared crit function for kind k (the
    /// automatic battle's critical hit), the crit total + 1; a TractorCH crit (k = 2) leaving a holder without power
    /// releases its hold (tractor-release message, pending).
    /// </summary>
    internal void CritMessage(TacticalUnit p, CriticalKind k) => Post(Stamp, CriticalHitMessage(k), () =>
    {
        BattleEngine.Crit(p.U, k);
        p.CritTotal++;
        if (k == CriticalKind.Tractor && p.Held is { } held && TractorPowerOf(p) == 0)
        {
            PostRelease(p, held);
            p.TractorPending = true;
        }
    });

    // End and exits.

    /// <summary>
    /// End test: counts per side of units in states 2, 4, 6, 7, 8, 10; side 0 &gt; 0 and (side 1 &gt; 0 or a live Death
    /// Star scene) the battle goes on; otherwise, once: S built, the finish re-dock, world state 5 with the 4000 ms
    /// countdown; the battle-end voice right after S.
    /// </summary>
    void EndTest()
    {
        if (Ending || Done)
        {
            return;
        }

        int Count(int side)
            => _units.Count(u => u.Side == side && u.State is TacticalUnitState.Active or TacticalUnitState.Recovering
            or TacticalUnitState.JumpOrdered or TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace
            or TacticalUnitState.DeathStarRun);
        bool scene = BattleEngine.Alive(Sides[1].Scene);
        int n0 = Count(0);
        int n1 = Count(1);
        if (n0 > 0 && (n1 > 0 || scene))
        {
            return;
        }

        bool Gone(int side) => _state[side] is TacticalSideState.Jumping or TacticalSideState.JumpFinished
            or TacticalSideState.Withdrawn
            && !_units.Any(u => u.Side == side && u.State is TacticalUnitState.Active or TacticalUnitState.Recovering
            or TacticalUnitState.JumpOrdered or TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace);
        S[0] = Gone(0) && _units.Any(u => u.Side == 0 && u.State == TacticalUnitState.Withdrawn) ? 1 : 0;
        S[2] = Gone(1) && (_units.Any(u => u.Side == 1 && u.State == TacticalUnitState.Withdrawn)
            || Sides[1].Scene?.Withdrawn == true) ? 1 : 0;
        S[1] = n1 == 0 && !scene ? 1 : 0;
        S[3] = n0 == 0 ? 1 : 0;
        if (S[1] != 0 && S[3] != 0)
        {
            S[1] = S[3] = 0;
        }

        (S[4], S[5]) = (0, 0);
        EndVoice();
        Finish();
        _end = EndMs;
    }

    /// <summary>
    /// Finish re-dock: the first word of H is set to 0 when observing; per unit of the world battle list (Inferred: the
    /// battle list in setup order) that is a fighter, active (2 / 4 / 6) or in state 1, 5 or 9: the first capital ship
    /// of the same list and side, active or in state 7, 8 or 9, whose hangar accepts it (state 1, count + 1); none,
    /// then for side index 1 a Death Star scene that is alive or withdrawn. The two follow-up messages of an unnamed
    /// kind are not modelled (no reader). Not on abort.
    /// </summary>
    void Finish()
    {
        Ui.InCommand = false;
        List<BattleEngine.Unit> battle = Sides[0].Battle;
        foreach (BattleEngine.Unit f in battle.Where(u => u.Type == TacticalUnitType.Fighter
            && u.State is TacticalUnitState.Docked or TacticalUnitState.Active or TacticalUnitState.Recovering
            or TacticalUnitState.Recovered or TacticalUnitState.JumpOrdered or TacticalUnitState.Withdrawn).ToList())
        {
            TacticalUnit t = _byUnit[f];
            if (battle.FirstOrDefault(x => x.Type == TacticalUnitType.CapitalShip && x.Side == f.Side
                && x.State is TacticalUnitState.Active or TacticalUnitState.Recovering or TacticalUnitState.JumpOrdered
                or TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace or TacticalUnitState.Withdrawn
                && BattleEngine.Dock(f, x)) is { } c)
            {
                HangarOf(c).Landed.Add(t);
            }
            else if (f.Side == 1 && Sides[1].Scene is { } sc && (BattleEngine.Alive(sc) || sc.Withdrawn)
                && BattleEngine.Dock(f, sc))
            {
                HangarOf(sc).Landed.Add(t);
            }
        }
    }

    /// <summary>
    /// Abort = "Get Immediate Result": S[6] := 1, done; S[0..5] stay 0, so the application
    /// takes the withdraw branch and the automatic battle resolves the remaining forces (host state 8).
    /// </summary>
    public void Abort()
    {
        if (Done)
        {
            return;
        }

        Array.Clear(S);
        S[6] = 1;
        Done = true;
    }

    /// <summary>
    /// The result for the application (automatic flag 0): S and the shared F / C / D records of every unit.
    /// </summary>
    public BattleResult Result() => BattleEngine.Records(Sides, (int[])S.Clone(), false);
}
