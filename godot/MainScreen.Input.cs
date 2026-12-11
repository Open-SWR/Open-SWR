using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenSWR.Sim;

/// <summary>Strategy screen part: map clicks, fleet moves, status line, zoom outlines and keyboard input.</summary>
public partial class MainScreen
{
    static IEnumerable<GameObject> All(GameObject o) => o.Contents.SelectMany(c => All(c).Prepend(c));

    /// <summary>Hides the research panel (openswr extra) unless it is <paramref name="keep"/>.</summary>
    void Only(Control? keep)
    {
        if (keep != _research)
        {
            _research.Visible = false;
        }
    }

    void UpdateStatus()
    {
        if (_game is null)
        {
            return;
        }

        string state = _game.GameOver ? $"GAME OVER: {_game.Winner} wins" : _auto ? "auto" : "paused";
        string selected = _map.Selected is { } f
            ? $"   selected: fleet {f.Id} at {f.System?.Definition.Common.Index} (click a destination)" : "";
        _status.Text = $"{Frames[_side].Side}   day {_game.Day}   {state}{selected}   {_message}";
        UpdateTopBar();
    }

    /// <summary>Own fleets with capital ships in the system (key order), the selectable ones.</summary>
    List<Fleet> OwnFleets(StarSystem s) =>
        [.. s.Contents.OfType<Fleet>().Where(f => f.Owner == _map.Side && f.Usable
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type)))];

    /// <summary>Click on a system: its sector window.</summary>
    void Click(StarSystem target)
    {
        if (_game is null || _game.GameOver)
        {
            return;
        }

        OpenSectorOf(target);
        UpdateStatus();
    }

    /// <summary>
    /// Move order: move command (targets [(fleet, object mode)], ArgRef = the destination system), submitted to the
    /// clock's pending list like a player order; it runs when the queues are empty, i.e. at once here.
    /// </summary>
    void Move(Fleet fleet, StarSystem target)
    {
        // The command, then its order events (the travel starts there).
        OrderResult? result = Submit(new Command(CommandType.Move, _map.Side)
        {
            Targets = [(fleet, GroupMode.Object)],
            ArgRef = target
        });
        _message = result is { Success: true } ? $"fleet {fleet.Id} en route, ETA day {fleet.Eta}"
            : $"order refused ({result?.Category}, {result?.Code})";
        UpdateStatus();
    }

    void OpenResearch()
    {
        Only(_research);
        _research.Open(_game!, _map.Side, _map.DisplayName);
    }

    /// <summary>The message window on the All tab (F6, Alt+Y, env OPENSWR_DEMO_LOG=1).</summary>
    void OpenLog() => OpenMessages(MessageTab.All);

    /// <summary>
    /// Zoom animation from <paramref name="from"/> to <paramref name="to"/> (logical rects), then
    /// <paramref name="then"/>; a running one ends first. Env OPENSWR_DEMO_ZOOM=&lt;step 1-4&gt; holds the outline on
    /// that step (renders).
    /// </summary>
    internal void Zoom(Rect2 from, Rect2 to, System.Action then)
    {
        _zoom?.Finish();
        static Rect2I I(Rect2 r) => new((int)r.Position.X, (int)r.Position.Y, (int)r.Size.X, (int)r.Size.Y);
        var z = new ZoomOutline(I(from), I(to));
        z.Then = () => { if (_zoom == z) { _zoom = null; } then(); };
        if (int.TryParse(System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_ZOOM"), out int hold))
        {
            z.Hold = hold;
        }

        _zoom = z;
        GetNode("Hud").AddChild(z);
    }

    /// <summary>Handles key and mouse input for the main screen.</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        // The strategy screen ignores input while the outline runs.
        if (_zoom is not null)
        {
            return;
        }
        // The movie takes its own keys; Esc does nothing; the tactical screen takes its own (it has no Esc exit).
        if (_gameDir == "" || _movie is not null || _tactical is not null)
        {
            return;
        }

        if (ModalInput(e) || KeyInput(e))
        {
            return;
        }

        ScreenInput(e);
    }

    /// <summary>
    /// Input taken by what sits in front of the screen: the newest strike window, a battle window, an open menu, a
    /// pending target choice. True = consumed.
    /// </summary>
    bool ModalInput(InputEvent e)
    {
        if (_window is null && NewestStrike is not null && Windows.Focused is null
            && e is InputEventKey
            {
                Pressed: true,
                Keycode: Key.Escape or Key.Enter or Key.KpEnter or Key.Left or Key.Right
            } strikeKey)
        {
            // The newest modeless strike window takes its keys. shortcut: it counts as focused while no object window
            // is, and the newest counts as the last focused (keys go to the last focused window); give the strike
            // windows a place in the window manager's focus if that ever matters.
            NewestStrike.HandleKey(strikeKey.Keycode);
            return true;
        }
        // The strategy screen waits behind a battle window.
        if (_window is not null)
        {
            if (e is InputEventKey { Pressed: true } windowKey)
            {
                _window.HandleKey(windowKey.Keycode);
            }

            return true;
        }
        if (_menu is not null)
        {
            if (e is InputEventKey { Pressed: true } menuKey)
            {
                _menu.HandleKey(menuKey.Keycode);
            }

            return true;
        }

        return _pending is not null && TargetingInput(e);
    }

    /// <summary>
    /// Keys of the accelerator table, the windows, the frame and the research panel. True = consumed.
    /// </summary>
    bool KeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } mod && (mod.CtrlPressed || mod.AltPressed))
        {
            // Ctrl / Alt keys: only the accelerator table's entries act, matched exactly (AltGr matches no Alt
            // entry; Ctrl+S matches and does nothing); no other Ctrl / Alt key reaches the screen's keys below.
            if (Accelerator(mod) is null)
            {
                return true;
            }

            if (mod.AltPressed && mod.Keycode is >= Key.Key1 and <= Key.Key9)
            {
                // Alt+1 ... Alt+9.
                if (_game is not null)
                {
                    SetFilter(FilterPicker.AltModes[mod.Keycode - Key.Key1]);
                }

                return true;
            }
            if (!WindowKey(mod) && !mod.Echo)
            {
                FrameKey(mod);
            }

            return true;
        }
        if (e is InputEventKey { Pressed: true } focusKey && WindowKey(focusKey))
        {
            return true;
        }

        if (e is InputEventKey { Pressed: true, Echo: false } frameKey && FrameKey(frameKey))
        {
            return true;
        }

        if (e is InputEventKey { Pressed: true } key && _research.HandleKey(key.Keycode))
        {
            _map.Refresh();
            return true;
        }

        return false;
    }

    /// <summary>Mouse clicks on the map and the advisors, and the screen's own keys.</summary>
    void ScreenInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left
            } when (_clip.GetGlobalRect().HasPoint(GetViewport().GetMousePosition())
                ? _map.SectorSystemAt() : null) is { } clicked:
                // Anywhere in a sector's box opens its sector window (openswr: single systems are not click targets).
                Click(clicked);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } adv when _game is not null
                && (AdvisorRect(0).HasPoint(adv.Position) || AdvisorRect(1).HasPoint(adv.Position)):
                // Advisor hotspot click.
                OpenMessages(MessageTab.All);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.R } when _game is not null:
                OpenResearch();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape } when OptionsRequested is not null:
                RequestOptions();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Space }:
                NextDay();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.A }:
                // Pause / run at the chosen speed.
                SetSpeed(_auto ? SpeedLevel.Paused : _speed);
                break;
            case InputEventMouseButton
            {
                Pressed: false,
                ButtonIndex: MouseButton.Right
            } up when _game is { GameOver: false }:
                // Right button up: advisor and speed menus.
                RightClick(up.Position);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.S }:
                // A new game: never on a stray key.
                Assets.Confirm(GetNode("Hud"), "Start a new game as the other side?",
                    () => ShowSide((_side + 1) % Frames.Length));
                break;
            case InputEventKey { Pressed: true, Keycode: Key.N }:
                Assets.Confirm(GetNode("Hud"), "Start a new game?", () => StartGame());
                break;
            case InputEventKey { Pressed: true, Keycode: Key.G }:
                Assets.Confirm(GetNode("Hud"), "Change the galaxy size and start a new game?",
                    () => { _galaxySize = _galaxySize % 3 + 1; StartGame(); });
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Tab }:
                _map.ShowSectors = !_map.ShowSectors;
                break;
            case InputEventKey { Pressed: true, Keycode: Key.F5, ShiftPressed: true } when _game is not null:
                SaveTo(QuickSave);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.F9, ShiftPressed: true }:
                LoadFrom(QuickSave);
                break;
        }
    }
}
