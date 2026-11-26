using OpenSWR.Data.Dat;
using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Tactical movement: kinematics, placement, bands, separation and nav point orders.</summary>
public partial class TacticalTests
{
    /// <summary>
    /// Worked table (no officers, no crits, no drag): speed = 1 + Unk3C * 0.24 (capital) / 0.4 (fighter), M and turn
    /// rate (M * pi/18 when M &gt; 1; the Super Star Destroyer capped to pi/60); SpeedCH 2 halves the speed; engines
    /// down gives speed 0, maneuverability 1.
    /// </summary>
    [GameFact]
    public void KinematicsFromTheWorkedTable()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 67), SdRef.Make(Families.CapitalShip, 72)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 134)]);
        // X-wing.
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        // A-wing.
        b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 1), Owner.Alliance, game.NextId()));
        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        var u = battle.Units.ToDictionary(t => t.Object.Type);
        (uint Type, double Speed, double M, double Turn)[] table =
        [
            // Imperial I Star Destroyer.
            (SdRef.Make(Families.CapitalShip, 133), 1.96, 2, 2 * Math.PI / 18),
            // Nebulon-B.
            (SdRef.Make(Families.CapitalShip, 67), 1.72, 3, Math.PI / 6),
            // Corellian Gunship.
            (SdRef.Make(Families.CapitalShip, 72), 3.40, 5, 5 * Math.PI / 18),
            // Super Star Destroyer (type 21).
            (SdRef.Make(Families.CapitalShip, 134), 1.48, 2, Math.PI / 60),
            // X-wing.
            (Refs.XWingSquadron, 4.20, 6, Math.PI / 3),
            // A-wing.
            (SdRef.Make(Families.Fighter, 1), 5.40, 9, Math.PI / 2),
        ];
        foreach ((uint type, double speed, double m, double turn) in table)
        {
            Assert.Equal(speed, battle.Speed(u[type]), 6);
            Assert.Equal(m, battle.Maneuverability(u[type]), 6);
            Assert.Equal(turn, u[type].TurnRate, 9);
        }
        TacticalUnit isd = u[SdRef.Make(Families.CapitalShip, 133)];
        isd.U.SpeedCh = 2;
        Assert.Equal(0.98, battle.Speed(isd), 6);
        isd.U.EngineDown = 30;
        Assert.Equal((0.0, 1.0), (battle.Speed(isd), battle.Maneuverability(isd)));
        Assert.False(battle.CanJump(isd));
    }

    /// <summary>
    /// Placement and edges with the setup task forces: 3 against 5 ships gives W = 115; lines at z = -/+ 57.5; three
    /// equal ships make one task force (g = 1): the leader at x = 0, the others in its line slots (n = 2 gives x - 12,
    /// n = 3 gives x + 12), on HUD button 1; five make two (g = 2, stride 2): leaders at heights 0 and +8, the fifth
    /// ship the second group's slot 3; side 1's slots mirror x; no HUD slots for side 1; no messages; clamp +/-
    /// (2/3)*W.
    /// </summary>
    [GameFact]
    public void PlacementAndEdges()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66),
            SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 133)]);
        Assert.Equal(115, battle.Size);
        Assert.Equal([0.0, -12, 12], a.Select(u => u.Position.X));
        Assert.All(a, u => Assert.Equal((-57.5, 0.0), (u.Position.Z, u.Position.Y)));
        Assert.Same(battle.Ui.TaskForces[0], a[0].Group);
        Assert.All(a, u => Assert.Same(a[0].Group, u.UiGroup));
        Assert.Equal([a[0], a[1], a[2]], a[0].Group!.Units);
        Assert.Equal([0.0, 12, 0, 12, -12], e.Select(u => u.Position.X));
        Assert.Equal([0.0, 0, 8, 8, 8], e.Select(u => u.Position.Y));
        Assert.All(e, u => Assert.Equal((57.5, -1.0), (u.Position.Z, u.Heading.Z)));
        Assert.Equal((e[0].Group, e[2].Group), (e[1].Group, e[4].Group));
        Assert.NotSame(e[0].Group, e[2].Group);
        Assert.Empty(battle.QueuedKinds());
        // The frame clamp: +/- (2/3)*W = +/- 76.67.
        a[0].Position = (0, 0, -100);
        battle.Frame(TacticalBattle.FrameMs);
        Assert.Equal(-115 * (double)(float)(2.0 / 3), a[0].Position.Z, 9);
    }

    /// <summary>
    /// Slot offsets: line (spacing 12, ISD-sized members, side 0 heading +z): n = 2 gives (12, 0, 0), 3 gives (-12, 0,
    /// 0), 4 gives (24, 0, 0), 5 gives (-24, 0, 0); side 1 mirrors x; sphere n = 1 gives (0, 0, 12.5), 2 gives (0, 0,
    /// -12.5), 7 gives 12.5/sqrt 3 * (1, 1, 1), 23 gives (0, 0, 15.625); fighter n = 1 gives 0, others of length 1.
    /// </summary>
    [GameFact]
    public void SlotOffsets()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 133)], [SdRef.Make(Families.CapitalShip, 133)]);
        TacticalUnit u = a[0];
        battle.SetBox(u, 1.18, 0.54, 2.14);
        Assert.Equal((0.5, 2.44), (u.HalfHeight, Math.Round(u.Size, 2)));
        V3 Line(int key, int n) =>
            TacticalBattle.SlotOffset(new Navigator(TacticalFormation.Line, key) { MaxCount = n }, n, u);
        Assert.Equal([V3.Zero, new V3(12, 0, 0), new V3(-12, 0, 0), new V3(24, 0, 0), new V3(-24, 0, 0)],
            Enumerable.Range(1, 5).Select(n => Line(1, n) + V3.Zero));
        Assert.Equal(new V3(-12, 0, 0), Line(1000001, 2) + V3.Zero);
        V3 Sphere(int n) => TacticalBattle.SlotOffset(new Navigator(TacticalFormation.Sphere, 1), n, u);
        Assert.Equal(new V3(0, 0, 12.5), Sphere(1));
        Assert.Equal(new V3(0, 0, -12.5), Sphere(2));
        double k = 12.5 / Math.Sqrt(3);
        foreach (double c in new[] { Sphere(7).X, Sphere(7).Y, Sphere(7).Z })
        {
            Assert.Equal(k, c, 9);
        }

        Assert.Equal(new V3(0, 0, 15.625), Sphere(23));
        var fighter = new Navigator(TacticalFormation.Fighter, 1);
        Assert.Equal(V3.Zero, TacticalBattle.SlotOffset(fighter, 1, u));
        for (int n = 2; n < 8; n++)
        {
            Assert.Equal(1, TacticalBattle.SlotOffset(fighter, n, u).Length, 9);
        }
    }

    /// <summary>
    /// Weapon band, one ISD against a Nebulon-B: pieces [0, 17] 2920, (17, 35] 3040, (35, 50] 1040, (50, 60] -960; A =
    /// 0, best (17, 35] gives band [17, 35]. Viscount against the Nebulon-B: A = 70 - 60 = 10, band [17, 40]. Mode 1:
    /// band [0, 2.5].
    /// </summary>
    [GameFact]
    public void WeaponBandExamples()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 75)],
            [SdRef.Make(Families.CapitalShip, 67)]);
        (TacticalGroup isd, TacticalGroup viscount, TacticalUnit? nebulon) = (Tf(battle, a[0]), Tf(battle, a[1]), e[0]);
        isd.G.Target = viscount.G.Target = nebulon.U;
        List<(double Lo, double Hi, double V)> pieces = battle.Pieces(isd, nebulon, out double rt, out double rm);
        Assert.Equal((60.0, 50.0), (rt, rm));
        Assert.Equal([(0.0, 17.0), (17, 35), (35, 50), (50, 60)], pieces.Select(p => (p.Lo, p.Hi)));
        double[] values = [2920, 3040, 1040, -960];
        for (int i = 0; i < 4; i++)
        {
            // The float factors (0.167 for 1/6).
            Assert.InRange(pieces[i].V, values[i] - 5, values[i] + 5);
        }

        battle.UpdateBand(isd);
        Assert.Equal((17.0, 35.0, 23.0), (isd.Range.Lo, isd.Range.Hi, isd.Range.Distance));
        battle.UpdateBand(viscount);
        Assert.Equal((17.0, 40.0, 10.0), (viscount.Range.Lo, viscount.Range.Hi, viscount.Range.Distance));
        Assert.True(battle.OrderMode(isd, TacticalTactic.Surround));
        for (int i = 0; i < 5; i++)
        {
            // The tactic order stamped 3 runs at turn 4: the surround range object, sphere formation.
            battle.Step();
        }

        Assert.Equal((0.0, 2.5, 5.0, TacticalFormation.Sphere),
            (isd.Range.Lo, isd.Range.Hi, isd.Range.Distance, isd.Formation));
    }

    /// <summary>
    /// Fighter band, X-wings against TIE fighters: one piece [0, 12] with the net value 432 (1152 - 720); A = 0 gives
    /// the field value 4, band [5, 12] (lo raised to 5).
    /// </summary>
    [GameFact]
    public void FighterBandExample()
    {
        var game = new GameState(new GameSettings(Owner.Empire, 1, 0, 0, 12345), Definitions);
        var sectors = Definitions.Sectors.ToDictionary(r => r.Common.Index, r => new Sector(r));
        SystemRecord r0 = Definitions.Systems[0];
        var x = new StarSystem(r0, sectors[r0.SectorIndex]) { Explored = true };
        game.Systems.Add(x);
        x.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        x.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        var battle = new TacticalBattle(game, x, Owner.Alliance, new Script([], []).Draw);
        (TacticalUnit wing, TacticalUnit? tie) = (battle.Units.Single(u => u.Side == 0),
            battle.Units.Single(u => u.Side == 1));
        TacticalGroup g = wing.Group!;
        g.G.Target = tie.U;
        List<(double Lo, double Hi, double V)> pieces = battle.Pieces(g, tie, out _, out _);
        Assert.Equal((0.0, 12.0), (pieces.Single().Lo, pieces.Single().Hi));
        Assert.Equal(432, pieces.Single().V, 0);
        battle.UpdateBand(g);
        Assert.Equal((5.0, 12.0, 4.0), (g.Range.Lo, g.Range.Hi, g.Range.Distance));
    }

    /// <summary>
    /// Turning: ISD turn rate 2pi/18, error 90 deg, 50 ms frame gives f = 0.0111, 1.0 deg per frame; f >= 1 gives the
    /// desired heading.
    /// </summary>
    [Fact]
    public void TurnStepExample()
    {
        (V3 h, double theta) = TacticalBattle.TurnStep(new V3(0, 0, 1), new V3(1, 0, 0), Math.PI / 2, 2 * Math.PI / 18,
            50);
        // Toward +x: negative about y.
        Assert.Equal(-Math.PI / 180, theta, 9);
        Assert.Equal(Math.Sin(Math.PI / 180), h.X, 9);
        Assert.Equal((new V3(1, 0, 0), Math.PI / 2),
            TacticalBattle.TurnStep(new V3(0, 0, -1), new V3(1, 0, 0), Math.PI / 2, 100, 50));
    }

    /// <summary>
    /// Vertical separation: two ISDs (h = 0.5) level at y = 0, 2.5 apart (inside each other's query box, not
    /// overlapping), both moving at e = 1.96: the lower key descends, the higher climbs, 0.4 * 1.96 * 0.05 = 0.0392 per
    /// 50 ms frame each, until the gap is 1.0 (13 frames ~ 0.64 s). Nothing moves before turn counter 3.
    /// </summary>
    [GameFact]
    public void VerticalSeparation()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133)],
            [SdRef.Make(Families.CapitalShip, 133)]);
        foreach (TacticalUnit u in a)
        { battle.SetBox(u, 1.18, 0.54, 2.14); Tf(battle, u); }
        a[0].Position = (0, 0, 0);
        a[1].Position = (2.5, 0, 0);
        // Turns 0-2: no frame update yet.
        battle.Advance(2000);
        Assert.Equal((V3)(0, 0, 0), a[0].Position);
        foreach (TacticalUnit u in a)
        {
            u.Group!.Nav!.Point = u.Position + new V3(0, 0, 100);
        }

        for (int i = 0; i < 12; i++)
        {
            battle.Frame(TacticalBattle.FrameMs);
        }

        Assert.InRange(a[1].Position.Y - a[0].Position.Y, 0.9, 0.99);
        Assert.Equal(-12 * 0.4 * 1.96 * 0.05, a[0].Position.Y, 6);
        battle.Frame(TacticalBattle.FrameMs);
        Assert.Equal(1.0, a[1].Position.Y - a[0].Position.Y, 9);
        Assert.True(a[0].Position.Y < 0 && a[1].Position.Y > 0);
        double y0 = a[0].Position.Y;
        battle.Frame(TacticalBattle.FrameMs);
        Assert.Equal(y0, a[0].Position.Y);
    }

    /// <summary>
    /// Pursuit: a task force of one ISD with a Nebulon-B as target (no fire, the Nebulon holds): the nav point advances
    /// at 0.95 * 1.96 = 1.862 u/s toward the target until L <= 33 (inside the band [17, 35]: lo <= L + 2 <= hi), from
    /// 103 apart after about 70 / 1.862 ~ 38 s after the order's message (turn 4); the ship follows its slot.
    /// </summary>
    [GameFact]
    public void TaskForceClosesToItsBand()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 133)], [SdRef.Make(Families.CapitalShip, 67)]);
        TacticalGroup g = Tf(battle, a[0]);
        // The simulation list at turn 4.
        Assert.True(battle.Order(g, TacticalMessage.ReplaceTargets, e[0]));
        Assert.Equal(103, battle.Size);
        double L() => (e[0].Position - g.NavPoint).Length;
        int stopped = -1;
        for (int t = 0; t < 80; t++)
        {
            battle.Advance(1000);
            if (stopped < 0 && g.Nav!.Velocity.IsZero && battle.Turn > 6)
            {
                stopped = battle.Turn;
            }
        }
        Assert.InRange(L(), 32.9, 33.0);
        Assert.InRange(stopped, 41, 44);
        Assert.InRange((g.NavPoint - a[0].Position).Length, 0, 1.0);
        Assert.Equal(51.5, e[0].Position.Z);
    }

    /// <summary>
    /// Nav points: the nav replace order with a grid point changes the UI list at once and the simulation list one turn
    /// after its stamp; the formation moves to the point (line mover, r = 1) and drops it from the simulation and the
    /// UI list on arrival the set-nav-point order sets the nav point at once when it runs.
    /// </summary>
    [GameFact]
    public void NavPointOrders()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 133)], [SdRef.Make(Families.CapitalShip, 67)]);
        TacticalGroup g = Tf(battle, a[0]);
        TacticalNavPoint wp = battle.NavPoints.First(p => p.Set == 1 && p.Layer == 1 && p.Position.X > 0
            && p.Position.Z < 0);
        Assert.Equal(new V3(12.875, 0, -12.875), wp.Position);
        Assert.True(battle.OrderNav(g, TacticalMessage.ReplaceNavPoints, wp));
        Assert.Equal([wp], g.UiNav);
        for (int i = 0; i < 4; i++)
        {
            battle.Step();
        }

        Assert.Empty(g.Waypoints);
        // Turn 4: stamp 3 dispatched.
        battle.Step();
        Assert.Equal([wp], g.Waypoints);
        for (int t = 0; t < 60 && g.Waypoints.Count > 0; t++)
        {
            battle.Advance(1000);
        }

        Assert.Empty(g.Waypoints);
        Assert.Empty(g.UiNav);
        Assert.InRange((g.NavPoint - wp.Position).Length, 0, 1.0);
        Assert.True(battle.OrderPoint(g, new V3(-30, 0, -30)));
        battle.Advance(5000);
        Assert.Equal(-30, g.NavPoint.X, 0);
    }
}
