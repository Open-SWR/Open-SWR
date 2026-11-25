namespace OpenSWR.Sim.Ai;

/// <summary>Rim drops, before the attack, so the attack groups leave the drop fleet alone.</summary>
internal sealed class RimDropStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        // the bombard step sets the same label when it runs; it is set here too for the decisions it does not
        c.Used.Current = "attack";
        ai.RimDrops(c.Game, c.K, c.Used);
    }
}
