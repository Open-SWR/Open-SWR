using System.Text.Json.Nodes;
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

    static (GameState Game, OpenSWRController Ai) Play(Owner side, int days, bool allianceHunt = true)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        if (!allianceHunt)
        {
            ai.Features = ai.Features.Remove(OpenSWRController.V7.AllianceHunt);
        }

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

    /// <summary>
    /// Idle fleets strike an enemy fleet seen in a system, for the Empire side only (the Alliance only with
    /// AllianceHunt).
    /// </summary>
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

        Assert.Equal(0, Play(Owner.Alliance, days: game.Day, allianceHunt: false).Ai.Recorded().FleetHuntLaunches);
    }

    /// <summary>
    /// The Alliance game with its default steps (no AllianceHunt), played until an idle fleet at an own base, in no
    /// attack group and carrying no leader, is clearly stronger than an Empire fleet seen near enough.
    /// </summary>
    static (GameState Game, OpenSWRController Ai) AllianceReady()
    {
        (GameState game, OpenSWRController ai) = OpenSWRAiTests.AllianceGame(Owner.Alliance);
        // Played without the game's default steps, so the hunt itself does not use up the chance first.
        ai.Features = [];
        while (game.Day < 900 && !CanStrike(game, ai))
        {
            game.Clock.Step(game);
        }

        Assert.True(CanStrike(game, ai));
        return (game, ai);
    }

    /// <summary>One idle Alliance fleet alone could strike a seen Empire fleet now.</summary>
    static bool CanStrike(GameState game, OpenSWRController ai)
    {
        var known = new OpenSWRController.Known(game, Owner.Alliance);
        var all = ai.Queries.Fleets(game).Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing))
            .ToList();
        return all.Count / HuntStep.HuntShare > 0 && all.Any(f =>
            f.Container is StarSystem { } at && at.Owner == Owner.Alliance
            && ai.Queries.Idle(game, f, new Claims())
            && ai.Board.Groups.All(g => g.Fleet != f.Ref) && !ai.BlockadeFleetRefs.Contains(f.Ref)
            && !BlockadeStep.CarriesLeader(f)
            && game.Systems.Any(s => s != at
                && !ai.Queries.Unscouted(game, s)
                && ai.Queries.ViewAge(game, s) <= HuntStep.HuntSeenDays
                && known.Fleets(s, Owner.Empire).Any(e => known.Strength(e, Owner.Empire) > 0)
                && Orders.TravelDays(game, at, s, Orders.Speed(game, f)) <= HuntStep.HuntTravelDays
                && known.Strength(f, Owner.Alliance) >= HuntStep.HuntFactor * ai.Hunt.SpaceStrength(known, s)));
    }

    /// <summary>One hunt turn of the Alliance controller, with a fresh order budget and no units claimed.</summary>
    static void Hunt(GameState game, OpenSWRController ai, bool on)
    {
        ai.Features = on
            ? OpenSWRController.DefaultFeatures.Add(OpenSWRController.V7.AllianceHunt)
            : OpenSWRController.DefaultFeatures.Remove(OpenSWRController.V7.AllianceHunt);
        ai.DayDue();
        ai.Hunt.HuntFleets(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims(),
            [.. ai.Queries.Own(game)]);
    }

    /// <summary>
    /// Without AllianceHunt the Alliance strikes no Empire fleet; with it idle fleets of one own base go to a system
    /// where the view shows an Empire fleet. The same fleet carrying Luke, or holding an attack group, stays.
    /// </summary>
    [GameFact]
    public void AllianceIdleFleetsStrikeASeenEmpireFleetWithTheFlag()
    {
        (GameState game, OpenSWRController ai) = AllianceReady();
        int from = ai.Recorded().IssueTrace!.Count;
        Hunt(game, ai, on: false);
        Assert.Equal(0, ai.Recorded().FleetHuntLaunches);
        Assert.Empty(ai.Hunt.FleetHunters);
        Assert.DoesNotContain(ai.Recorded().IssueTrace!.Skip(from), t => t.Command.Type == CommandType.Move);

        Hunt(game, ai, on: true);
        Assert.Equal(1, ai.Recorded().FleetHuntLaunches);
        var sent = ai.Hunt.FleetHunters.ToList();
        Assert.NotEmpty(sent);
        Command strike = ai.Recorded().IssueTrace!.Skip(from).Last(t => t.Result.Success
            && t.Command.Type == CommandType.Move
            && t.Command.Targets.All(x => sent.Contains(x.Target.Ref))).Command;
        StarSystem target = Assert.IsType<StarSystem>(strike.ArgRef);
        Assert.Contains(new OpenSWRController.Known(game, Owner.Alliance).Fleets(target, Owner.Empire), _ => true);
        StarSystem home = Assert.IsType<StarSystem>(Assert.Single(strike.Targets.Select(x => x.Target.Container)
            .Distinct()));
        Assert.Equal(Owner.Alliance, home.Owner);

        // The same game again, with Luke aboard the first fleet that went: it stays.
        (game, ai) = AllianceReady();
        Fleet fleet = ai.Queries.Fleets(game).Single(f => f.Ref == sent[0]);
        Character luke = game.Characters.Single(c => c.Ref == Refs.Luke);
        Objects.SetParent(game, luke, fleet.Contents.First(x => Family.IsCapitalShip(x.Type) && x.Existing));
        Hunt(game, ai, on: true);
        Assert.DoesNotContain(sent[0], ai.Hunt.FleetHunters);

        // And again, with the fleet holding an attack group: it stays.
        (game, ai) = AllianceReady();
        ai.Board.Groups.Add(new AttackGroup(target) { Fleet = sent[0] });
        Hunt(game, ai, on: true);
        Assert.DoesNotContain(sent[0], ai.Hunt.FleetHunters);
    }

    /// <summary>AllianceHunt is Alliance-only.</summary>
    [Fact]
    public void EmpireIgnoresTheAllianceHuntFlag() =>
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.AllianceHunt] }
            .On(OpenSWRController.V7.AllianceHunt));
}
