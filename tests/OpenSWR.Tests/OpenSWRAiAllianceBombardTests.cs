using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Alliance bombardment: the bombard step runs for the Alliance from the start.</summary>
public class OpenSWRAiAllianceBombardTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>Whether the bombard step runs for <paramref name="side"/> in a new game.</summary>
    static bool Runs(Owner side)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side);
        return ai.Bombards.ShouldRun(new DecisionContext(game, new OpenSWRController.Known(game, side), new Claims()));
    }

    /// <summary>
    /// The Alliance bombards while the Empire HQ stands; the Empire only once the view shows the Alliance HQ gone.
    /// </summary>
    [GameFact]
    public void AllianceBombardsFromTheStart()
    {
        Assert.True(Runs(Owner.Alliance));
        Assert.False(Runs(Owner.Empire));
    }
}
