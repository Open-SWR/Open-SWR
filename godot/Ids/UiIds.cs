/// <summary>
/// REBEXE.EXE cursor groups, the TEXTCOMM.DLL accelerator table and the Win32 virtual-key codes it uses.
/// </summary>
public static class UiIds
{
    // ---- Cursor groups (REBEXE.EXE) ----
    /// <summary>Default cursor of the whole game.</summary>
    public const ushort DefaultCursor = 1001;
    /// <summary>Strategy-screen targeting cursor.</summary>
    public const ushort TargetingCursor = 1002;

    // ---- Accelerators (TEXTCOMM.DLL) ----
    /// <summary>Keyboard shortcuts: key to command id.</summary>
    public const ushort AcceleratorTable = 11;

    // ---- Virtual-key codes ----
    /// <summary>Virtual-key code of the tab key.</summary>
    public const ushort VirtualKeyTab = 9;
    /// <summary>Virtual-key code of the add key.</summary>
    public const ushort VirtualKeyAdd = 107;
    /// <summary>Virtual-key code of the subtract key.</summary>
    public const ushort VirtualKeySubtract = 109;
}

/// <summary>
/// Speed box levels of the strategy screen (1 slowest ... 4 fastest; 0 paused). Each running level sends its ticks per
/// day (<see cref="OpenSWR.Sim.Clock.TicksForSpeed"/>): fewer ticks per day run faster.
/// </summary>
public static class SpeedLevel
{
    /// <summary>Speed box levels: paused, slowest, normal, fast and fastest.</summary>
    public const int Paused = 0;
    /// <summary>Speed box levels: paused, slowest, normal, fast and fastest.</summary>
    public const int Slowest = 1;
    /// <summary>Speed box levels: paused, slowest, normal, fast and fastest.</summary>
    public const int Normal = 2;
    /// <summary>Speed box levels: paused, slowest, normal, fast and fastest.</summary>
    public const int Fast = 3;
    /// <summary>Speed box levels: paused, slowest, normal, fast and fastest.</summary>
    public const int Fastest = 4;
    /// <summary>Ticks per day sent at the slowest, fast and fastest levels.</summary>
    public const int SlowestTicks = 600;
    /// <summary>Ticks per day sent at the slowest, fast and fastest levels.</summary>
    public const int FastTicks = 12;
    /// <summary>Ticks per day sent at the slowest, fast and fastest levels.</summary>
    public const int FastestTicks = 4;
}
