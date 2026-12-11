namespace OpenSWR.Sim;

/// <summary>
/// A hangar for one carrier, either a capital ship or the Death Star scene. The aboard count is the shared
/// <see cref="BattleEngine.Unit.Docked"/> and the capacity is the shared <see cref="BattleEngine.Unit.Capacity"/> (SD
/// FighterCapacity, Inferred: the traced battle fits it), so the automatic finish reads the same counts.
/// </summary>
internal sealed class Hangar(BattleEngine.Unit owner)
{
    /// <summary>The carrier (or the scene).</summary>
    public BattleEngine.Unit Owner { get; } = owner;
    /// <summary>Places used: aboard plus reservations of fighters in flight.</summary>
    public int Places;
    /// <summary>Next launch time (0.0 = not scheduled), compared with the world stamp.</summary>
    public double Next;
    /// <summary>Launchable fighters: docked at setup, not launched yet.</summary>
    public readonly List<TacticalUnit> Launchable = [];
    /// <summary>Landed fighters: never launched again.</summary>
    public readonly List<TacticalUnit> Landed = [];
    /// <summary>Fighters in flight holding a reservation.</summary>
    public readonly List<TacticalUnit> InFlight = [];
}

/// <summary>Tactical unit part: carrier, tractor beam and critical-hit state.</summary>
public sealed partial class TacticalUnit
{
    /// <summary>The carrier (a fighter's own or assigned hangar owner), none: null.</summary>
    public GameObject? Carrier => U.Carrier?.Object;
    /// <summary>Tractor beam range (SD TractorBeamRange, capital ships).</summary>
    internal double TractorRange;
    /// <summary>Held unit, none: null.</summary>
    internal TacticalUnit? Held;
    /// <summary>A tractor hold or release request is pending.</summary>
    internal bool TractorPending;
    /// <summary>The unit this one holds in its tractor beam, none: null.</summary>
    public TacticalUnit? Holding => Held;
    /// <summary>Units holding this one.</summary>
    public IReadOnlyList<TacticalUnit> HeldBy => Holders;
    /// <summary>
    /// Crit total: the entry SpeedCH + ShieldCH + hyperdrive crits + TractorCH (without WeaponCH), + 1 per crit call
    /// in the battle (capped counters too), - 1 per damage-control fix.
    /// </summary>
    public int CritTotal { get; internal set; }
    /// <summary>Repair timer (ms; 0 when the ship is created).</summary>
    internal double RepairTimer;
    /// <summary>DamageControl (SD).</summary>
    internal double DamageControl;
    /// <summary>In the world list of units taking part (also: in its spatial tree).</summary>
    internal bool InWorld;
}

/// <summary>
/// Tactical fighters, hangars, withdraw helpers, tractor beams and damage control. The world lists of units taking
/// part, recovered and withdrawn, the world remove, setup dock and launch, the Recover handlers (carrier-assignment and
/// fighter-dock messages), carrier death and withdraw, the scuttle message, tractor requests and tractor hold and
/// release messages, damage control with the repair messages (shield to hyperdrive). The Death Star scene's hangar sits
/// at the point (-W/2, 0, 0); it launches only for a local Empire while the scene is alive, and docks while it is
/// alive.
/// </summary>
public sealed partial class TacticalBattle
{
    // Units taking part.
    readonly List<TacticalUnit> _part = [];
    // Recovered and withdrawn units.
    readonly List<TacticalUnit> _recovered = [];
    readonly List<TacticalUnit> _withdrawn = [];
    readonly Dictionary<BattleEngine.Unit, Hangar> _hangars = [];

    /// <summary>The units taking part, in insertion order (setup order, launches appended).</summary>
    public IReadOnlyList<TacticalUnit> Taking => _part;

    internal Hangar HangarOf(BattleEngine.Unit owner)
    {
        if (!_hangars.TryGetValue(owner, out Hangar? h))
        {
            _hangars[owner] = h = new Hangar(owner);
        }

        return h;
    }

