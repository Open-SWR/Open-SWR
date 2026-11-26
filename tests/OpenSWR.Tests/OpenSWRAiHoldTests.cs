using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Computer opponent holding of systems a swarm has taken: how many troops stay.</summary>
public class OpenSWRAiHoldTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai, StarSystem Taken) Game(int share, int troops)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Empire) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        // The system "just taken": an own populated system with the given own share and own troops there.
        StarSystem taken = game.Systems.Where(s => s.Owner == Owner.Empire && s.Populated).OrderBy(s => s.Key).First();
        uint troop = game.Definitions.Troops.First(t => t.Empire != 0).Common.Ref;
        foreach (GameObject t in taken.Contents.Where(x => Family.IsTroop(x.Type)).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        for (int i = 0; i < troops; i++)
        {
            Objects.Create(game, troop, Owner.Empire, taken, completed: true);
        }

        game.Clock.Flush(game);
        // The Alliance's support; the Empire's share is the rest (set after the flush, which moves it).
        taken.Support = 100 - share;
        return (game, ai, taken);
    }

    /// <summary>
    /// A taken system keeps the swarm floor SwarmGarrison, 2 (or the garrison rule's keep, when higher); the rest
    /// re-embark.
    /// </summary>
    [GameFact]
    public void TakenSystemKeepsTheFloor()
    {
        (GameState game, OpenSWRController ai, StarSystem? taken) = Game(55, 6);
        Assert.Equal(Math.Max(2, ai.Queries.Keep(taken)), 6 - ai.Swarm.SwarmSpareForTest(game, taken).Count);
    }
}
