using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>Rule 1: the garrisons; hands the deficit to production.</summary>
internal sealed class GarrisonStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "garrison";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "garrison";
        }

        context.Used.Current = "garrison";
        context.Deficit = Garrisons(context.Game, context.Used);
    }

    /// <summary>
    /// Rule 1: every own system at risk (support share below <see cref="AiQueries.SafeShare"/> or an Uprising) needs
    /// max(1, garrison requirement) troops, counting those on the way and under construction; spare troops of the
    /// nearest own systems move there. Then the defended systems short of their target garrison, in priority order.
    /// Returns the troops still missing at the systems at risk (rule 3 trains them first).
    /// </summary>
    int Garrisons(GameState game, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        int missing = 0;
        foreach (StarSystem? system in own.Where(ai.Queries.AtRisk))
        {
            int have = system.Contents.Count(x => AiQueries.OwnTroop(x, ai.Side));
            int need = ai.Queries.Keep(system);
            foreach (StarSystem? from in own.Where(x => x != system && !ai.Queries.AtRisk(x))
                .OrderBy(x => Orders.Distance(x, system)).ThenBy(x => x.Key))
            {
                foreach (GameObject troop in ai.Queries.Spare(from, used))
                {
                    if (have >= need || !ai.Desk.Room)
                    {
                        break;
                    }

                    if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, system), used))
                    {
                        have++;
                    }
                }
            }

            missing += Math.Max(0, need - have);
        }
        foreach (StarSystem? system in ai.Need.Defend.Keys.Where(x => !ai.Queries.AtRisk(x) && own.Contains(x)))
        {
            int have = system.Contents.Count(x => AiQueries.OwnTroop(x, ai.Side));
            // The spare troops of the other own systems not at risk, nearest first.
            var sources = own
                .Where(x => x != system && !ai.Queries.AtRisk(x))
                .OrderBy(x => Orders.Distance(x, system)).ThenBy(x => x.Key)
                .Select(x => (At: x, Troops: ai.Queries.Spare(x, used))).ToList();
            foreach ((StarSystem _, List<GameObject>? troops) in sources)
            {
                foreach (GameObject? troop in troops)
                {
                    if (have >= ai.Queries.Keep(system) || !ai.Desk.Room)
                    {
                        break;
                    }

                    if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, system), used))
                    {
                        have++;
                    }
                }
            }
        }
        return missing;
    }
}
