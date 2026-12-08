using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Sector waves after a system's owner change.</summary>
public class SectorWaveTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// An Empire bombardment of an Alliance system held by troops only (troops lost, support up 20, then the bombard
    /// waves) in a sector of mostly Alliance systems near the control share. In the original the waves then make two
    /// systems flip each other through neutral forever (59 to 60 and 40 to 41) and the day never ends. A system
    /// starts sector waves on a capped number of owner changes per tick, so the cascade ends.
    /// </summary>
    [GameFact]
    public void BombardCascadeEnds()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);
        List<StarSystem> sector = game.Systems.Where(s => s.Usable && Family.Of(s.Type) >= Families.CoreSystem
            && Family.Of(s.Type) < Families.RimSystem).GroupBy(s => s.Sector)
            .Select(g => g.OrderBy(s => s.Key).ToList()).First(g => g.Count == 10 && g.All(s => s.Populated));
        foreach (GameObject t in sector.SelectMany(s => s.Contents.Where(x => Family.IsTroop(x.Type))).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        game.Clock.Flush(game);
        int[] shares = [59, 64, 66, 20, 63, 63, 83, 27, 65, 61];
        for (int i = 0; i < sector.Count; i++)
        {
            StarSystem s = sector[i];
            s.Support = shares[i];
            s.NeverBeenControlled = false;
            s.Control = Systems.Control(game, s);
            s.Owner = s.Control.Owner;
        }

        // The bombarded system was the Alliance's by its troops, lost in the bombardment.
        StarSystem bombarded = sector[7];
        bombarded.Control = bombarded.Control with { Owner = Owner.Alliance, Military = Owner.Alliance };
        bombarded.Owner = Owner.Alliance;
        // A new tick: both side gates open.
        game.WaveCounts.Clear();
        SideSettings empire = game.Rules.For(Owner.Empire);
        Systems.ChangeSupport(game, bombarded, Owner.Empire, game.Rules.CivilianBombardSupportDelta);
        Systems.Wave(game, bombarded, Owner.Empire, Owner.Empire, empire.CoreBombardLimit, empire.CoreBombardDelta,
            Families.CoreSystem, Families.RimSystem);

        var flush = Task.Run(() => game.Clock.Flush(game));
        Assert.True(flush.Wait(TimeSpan.FromSeconds(30)), "the sector wave cascade did not end");
    }

    static int Strength(GameState game, Owner side) => game.Created.Where(o => Family.Of(o.Type)
        is >= Families.Troop and < Families.Headquarters && o.Existing && o.Completed && o.Owner == side)
        .Sum(o => game.Definitions.Resolve(o.Type)!.Get(SdField.CombatValue));

    /// <summary>
    /// A sector system the waves reach (Populated, controlled before, no Death Star nearby); every Populated system of
    /// its sector gets the given support and the control it gives, so a wave of up to 20 flips no owner.
    /// </summary>
    static (StarSystem Battle, StarSystem Probe) WaveScene(GameState game, int support = 50)
    {
        StarSystem probe = game.Systems.First(s => s.Usable && s.Populated && !s.NeverBeenControlled
            && !s.DeathStarNearby);
        foreach (StarSystem s in game.Systems.Where(s => s.Sector == probe.Sector && s.Populated))
        {
            s.Support = support;
            s.Control = Systems.Control(game, s);
            s.Owner = s.Control.Owner;
        }

        return (game.Systems.First(s => s.Sector == probe.Sector && s != probe), probe);
    }

    /// <summary>
    /// Post-battle wave, by the formula: k = the stronger side by galaxy CombatValue, vs / vw from the S battle
    /// parameters scaled by the loss records, v = (2 vw - vs) div G BattleSupportDivisor when k won, D = clamp(v, 0,
    /// S BattleWaveMaxDelta(w)); every reached sector system moves D toward the winner.
    /// </summary>
    [GameFact]
    public void PostBattleWaveMovesSupportTowardTheWinner()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);
        RuleSettings p = game.Rules;
        (int l1, int l2) = (0, 400);
        int p1 = Strength(game, Owner.Alliance);
        int p2 = Strength(game, Owner.Empire);
        Owner k = p1 > p2 ? Owner.Alliance : Owner.Empire;
        Owner ok = k == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        int big = Math.Max(p1, p2);
        int diff = big - Math.Min(p1, p2);
        int vs = (k == Owner.Alliance ? l1 : l2) * (p.For(k).BattleWinnerBase + p.For(k).BattleWinnerScale * diff / big)
            / 100;
        int vw = (ok == Owner.Alliance ? l1 : l2) * (p.For(ok).BattleLoserScale + p.For(ok).BattleLoserBase
            - p.For(ok).BattleLoserScale * diff / big) / 100;
        Owner w = Owner.Alliance;
        int v = (k == w ? 2 * vw - vs : 2 * vs - vw) / p.BattleSupportDivisor;
        if (v < 0)
        {
            (v, w) = (-v, w == Owner.Alliance ? Owner.Empire : Owner.Alliance);
        }

        int d = Math.Clamp(v, 0, p.For(w).BattleWaveMaxDelta);
        Assert.NotEqual(0, d);
        int start = w == Owner.Alliance ? 75 : 25;
        (StarSystem battle, StarSystem probe) = WaveScene(game, start);

        Combat.PostBattleWave(game, battle, Owner.Alliance, l1, l2);
        game.Clock.Flush(game);

        Assert.Equal(start + (w == Owner.Alliance ? d : -d), probe.Support);
    }

    /// <summary>
    /// Blockade-end wave: the stored blockading side (here the Empire, at an Alliance system) becomes its opponent;
    /// P_s = the side's assault + bombardment records, plus side 3's for the side that is not the stored one; then the
    /// post-battle wave with those sums. Compared with the post-battle wave run on an identical game.
    /// </summary>
    [GameFact]
    public void BlockadeEndWaveUsesTheBlockadeLossRecords()
    {
        GameState Fresh() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);
        GameState game = Fresh();
        GameState reference = Fresh();
        (StarSystem battle, StarSystem probe) = WaveScene(game);
        (StarSystem refBattle, StarSystem refProbe) = WaveScene(reference);
        (battle.Owner, battle.Blockader) = (Owner.Alliance, Owner.Empire);
        (battle.AssaultLoss[0], battle.AssaultLoss[1], battle.AssaultLoss[2]) = (100, 20, 30);
        (battle.BombardLoss[0], battle.BombardLoss[1], battle.BombardLoss[2]) = (50, 10, 40);

        Combat.BlockadeEndWave(game, battle);
        game.Clock.Flush(game);
        Combat.PostBattleWave(reference, refBattle, Owner.Alliance, 100 + 50 + 30 + 40, 20 + 10);
        reference.Clock.Flush(reference);

        Assert.NotEqual(50, refProbe.Support);
        Assert.Equal(refProbe.Support, probe.Support);
    }
}
