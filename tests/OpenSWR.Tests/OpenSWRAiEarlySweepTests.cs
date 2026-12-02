using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>
/// The computer opponent's early sweep: an Alliance-only experimental step that runs the last sweep's rules in the
/// state just before the last-systems endgame.
/// </summary>
public class OpenSWRAiEarlySweepTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The thresholds: more than 10 and at most 20 Empire systems seen, at least 60 own systems. Never for the Empire
    /// side.
    /// </summary>
    [Fact]
    public void ThresholdsOnSeenEnemyAndOwnSystems()
    {
        Assert.True(AiQueries.EarlySweepHold(15, 60));
        Assert.True(AiQueries.EarlySweepHold(11, 60));
        Assert.True(AiQueries.EarlySweepHold(20, 60));
        Assert.False(AiQueries.EarlySweepHold(21, 60));
        Assert.False(AiQueries.EarlySweepHold(15, 59));
        Assert.False(AiQueries.EarlySweepHold(10, 60));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.EarlySweep] }
            .On(OpenSWRController.V7.EarlySweep));
    }

    /// <summary>
    /// A game where the Alliance owns exactly <paramref name="own"/> systems and its view shows exactly
    /// <paramref name="seen"/> Empire systems: neutral systems change hands until the counts fit, and the Alliance's
    /// view of each Empire system is written or blanked.
    /// </summary>
    static GameState State(int seen, int own)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        int Owned(Owner side) => game.Systems.Count(s => s.Owner == side && !s.Destroyed);
        foreach (StarSystem system in game.Systems.Where(s => s.Owner == Owner.Neutral && !s.Destroyed)
            .OrderBy(s => s.Key).ToList())
        {
            Owner to = Owned(Owner.Empire) < seen ? Owner.Empire
                : Owned(Owner.Alliance) < own ? Owner.Alliance
                : Owner.Neutral;
            Systems.StoreControl(game, system, system.Control with { Owner = to });
        }

        int shown = 0;
        foreach (StarSystem system in game.Systems.Where(s => s.Owner == Owner.Empire && !s.Destroyed)
            .OrderBy(s => s.Key))
        {
            if (shown++ < seen)
            {
                Knowledge.Update(game, system, 1, Owner.Alliance);
            }
            else
            {
                game.Views[(system, Owner.Alliance)] = new View { Owner = Owner.Neutral };
            }
        }

        return game;
    }

    /// <summary>The swarm's sweep of one decision: whether every known Empire system is a sweep target.</summary>
    bool Sweeps(int seen, int own, params OpenSWRController.V7[] features)
    {
        GameState game = State(seen, own);
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, Owner.Alliance) is { Owner: Owner.Empire, Destroyed: false })
            .OrderBy(s => s.Key)
            .ToList();
        output.WriteLine($"own {game.Systems.Count(s => s.Owner == Owner.Alliance && !s.Destroyed)}, "
            + $"Empire seen {enemies.Count}");
        Assert.Equal(seen, enemies.Count);
        Assert.Equal(own, game.Systems.Count(s => s.Owner == Owner.Alliance && !s.Destroyed));
        var ai = new OpenSWRController(Owner.Alliance) { Features = [.. features] };
        Assert.Equal(AiQueries.EarlySweepHold(seen, own), ai.Queries.EarlySweep(game));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [.. features] }.Queries.EarlySweep(game));
        ai.Swarm.SwarmAttack(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims(), enemies, [],
            _ => null);
        Assert.Equal(ai.Swarm.LastReload, ai.Swarm.SweepTargets.Count > 0);
        Assert.True(ai.Swarm.SweepTargets.Count == 0 || ai.Swarm.SweepTargets.SetEquals(enemies));
        return ai.Swarm.LastReload;
    }

    /// <summary>
    /// With 15 Empire systems seen and 60 own, the last sweep with the early sweep takes every known Empire system and
    /// turns on the troop-room rules; neither flag does so alone. Not at 21 seen, not below 60 own. At 10 or fewer seen
    /// the last sweep acts with or without the early sweep.
    /// </summary>
    [GameFact]
    public void EarlySweepRunsTheLastSweepBeforeTheEndgame()
    {
        const OpenSWRController.V7 Last = OpenSWRController.V7.LastSweep;
        const OpenSWRController.V7 Early = OpenSWRController.V7.EarlySweep;
        Assert.True(Sweeps(15, 60, Last, Early));
        Assert.False(Sweeps(15, 60, Last));
        Assert.False(Sweeps(15, 60, Early));
        Assert.False(Sweeps(21, 60, Last, Early));
        Assert.False(Sweeps(15, 59, Last, Early));
        Assert.True(Sweeps(10, 60, Last, Early));
        Assert.True(Sweeps(10, 60, Last));
    }
}
