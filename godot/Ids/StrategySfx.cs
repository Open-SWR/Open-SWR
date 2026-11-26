using Godot;

/// <summary>STRATEGY.DLL WAVE sound effects by name (ids in StrategySounds); play with Assets.PlaySound.</summary>
public static class StrategySfx
{
    /// <summary>Sound of the filter change wave of STRATEGY.DLL.</summary>
    public static AudioStream? FilterChange => Assets.Wave(StrategySounds.FilterChange, "STRATEGY.DLL");
    /// <summary>Sound of the assault alarm wave of STRATEGY.DLL.</summary>
    public static AudioStream? AssaultAlarm => Assets.Wave(StrategySounds.AssaultAlarm, "STRATEGY.DLL");
    /// <summary>Sound of the uprising alarm wave of STRATEGY.DLL.</summary>
    public static AudioStream? UprisingAlarm => Assets.Wave(StrategySounds.UprisingAlarm, "STRATEGY.DLL");
}
