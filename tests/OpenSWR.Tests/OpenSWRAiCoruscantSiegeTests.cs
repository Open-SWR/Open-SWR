using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's Coruscant siege: an Alliance-only experimental step.</summary>
public class OpenSWRAiCoruscantSiegeTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>A new game whose Alliance view shows Coruscant.</summary>
    static GameState Game()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        game.Clock.Step(game);
        Knowledge.Update(game, game.Known.Coruscant!, 10, Owner.Alliance);
        game.Clock.Flush(game);
        return game;
    }

    /// <summary>A controller for <paramref name="side"/> with or without the step.</summary>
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

    /// <summary>
    /// At Coruscant with Empire troops in view: a siege fleet whose bombardment gets through the shields bombards and
    /// does not land; one whose bombardment does not goes home to its staging system and neither bombards nor lands.
    /// </summary>
    [GameFact]
    public void SiegeBombardsTroopsAndGoesHomeWhenTooWeak()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        foreach (StarSystem system in game.Systems.Where(s => s.Owner == Owner.Neutral).OrderBy(s => s.Key).Take(40))
        {
            system.Owner = Owner.Alliance;
        }

        StarSystem staging = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).First();
        // No Empire fleet in orbit: it would hold back both the bombardment and the landing.
        StarSystem away = game.Systems.Where(s => s.Owner == Owner.Empire && s != coruscant).OrderBy(s => s.Key).First();
        foreach (Fleet empire in coruscant.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire).ToList())
        {
            Objects.SetParent(game, empire, away);
        }

        Knowledge.Update(game, coruscant, 10, Owner.Alliance);
        uint troop = game.Created.First(o => o.Owner == Owner.Alliance && Family.IsTroop(o.Type)).Type;
        // A bombardment of four per ship with room for four troops.
        uint ship = game.Definitions.CapitalShips.First(r => r.TroopCapacity == 4
            && game.Definitions.Resolve(r.Common.Ref)?.Get(SdField.Bombardment) == 4).Common.Ref;
        List<Command> Orders(int ships)
        {
            var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, coruscant, completed: true);
            for (int i = 0; i < ships; i++)
            {
                GameObject carrier = Objects.Create(game, ship, Owner.Alliance, fleet, completed: true);
                Objects.Create(game, troop, Owner.Alliance, carrier, completed: true);
            }

            game.Clock.Flush(game);
            OpenSWRController ai = Ai(Owner.Alliance, true);
            ai.Recorder = new TestRecorder { IssueTrace = [] };
            ai.Swarm.SiegeTargetFor(game, staging);
            Assert.True(ai.Swarm.CoruscantSiege);
            ai.Swarm.AddSwarmGroup(coruscant, staging, fleet);
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            Assert.True(ai.Queries.EnemyTroops(known, coruscant) > 0);
            ai.Attacks.Run(game, known, new Claims(), ai.Board.Groups[0], [fleet]);
            Objects.SetParent(game, fleet, staging);
            foreach ((Command c, OrderResult r) in ai.Recorded().IssueTrace!)
            {
                output.WriteLine($"{ships}: {c.Type} {r.Success} {r.Category} {r.Code}");
            }

            return [.. ai.Recorded().IssueTrace!.Where(t => t.Result.Success).Select(t => t.Command)];
        }

        List<Command> strong = Orders(30);
        Assert.Contains(strong, c => c.Type == CommandType.Bombard);
        Assert.DoesNotContain(strong, c => c.Type == CommandType.Assault);
        List<Command> weak = Orders(1);
        Assert.DoesNotContain(weak, c => c.Type is CommandType.Bombard or CommandType.Assault);
        Assert.Contains(weak, c => c.Type == CommandType.Move && c.ArgRef == staging);
    }
}
