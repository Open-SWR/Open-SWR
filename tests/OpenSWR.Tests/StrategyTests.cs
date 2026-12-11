using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Planner 13's mode choice. r = own / enemy fleet strength (the own strength when the enemy has none), threshold 1.5;
/// t = troops aboard fleets - garrison targets + garrisons; T = the smallest enemy troops to take; U = sectors not fully
/// held; R = producer-facility requests. With 10 own systems the economy is short in the narrow form when free energy
/// is below 6 or free raw material below 3 (a new mode, and the keep tests of modes 3 and 5), and short in the wide form
/// when free energy is below 11 or free raw material below 6 (the keep tests of modes 2 and 7).
/// </summary>
public class StrategyTests
{
    const int OwnSystems = 10;

    /// <summary>Free energy and raw material of a rich side (not short in either form).</summary>
    const int Rich = 20;

    /// <summary>The mode choice inputs; free energy and raw material default to rich.</summary>
    static void Inputs(WorldModel m, int own, int enemy, int t, int T, int U = 0, bool request = false,
        int energy = Rich, int raw = Rich)
    {
        (m.OwnSystems, m.FleetFirepower, m.OtherFirepower) = (OwnSystems, own, enemy);
        (m.FleetTroops, m.GarrisonTarget, m.Troops, m.MinEnemyTroopsToTake) = (t, 0, 0, T);
        (m.SectorsNotHeld, m.FreeEnergy, m.FreeRawMaterial) = (U, energy, raw);
        Array.Clear(m.TurnRequests);
        m.TurnRequests[0] = request;
    }

    /// <summary>
    /// Steps the planner up to its next mode choice and runs it; <paramref name="before"/> runs just before the choice
    /// (after the sub-steps on the way, which write the theaters-due flag).
    /// </summary>
    static StrategyMode Choose(StrategyPlanner p, ComputerController ai, Action<WorldModel>? before = null)
    {
        // None of the sub-steps on the way reads the game.
        for (int i = 0; i < 20; i++)
        {
            bool choice = p.Phase == (int)StrategyPhase.Strategy && p.State == (int)StrategyPlannerState.ModeChoice;
            if (choice)
            {
                before?.Invoke(ai.Model);
            }

            p.Step(null!, ai);
            if (choice)
            {
                return (StrategyMode)p.Mode;
            }
        }

        throw new InvalidOperationException("No mode choice within 20 steps.");
    }

    static (StrategyPlanner Planner, ComputerController Ai) Planner() =>
        (new StrategyPlanner { Status = PlannerStatus.Active }, new ComputerController(Owner.Empire));

    /// <summary>A fresh choice with the given inputs.</summary>
    static (StrategyMode Mode, WorldModel M) Fresh(Action<WorldModel> inputs)
    {
        (StrategyPlanner p, ComputerController ai) = Planner();
        inputs(ai.Model);
        return (Choose(p, ai), ai.Model);
    }

    /// <summary>A producer-facility request gives the requests mode, outgunned, whatever the strength.</summary>
    [Fact]
    public void RequestsWinOverEverything()
    {
        (StrategyMode mode, WorldModel m) = Fresh(m => Inputs(m, 300, 100, 5, 0, U: 2, request: true));
        Assert.Equal((StrategyMode.Requests, true, false), (mode, m.Outgunned, m.Dominant));
    }

