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
}
