using System.Text.Json.Nodes;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent FleetHunt step: idle fleets of one base strike an enemy fleet seen nearby, for both sides.
/// </summary>
public class OpenSWRAiFleetHuntTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The game with the OpenSWR AI on <paramref name="side"/>, played until its first fleet hunt or day
    /// <paramref name="days"/>, or for exactly <paramref name="steps"/> clock steps; also the clock steps played.
    /// </summary>
    static (GameState Game, OpenSWRController Ai, int Steps) Play(Owner side, int days, int? steps = null)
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
        int played = 0;
        while (steps is { } exact ? played < exact : game.Day < days && ai.Recorded().FleetHuntLaunches == 0)
        {
            game.Clock.Step(game);
            played++;
        }

        return (game, ai, played);
    }

    /// <summary>
    /// The Empire's idle fleets strike an Alliance fleet seen in a system.
    /// </summary>
    [GameFact]
    public void EmpireIdleFleetsStrikeASeenAllianceFleet()
    {
        (GameState game, OpenSWRController ai, int _) = Play(Owner.Empire, days: 900);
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
    }

    /// <summary>
    /// The Alliance's idle fleets of one own base go to a system where the view shows an Empire fleet. The same game
    /// again up to that decision, with the first fleet that went carrying Luke, or holding an attack group: it stays.
    /// </summary>
    [GameFact]
    public void AllianceIdleFleetsStrikeASeenEmpireFleet()
    {
        (GameState game, OpenSWRController ai, int steps) = Play(Owner.Alliance, days: 900);
        Assert.Equal(1, ai.Recorded().FleetHuntLaunches);
        var sent = ai.Hunt.FleetHunters.ToList();
        Assert.NotEmpty(sent);
        Command strike = ai.Recorded().IssueTrace!.Last(t => t.Result.Success
            && t.Command.Type == CommandType.Move
            && t.Command.Targets.All(x => sent.Contains(x.Target.Ref))).Command;
        StarSystem target = Assert.IsType<StarSystem>(strike.ArgRef);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Alliance).Fleets(target, Owner.Empire), _ => true);
        StarSystem home = Assert.IsType<StarSystem>(Assert.Single(strike.Targets.Select(x => x.Target.Container)
            .Distinct()));
        Assert.Equal(Owner.Alliance, home.Owner);

        (game, ai, _) = Play(Owner.Alliance, days: 900, steps: steps - 1);
        Fleet fleet = ai.Queries.Fleets(game).Single(f => f.Ref == sent[0]);
        Character luke = game.Characters.Single(c => c.Ref == Refs.Luke);
        Objects.SetParent(game, luke, fleet.Contents.First(x => Family.IsCapitalShip(x.Type) && x.Existing));
        game.Clock.Step(game);
        Assert.DoesNotContain(sent[0], ai.Hunt.FleetHunters);

        (game, ai, _) = Play(Owner.Alliance, days: 900, steps: steps - 1);
        ai.Board.Groups.Add(new AttackGroup(game.Systems.Single(s => s.Ref == target.Ref)) { Fleet = sent[0] });
        game.Clock.Step(game);
        Assert.DoesNotContain(sent[0], ai.Hunt.FleetHunters);
    }
}
