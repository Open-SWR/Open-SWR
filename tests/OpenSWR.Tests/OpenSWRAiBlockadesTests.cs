using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Computer opponent Blockades step: idle fleets hold the orbit of the enemy's mining systems, for the Empire side only.</summary>
public class OpenSWRAiBlockadesTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Play(Owner side, bool flag, int days)
    {
        var game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196, Opponent: ComputerOpponent.OpenSWR), Definitions);
        var features = flag ? OpenSWRController.DefaultFeatures.Add(OpenSWRController.V7.Blockades) : OpenSWRController.DefaultFeatures.Remove(OpenSWRController.V7.Blockades);
        var ai = new OpenSWRController(side) { IssueTrace = [], Features = features };
        var other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        var rand = new UiRandom(() => 77); // the original AI's own generator, so the game repeats
        game.Controllers[side] = ai;
        game.Controllers[other] = new ComputerController(other) { Rand = n => rand.Rand(n) };
        foreach (var s in game.Sides.Values) s.Speed = 12;
        game.BattleResults = _ => null;
        while (game.Day < days && ai.BlockadesSent == 0) game.Clock.Step(game);
        return (game, ai);
    }

    [GameFact]
    public void IdleFleetsBlockadeAnEnemyMiningSystemForTheEmpireOnly()
    {
        var (game, ai) = Play(Owner.Empire, flag: true, days: 900);
        Assert.Equal(1, ai.BlockadesSent);
        // the order: one fleet that was idle at an own base, moved to an enemy system where the view shows enemy mines or refineries
        var order = ai.IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move && t.Command.Targets.Count == 1
            && ai.BlockadeFleetRefs.Contains(t.Command.Targets[0].Target.Ref)).Command;
        var target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Alliance, Knowledge.See(game, target, Owner.Empire).Owner);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Empire).Contents(target), v => v.Owner == Owner.Alliance && v.In(Families.Mine, Families.RefineryEnd));
        var from = Assert.IsType<StarSystem>(order.Targets[0].Target.Container);
        Assert.Equal(Owner.Empire, from.Owner);

        // a save taken with the blockade under way gives the same blockade back, and saves the same again
        var saved = ai.Save();
        Assert.NotNull(saved["blockades"]);
        var loaded = new OpenSWRController(Owner.Empire) { Features = ai.Features };
        loaded.Load(game, ai.Issued, System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString())!.AsObject());
        Assert.Equal(ai.BlockadeFleetRefs, loaded.BlockadeFleetRefs);
        Assert.Equal(saved.ToJsonString(), loaded.Save().ToJsonString());

        Assert.Equal(0, Play(Owner.Empire, flag: false, days: game.Day).Ai.BlockadesSent);
        Assert.Equal(0, Play(Owner.Alliance, flag: true, days: game.Day).Ai.BlockadesSent);
    }
}
