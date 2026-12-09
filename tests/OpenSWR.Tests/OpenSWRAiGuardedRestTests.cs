using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent guarded rest: Mon Mothma and Luke wait in a guarded own system between missions, for the
/// Alliance side only.
/// </summary>
public class OpenSWRAiGuardedRestTests
{
    /// <summary>
    /// The game with the OpenSWR AI on <paramref name="side"/> (a seed where the Alliance's first guarded rest comes
    /// before day 1000), played until that move or day <paramref name="days"/>.
    /// </summary>
    static (GameState Game, OpenSWRController Ai) Play(Owner side, int days)
    {
        (GameState game, OpenSWRController ai) = OpenSWRAiFixture.AllianceGame(side, seed: 401859171);
        while (game.Day < days && ai.Recorded().GuardedRestMoves == 0)
        {
            game.Clock.Step(game);
        }

        return (game, ai);
    }

    /// <summary>
    /// As the Alliance a leader is moved to a guarded own system with more detecting units; the Empire makes no such
    /// move.
    /// </summary>
    [GameFact]
    public void LeadersRestInAGuardedSystemForTheAllianceOnly()
    {
        (GameState game, OpenSWRController ai) = Play(Owner.Alliance, days: 1000);
        Assert.Equal(1, ai.Recorded().GuardedRestMoves);
        Command order = ai.Recorded().IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move
            && t.Command.Targets.Count == 1 && t.Command.Targets[0].Target.Ref is Refs.Mothma or Refs.Luke).Command;
        StarSystem target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Alliance, target.Owner);
        Assert.Empty(new OpenSWRController.Known(game, Owner.Alliance).Fleets(target, Owner.Empire));

        Assert.Equal(0, Play(Owner.Empire, days: 200).Ai.Recorded().GuardedRestMoves);
    }
}
