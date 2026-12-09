namespace OpenSWR.Sim.Ai;

/// <summary>The garrison step: the garrisons; hands the deficit to production.</summary>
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
    /// Every own system at risk (support share below <see cref="AiQueries.SafeShare"/> or an Uprising) needs
    /// max(1, garrison requirement) troops, counting those on the way and under construction; spare troops of the
    /// nearest own systems move there. Then the defended systems short of their target garrison, in priority order.
    /// Returns the troops still missing at the systems at risk (production trains them first).
    /// </summary>
    int Garrisons(GameState game, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        int missing = 0;
        foreach (StarSystem? system in own.Where(ai.Queries.AtRisk))
        {
            int need = ai.Queries.Keep(system);
            // Each source's spare troops are looked up only when its turn comes, after the moves before it.
            int have = Reinforce(game, system, need, Sources(own, system).Select(x => ai.Queries.Spare(x, used)), used);
            missing += Math.Max(0, need - have);
        }
        var owned = own.ToHashSet();
        foreach (StarSystem? system in ai.Need.Defend.Keys.Where(x => !ai.Queries.AtRisk(x) && owned.Contains(x)))
        {
            // The spare troops of the other own systems not at risk, all looked up before the first move.
            Reinforce(
                game,
                system,
                ai.Queries.Keep(system),
                Sources(own, system).Select(x => ai.Queries.Spare(x, used)).ToList(),
                used);
        }
        return missing;
    }

    /// <summary>The other own systems not at risk, nearest to the system first.</summary>
    IEnumerable<StarSystem> Sources(List<StarSystem> own, StarSystem system) => own
        .Where(x => x != system && !ai.Queries.AtRisk(x))
        .OrderBy(x => Orders.Distance(x, system)).ThenBy(x => x.Key);

    /// <summary>
    /// Moves the sources' spare troops, in order, to the system until it holds the troops it needs or the day's budget
    /// is spent; returns the own troops there then.
    /// </summary>
    int Reinforce(GameState game, StarSystem system, int need, IEnumerable<List<GameObject>> sources, Claims used)
    {
        int have = system.Contents.Count(x => AiQueries.OwnTroop(x, ai.Side));
        foreach (List<GameObject> troops in sources)
        {
            foreach (GameObject troop in troops)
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

        return have;
    }
}
