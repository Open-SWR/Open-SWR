using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's assault troops: an Alliance-only experimental step.</summary>
public class OpenSWRAiAssaultTroopsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A new game after its first tick, and a controller for <paramref name="side"/> with or without the step, whose
    /// attack groups need three troops for one target.
    /// </summary>
    static (GameState Game, OpenSWRController Ai) Setup(Owner side, bool stepOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Features = stepOn ? [OpenSWRController.V7.AssaultTroops] : [],
        };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        StarSystem target = game.Systems.First(s => s.Owner == (side == Owner.Alliance ? Owner.Empire : Owner.Alliance));
        ai.Need = new OpenSWRController.TroopNeeds(3, [], new() { [target] = 3 });
        return (game, ai);
    }

    /// <summary>
    /// With the step the Alliance trains its best assault troop for the attack need, a troop that attacks better than
    /// the cheapest troop the garrisons get; without it no assault troop is wanted. The Empire is unchanged.
    /// </summary>
    [GameFact]
    public void AllianceTrainsAssaultTroops()
    {
        (GameState plain, OpenSWRController without) = Setup(Owner.Alliance, false);
        Assert.Equal(0, without.Doctrine.AssaultShortfall(plain, new OpenSWRController.Known(plain, Owner.Alliance), 0));
        (GameState game, OpenSWRController ai) = Setup(Owner.Alliance, true);
        // The side starts with some assault troops; the need is three beyond them.
        int held = game.Created.Count(o => o.Owner == Owner.Alliance && Family.IsTroop(o.Type)
            && ai.Doctrine.RolesOf(game, o.Type)?.Main == UnitRole.Assault);
        ai.Need = ai.Need with { Attack = new() { [ai.Need.Attack.Keys.Single()] = held + 3 } };
        Assert.Equal(3, ai.Doctrine.AssaultShortfall(game, new OpenSWRController.Known(game, Owner.Alliance), 0));
        Assert.Equal(0, ai.Doctrine.AssaultShortfall(game, new OpenSWRController.Known(game, Owner.Alliance), 1));

        SdRecord assault = ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, int.MaxValue)!;
        // The trained troop counts against the need, so the training stops once the need is met.
        Assert.Equal(UnitRole.Assault, ai.Doctrine.RolesOf(game, assault.Common.Ref)!.Main);
        SdRecord cheapest = Research.Buildable(game, Owner.Alliance, Families.TrainingFacility)
            .Where(r => Family.Of(r.Common.Ref) == Families.Troop)
            .OrderBy(r => game.MaintenanceCost(r.Common.Ref))
            .ThenBy(r => r.Common.Ref)
            .First();
        output.WriteLine($"assault {assault.Common.Ref} attack {assault.GetOrZero(SdField.TroopAttackStrength)}, "
            + $"cheapest {cheapest.Common.Ref} attack {cheapest.GetOrZero(SdField.TroopAttackStrength)}");
        Assert.True(assault.GetOrZero(SdField.TroopAttackStrength) > cheapest.GetOrZero(SdField.TroopAttackStrength));

        int Empire(bool stepOn)
        {
            (GameState g, OpenSWRController e) = Setup(Owner.Empire, stepOn);
            return e.Doctrine.AssaultShortfall(g, new OpenSWRController.Known(g, Owner.Empire), 0);
        }

        Assert.Equal(Empire(false), Empire(true));
    }
}
