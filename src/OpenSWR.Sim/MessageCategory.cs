namespace OpenSWR.Sim;

/// <summary>
/// Message categories, one per message (never combined): None (shown on the All tab only), the tab categories, and
/// Event (full-screen events).
/// </summary>
public enum MessageCategory
{
    /// <summary>Shown on the All tab only.</summary>
    None,
    /// <summary>Support changes.</summary>
    Support,
    /// <summary>Resource events.</summary>
    Resource,
    /// <summary>Production and research.</summary>
    Manufacturing,
    /// <summary>Missions.</summary>
    Mission,
    /// <summary>Chat (multiplayer).</summary>
    Chat,
    /// <summary>Defence.</summary>
    Defense,
    /// <summary>Fleet moves.</summary>
    Fleet,
    /// <summary>Conflict (battles and strikes).</summary>
    Conflict,
    /// <summary>Advisor messages.</summary>
    Advice,
    /// <summary>Full-screen events.</summary>
    Event,
}
