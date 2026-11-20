using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Computer opponent FleetHunt step: idle fleets of one base strike an enemy fleet seen nearby, for the Empire side only.</summary>
public class OpenSWRAiFleetHuntTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Play(Owner side, bool flag, int days)
    {
        var game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196, Opponent: ComputerOpponent.OpenSWR), Definitions);
        var features = flag ? OpenSWRController.DefaultFeatures.Add(OpenSWRController.V7.FleetHunt) : OpenSWRController.DefaultFeatures.Remove(OpenSWRController.V7.FleetHunt);
        var ai = new OpenSWRController(side) { IssueTrace = [], Features = features };
        var other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        var rand = new UiRandom(() => 77); // the original AI's own generator, so the game repeats
        game.Controllers[side] = ai;
        game.Controllers[other] = new ComputerController(other) { Rand = n => rand.Rand(n) };
        foreach (var s in game.Sides.Values) s.Speed = 12;
        game.BattleResults = _ => null;
        while (game.Day < days && ai.FleetHuntLaunches == 0) game.Clock.Step(game);
        return (game, ai);
    }

    [GameFact]
    public void IdleFleetsStrikeAnEnemyFleetForTheEmpireOnly()
    {
        var (game, ai) = Play(Owner.Empire, flag: true, days: 900);
        Assert.Equal(1, ai.FleetHuntLaunches);
        // the strike: one move order for fleets that were idle at one base, to a system where the view shows an enemy fleet
        var strike = ai.IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move && t.Command.Targets.All(x => x.Target is Fleet)
            && t.Command.Targets.All(x => ai.FleetHunters.Contains(x.Target.Ref))).Command;
        var target = Assert.IsType<StarSystem>(strike.ArgRef);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Empire).Fleets(target, Owner.Alliance), _ => true);
        var fleets = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).Where(f => f.Owner == Owner.Empire && f.Existing
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        Assert.InRange(ai.FleetHunters.Count, 1, fleets.Count / OpenSWRController.HuntShare);
        var from = Assert.IsType<StarSystem>(Assert.Single(strike.Targets.Select(x => x.Target.Container).Distinct())); // they leave from one base
        Assert.Equal(Owner.Empire, from.Owner);
        Assert.NotEqual(from, target);

        // a save taken during the strike gives the same hunt back, and saves the same again
        var saved = ai.Save();
        Assert.NotNull(saved["hunters"]);
        var loaded = new OpenSWRController(Owner.Empire) { Features = ai.Features };
        loaded.Load(game, ai.Issued, System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString())!.AsObject());
        Assert.Equal(ai.FleetHunters, loaded.FleetHunters);
        Assert.Equal(saved.ToJsonString(), loaded.Save().ToJsonString());

        Assert.Equal(0, Play(Owner.Empire, flag: false, days: game.Day).Ai.FleetHuntLaunches);
        Assert.Equal(0, Play(Owner.Alliance, flag: true, days: game.Day).Ai.FleetHuntLaunches);
    }
}
