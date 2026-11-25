namespace OpenSWR.Sim.Ai;

/// <summary>Empire side: posts the idle generals, after the missions, so idle characters only.</summary>
internal sealed class IdleGeneralStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => ai.IsEmpire;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        ai.PostIdleGenerals(c.Game, c.Used);
    }
}
