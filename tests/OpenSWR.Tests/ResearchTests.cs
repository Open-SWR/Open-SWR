using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Accrual (research timer), level advance and cost scale, exhausted, buildable list, research missions.
/// </summary>
public class ResearchTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game(int galaxySize = 1) =>
        NewGame.Create(new GameSettings(Owner.Alliance, galaxySize, 0, 0, 532947196), Definitions);

    /// <summary>
    /// Step 11 sets the side's cost scale to the number of systems placed: 100 / 150 / 200.
    /// </summary>
    [GameTheory]
    [InlineData(1, 100)]
    [InlineData(2, 150)]
    [InlineData(3, 200)]
    public void CostScaleIsSystemsPlaced(int size, int systems)
    {
        GameState game = Game(size);
        Assert.Equal(systems, game.Systems.Count);
        Assert.All(game.Sides.Values, s => Assert.Equal(systems, s.CostScale));
    }

    /// <summary>
    /// One point per non-suspended manufacturing facility of the line's family in owned systems.
    /// </summary>
    [GameFact]
    public void AccrualCountsNonSuspendedFacilities()
    {
        GameState game = Game();
        SideState side = game.Sides[Owner.Empire];
        // No level advance.
        side.CostScale = 1_000_000;
        var facilities = game.SystemsOf(Owner.Empire).SelectMany(s => s.Contents.OfType<Facility>()).ToList();
        Facility suspended = facilities.First(f => Family.Of(f.Type) is >= Families.Shipyard
            and < Families.ManufacturingEnd);
        suspended.Suspended = true;
        int Count(uint family) => facilities.Count(f => Family.Of(f.Type) == family && !f.Suspended);

        Research.Accrue(game, side);
        Assert.Equal([Count(Families.Shipyard), Count(Families.ConstructionYard), Count(Families.TrainingFacility)],
            side.ResearchPoints);
        Assert.True(side.ResearchPoints.Sum() > 0);
        Assert.Equal([0, 0, 0], side.ResearchOrder);
        Assert.Equal([0, 0, 0], game.Sides[Owner.Alliance].ResearchPoints);

        // A system without one of its managers aborts the whole update.
        int[] points = side.ResearchPoints.ToArray();
        game.SystemsOf(Owner.Empire).Last().Managers[1] = null!;
        Research.Accrue(game, side);
        Assert.Equal(points, side.ResearchPoints);
    }

    /// <summary>
    /// Only Usable facilities of the manager's owner are members. Suspended ones are included.
    /// </summary>
    [GameFact]
    public void MembersAreUsableOwnFacilities()
    {
        GameState game = Game();
        StarSystem system = game.SystemsOf(Owner.Empire).First(s =>
            s.Contents.OfType<Facility>().Count(f => Family.Of(f.Type) == Families.Shipyard) >= 1);
        ManufacturingManager manager = system.Managers[(int)ManufacturingKind.Ship];
        var yards = system.Contents.OfType<Facility>().Where(f => Family.Of(f.Type) == Families.Shipyard).ToList();
        Assert.Equal(yards, Economy.Members(manager));
        yards[0].Suspended = true;
        Assert.Equal(yards, Economy.Members(manager));
        // e.g. not Completed or Enroute.
        yards[0].Usable = false;
        Assert.Equal(yards.Skip(1), Economy.Members(manager));
        yards[0].Usable = true;
        yards[0].Owner = Owner.Alliance;
        Assert.Equal(yards.Skip(1), Economy.Members(manager));
    }

    // Alliance facility line 1:24 2:40 4:40 5:60 (no order 3). Cost = difficulty * scale div 100.
    /// <summary>Level advance when the research levels have gaps between orders.</summary>
    [GameTheory]
    // 24, 40, gap, 40 gives order 4, next costs 60.
    [InlineData(100, 104, 4, 0)]
    // 36, 60, then 60 > 4.
    [InlineData(150, 100, 2, 4)]
    // 24 * 125 div 100 = 30.
    [InlineData(125, 29, 0, 29)]
    // Next costs 50.
    [InlineData(125, 30, 1, 0)]
    public void LevelAdvanceWithGaps(int scale, int points, int order, int left)
    {
        GameState game = Game();
        SideState side = game.Sides[Owner.Alliance];
        side.CostScale = scale;
        Research.SetPoints(game, side, 1, points);
        Assert.Equal((order, left, false), (side.ResearchOrder[1], side.ResearchPoints[1], side.ResearchExhausted[1]));
    }

    /// <summary>
    /// Ship line first item difficulty 12: 12 / 18 / 24 points for galaxy size 1 / 2 / 3.
    /// </summary>
    [GameTheory]
    [InlineData(1, 12)]
    [InlineData(2, 18)]
    [InlineData(3, 24)]
    public void FirstShipItemCost(int size, int cost)
    {
        GameState game = Game(size);
        SideState side = game.Sides[Owner.Alliance];
        Research.SetPoints(game, side, 0, cost - 1);
        Assert.Equal(0, side.ResearchOrder[0]);
        Research.SetPoints(game, side, 0, cost);
        Assert.Equal((1, 0), (side.ResearchOrder[0], side.ResearchPoints[0]));
    }

    /// <summary>
    /// Empire troop line 1:46 2:66. The subtraction's own hook finds no next item, so the line is exhausted and points
    /// are kept.
    /// </summary>
    [GameFact]
    public void LastItemSetsExhausted()
    {
        GameState game = Game();
        SideState side = game.Sides[Owner.Empire];
        Research.SetPoints(game, side, 2, 46 + 66 + 5);
        Assert.Equal((2, 5, true), (side.ResearchOrder[2], side.ResearchPoints[2], side.ResearchExhausted[2]));
        Assert.False(side.ResearchExhausted[0] || side.ResearchExhausted[1]);
    }

    /// <summary>
    /// Candidates: side flag, RefinedMaterialCost != 0, producer range, with ResearchOrder &lt;= current order.
    /// </summary>
    [GameFact]
    public void BuildableListFollowsOrder()
    {
        GameState game = Game();
        SideState side = game.Sides[Owner.Empire];
        List<uint> Troops() =>
            Research.Buildable(game, Owner.Empire, Families.TrainingFacility).Select(r => r.Common.Ref).ToList();
        Assert.Equal([ Refs.Stormtroopers, Refs.ImperialFleetRegiment, Refs.EmpireArmy, Refs.ProbeDroids,
            Refs.EspionageDroids, Refs.ImperialCommandos, Refs.NoghriCommandos ], Troops().Order());
        Research.SetPoints(game, side, 2, 46);
        Assert.Contains(Refs.WarDroidRegiment, Troops());
        Assert.DoesNotContain(Refs.DarkTrooperRegiment, Troops());
        Assert.DoesNotContain(Story.BountyHunter,
            Research.Buildable(game, Owner.Empire,
            Families.TrainingFacility).Concat(Research.Buildable(game, Owner.Alliance,
            Families.TrainingFacility)).Select(r => r.Common.Ref));
    }

    /// <summary>
    /// Empire ship line 1:8 2:28. Status 12 / 14. Attempt chance (enhanced ShipyardRD), n = 1 + roll(6), and the post
    /// adds to the line.
    /// </summary>
    [GameFact]
    public void ResearchMissionPoints()
    {
        GameState game = Game();
        SideState side = game.Sides[Owner.Empire];
        StarSystem system = game.SystemsOf(Owner.Empire).First(s =>
            s.Contents.OfType<Facility>().Any(f => Family.Of(f.Type) == Families.Shipyard));
        var team = game.Characters.Where(c => c.Owner == Owner.Empire && c.Placed
            && c.Existing).Take(2).Cast<Agent>().ToList();
        foreach (Agent a in team)
        {
            a.Skills[SkillIndex.ShipDesign] = 60;
        }

        Mission m = Missions.Create(game, Refs.ShipResearchMission, Owner.Empire, system, team, [], 0,
            mandatory: false);
        Assert.Equal(MissionCompletion.None, Missions.ResearchRecruitCheck(game, m));

        var draws = new List<(string Site, int N, int Result)>();
        game.Random.Trace = draws;
        Missions.Execute(game, m);
        var points = draws.Where(d => d.Site == DrawSite.ResearchPoints).ToList();
        Assert.Equal(team.Count, draws.Count(d => d.Site == DrawSite.Research));
        // roll(6).
        Assert.All(points, d => Assert.Equal(7, d.N));
        int n = points.Sum(d => 1 + d.Result);
        Assert.Equal(n, m.Accumulator);
        Assert.Equal(n > 0 ? MissionTaskStatus.Succeeded : MissionTaskStatus.Failed, m.TaskStatus);
        Assert.Equal(team.Count * 60 + points.Count, team.Sum(a => a.Skills[SkillIndex.ShipDesign]));
        int total = side.ResearchPoints[0] + new[] { 8, 28 }.Take(m.LevelsGained).Sum();
        Assert.Equal(n, total);
        Assert.Equal(m.LevelsGained, side.ResearchOrder[0]);

        side.ResearchExhausted[0] = true;
        Assert.Equal(MissionCompletion.ResearchExhausted, Missions.ResearchRecruitCheck(game, m));
        foreach (Facility f in system.Contents.OfType<Facility>().Where(f => Family.Of(f.Type) == Families.Shipyard))
        {
            f.Suspended = true;
        }

        Assert.Equal(MissionCompletion.NoResearchFacility, Missions.ResearchRecruitCheck(game, m));
    }
}
