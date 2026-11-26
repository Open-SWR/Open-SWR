using OpenSWR.Data.Dat;
using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Tactical player order core: task force create and leave, mission setter rules.</summary>
public partial class TacticalTests
{
    /// <summary>
    /// Create from a list: the first unit creates (TaskForceCreate), the others join (TaskForceJoin), a unit in another
    /// task force leaves it first (TaskForceLeave); then the pending target (TacticalMessage.AddTarget) and nav point
    /// (TacticalMessage.AddNavPoint); UI members and the group reference at once, simulation members at the dispatch.
    /// </summary>
    [GameFact]
    public void CreateFromAListPostsInOrder()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit>? e) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66),
            SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        TacticalGroup old = Tf(battle, a[2]);
        TacticalGroup g = battle.CreateTaskForce([a[0], a[1], a[2]]);
        Assert.True(battle.Order(g, TacticalMessage.AddTarget, e[0]));
        Assert.True(battle.OrderNav(g, TacticalMessage.AddNavPoint, battle.NavPoints[0]));
        // Each leaves its task force first.
        Assert.Equal([TacticalMessage.TaskForceLeave, TacticalMessage.TaskForceCreate, TacticalMessage.TaskForceLeave,
            TacticalMessage.TaskForceJoin, TacticalMessage.TaskForceLeave, TacticalMessage.TaskForceJoin,
            TacticalMessage.AddTarget, TacticalMessage.AddNavPoint], battle.QueuedKinds());
        Assert.Equal([a[0], a[1], a[2]], g.UiMembers);
        Assert.All(a, u => Assert.Same(g, u.UiGroup));
        Assert.Empty(g.Units);
        Assert.Same(old, a[2].Group);
        Assert.Empty(old.UiMembers);
        battle.RunQueued();
        Assert.Equal([a[0], a[1], a[2]], g.Units);
        Assert.All(a, u => Assert.Same(g, u.Group));
        Assert.Empty(old.Units);
        Assert.Equal((a[0], a[0], a[0]), (g.SimLeader, g.UiLeader, g.Nav!.Leader));
        Assert.Equal(a[0].Position, g.NavPoint);
    }

    /// <summary>
    /// A numbered task force of the local side left without UI members frees its slot; a new task force for its last
    /// member too.
    /// </summary>
    [GameFact]
    public void TheLastMemberLeavingFreesTheSlot()
    {
        (GameState _, TacticalBattle battle, List<TacticalUnit> a, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66), SdRef.Make(Families.CapitalShip, 66)],
            [SdRef.Make(Families.CapitalShip, 133)]);
        TacticalGroup g = battle.CreateTaskForce([a[0], a[1]]);
        battle.Ui.Bind(2, g);
        Assert.Equal(2, battle.Ui.SlotOf(g));
        Assert.Null(battle.Ui.Unassigned(a[0]));
        battle.LeaveTaskForce(a[1]);
        Assert.Same(g, battle.Ui.TaskForces[2]);
        TacticalGroup h = battle.CreateTaskForce(a[0]);
        Assert.Null(battle.Ui.TaskForces[2]);
        Assert.Same(h, battle.Ui.Unassigned(a[0]));
    }

    /// <summary>
    /// Mission setter: 2 (Recover) only for fighter groups, 6 (Attack Death Star) only for side-0 fighter groups
    /// (refused: UI mission kept); 1 / 9 / 11 clear the UI nav list only, 0 / 4 / 5 both lists; leaving Escort clears
    /// the UI targets and sets tactic 1 (the tactic order); 10 clears the simulation nav list; m = 2 / 6 frees the
    /// fighter group's HUD slot; the mission message sets the simulation mission at the dispatch; a computer group of
    /// the other side on mission 2 / 6 refuses m != 0.
    /// </summary>
    [GameFact]
    public void MissionSetterRules()
    {
        (GameState game, TacticalBattle b0, List<TacticalUnit> _, List<TacticalUnit> _) = Scene(new Script([], []),
            [SdRef.Make(Families.CapitalShip, 66)], [SdRef.Make(Families.CapitalShip, 133)]);
        b0.System.Add(new GameObject(Refs.XWingSquadron, Owner.Alliance, game.NextId()));
        b0.System.Add(new GameObject(SdRef.Make(Families.Fighter, 5), Owner.Empire, game.NextId()));
        var battle = new TacticalBattle(game, b0.System, Owner.Alliance, new Script([], []).Draw);
        TacticalUnit ship = battle.Units.Single(u => u.Side == 0 && !u.Fighter);
        TacticalUnit enemy = battle.Units.Single(u => u.Side == 1 && !u.Fighter);
        TacticalGroup wing = battle.Units.Single(u => u.Side == 0 && u.Fighter).Group!;
        TacticalGroup ties = battle.Units.Single(u => u.Side == 1 && u.Fighter).Group!;
        Assert.Same(wing, battle.Ui.Fighters[0]);
        TacticalGroup g = Tf(battle, ship);
        TacticalNavPoint nav = battle.NavPoints[5];
        Assert.False(battle.SetMission(g, TacticalMissionNumber.Recover));
        Assert.False(battle.SetMission(g, TacticalMissionNumber.AttackDeathStar));
        Assert.Equal(TacticalMissionNumber.None, g.UiMission);
        battle.Order(g, TacticalMessage.ReplaceTargets, enemy);
        battle.OrderNav(g, TacticalMessage.ReplaceNavPoints, nav);
        battle.RunQueued();
        Assert.True(battle.SetMission(g, TacticalMissionNumber.Escort));
        Assert.Equal([enemy], g.UiTargets);
        Assert.Empty(g.UiNav);
        Assert.Equal(TacticalTactic.StandOff, g.Tactic);
        // Leaving Escort: targets cleared, tactic 1.
        Assert.True(battle.SetMission(g, TacticalMissionNumber.None));
        Assert.Empty(g.UiTargets);
        Assert.Equal(TacticalTactic.Surround, g.Tactic);
        Assert.Equal([TacticalMessage.SetMission, TacticalMessage.SetMode, TacticalMessage.SetMission],
            battle.QueuedKinds());
        battle.RunQueued();
        // Sphere after the tactic order, surround.
        Assert.Equal((TacticalMissionNumber.None, TacticalTactic.Surround, TacticalFormation.Sphere),
            (g.Mission, g.AppliedMode, g.Formation));
        // The mission-message handler of mission 1 cleared the simulation nav list.
        Assert.Empty(g.Waypoints);
        battle.OrderNav(g, TacticalMessage.ReplaceNavPoints, nav);
        battle.RunQueued();
        Assert.Equal([nav], g.Waypoints);
        Assert.True(battle.SetMission(g, TacticalMissionNumber.Anvil));
        Assert.Empty(g.Waypoints);
        Assert.True(battle.SetMission(wing, TacticalMissionNumber.AttackDeathStar));
        Assert.Null(battle.Ui.Fighters[0]);
        Assert.False(battle.SetMission(ties, TacticalMissionNumber.AttackDeathStar));
        Assert.True(battle.SetMission(ties, TacticalMissionNumber.Recover));
        // Computer group of the other side on mission 2.
        Assert.False(battle.SetMission(ties, TacticalMissionNumber.AttackFighters));
        Assert.True(battle.SetMission(ties, TacticalMissionNumber.None));
    }
}
