using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's assault corps: an Alliance-only experimental step.</summary>
public class OpenSWRAiAssaultCorpsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>A new game whose Alliance view shows Coruscant and its Empire troops.</summary>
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
        Features = stepOn ? [OpenSWRController.V7.AssaultCorps] : [],
    };

    /// <summary>
    /// A fleet with one assault troop and two garrison troops aboard: with the step only the assault troop counts toward
    /// the landing at a target the view shows defended; at a bare target, and without the step, all three count.
    /// </summary>
    [GameFact]
    public void OnlyAssaultTroopsCountAtADefendedTarget()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        OpenSWRController on = Ai(Owner.Alliance, true), off = Ai(Owner.Alliance, false);
        SdRecord assault = on.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, int.MaxValue)!;
        SdRecord garrison = on.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Garrison, int.MaxValue)!;
        Assert.Equal(UnitRole.Assault, on.Doctrine.RolesOf(game, assault.Common.Ref)!.Main);
        Assert.NotEqual(UnitRole.Assault, on.Doctrine.RolesOf(game, garrison.Common.Ref)!.Main);
        output.WriteLine($"assault {assault.Common.Ref}, garrison {garrison.Common.Ref}");

        StarSystem home = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).First();
        uint ship = game.Definitions.CapitalShips.Where(r => r.TroopCapacity >= 3).OrderBy(r => r.Common.Ref).First()
            .Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, home, completed: true);
        GameObject carrier = Objects.Create(game, ship, Owner.Alliance, fleet, completed: true);
        Objects.Create(game, assault.Common.Ref, Owner.Alliance, carrier, completed: true);
        Objects.Create(game, garrison.Common.Ref, Owner.Alliance, carrier, completed: true);
        Objects.Create(game, garrison.Common.Ref, Owner.Alliance, carrier, completed: true);
        game.Clock.Flush(game);

        var known = new OpenSWRController.Known(game, Owner.Alliance);
        StarSystem bare = game.Systems.Where(s => s.Owner != Owner.Alliance && on.Queries.EnemyTroops(known, s) == 0)
            .OrderBy(s => s.Key).First();
        Assert.True(on.Queries.EnemyTroops(known, coruscant) > 0);
        Assert.Equal(3, on.Queries.TroopsAboard([fleet]));
        Assert.Equal(1, on.Queries.LandingTroops(game, known, coruscant, [fleet]));
        Assert.Equal(3, on.Queries.LandingTroops(game, known, bare, [fleet]));
        Assert.Equal(3, off.Queries.LandingTroops(game, known, coruscant, [fleet]));
    }

    /// <summary>
    /// The training: with the step and a current target the view shows defended, the assault troop shortfall has no
    /// head-count limit (the free maintenance limits the order); 0 while a garrison at risk is short; for the Empire the
    /// step changes nothing.
    /// </summary>
    [GameFact]
    public void AssaultTroopsTrainWithoutHeadCountLimit()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        var known = new OpenSWRController.Known(game, Owner.Alliance);
        OpenSWRController Need(OpenSWRController ai)
        {
            ai.Need = new OpenSWRController.TroopNeeds(3, [], new() { [coruscant] = 3 });
            return ai;
        }

        Assert.Equal(int.MaxValue, Need(Ai(Owner.Alliance, true)).Doctrine.AssaultShortfall(game, known, 0));
        Assert.Equal(0, Need(Ai(Owner.Alliance, true)).Doctrine.AssaultShortfall(game, known, 1));
        Assert.True(Need(Ai(Owner.Alliance, false)).Doctrine.AssaultShortfall(game, known, 0) < int.MaxValue);
        var empireView = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Equal(
            Need(Ai(Owner.Empire, false)).Doctrine.AssaultShortfall(game, empireView, 0),
            Need(Ai(Owner.Empire, true)).Doctrine.AssaultShortfall(game, empireView, 0));
    }
}
