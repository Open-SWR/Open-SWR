using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>
/// The computer opponent's last-systems endgame: the Alliance-only last sweep and last scout, and the state test they
/// share.
/// </summary>
public class OpenSWRAiLastSystemsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState NewGameState() => NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
        Opponent: ComputerOpponent.OpenSWR), Definitions);

    /// <summary>
    /// A game where the Alliance owns every system the Empire does not (the endgame by own count); the Empire keeps its
    /// starting systems.
    /// </summary>
    static GameState Endgame()
    {
        GameState game = NewGameState();
        foreach (StarSystem system in game.Systems.Where(s => s.Owner != Owner.Empire && !s.Destroyed))
        {
            Systems.StoreControl(game, system, system.Control with { Owner = Owner.Alliance });
        }

        return game;
    }

    /// <summary>The thresholds: at most 10 Empire systems seen (none counts), at least 60 own systems.</summary>
    [Fact]
    public void ThresholdsOnSeenEnemyAndOwnSystems()
    {
        Assert.True(AiQueries.LastSystemsHold(10, 60));
        Assert.True(AiQueries.LastSystemsHold(0, 60));
        Assert.False(AiQueries.LastSystemsHold(11, 60));
        Assert.False(AiQueries.LastSystemsHold(10, 59));
    }

    /// <summary>
    /// The opening is not the endgame (the Alliance owns few systems); with 60 or more own systems and the Empire seen
    /// at 10 or fewer it is, for the Alliance only. Both flags act only for the Alliance.
    /// </summary>
    [GameFact]
    public void EndgameByOwnCountForTheAllianceOnly()
    {
        var alliance = new OpenSWRController(Owner.Alliance);
        Assert.False(alliance.Queries.LastSystems(NewGameState()));

        GameState game = Endgame();
        int seen = game.Systems
            .Count(s => Knowledge.See(game, s, Owner.Alliance) is { Owner: Owner.Empire, Destroyed: false });
        output.WriteLine($"own {game.Systems.Count(s => s.Owner == Owner.Alliance)}, Empire seen {seen}");
        Assert.InRange(seen, 1, 10);
        Assert.True(alliance.Queries.LastSystems(game));
        Assert.False(new OpenSWRController(Owner.Empire).Queries.LastSystems(game));

        foreach (OpenSWRController.V7 flag in new[] { OpenSWRController.V7.LastSweep, OpenSWRController.V7.LastScout })
        {
            Assert.True(new OpenSWRController(Owner.Alliance) { Features = [flag] }.On(flag));
            Assert.False(new OpenSWRController(Owner.Empire) { Features = [flag] }.On(flag));
        }
    }

    /// <summary>
    /// In the endgame the last sweep makes every known Empire system a sweep target and turns on the troop-room rules;
    /// without the flag the Alliance's swarm has neither.
    /// </summary>
    [GameFact]
    public void LastSweepTakesEveryKnownEmpireSystem()
    {
        GameState game = Endgame();
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, Owner.Alliance) is { Owner: Owner.Empire, Destroyed: false })
            .OrderBy(s => s.Key)
            .ToList();
        (HashSet<StarSystem> Targets, bool Reload) Sweep(bool stepOn)
        {
            var ai = new OpenSWRController(Owner.Alliance)
            {
                Features = stepOn ? [OpenSWRController.V7.LastSweep] : [],
            };
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            ai.Swarm.SwarmAttack(game, known, new Claims(), enemies, [], _ => null);
            return (ai.Swarm.SweepTargets, ai.Swarm.LastReload);
        }

        (HashSet<StarSystem> targets, bool reload) = Sweep(true);
        Assert.Equal(enemies.ToHashSet(), targets);
        Assert.True(reload);
        (targets, reload) = Sweep(false);
        Assert.Empty(targets);
        Assert.False(reload);
    }

    /// <summary>
    /// The last scout's order: systems the view shows Empire-held first, then the nearer to a system the view shows
    /// Empire-held.
    /// </summary>
    [GameFact]
    public void LastScoutLooksNearTheEmpireFirst()
    {
        GameState game = NewGameState();
        var ai = new OpenSWRController(Owner.Alliance) { Features = [OpenSWRController.V7.LastScout] };
        var views = game.Systems.ToDictionary(s => s, s => Knowledge.See(game, s, Owner.Alliance));
        var enemy = game.Systems.Where(s => views[s].Owner == Owner.Empire && !views[s].Destroyed).ToList();
        Assert.NotEmpty(enemy);
        List<StarSystem> order = ai.CharacterMissions.LastScoutOrder(
            game, views, ai.Queries.Sectors(game), null, game.Systems.Where(s => views[s].Owner != Owner.Alliance));
        Assert.All(order.Take(enemy.Count), s => Assert.Equal(Owner.Empire, views[s].Owner));
        var distances = order.Skip(enemy.Count).Select(s => enemy.Min(e => Orders.Distance(e, s))).ToList();
        Assert.Equal(distances.Order(), distances);
    }
}
