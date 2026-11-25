namespace OpenSWR.Sim.Ai;

/// <summary>Rule 2: hold or evacuate, then the defence; hands the threatened systems to the attack and the carriers.</summary>
internal sealed class DefenceStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "defence";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        if (ai.Recorder is not null) ai.Recorder.Step = "defence";
        c.Used.Current = "defence";
        ai.HoldOrEvacuate(c.Game, c.K, c.Used);
        c.Threatened = ai.Defence(c.Game, c.K, c.Used);
        // measurement (aimatch only; no effect on play)
        ai.WatchThreats(c.Game, c.K);
        if (ai.Recorder is not null) ai.Recorder.Step = "other";
    }
}
