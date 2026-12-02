using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's sitting keep: an Alliance-only experimental step.</summary>
public class OpenSWRAiSittingKeepTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The troops beyond <paramref name="keep"/> at an own system of the side that holds exactly
    /// <paramref name="sitting"/> Usable troops and <paramref name="arriving"/> troops still on their way (the system's
    /// starting troops are claimed, so they do not count).
    /// </summary>
    static int Extra(Owner side, bool stepOn, int sitting, int arriving, int keep, bool ownSupport = true)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        StarSystem system = game.Systems.Where(s => s.Owner == side && !s.Destroyed).OrderBy(s => s.Key).First();
        Owner enemy = side == Owner.Empire ? Owner.Alliance : Owner.Empire;
        system.Control = system.Control with { Support = ownSupport ? side : enemy };
        var used = new Claims();
        foreach (GameObject old in system.Contents.Where(x => AiQueries.OwnTroop(x, side)))
        {
            used.Claim(old);
        }

        uint troop = game.Created.First(o => o.Owner == side && Family.IsTroop(o.Type)).Type;
        for (int i = 0; i < sitting + arriving; i++)
        {
            Objects.Create(game, troop, side, system, completed: true).Enroute = i >= sitting;
        }

        bool Counted(GameObject x) => AiQueries.OwnTroop(x, side) && !used.Contains(x);
        Assert.Equal(sitting + arriving, system.Contents.Count(Counted));
        Assert.Equal(sitting, system.Contents.Count(x => Counted(x) && x.Usable && !x.Enroute));
        var ai = new OpenSWRController(side) { Features = stepOn ? [OpenSWRController.V7.SittingKeep] : [] };
        return ai.Queries.Extra(system, used, keep);
    }

    /// <summary>
    /// Five troops sitting, five arriving, five to keep: under the sitting keep none is spare for the Alliance, since
    /// the sitting troops only just cover the keep; without it the five arriving troops free five. A system whose
    /// support control is not the Alliance's keeps one troop under the step.
    /// </summary>
    [GameFact]
    public void ArrivingTroopsFreeNoSittingTroop()
    {
        Assert.Equal(0, Extra(Owner.Alliance, stepOn: true, sitting: 5, arriving: 5, keep: 5));
        Assert.Equal(5, Extra(Owner.Alliance, stepOn: false, sitting: 5, arriving: 5, keep: 5));
        Assert.Equal(2, Extra(Owner.Alliance, stepOn: true, sitting: 7, arriving: 5, keep: 5));
        Assert.Equal(0, Extra(Owner.Alliance, stepOn: true, sitting: 1, arriving: 0, keep: 0, ownSupport: false));
        Assert.Equal(1, Extra(Owner.Alliance, stepOn: false, sitting: 1, arriving: 0, keep: 0, ownSupport: false));
    }

    /// <summary>The Empire side plays its own rule with or without the step, which never acts for it.</summary>
    [GameFact]
    public void EmpireUnchanged()
    {
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.SittingKeep] }
            .On(OpenSWRController.V7.SittingKeep));
        Assert.Equal(0, Extra(Owner.Empire, stepOn: true, sitting: 5, arriving: 5, keep: 5));
        Assert.Equal(0, Extra(Owner.Empire, stepOn: false, sitting: 5, arriving: 5, keep: 5));
    }
}
