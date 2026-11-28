using System.Text.Json.Nodes;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using V7 = OpenSWR.Sim.Ai.OpenSWRController.V7;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Closes the decision: the HQ shift and the leaders' guarded rest (when on), owner changes and arrivals (chat lines),
/// then ends the doctrine's decision caches.
/// </summary>
internal sealed class AfterStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>The HQ moves again only this many days after the expected arrival of its last shift.</summary>
    internal const int HqShiftCooldown = 150;

    /// <summary>The expected arrival day of the last HQ shift (null: none yet). Saved.</summary>
    int? _hqShiftArrival;

    /// <summary>
    /// A leader moves only to a system with at least this many more detecting units than its own, so two near-equal
    /// systems do not trade the leader back and forth.
    /// </summary>
    internal const int GuardedRestMargin = 2;

    /// <inheritdoc/>
    public string Part => "after";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        if (ai.On(V7.HqShift))
        {
            HqShift(context);
        }

        if (ai.On(V7.GuardedRest))
        {
            GuardedRest(context);
        }

        ai.Chat.OwnerChanges(context.Game, context.K);
        ai.Chat.Arrivals(context.Game);
        ai.Doctrine.Deciding(false);
    }

    /// <summary>
    /// The HQ shift: the own HQ, at rest in a system, moves when an enemy force is coming to its system, a known enemy
    /// fleet is in its sector or its system rises up, at most once per <see cref="HqShiftCooldown"/> days after the
    /// last shift's arrival. Target: an own system in another sector with no force coming, no known enemy fleet and no
    /// blockade, out of reach of every known enemy system and fleet first, then by detecting units in orbit, support
    /// and fewer travel days; the first one the HQ move order passes for. None: the HQ stays.
    /// </summary>
    void HqShift(DecisionContext context)
    {
        GameState game = context.Game;
        Known known = context.K;
        if (game.Known.Headquarters is not { Destroyed: false, Usable: true, Enroute: false } hq
            || hq.Owner != ai.Side
            || hq.Container is not StarSystem at
            || (_hqShiftArrival is { } arrival && game.Day < arrival + HqShiftCooldown)
            || !ai.Desk.Room)
        {
            return;
        }

        string? trigger = context.Incomings.ContainsKey(at) ? "incoming"
            : game.Systems.Any(s => s.Sector == at.Sector && known.Fleets(s, ai.Enemy).Count > 0) ? "sector fleet"
            : at.Uprising ? "uprising"
            : null;
        if (trigger is null)
        {
            return;
        }

        context.Used.Current = "hqShift";
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        bool OutOfReach(StarSystem system) =>
            places.All(e => Orders.TravelDays(game, e, system, 100) > OpenSWRController.ReachDays);
        Command? order = ai.Queries.Own(game)
            .Where(s => s.Sector != at.Sector
                && !s.Blockade
                && !context.Incomings.ContainsKey(s)
                && known.Fleets(s, ai.Enemy).Count == 0)
            .OrderByDescending(OutOfReach)
            .ThenByDescending(s => DetectingUnits(s, ai.Side))
            .ThenByDescending(s => s.SupportFor(ai.Side))
            .ThenBy(s => Orders.TravelDays(game, at, s, 100))
            .ThenBy(s => s.Key)
            .Select(s => OrderDesk.Move(ai.Side, hq, s))
            .FirstOrDefault(c => Orders.Validate(game, c).Success);
        if (order?.ArgRef is not StarSystem to || !ai.Desk.Issue(game, order, context.Used))
        {
            return;
        }

        _hqShiftArrival = game.Day + Orders.TravelDays(game, at, to, Orders.Speed(game, hq));
        if (ai.Recorder is { } recorder)
        {
            recorder.HqShiftMoves++;
            recorder.HqShiftFirstDay ??= game.Day;
            recorder.HqShiftTriggers[trigger] = recorder.HqShiftTriggers.GetValueOrDefault(trigger) + 1;
        }
    }

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (_hqShiftArrival is { } arrival)
        {
            json["hqShiftArrival"] = arrival;
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        if (json["hqShiftArrival"] is JsonNode arrival)
        {
            _hqShiftArrival = (int)arrival;
        }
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
    /// coming and no known enemy fleet, ranked by detecting units in orbit (ties: fewer travel days). Enemy abduction
    /// teams are foiled by the units in orbit, and Mon Mothma has no combat skill to beat a team that is not foiled.
    /// The leader moves only for <see cref="GuardedRestMargin"/> more detecting units than where it is; otherwise it
    /// stays.
    /// </summary>
    void GuardedRest(DecisionContext context)
    {
        GameState game = context.Game;
        Known known = context.K;
        context.Used.Current = "guardedRest";
        List<StarSystem> guarded = [.. ai.Queries.Own(game)
            .Where(s => !context.Incomings.ContainsKey(s) && known.Fleets(s, ai.Enemy).Count == 0)];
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

            if (DetectingUnits(best, ai.Side) >= DetectingUnits(at, ai.Side) + GuardedRestMargin
                && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, leader, best), context.Used)
                && ai.Recorder is { } recorder)
            {
                recorder.GuardedRestMoves++;
                recorder.GuardedRestFirstDay ??= game.Day;
            }
        }
    }
}
