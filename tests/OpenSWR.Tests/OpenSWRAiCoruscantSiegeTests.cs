using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Coruscant siege: an Alliance-only experimental step.</summary>
public class OpenSWRAiCoruscantSiegeTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        game.Clock.Step(game);
        Knowledge.Update(game, game.Known.Coruscant!, 10, Owner.Alliance);
        game.Clock.Flush(game);
        return game;
    }

    static OpenSWRController Ai(Owner side, bool stepOn) => new(side)
    {
        Features = stepOn ? [OpenSWRController.V7.CoruscantSiege] : [],
    };

    /// <summary>
    /// Coruscant becomes the Alliance siege target only with the step on, with at least thirty own systems and at
    /// least twice the systems the view shows Empire-held; never for the Empire.
    /// </summary>
    [GameFact]
    public void CoruscantIsTheTargetOnceTheAllianceIsLargeEnough()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        bool EnemyInView(StarSystem s) =>
            Knowledge.See(game, s, Owner.Alliance) is { Owner: Owner.Empire, Destroyed: false };
        int enemy = game.Systems.Count(EnemyInView);
        int need = Math.Max(SwarmStep.CoruscantSiegeSystems, SwarmStep.CoruscantSiegeRatio * enemy);
        var spare = game.Systems.Where(s => s.Owner != Owner.Alliance && !EnemyInView(s)).OrderBy(s => s.Key).ToList();
        int own = game.Systems.Count(s => s.Owner == Owner.Alliance);
        Assert.True(own + spare.Count >= need);
        Assert.Null(Ai(Owner.Alliance, true).Swarm.FinishTarget(game));
        foreach (StarSystem system in spare.Take(need - own - 1))
        {
            system.Owner = Owner.Alliance;
        }

        Assert.Null(Ai(Owner.Alliance, true).Swarm.FinishTarget(game));
        spare[need - own - 1].Owner = Owner.Alliance;
        Assert.Same(coruscant, Ai(Owner.Alliance, true).Swarm.FinishTarget(game));
        Assert.Null(Ai(Owner.Alliance, false).Swarm.FinishTarget(game));
        Assert.Null(Ai(Owner.Empire, true).Swarm.FinishTarget(game));
    }

    /// <summary>
    /// The launch troops: the attack troops, at least the garrison requirement at the Alliance share, never above the
    /// siege fleets' troop room.
    /// </summary>
    [GameFact]
    public void LaunchTroopsFitTheRoom()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        OpenSWRController ai = Ai(Owner.Alliance, true);
        var known = new OpenSWRController.Known(game, Owner.Alliance);
        int attack = ai.Queries.AttackTroopsFor(known, coruscant);
        int floor = Systems.BaseRequirement(game, Knowledge.See(game, coruscant, Owner.Alliance).Support);
        Assert.True(attack > 2);
        Assert.Equal(Math.Max(attack, floor), ai.Swarm.CoruscantSiegeTroops(game, known, coruscant, 1000));
        Assert.Equal(2, ai.Swarm.CoruscantSiegeTroops(game, known, coruscant, 2));
    }
}
