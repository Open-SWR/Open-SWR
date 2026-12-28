using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum CampaignEvent
{
    NaturalDisasters,
    ResourceDepletion,
    ResourceDiscoveries,
    BountyHunters,
    RandomPrisonerEscapes
}

/// <summary>Tactical display options (the original's registry DisplayOpts), each switched on or off.</summary>
public enum DisplayOption
{
    /// <summary>Detailed capital-ship models (more levels of detail).</summary>
    HighDetailModels,
    /// <summary>Explosions, bolts and other effects.</summary>
    Pyrotechnics,
    /// <summary>The planet backdrop.</summary>
    Planet,
    /// <summary>The holocube.</summary>
    Holocube,
    /// <summary>The starfield backdrop.</summary>
    Starfield
}

/// <summary>
/// Sound / display options in user://settings.cfg [options] (the original keeps them in the registry): music and
/// effects attenuation in hundredths of dB (0 = full), music switch, tactical display switches. Applied to the "Music"
/// / "Sound" buses.
/// </summary>
public static class FrontSettings
{
    // Attenuation of a silent bus, in hundredths of a decibel.
    const int Silence = -9600;

    /// <summary>Music volume setting.</summary>
    public static int MusicVolume { get; set; }
    /// <summary>Sound effects volume setting.</summary>
    public static int Volume { get; set; }
    /// <summary>True when music plays.</summary>
    public static bool MusicOn { get; set; } = true;
    // Inferred: all on by default.
    static readonly Dictionary<DisplayOption, bool> Displays = Enum.GetValues<DisplayOption>().ToDictionary(o => o,
        _ => true);

    /// <summary>Whether the tactical display option is on.</summary>
    public static bool Display(DisplayOption option) => Displays[option];
    /// <summary>Switches one display option on or off.</summary>
    public static void SetDisplay(DisplayOption option, bool on) => Displays[option] = on;
    static string DisplayKey(DisplayOption option) => "display_" + option.ToString().ToLowerInvariant();

    /// <summary>
    /// Window sizes offered by the launcher (openswr extra): all 4:3, the logical 640 x 480 scaled; aspect kept by the
    /// stretch.
    /// </summary>
    public static readonly Vector2I[] Resolutions = [new(640, 480), new(800, 600), new(1024, 768), new(1280, 960),
        new(1600, 1200), new(1920, 1440), new(2560, 1920)];
    static readonly Vector2I DefaultResolution = new(1280, 960);
    /// <summary>Window size chosen in the launcher.</summary>
    public static Vector2I Resolution { get; set; } = DefaultResolution;
    /// <summary>True for full-screen mode.</summary>
    public static bool Fullscreen { get; set; }
    /// <summary>The computer opponent of new games (launcher option): the original AI by default.</summary>
    public static OpenSWR.Sim.ComputerOpponent Opponent { get; set; }
    static Dictionary<CampaignEvent, bool> _events = Enum.GetValues<CampaignEvent>().ToDictionary(e => e,
        _ => true);

    internal static bool EventEnabled(CampaignEvent option) => _events[option];

    internal static bool SaveEvents(Dictionary<CampaignEvent, bool> choices)
    {
        if (GameFiles.LoadSettings() is not { } cfg)
        {
            return false;
        }
        foreach ((CampaignEvent option, bool enabled) in choices)
        {
            cfg.SetValue("options", option.ToString().ToSnakeCase(), enabled);
        }
        if (!SaveAtomically(cfg, GameFiles.SettingsPath))
        {
            return false;
        }
        _events = choices;
        return true;
    }

    /// <summary>
    /// The OpenSWR AI's chat lines to the player (launcher option; a preference, not game state): on by default.
    /// </summary>
    public static bool ComputerChat { get; set; } = true;
    /// <summary>
    /// Writes a readable detail block for every human command into the game log (openswr extra, off by default): the
    /// mission kind, target and each team member or decoy with its loyalty for missions.
    /// </summary>
    public static bool HumanActionLog { get; set; }

