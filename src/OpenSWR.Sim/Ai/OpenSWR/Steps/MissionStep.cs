namespace OpenSWR.Sim.Ai;

/// <summary>Missions for the free characters.</summary>
internal sealed class MissionStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "missions";
        ai.Assign(c.Game, c.K, c.Map, c.Used);
    }
}