    /// <summary>
    /// Outgunned (r below 1.5): short in the narrow form with a sector to take gives 2 (t at most T) or 7;
    /// otherwise 1 (t at most T) or 3.
    /// </summary>
    [Fact]
    public void OutgunnedModes()
    {
        Assert.Equal(StrategyMode.ShortEconomy, Fresh(m => Inputs(m, 100, 100, 0, 0, U: 1, energy: 5)).Mode);
        Assert.Equal(StrategyMode.ShortEconomy, Fresh(m => Inputs(m, 100, 100, 0, 0, U: 1, raw: 2)).Mode);
        Assert.Equal(StrategyMode.ShortEconomyTroops, Fresh(m => Inputs(m, 100, 100, 1, 0, U: 1, energy: 5)).Mode);
        // Energy 6 and raw 3 are not short in this form.
        Assert.Equal(StrategyMode.Defensive, Fresh(m => Inputs(m, 100, 100, 0, 0, U: 1, energy: 6, raw: 3)).Mode);
        // Short, but every sector is held.
        Assert.Equal(StrategyMode.Defensive, Fresh(m => Inputs(m, 100, 100, 0, 0, U: 0, energy: 0, raw: 0)).Mode);
        (StrategyMode mode, WorldModel w) = Fresh(m => Inputs(m, 100, 100, 1, 0));
        Assert.Equal((StrategyMode.OutgunnedTroops, true, false), (mode, w.Outgunned, w.Dominant));
    }

