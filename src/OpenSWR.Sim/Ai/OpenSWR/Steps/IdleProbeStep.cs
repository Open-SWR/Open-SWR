namespace OpenSWR.Sim.Ai;

/// <summary>Measurement only: classifies the idle units for the recorder's probe.</summary>
internal sealed class IdleProbeStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => ai.Recorder?.Probe is not null;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        ai.ClassifyIdle(c.Game, c.Used);
    }
}
