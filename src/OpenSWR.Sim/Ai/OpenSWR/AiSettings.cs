using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The run settings of one OpenSWR controller, set after construction (object initializers, the front end) and read by
/// the steps when they act, never copied. Not saved.
/// </summary>
internal sealed class AiSettings
{
    /// <summary>The experimental steps in use (default <see cref="OpenSWRController.DefaultFeatures"/>).</summary>
    public ImmutableHashSet<OpenSWRController.V7> Features { get; set; } = OpenSWRController.DefaultFeatures;

    /// <summary>The objective abduction gate in use (default <see cref="OpenSWRController.MinHuntSuccess"/>).</summary>
    public double HuntGate { get; set; } = OpenSWRController.MinHuntSuccess;
}
