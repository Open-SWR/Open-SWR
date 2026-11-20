using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// VaderPicket (Empire side): Vader waits without a mission aboard a capital ship of an own fleet in orbit of the system the view
/// last placed Luke in. A mission leaving a system meets its encounters at its origin, where the Force users aboard enemy ships in
/// orbit detect a Force user among its members; a detected Luke is paired with Vader in a duel he mostly loses, and the loser is
/// captured by the winner. Vader only waits as a member of no mission, so he is never the one who can be captured.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>VaderPicket: the longest trip Vader makes to a picket ship.</summary>
    public const int MaxPicketDays = 30;

    /// <summary>VaderPicket: Luke's seen Force from which no picket is set (a strong Luke wins the duel and the final battle).</summary>
    public const int MaxPicketLukeForce = 90;

    /// <summary>
    /// The picket of one decision: the system the view places Luke directly in (free, seen at most HuntAgeDays ago, seen Force below
    /// <see cref="MaxPicketLukeForce"/>) with an own fleet in orbit that has a usable capital ship; Vader stays aboard such a ship
    /// (he and the fleet are used for the decision), or a free Vader at most <see cref="MaxPicketDays"/> away moves onto one.
    /// </summary>
    void VaderPicket(GameState game, HashSet<GameObject> used)
    {
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { Owner: var owner } vader || owner != Side || vader.Captured || !vader.Existing) return;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is not { } luke) return;
        var seen = Knowledge.See(game, luke, Side);
        if (seen.Captured || seen.Destroyed || seen.Location is not StarSystem at || Knowledge.ViewParent(game, luke, Side) != at
            || game.Day - Knowledge.UpdatedDay(game, luke, Side) > HuntAgeDays) return;
        if (ScreenViews.Sees(luke, Side) && luke.Force >= MaxPicketLukeForce) return;
        var fleet = at.Contents.OfType<Fleet>().Where(x => x.Owner == Side && x.Usable && !x.Enroute).OrderBy(x => x.Key)
            .FirstOrDefault(x => x.Contents.Any(s => Family.IsCapitalShip(s.Type) && s.Usable));
        if (fleet is null) return;
        if (vader.Container is GameObject ship && ship.Container == fleet && Family.IsCapitalShip(ship.Type) && ship.Usable)
        {
            used.Add(vader);
            used.Add(fleet);
            return;
        }
        if (!Free(vader, used) || Missions.Location(vader) is not StarSystem from || Orders.TravelDays(game, from, at, Orders.Speed(game, vader)) > MaxPicketDays) return;
        var target = fleet.Contents.Where(s => Family.IsCapitalShip(s.Type) && s.Usable).OrderBy(s => s.Key).First();
        if (Issue(game, Move(Side, vader, target), used)) used.Add(fleet);
    }
}
