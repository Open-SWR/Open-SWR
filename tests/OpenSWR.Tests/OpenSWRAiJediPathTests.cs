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
    /// A new game where every Empire system other than Coruscant with at least three detecting units has its
    /// characters moved to Coruscant and a fresh Alliance view (the foil trial systems, returned in
    /// <paramref name="trialSystems"/>, with the Espionage mission type in <paramref name="espionage"/>), and the mission
    /// orders of one decision of a controller for <paramref name="side"/> with or without the two steps.
    /// </summary>
    /// <summary>
    /// Moves the Empire characters of every Empire system other than Coruscant with at least three detecting units to
    /// Coruscant and gives those systems a fresh Alliance view; returns them.
    /// </summary>
    static List<StarSystem> TrialSystems(GameState game)
    {
        static IEnumerable<GameObject> Tree(GameObject o) => o.Contents.SelectMany(c => Tree(c).Prepend(c));
        static bool Detector(GameObject o) =>
            Family.IsTroop(o.Type) || Family.IsCapitalShip(o.Type)
            || Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters;
        // The Empire characters away from Coruscant go there, so the guarded Empire systems have none.
        StarSystem coruscant = game.Known.Coruscant!;
        List<StarSystem> trial = [.. game.Systems.Where(s => s.Owner == Owner.Empire && s != coruscant
            && Tree(s).Count(Detector) >= 3)];
        foreach (StarSystem system in trial)
        {
            foreach (Character character in Tree(system).OfType<Character>().ToList())
            {
                Objects.SetParent(game, character, coruscant);
            }

            Knowledge.Update(game, system, 10, Owner.Alliance);
        }

        Knowledge.Update(game, coruscant, 10, Owner.Alliance);
        game.Clock.Flush(game);
        return trial;
    }

    List<string> Orders(Owner side, bool stepsOn, out List<uint> trialSystems, out uint espionage)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        if (stepsOn)
        {
            ai.Features = ai.Features.Union([OpenSWRController.V7.JediPath, OpenSWRController.V7.CoruscantFinish]);
        }

        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        Character luke = game.Known.Luke!;
        List<StarSystem> trial = TrialSystems(game);
        trialSystems = [.. trial.Select(s => s.Ref)];
        espionage = OpenSWRController.TypeOf(game, MissionKind.Espionage)!.Common.Ref;
        output.WriteLine($"Luke Force {luke.Force} at {luke.System?.Ref}, trial systems {trial.Count}");
        var known = new OpenSWRController.Known(game, side);
        ai.CharacterMissions.Assign(game, known, ai.Queries.Sectors(game), new Claims());
        return [.. ai.Recorded().IssueTrace!.Where(x => x.Result.Success)
            .Select(x => $"{x.Command.Type} {string.Join("+", x.Command.Targets.Select(t => t.Item1.Ref))} at {x.Command.ArgRef?.Ref} {string.Join(",", x.Command.Fields)}")];
    }

    /// <summary>
    /// The Jedi path acts only for the Alliance: an Empire controller with both steps on orders exactly what it orders
    /// without them, while the Alliance controller sends Luke alone to a foil trial system before Dagobah.
    /// </summary>
    [GameFact]
    public void JediPathActsOnlyForTheAlliance()
    {
        Assert.Equal(Orders(Owner.Empire, false, out _, out _), Orders(Owner.Empire, true, out _, out _));
        string? LukeOrder(List<string> orders) =>
            orders.FirstOrDefault(o => o.StartsWith($"CreateMission {Refs.Luke} ", StringComparison.Ordinal));
        List<string> with = Orders(Owner.Alliance, true, out List<uint> trialSystems, out uint espionage);
        output.WriteLine(string.Join("\n", with));
        Assert.NotEmpty(trialSystems);
        // Luke alone (no "+" for another member), at one of the trial systems, on espionage.
        string? order = LukeOrder(with);
        Assert.NotNull(order);
        Assert.Contains(
            trialSystems, s => order!.StartsWith($"CreateMission {Refs.Luke} at {s} ", StringComparison.Ordinal));
        Assert.EndsWith($",{espionage}", order, StringComparison.Ordinal);
        Assert.NotEqual(LukeOrder(Orders(Owner.Alliance, false, out _, out _)), order);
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

    /// <summary>
    /// The Vader clear rule drops exactly the foil trial targets Vader, from the system his view shows, reaches at most
    /// the stay days after Luke does, and none without the rule.
    /// </summary>
    [GameFact]
    public void VaderClearDropsTargetsVaderReachesInTime()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        game.Clock.Step(game);
        TrialSystems(game);
        StarSystem lukeAt = Assert.IsType<StarSystem>(Missions.Location(game.Known.Luke!));
        StarSystem vaderAt = Assert.IsType<StarSystem>(Missions.Location(game.Known.Vader!));
        var ai = new OpenSWRController(Owner.Alliance);
        var known = new OpenSWRController.Known(game, Owner.Alliance);
        List<StarSystem> all = [.. ai.CharacterMissions.FoilTrialTargets(game, known, lukeAt, int.MaxValue, false)];
        // No view of Vader yet: the rule is skipped.
        Assert.Equal(all, ai.CharacterMissions.FoilTrialTargets(game, known, lukeAt, int.MaxValue, true));
        Knowledge.Update(game, vaderAt, 10, Owner.Alliance);
        game.Clock.Flush(game);
        List<StarSystem> clear = [.. ai.CharacterMissions.FoilTrialTargets(game, known, lukeAt, int.MaxValue, true)];
        bool Near(StarSystem s) => Sim.Orders.TravelDays(game, vaderAt, s, 100)
            <= Sim.Orders.TravelDays(game, lukeAt, s, 100) + MissionStep.VaderClearStayDays;
        output.WriteLine($"targets {all.Count}, with Vader clear {clear.Count}");
        Assert.Contains(all, Near);
        Assert.Equal(all.Where(s => !Near(s)), clear);
    }
}