    /// <summary>
    /// Not outgunned (r at least 1.5): t above T gives 6; else economy short with a sector to take gives 2; else 5,
    /// dominant.
    /// </summary>
    [Fact]
    public void StrongModes()
    {
        Assert.Equal(StrategyMode.Troops, Fresh(m => Inputs(m, 150, 100, 1, 0, U: 1, energy: 0)).Mode);
        Assert.Equal(StrategyMode.ShortEconomy, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 0)).Mode);
        Assert.Equal(StrategyMode.Dominant, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 0, energy: 0)).Mode);
        (StrategyMode mode, WorldModel w) = Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1));
        Assert.Equal((StrategyMode.Dominant, false, true), (mode, w.Outgunned, w.Dominant));
    }

    /// <summary>The ratio threshold is 1.5 itself; without enemy strength r is the own strength.</summary>
    [Fact]
    public void RatioThreshold()
    {
        Assert.Equal(StrategyMode.Defensive, Fresh(m => Inputs(m, 149, 100, 0, 0)).Mode);
        Assert.Equal(StrategyMode.Dominant, Fresh(m => Inputs(m, 150, 100, 0, 0)).Mode);
        Assert.Equal(StrategyMode.Defensive, Fresh(m => Inputs(m, 1, 0, 0, 0)).Mode);
        Assert.Equal(StrategyMode.Dominant, Fresh(m => Inputs(m, 2, 0, 0, 0)).Mode);
    }

    /// <summary>t counts troops aboard fleets, less the garrison targets, plus the garrisons.</summary>
    [Fact]
    public void TroopBalance()
    {
        static void T(WorldModel m, int garrisons)
        {
            Inputs(m, 150, 100, 0, 2);
            (m.FleetTroops, m.GarrisonTarget, m.Troops) = (5, 4, garrisons);
        }

        // 5 - 4 + 1 = 2 is not above 2.
        Assert.Equal(StrategyMode.Dominant, Fresh(m => T(m, 1)).Mode);
        Assert.Equal(StrategyMode.Troops, Fresh(m => T(m, 2)).Mode);
    }

    /// <summary>
    /// With r at least 1.5, t at most T and a sector to take, the economy is short only in the narrow form: energy 8 or
    /// 6 and raw 3 of 10 systems are not short there, so the side is dominant; energy 5 or raw 2 gives mode 2.
    /// </summary>
    [Fact]
    public void StrongShortUsesTheHalfForm()
    {
        Assert.Equal(StrategyMode.Dominant, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 8)).Mode);
        Assert.Equal(StrategyMode.Dominant, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 6, raw: 3)).Mode);
        Assert.Equal(StrategyMode.ShortEconomy, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 5)).Mode);
        Assert.Equal(StrategyMode.ShortEconomy, Fresh(m => Inputs(m, 150, 100, 0, 0, U: 1, raw: 2)).Mode);
    }

    /// <summary>
    /// Runs a choice, changes the inputs and runs the next one; the outgunned flag and the theaters-due flag are
    /// cleared before the second choice, so a kept mode (no recompute) leaves the first clear and only a mode change
    /// sets the second.
    /// </summary>
    static (StrategyMode First, StrategyMode Second, WorldModel M) Twice(Action<WorldModel> first,
        Action<WorldModel> second)
    {
        (StrategyPlanner p, ComputerController ai) = Planner();
        StrategyMode a = Choose(p, ai, first);
        StrategyMode b = Choose(p, ai, m =>
        {
            second(m);
            (m.Outgunned, m.TheatersDue) = (false, false);
        });
        return (a, b, ai.Model);
    }

    /// <summary>
    /// Mode 2 is kept while short in the wide form (energy 10 or raw 5 of 10 systems, not short in the narrow form),
    /// (r below 1.5 or t at most T), no request and a sector to take; with every sector held, or energy 11 and raw 6,
    /// it is dropped.
    /// </summary>
    [Fact]
    public void ShortEconomyKeep()
    {
        (StrategyMode a, StrategyMode b, WorldModel m) = Twice(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 5),
            m => Inputs(m, 100, 100, 1, 0, U: 1, energy: 10));
        Assert.Equal((StrategyMode.ShortEconomy, StrategyMode.ShortEconomy, false), (a, b, m.Outgunned));
        (_, b, _) = Twice(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 5),
            m => Inputs(m, 100, 100, 1, 0, U: 0, energy: 10));
        Assert.Equal(StrategyMode.OutgunnedTroops, b);
        (_, b, _) = Twice(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 5),
            m => Inputs(m, 150, 100, 0, 0, U: 1, raw: 5));
        Assert.Equal(StrategyMode.ShortEconomy, b);
        (_, b, _) = Twice(m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 5),
            m => Inputs(m, 150, 100, 0, 0, U: 1, energy: 11, raw: 6));
        Assert.Equal(StrategyMode.Dominant, b);
    }

    /// <summary>
    /// Mode 3 is kept while r is below 1.5, no request, t above 0 and not short in the narrow form (energy 6 and raw 3
    /// of 10 systems); energy 5 or raw 2 drops it.
    /// </summary>
    [Fact]
    public void OutgunnedTroopsKeep()
    {
        (StrategyMode a, StrategyMode b, _) = Twice(m => Inputs(m, 100, 100, 1, 0), m => Inputs(m, 100, 100, 1, 5));
        Assert.Equal((StrategyMode.OutgunnedTroops, StrategyMode.OutgunnedTroops), (a, b));
        (_, b, _) = Twice(m => Inputs(m, 100, 100, 1, 0), m => Inputs(m, 100, 100, 1, 5, energy: 6, raw: 3));
        Assert.Equal(StrategyMode.OutgunnedTroops, b);
        (_, b, _) = Twice(m => Inputs(m, 100, 100, 1, 0), m => Inputs(m, 100, 100, 1, 5, energy: 5));
        Assert.Equal(StrategyMode.Defensive, b);
        (_, b, _) = Twice(m => Inputs(m, 100, 100, 1, 0), m => Inputs(m, 100, 100, 1, 5, raw: 2));
        Assert.Equal(StrategyMode.Defensive, b);
    }

    /// <summary>Mode 4 is kept while a request is pending, and dropped when none is.</summary>
    [Fact]
    public void RequestsKeep()
    {
        (StrategyMode a, StrategyMode b, WorldModel m) = Twice(m => Inputs(m, 300, 100, 0, 0, request: true),
            m => Inputs(m, 300, 100, 0, 0, request: true));
        Assert.Equal((StrategyMode.Requests, StrategyMode.Requests, false), (a, b, m.Outgunned));
        (_, b, _) = Twice(m => Inputs(m, 300, 100, 0, 0, request: true), m => Inputs(m, 300, 100, 0, 0));
        Assert.Equal(StrategyMode.Dominant, b);
    }

    /// <summary>
    /// Mode 5 is kept while r is at least 1.5, no request, t at most T and not short in the narrow form; t above T, or
    /// energy 5 of 10 systems with a sector to take, drops it.
    /// </summary>
    [Fact]
    public void DominantKeep()
    {
        (StrategyMode a, StrategyMode b, _) = Twice(m => Inputs(m, 200, 100, 0, 0),
            m => Inputs(m, 200, 100, 0, 0, U: 1, energy: 8));
        Assert.Equal((StrategyMode.Dominant, StrategyMode.Dominant), (a, b));
        (_, b, _) = Twice(m => Inputs(m, 200, 100, 0, 0), m => Inputs(m, 200, 100, 1, 0));
        Assert.Equal(StrategyMode.Troops, b);
        (_, b, _) = Twice(m => Inputs(m, 200, 100, 0, 0), m => Inputs(m, 200, 100, 0, 0, U: 1, energy: 5));
        Assert.Equal(StrategyMode.ShortEconomy, b);
    }

    /// <summary>Mode 6 is kept while r is at least 1.5, no request and t above 0; t = 0 drops it.</summary>
    [Fact]
    public void TroopsKeep()
    {
        (StrategyMode a, StrategyMode b, _) = Twice(m => Inputs(m, 200, 100, 1, 0), m => Inputs(m, 200, 100, 1, 5));
        Assert.Equal((StrategyMode.Troops, StrategyMode.Troops), (a, b));
        (_, b, _) = Twice(m => Inputs(m, 200, 100, 1, 0), m => Inputs(m, 200, 100, 0, 5));
        Assert.Equal(StrategyMode.Dominant, b);
    }

    /// <summary>
    /// Mode 7 is kept as mode 2 with t above 0, so also in the wide form only (energy 10 of 10 systems); t = 0 drops it.
    /// </summary>
    [Fact]
    public void ShortEconomyTroopsKeep()
    {
        (StrategyMode a, StrategyMode b, _) = Twice(m => Inputs(m, 100, 100, 1, 0, U: 1, energy: 5),
            m => Inputs(m, 200, 100, 1, 5, U: 1, energy: 5));
        Assert.Equal((StrategyMode.ShortEconomyTroops, StrategyMode.ShortEconomyTroops), (a, b));
        (_, b, _) = Twice(m => Inputs(m, 100, 100, 1, 0, U: 1, energy: 5),
            m => Inputs(m, 200, 100, 1, 5, U: 1, energy: 10));
        Assert.Equal(StrategyMode.ShortEconomyTroops, b);
        (_, b, _) = Twice(m => Inputs(m, 100, 100, 1, 0, U: 1, energy: 5),
            m => Inputs(m, 200, 100, 0, 5, U: 1, energy: 5));
        Assert.Equal(StrategyMode.ShortEconomy, b);
    }

    /// <summary>
    /// Mode 1 is never kept: the choice runs again (the outgunned flag is set again), with no mode change.
    /// </summary>
    [Fact]
    public void DefensiveIsNeverKept()
    {
        (StrategyMode a, StrategyMode b, WorldModel m) = Twice(m => Inputs(m, 100, 100, 0, 0),
            m => Inputs(m, 100, 100, 0, 0));
        Assert.Equal((StrategyMode.Defensive, StrategyMode.Defensive, true, false), (a, b, m.Outgunned,
            m.TheatersDue));
    }

    /// <summary>A mode change makes the theaters due and clears every fleet op's theater mark.</summary>
    [Fact]
    public void ModeChangeMakesTheatersDue()
    {
        (StrategyPlanner p, ComputerController ai) = Planner();
        WorldModel m = ai.Model;
        var op = new FleetOp(1) { TheaterSet = true };
        m.FleetOps[op.Key] = op;
        Inputs(m, 100, 100, 0, 0);
        Assert.Equal(StrategyMode.Defensive, Choose(p, ai));
        Assert.True(m.TheatersDue);
        Assert.False(op.TheaterSet);
    }
}