    /// <summary>The hangar of a carrier unit (none for a ship that never had one).</summary>
    internal Hangar? FindHangar(BattleEngine.Unit owner) => _hangars.GetValueOrDefault(owner);

    void AddToWorld(TacticalUnit t)
    {
        _part.Add(t);
        t.InWorld = true;
    }

    /// <summary>
    /// World remove (destroy, recover, withdraw): out of the taking-part list and its spatial tree, out of its side's
    /// lists and out of its group; sets its state to 0 (the caller then writes 5, 9 or 11). The pending list is left
    /// alone.
    /// </summary>
    void WorldRemove(TacticalUnit t)
    {
        _part.Remove(t);
        t.InWorld = false;
        foreach (BattleEngine.Side side in Sides)
        {
            side.Ships.Remove(t.U);
            side.Fighters.Remove(t.U);
        }

        Leave(t);
        t.U.State = TacticalUnitState.None;
    }

    // Setup dock and launch.

    /// <summary>
    /// Setup dock for every fighter docked by the shared setup (the pending list, in setup order), whose capacity test
    /// and docked count the shared setup already made: the places used go up by one, the fighter joins the launchable
    /// list, and the first launch time is 3 + rand(0, 8) + 5.0 when none is set (tactical engine only). A full hangar
    /// docked nothing: that fighter stays hidden, Docked and pending, keeps its carrier key in the result (Inferred)
    /// and never launches.
    /// </summary>
    void SetupDocks()
    {
        foreach (BattleEngine.Unit u in Sides[0].Pending)
        {
            if (u.Overflow || BattleEngine.Resolve(u.Carrier, Sides) is not { } c)
            {
                continue;
            }

            Hangar h = HangarOf(c);
            h.Places++;
            h.Launchable.Add(_byUnit[u]);
            if (h.Next == 0)
            {
                h.Next = NextLaunchTime();
            }
        }
    }

    /// <summary>The next launch time: the stamp plus rand(0, 8) + 5.0.</summary>
    double NextLaunchTime() => Stamp + _between(0, 8) + 5.0;

    /// <summary>
    /// Launch and docking point: (carrier x, carrier y - half height, carrier z); the scene's is (-W/2, 0, 0).
    /// </summary>
    internal V3 LaunchPoint(Hangar h) => h.Owner.Type == TacticalUnitType.DeathStarScene ? ScenePoint
        : _byUnit.TryGetValue(h.Owner, out TacticalUnit? c) ? c.Position - new V3(0, c.HalfHeight, 0) : V3.Zero;

    /// <summary>
    /// Launch scheduler (unit update, every active capital ship): empty launchable list means nothing; next time 0.0
    /// means schedule the stamp plus rand(0, 8) + 5.0 and nothing else; stamp below the next time means nothing; else
    /// insert the fighter-launch message (owner, first launchable fighter) stamped with the world stamp and flag 1,
    /// then, while the docked count is not 0, the next launch time.
    /// </summary>
    void Schedule(Hangar h)
    {
        if (h.Launchable.Count == 0)
        {
            return;
        }

        if (h.Next == 0)
        {
            h.Next = NextLaunchTime();
            return;
        }
        if (Stamp < h.Next)
        {
            return;
        }

        TacticalUnit f = h.Launchable[0];
        Insert(Stamp, TacticalMessage.FighterLaunch, f, () => LaunchMessage(f, h));
        if (h.Owner.Docked != 0)
        {
            h.Next = NextLaunchTime();
        }
    }

