using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Strategic repair: the repair period and the repair step of ships and fighter squadrons.</summary>
public class RepairTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);

    static int Field(uint type, SdField field) => Definitions.Resolve(type)!.Get(field);

    static uint ShipType() => Definitions.CapitalShips.First(r => r.Empire != 0
        && Field(r.Common.Ref, SdField.Hull) >= 20 && Field(r.Common.Ref, SdField.DamageControl) is > 0 and < 100)
        .Common.Ref;

    /// <summary>Puts the generator in a state whose next draws satisfy <paramref name="wanted"/>.</summary>
    static void ForceDraws(GameState game, Func<GameRandom, bool> wanted)
    {
        int state = Enumerable.Range(1, 1000000).First(s => wanted(new GameRandom(s)));
        game.Random.Restore(state, game.Random.Draws);
    }

    /// <summary>
    /// Repair period: a capital ship uses the capital ship repair days, a fighter squadron the fighter repair days;
    /// FastRepair (combat unit fast repair in a system of the unit's owner) switches both to their fast days.
    /// </summary>
    [GameFact]
    public void PeriodFollowsUnitKindAndFastRepair()
    {
        GameState game = Game();
        StarSystem s = game.Systems.First(x => x.Owner == Owner.Empire);
        Fleet fleet = s.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        GameObject ship = fleet.Add(new GameObject(ShipType(), Owner.Empire, game.NextId()));
        GameObject fighter = ship.Add(new GameObject(Definitions.Fighters.First(r => r.Empire != 0).Common.Ref,
            Owner.Empire, game.NextId()));
        Repair.SetCombatUnitFastRepair(game, s, false);

        Repair.SetHullDamage(game, ship, 1);
        Repair.SetSquadSizeDamage(game, fighter, 1);
        TimerSlot shipSlot = game.Timers[(TimerType.Repair, ship.Ref)];
        TimerSlot fighterSlot = game.Timers[(TimerType.Repair, fighter.Ref)];
        Assert.Equal((true, game.Rules.CapitalShipRepairDays), (shipSlot.Active, shipSlot.Base));
        Assert.Equal((true, game.Rules.FighterRepairDays), (fighterSlot.Active, fighterSlot.Base));

        game.Ready = true;
        Repair.SetCombatUnitFastRepair(game, s, true);
        Assert.Equal((true, true), (ship.FastRepair, fighter.FastRepair));
        Assert.Equal(game.Rules.CapitalShipFastRepairDays, shipSlot.Base);
        Assert.Equal(game.Rules.FighterFastRepairDays, fighterSlot.Base);
    }

    /// <summary>
    /// Hull repair: HullDamage falls by Hull div 10 per step, never below 0. Without critical hits there is no draw.
    /// </summary>
    [GameFact]
    public void HullDamageFallsByATenthOfHull()
    {
        GameState game = Game();
        uint type = ShipType();
        int step = Field(type, SdField.Hull) / 10;
        var ship = new GameObject(type, Owner.Empire, game.NextId());
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];

        Repair.SetHullDamage(game, ship, (2 * step) + 3);
        Repair.Step(game, ship);
        Assert.Equal(step + 3, ship.HullDamage);
        Repair.Step(game, ship);
        Assert.Equal(3, ship.HullDamage);
        Repair.Step(game, ship);
        Assert.Equal(0, ship.HullDamage);
        Assert.False(ship.Damaged);
        Assert.DoesNotContain(draws, d => d.Site is DrawSite.RepairCheck or DrawSite.RepairPick);
    }

    /// <summary>
    /// Critical repair: with n critical hits, chance(DamageControl) then k = roll(n - 1); the counters are walked in
    /// the order Shield, Weapon, Tractor, Speed, primary, backup hyperdrive, and the first counter c with k &lt; c
    /// loses one, else k -= c. A failed chance repairs nothing and draws no pick.
    /// </summary>
    [GameFact]
    public void CriticalPickWalksTheCountersInOrder()
    {
        GameState game = Game();
        uint type = ShipType();
        int control = Field(type, SdField.DamageControl);
        var start = new CriticalHitCounts(2, 0, 1, 1, 0, 0);
        CriticalHitCounts[] expected =
        [
            start with { ShieldRecharge = 1 },
            start with { ShieldRecharge = 1 },
            start with { TractorBeam = 0 },
            start with { Speed = 0 },
        ];
        for (int k = 0; k < expected.Length; k++)
        {
            var ship = new GameObject(type, Owner.Empire, game.NextId()) { CriticalHits = start };
            int pick = k;
            ForceDraws(game, r => r.Percent() < control && r.Roll(3) == pick);
            List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
            Repair.Step(game, ship);
            Assert.Equal(expected[k], ship.CriticalHits);
            Assert.Equal((DrawSite.RepairPick, 4), (draws[1].Site, draws[1].N));
        }

        var failed = new GameObject(type, Owner.Empire, game.NextId()) { CriticalHits = start };
        ForceDraws(game, r => r.Percent() >= control);
        List<(string Site, int N, int Result)> failDraws = game.Random.Trace = [];
        Repair.Step(game, failed);
        Assert.Equal(start, failed.CriticalHits);
        Assert.Equal([DrawSite.RepairCheck], failDraws.Select(d => d.Site));
    }

    /// <summary>A fighter squadron repairs one squad member per step, with no draw.</summary>
    [GameFact]
    public void FighterRepairsOneSquadMemberPerStep()
    {
        GameState game = Game();
        var fighter = new GameObject(Definitions.Fighters.First(r => r.Empire != 0).Common.Ref, Owner.Empire,
            game.NextId());
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        Repair.SetSquadSizeDamage(game, fighter, 2);
        Repair.Step(game, fighter);
        Assert.Equal(1, fighter.SquadSizeDamage);
        Repair.Step(game, fighter);
        Repair.Step(game, fighter);
        Assert.Equal(0, fighter.SquadSizeDamage);
        Assert.False(fighter.Damaged);
        Assert.DoesNotContain(draws, d => d.Site is DrawSite.RepairCheck or DrawSite.RepairPick);
    }
}
