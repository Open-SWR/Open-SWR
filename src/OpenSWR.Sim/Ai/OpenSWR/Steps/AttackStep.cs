namespace OpenSWR.Sim.Ai;

/// <summary>Rule 4: the attack.</summary>
internal sealed class AttackStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        if (ai.Recorder is not null) ai.Recorder.Step = "attack loading";
        c.Used.Current = "attack loading";
        ai.Attack(c.Game, c.K, c.Used, c.Threatened, c.Map);
        if (ai.Recorder is not null) ai.Recorder.Step = "other";
    }
}
