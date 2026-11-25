namespace OpenSWR.Sim.Ai;

/// <summary>Closes the decision: owner changes and arrivals (chat lines), then ends the doctrine's decision caches.</summary>
internal sealed class AfterStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "after";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        ai.OwnerChanges(c.Game, c.K);
        ai.Arrivals(c.Game);
        ai.Deciding(false);
    }
}
