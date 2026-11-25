namespace OpenSWR.Sim.Ai;

/// <summary>Carriers: fighters for the own carriers.</summary>
internal sealed class CarrierStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "carriers";
        ai.Carriers(c.Game, c.Used, c.Threatened);
    }
}
