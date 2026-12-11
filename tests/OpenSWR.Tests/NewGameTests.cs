using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Rule checks on the shipped data.
/// </summary>
public class NewGameTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState New(int galaxySize = 1, Owner side = Owner.Alliance, int difficulty = 1, int seed = 12345) =>
        NewGame.Create(new GameSettings(side, galaxySize, difficulty, 0, seed), Definitions);

    /// <summary>Galaxy size 1, 2 or 3 gives 10, 15 or 20 sectors.</summary>
    [GameTheory]
    [InlineData(1, 10, 100)]
    [InlineData(2, 15, 150)]
    [InlineData(3, 20, 200)]
    public void GalaxySizeSelectsSectors(int size, int sectors, int systems)
    {
        GameState game = New(size);
        Assert.Equal(sectors, game.Sectors.Count);
        Assert.Equal(systems, game.Systems.Count);
        Assert.Equal(game.Systems.Where(s => s.Definition.Common.Family == Families.CoreSystem).OrderBy(s =>
            s.Definition.Common.Index)
            .Concat(game.Systems.Where(s => s.Definition.Common.Family == Families.RimSystem).OrderBy(s =>
            s.Definition.Common.Index)), game.Systems);
    }

    /// <summary>
    /// Coruscant, Yavin and the headquarters get their fixed owners and support; each side gets its core system quota;
    /// other rim systems are neutral.
    /// </summary>
    [GameFact]
    public void SpecialSystemsAndQuotas()
    {
        GameState game = New();
        StarSystem coruscant = game.Known.Coruscant!;
        StarSystem yavin = game.Known.Yavin!;
        StarSystem hq = game.HeadquartersSystem!;
        Assert.Equal((Owner.Empire, 0), (coruscant.Owner, coruscant.Support));
        Assert.Equal((Owner.Alliance, 100), (yavin.Owner, yavin.Support));
        Assert.False(hq.IsCore);
        Assert.NotSame(yavin, hq);
        Assert.Equal((Owner.Alliance, 100), (hq.Owner, hq.Support));
        // Alliance Headquarters from FACLHQTB.
        Assert.Contains(hq.Contents, o => o.Type == Refs.HeadquartersType);

        // Quotas: Alliance A + B, Empire C + D core systems (C includes Coruscant).
        RuleSettings p = game.Rules;
        int n = game.Systems.Count(s => s.IsCore);
        Assert.Equal(GameMath.Pct(n, p.For(Owner.Alliance).SetupLoyalShare)
            + GameMath.Pct(n, p.For(Owner.Alliance).SetupDisloyalShare),
            game.Systems.Count(s => s.IsCore && s.Owner == Owner.Alliance));
        Assert.Equal(GameMath.Pct(n, p.For(Owner.Empire).SetupLoyalShare)
            + GameMath.Pct(n, p.For(Owner.Empire).SetupDisloyalShare),
            game.Systems.Count(s => s.IsCore && s.Owner == Owner.Empire));
        Assert.All(game.Systems.Where(s => !s.IsCore && s != yavin && s != hq), s =>
            Assert.Equal(Owner.Neutral, s.Owner));
    }

    /// <summary>System energy, raw materials, support and starting garrisons stay within the setup ranges.</summary>
    [GameFact]
    public void SystemValuesWithinSpecRanges()
    {
        GameState game = New(3, seed: 777);
        foreach (StarSystem s in game.Systems)
        {
            Assert.InRange(s.Energy, 0, 15);
            Assert.InRange(s.RawMaterials, 0, s.Energy);
            if (!s.Populated)
            {
                continue;
            }

            if (s.IsCore && s.Owner == Owner.Neutral)
            {
                Assert.InRange(s.Support, 41, 59);
            }

            if (s.IsCore && s.Owner == Owner.Alliance && !s.Disloyal)
            {
                Assert.InRange(s.Support, 60, 90);
            }

            if (s.IsCore && s.Owner == Owner.Empire && !s.Disloyal && s.Type != Refs.Coruscant)
            {
                Assert.InRange(s.Support, 10, 40);
            }

            if (!s.IsCore && s.Owner == Owner.Neutral)
            {
                Assert.Equal(50, s.Support);
            }
        }
        // Garrisons: disloyal systems with owner share < 60 hold ceil((60 - share) / 10) army regiments.
        foreach (StarSystem s in game.Systems.Where(s => s.Disloyal))
        {
            uint army = s.Owner == Owner.Alliance ? Refs.AllianceArmy : Refs.EmpireArmy;
            int share = s.SupportFor(s.Owner);
            Assert.True(s.Contents.Count(o => o.Type == army) >= (share < 60 ? GameMath.CeilDiv(60 - share, 10) : 0));
        }
    }

    /// <summary>
    /// Characters start at their fixed places with rolled Force ranks and skills; each side gets its random minors.
    /// </summary>
    [GameFact]
    public void CharactersPlacedAndRolled()
    {
        GameState game = New(2);
        Character C(uint sdRef) => game.Characters.Single(c => c.Type == sdRef);
        Assert.Same(game.Known.Coruscant!, C(Refs.Palpatine).Container);
        Assert.Same(game.HeadquartersSystem, C(Refs.Mothma).Container);
        Assert.Same(game.Known.Yavin!, C(Refs.Luke).Container);
        Character luke = C(Refs.Luke);
        Assert.True(luke.KnownJedi);
        // JediLevel 50 + roll(0), potential 100 %.
        Assert.Equal(50, luke.ForceRank);
        // Leia: not a known Jedi.
        Assert.Equal(0, C(Refs.Leia).ForceRank);

        // Galaxy size 2: 2 random minors per side on top of the fixed ones
        // Chewbacca, Dodonna, Wedge / Jerjerrod, Ozzel, Piett, Veers, Needa.
        int fixedAlliance = 3;
        int fixedEmpire = 5;
        Assert.Equal(fixedAlliance + 2,
            game.Characters.Count(c => c.Placed && c.Owner == Owner.Alliance
            && Family.Of(c.Type) == Families.MinorCharacter));
        Assert.Equal(fixedEmpire + 2,
            game.Characters.Count(c => c.Placed && c.Owner == Owner.Empire
            && Family.Of(c.Type) == Families.MinorCharacter));
        foreach (Character c in game.Characters.Where(c => c.Placed))
        {
            Skills d = c.Definition.Skills;
            Assert.InRange(c.Skills[0], (int)d.Diplomacy.Base, (int)(d.Diplomacy.Base + d.Diplomacy.Variance + 1));
        }
    }

    /// <summary>
    /// The starting budget buys fleets with capital ships for both sides; each system gets four placeholder fleets.
    /// </summary>
    [GameFact]
    public void BudgetBuysStartingUnits()
    {
        GameState game = New(3, seed: 4242);
        Assert.NotEmpty(game.FleetsOf(Owner.Alliance));
        Assert.NotEmpty(game.FleetsOf(Owner.Empire));
        Assert.All(game.Fleets.Where(f => f.Real), f => Assert.Contains(f.Contents, o => Family.IsCapitalShip(o.Type)));
        // Four placeholder fleets per system.
        Assert.Equal(4 * game.Systems.Count, game.Fleets.Count(f => !f.Real));
    }

    /// <summary>The same seed gives the same galaxy; another seed gives another.</summary>
    [GameFact]
    public void SameSeedSameGame()
    {
        static string Fingerprint(GameState g) => string.Join(";", g.Systems.Select(s =>
            $"{s.Type}:{s.Owner}:{s.Support}:{s.Energy}:{s.RawMaterials}:{string.Join(",", s.Contents.Select(o => o.Type.ToString()))}")) + $"|{g.Random.Draws}";
        Assert.Equal(Fingerprint(New(seed: 99)), Fingerprint(New(seed: 99)));
        Assert.NotEqual(Fingerprint(New(seed: 99)), Fingerprint(New(seed: 100)));
    }
}
