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
    public const int Manufacturing = 2;
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int Fleet = 3;
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int Missions = 4;
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int Planet = 5;
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int GoTo = 6;
    /// <summary>
    /// Topic kind numbers: one per tip trigger (production, fleets, missions, planet, Go To) and the kind posted at
    /// once.
    /// </summary>
    public const int Immediate = 7;
}
