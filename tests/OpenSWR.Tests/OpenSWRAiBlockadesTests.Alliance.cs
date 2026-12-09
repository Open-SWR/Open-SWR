using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Alliance blockades (the blockade step runs for both sides).</summary>
public partial class OpenSWRAiBlockadesTests
{
    const Owner AllianceSide = Owner.Alliance;

    /// <summary>
    /// The Alliance game, played until its first blockade or day 900, or for exactly <paramref name="steps"/> clock
    /// steps; also the clock steps played.
    /// </summary>
    static (GameState Game, OpenSWRController Ai, int Steps) PlayAlliance(int? steps = null)
    {
        (GameState game, OpenSWRController ai) = OpenSWRAiFixture.AllianceGame(AllianceSide);
        int played = 0;
        while (steps is { } exact ? played < exact : game.Day < 900 && ai.Recorded().BlockadesSent == 0)
        {
            game.Clock.Step(game);
            played++;
        }

        return (game, ai, played);
    }

    /// <summary>
    /// An idle fleet goes from an own base to an Empire system with known mines or refineries. The same game again up
    /// to that decision, with the fleet that went carrying Luke, or holding an attack group: it stays.
    /// </summary>
    [GameFact]
    public void IdleFleetBlockadesAnEmpireMiningSystem()
    {
        (GameState game, OpenSWRController ai, int steps) = PlayAlliance();
        Assert.True(ai.Recorded().BlockadesSent > 0);
        uint sent = ai.BlockadeFleetRefs.First();
        Command order = ai.Recorded().IssueTrace!.Last(t => t.Result.Success
            && t.Command.Type == CommandType.Move
            && t.Command.Targets.Count == 1
            && t.Command.Targets[0].Target.Ref == sent).Command;
        StarSystem target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Empire, Knowledge.See(game, target, AllianceSide).Owner);
        Assert.Contains(new OpenSWRController.Known(game, AllianceSide).Contents(target), v => v.Owner == Owner.Empire
            && v.In(Families.Mine, Families.RefineryEnd));
        Assert.Equal(AllianceSide, Assert.IsType<StarSystem>(order.Targets[0].Target.Container).Owner);

        (game, ai, _) = PlayAlliance(steps - 1);
        Fleet fleet = ai.Queries.Fleets(game).Single(f => f.Ref == sent);
        Character luke = game.Characters.Single(c => c.Ref == Refs.Luke);
        Objects.SetParent(game, luke, fleet.Contents.First(x => Family.IsCapitalShip(x.Type) && x.Existing));
        game.Clock.Step(game);
        Assert.DoesNotContain(sent, ai.BlockadeFleetRefs);

        (game, ai, _) = PlayAlliance(steps - 1);
        ai.Board.Groups.Add(new AttackGroup(game.Systems.Single(s => s.Ref == target.Ref)) { Fleet = sent });
        game.Clock.Step(game);
        Assert.DoesNotContain(sent, ai.BlockadeFleetRefs);
    }
}
