namespace OpenSWR.Sim.Ai;

/// <summary>Empire side, once the view shows the enemy HQ gone: bombardment, before the landings.</summary>
internal sealed class BombardStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => ai.IsEmpire && ai.HqDown(c.Game);

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "attack";
        ai.Bombard(c.Game, c.K, c.Used);
    }
}
