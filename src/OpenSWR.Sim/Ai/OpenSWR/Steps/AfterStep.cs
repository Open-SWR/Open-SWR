using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using V7 = OpenSWR.Sim.Ai.OpenSWRController.V7;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Closes the decision: the leaders' guarded rest (when on), owner changes and arrivals (chat lines), then ends the
/// doctrine's decision caches.
/// </summary>
internal sealed class AfterStep(OpenSWRController ai) : IAiStep
{
    /// <summary>
    /// A leader leaves a guarded system that is out of the enemy's reach only for one with at least this many more
    /// detecting units, so two near-equal systems do not trade the leader back and forth.
    /// </summary>
    internal const int GuardedRestMargin = 2;

    /// <inheritdoc/>
    public string Part => "after";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        if (ai.On(V7.GuardedRest))
        {
            GuardedRest(context);
        }

        ai.Chat.OwnerChanges(context.Game, context.K);
        ai.Chat.Arrivals(context.Game);
        ai.Doctrine.Deciding(false);
    }

    /// <summary>
    /// Detecting units in the orbit of a system: the usable capital ships of the side's usable fleets there and the
    /// usable fighter squadrons aboard them. Each one is a check that can foil an enemy mission at the system.
    /// </summary>
    internal static int DetectingUnits(StarSystem system, Owner side) =>
        system.Contents.OfType<Fleet>()
            .Where(f => f.Owner == side && f.Usable && !f.Enroute)
            .SelectMany(f => f.Contents)
            .Where(ship => Family.IsCapitalShip(ship.Type) && ship.Usable)
            .Sum(ship => 1 + ship.Contents.Count(x => IsFighter(x) && x.Usable));

    /// <summary>A fighter squadron (the fighter families).</summary>
    static bool IsFighter(GameObject unit) =>
        Family.Of(unit.Type) is >= Families.Fighter and < Families.Headquarters;

    /// <summary>
    /// Mon Mothma and Luke, when no step gave them an order this decision, move to a guarded own system: no force
    /// coming, no known enemy fleet, out of reach of every known enemy system and fleet, ranked by detecting units in
    /// orbit (ties: fewer travel days). Enemy abduction teams are foiled by the units in orbit, and Mon Mothma has no
    /// combat skill to beat a team that is not foiled. A leader in reach of the enemy always moves; otherwise only
    /// for <see cref="GuardedRestMargin"/> more detecting units. No guarded system: the leader stays.
    /// </summary>
    void GuardedRest(DecisionContext context)
    {
        GameState game = context.Game;
        Known known = context.K;
        context.Used.Current = "guardedRest";
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        bool OutOfReach(StarSystem system) =>
            places.All(e => Orders.TravelDays(game, e, system, 100) > OpenSWRController.ReachDays);
        List<StarSystem> guarded = [.. ai.Queries.Own(game)
            .Where(s => !context.Incomings.ContainsKey(s) && known.Fleets(s, ai.Enemy).Count == 0 && OutOfReach(s))];
        foreach (Character leader in game.Characters.Where(c => c.Ref is Refs.Mothma or Refs.Luke).OrderBy(c => c.Key))
        {
            if (!ai.Queries.Free(leader, context.Used) || Missions.Location(leader) is not StarSystem at)
            {
                continue;
            }

            StarSystem? best = guarded.Where(s => s != at)
                .OrderByDescending(s => DetectingUnits(s, ai.Side))
                .ThenBy(s => Orders.TravelDays(game, at, s, 100))
                .ThenBy(s => s.Key)
                .FirstOrDefault();
            if (best is null)
            {
                continue;
            }

            bool inReach = !OutOfReach(at);
            bool stronger = DetectingUnits(best, ai.Side) >= DetectingUnits(at, ai.Side) + GuardedRestMargin;
            if ((inReach || stronger)
                && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, leader, best), context.Used)
                && ai.Recorder is { } recorder)
            {
                recorder.GuardedRestMoves++;
            }
        }
    }
}
