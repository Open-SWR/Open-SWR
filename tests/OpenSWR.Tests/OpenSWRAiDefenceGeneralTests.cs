using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's defence generals: an Alliance-only experimental step.</summary>
public class OpenSWRAiDefenceGeneralTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A threatened own system with own troops gets the fit character standing there as its general, with the flag on
    /// only; the posted general stays free for missions.
    /// </summary>
    [GameFact]
    public void ThreatenedSystemGetsAGeneralFreeForMissions()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var fit = game.Characters.Where(c => c.Owner == Owner.Alliance && DefenceStep.DefenceGeneralSkills(game, c))
            .ToList();
        output.WriteLine($"fit Alliance characters: {fit.Count} ({fit.Count(c => Family.Of(c.Type) >= Families.MinorCharacter)} minor)");
        Character general = fit.Where(c => c.Completed && !c.OnMission && c.CommandKind == 0).OrderBy(c => c.Key).First();
        StarSystem system = Assert.IsType<StarSystem>(general.Container);
        Assert.Contains(system.Contents, t => AiQueries.OwnTroop(t, Owner.Alliance) && t.Usable);
        var threat = new AssaultSightings.AssaultThreat(system, [], 0, 1, 1);
        var with = new OpenSWRController(Owner.Alliance)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = [OpenSWRController.V7.DefenceGeneral],
        };
        with.Defences.PostDefenceGenerals(game, [threat], new Claims());
        Assert.Equal(1, with.Recorded().DefenceGeneralPosts);
        Assert.Contains(with.Recorded().IssueTrace!, t => t.Command.Type == CommandType.MakeGeneral
            && t.Command.Targets[0].Target == general);
        general.CommandKind = CommandKind.General;
        Assert.True(with.Queries.Free(general, new Claims()));
        // Without the flag a general is not free for missions.
        Assert.False(new OpenSWRController(Owner.Alliance).Queries.Free(general, new Claims()));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.DefenceGeneral] }
            .On(OpenSWRController.V7.DefenceGeneral));

        // Elsewhere, the posted general moves to the next threatened system and is seen as coming there.
        StarSystem next = game.Systems.Where(s => s.Owner == Owner.Alliance && s != system
            && s.Contents.Any(t => AiQueries.OwnTroop(t, Owner.Alliance) && t.Usable)).OrderBy(s => s.Key).First();
        var mover = new OpenSWRController(Owner.Alliance)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = [OpenSWRController.V7.DefenceGeneral],
        };
        mover.IdleGenerals.Adopt(general);
        var far = new AssaultSightings.AssaultThreat(next, [], 0, 1, Orders.TravelDays(game, system, next, 100));
        mover.Defences.PostDefenceGenerals(game, [far], new Claims());
        Assert.Equal(1, mover.Recorded().DefenceGeneralMoves);
        Command move = mover.Recorded().IssueTrace!.Single(t => t.Result.Success).Command;
        Assert.True(Orders.Execute(game, move).Success);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        Assert.Same(next, general.Container);
        Assert.True(general.Enroute);
        mover.Defences.PostDefenceGenerals(game, [far], new Claims());
        Assert.Equal(1, mover.Recorded().DefenceGeneralMoves);
    }
}
