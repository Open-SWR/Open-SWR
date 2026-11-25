namespace OpenSWR.Sim.Ai;

/// <summary>
/// The garrison requirement and a test hook on the garrison rules. Views and own data only.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The garrison requirement: ceil((60 - own support share %) / 10), at least 0. An own system's view is live,
    /// so its real support share is the view's (Inferred: <see cref="StarSystem.SupportFor"/>).
    /// </summary>
    internal int HoldRequirement(GameState game, StarSystem s) => Math.Max(0, (int)Math.Ceiling((60 - s.SupportFor(Side)) / 10.0));

    /// <summary>Test hook: the troops the system keeps by the garrison rules (<see cref="Keep"/>).</summary>
    internal int KeepOf(StarSystem s) => Keep(s);
}
