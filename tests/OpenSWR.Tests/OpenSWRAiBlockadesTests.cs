using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent Blockades step: idle fleets hold the orbit of the enemy's mining systems, for the Empire side
/// only.
/// </summary>
public class OpenSWRAiBlockadesTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Play(Owner side, int days)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        Owner other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        // The original AI's own generator, so the game repeats.
        var rand = new UiRandom(() => 77);
        game.Controllers[side] = ai;
        game.Controllers[other] = new ComputerController(other) { Rand = n => rand.Rand(n) };
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        while (game.Day < days && ai.Recorded().BlockadesSent == 0)
        {
            game.Clock.Step(game);
        }

        return (game, ai);
    }

    /// <summary>An idle fleet is sent to blockade an enemy mining system, for the Empire side only.</summary>
    [GameFact]
    public void IdleFleetsBlockadeAnEnemyMiningSystemForTheEmpireOnly()
    {
        (GameState? game, OpenSWRController? ai) = Play(Owner.Empire, days: 900);
        Assert.Equal(1, ai.Recorded().BlockadesSent);
        // The order: one fleet that was idle at an own base, moved to an enemy system where the view shows enemy mines
        // or refineries.
        Command order = ai.Recorded()
            .IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move
            && t.Command.Targets.Count == 1
            && ai.BlockadeFleetRefs.Contains(t.Command.Targets[0].Target.Ref)).Command;
        StarSystem target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Alliance, Knowledge.See(game, target, Owner.Empire).Owner);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Empire).Contents(target), v => v.Owner == Owner.Alliance
            && v.In(Families.Mine, Families.RefineryEnd));
        StarSystem from = Assert.IsType<StarSystem>(order.Targets[0].Target.Container);
        Assert.Equal(Owner.Empire, from.Owner);

        // A save taken with the blockade under way gives the same blockade back, and saves the same again.
        JsonObject saved = ai.Save();
        Assert.NotNull(saved["blockades"]);
        var loaded = new OpenSWRController(Owner.Empire);
        loaded.Load(game, ai.Issued, System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString())!.AsObject());
        Assert.Equal(ai.BlockadeFleetRefs, loaded.BlockadeFleetRefs);
        Assert.Equal(saved.ToJsonString(), loaded.Save().ToJsonString());

        Assert.Equal(0, Play(Owner.Alliance, days: game.Day).Ai.Recorded().BlockadesSent);
    }
}
