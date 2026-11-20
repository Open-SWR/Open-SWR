using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>CapitalDefence: Coruscant keeps a garrison floor and gets its shields first. The flag acts for the Empire side only.</summary>
public class OpenSWRAiCapitalDefenceTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    const OpenSWRController.V7 CapitalDefence = OpenSWRController.V7.CapitalDefence;

    /// <summary>A new game with Coruscant owned by <paramref name="side"/>; returns the game, the side's AI and Coruscant.</summary>
    static (GameState Game, OpenSWRController Ai, StarSystem Coruscant) Start(Owner side, bool flag)
    {
        var enemy = side == Owner.Empire ? Owner.Alliance : Owner.Empire;
        var game = NewGame.Create(new GameSettings(enemy, 2, 0, 0, 532947196, Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Features = flag ? OpenSWRController.DefaultFeatures.Add(CapitalDefence) : OpenSWRController.DefaultFeatures };
        var coruscant = game.Known.Coruscant!;
        coruscant.Owner = side;
        return (game, ai, coruscant);
    }

    [GameFact]
    public void CoruscantKeepsTheGarrisonFloorOnlyWithTheFlag()
    {
        var (game, ai, coruscant) = Start(Owner.Empire, flag: true);
        Assert.True(ai.Defence(game, new OpenSWRController.Known(game, Owner.Empire)).Targets[coruscant] >= OpenSWRController.CapitalGarrison);

        (game, ai, coruscant) = Start(Owner.Empire, flag: false);
        Assert.True(ai.Defence(game, new OpenSWRController.Known(game, Owner.Empire)).Targets.GetValueOrDefault(coruscant) < OpenSWRController.CapitalGarrison);
    }

    [GameFact]
    public void CoruscantShieldComesFirstOnlyWithTheFlag()
    {
        var (game, ai, coruscant) = Start(Owner.Empire, flag: true);
        foreach (var shield in coruscant.Contents.Where(x => Family.Of(x.Type) == Families.PlanetaryShield).ToList()) Objects.Destroy(game, shield, DestroyedReason.Other);
        var first = ai.DoctrineDefenceSites(game, new OpenSWRController.Known(game, Owner.Empire))[0];
        Assert.Equal(coruscant, first.Site);
        Assert.Equal(Families.PlanetaryShield, first.Product!.Common.Family);
    }

    [GameFact]
    public void CoruscantKeepsEnergySlotsForItsMissingShields()
    {
        var (game, ai, coruscant) = Start(Owner.Empire, flag: true);
        foreach (var shield in coruscant.Contents.Where(x => Family.Of(x.Type) == Families.PlanetaryShield).ToList()) Objects.Destroy(game, shield, DestroyedReason.Other);
        Assert.Equal(game.Rules.BombardShieldCount + 1, ai.CapitalShieldSlots(game, coruscant));
        Assert.Equal(0, ai.CapitalShieldSlots(game, game.Systems.First(s => s.Owner == Owner.Empire && s != coruscant)));

        (game, ai, coruscant) = Start(Owner.Empire, flag: false);
        Assert.Equal(0, ai.CapitalShieldSlots(game, coruscant));
    }

    [GameFact]
    public void TheFlagDoesNothingForTheAlliance()
    {
        var (game, ai, coruscant) = Start(Owner.Alliance, flag: true);
        Assert.Equal(0, ai.CapitalShieldSlots(game, coruscant));
        var k = new OpenSWRController.Known(game, Owner.Alliance);
        Assert.True(ai.Defence(game, k).Targets.GetValueOrDefault(coruscant) < OpenSWRController.CapitalGarrison);
        Assert.DoesNotContain(ai.DoctrineDefenceSites(game, k), x => x.Site == coruscant && x.Product!.Common.Family == Families.PlanetaryShield);
    }
}
