namespace OpenSWR.Sim.Ai;

/// <summary>Rule 3: production; computes the sector map the later steps use.</summary>
internal sealed class ProductionStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "production";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "production";
        c.Map = ai.Sectors(c.Game);
        ai.Production(c.Game, c.K, c.Used, c.Deficit, c.Map);
    }
}
