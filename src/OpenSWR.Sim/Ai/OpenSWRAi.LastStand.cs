using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// LastStandHold (Empire side): late in the game, with the views showing the enemy down to its last systems and Luke seen in the
/// target system with Force still below the Force encounter minimum, the final landing waits in orbit for a while so Vader can abduct
/// him there (a system taken by troops only sends its characters away). The blockade stays; the wait is short.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>LastStandHold: the most enemy systems the views may show, and the longest wait of a landing in days.</summary>
    public const int LastStandSystems = 2, LastStandDays = 120;

    /// <summary>LastStandHold: the day a landing first waited, per target system (not saved: a loaded game starts the wait again).</summary>
    readonly SortedDictionary<uint, int> _standWait = [];

    bool LastStandHold(GameState game, StarSystem target)
    {
        if (!On(V7.LastStandHold) || !LateGame(game)) return false;
        if (game.Systems.Count(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy) > LastStandSystems) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is not { } luke || Knowledge.See(game, luke, Side) is not { Captured: false, Destroyed: false, Location: StarSystem at } || at != target) return false;
        if (!ScreenViews.Sees(luke, Side) || luke.Force >= game.Rules.ForceEncounterMinForce) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader || vader.Owner != Side || vader.Captured || !vader.Existing) return false;
        if (!_standWait.TryGetValue(target.Ref, out int since)) _standWait[target.Ref] = since = game.Day;
        return game.Day - since < LastStandDays;
    }
}
