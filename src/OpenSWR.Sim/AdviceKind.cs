namespace OpenSWR.Sim;

/// <summary>
/// Advice topic kinds of the side's TEXTSTRA topic list: one kind per tip trigger (2-6), and the kind posted at once
/// (7).
/// </summary>
public static class AdviceKind
{
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int Manufacturing = 2, Fleet = 3, Missions = 4, Planet = 5, GoTo = 6, Immediate = 7;
}
