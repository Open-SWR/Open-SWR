using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Planner 1's construction-yard order count.</summary>
public class ConstructionPlannerTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>The planner's percentage of the maintenance capacity.</summary>
    const int Percent = 4;

    /// <summary>
    /// A new game, computer Empire with idle planners, one tick so its model is built; the construction turn is the
    /// Empire's and the maintenance demand 0.
    /// </summary>
    static (GameState Game, ComputerController Ai) Game()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var ai = new ComputerController(Owner.Empire) { PlannerFactory = t => new Planner(t) };
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = ai;
        game.Clock.Step(game);
        (ai.Model.Turn, ai.Model.MaintenanceDemand) = ((int)TurnSlot.Construction, 0);
        return (game, ai);
    }

    /// <summary>
    /// The construction yard with the smallest ProcessingRate among the facilities the side's construction yards can
    /// build (the planner's pick).
    /// </summary>
    static Product Yard(GameState game)
    {
        var catalogue = new Catalogue(Definitions);
        return Research.Buildable(game, Owner.Empire, Families.ConstructionYard)
            .Select(r => catalogue[r.Common.Ref]).OfType<Product>().Where(p => p.ConstructionYard)
            .MinBy(p => p.ProcessingRate)!;
    }

    /// <summary>
    /// Steps a fresh planner until it sets a count and returns the count, the product, and the expected yard type
    /// (<see cref="Yard"/>). Every own system record is given
    /// <paramref name="yards"/> construction yards and <paramref name="free"/> free slots before the first step; once
    /// the build system is chosen it gets <paramref name="energy"/> free energy and the maintenance capacity is set so
    /// the facility budget is <paramref name="budget"/> (from the yard cost).
    /// </summary>
    static (int Count, uint Product, uint Yard) Run(int yards, int free, int energy, Func<int, int> budget)
    {
        (GameState game, ComputerController ai) = Game();
        WorldModel m = ai.Model;
        Product yard = Yard(game);
        int cost = yard.MaintenanceCost;
        foreach (AiSystem r in m.Systems.Values.Where(r => r.Own))
        {
            (r.ConstructionYards, r.FreeSlots) = (yards, free);
        }

        var p = new ConstructionPlanner { Status = PlannerStatus.Active };
        for (int i = 0; i < 30 && p.Count == 0; i++)
        {
            if (p.Chosen is { } chosen)
            {
                m.Systems[chosen].FreeEnergy = energy;
                // pct(cap, 4) x 100 div 100 - the list's yard maintenance.
                int sum = p.List.Sum(s => m.Systems[s].ConstructionMaintenance);
                m.MaintenanceCapacity = (budget(cost) + sum) * 100 / Percent;
                Assert.Equal(budget(cost), m.FacilityBudget(Percent, 100, r => r.ConstructionMaintenance, p.List));
            }

            p.Step(game, ai);
        }

        return (p.Count, p.Product, yard.Type);
    }

    /// <summary>
    /// The order count is min(budget div the yard cost, the build system's free slots, its free energy, the yards of
    /// the system the facility phase started from); the yard is the one with the smallest ProcessingRate.
    /// </summary>
    [GameFact]
    public void CountIsTheSmallestLimit()
    {
        static void Count(int n, (int Count, uint Product, uint Yard) run) =>
            Assert.Equal((n, run.Yard), (run.Count, run.Product));
        Count(2, Run(2, 5, 5, cost => 100 * cost));
        Count(3, Run(6, 3, 5, cost => 100 * cost));
        Count(4, Run(6, 5, 4, cost => 100 * cost));
        // 2.5 yards of budget.
        Count(2, Run(6, 5, 5, cost => 5 * cost / 2));
    }

    /// <summary>A budget below one yard's cost orders no yard (the planner moves on to Mines and Refineries).</summary>
    [GameFact]
    public void BudgetBelowOneYardOrdersNone() =>
        Assert.NotEqual(Families.ConstructionYard, Family.Of(Run(6, 5, 5, cost => cost - 1).Product));
}
