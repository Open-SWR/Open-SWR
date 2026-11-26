using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using static OpenSWR.Tests.TacticalTests;

namespace OpenSWR.Tests;

/// <summary>The UI controller, its modes and order tables, commands, boxes and cameras.</summary>
public class TacticalUiTests
{
    /// <summary>
    /// Three Alliance ships against two Imperial ones, the Alliance local and in command; the Empire
    /// computer-controlled. The own ships leave their setup task force first, so the tests start from free HUD slots.
    /// </summary>
    static (TacticalBattle B, TacticalUi Ui, List<TacticalUnit> A, List<TacticalUnit> E) Setup(int ships = 3)
    {
        (GameState _, TacticalBattle b, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [.. Enumerable.Repeat(SdRef.Make(Families.CapitalShip, 66), ships)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133)]);
        b.Computer[1] = true;
        foreach (TacticalUnit u in a)
        {
            b.LeaveTaskForce(u);
        }

        b.RunQueued();
        Assert.All(b.Ui.TaskForces, Assert.Null);
        return (b, b.Ui, a, e);
    }

    static string K(IEnumerable<object> xs) =>
        string.Join(",", xs.Select(x => x is TacticalUnit u ? u.Key : ((TacticalNavPoint)x).Key));

    static void Left(TacticalUi ui, object? hit, bool ctrl = false) { ui.LeftDown(hit, ctrl); ui.Frame(); }
    static void Right(TacticalUi ui, object? hit, bool ctrl = false) { ui.RightDown(hit, ctrl); ui.Frame(); }
    static void Do(TacticalUi ui, TacticalCommand command) { ui.Command(command); ui.Frame(); }
    /// <summary>The mode of the screen with its task-force slot or fighter colour (0 for the other modes).</summary>
    static (TacticalModeId Mode, int Index) ModeOf(TacticalUi ui) => ui.Current switch
    {
        TacticalUi.TaskForceMode t => (TacticalModeId.TaskForce, t.Slot),
        TacticalUi.FighterMode f => (TacticalModeId.FighterGroup, f.Colour),
        _ => (ui.Current.Id, 0),
    };

    static TacticalNavPoint ShownNav(TacticalBattle b, TacticalUi ui, int i = 0)
    {
        if (!ui.NavShown[0])
        {
            // Nav button 4 gives list 0 (set 1).
            Do(ui, TacticalCommand.NavList1);
        }

        return b.NavPoints.Where(p => p.Set == 1).ElementAt(i);
    }

    /// <summary>
    /// Selecting: a plain left click passes through the empty pick ( gives idle) and selects: own gives own-ship mode
    /// (its page), enemy gives enemy mode (marked), nav point gives nav mode; hidden nav points cannot be picked;
    /// observing, a right click only selects.
    /// </summary>
    [GameFact]
    public void LeftClickSelects()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        Left(ui, a[1]);
        Assert.Equal((TacticalModeId.OwnShip, a[1], TacticalPage.Ship), (ui.Current.Id, ui.Info, ui.Page));
        Assert.Equal(TacticalBox.Selected, ui.Box(a[1]));
        Left(ui, e[0]);
        Assert.Equal((TacticalModeId.Enemy, TacticalBox.Marked), (ui.Current.Id, ui.Box(e[0])));
        Left(ui, null);
        Assert.Equal((TacticalModeId.Idle, TacticalPage.Empty), (ui.Current.Id, ui.Page));
        // Hidden: nothing after the empty pick.
        Left(ui, b.NavPoints[0]);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        TacticalNavPoint n = ShownNav(b, ui);
        Left(ui, n);
        Assert.Equal((TacticalModeId.NavPoint, TacticalNavStyle.Other), (ui.Current.Id, ui.NavStyle(n)));
        Left(ui, a[0]);
        // Observe.
        Do(ui, TacticalCommand.ComputerControl);
        Assert.False(ui.InCommand);
        Right(ui, e[1]);
        Assert.Equal(TacticalModeId.Enemy, ui.Current.Id);
        Assert.Empty(b.QueuedKinds());
    }

    /// <summary>
    /// Own-ship mode, own unit: ctrl 0 = escort (S's unassigned task force, else a new one; voice; replace order;
    /// mission 1), S leaving a numbered task force; ctrl 1 = multi-selection {S, U}.
    /// </summary>
    [GameFact]
    public void OwnShipEscortsAndMultiSelects()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup();
        Left(ui, a[0]);
        // Empty slot 4 in own-ship mode gives numbered task force of {S}
        Do(ui, TacticalCommand.TaskForce4);
        Assert.Equal((TacticalModeId.TaskForce, 3), ModeOf(ui));
        TacticalGroup numbered = ui.TaskForces[3]!;
        Left(ui, a[0]);
        Right(ui, a[1]);
        TacticalGroup t = a[0].UiGroup!;
        Assert.NotSame(numbered, t);
        // Its last member left: slot freed.
        Assert.Null(ui.TaskForces[3]);
        Assert.Equal((K([a[1]]), TacticalMissionNumber.Escort, TacticalModeId.OwnShip),
            (K(t.UiTargets), t.UiMission, ui.Current.Id));
        Assert.Equal([119], ui.Voices);
        // T is now unassigned: kept.
        Right(ui, a[2]);
        Assert.Same(t, a[0].UiGroup);
        // As read: the replace order, then the setter's rule 2 (old UI mission 1) clears the UI target list again; at
        // the dispatch the mission-message handler (old mission 1) clears the simulation list after the replace order
        // has set it.
        Assert.Empty(t.UiTargets);
        b.RunQueued();
        Assert.Empty(b.TargetList(t));
        Right(ui, a[1], ctrl: true);
        TacticalUi.MultiMode multi = Assert.IsType<TacticalUi.MultiMode>(ui.Current);
        Assert.Equal([a[0], a[1]], multi.Selection);
    }

    /// <summary>
    /// Own-ship mode, enemy unit and nav points: ctrl 0 = mission 0 + replace (voice with no nav points); ctrl 1 = add
    /// / remove (Escort: mission 0 + replace); not attackable gives enemy mode; nav ctrl 0 = replace (voice), ctrl 1 =
    /// add / remove; Space = the nearest enemy capital ship.
    /// </summary>
    [GameFact]
    public void OwnShipAttacksAndNavigates()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        Left(ui, a[0]);
        Right(ui, e[1]);
        TacticalGroup t = a[0].UiGroup!;
        Assert.Equal((K([e[1]]), TacticalMissionNumber.None), (K(t.UiTargets), t.UiMission));
        Assert.Equal([59], ui.Voices);
        Right(ui, e[0], ctrl: true);
        Assert.Equal([e[1], e[0]], t.UiTargets);
        Right(ui, e[1], ctrl: true);
        Assert.Equal([e[0]], t.UiTargets);
        Assert.Equal(TacticalBox.Primary, ui.Box(e[0]));
        TacticalNavPoint n0 = ShownNav(b, ui, 0);
        TacticalNavPoint n1 = ShownNav(b, ui, 1);
        Right(ui, n0);
        Assert.Equal((K([n0]), 0), (K(t.UiNav), t.UiTargets.Count));
        Assert.Equal(33, ui.Voices[^1]);
        Right(ui, n1, ctrl: true);
        Assert.Equal([n0, n1], t.UiNav);
        Assert.Equal((TacticalNavStyle.First, TacticalNavStyle.Other), (ui.NavStyle(n0), ui.NavStyle(n1)));
        Right(ui, n0, ctrl: true);
        Assert.Equal([n1], t.UiNav);
        // Space.
        Do(ui, TacticalCommand.Space);
        Assert.Equal([b.Nearest(a[0].Position, 0)!], t.UiTargets);
        Assert.False(t.UiTargets[0].Fighter);
        e[1].U.State = TacticalUnitState.Accelerating;
        Right(ui, e[1]);
        Assert.Equal(TacticalModeId.Enemy, ui.Current.Id);
    }

    /// <summary>
    /// The mission page makes a new task force for S every time (voice); the tactic too (the tactic order); next /
    /// previous walk the side's capital ships with wrap; S inactive gives idle.
    /// </summary>
    [GameFact]
    public void OwnShipMissionsAndCycling()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup();
        Left(ui, a[0]);
        ui.AssignMission(TacticalMissionNumber.AttackCapitalShips);
        TacticalGroup first = a[0].UiGroup!;
        ui.AssignMission(TacticalMissionNumber.AttackFighters);
        Assert.NotSame(first, a[0].UiGroup);
        Assert.Equal((TacticalMissionNumber.AttackFighters, 119), (a[0].UiGroup!.UiMission, ui.Voices[^1]));
        ui.AssignTactic(TacticalTactic.Surround);
        Assert.Equal(TacticalTactic.Surround, a[0].UiGroup!.Tactic);
        ui.Cycle(false);
        ui.Frame();
        Assert.Equal(a[2], ((TacticalUi.OwnShipMode)ui.Current).S);
        ui.Cycle(true);
        ui.Frame();
        Assert.Equal(a[0], ((TacticalUi.OwnShipMode)ui.Current).S);
        a[0].U.State = TacticalUnitState.Destroyed;
        ui.Frame();
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
    }

    /// <summary>
    /// Multi-selection: ctrl 1 adds / removes (one left gives own-ship mode); own U ctrl 0 gives numbered task force in
    /// the first free slot escorting U (mission 1, TF voice) gives TF mode; enemy with a slot gives voice + k, pending
    /// target, TF mode.
    /// </summary>
    [GameFact]
    public void MultiSelectionMakesNumberedTaskForces()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        Left(ui, a[0]);
        Left(ui, a[1], ctrl: true);
        Left(ui, a[2], ctrl: true);
        var multi = (TacticalUi.MultiMode)ui.Current;
        Assert.Equal([a[0], a[1], a[2]], multi.Selection);
        // Every selected unit is yellow.
        Assert.All(a, u => Assert.Equal(TacticalBox.Selected, ui.Box(u)));
        Left(ui, a[2], ctrl: true);
        Assert.Equal(TacticalModeId.Multi, ui.Current.Id);
        // Escort a[2]: slot 0.
        Right(ui, a[2]);
        Assert.Equal((TacticalModeId.TaskForce, 0), ModeOf(ui));
        TacticalGroup t = ui.TaskForces[0]!;
        Assert.Equal((K([a[0], a[1]]), K([a[2]]), TacticalMissionNumber.Escort),
            (K(t.UiMembers), K(t.UiTargets), t.UiMission));
        Assert.Equal([120], ui.Voices);
        Assert.Equal([TacticalMessage.TaskForceCreate, TacticalMessage.TaskForceJoin, TacticalMessage.AddTarget,
            TacticalMessage.SetMission], b.QueuedKinds());
        Left(ui, a[2]);
        Left(ui, a[1], ctrl: true);
        // Slot 1 (0 taken).
        Right(ui, e[0]);
        Assert.Equal((TacticalModeId.TaskForce, 1), ModeOf(ui));
        Assert.Equal(60 + 1, ui.Voices[^1]);
        Assert.Equal([e[0]], ui.TaskForces[1]!.UiTargets);
        Assert.Equal([a[2], a[1]], ui.TaskForces[1]!.UiMembers);
        Assert.DoesNotContain(a[1], t.UiMembers);
    }

    /// <summary>
    /// Without a free slot: enemy gives every selected unit its own task force with add-target (voice) gives own-ship
    /// mode of the first; nav likewise; mission gives each its own task force; own U ctrl 0 gives own-ship mode of U.
    /// </summary>
    [GameFact]
    public void MultiSelectionWithoutAFreeSlot()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        TacticalGroup spare = Tf(b, a[2]);
        for (int i = 0; i < 8; i++)
        {
            ui.Bind(i, spare);
        }

        Left(ui, a[0]);
        Left(ui, a[1], ctrl: true);
        Right(ui, e[0]);
        Assert.Equal((TacticalModeId.OwnShip, 132), (ui.Current.Id, ui.Voices[^1]));
        Assert.NotSame(a[0].UiGroup, a[1].UiGroup);
        Assert.Equal([e[0]], a[0].UiGroup!.UiTargets);
        Assert.Equal([e[0]], a[1].UiGroup!.UiTargets);
        Left(ui, a[1], ctrl: true);
        ui.AssignMission(TacticalMissionNumber.AttackCapitalShips);
        Assert.Equal((TacticalModeId.OwnShip, TacticalMissionNumber.AttackCapitalShips,
            TacticalMissionNumber.AttackCapitalShips),
            (ui.Current.Id, a[0].UiGroup!.UiMission, a[1].UiGroup!.UiMission));
        Left(ui, a[1], ctrl: true);
        Right(ui, a[2]);
        Assert.Equal(a[2], ((TacticalUi.OwnShipMode)ui.Current).S);
    }

    /// <summary>
    /// Task-force mode, own units: a member ctrl 0 splits (the others form a numbered task force escorting it); a
    /// non-member ctrl 0 = escort (mission 1, voice + k); ctrl 1 = remove target (mission 0) / join (leave, join
    /// orders) / leave; the last member leaving gives idle.
    /// </summary>
    [GameFact]
    public void TaskForceModeOwnUnits()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup();
        Left(ui, a[0]);
        Left(ui, a[1], ctrl: true);
        // Empty slot 1 gives TF mode 1.
        Do(ui, TacticalCommand.TaskForce1);
        TacticalGroup t = ui.TaskForces[0]!;
        Assert.Equal((TacticalModeId.TaskForce, 0), ModeOf(ui));
        Right(ui, a[2]);
        Assert.Equal((K([a[2]]), TacticalMissionNumber.Escort, 120), (K(t.UiTargets), t.UiMission, ui.Voices[^1]));
        Right(ui, a[2], ctrl: true);
        Assert.Equal((0, TacticalMissionNumber.None), (t.UiTargets.Count, t.UiMission));
        b.RunQueued();
        // Join.
        Right(ui, a[2], ctrl: true);
        Assert.Equal([a[0], a[1], a[2]], t.UiMembers);
        Assert.Equal([TacticalMessage.TaskForceJoin], b.QueuedKinds().Skip(b.QueuedKinds().Count - 1));
        // Split: a[1], a[2] gives slot 2 escorting a[0].
        Right(ui, a[0]);
        Assert.Equal((TacticalModeId.TaskForce, 1), ModeOf(ui));
        Assert.Equal([a[0]], t.UiMembers);
        Assert.Equal([a[0]], ui.TaskForces[1]!.UiTargets);
        Do(ui, TacticalCommand.TaskForce1);
        // The last member leaves.
        Right(ui, a[0], ctrl: true);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        Assert.Null(ui.TaskForces[0]);
    }

    /// <summary>
    /// Task-force mode, enemy units and nav points: ctrl 0 = mission 0 + replace (voice + k with no nav points); ctrl 1
    /// = add / remove, not attackable gives enemy mode; nav ctrl 0 = replace (voice + k), ctrl 1 = add / remove; the
    /// button again gives idle; UI mission 3 gives idle; next / previous cycle the info unit.
    /// </summary>
    [GameFact]
    public void TaskForceModeEnemiesAndNavs()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        Left(ui, a[0]);
        Left(ui, a[1], ctrl: true);
        // Slot 2.
        Do(ui, TacticalCommand.TaskForce2);
        TacticalGroup t = ui.TaskForces[1]!;
        Right(ui, e[0]);
        Assert.Equal((K([e[0]]), 60 + 1), (K(t.UiTargets), ui.Voices[^1]));
        Right(ui, e[1], ctrl: true);
        Assert.Equal([e[0], e[1]], t.UiTargets);
        Assert.Equal((TacticalBox.Primary, TacticalBox.Marked, TacticalBox.Marked),
            (ui.Box(e[0]), ui.Box(e[1]), ui.Box(a[0] == ui.Info ? a[1] : a[0])));
        Right(ui, e[0], ctrl: true);
        Assert.Equal([e[1]], t.UiTargets);
        e[0].U.State = TacticalUnitState.InHyperspace;
        Right(ui, e[0], ctrl: true);
        Assert.Equal(TacticalModeId.Enemy, ui.Current.Id);
        Do(ui, TacticalCommand.TaskForce2);
        TacticalNavPoint n = ShownNav(b, ui, 3);
        Right(ui, n);
        Assert.Equal((K([n]), 0, 34 + 1), (K(t.UiNav), t.UiTargets.Count, ui.Voices[^1]));
        Right(ui, n, ctrl: true);
        Assert.Empty(t.UiNav);
        TacticalUnit? info = ui.Info;
        ui.Cycle(true);
        ui.Frame();
        Assert.NotEqual(info, ui.Info);
        Assert.Equal((TacticalModeId.TaskForce, 1), ModeOf(ui));
        Do(ui, TacticalCommand.TaskForce2);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        Do(ui, TacticalCommand.TaskForce2);
        b.Withdraw(0);
        ui.Frame();
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
    }

    /// <summary>
    /// Fighter-group mode: commands (FighterGroup1 + c, c the colour; toggle gives idle), fighter-group page; enemy
    /// ctrl 0 = mission 0 + replace (voice + c), ctrl 1 = add / remove; own = escort; nav = replace (voice + c);
    /// mission 6 without a Death Star gives idle; mission 2 frees the slot gives idle.
    /// </summary>
    [GameFact]
    public void FighterGroupMode()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133), SdRef.Make(Families.CapitalShip, 133)]);
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        var b = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        TacticalUi ui = b.Ui;
        var e = b.Units.Where(u => u.Side == 1).ToList();
        TacticalUnit ship = b.Units.Single(u => u.Side == 0 && !u.Fighter);
        // Blue: empty.
        Do(ui, TacticalCommand.FighterGroup2);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        Do(ui, TacticalCommand.FighterGroup1);
        Assert.Equal(((TacticalModeId.FighterGroup, 0), TacticalPage.FighterGroup), (ModeOf(ui), ui.Page));
        TacticalGroup g = ui.Fighters[0]!;
        Right(ui, e[0]);
        Assert.Equal((K([e[0]]), 68), (K(g.UiTargets), ui.Voices[^1]));
        Right(ui, e[1], ctrl: true);
        Right(ui, e[0], ctrl: true);
        Assert.Equal([e[1]], g.UiTargets);
        Right(ui, ship);
        Assert.Equal((K([ship]), TacticalMissionNumber.Escort), (K(g.UiTargets), g.UiMission));
        TacticalNavPoint n = ShownNav(b, ui);
        Right(ui, n);
        Assert.Equal((K([n]), 42), (K(g.UiNav), ui.Voices[^1]));
        ui.AssignMission(TacticalMissionNumber.AttackDeathStar);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        Do(ui, TacticalCommand.FighterGroup1);
        Do(ui, TacticalCommand.FighterGroup1);
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
        Do(ui, TacticalCommand.FighterGroup1);
        ui.AssignMission(TacticalMissionNumber.Recover);
        Assert.Null(ui.Fighters[0]);
        ui.Frame();
        Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
    }

    /// <summary>
    /// An empty task-force button reacts only in own-ship / multi mode; nav buttons toggle list 3 ... 0; highlight
    /// marks a side; Observe flips in command and the computer flag; Withdraw gives observing (side state 2); Get
    /// Immediate Result only while the opponent is in state 0.
    /// </summary>
    [GameFact]
    public void Commands()
    {
        BattleEngine.RetreatAllowedOverride = (_, _) => true;
        try
        {
            (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
            ui.PressTaskForce(0);
            ui.Frame();
            Assert.Equal(TacticalModeId.Idle, ui.Current.Id);
            Assert.False(ui.TaskForceEnabled(0));
            Do(ui, TacticalCommand.NavList4);
            Assert.Equal((true, false), (ui.NavShown[3], ui.NavShown[0]));
            Assert.All(b.NavPoints.Where(p => p.Set == 4), p => Assert.False(p.Hidden));
            Do(ui, TacticalCommand.HighlightEmpire);
            Assert.Equal(TacticalBox.Marked, ui.Box(e[0]));
            Do(ui, TacticalCommand.ComputerControl);
            Assert.Equal((false, true), (ui.InCommand, b.Computer[0]));
            Do(ui, TacticalCommand.ComputerControl);
            Assert.Equal((true, false), (ui.InCommand, b.Computer[0]));
            b.Withdraw(1);
            Do(ui, TacticalCommand.Abort);
            Assert.False(b.Done);
            Do(ui, TacticalCommand.Withdraw);
            Assert.Equal((false, TacticalSideState.WithdrawOrdered), (ui.InCommand, b.SideState(0)));
            // Observing: selection only.
            Left(ui, e[0]);
            Right(ui, a[0]);
            Assert.Equal(TacticalModeId.OwnShip, ui.Current.Id);
        }
        finally { BattleEngine.RetreatAllowedOverride = null; }
    }

    /// <summary>
    /// Page switch: TacticalPage.Empty always; order pages lock the panel (Inferred) until closed; page 0 = the
    /// previous page.
    /// </summary>
    [GameFact]
    public void PageSwitch()
    {
        (TacticalBattle _, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup();
        Left(ui, a[0]);
        ui.ShowPage(TacticalPage.Missions, a[0]);
        Assert.True(ui.Locked);
        // Own-ship mode of a[1]: the empty pick shows TacticalPage.Empty (clears the lock), then the Ship page.
        Left(ui, a[1]);
        Assert.Equal((TacticalPage.Ship, a[1]), (ui.Page, ui.PageObject));
        ui.ShowPage(TacticalPage.Options);
        ui.ShowPage(TacticalPage.Ship, a[0]);
        Assert.Equal(TacticalPage.Options, ui.Page);
        ui.ClosePage();
        Assert.Equal((TacticalPage.Ship, false), (ui.Page, ui.Locked));
        ui.ShowPage(TacticalPage.Options);
        BattleEngine.RetreatAllowedOverride = (_, _) => true;
        try
        {
            (TacticalBattle b2, TacticalUi ui2, List<TacticalUnit> _, List<TacticalUnit> _) = Setup();
            ui2.ShowPage(TacticalPage.Options);
            // The withdraw confirmation is a box over the options page (WithdrawShown): the page stays Options and
            // locked.
            ui2.WithdrawPressed();
            Assert.Equal((TacticalPage.Options, true, true), (ui2.Page, ui2.Locked, ui2.WithdrawShown));
            ui2.WithdrawAnswer(false);
            Assert.Equal((TacticalPage.Options, true, false), (ui2.Page, ui2.Locked, ui2.WithdrawShown));
            ui2.WithdrawPressed();
            ui2.WithdrawAnswer(true);
            // The confirmed withdraw clears the lock (TacticalCommand.Withdraw).
            ui2.Frame();
            Assert.Equal((TacticalPage.Options, false, TacticalSideState.WithdrawOrdered),
                (ui2.Page, ui2.Locked, b2.SideState(b2.Local)));
        }
        finally { BattleEngine.RetreatAllowedOverride = null; }
        // May not retreat: nothing.
        ui.WithdrawPressed();
        Assert.False(ui.WithdrawShown);
        ui.ShowPage(TacticalPage.Empty);
        // The withdraw page does not lock.
        ui.ShowPage(TacticalPage.WithdrawConfirm);
        Assert.False(ui.Locked);
        ui.ShowPage(TacticalPage.Tactics, a[0]);
        Assert.True(ui.Locked);
    }

    /// <summary>
    /// Orbit camera: reset pitch 30 / yaw -30 (Alliance), f 0.2, D = 1.7*W; zoom x 0.9 with z -1, step = clamp(z, 1, 5)
    /// degrees, yaw wrapped; remember / reset; subject; follow camera on a task force (field 0.1 within [0.005, 0.2])
    /// until its subject is gone.
    /// </summary>
    [GameFact]
    public void Cameras()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit>? e) = Setup();
        TacticalCamera c = ui.Camera;
        Assert.Equal((-30, 30, 0.2, 5), (c.Yaw, c.Pitch, c.Field, c.Zoom));
        Assert.Equal(1.7 * b.Size, c.Distance);
        Assert.Equal(1.7 * b.Size, (c.Pose().Eye - c.Pose().At).Length, 9);
        c.Operate(TacticalCameraOperation.ZoomIn);
        c.Operate(TacticalCameraOperation.ZoomIn);
        Assert.Equal((0.2 * 0.9 * 0.9, 3), (c.Field, c.Zoom));
        c.Operate(TacticalCameraOperation.RotateLeft);
        Assert.Equal(-33, c.Yaw);
        for (int i = 0; i < 60; i++)
        {
            c.Operate(TacticalCameraOperation.RotateLeft);
        }

        Assert.Equal(-33 - 180 + 360, c.Yaw);
        c.Operate(TacticalCameraOperation.Remember);
        c.Operate(TacticalCameraOperation.TiltUp);
        c.Operate(TacticalCameraOperation.ResetView);
        Assert.Equal((147, 30), (c.Yaw, c.Pitch));
        Left(ui, a[0]);
        c.Operate(TacticalCameraOperation.ResetSubject, ui.Current.Subject);
        Assert.Same(a[0], c.Subject);
        Assert.Equal(a[0].Position, c.Pose().At);
        // TF 1 of a[0].
        Do(ui, TacticalCommand.TaskForce1);
        Right(ui, e[0]);
        b.RunQueued();
        c.FollowGroup(0, ui);
        Assert.Equal((a[0], e[0], 0.1), (c.Follow!.Subject, c.Follow.LookAt, c.Follow.Field));
        Assert.Equal(TacticalBox.Hidden, ui.Box(a[0]));
        for (int i = 0; i < 8; i++)
        {
            c.Operate(TacticalCameraOperation.ZoomOut);
        }

        Assert.Equal(0.2, c.Follow.Field);
        // Ignored.
        c.Operate(TacticalCameraOperation.RotateLeft);
        Assert.Equal(147, c.Yaw);
        a[0].U.State = TacticalUnitState.Destroyed;
        ui.Frame();
        Assert.Null(c.Follow);
    }

    /// <summary>
    /// System icons: v = trunc(100 * rate / base), levels by v &gt; 74 / 49 / 24 / != 0: ShieldCH 1 gives 75 (4), 2
    /// gives 50 (3), 3 gives 25 (2), 4 gives 0 (0); engines above 100 with the bonus still 4; one of two hyperdrives
    /// out gives 50 (3).
    /// </summary>
    [GameFact]
    public void SystemIconLevels()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup(1);
        TacticalUnit u = a[0];
        Assert.Equal(4, ui.SystemLevels(u)[3]);
        int[] expected = [4, 4, 3, 2, 0];
        for (int k = 0; k <= 4; k++)
        {
            u.U.ShieldCh = k;
            Assert.Equal(expected[k], ui.SystemLevels(u)[0]);
        }
        (u.U.Hyperdrives, u.U.HyperCh) = (2, 1);
        Assert.Equal(3, ui.SystemLevels(u)[4]);
    }

    /// <summary>A reached nav point leaves the group's UI list and the simulation list at once.</summary>
    [GameFact]
    public void ReachedNavPointLeavesBothLists()
    {
        (TacticalBattle b, TacticalUi ui, List<TacticalUnit> a, List<TacticalUnit> _) = Setup(1);
        TacticalGroup g = b.CreateTaskForce(a[0]);
        b.RunQueued();
        TacticalNavPoint p = ShownNav(b, ui);
        b.OrderNav(g, TacticalMessage.AddNavPoint, p);
        b.RunQueued();
        Assert.Equal([p], g.UiNav);
        g.Nav!.Point = p.Position;
        b.Frame(TacticalBattle.FrameMs);
        Assert.Empty(g.UiNav);
        Assert.Empty(g.Waypoints);
    }

    /// <summary>
    /// Officer strip: the ship's records in setup order (characters, then troop regiments, then special forces aboard),
    /// each taking a unit key (the ship's next fighter keys follow them); icons by the SD string number, unknown gives
    /// 0.
    /// </summary>
    [GameFact]
    public void OfficerStripListsTheRecordsAboard()
    {
        const int notAnOfficer = 291;
        Assert.Equal((OfficerIconBitmap.Ackbar, OfficerIconBitmap.AllianceFleetRegiment, OfficerIconBitmap.Guerrillas,
            0),
            (TacticalUi.OfficerIcon(OfficerPicture.Ackbar),
            TacticalUi.OfficerIcon(OfficerPicture.AllianceFleetRegiment),
             TacticalUi.OfficerIcon(OfficerPicture.Guerrillas), TacticalUi.OfficerIcon(notAnOfficer)));
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        GameObject ship = b0.System.Contents.OfType<Fleet>().Single(f => f.Owner == Owner.Alliance).Contents.Single();
        GameObject sf = ship.Add(new GameObject(Definitions.SpecialForces.First(r => r.Alliance != 0).Common.Ref,
            Owner.Alliance, game.NextId()));
        GameObject troop = ship.Add(new GameObject(Definitions.Troops.First(r => r.Alliance != 0).Common.Ref,
            Owner.Alliance, game.NextId()));
        GameObject wing = ship.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        GameObject free = b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        var b = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        TacticalUnit unit = b.Units.Single(u => u.Object == ship);
        Assert.Equal([troop, sf], b.Ui.Officers(unit));
        Assert.Equal(2, unit.U.Passengers);
        int Key(GameObject o) => b.Units.Single(u => u.Object == o).U.Key;
        // Ship, its fighter, its records 3 / 4, then the system's fighter.
        Assert.Equal((1, 2, 5), (Key(ship), Key(wing), Key(free)));
    }
}
