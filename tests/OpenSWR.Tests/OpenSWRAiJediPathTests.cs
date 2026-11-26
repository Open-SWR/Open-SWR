using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Jedi path and Coruscant finish: Alliance-only experimental steps.</summary>
public class OpenSWRAiJediPathTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A new game with Luke back from Dagobah and the Alliance view of Palpatine's system fresh, and the mission orders
    /// of one decision of a controller for <paramref name="side"/> with or without the two steps.
    /// </summary>
    List<string> Orders(Owner side, bool stepsOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        if (stepsOn)
        {
            ai.Features = [OpenSWRController.V7.JediPath, OpenSWRController.V7.CoruscantFinish];
        }

        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        Character luke = game.Known.Luke!;
        luke.DagobahCompleted = true;
        StarSystem palpatineAt = game.Known.Palpatine!.System!;
        Knowledge.Update(game, palpatineAt, 10, Owner.Alliance);
        game.Clock.Flush(game);
        output.WriteLine(
            $"Luke Force {luke.Force} at {luke.System?.Ref}, Palpatine at {palpatineAt.Ref}, Vader at {game.Known.Vader!.System?.Ref}, win Force {game.Rules.FinalBattleWinForce}");
        var known = new OpenSWRController.Known(game, side);
        ai.CharacterMissions.Assign(game, known, ai.Queries.Sectors(game), new Claims());
        return [.. ai.Recorded().IssueTrace!.Where(x => x.Result.Success)
            .Select(x => $"{x.Command.Type} {string.Join("+", x.Command.Targets.Select(t => t.Item1.Ref))} at {x.Command.ArgRef?.Ref} {string.Join(",", x.Command.Fields)}")];
    }

    /// <summary>
    /// The Jedi path acts only for the Alliance: an Empire controller with both steps on orders exactly what it orders
    /// without them, while the Alliance controller sends Luke to Palpatine's system.
    /// </summary>
    [GameFact]
    public void JediPathActsOnlyForTheAlliance()
    {
        Assert.Equal(Orders(Owner.Empire, false), Orders(Owner.Empire, true));
        // Without the steps Luke takes an ordinary mission; with them his order changes to the raid.
        string? LukeOrder(List<string> orders) =>
            orders.FirstOrDefault(o => o.StartsWith($"CreateMission {Refs.Luke} ", StringComparison.Ordinal));
        List<string> with = Orders(Owner.Alliance, true);
        output.WriteLine(string.Join("\n", with));
        Assert.NotNull(LukeOrder(with));
        Assert.NotEqual(LukeOrder(Orders(Owner.Alliance, false)), LukeOrder(with));
    }

    /// <summary>
    /// The Coruscant finish: with Vader and Palpatine both held by the Alliance, Coruscant is the Alliance siege target
    /// only with the step on, and never for the Empire.
    /// </summary>
    [GameFact]
    public void CoruscantFinishTargetsCoruscantOnceBothLeadersAreHeld()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        game.Clock.Step(game);
        StarSystem coruscant = game.Known.Coruscant!;
        Knowledge.Update(game, coruscant, 10, Owner.Alliance);
        game.Clock.Flush(game);
        OpenSWRController Ai(Owner side, bool stepOn) => new(side)
        {
            Features = stepOn ? [OpenSWRController.V7.CoruscantFinish] : [],
        };
        Assert.Null(Ai(Owner.Alliance, true).Swarm.FinishTarget(game));
        Prisoners.Capture(game, game.Known.Vader!, game.Known.Luke!);
        Prisoners.Capture(game, game.Known.Palpatine!, game.Known.Luke!);
        Assert.True(SwarmStep.LeadersHeld(game));
        Assert.Same(coruscant, Ai(Owner.Alliance, true).Swarm.FinishTarget(game));
        Assert.Null(Ai(Owner.Alliance, false).Swarm.FinishTarget(game));
        Assert.Null(Ai(Owner.Empire, true).Swarm.FinishTarget(game));
    }
}
