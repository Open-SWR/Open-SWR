namespace OpenSWR.Sim.Ai;

/// <summary>
/// A test hook on the garrison rules. Views and own data only.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Test hook: the troops the system keeps by the garrison rules (<see cref="AiQueries.Keep"/>).</summary>
    internal int KeepOf(StarSystem system) => Queries.Keep(system);
}
