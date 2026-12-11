using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Draw helpers shared by the tests that need a chance roll to come out one way.</summary>
internal static class TestDraws
{
    /// <summary>Burns draws until the next chance(p) succeeds.</summary>
    internal static void NextChanceSucceeds(GameState game, int p)
    {
        while (new GameRandom(game.Random.State).Percent() >= p)
        {
            game.Random.Percent();
        }
    }
}
