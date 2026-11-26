using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>Carriers: fighters for the own carriers.</summary>
internal sealed class CarrierStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        context.Used.Current = "carriers";
        Carriers(context.Game, context.Used, context.Threatened);
    }

    /// <summary>
    /// An idle own fleet with free fighter room, not used this decision, not at an attack group's staging system or a
    /// threatened system, not carrying troops, and not at an own shipyard system with an empty ship queue, goes to the
    /// nearest own shipyard system that is not threatened, one with an empty ship queue first (where the shipyard
    /// orders its fighters).
    /// </summary>
    void Carriers(GameState game, Claims used, List<StarSystem> threatened)
    {
        var yards = ai.Queries.Own(game)
            .Where(x => !threatened.Contains(x)
                && x.Contents.Any(f => f.Owner == ai.Side && f.Usable && Family.Of(f.Type) == Families.Shipyard))
            .ToList();
        if (yards.Count == 0)
        {
            return;
        }

        var staging = ai.Board.StagingSystems.ToHashSet();
        foreach (Fleet? fleet in ai.Queries.Fleets(game)
            .Where(f => ai.Queries.Idle(game, f, used) && AiQueries.FighterRoom(game, f) > 0 && !ai.Queries.Carrying(f))
            .OrderBy(f => f.Key).ToList())
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            var at = (StarSystem)fleet.Container!;
            bool idleYardHere = ScreenViews.Managers(at, ai.Side)
                .Any(m => m.Kind == ManufacturingKind.Ship && m.Orders.Count == 0 && Economy.Members(m).Any());
            if (staging.Contains(at) || threatened.Contains(at)
                || (yards.Contains(at)
                    && (idleYardHere
                        || !yards.Any(x => x != at && ScreenViews.Managers(x, ai.Side)
                            .Any(m => m.Kind == ManufacturingKind.Ship && m.Orders.Count == 0)))))
            {
                continue;
            }
            // A yard whose ship manager has an empty queue first (a long capital ship would keep the fighters waiting).
            StarSystem to = yards
                .OrderBy(x => ScreenViews.Managers(x, ai.Side)
                    .Any(m => m.Kind == ManufacturingKind.Ship && m.Orders.Count == 0) ? 0 : 1)
                .ThenBy(x => Orders.TravelDays(game, at, x, Orders.Speed(game, fleet))).ThenBy(x => x.Key).First();
            ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, to), used);
        }
    }
}
