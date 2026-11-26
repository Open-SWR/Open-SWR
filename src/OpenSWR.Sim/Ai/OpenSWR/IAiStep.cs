namespace OpenSWR.Sim.Ai;

/// <summary>
/// One step of a decision of the OpenSWR computer opponent; the decision runs its steps in a fixed order.
/// </summary>
internal interface IAiStep
{
    /// <summary>
    /// The recorder part the step belongs to (part timings); a step announces it only when it differs from the step
    /// before.
    /// </summary>
    string Part { get; }

    /// <summary>True when the step acts in this decision.</summary>
    bool ShouldRun(DecisionContext context);

    /// <summary>Runs the step.</summary>
    void Run(DecisionContext context);
}
