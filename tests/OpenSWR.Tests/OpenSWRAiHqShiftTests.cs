using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's HQ shift: an Alliance-only experimental step.</summary>
public class OpenSWRAiHqShiftTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A new game where the HQ system rises up, played for a few days by a controller for <paramref name="side"/> with
    /// or without the step; the issued orders as text and the controller.
    /// </summary>
    (List<string> Orders, OpenSWRController Ai, StarSystem From) Play(Owner side, bool stepOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = stepOn ? [OpenSWRController.V7.HqShift] : [],
        };
        Owner other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        game.Controllers[side] = ai;
        game.Controllers[other] = new HumanController(other);
        game.BattleResults = _ => null;
        StarSystem from = game.Known.Headquarters!.System!;
        from.Uprising = true;
        while (game.Day < 4)
        {
            game.Clock.Step(game);
        }

        List<string> orders = [.. ai.Recorded().IssueTrace!.Where(x => x.Result.Success)
            .Select(x => $"{x.Command.Type} {string.Join("+", x.Command.Targets.Select(t => t.Target.Ref))} at {x.Command.ArgRef?.Ref}")];
        return (orders, ai, from);
    }

    /// <summary>
    /// The HQ shift acts only for the Alliance: an Empire controller with the step on orders exactly what it orders
    /// without it, while the Alliance controller moves the HQ out of its rising system to an own system in another
    /// sector.
    /// </summary>
    [GameFact]
    public void RisingHqSystemMovesTheHqForTheAllianceOnly()
    {
        Assert.Equal(Play(Owner.Empire, false).Orders, Play(Owner.Empire, true).Orders);
        (List<string> off, _, _) = Play(Owner.Alliance, false);
        Assert.DoesNotContain(off, o => o.Contains($" {Refs.Headquarters} ", StringComparison.Ordinal));
        (List<string> with, OpenSWRController ai, StarSystem from) = Play(Owner.Alliance, true);
        output.WriteLine(string.Join("\n", with));
        Assert.Equal(1, ai.Recorded().HqShiftMoves);
        Assert.Equal(1, ai.Recorded().HqShiftTriggers["uprising"]);
        Command order = ai.Recorded().IssueTrace!.Single(t => t.Result.Success
            && t.Command.Targets.Any(x => x.Target.Ref == Refs.Headquarters)).Command;
        StarSystem to = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Alliance, to.Owner);
        Assert.NotEqual(from.Sector, to.Sector);
    }
}
