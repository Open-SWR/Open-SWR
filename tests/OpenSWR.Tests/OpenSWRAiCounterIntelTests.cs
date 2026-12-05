using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's counter-intelligence: an experimental step for both sides.</summary>
public class OpenSWRAiCounterIntelTests(ITestOutputHelper output)
{
    static bool IsMajor(GameObject o) =>
        Family.Of(o.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;

    /// <summary>
    /// A game with the OpenSWR AI on <paramref name="side"/>: a free own major character at an own system, a spare own
    /// troop at the nearest other own system, and, with <paramref name="threat"/>, an enemy character there on an
    /// abduction of that major, seen by the side through an espionage refresh of the system. Runs one
    /// counter-intelligence decision; returns the issued commands, the major, its system, the controller and the game.
    /// </summary>
    (List<Command> Issued, Character Major, StarSystem System, OpenSWRController Ai, GameState Game) Decide(
        Owner side, bool on, bool threat)
    {
        (GameState game, OpenSWRController ai) = OpenSWRAiTests.AllianceGame(side);
        ai.Features = on ? [OpenSWRController.V7.CounterIntel] : [];
        Owner enemy = OpenSWRAiTests.Other(side);
        Character major = game.Characters
            .Where(c => c.Owner == side && IsMajor(c) && ai.Queries.Free(c, new Claims())
                && c.Container is StarSystem { } at && at.Owner == side)
            .OrderBy(c => c.Key)
            .First();
        var system = (StarSystem)major.Container!;
        StarSystem near = ai.Queries.Own(game)
            .Where(s => s != system && !ai.Queries.AtRisk(s))
            .OrderBy(s => Orders.Distance(s, system))
            .ThenBy(s => s.Key)
            .First();
        GameObject spare = game.Created
            .Where(t => AiQueries.OwnTroop(t, side) && t.Usable && t.Container is StarSystem at && at != system)
            .OrderBy(t => t.Key)
            .First();
        Objects.SetParent(game, spare, near);
        Objects.SetParent(game, game.Created
            .Where(t => AiQueries.OwnTroop(t, side) && t.Usable && t.Container is StarSystem at && at != system
                && t != spare)
            .OrderBy(t => t.Key)
            .First(), near);
        if (threat)
        {
            Character spy = game.Characters
                .Where(c => c.Owner == enemy && c.Existing && c.Completed && !c.OnMission && !c.Captured)
                .OrderBy(c => c.Key)
                .First();
            Objects.SetParent(game, spy, system);
            Sim.Missions.Create(game, Refs.AbductionMission, enemy, major, [spy], [], 0, mandatory: false);
            Knowledge.Update(game, system, 10, side);
        }

        int from = ai.Recorded().IssueTrace!.Count;
        ai.Defences.CounterIntel(game, new OpenSWRController.Known(game, side), new Claims());
        var issued = ai.Recorded().IssueTrace!.Skip(from).Where(t => t.Result.Success).Select(t => t.Command).ToList();
        output.WriteLine($"{side} on {on} threat {threat}: major {major.Ref} at {system.Ref}, spare at {near.Ref}, "
            + $"issued {issued.Count}");
        return (issued, major, system, ai, game);
    }

    static void AssertProtectedAndGuarded(List<Command> issued, Character major, StarSystem system)
    {
        Assert.Contains(issued, c => c.Type == CommandType.Move && c.Targets[0].Target == major
            && c.ArgRef != system && c.ArgRef is StarSystem);
        Assert.Contains(issued, c => c.Type == CommandType.Move && Family.IsTroop(c.Targets[0].Target.Type)
            && c.ArgRef == system);
    }

    /// <summary>
    /// An enemy abduction seen at an own system with an own major character: with the flag the major leaves and a
    /// troop comes; without it nothing happens.
    /// </summary>
    [GameFact]
    public void AllianceMovesTheMajorAwayAndSendsATroop()
    {
        Assert.Empty(Decide(Owner.Alliance, on: false, threat: true).Issued);
        (List<Command> issued, Character major, StarSystem system, OpenSWRController ai, GameState _) =
            Decide(Owner.Alliance, on: true, threat: true);
        AssertProtectedAndGuarded(issued, major, system);
        Assert.Equal(1, ai.Recorded().CounterIntelThreats);
        Assert.Equal(1, ai.Recorded().CounterIntelDetectors);
        Assert.True(ai.Recorded().CounterIntelProtects >= 1);
    }

    /// <summary>The same for the Empire side.</summary>
    [GameFact]
    public void EmpireMovesTheMajorAwayAndSendsATroop()
    {
        Assert.Empty(Decide(Owner.Empire, on: false, threat: true).Issued);
        (List<Command> issued, Character major, StarSystem system, OpenSWRController _, GameState _) =
            Decide(Owner.Empire, on: true, threat: true);
        AssertProtectedAndGuarded(issued, major, system);
    }

    /// <summary>A system without a seen threat gets nothing, on either side.</summary>
    [GameFact]
    public void NoThreatNoMoves()
    {
        Assert.Empty(Decide(Owner.Alliance, on: true, threat: false).Issued);
        Assert.Empty(Decide(Owner.Empire, on: true, threat: false).Issued);
    }

    /// <summary>
    /// The guarded systems are saved only when there are any (with the flag), and load and save again unchanged.
    /// </summary>
    [GameFact]
    public void GuardedSystemsAreSavedWithTheFlagOnly()
    {
        (List<Command> _, Character _, StarSystem _, OpenSWRController on, GameState game) =
            Decide(Owner.Alliance, on: true, threat: true);
        string save = on.Save().ToJsonString();
        Assert.Contains("guarded", save);
        var reloaded = new OpenSWRController(Owner.Alliance);
        reloaded.Load(game, 0, on.Save());
        Assert.Equal(save, reloaded.Save().ToJsonString());
        Assert.DoesNotContain("guarded", Decide(Owner.Alliance, on: false, threat: true).Ai.Save().ToJsonString());
    }

    /// <summary>With the flag the system of an own key character is among the watch targets.</summary>
    [GameFact]
    public void KeySystemsAreWatched()
    {
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            (GameState game, OpenSWRController ai) = OpenSWRAiTests.AllianceGame(side);
            uint key = side == Owner.Alliance ? Refs.Mothma : Refs.Palpatine;
            var at = (StarSystem)Sim.Missions.Location(game.Characters.Single(c => c.Ref == key))!;
            var known = new OpenSWRController.Known(game, side);
            ai.Features = [];
            Assert.DoesNotContain(at, ai.Defences.WatchTargets(game, known));
            ai.Features = [OpenSWRController.V7.CounterIntel];
            Assert.Contains(at, ai.Defences.WatchTargets(game, known));
        }
    }

    /// <summary>The flag is for both sides.</summary>
    [Fact]
    public void BothSidesTakeTheFlag()
    {
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            Assert.True(new OpenSWRController(side) { Features = [OpenSWRController.V7.CounterIntel] }
                .On(OpenSWRController.V7.CounterIntel));
        }
    }
}
