namespace OpenSWR.Sim;

/// <summary>
/// Strategy-screen window kinds (the kind part of a window id; the index is the object or dialog the window is for).
/// The sector window and the system sub-windows are kinds the sim's screen views also use; the four finders are the
/// finder windows.
/// </summary>
public enum WindowKind
{
    /// <summary>No window.</summary>
    None,
    /// <summary>Sector window.</summary>
    Sector,
    /// <summary>Fleet sub-window of a system.</summary>
    SystemFleet,
    /// <summary>Manufacturing sub-window of a system.</summary>
    SystemManufacturing,
    /// <summary>Planet sub-window of a system.</summary>
    SystemPlanet,
    /// <summary>Missions sub-window of a system.</summary>
    SystemMissions,
    /// <summary>Mission window.</summary>
    Mission,
    /// <summary>Message window.</summary>
    Messages,
    /// <summary>Confirmation dialog.</summary>
    Confirm,
    /// <summary>System finder.</summary>
    SystemFinder,
    /// <summary>Fleet finder.</summary>
    FleetFinder,
    /// <summary>Troop finder.</summary>
    TroopFinder,
    /// <summary>Personnel finder.</summary>
    PersonnelFinder,
    /// <summary>Encyclopedia window.</summary>
    Encyclopedia,
    /// <summary>Status window.</summary>
    Status,
    /// <summary>Production window.</summary>
    Production,
}
