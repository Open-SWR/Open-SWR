using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent guarded rest: Mon Mothma and Luke wait in a guarded own system between missions, for the
/// Alliance side only.
/// </summary>
public class OpenSWRAiGuardedRestTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Play(Owner side, bool guardedRest, int days)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = guardedRest ? [OpenSWRController.V7.GuardedRest] : [],
        };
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
        while (game.Day < days && ai.Recorded().GuardedRestMoves == 0)
        {
            game.Clock.Step(game);
        }

        return (game, ai);
    }

    /// <summary>The issued orders as text (type, targets, destination), for comparing two games.</summary>
    static List<string> Orders(OpenSWRController ai) =>
        [.. ai.Recorded().IssueTrace!.Select(t =>
            $"{t.Command.Type} {string.Join(",", t.Command.Targets.Select(x => x.Target.Ref))} {t.Command.ArgRef?.Ref}")];

    /// <summary>
    /// As the Alliance a leader is moved to a guarded own system with more detecting units; as the Empire the flag
    /// changes no order.
    /// </summary>
    [GameFact]
    public void LeadersRestInAGuardedSystemForTheAllianceOnly()
    {
        (GameState game, OpenSWRController ai) = Play(Owner.Alliance, guardedRest: true, days: 1000);
        Assert.Equal(1, ai.Recorded().GuardedRestMoves);
        Command order = ai.Recorded().IssueTrace!.Last(t => t.Result.Success && t.Command.Type == CommandType.Move
            && t.Command.Targets.Count == 1 && t.Command.Targets[0].Target.Ref is Refs.Mothma or Refs.Luke).Command;
        StarSystem target = Assert.IsType<StarSystem>(order.ArgRef);
        Assert.Equal(Owner.Alliance, target.Owner);
        Assert.Empty(new OpenSWRController.Known(game, Owner.Alliance).Fleets(target, Owner.Empire));

        (GameState _, OpenSWRController off) = Play(Owner.Empire, guardedRest: false, days: 200);
        (GameState _, OpenSWRController on) = Play(Owner.Empire, guardedRest: true, days: 200);
        Assert.Equal(0, on.Recorded().GuardedRestMoves);
        Assert.Equal(Orders(off), Orders(on));
    }
}
