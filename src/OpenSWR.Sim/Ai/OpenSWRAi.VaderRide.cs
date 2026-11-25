using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// VaderRide (Empire side): Vader rides without a mission aboard a capital ship of a swarm group's fleet. When that fleet's landing
/// takes an enemy system, the enemy characters sitting there leave on autorouting missions, whose encounters at the origin pair a
/// detected Force user with the Force users aboard ships in orbit: a Luke below the final battle's win Force is mostly captured by
/// Vader and taken to the Emperor, where the final battle keeps him. No view of Luke is needed.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>VaderRide: the longest trip Vader makes to a swarm fleet.</summary>
    public const int MaxRideDays = 30;

    /// <summary>
    /// The ride of one decision: Vader aboard a usable capital ship of a swarm group's fleet stays there (used for the decision, the fleet
    /// moves on with him); else a free Vader moves onto the nearest such fleet waiting in an own system. No ride while the view shows Luke
    /// with Force from <see cref="MaxPicketLukeForce"/> on (a strong Luke wins the duel and the final battle).
    /// IdleRide (<paramref name="idle"/>): run after the missions, so the ride only takes a Vader no mission wanted; a riding Vader
    /// stays free for the next decision's missions. LukeRide: only aboard the fleet of the group whose target is the system the view
    /// last placed Luke directly in, at any age, so Vader leaves his missions only for that landing.
    /// </summary>
    void VaderRide(GameState game, HashSet<GameObject> used, bool idle)
    {
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { Owner: var owner } vader || owner != Side || vader.Captured || !vader.Existing) return;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is { } luke && ScreenViews.Sees(luke, Side) && luke.Force >= MaxPicketLukeForce && !LastLeg(game)) return;
        // LukeRide: only the group whose target is the system the view last placed Luke directly in, at any age
        StarSystem? lukeAt = null;
        if (On(V7.LukeRide) && !On(V7.VaderRide))
        {
            if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is not { } l || Knowledge.See(game, l, Side) is not { Captured: false, Destroyed: false, Location: StarSystem seenAt }
                || Knowledge.ViewParent(game, l, Side) != seenAt) return;
            lukeAt = seenAt;
        }
        bool Swarm(Fleet f) => _groups.Any(g => g.Fleet == f.Ref && g.Target is not null && (lukeAt is null || g.Target == lukeAt));
        if (vader.Container is GameObject ship && Family.IsCapitalShip(ship.Type) && ship.Usable && ship.Container is Fleet riding && riding.Owner == Side && Swarm(riding))
        {
            if (!idle) used.Add(vader);
            return;
        }
        if (!Free(vader, used) || Missions.Location(vader) is not StarSystem from) return;
        var fleet = Fleets(game).Where(f => Swarm(f) && f.Usable && !f.Enroute && f.Container is StarSystem at && at.Owner == Side && !used.Contains(f)
                && f.Contents.Any(s => Family.IsCapitalShip(s.Type) && s.Usable) && Orders.TravelDays(game, from, at, Orders.Speed(game, vader)) <= MaxRideDays)
            .OrderBy(f => Orders.TravelDays(game, from, (StarSystem)f.Container!, Orders.Speed(game, vader))).ThenBy(f => f.Key).FirstOrDefault();
        if (fleet is null) return;
        var target = fleet.Contents.Where(s => Family.IsCapitalShip(s.Type) && s.Usable).OrderBy(s => s.Key).First();
        if (Issue(game, Move(Side, vader, target), used)) used.Add(fleet); // the fleet waits for him this decision
    }
}
