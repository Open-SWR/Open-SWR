namespace OpenSWR.Sim.Ai;

/// <summary>Rule 1: the garrisons; hands the deficit to production.</summary>
internal sealed class GarrisonStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "garrison";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        if (ai.Recorder is not null) ai.Recorder.Step = "garrison";
        c.Used.Current = "garrison";
        c.Deficit = ai.Garrisons(c.Game, c.Used);
    }
}