    /// <summary>
    /// Fighter-launch message: if the fighter's group is on simulation mission Recover, nothing happens (it stays
    /// first in the list, so a Recover group never launches); else a ship's hangar launches while the ship is active,
    /// the scene's while it is alive. Inferred: a fighter no longer in the launchable list (carried along, killed) does
    /// nothing.
    /// </summary>
    void LaunchMessage(TacticalUnit f, Hangar h)
    {
        if (f.Group is { Mission: TacticalMissionNumber.Recover })
        {
            return;
        }

        if (!(h.Owner.Type == TacticalUnitType.DeathStarScene ? SceneAlive : IsActive(h.Owner))
            || !h.Launchable.Contains(f))
        {
            return;
        }

        Launch(f, h);
    }

    /// <summary>
    /// Launch: out of the launchable list; position set to the launch point; carrier set to the hangar owner; Active;
    /// the docked count and places used each go down by one. Then the fighter leaves the pending list, joins the
    /// taking-part list, its spatial tree and its side's list; the group's leader (Inferred: the navigator's leader)
    /// resets the group's nav point to its position. Group membership and orders are kept.
    /// </summary>
    void Launch(TacticalUnit f, Hangar h)
    {
        h.Launchable.Remove(f);
        f.Position = f.Previous = LaunchPoint(h);
        f.U.Carrier = h.Owner;
        f.U.State = TacticalUnitState.Active;
        h.Owner.Docked--;
        h.Places--;
        Sides[0].Pending.Remove(f.U);
        AddToWorld(f);
        Sides[f.Side].Fighters.Add(f.U);
        if (f.Group is { Nav: { } n } lg && lg.SimLeader == f)
        {
            // The simulation leader.
            n.Point = f.Position;
        }

        Sounds.Add(TacticalEffectSound.FighterLaunch);
    }

    // Recover internals.

    /// <summary>
    /// Reserve a place for fighter f in the hangar: if the places used are below capacity, add one, mark f as reserved,
    /// add f to the in-flight list, post the carrier-assignment message (f, owner); returns true on success.
    /// </summary>
    bool Reserve(BattleEngine.Unit owner, TacticalUnit f)
    {
        Hangar h = HangarOf(owner);
        if (h.Places >= owner.Capacity)
        {
            return false;
        }

        h.Places++;
        f.Recovery = TacticalRecovery.PlaceReserved;
        h.InFlight.Add(f);
        Post(Stamp, TacticalMessage.CarrierAssignment, () => Assigned(f, owner));
        return true;
    }

    /// <summary>
    /// Carrier-assignment message: marks the fighter as assigned and sets its carrier to the message's carrier (none
    /// possible: an orphan).
    /// </summary>
    void Assigned(TacticalUnit f, BattleEngine.Unit? owner)
        => (f.Recovery, f.U.Carrier) = (TacticalRecovery.CarrierAssigned, owner);

    /// <summary>True when the places used equal capacity and the launchable list is empty.</summary>
    bool FullEmpty(BattleEngine.Unit owner)
    {
        Hangar h = HangarOf(owner);
        return h.Places == owner.Capacity && h.Launchable.Count == 0;
    }

    /// <summary>
    /// Fighter-dock message: a ship's hangar docks while the ship is active, the scene's while it is alive. Docking
    /// adds the fighter to the landed list, takes it out of the in-flight list, adds one to the docked count, marks it
    /// as docked, and the fighter leaves its group (UI and simulation; an emptied group is deleted).
    /// It is then added to the recovered list, removed from the world and set Recovered. When the local side's last
    /// member docks, the "recovered" voice (the fighter-group-recovered voice, Alliance or Empire, plus the group's
    /// colour) plays.
    /// </summary>
    void DockMessage(TacticalUnit f, BattleEngine.Unit owner)
    {
        if (!(owner.Type == TacticalUnitType.DeathStarScene ? SceneAlive : IsActive(owner)))
        {
            return;
        }

        Hangar h = HangarOf(owner);
        h.Landed.Add(f);
        h.InFlight.Remove(f);
        owner.Docked++;
        f.Recovery = TacticalRecovery.Docked;
        TacticalGroup? g = LeaveGroup(f);
        _recovered.Add(f);
        WorldRemove(f);
        f.U.State = TacticalUnitState.Recovered;
        if (f.Side == Local && g is not null && !_groups.Contains(g))
        {
            Ui.Voices.Add((f.Side == 0 ? TacticalVoice.FighterGroupRecovered
                : TacticalVoice.FighterGroupRecoveredEmpire) + g.Colour);
        }
    }

