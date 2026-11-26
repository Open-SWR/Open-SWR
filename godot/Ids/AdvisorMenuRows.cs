/// <summary>
/// Advisor ids that only the UI handles: the alert menu of the second advisor display (the window menu's rows are
/// <see cref="OpenSWR.Sim.AdvisorMenu"/>) and the guided-UI steps of the briefing that are not map display filters.
/// </summary>
public static class AdvisorAlertMenu
{
    /// <summary>Opens the message window.</summary>
    public const int Messages = 284;

    // Alert toggles, one per message category (checked = alerts on).
    /// <summary>Alert toggle row id of the support category.</summary>
    public const int SupportAlerts = 369;
    /// <summary>Alert toggle row id of the fleet category.</summary>
    public const int FleetAlerts = 370;
    /// <summary>Alert toggle row id of the mission category.</summary>
    public const int MissionAlerts = 371;
    /// <summary>Alert toggle row id of the resource category.</summary>
    public const int ResourceAlerts = 372;
    /// <summary>Alert toggle row id of the manufacturing category.</summary>
    public const int ManufacturingAlerts = 373;
    /// <summary>Alert toggle row id of the defense category.</summary>
    public const int DefenseAlerts = 374;
    /// <summary>Alert toggle row id of the conflict category.</summary>
    public const int ConflictAlerts = 375;
    /// <summary>Alert toggle row id of the advice category.</summary>
    public const int AdviceAlerts = 376;
    /// <summary>Alert toggle row id of the chat category.</summary>
    public const int ChatAlerts = 377;
}

/// <summary>
/// Guided-UI steps (2, n) the Alliance advisor (C-3PO) sends that set a filter on the Alliance side only.
/// Numbers shared with the Empire side are <see cref="GuidedStep"/>'s; a number in both enums means another filter per
/// side.
/// </summary>
public enum AllianceGuidedStep
{
    /// <summary>Filter: own controlled systems.</summary>
    OwnControlled = 2,
    /// <summary>Filter: list of headquarters.</summary>
    HeadquartersList = 3,
    /// <summary>Filter: list of Empire systems around Coruscant.</summary>
    EmpireCoruscantList = 4,
    /// <summary>Filter: list showing Mothma.</summary>
    MothmaList = 7,
    /// <summary>Same list as EmpireCoruscantList, sent at step 8.</summary>
    EmpireCoruscantListAt8 = 8,
    /// <summary>Filter: enemy systems not under control.</summary>
    EnemyUncontrolled = 16,
    /// <summary>Filter: list showing Yavin.</summary>
    YavinList = 18,
    /// <summary>Filter: list showing Luke.</summary>
    LukeList = 19,
    /// <summary>Same list as EmpireCoruscantList, sent at step 14.</summary>
    EmpireCoruscantListAt14 = 20,
}

/// <summary>
/// Guided-UI steps (2, n) the Empire advisor (IMP-22) sends that set a filter on the Empire side only.
/// </summary>
public enum EmpireGuidedStep
{
    /// <summary>Filter: list showing Coruscant.</summary>
    CoruscantList = 2,
    /// <summary>Filter: list showing Yavin.</summary>
    YavinList = 3,
    /// <summary>Filter: unexplored systems.</summary>
    Unexplored = 4,
    /// <summary>Filter: list showing Palpatine.</summary>
    PalpatineList = 7,
    /// <summary>Same list as YavinList, sent at step 8.</summary>
    YavinListAt8 = 8,
    /// <summary>Filter: own systems not under control.</summary>
    OwnUncontrolled = 16,
    /// <summary>Same list as CoruscantList, sent at step 12.</summary>
    CoruscantListAt12 = 18,
    /// <summary>Filter: list showing Vader.</summary>
    VaderList = 19,
    /// <summary>Same list as YavinList, sent at step 14.</summary>
    YavinListAt14 = 20,
}

/// <summary>Guided-UI steps (2, n) of the briefing that do not set a map display filter.</summary>
public static class GuidedStep
{
    /// <summary>Installs the input hooks: keys and clicks are swallowed, Esc skips the briefing.</summary>
    public const int InstallInputHooks = 12;
    /// <summary>
    /// Closes the message window, builds the advice topics, opens the Advice tab and removes the hooks.
    /// </summary>
    public const int OpenAdvice = 13;
}
