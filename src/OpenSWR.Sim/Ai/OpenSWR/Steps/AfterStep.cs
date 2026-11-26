namespace OpenSWR.Sim.Ai;

/// <summary>
/// Closes the decision: owner changes and arrivals (chat lines), then ends the doctrine's decision caches.
/// </summary>
internal sealed class AfterStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "after";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        ai.Chat.OwnerChanges(context.Game, context.K);
        ai.Chat.Arrivals(context.Game);
        ai.Doctrine.Deciding(false);
    }
}