    /// <summary>
    /// The fighter leaves its group (UI and simulation); an emptied group is deleted. Returns the old simulation group.
    /// </summary>
    TacticalGroup? LeaveGroup(TacticalUnit f)
    {
        TacticalGroup? g = f.Group;
        if (f.UiGroup is { } ui)
        {
            UiLeave(ui, f);
        }

        Leave(f);
        if (g is not null && g.SimLeader is null)
        {
            DeleteGroup(g);
        }

        return g;
    }

    /// <summary>
    /// Called when a capital ship is destroyed: every fighter in flight to its hangar is unassigned (places used down
    /// by one, removed from the list, the carrier-assignment message (f, none): an orphan); its tractor hold is
    /// released (tractor-release message).
    /// </summary>
    void ShipLost(TacticalUnit t)
    {
        if (FindHangar(t.U) is { } h)
        {
            foreach (TacticalUnit f in h.InFlight.ToList())
            {
                h.Places--;
                h.InFlight.Remove(f);
                Post(Stamp, TacticalMessage.CarrierAssignment, () => Assigned(f, null));
            }
        }

        if (t.Held is { } held)
        {
            PostRelease(t, held);
            t.TractorPending = true;
        }
    }

    /// <summary>
    /// Destroy: only a unit Docked, Active, Recovering, Recovered, JumpOrdered or DeathStarRun; in order hull 0, the
    /// destroy hook (fighter: carrier given up; capital ship: <see cref="ShipLost"/>), the group leave of every unit
    /// kind (UI leave on the simulation group, then the simulation leave), world remove, a capital ship's launchable
    /// and landed fighters destroyed, Destroyed.
    /// </summary>
    internal void Destroy(TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        // States 0, 3, 7, 8, 9 and 11 only clear the
        // box flags, which the UI recomputes every frame (TacticalUi.Box): nothing to do.
        if (u.State is not (TacticalUnitState.Docked or TacticalUnitState.Active or TacticalUnitState.Recovering
            or TacticalUnitState.Recovered or TacticalUnitState.JumpOrdered or TacticalUnitState.DeathStarRun))
        {
            return;
        }

        u.Hull = 0;
        // Never remote here: single player.
        if (u.Type == TacticalUnitType.Fighter && u.Carrier is { } c)
        {
            // Unassign: remove from the in-flight list, one place less, the carrier-assignment message (f, none); reset
            // the reservation and the carrier.
            if (FindHangar(c) is { } h && h.InFlight.Remove(t))
            {
                h.Places--;
                Post(Stamp, TacticalMessage.CarrierAssignment, () => Assigned(t, null));
            }
            (t.Recovery, u.Carrier) = (TacticalRecovery.None, null);
        }
        if (u.Type == TacticalUnitType.CapitalShip)
        {
            ShipLost(t);
        }

        GroupLeave(t);
        WorldRemove(t);
        if (u.Type == TacticalUnitType.CapitalShip && FindHangar(u) is { } own)
        {
            foreach (TacticalUnit f in own.Launchable.Concat(own.Landed).ToList())
            {
                Destroy(f);
            }
        }

        u.State = TacticalUnitState.Destroyed;
    }

    /// <summary>
    /// Destroy step 3, for the unit's simulation group: its UI leave (no target list touched,
    /// no task-force leave message), then the leave from the simulation group (simulation leader handed to the lowest
    /// other member, navigator); a group whose simulation leader became none is deleted (its HUD slot is freed, and a
    /// mode showing it goes idle).
    /// </summary>
    void GroupLeave(TacticalUnit t)
    {
        if (t.Group is not { } g)
        {
            return;
        }

        UiLeave(g, t);
        Leave(t);
        if (g.SimLeader is null)
        {
            DeleteGroup(g);
        }
    }

