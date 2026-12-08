using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Alliance bombardment: an Alliance-only experimental step.</summary>
public class OpenSWRAiAllianceBombardTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>Whether the bombard step runs for <paramref name="side"/> in a new game, with or without the step.</summary>
    static bool Runs(Owner side, bool stepOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Features = stepOn ? [OpenSWRController.V7.AllianceBombard] : [],
        };
        return ai.Bombards.ShouldRun(new DecisionContext(game, new OpenSWRController.Known(game, side), new Claims()));
    }

    /// <summary>
    /// With the step the Alliance bombards while the Empire HQ stands; without it the step does not run. The Empire
    /// is unchanged.
    /// </summary>
    [GameFact]
    public void AllianceBombardsWithTheStep()
    {
        Assert.False(Runs(Owner.Alliance, false));
        Assert.True(Runs(Owner.Alliance, true));
        Assert.False(Runs(Owner.Empire, false));
        Assert.False(Runs(Owner.Empire, true));
    }
}