    /// <summary>Reads the settings from the settings file.</summary>
    public static void Load()
    {
        ConfigFile cfg = GameFiles.LoadSettings() ?? new ConfigFile();
        MusicVolume = (int)cfg.GetValue("options", "music_volume", 0);
        Volume = (int)cfg.GetValue("options", "volume", 0);
        MusicOn = (bool)cfg.GetValue("options", "music_on", true);
        foreach (DisplayOption o in Enum.GetValues<DisplayOption>())
        {
            Displays[o] = (bool)cfg.GetValue("options", DisplayKey(o), true);
        }

        // A hand-edited or damaged entry falls back to the default instead of an odd or zero window size.
        Variant resolution = cfg.GetValue("display", "resolution", DefaultResolution);
        Resolution = resolution.VariantType == Variant.Type.Vector2I && Resolutions.Contains(resolution.AsVector2I())
            ? resolution.AsVector2I() : DefaultResolution;
        Fullscreen = (bool)cfg.GetValue("display", "fullscreen", false);
        Opponent = (int)cfg.GetValue("options", "computer_opponent", 0) == 1 ? OpenSWR.Sim.ComputerOpponent.OpenSWR
            : OpenSWR.Sim.ComputerOpponent.Original;
        ComputerChat = (bool)cfg.GetValue("options", "computer_chat", true);
        foreach (CampaignEvent option in Enum.GetValues<CampaignEvent>())
        {
            Variant value = cfg.GetValue("options", option.ToString().ToSnakeCase(), true);
            _events[option] = value.VariantType != Variant.Type.Bool || value.AsBool();
        }
        HumanActionLog = (bool)cfg.GetValue("options", "human_action_log", false);
        Apply();
    }

    /// <summary>Writes the settings to the settings file.</summary>
    public static void Save()
    {
        // Keeps [game] dir and [mods].
        if (GameFiles.LoadSettings() is not { } cfg)
        {
            return;
        }

        cfg.SetValue("options", "music_volume", MusicVolume);
        cfg.SetValue("options", "volume", Volume);
        cfg.SetValue("options", "music_on", MusicOn);
        foreach (DisplayOption o in Enum.GetValues<DisplayOption>())
        {
            cfg.SetValue("options", DisplayKey(o), Displays[o]);
        }
        // The former packed form.
        if (cfg.HasSectionKey("options", "display_opts"))
        {
            cfg.EraseSectionKey("options", "display_opts");
        }

        cfg.SetValue("display", "resolution", Resolution);
        cfg.SetValue("display", "fullscreen", Fullscreen);
        cfg.SetValue("options", "computer_opponent", (int)Opponent);
        cfg.SetValue("options", "computer_chat", ComputerChat);
        cfg.SetValue("options", "human_action_log", HumanActionLog);
        SaveAtomically(cfg, GameFiles.SettingsPath);
    }

    /// <summary>
    /// Writes <paramref name="cfg"/> to a temporary file first and then replaces <paramref name="file"/> with it, so a
    /// crash or a full disk mid-write keeps the old file whole. A failure is a warning.
    /// </summary>
    public static bool SaveAtomically(ConfigFile cfg, string file)
    {
        string tmp = file + ".tmp";
        Error error = cfg.Save(tmp);
        if (error != Error.Ok)
        {
            GD.PushWarning($"{file} not saved: {error}");
            return false;
        }
        try
        {
            System.IO.File.Move(ProjectSettings.GlobalizePath(tmp), ProjectSettings.GlobalizePath(file), true);
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{file} not saved: {ex.Message}");
            return false;
        }
    }

    /// <summary>Creates the buses if missing and sets their volume from the attenuation.</summary>
    public static void Apply()
    {
        SetBus("Music", MusicVolume);
        SetBus("Sound", Volume);
    }

    /// <summary>
    /// Sizes the window (centred, clamped to the screen) or goes fullscreen; the 640 x 480 picture keeps its 4:3 aspect
    /// with bars.
    /// </summary>
    public static void ApplyWindow(Window window)
    {
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        if (Fullscreen)
        {
            window.Mode = Window.ModeEnum.Fullscreen;
            return;
        }
        window.Mode = Window.ModeEnum.Windowed;
        // 0 x 0 when headless.
        Vector2I screen = DisplayServer.ScreenGetUsableRect(window.CurrentScreen).Size;
        window.Size = screen.X > 0 && screen.Y > 0 ? Resolution.Min(screen) : Resolution;
        window.MoveToCenter();
    }

    static void SetBus(string name, int attenuation)
    {
        int bus = AudioServer.GetBusIndex(name);
        if (bus < 0)
        {
            AudioServer.AddBus();
            bus = AudioServer.BusCount - 1;
            AudioServer.SetBusName(bus, name);
        }
        AudioServer.SetBusVolumeDb(bus, attenuation / 100f);
        AudioServer.SetBusMute(bus, attenuation <= Silence);
    }

    /// <summary>Slider 0...100: attenuation: 2000*log10(v/100), silence for 0.</summary>
    public static int ToAttenuation(int v) => v <= 0 ? Silence : (int)(2000 * Math.Log10(v / 100.0));

    /// <summary>
    /// Attenuation: slider: 100*10^(A/2000), 0 below silence. Rounding Inferred (rounded here so values round-trip).
    /// </summary>
    public static int ToSlider(int a) => a < Silence ? 0 : (int)Math.Round(100 * Math.Pow(10, a / 2000.0));
}