    /// <summary>
    /// Scuttle message: only an active unit with hull &gt; 0: state set to 2, the death effect (w = 4) and the
    /// explosion sound, destroy.
    /// </summary>
    internal void Scuttle(TacticalUnit t)
    {
        if (!t.Active || t.U.Hull <= 0)
        {
            return;
        }

        t.U.State = TacticalUnitState.Active;
        Death(t, TacticalWeapon.Superlaser);
        Destroy(t);
    }

    /// <summary>
    /// Retreat message: an active, Accelerating or InHyperspace unit is withdrawn: added to the withdrawn list, world
    /// remove, Withdrawn; a capital ship takes every launchable fighter not Launching along (into the landed list,
    /// 5, counts unchanged).
    /// </summary>
    internal void Retreat(TacticalUnit t)
    {
        if (!(t.Active || t.State is TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace))
        {
            return;
        }

        _withdrawn.Add(t);
        WorldRemove(t);
        t.U.State = TacticalUnitState.Withdrawn;
        if (FindHangar(t.U) is { } h)
        {
            TakeAlong(h);
        }
    }

    /// <summary>
    /// Every launchable fighter not Launching goes into the landed list, Recovered (counts unchanged).
    /// </summary>
    void TakeAlong(Hangar h)
    {
        foreach (TacticalUnit f in h.Launchable.Where(f => f.State != TacticalUnitState.Launching).ToList())
        {
            h.Launchable.Remove(f);
            h.Landed.Add(f);
            f.U.State = TacticalUnitState.Recovered;
        }
    }

    // Tractor beams.

    /// <summary>Tractor power: P * hf - P * 0.25 * TractorCH, at least 0 (P = the tractor beam power).</summary>
    internal static double TractorPowerOf(TacticalUnit h)
        => Math.Max(0, h.TractorPower * h.U.Hf - h.TractorPower * 0.25 * h.U.TractorCh);

    /// <summary>
    /// Tractor request for holder H and target P, from the fire decision (P = the group's current target, none without
    /// group or target): nothing while a request is pending or without beam (P = 0); no target means release a hold;
    /// the held unit is kept while active, powered and within range, else released; holding nothing: powered and within
    /// range means hold; holding another means release first. Every post sets the pending flag.
    /// </summary>
    internal void Tractor(TacticalUnit h, TacticalUnit? p)
    {
        if (h.TractorPending || h.TractorPower == 0)
        {
            return;
        }

        if (p is null)
        {
            if (h.Held is { } held)
            {
                Request(() => PostRelease(h, held));
            }

            return;
        }
        bool reach = TractorPowerOf(h) != 0 && Distance(h, p) <= h.TractorRange;
        if (h.Held == p)
        {
            if (!(p.Active && reach))
            {
                Request(() => PostRelease(h, p));
            }
        }
        else if (h.Held is { } other)
        {
            Request(() => PostRelease(h, other));
        }
        else if (reach)
        {
            Request(() => Post(Stamp, TacticalMessage.TractorHold, () => Hold(h, p)));
        }

        void Request(Action post)
        {
            post();
            h.TractorPending = true;
        }
    }

    void PostRelease(TacticalUnit h, TacticalUnit t)
        => Post(Stamp, TacticalMessage.TractorRelease, () => Release(h, t));

