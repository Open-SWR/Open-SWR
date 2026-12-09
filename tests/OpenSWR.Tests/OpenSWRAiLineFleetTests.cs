using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's line fleet (Alliance only).</summary>
public class OpenSWRAiLineFleetTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// Three attack groups without an interdictor: only the two main groups get one and the third shipyard pick of one
    /// decision is another ship; with two groups formed, an idle fleet at a group's staging system hands its ships to
    /// the group fleet.
    /// </summary>
    [GameFact]
    public void InterdictorsCappedAndIdleFleetsJoinTheMainGroups()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var targets = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => s.Key).Take(3).ToList();
        var stagings = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).Take(3).ToList();
        // Every Alliance ship researched, the interdictor among them.
        game.Sides[Owner.Alliance].ResearchOrder[0] = Research.Candidates(game, Owner.Alliance, Families.Shipyard)
            .Max(r => (int)r.Get(SdField.ResearchOrder));
        var known = new OpenSWRController.Known(game, Owner.Alliance);
        var ai = new OpenSWRController(Owner.Alliance);
        for (int i = 0; i < 3; i++)
        {
            ai.Board.AddGroup(targets[i], stagings[i]);
        }

        ai.Doctrine.Deciding(true);
        List<SdRecord?> picks = [.. Enumerable.Range(0, 3).Select(_ => ai.Doctrine.DoctrineShip(game, known, 100000))];
        ai.Doctrine.Deciding(false);
        bool Interdictor(SdRecord? ship) => ship?.Get(SdField.InterdictionStrength) > 0;
        output.WriteLine($"picks: {string.Join(", ", picks.Select(s => s?.Common.Ref))}");
        Assert.True(Interdictor(picks[0]) && Interdictor(picks[1]));
        Assert.False(Interdictor(picks[2]));

        uint ship = game.Created.First(o => o.Owner == Owner.Alliance && Family.IsCapitalShip(o.Type)).Type;
        Fleet NewFleet(StarSystem at)
        {
            var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, at, completed: true);
            Objects.Create(game, ship, Owner.Alliance, fleet, completed: true);
            return fleet;
        }

        Fleet host = NewFleet(stagings[0]), other = NewFleet(stagings[1]), idle = NewFleet(stagings[0]);
        game.Clock.Flush(game);
        var gather = new OpenSWRController(Owner.Alliance)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
        };
        gather.Swarm.AddSwarmGroup(targets[0], stagings[0], host);
        gather.Swarm.AddSwarmGroup(targets[1], stagings[1], other);
        gather.Swarm.GatherMainFleets(game, new Claims(), [host, other, idle]);
        Command move = gather.Recorded().IssueTrace!.Single(t => t.Result.Success).Command;
        Assert.Equal(CommandType.Move, move.Type);
        Assert.Same(host, move.ArgRef);
        Assert.All(move.Targets, t => Assert.Same(idle, t.Target.Container));
    }
}
