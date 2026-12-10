using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Tactical simulation core: shots, hits, crits, elimination, hangars, orders lists, withdraw and the nav grid.</summary>
public partial class TacticalTests
{
    /// <summary>
    /// Timing: a shot decided in turn 0 (stamp base 3) shows its turbolaser beam (the TurbolaserShot message, stamp 3)
    /// at the start of turn 4, hits (the TurbolaserHit message, stamp 4) at turn 5; the IonShot message runs at turn 5
    /// and its IonHit message at turn 6. Aimed values: turbolaser count * base * 1.0, ion count * base * 1.0 against a
    /// ship. The shooter's arc is spent (not ready, queued). No draw on the game generator.
    /// </summary>
    [GameFact]
    public void ShotsHitFiveAndSixTurnsLater()
    {
        var script = new Script([0], []);
        // Empire: Super Star Destroyer with ShieldCH 4 (no recharge) and WeaponCH 4 (never ready, never fires).
        (GameState game, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 134)], o =>
            { if (o.Owner == Owner.Empire) { o.SetCritical(CriticalSlot.ShieldRecharge, 4); o.SetCritical(CriticalSlot.WeaponRecharge, 4); } });
        long draws = game.Random.Draws;
        (TacticalUnit shooter, TacticalUnit? target) = (a[0], e[0]);
        Place(shooter, 0, 0);
        // Fore arc, within the turbolaser (60) and ion (35) ranges.
        Place(target, 0, 30);
        Tf(battle, shooter).G.Target = target.U;
        double s0 = target.Shield;
        Assert.Equal(1200, s0);
        // Turn 0: the decision.
        battle.Step();
        Assert.Equal(1, battle.Queued(TacticalMessage.TurbolaserShot, 3));
        Assert.Equal(1, battle.Queued(TacticalMessage.TurbolaserHit, 4));
        Assert.Equal(1, battle.Queued(TacticalMessage.IonShot, 4));
        Assert.Equal(1, battle.Queued(TacticalMessage.IonHit, 5));
        Assert.False(shooter.U.Ready[0]);
        Assert.Contains(0, shooter.U.Queue);
        for (int turn = 1; turn <= 4; turn++)
        {
            battle.Step();
        }

        Assert.Equal(s0, target.Shield);
        Assert.Equal([(4, TacticalMessage.TurbolaserShot, shooter, target)],
            battle.Shots.Select(s => (s.Turn, s.Kind, s.From, s.To)));
        // Turn 5: turbolaser hit.
        battle.Step();
        Assert.Equal(s0 - 70 * Base, target.Shield, 3);
        Assert.Equal((5, TacticalMessage.IonShot, shooter, target),
            (battle.Shots[^1].Turn, battle.Shots[^1].Kind, battle.Shots[^1].From, battle.Shots[^1].To));
        // Turn 6: ion hit.
        battle.Step();
        Assert.Equal(s0 - 70 * Base - 50 * Base, target.Shield, 3);
        Assert.Equal(draws, game.Random.Draws);
        Assert.Equal(7, battle.Turn);
        Assert.Equal(10, battle.Stamp);
    }

    /// <summary>
    /// Arc of a target: heading +z; ahead gives 0 (fore), +x gives 1 (starboard), behind gives 2 (aft), -x gives 3
    /// (port).
    /// </summary>
    [GameFact]
    public void ArcByGeometry()
    {
        (GameState _, TacticalBattle _, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 134)]);
        TacticalUnit u = a[0];
        Place(u, 0, 0);
        u.Heading = (0, 1);
        int Arc(double x, double z)
        { Place(a[1], x, z); return TacticalBattle.ArcOf(u, a[1]); }
        Assert.Equal([0, 1, 2, 3, 0, 1],
            [Arc(0, 10), Arc(10, 0), Arc(0, -10), Arc(-10, 0), Arc(5, 10), Arc(10, 5)]);
    }

    /// <summary>
    /// Aimed shot: out of every weapon's range gives nothing fires; the laser only within its own range (17): a frigate
    /// (turbolaser 80 / range 60, laser 60 / range 17) at 30 fires its turbolaser only, at 15 also the laser.
    /// </summary>
    [GameFact]
    public void AimedShotTakesTheWeaponsInRange()
    {
        var script = new Script([0, 0, 0], []);
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 67)], [SdRef.Make(Families.CapitalShip, 134)], o =>
            { if (o.Owner == Owner.Empire) { o.SetCritical(CriticalSlot.WeaponRecharge, 4); } });
        (TacticalUnit u, TacticalUnit? t) = (a[0], e[0]);
        Tf(battle, u).G.Target = t.U;
        Place(u, 0, 0);
        Place(t, 0, 70);
        battle.Step();
        Assert.Equal(0, battle.Queued(TacticalMessage.LaserHit) + battle.Queued(TacticalMessage.TurbolaserHit));
        Place(t, 0, 30);
        battle.Step();
        // Turbolaser, laser.
        Assert.Equal((0, 1), (battle.Queued(TacticalMessage.LaserHit), battle.Queued(TacticalMessage.TurbolaserHit)));
        u.U.Ready[0] = true;
        Place(t, 0, 15);
        battle.Step();
        Assert.Equal((1, 2), (battle.Queued(TacticalMessage.LaserHit), battle.Queued(TacticalMessage.TurbolaserHit)));
    }

    /// <summary>
    /// The fire query takes enemy fighters only, walking from the shooter toward lower x first, then higher x, each
    /// walk ending at the first entry beyond the range (example: shooter at 0, fighters at -3, -1, +1, +5, range 4
    /// gives -1, -3, +1); capital ships are never candidates.
    /// </summary>
    [GameFact]
    public void FireQueryWalksTheFighters()
    {
        var game = new GameState(new GameSettings(Owner.Empire, 1, 0, 0, 12345), Definitions);
        var sectors = Definitions.Sectors.ToDictionary(r => r.Common.Index, r => new Sector(r));
        SystemRecord r0 = Definitions.Systems[0];
        var x = new StarSystem(r0, sectors[r0.SectorIndex]) { Explored = true };
        game.Systems.Add(x);
        x.Add(new Fleet(Refs.Fleet, Owner.Alliance,
            game.NextId())).Add(new GameObject(SdRef.Make(Families.CapitalShip, 66), Owner.Alliance, game.NextId()));
        x.Add(new Fleet(Refs.Fleet, Owner.Empire,
            game.NextId())).Add(new GameObject(SdRef.Make(Families.CapitalShip, 133), Owner.Empire, game.NextId()));
        for (int i = 0; i < 4; i++)
        {
            x.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        }

        var battle = new TacticalBattle(game, x, Owner.Alliance, new Script([], []).Draw);
        TacticalUnit shooter = battle.Units.First(u => u.Side == 0);
        TacticalUnit ship = battle.Units.First(u => u.Side == 1 && !u.Fighter);
        var f = battle.Units.Where(u => u.Fighter).ToList();
        Place(shooter, 0, 0);
        Place(ship, 0.5, 0);
        double[] xs = [-3, -1, 1, 5];
        for (int i = 0; i < 4; i++)
        {
            Place(f[i], xs[i], 0);
        }

        Assert.Equal([f[1], f[0], f[2]], battle.FireQuery(shooter, 4));
    }

    /// <summary>
    /// Hits: shield held gives crit 0 when rand 0...100 &lt;= max(1, 100 * d / s0); broken gives the whole overflow on the
    /// hull, then rand 0...100 + 100 * delta hull / hull in the bands; d at least 1; hull &lt;= 0 gives state 11, hull 0,
    /// no draw.
    /// </summary>
    [GameFact]
    public void HitFormulas()
    {
        var script = new Script([], [30, 31, 100, 0]);
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        (TacticalUnit t, TacticalUnit? shooter) = (e[0], a[0]);
        t.U.Shield = 100;
        // p = 30, r = 30 gives crit 0.
        battle.Hit(t, 30, shooter, ratio: true);
        Assert.Equal(70, t.Shield);
        Assert.Equal(1, battle.Queued(TacticalMessage.CriticalHitShield, battle.Stamp));
        // p = 30, r = 31 gives none.
        battle.Hit(t, 21, shooter, ratio: true);
        Assert.Equal(1, battle.Queued(TacticalMessage.CriticalHitShield));
        (t.U.Shield, t.U.Hull) = (10, 200);
        // Hull 150; x = -25 + 100 = 75 gives k = 1.
        battle.Hit(t, 60, shooter, ratio: true);
        Assert.Equal((0.0, 150.0), (t.Shield, t.Hull));
        Assert.Equal(1, battle.Queued(TacticalMessage.CriticalHitWeapon));
        // d := 1 gives hull 149; x = -0.67 + 0 gives none.
        battle.Hit(t, 0.2, shooter, ratio: true);
        Assert.Equal(149, t.Hull);
        Assert.Equal([(0, 100, 30), (0, 100, 31), (0, 100, 100), (0, 100, 0)], script.Log);
        battle.Hit(t, 1000, shooter, ratio: true);
        Assert.Equal((TacticalUnitState.Destroyed, 0.0), (t.State, t.Hull));
        // The killing hit draws nothing.
        Assert.Equal(4, script.Log.Count);
    }

    /// <summary>
    /// Fighter target: d / max(0.1, target agility / shooter agility) and no crit draw (shield or hull).
    /// </summary>
    [GameFact]
    public void FighterTargetsTakeTheAgilityRatio()
    {
        var script = new Script([], []);
        (GameState game, TacticalBattle battle, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        // A squadron of X-wings (maneuverability 5 + 1) against a shooter of agility min(9, 2 + 1) = 3: d / 2.
        battle.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        var b = new TacticalBattle(game, battle.System, Owner.Alliance, script.Draw);
        TacticalUnit wing = b.Units.Single(u => u.Fighter);
        TacticalUnit ship = b.Units.First(u => u.Side == 1);
        double s0 = wing.Shield;
        b.Hit(wing, 10, ship, ratio: true);
        double ratio = BattleEngine.Agility(wing.U, b.Sides[0]) / BattleEngine.Agility(ship.U, b.Sides[1]);
        Assert.Equal(s0 - 10 / ratio, wing.Shield, 6);
        Assert.Empty(script.Log);
    }

    /// <summary>
    /// A crit message is posted with the stamp base during the dispatch of turn m that applies the hit (base m + 3), so
    /// it acts at turn m + 4: a turbolaser shot decided at turn 0 hits at turn 5 and its shield crit acts at turn 9.
    /// </summary>
    [GameFact]
    public void CritActsFourTurnsAfterTheHit()
    {
        var script = new Script([0], [0]);
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 134)], o =>
            { if (o.Owner == Owner.Empire) { o.SetCritical(CriticalSlot.WeaponRecharge, 4); } });
        (TacticalUnit shooter, TacticalUnit? t) = (a[0], e[0]);
        Place(shooter, 0, 0);
        Place(t, 0, 30);
        Tf(battle, shooter).G.Target = t.U;
        // Turn 0: the decision.
        battle.Step();
        for (int turn = 1; turn <= 5; turn++)
        {
            battle.Step();
        }
        // Turn 5: the hit, rand 0 <= p gives crit 0 posted with base 8.
        Assert.Equal(1, battle.Queued(TacticalMessage.CriticalHitShield, 8));
        for (int turn = 6; turn <= 8; turn++)
        {
            battle.Step();
        }

        Assert.Equal(0, t.U.ShieldCh);
        // Turn 9.
        battle.Step();
        Assert.Equal(1, t.U.ShieldCh);
    }

    /// <summary>
    /// Ion hit: the excess over the shield never reaches the hull; per whole point k = rand 1...10: 1 tractor-down +
    /// rand 30...50, 2 engine-down + rand 30...50, 3...10 arc (k - 3) div 2 down; the ShieldOverflow message applies
    /// them (arc not ready, energy 0, queued); the engine-down time stops the ship (speed 0) and runs down by 1.0 per
    /// turn.
    /// </summary>
    [GameFact]
    public void IonHitDisablesWithoutHullDamage()
    {
        var script = new Script([], [1, 40, 2, 35, 9]);
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(script,
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        TacticalUnit t = e[0];
        double hull = t.Hull;
        t.U.Shield = 5;
        battle.IonHit(t, 8, a[0]);
        Assert.Equal((0.0, hull), (t.Shield, t.Hull));
        Assert.Equal([(1, 10, 1), (30, 50, 40), (1, 10, 2), (30, 50, 35), (1, 10, 9)], script.Log);
        Assert.Equal(1, battle.Queued(TacticalMessage.ShieldOverflow, battle.Stamp));
        for (int i = 0; i < 5; i++)
        {
            // Stamp 3 runs at turn 4 (the fifth step), then the unit update counts down once.
            battle.Step();
        }

        Assert.Equal((34.0, 39.0), (t.U.EngineDown, t.U.TractorDown));
        Assert.False(t.U.Ready[3]);
        Assert.Equal(0, BattleEngine.Speed(t.U, battle.Sides[1]));
    }

    /// <summary>
    /// The side without active units ends the battle: S[1] (side 2 eliminated), the 4000 ms end countdown, then done;
    /// the result (automatic flag 0) wins the battle for the Alliance in the application.
    /// </summary>
    [GameFact]
    public void EliminationEndsAfterTheCountdown()
    {
        (GameState game, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        battle.Hit(e[0], 1e6, a[0], ratio: true);
        battle.Advance(1);
        Assert.True(battle.Ending);
        Assert.Equal([0, 1, 0, 0, 0, 0, 0], battle.S);
        battle.Advance(3998);
        Assert.False(battle.Done);
        battle.Advance(2);
        Assert.True(battle.Done);
        BattleResult r = battle.Result();
        Assert.False(r.Auto);
        Assert.Equal(0, r.Ships[e[0].Object].Hull);
        Combat.ApplyBattle(game, battle.System, r);
        Assert.Equal(Owner.Alliance, battle.System.BattleWon);
        Assert.True(e[0].Object.Destroyed);
    }

    /// <summary>
    /// Finish re-dock at a normal end (after S): a launched fighter (state 2) docks in the first own capital ship with
    /// room (state 1, carrier = F[5]); H +0 := 0. Get Immediate Result (abort) skips it: the fighter stays launched
    /// (F[5] none).
    /// </summary>
    [GameFact]
    public void FinishRedocksFightersExceptOnAbort()
    {
        uint carrier = Definitions.CapitalShips.First(r => r.Alliance != 0
            && Family.Of(r.Common.Ref) < Families.DeathStar && r.FighterCapacity >= 1).Common.Ref;
        TacticalBattle Make(out TacticalUnit wing, out TacticalUnit ship, out TacticalUnit enemy)
        {
            (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
                [carrier], [SdRef.Make(Families.CapitalShip, 133)]);
            b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
            var b = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
            (wing, ship, enemy) = (b.Units.Single(u => u.Fighter), b.Units.Single(u => u.Side == 0 && !u.Fighter),
                b.Units.Single(u => u.Side == 1));
            return b;
        }
        TacticalBattle battle = Make(out TacticalUnit? wing, out TacticalUnit? ship, out TacticalUnit? enemy);
        Assert.Equal(TacticalUnitState.Active, wing.State);
        battle.Hit(enemy, 1e6, ship, ratio: true);
        battle.Advance(1);
        Assert.Equal((TacticalUnitState.Docked, false), (wing.State, battle.Ui.InCommand));
        Assert.Same(ship.Object, battle.Result().Fighters[wing.Object].Carrier);
        battle = Make(out wing, out _, out _);
        battle.Abort();
        Assert.Equal(TacticalUnitState.Active, wing.State);
        Assert.Null(battle.Result().Fighters[wing.Object].Carrier);
    }

    /// <summary>The tactical strength adds the unit list for both sides; side index 1 also the pending list.</summary>
    [GameFact]
    public void StrengthCountsFightersOnBothSides()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        var before = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        var after = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        before.Step();
        after.Step();
        Assert.True(after.Sides[0].Strength > before.Sides[0].Strength);
    }

    /// <summary>
    /// Target orders: replace (the replace-target order), add (add-target), remove (remove-target) change the UI target
    /// list at once and the simulation list by their group message at the dispatch (stamp base 3 gives turn 4); nearest
    /// enemy (capital ships first); the current target out of every range (r = 2), the fire decision walks the
    /// nearest-enemy list. The ship has no laser, so the refresh took the enemy capital ship nearest to the nav point,
    /// e[1].
    /// </summary>
    [GameFact]
    public void TargetOrdersChangeTheUiListAtOnceAndTheSimulationListLater()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a,
            List<TacticalUnit>? e) = Scene(new Script([1, 1, 1, 1, 0], []), [SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 134),
            SdRef.Make(Families.CapitalShip, 132)], o => { if (o.Owner == Owner.Empire) { o.SetCritical(CriticalSlot.WeaponRecharge, 4); } });
        TacticalGroup g = Tf(battle, a[0]);
        Place(a[0], 0, 0);
        Place(e[0], 0, 200);
        Place(e[1], 0, 30);
        Place(e[2], 0, 300);
        Assert.Equal(e[1], battle.Nearest(a[0].Position, 0));
        Assert.True(battle.Order(g, TacticalMessage.ReplaceTargets, e[0]));
        Assert.True(battle.Order(g, TacticalMessage.AddTarget, e[1]));
        Assert.True(battle.Order(g, TacticalMessage.AddTarget, e[2]));
        Assert.True(battle.Order(g, TacticalMessage.RemoveTarget, e[2]));
        Assert.Equal([e[0], e[1]], g.UiTargets);
        Assert.Empty(battle.TargetList(g));
        Assert.Equal([TacticalMessage.ReplaceTargets, TacticalMessage.AddTarget, TacticalMessage.AddTarget,
            TacticalMessage.RemoveTarget], battle.QueuedKinds());
        for (int i = 0; i < 4; i++)
        {
            battle.Step();
        }

        Assert.Empty(battle.TargetList(g));
        // Turn 4: the stamp-3 messages, then the fire: e[0] out of every range (r = 2) gives aimed at e[1].
        battle.Step();
        Assert.Equal([e[1]], g.NearestEnemy);
        Assert.Equal([e[0], e[1]], battle.TargetList(g));
        Assert.Equal(1, battle.Queued(TacticalMessage.TurbolaserHit, 8));
    }

    /// <summary>
    /// A whole battle with both sides computer-controlled (rebuild, targeting every 6 turns with the tactical
    /// evaluator) and the lines moved closer: it runs on its own generator to the end and the end countdown, and its
    /// result applies; the game generator is untouched.
    /// </summary>
    [GameFact]
    public void ComputerSidesFightToTheEnd()
    {
        (GameState game, StarSystem? x) = Battle();
        long draws = game.Random.Draws;
        var rand = new GameRandom(4242);
        var battle = new TacticalBattle(game, x, Owner.Alliance, (lo, hi) => rand.Between(lo, hi));
        battle.SetComputer(0, true);
        foreach (TacticalUnit u in battle.Units.Where(u => u.Side == 1))
        {
            u.Position = (u.Position.X, 0, u.Position.Z - battle.Size + 30);
        }

        for (int i = 0; i < 3000 && !battle.Done; i++)
        {
            battle.Advance(1000);
        }

        Assert.True(battle.Done);
        Assert.NotEmpty(battle.Shots);
        Assert.Equal(1, battle.S[1] + battle.S[3]);
        Assert.Equal(draws, game.Random.Draws);
        Combat.ApplyBattle(game, x, battle.Result());
        Assert.NotEqual(Owner.None, x.BattleWon);
    }

    /// <summary>
    /// Withdraw: the countdown is at least 30000 ms (30 turns); then side state 3 and, the ship standing on its own
    /// start line (within 8.0), the next frame starts its jump: state 6 and the jump message (stamp 33 gives turn 34:
    /// state 7), 4000 ms of hyperspace frames (state 8, the Retreat message stamp 41 gives turn 42: state 9,
    /// withdrawn); the side's units withdrawn gives S[0] (side 1 withdrew) and S[3].
    /// </summary>
    [GameFact]
    public void WithdrawWaitsThirtyTurnsThenJumps()
    {
        BattleEngine.RetreatAllowedOverride = (_, _) => true;
        try
        {
            (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
                [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
            Tf(battle, a[0]);
            Assert.True(battle.RetreatPossible(0));
            battle.Withdraw(0);
            Assert.Equal(TacticalSideState.WithdrawOrdered, battle.SideState(0));
            Assert.False(battle.RetreatPossible(0));
            while (battle.Turn < 29)
            {
                battle.Advance(TacticalBattle.FrameMs);
            }

            Assert.Equal(TacticalSideState.WithdrawOrdered, battle.SideState(0));
            while (a[0].State == TacticalUnitState.Active)
            {
                battle.Advance(TacticalBattle.FrameMs);
            }

            Assert.Equal((TacticalSideState.Jumping, 30, TacticalUnitState.JumpOrdered),
                (battle.SideState(0), battle.Turn, a[0].State));
            while (a[0].State == TacticalUnitState.JumpOrdered)
            {
                battle.Advance(TacticalBattle.FrameMs);
            }

            Assert.Equal((TacticalUnitState.Accelerating, 35), (a[0].State, battle.Turn));
            while (a[0].State == TacticalUnitState.Accelerating)
            {
                battle.Advance(TacticalBattle.FrameMs);
            }

            // The 80th frame (at 38000 ms) and turn 38 in the same call.
            Assert.Equal((TacticalUnitState.InHyperspace, 39), (a[0].State, battle.Turn));
            while (a[0].State == TacticalUnitState.InHyperspace)
            {
                battle.Advance(TacticalBattle.FrameMs);
            }

            Assert.Equal((TacticalUnitState.Withdrawn, 43), (a[0].State, battle.Turn));
            Assert.True(battle.Ending);
            Assert.Equal([1, 0, 0, 1, 0, 0, 0], battle.S);
        }
        finally { BattleEngine.RetreatAllowedOverride = null; }
    }

    /// <summary>
    /// Type index from the SD string number: every shipped capital ship, fighter and the Death Star has its own index
    /// (none falls back to 0 except record 0); MC30c / Viscount / Liberator = 11 / 12 / 13, the Super Star Destroyer
    /// (type 21), the Alliance fighters X-, Y-, A-, B-wing = 29-32, TIE Fighter 33.
    /// </summary>
    [GameFact]
    public void TypeIndexFromTheStringTable()
    {
        int I(uint t) => BattleEngine.TypeIndex(Definitions, t);
        var all = Definitions.CapitalShips.Select(r =>
            r.Common.Ref).Concat(Definitions.Fighters.Select(r => r.Common.Ref)).ToList();
        var index = all.Select(I).ToList();
        Assert.Equal(38, index.Distinct().Count());
        Assert.Equal(38, all.Count);
        Assert.Equal(0, I(Definitions.CapitalShips[0].Common.Ref));
        Assert.Equal((11, 12, 13, 21),
            (I(SdRef.Make(Families.CapitalShip, 77)), I(SdRef.Make(Families.CapitalShip, 75)),
            I(SdRef.Make(Families.CapitalShip, 76)), I(SdRef.Make(Families.CapitalShip, 134))));
        Assert.Equal((29, 31, 33),
            (I(Refs.XWingSquadron), I(SdRef.Make(Families.Fighter, 1)), I(SdRef.Make(Families.Fighter, 5))));
        IOrderedEnumerable<int> alliance = Definitions.Fighters.Where(r => r.Alliance != 0).Select(r =>
            I(r.Common.Ref)).Order();
        Assert.Equal([29, 30, 31, 32], alliance);
    }

    /// <summary>
    /// Nav-point grid for W = 115 (3 against 5 ships): 105 points; set s has spacing s * 115 / 8 (14.375 ... 57.5), set
    /// 1 the origin and 26 more, sets 2-4 26 each; layer 0 below the plane (y &lt; 0), 1 on it, 2 above; all hidden at
    /// the start.
    /// </summary>
    [GameFact]
    public void NavGridOfFourCubes()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66),
            SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 133)]);
        IReadOnlyList<TacticalNavPoint> p = battle.NavPoints;
        Assert.Equal(105, p.Count);
        Assert.Equal([27, 26, 26, 26], Enumerable.Range(1, 4).Select(s => p.Count(x => x.Set == s)));
        for (int s = 1; s <= 4; s++)
        {
            double d = s * 115 / 8.0;
            Assert.Equal(d, p.Where(x => x.Set == s).Max(x => x.Position.X));
            Assert.All(p.Where(x => x.Set == s), x => Assert.Contains(x.Position.Y, new[] { -d, 0, d }));
            Assert.Equal((9, s == 1 ? 9 : 8, 9),
                (p.Count(x => x.Set == s && x.Layer == 0), p.Count(x => x.Set == s && x.Layer == 1),
                p.Count(x => x.Set == s && x.Layer == 2)));
        }
        Assert.All(p, x => Assert.Equal(Math.Sign(x.Position.Y) + 1, x.Layer));
        Assert.Contains(p, x => x.Set == 1 && x.Position == V3.Zero);
        Assert.All(p, x => Assert.True(x.Hidden));
        Assert.Equal(105, p.Select(x => x.Key).Distinct().Count());
    }

    /// <summary>
    /// Group count of a list of n units in slots lo to hi: 1 for n &lt; 2, else the largest i &lt;= hi with
    /// i * i &lt;= n; the slot count hi - lo + 1 when that is not above it.
    /// </summary>
    [Theory]
    [InlineData(1, 0, 3, 1)]
    [InlineData(3, 0, 3, 1)]
    [InlineData(4, 0, 3, 2)]
    [InlineData(8, 0, 3, 2)]
    [InlineData(9, 0, 3, 3)]
    [InlineData(100, 0, 3, 3)]
    [InlineData(16, 5, 7, 3)]
    [InlineData(4, 3, 3, 1)]
    [InlineData(25, 2, 7, 5)]
    public void GroupCountIsTheSquareRootCappedBySlots(int n, int lo, int hi, int expected) =>
        Assert.Equal(expected, BattleEngine.GroupCount(n, lo, hi));
}