    /// <summary>
    /// Tractor-hold message: if both are active, H holds T (T's holder list gains H; the list was empty: sound 6),
    /// pending cleared; otherwise nothing and H stays pending for good (as read).
    /// </summary>
    void Hold(TacticalUnit h, TacticalUnit t)
    {
        if (!h.Active || !t.Active)
        {
            return;
        }

        h.Held = t;
        if (t.Holders.Count == 0)
        {
            Sounds.Add(TacticalEffectSound.TractorHold);
        }

        if (!t.Holders.Contains(h))
        {
            t.Holders.Add(h);
        }

        h.TractorPending = false;
    }

    /// <summary>
    /// Tractor-release message: H holds nothing, pending cleared; H leaves T's holder list (now empty: sound 7).
    /// </summary>
    void Release(TacticalUnit h, TacticalUnit t)
    {
        (h.Held, h.TractorPending) = (null, false);
        if (t.Holders.Remove(h) && t.Holders.Count == 0)
        {
            Sounds.Add(TacticalEffectSound.TractorRelease);
        }
    }

    // Damage control.

    /// <summary>
    /// Per-tick timers (step 1000 ms) of an active capital ship: engine-down and tractor-down -1.0 (floor 0); while the
    /// crit total is not 0 the repair timer drops by 1000, and at 0 or below it is set to 50000 and damage control
    /// runs.
    /// </summary>
    void ShipTimers(TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        u.EngineDown = Math.Max(0, u.EngineDown - 1.0);
        u.TractorDown = Math.Max(0, u.TractorDown - 1.0);
        if (t.CritTotal == 0)
        {
            return;
        }

        t.RepairTimer -= TurnMs;
        if (t.RepairTimer > 0)
        {
            return;
        }

        t.RepairTimer = RepairPeriodMs;
        Repair(t);
    }

    /// <summary>
    /// Damage control (DC = SD DamageControl): nothing without crits or DC; a roll of rand(1, 100) above DC does
    /// nothing; j = 1 (total &lt; 2) else rand(1, total); the first of SpeedCH, ShieldCH, hyperdrive crits, TractorCH,
    /// WeaponCH with j &lt;= its count gets its repair message (speed, shield, hyperdrive, tractor, weapon), else j is
    /// reduced by the count; beyond the five: nothing.
    /// </summary>
    void Repair(TacticalUnit t)
    {
        BattleEngine.Unit u = t.U;
        if (t.CritTotal == 0 || t.DamageControl == 0)
        {
            return;
        }

        if (_between(1, 100) > t.DamageControl)
        {
            return;
        }

        int j = t.CritTotal < 2 ? 1 : _between(1, t.CritTotal);
        foreach ((int count, TacticalMessage kind,
            CriticalKind k) in new[] { (u.SpeedCh, TacticalMessage.RepairSpeed, CriticalKind.Speed),
            (u.ShieldCh, TacticalMessage.RepairShield, CriticalKind.Shield),
            (u.HyperCh, TacticalMessage.RepairHyperdrive, CriticalKind.Hyperdrive),
            (u.TractorCh, TacticalMessage.RepairTractor, CriticalKind.Tractor),
            (u.WeaponCh, TacticalMessage.RepairWeapon, CriticalKind.Weapon) })
        {
            if (j <= count)
            {
                Post(Stamp, kind, () => Fix(t, k));
                return;
            }
            j -= count;
        }
    }

    /// <summary>
    /// Repair messages (one per CriticalKind): while the total is not 0, the total
    /// and counter k go down by one. Hull and shields are not restored.
    /// </summary>
    void Fix(TacticalUnit t, CriticalKind k)
    {
        if (t.CritTotal == 0)
        {
            return;
        }

        t.CritTotal--;
        BattleEngine.Unit u = t.U;
        switch (k)
        {
            case CriticalKind.Shield:
                u.ShieldCh--;
                break;
            case CriticalKind.Weapon:
                u.WeaponCh--;
                break;
            case CriticalKind.Tractor:
                u.TractorCh--;
                break;
            case CriticalKind.Speed:
                u.SpeedCh--;
                break;
            default:
                u.HyperCh--;
                break;
        }
    }
}
