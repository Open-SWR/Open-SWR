using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using static OpenSWR.Tests.TacticalTests;

namespace OpenSWR.Tests;

/// <summary>Missions, the target refresh, the tactical scorer / evaluator and the computer side.</summary>
public class TacticalAiTests
{
    static bool Has(CapitalShipRecord r, Func<Weapons, uint> w) =>
        new[] { r.Fore, r.Aft, r.Port, r.Starboard }.Any(x => w(x) > 0);
    static uint AllianceShip(Func<CapitalShipRecord, bool> pick) =>
        Definitions.CapitalShips.First(r => r.Alliance != 0 && Family.Of(r.Common.Ref) < Families.DeathStar
        && pick(r)).Common.Ref;
    static uint LaserShip => AllianceShip(r => Has(r, w => w.LaserCannon));
    static uint UnarmedShip =>
        AllianceShip(r => !Has(r, w => w.LaserCannon) && !Has(r, w => w.IonCannon) && !Has(r, w => w.Turbolaser));

    /// <summary>
    /// Target refresh from the group's nav point: a laser leader gives the nearest enemy fighter, an ion / turbolaser
    /// leader gives the nearest enemy capital ship, an unarmed one gives nothing; no fallback to the other type.
    /// </summary>
    [GameFact]
    public void RefreshTakesTheNearestEnemyOfTheLeadersType()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), LaserShip, UnarmedShip],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133)]);
        for (int i = 0; i < 2; i++)
        {
            b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        }

        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        var a = battle.Units.Where(u => u.Side == 0).ToList();
        var ships = battle.Units.Where(u => u.Side == 1 && !u.Fighter).ToList();
        var ties = battle.Units.Where(u => u.Side == 1 && u.Fighter).ToList();
        (TacticalGroup heavy, TacticalGroup laser, TacticalGroup? unarmed) = (a[0].Group!, a[1].Group!, a[2].Group!);
        Assert.Equal(3, new[] { heavy, laser, unarmed }.Distinct().Count());
        foreach (TacticalGroup g in new[] { heavy, laser, unarmed })
        {
            g.Nav!.Point = (0, 0, 0);
        }

        Place(ships[0], 0, 40);
        Place(ships[1], 0, 20);
        Place(ties[0], 0, 10);
        Place(ties[1], 0, 5);
        foreach (TacticalGroup g in new[] { heavy, laser, unarmed })
        {
            battle.RefreshTargets(g);
        }

        Assert.Equal([ships[1]], heavy.NearestEnemy);
        Assert.Equal([ties[1]], laser.NearestEnemy);
        Assert.Empty(unarmed.NearestEnemy);
        foreach (TacticalUnit s in ships)
        {
            s.U.State = TacticalUnitState.Destroyed;
        }

        foreach (TacticalUnit t in ties)
        {
            t.U.State = TacticalUnitState.Withdrawn;
        }

        battle.RefreshTargets(heavy);
        battle.RefreshTargets(laser);
        // Fighters left, but no fallback.
        Assert.Empty(heavy.NearestEnemy);
        Assert.Empty(laser.NearestEnemy);
    }

    /// <summary>
    /// Candidates: a capital ship in state 4 stays (active), a fighter in state 10 (inside a Death Star run) is
    /// dropped; equal threats by their threat field unless a character aboard adds 1.0. TTK distance term: + max(1, |t
    /// - nav| / group speed) * 0.001. Assignment: the UI target list at once, the replace-target order stamped with the
    /// stamp base, the simulation target four turns later.
    /// </summary>
    [GameFact]
    public void TacticalCandidatesScorerAndAssignment()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133)]);
        for (int i = 0; i < 2; i++)
        {
            b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        }

        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        TacticalUnit a = battle.Units.Single(u => u.Side == 0);
        var e = battle.Units.Where(u => u.Side == 1 && !u.Fighter).ToList();
        var ties = battle.Units.Where(u => u.Side == 1 && u.Fighter).ToList();
        e[1].U.State = TacticalUnitState.Recovering;
        ties[0].U.State = TacticalUnitState.DeathStarRun;
        battle.BuildCandidates(0);
        IReadOnlyList<TacticalUnit> c = battle.Candidates(0);
        Assert.Equal([e[0], e[1], ties[1]], c);
        e[1].U.Carried.Add(e[1].Object);
        battle.BuildCandidates(0);
        Assert.Equal([e[1], e[0], ties[1]], battle.Candidates(0));

        TacticalGroup g = a.Group!;
        g.Nav!.Point = (0, 0, 0);
        g.Nav.GroupSpeed = 2;
        Place(e[0], 0, 0);
        double acc = 0;
        double at = battle.TimeToKill(e[0].U, g.G, ref acc);
        Assert.True(at > 0);
        Place(e[0], 0, 30);
        acc = 0;
        Assert.Equal(at + 15 * 0.001, battle.TimeToKill(e[0].U, g.G, ref acc), 9);
        Place(e[0], 0, 1);
        acc = 0;
        Assert.Equal(at + 1 * 0.001, battle.TimeToKill(e[0].U, g.G, ref acc), 9);

        battle.Targeting(0);
        Assert.Single(g.UiTargets);
        Assert.Equal(1, battle.Queued(TacticalMessage.ReplaceTargets, 3));
        Assert.Empty(battle.TargetList(g));
        battle.RunQueued();
        Assert.Equal(g.UiTargets, battle.TargetList(g));
    }

    /// <summary>
    /// Timeline, computer side from turn 0: turn 0 the rebuild posts the GroupDelete message for the setup task forces
    /// and the TaskForceLeave / TaskForceCreate / TaskForceJoin messages for new ones (nobody moved), the targeting
    /// assigns the old groups; turn 4 the old groups are deleted and the new ones get their members; turn 6 the
    /// targeting assigns the new groups (UI list, replace-target order stamped 9); turn 10 the replace-target order
    /// runs (simulation target).
    /// </summary>
    [GameFact]
    public void ComputerRebuildsAndTargetsOnItsTimeline()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> _, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 134)]);
        battle.SetComputer(1, true);
        var old = battle.Groups.Where(g => g.Side == 1 && !g.Fighters).ToList();
        var at = e.Select(u => u.Position).ToList();
        Assert.NotEmpty(old);
        // Turn 0.
        battle.Step();
        Assert.Equal(old.Count, battle.Queued(TacticalMessage.GroupDelete, 3));
        var fresh = battle.Groups.Where(g => g.Side == 1 && !g.Fighters && !old.Contains(g)).ToList();
        Assert.Equal(old.Count, fresh.Count);
        Assert.All(fresh, g => Assert.Empty(g.Units));
        Assert.All(old, g => Assert.Single(g.UiTargets));
        Assert.Equal(at, e.Select(u => u.Position));
        while (battle.Turn < 5)
        {
            // Turns 1-4.
            battle.Step();
        }

        Assert.All(old, g => Assert.DoesNotContain(g, battle.Groups));
        Assert.All(fresh, g => Assert.NotEmpty(g.Units));
        Assert.All(fresh, g => Assert.Empty(g.UiTargets));
        while (battle.Turn < 7)
        {
            // Turns 5-6.
            battle.Step();
        }

        Assert.All(fresh, g => Assert.Single(g.UiTargets));
        Assert.Equal(fresh.Count, battle.Queued(TacticalMessage.ReplaceTargets, 9));
        Assert.All(fresh, g => Assert.Empty(battle.TargetList(g)));
        while (battle.Turn < 11)
        {
            // Turns 7-10.
            battle.Step();
        }

        Assert.All(fresh, g => Assert.Equal(g.UiTargets, battle.TargetList(g)));
    }

    /// <summary>
    /// Openswr deviation: a modded side with five fighter types still gives every squadron a group (four HUD slots; the
    /// fifth type joins slot 0).
    /// </summary>
    [GameFact]
    public void AFifthFighterTypeJoinsAGroupInsteadOfSittingIdle()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        foreach (FighterRecord r in Definitions.Fighters.Take(5))
        {
            b0.System.Add(new GameObject(r.Common.Ref, Owner.Alliance, game.NextId()));
        }

        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        var fighters = battle.Units.Where(u => u.Side == 0 && u.Fighter).ToList();
        Assert.Equal(5, fighters.Count);
        Assert.All(fighters, u => Assert.NotNull(u.Group));
        Assert.All(battle.Ui.Fighters, g => Assert.NotNull(g));
    }

    /// <summary>
    /// Example timing: mission 4 set at turn 10 (the mission order stamped 13) runs at turn 14; that turn's step picks
    /// the first wanted fighter of the side's candidates (done, UI list, replace-target order stamped 17); turns 15-17
    /// nothing; turn 18 the target is set and done cleared; then the skip test keeps it.
    /// </summary>
    [GameFact]
    public void AttackFightersPicksAndWaitsForTheReplace()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        for (int i = 0; i < 2; i++)
        {
            b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        }

        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        battle.Computer[1] = false;
        TacticalGroup wing = battle.Ui.Fighters[0]!;
        while (battle.Turn < 10)
        {
            battle.Step();
        }

        Assert.True(battle.SetMission(wing, TacticalMissionNumber.AttackFighters));
        Assert.Equal(1, battle.Queued(TacticalMessage.SetMission, 13));
        while (battle.Turn < 14)
        {
            battle.Step();
        }

        Assert.Null(wing.Object);
        // Turn 14.
        battle.Step();
        TacticalUnit tie = battle.Candidates(0).First(u => u.Fighter);
        Assert.Equal((TacticalMissionNumber.AttackFighters, true), (wing.Mission, wing.Object!.Done));
        Assert.Equal([tie], wing.UiTargets);
        Assert.Equal(1, battle.Queued(TacticalMessage.ReplaceTargets, 17));
        while (battle.Turn < 18)
        {
            battle.Step();
        }

        Assert.Equal(1, battle.Queued(TacticalMessage.ReplaceTargets));
        // Turn 18.
        battle.Step();
        Assert.Equal([tie], battle.TargetList(wing));
        Assert.Equal(0, battle.Queued(TacticalMessage.ReplaceTargets));
        battle.Step();
        // Kept by the skip test (TTK below 300).
        Assert.Equal(0, battle.Queued(TacticalMessage.ReplaceTargets));
    }

    /// <summary>
    /// Fighter rule 4: the first frame that finds the group's target dead sets the target-dead flag and still moves;
    /// from the next frame the group's nav point stays put; the add-target order leaves the flag, the remove-target
    /// order clears it and the nav point is driven again.
    /// </summary>
    [GameFact]
    public void FighterGroupStopsAfterItsTargetDies()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        for (int i = 0; i < 2; i++)
        {
            b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        }

        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        battle.Computer[1] = false;
        TacticalGroup wing = battle.Ui.Fighters[0]!;
        var ties = battle.Units.Where(u => u.Side == 1 && u.Fighter).ToList();
        battle.Order(wing, TacticalMessage.ReplaceTargets, ties[0]);
        battle.RunQueued();
        wing.Nav!.Point = (0, 0, 0);
        // Set per turn by the group update; no turn runs here.
        wing.Nav.GroupSpeed = 10;
        Place(ties[0], 0, 60);
        Place(ties[1], 0, -60);
        battle.Frame(TacticalBattle.FrameMs);
        V3 moved = wing.NavPoint;
        Assert.NotEqual((V3)(0, 0, 0), moved);
        ties[0].U.State = TacticalUnitState.Destroyed;
        // Finds it dead: notification, still moves this frame.
        battle.Frame(TacticalBattle.FrameMs);
        Assert.NotEqual(moved, wing.NavPoint);
        V3 held = wing.NavPoint;
        for (int i = 0; i < 5; i++)
        {
            battle.Frame(TacticalBattle.FrameMs);
        }

        Assert.Equal(held, wing.NavPoint);
        // The add-target order does not clear the target-dead flag.
        battle.Order(wing, TacticalMessage.AddTarget, ties[1]);
        battle.RunQueued();
        battle.Frame(TacticalBattle.FrameMs);
        Assert.Equal(held, wing.NavPoint);
        // The remove-target order clears it; ties[1] becomes current.
        battle.Order(wing, TacticalMessage.RemoveTarget, ties[0]);
        battle.RunQueued();
        Assert.Equal([ties[1]], battle.TargetList(wing));
        battle.Frame(TacticalBattle.FrameMs);
        Assert.NotEqual(held, wing.NavPoint);
    }

    /// <summary>Worked examples at W = 115: Left / Right Hook, Hammer, Anvil, and side 1's Left Hook.</summary>
    [GameFact]
    public void HookPickersFollowTheWorkedExamples()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [.. Enumerable.Repeat(SdRef.Make(Families.CapitalShip, 66), 5)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133),
            SdRef.Make(Families.CapitalShip, 133)]);
        Assert.Equal(115, battle.Size);
        TacticalGroup g = a[0].Group!;
        V3 Pick(TacticalGroup grp, TacticalMissionNumber m, V3 n, V3 c, params (TacticalUnit U, V3 At)[] targets)
        {
            battle.MissionMessage(grp, m);
            grp.Nav!.Point = n;
            grp.G.Target = targets.Length > 0 ? targets[0].U.U : null;
            grp.More.Clear();
            foreach ((TacticalUnit u, V3 p) in targets)
            {
                u.Position = p;
            }

            foreach ((TacticalUnit u, V3 _) in targets.Skip(1))
            {
                grp.More.Add(u);
            }

            battle.Hook(grp, c);
            Assert.True(grp.Object!.Hooked);
            return grp.UiNav.Single().Position;
        }
        V3 n = (0, 0, -57.5);
        V3 c = (0, 0, 57.5);
        Assert.Equal(new V3(-28.75, 0, 28.75),
            Pick(g, TacticalMissionNumber.LeftHook, n, c, (e[0], (-10, 0, 57.5)), (e[1], (5, 0, 57.5))));
        Assert.Equal(TacticalMessage.ReplaceNavPoints, battle.QueuedKinds()[^1]);
        Assert.Equal(new V3(28.75, 0, 28.75),
            Pick(g, TacticalMissionNumber.RightHook, n, c, (e[0], (-10, 0, 57.5)), (e[1], (10, 0, 57.5))));
        Assert.Equal(new V3(0, -28.75, 28.75), Pick(g, TacticalMissionNumber.Hammer, n, c, (e[0], (0, 8, 57.5))));
        Assert.Equal(new V3(0, 28.75, 28.75), Pick(g, TacticalMissionNumber.Anvil, n, c, (e[0], (0, 8, 57.5))));
        // Side 1, d = (0, 0, -115): Left Hook D = (1, 0, 0).
        TacticalGroup h = e[2].Group!;
        Assert.Equal(new V3(28.75, 0, -28.75),
            Pick(h, TacticalMissionNumber.LeftHook, (0, 0, 57.5), (0, 0, -57.5), (a[1], (10, 0, -57.5))));
    }

    /// <summary>
    /// Recover: the X-wing reserves a place on the first active own ship with room (the reserve message: carrier
    /// assigned), docks within 2.0 of the launch point (the dock message: state 5, carrier field = 4, hangar count + 1,
    /// landed list, its emptied group deleted). With only full hangars: the "no carrier" voice, the fighter button back
    /// and mission 0.
    /// </summary>
    [GameFact]
    public void RecoverReservesDocksOrGivesUp()
    {
        uint carrier = AllianceShip(r => r.FighterCapacity >= 1 && r.TotalAttackStrength > 0),
            plain = AllianceShip(r => r.FighterCapacity == 0);
        foreach (bool room in new[] { true, false })
        {
            (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
                [room ? carrier : plain], [SdRef.Make(Families.CapitalShip, 133)]);
            b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
            var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
            battle.Computer[1] = false;
            TacticalUnit ship = battle.Units.Single(u => u.Side == 0 && !u.Fighter);
            TacticalUnit x = battle.Units.Single(u => u.Side == 0 && u.Fighter);
            TacticalGroup wing = x.Group!;
            Assert.True(battle.SetMission(wing, TacticalMissionNumber.Recover));
            Assert.Null(battle.Ui.Fighters[0]);
            battle.RunQueued();
            // The hangar's launch point.
            x.Position = ship.Position - new V3(0, ship.HalfHeight, 0);
            // Turn 0.
            battle.Step();
            if (!room)
            {
                Assert.Equal([139], battle.Ui.Voices);
                Assert.Same(wing, battle.Ui.Fighters[0]);
                Assert.Equal(TacticalMissionNumber.None, wing.UiMission);
                Assert.Equal(1, battle.Queued(TacticalMessage.SetMission, 3));
                continue;
            }
            Assert.Equal(TacticalRecovery.PlaceReserved, x.Recovery);
            Assert.Equal(1, battle.Queued(TacticalMessage.CarrierAssignment, 3));
            while (battle.Turn < 5)
            {
                // Turn 4: the reserve message, then the step posts the dock message.
                battle.Step();
            }

            Assert.Equal((TacticalRecovery.Docking, ship.U), (x.Recovery, x.U.Carrier));
            Assert.Equal(1, battle.Queued(TacticalMessage.FighterDock, 7));
            while (battle.Turn < 9)
            {
                battle.Step();
            }

            Assert.Equal((TacticalRecovery.Docked, TacticalUnitState.Recovered, 1),
                (x.Recovery, x.State, ship.U.Docked));
            Assert.Empty(wing.Units);
            Assert.DoesNotContain(wing, battle.Groups);
            Assert.DoesNotContain(x, battle.Taking);
        }
    }

    /// <summary>
    /// Observe makes the local side computer-controlled; its next targeting rebuilds (old buttons freed, the new task
    /// forces bound to buttons k + 1, the old groups gone four turns later); back to command nothing is rebuilt;
    /// Observe again rebuilds again.
    /// </summary>
    [GameFact]
    public void ObserveRebuildsAndRebindsTheButtons()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133)]);
        TacticalUi ui = battle.Ui;
        TacticalGroup?[] before = ui.TaskForces.ToArray();
        Assert.NotNull(before[0]);
        ui.Command(TacticalCommand.ComputerControl);
        ui.Frame();
        Assert.True(battle.Computer[0]);
        Assert.False(ui.InCommand);
        battle.Step();
        Assert.NotNull(ui.TaskForces[0]);
        Assert.NotSame(before[0], ui.TaskForces[0]);
        Assert.Same(ui.TaskForces[0], a[0].UiGroup);
        while (battle.Turn < 5)
        {
            battle.Step();
        }

        Assert.DoesNotContain(before[0], battle.Groups);
        TacticalGroup?[] second = ui.TaskForces.ToArray();
        ui.Command(TacticalCommand.ComputerControl);
        ui.Frame();
        Assert.False(battle.Computer[0]);
        for (int i = 0; i < 8; i++)
        {
            battle.Step();
        }

        Assert.Equal(second, ui.TaskForces);
        ui.Command(TacticalCommand.ComputerControl);
        ui.Frame();
        // The countdown stood still while human (2 left): the rebuild comes at the second computer turn.
        battle.Step();
        Assert.Same(second[0], ui.TaskForces[0]);
        battle.Step();
        Assert.NotSame(second[0], ui.TaskForces[0]);
    }

    /// <summary>The computer withdraw waits while a Death Star run is in progress (a mission-6 object lives).</summary>
    [GameFact]
    public void DeathStarRunBlocksTheComputerWithdraw()
    {
        BattleEngine.RetreatAllowedOverride = (_, _) => true;
        try
        {
            foreach (bool run in new[] { false, true })
            {
                (GameState game, TacticalBattle b0, List<TacticalUnit> _,
                    List<TacticalUnit> _) = Scene(new Script([], []),
                    [.. Enumerable.Repeat(SdRef.Make(Families.CapitalShip, 66), 4)],
                    [SdRef.Make(Families.CapitalShip, 133)]);
                b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
                var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
                Assert.True(battle.Computer[1]);
                // Own / E = 0 (no controllers: threshold 0).
                battle.Units.Single(u => u.Side == 1).U.Hull = 0;
                if (run)
                {
                    battle.MissionMessage(battle.Ui.Fighters[0]!, TacticalMissionNumber.AttackDeathStar);
                }

                Assert.Equal(run, battle.DeathStarRun);
                battle.Step();
                Assert.Equal(run ? TacticalSideState.Fighting : TacticalSideState.WithdrawOrdered, battle.SideState(1));
            }
        }
        finally { BattleEngine.RetreatAllowedOverride = null; }
    }
}
