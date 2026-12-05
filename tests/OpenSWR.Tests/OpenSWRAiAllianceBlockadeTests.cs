using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Alliance blockades: an Alliance-only experimental step.</summary>
public class OpenSWRAiAllianceBlockadeTests
{
    const Owner Side = Owner.Alliance;

    /// <summary>
    /// The Alliance game, played without the flag until the blockade step could take a fleet (an idle fleet at an own
    /// base, in no attack group, near enough to a scouted Empire system with known mines or refineries).
    /// </summary>
    static (GameState Game, OpenSWRController Ai) Ready()
    {
        (GameState game, OpenSWRController ai) = OpenSWRAiTests.AllianceGame(Side);
        while (game.Day < 900 && Candidates(game, ai) == 0)
        {
            game.Clock.Step(game);
        }

        Assert.True(Candidates(game, ai) > 0);
        return (game, ai);
    }

    /// <summary>The fleets the blockade step could take now (measured by one blockade turn).</summary>
    static int Candidates(GameState game, OpenSWRController ai)
    {
        int before = ai.Recorded().BlockadeCandidateSum;
        SetFlag(ai, on: false);
        Blockade(game, ai);
        return ai.Recorded().BlockadeCandidateSum - before;
    }

    /// <summary>Turns the flag on or off.</summary>
    static void SetFlag(OpenSWRController ai, bool on) =>
        ai.Features = on ? [OpenSWRController.V7.AllianceBlockade] : [];

    /// <summary>One blockade turn of the controller, with a fresh order budget and no units claimed.</summary>
    static void Blockade(GameState game, OpenSWRController ai)
    {
        ai.DayDue();
        ai.Blockades.BlockadeFleets(game, new OpenSWRController.Known(game, Side), new Claims(), [.. ai.Queries.Own(game)]);
    }

    /// <summary>
    /// Without the flag the Alliance sends no blockade; with it an idle fleet goes to an Empire system with known mines
    /// or refineries. The same fleet carrying Luke, or holding an attack group, stays.
    /// </summary>
    [GameFact]
    public void IdleFleetBlockadesAnEmpireMiningSystemWithTheFlag()
    {
        (GameState game, OpenSWRController ai) = Ready();
        int from = ai.Recorded().IssueTrace!.Count;
        Blockade(game, ai);
        Assert.Equal(0, ai.Recorded().BlockadesSent);
        Assert.Empty(ai.BlockadeFleetRefs);
        Assert.DoesNotContain(ai.Recorded().IssueTrace!.Skip(from), t => t.Command.Type == CommandType.Move);

        SetFlag(ai, on: true);
        Blockade(game, ai);
        Assert.Equal(1, ai.Recorded().BlockadesSent);
        uint sent = Assert.Single(ai.BlockadeFleetRefs);
        Command order = ai.Recorded().IssueTrace!.Skip(from).Last(t => t.Result.Success
            && t.Command.Type == CommandType.Move
            && t.Command.Targets.Count == 1
            && t.Command.Targets[0].Target.Ref == sent).Command;
        StarSystem target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Empire, Knowledge.See(game, target, Side).Owner);
        Assert.Contains(new OpenSWRController.Known(game, Side).Contents(target), v => v.Owner == Owner.Empire
            && v.In(Families.Mine, Families.RefineryEnd));
        Assert.Equal(Side, Assert.IsType<StarSystem>(order.Targets[0].Target.Container).Owner);

        // The same game again, with Luke aboard the fleet that went: it stays.
        (game, ai) = Ready();
        Fleet fleet = ai.Queries.Fleets(game).Single(f => f.Ref == sent);
        Character luke = game.Characters.Single(c => c.Ref == Refs.Luke);
        Objects.SetParent(game, luke, fleet.Contents.First(x => Family.IsCapitalShip(x.Type) && x.Existing));
        SetFlag(ai, on: true);
        Blockade(game, ai);
        Assert.DoesNotContain(sent, ai.BlockadeFleetRefs);

        // And again, with the fleet holding an attack group: it stays.
        (game, ai) = Ready();
        ai.Board.Groups.Add(new AttackGroup(target) { Fleet = sent });
        SetFlag(ai, on: true);
        Blockade(game, ai);
        Assert.DoesNotContain(sent, ai.BlockadeFleetRefs);
    }

    /// <summary>The flag is Alliance-only.</summary>
    [Fact]
    public void EmpireIgnoresTheFlag() =>
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.AllianceBlockade] }
            .On(OpenSWRController.V7.AllianceBlockade));
}
