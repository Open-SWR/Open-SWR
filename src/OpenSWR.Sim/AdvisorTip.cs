namespace OpenSWR.Sim;

/// <summary>Tip triggers: each unlocks one topic kind the first time it fires.</summary>
public enum AdvisorTip
{
    /// <summary>Go-to tip.</summary>
    GoTo,
    /// <summary>Manufacturing window tip.</summary>
    Manufacturing,
    /// <summary>Fleet window tip.</summary>
    Fleet,
    /// <summary>Planet window tip.</summary>
    Planet,
    /// <summary>Missions window tip.</summary>
    Missions
}
