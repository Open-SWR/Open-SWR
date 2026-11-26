using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent FleetHunt step: idle fleets of one base strike an enemy fleet seen nearby, for the Empire side
/// only.
/// </summary>
public class OpenSWRAiFleetHuntTests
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
        while (game.Day < days && ai.Recorded().FleetHuntLaunches == 0)
        {
            game.Clock.Step(game);
        }

        return (game, ai);
    }

    /// <summary>Idle fleets strike an enemy fleet seen in a system, for the Empire side only.</summary>
    [GameFact]
    public void IdleFleetsStrikeAnEnemyFleetForTheEmpireOnly()
    {
        (GameState? game, OpenSWRController? ai) = Play(Owner.Empire, days: 900);
        Assert.Equal(1, ai.Recorded().FleetHuntLaunches);
        // The strike: one move order for fleets that were idle at one base, to a system where the view shows an enemy
        // fleet.
        Command strike = ai.Recorded()
            .IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move
            && t.Command.Targets.All(x => x.Target is Fleet)
            && t.Command.Targets.All(x => ai.Hunt.FleetHunters.Contains(x.Target.Ref))).Command;
        StarSystem target = Assert.IsType<StarSystem>(strike.ArgRef);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Empire).Fleets(target, Owner.Alliance), _ => true);
        var fleets = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Empire && f.Existing
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        Assert.InRange(ai.Hunt.FleetHunters.Count, 1, fleets.Count / HuntStep.HuntShare);
        // They leave from one base.
        StarSystem from = Assert.IsType<StarSystem>(Assert.Single(strike.Targets.Select(x => x.Target.Container)
            .Distinct()));
        Assert.Equal(Owner.Empire, from.Owner);
        Assert.NotEqual(from, target);

        // A save taken during the strike gives the same hunt back, and saves the same again.
        JsonObject saved = ai.Save();
        Assert.NotNull(saved["hunters"]);
        var loaded = new OpenSWRController(Owner.Empire);
        loaded.Load(game, ai.Issued, System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString())!.AsObject());
        Assert.Equal(ai.Hunt.FleetHunters, loaded.Hunt.FleetHunters);
        Assert.Equal(saved.ToJsonString(), loaded.Save().ToJsonString());

        Assert.Equal(0, Play(Owner.Alliance, days: game.Day).Ai.Recorded().FleetHuntLaunches);
    }
}
