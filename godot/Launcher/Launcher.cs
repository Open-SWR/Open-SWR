using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

/// <summary>
/// First screen (openswr, no original assets): bridge controls to pick the original game's folder (STRATEGY.DLL
/// and the GData *.DAT files), a check that the definitions load from it, and Start, which remembers the folder in
/// user://settings.cfg and hands the folder to the front end (<see cref="Started"/>). Demo runs (OPENSWR_FRONT_DEMO)
/// and `--list-ids` go straight on when the folder is valid.
/// </summary>
public partial class Launcher : Control
{
    /// <summary>Start pressed with a valid folder (already remembered).</summary>
    public Action<string>? Started { get; set; }

    static readonly Color Green = new(0.26f, 1, 0.21f);
    static readonly Color Cyan = new(0.55f, 0.96f, 1);
    static readonly Color Amber = new(1, 0.92f, 0.5f);
    static readonly Color Black = new(0.02f, 0.035f, 0.045f);
    static readonly Color Steel = new(0.35f, 0.37f, 0.41f);

    readonly Control _setup = new() { Size = new Vector2(640, 480) };
    readonly Control _rules = new() { Size = new Vector2(640, 480), Visible = false };
    readonly FileDialog _dialog = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenDir,
        Access = FileDialog.AccessEnum.Filesystem,
        Title = "Original game folder"
    };
    LineEdit _path = null!;
    Label _status = null!;
    Button _start = null!;
    Button _rulesKey = null!;
    Label _changed = null!;
    readonly Dictionary<CampaignEvent, Button> _events = [];
    Label _rulesStatus = null!;

    /// <summary>Builds the bridge before the player has selected a game installation.</summary>
    public override void _Ready()
    {
        Size = new Vector2(640, 480);
        AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://Launcher/Bridge.png") });
        Caption(this, GameFiles.AppName, 240, 5, 160, 38, 22, new Color(0.83f, 0.93f, 1));
        AddChild(_setup);
        AddChild(_rules);
        BuildSetup();
        BuildRules();
        AddChild(_dialog);
        _dialog.DirSelected += dir =>
        {
            _path.Text = dir;
            Check();
        };

        _path.Text = GameFiles.RememberedGameDir();
        if (Check() && (System.Environment.GetEnvironmentVariable("OPENSWR_FRONT_DEMO") is { Length: > 0 }
            || Array.IndexOf(OS.GetCmdlineUserArgs(), "--list-ids") >= 0))
        {
            Callable.From(Start).CallDeferred();
        }
    }

    void BuildSetup()
    {
        Plate(_setup, 38, 166, 564, 117);
        Heading(_setup, "Game folder");
        _path = new LineEdit { PlaceholderText = "Choose the original game folder" };
        _path.AddThemeStyleboxOverride("normal", Bevel(Black, inset: true));
        _path.AddThemeFontSizeOverride("font_size", 14);
        _path.TextChanged += _ => Check();
        Place(_setup, _path, 53, 202, 442, 32);
        KeyButton(_setup, "Browse...", 504, 202, 83, 32, () => _dialog.PopupCentered(new Vector2I(560, 380)));
        Well(_setup, 53, 239, 534, 37);
        _status = Caption(_setup, "", 58, 240, 524, 35, 13, Green);
        _status.MaxLinesVisible = 2;
        _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (GameFiles.SettingsProblem is { } problem)
        {
            Well(_setup, 53, 96, 534, 45);
            Caption(_setup, problem, 59, 96, 522, 45, 12, Amber);
        }

        Plate(_setup, 38, 290, 372, 161);
        OptionButton display = Choice("Display", 301);
        foreach (Vector2I r in FrontSettings.Resolutions)
        {
            display.AddItem($"{r.X} × {r.Y} window");
        }
        display.AddItem("Fullscreen");
        int at = Array.IndexOf(FrontSettings.Resolutions, FrontSettings.Resolution);
        display.Selected = FrontSettings.Fullscreen ? FrontSettings.Resolutions.Length : at >= 0 ? at : 3;
        display.ItemSelected += i =>
        {
            FrontSettings.Fullscreen = i == FrontSettings.Resolutions.Length;
            if (!FrontSettings.Fullscreen)
            {
                FrontSettings.Resolution = FrontSettings.Resolutions[i];
            }
            FrontSettings.ApplyWindow(GetWindow());
            FrontSettings.Save();
        };

        OptionButton opponent = Choice("Computer opponent", 350);
        opponent.AddItem("Original");
        opponent.AddItem("OpenSWR");
        opponent.Selected = FrontSettings.Opponent == OpenSWR.Sim.ComputerOpponent.OpenSWR ? 1 : 0;
        opponent.ItemSelected += i =>
        {
            FrontSettings.Opponent = i == 1 ? OpenSWR.Sim.ComputerOpponent.OpenSWR
                : OpenSWR.Sim.ComputerOpponent.Original;
            FrontSettings.Save();
        };

        Row("Computer chat", 399);
        Button chat = Toggle(_setup, "Computer chat", 294, 404, 97, 32);
        chat.ButtonPressed = FrontSettings.ComputerChat;
        chat.Toggled += on =>
        {
            FrontSettings.ComputerChat = on;
            FrontSettings.Save();
        };
        _rulesKey = KeyButton(_setup, "Game Rules", 429, 302, 159, 37, () => ShowRules(true), 16, Cyan);
        _changed = Caption(_rulesKey, "", 133, 10, 17, 17, 13, Black);
        _changed.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = Amber });
        _start = KeyButton(_setup, "Start", 429, 361, 159, 76, Start, 22, Amber);
        _start.Draw += () => _start.DrawColoredPolygon([new(120, 30), new(131, 38), new(120, 46)],
            _start.Disabled ? Colors.Gray : Amber);
    }

    void BuildRules()
    {
        Plate(_rules, 38, 166, 564, 285);
        Heading(_rules, "Game Rules");
        EventRow(CampaignEvent.NaturalDisasters, "Natural disasters");
        EventRow(CampaignEvent.ResourceDepletion, "Resource depletion");
        EventRow(CampaignEvent.ResourceDiscoveries, "Resource discoveries");
        EventRow(CampaignEvent.BountyHunters, "Bounty hunters");
        EventRow(CampaignEvent.RandomPrisonerEscapes, "Random prisoner escapes");
        UpdateBadge();
        _rulesStatus = Caption(_rules, "", 53, 372, 534, 22, 13, Cyan);
        KeyButton(_rules, "Restore Defaults", 53, 396, 138, 41, () =>
        {
            foreach (Button button in _events.Values)
            {
                button.ButtonPressed = true;
            }
        });
        KeyButton(_rules, "Cancel", 320, 396, 109, 41, () => ShowRules(false));
        KeyButton(_rules, "Apply", 439, 396, 148, 41, () =>
        {
            if (!FrontSettings.SaveEvents(_events.ToDictionary(p => p.Key, p => p.Value.ButtonPressed)))
            {
                _rulesStatus.Text = "Couldn't save game rules. Check settings.cfg and try again.";
                _rulesStatus.AddThemeColorOverride("font_color", Amber);
                return;
            }
            UpdateBadge();
            ShowRules(false);
        }, 17, Amber);
    }

    void EventRow(CampaignEvent option, string name)
    {
        int y = 201 + _events.Count * 34;
        Well(_rules, 53, y, 534, 31);
        Caption(_rules, name, 66, y, 372, 31, 15, Green, HorizontalAlignment.Left);
        _events.Add(option, Toggle(_rules, name, 456, y + 2, 120, 27));
    }

    void UpdateBadge()
    {
        int count = _events.Keys.Count(option => !FrontSettings.EventEnabled(option));
        _changed.Text = count.ToString();
        _changed.Visible = count > 0;
    }

    void ShowRules(bool show)
    {
        _setup.Visible = !show;
        _rules.Visible = show;
        if (show)
        {
            _rulesStatus.Text = "Applies to new campaigns only";
            _rulesStatus.AddThemeColorOverride("font_color", Cyan);
            foreach ((CampaignEvent option, Button button) in _events)
            {
                button.ButtonPressed = FrontSettings.EventEnabled(option);
            }
        }
        (show ? _events[CampaignEvent.NaturalDisasters] : _rulesKey).GrabFocus();
    }

    /// <summary>Escape discards edits on the rules panel.</summary>
    public override void _UnhandledInput(InputEvent input)
    {
        if (_rules.Visible && input.IsActionPressed("ui_cancel"))
        {
            ShowRules(false);
            GetViewport().SetInputAsHandled();
        }
    }

    void Row(string text, int y)
    {
        Well(_setup, 48, y, 352, 42);
        Caption(_setup, text, 61, y, 157, 42, 14, Green, HorizontalAlignment.Left);
    }

    OptionButton Choice(string text, int y)
    {
        Row(text, y);
        var button = new OptionButton { FitToLongestItem = false, TooltipText = text };
        Style(button, 14, Cyan);
        Place(_setup, button, 221, y + 5, 170, 32);
        return button;
    }

    static Button Toggle(Control parent, string name, int x, int y, int width, int height)
    {
        var button = new Button { ToggleMode = true, TooltipText = name, Text = "Off" };
        Style(button, 15, Amber);
        button.AddThemeColorOverride("font_pressed_color", Green);
        button.AddThemeColorOverride("font_hover_pressed_color", Green);
        button.AddThemeColorOverride("font_focus_color", Amber);
        button.Toggled += on => button.Text = on ? "On" : "Off";
        button.Draw += () =>
        {
            button.DrawRect(new Rect2(10, height / 2 - 6, 19, 12), Colors.Black);
            button.DrawRect(new Rect2(12, height / 2 - 4, 15, 8), button.ButtonPressed ? Green : Steel);
        };
        Place(parent, button, x, y, width, height);
        return button;
    }

    static Button KeyButton(Control parent, string text, int x, int y, int width, int height, Action action,
        int size = 14, Color? color = null)
    {
        var button = new Button { Text = text };
        Style(button, size, color ?? Colors.White);
        button.Pressed += action;
        Place(parent, button, x, y, width, height);
        return button;
    }

    static void Style(Button button, int size, Color text)
    {
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", text);
        button.AddThemeColorOverride("font_focus_color", text);
        button.AddThemeColorOverride("font_hover_color", Amber);
        button.AddThemeStyleboxOverride("normal", Bevel(new Color(0.17f, 0.2f, 0.24f)));
        button.AddThemeStyleboxOverride("hover", Bevel(Steel));
        button.AddThemeStyleboxOverride("pressed", Bevel(Black, inset: true));
        button.AddThemeStyleboxOverride("disabled", Bevel(new Color(0.16f, 0.16f, 0.16f)));
        var focus = new StyleBoxFlat { DrawCenter = false, BorderColor = Amber };
        focus.SetBorderWidthAll(1);
        button.AddThemeStyleboxOverride("focus", focus);
    }

    static StyleBoxFlat Bevel(Color fill, bool inset = false)
    {
        var box = new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = inset ? new Color(0.09f, 0.1f, 0.11f) : new Color(0.73f, 0.76f, 0.8f),
            ShadowColor = new Color(0, 0, 0, 0.85f),
            ShadowOffset = new Vector2(1, 2),
            ShadowSize = 2,
        };
        box.SetBorderWidthAll(1);
        box.SetContentMarginAll(4);
        return box;
    }

    static void Plate(Control parent, int x, int y, int width, int height) =>
        PanelAt(parent, x, y, width, height, Bevel(Steel));

    static void Well(Control parent, int x, int y, int width, int height) =>
        PanelAt(parent, x, y, width, height, Bevel(Black, inset: true));

    static void PanelAt(Control parent, int x, int y, int width, int height, StyleBoxFlat style)
    {
        var panel = new Panel();
        panel.AddThemeStyleboxOverride("panel", style);
        Place(parent, panel, x, y, width, height);
    }

    static void Heading(Control parent, string text)
    {
        Well(parent, 150, 168, 340, 28);
        Caption(parent, text, 150, 168, 340, 28, 16, Green);
    }

    static Label Caption(Control parent, string text, int x, int y, int width, int height, int size, Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            ClipText = true,
            AutowrapMode = height > 2 * size ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        Place(parent, label, x, y, width, height);
        label.Text = text;
        return label;
    }

    static void Place(Control parent, Control child, int x, int y, int width, int height)
    {
        parent.AddChild(child);
        child.Position = new Vector2(x, y);
        child.Size = new Vector2(width, height);
    }

    /// <summary>Catch partial installations before a missing resource leaves the player with a blank screen.</summary>
    static string? MissingFile(string dir) =>
        Array.Find([ "COMMON.DLL", "GOKRES.DLL", "REBDLOG.DLL", "TEXTCOMM.DLL", "TEXTSTRA.DLL",
            "ALSPRITE.DLL", "EMSPRITE.DLL", "TACTICAL.DLL", "TEXTTACT.DLL",
            Path.Combine("GData", "C3POACT.SPT"), Path.Combine("GData", "IMP22ACT.SPT") ],
            f => !File.Exists(Path.Combine(dir, f)));

    bool Check()
    {
        string dir = _path.Text.Trim();
        string? error = dir == "" ? "Choose your original game folder containing STRATEGY.DLL and GData."
            : !Directory.Exists(dir) ? "This folder does not exist."
            : !GameFiles.IsGameDir(dir) ? "STRATEGY.DLL is not in this folder."
            : !Directory.Exists(Path.Combine(dir, "GData")) ? "The GData folder is missing."
            : MissingFile(dir) is { } missing ? missing + " is missing from this folder."
            : null;
        if (error is null)
        {
            try
            {
                OpenSWR.Data.Dat.GameDefinitions.Load(dir);
            }
            catch (Exception ex)
                when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                error = "The game data cannot be read: " + ex.Message;
            }
        }

        _status.Text = error ?? "Game files found.";
        _status.TooltipText = _status.Text;
        _status.MouseFilter = MouseFilterEnum.Pass;
        _status.AddThemeColorOverride("font_color", error is null ? Green : new Color(1, 0.56f, 0.5f));
        _start.Disabled = error is not null;
        return error is null;
    }

    void Start()
    {
        if (!Check())
        {
            return;
        }

        string dir = _path.Text.Trim();
        GameFiles.RememberGameDir(dir);
        Started?.Invoke(dir);
    }
}
