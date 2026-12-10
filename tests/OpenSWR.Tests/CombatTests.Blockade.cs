using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Blockade support timer, popular side and the troops' WithdrawPercent under a blockade.</summary>
public partial class CombatTests
{
    /// <summary>
    /// Popular side: Alliance when share(1) &gt; share(2), Empire when share(2) &gt; share(1), neutral on a tie.
    /// </summary>
    [GameFact]
    public void PopularSideComparesTheShares()
    {
        StarSystem s = Galaxy(1).Systems[0];
        Owner Popular(int support)
        {
            s.Support = support;
            return Combat.PopularSide(s);
        }

        Assert.Equal(Owner.Alliance, Popular(51));
        Assert.Equal(Owner.Empire, Popular(49));
        Assert.Equal(Owner.Neutral, Popular(50));
    }

    /// <summary>
    /// Timer BlockadeSupport: with Blockade, the blockading side b (owner of the first Usable fleet) gets the support
    /// change G BlockadePopularDelta when it is the popular side, else G BlockadeUnpopularDelta. Without Blockade
    /// nothing changes.
    /// </summary>
    [GameFact]
    public void BlockadeSupportFavoursAPopularBlockader()
    {
        (GameState game, List<StarSystem> systems) = Galaxy(1);
        StarSystem s = systems[0];
        (s.Populated, s.DeathStarNearby) = (true, false);
        s.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));

        s.Support = 40;
        Combat.BlockadeSupport(game, s);
        Assert.Equal(40, s.Support);

        s.Blockade = true;
        Combat.BlockadeSupport(game, s);
        Assert.Equal(40 - game.Rules.BlockadePopularDelta, s.Support);

        s.Support = 60;
        Combat.BlockadeSupport(game, s);
        Assert.Equal(60 - game.Rules.BlockadeUnpopularDelta, s.Support);
    }

    /// <summary>
    /// WithdrawPercent: 100 without Blockade or with a Usable ion cannon; otherwise max(0, 100 - G
    /// BlockadeShipPenalty * S - G BlockadeFighterPenalty * F), S = Usable capital ships in Usable fleets, F = Usable
    /// fighters aboard them plus those directly in the system. The value is copied to the Usable troops in the system.
    /// </summary>
    [GameFact]
    public void WithdrawPercentFallsWithBlockadingShipsAndFighters()
    {
        (GameState game, List<StarSystem> systems) = Galaxy(1);
        StarSystem s = systems[0];
        uint shipType = Ship(r => r.Empire != 0).Common.Ref;
        uint fighterType = Definitions.Fighters.First(r => r.Empire != 0).Common.Ref;
        GameObject troop = s.Add(new GameObject(Refs.AllianceArmy, Owner.Alliance, game.NextId()));
        Fleet fleet = s.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        GameObject ship = fleet.Add(new GameObject(shipType, Owner.Empire, game.NextId()));
        fleet.Add(new GameObject(shipType, Owner.Empire, game.NextId()));
        fleet.Add(new GameObject(shipType, Owner.Empire, game.NextId()) { Usable = false });
        ship.Add(new GameObject(fighterType, Owner.Empire, game.NextId()));
        s.Add(new GameObject(fighterType, Owner.Empire, game.NextId()));
        int expected = 100 - (2 * game.Rules.BlockadeShipPenalty) - (2 * game.Rules.BlockadeFighterPenalty);
        Assert.InRange(expected, 1, 99);

        Combat.UpdateWithdrawPercent(game, s);
        Assert.Equal(100, s.WithdrawPercent);

        s.Blockade = true;
        Combat.UpdateWithdrawPercent(game, s);
        Assert.Equal((expected, expected), (s.WithdrawPercent, troop.WithdrawPercent));

        for (int i = 0; i < 100 / game.Rules.BlockadeShipPenalty; i++)
        {
            fleet.Add(new GameObject(shipType, Owner.Empire, game.NextId()));
        }

        Combat.UpdateWithdrawPercent(game, s);
        Assert.Equal(0, s.WithdrawPercent);

        uint ionCannon = Definitions.DefenseFacilities.First(r => Family.Of(r.Common.Ref) == Families.IonCannon)
            .Common.Ref;
        s.Add(new GameObject(ionCannon, Owner.Alliance, game.NextId()));
        Combat.UpdateWithdrawPercent(game, s);
        Assert.Equal((100, 100), (s.WithdrawPercent, troop.WithdrawPercent));
    }
}
