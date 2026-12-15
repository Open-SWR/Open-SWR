using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// Strategy main screen. Side frame bitmap (STRATEGY.DLL 900 / 901) drawn over the galaxy map;
/// pure blue (0,0,255) in the frame is a colour key and shows the map through. Runs a new game: days advance on demand
/// or automatically (until game over), the player's fleets take move orders (the move command, the replays' path).
/// Battles: the battle request window (answer = the human side's decision float) holds the clock, then the post-battle
/// report; the selected fleet bombards (B) or assaults (V) its system and the result window opens.
/// </summary>
public partial class MainScreen : Node2D
{
    static readonly Vector2 LogicalSize = new(640, 480);
    const string Help =
        "Space: next day   A: run / pause (speed: right click the speed box, Alt+= / Alt+-)   Click a system: sector "
        + "window   Double click an icon: system window   Right click in a window: object menu   Drag: move (Ctrl: "
        + "confirmed)   "
        + "F1-F7: frame buttons (finders, messages, encyclopedia)   R: research   Alt+W: close windows   Ctrl+Tab: "
            + "next window   N: new game   G: galaxy size   S: side   Shift+F5 / Shift+F9: quick save / load   "
            + "Alt+1-9: map filters   Tab: sectors";
    const string QuickSave = "user://saves/quick.json";

    // Frame bitmaps per side (STRATEGY.DLL 900 Alliance, 901 Empire; verified). Galaxy bitmap origin and map rect per
    // side.
    static readonly (string Side, ushort Bitmap, Vector2 Origin, Rect2 MapRect)[] Frames =
        [("Alliance", StrategyBitmaps.FrameAlliance, new(21, 25), new(55, 40, 485, 350)),
            ("Empire", StrategyBitmaps.FrameEmpire, new(84, 27), new(120, 40, 480, 355))];

    /// <summary>
    /// Original game folder. Empty = OPENSWR_GAME_DIR, then the folder remembered in user://settings.cfg, else ask.
    /// </summary>
    [Export] public string GameDir { get; set; } = "";

    /// <summary>
    /// For headless renders (or env OPENSWR_DEMO_DAYS): after the start, order the first own fleet to the nearest other
    /// own system, run this many days, show the destination's details.
    /// </summary>
    [Export] public int DemoDays { get; set; }

    /// <summary>
    /// Set before entering the tree: start a new game with these settings (the main menu's), else the debug default.
    /// </summary>
    public GameSettings? Settings { get; set; }
    /// <summary>Set before entering the tree: load this save instead of starting a game.</summary>
    public string? LoadPath { get; set; }
    /// <summary>Esc with nothing selected opens the options screen (set by the front end).</summary>
    public System.Action? OptionsRequested { get; set; }
    /// <summary>The game has ended: play this end movie, then the main menu (set by the front end).</summary>
    public System.Action<string>? GameEnded { get; set; }
    /// <summary>The game being played, or null before one starts.</summary>
    public GameState? Game => _game;

    readonly Dictionary<ushort, (Texture2D Texture, Rect2I Viewport)> _frames = [];
    string _gameDir = "";
    int _side;
    int _galaxySize = 1;
    GameDefinitions? _definitions;
    GalaxyMap _map = null!;
    Control _clip = null!;
    Sprite2D _frame = null!;
    Label _info = null!;
    Label _status = null!;
    ResearchPanel _research = null!;
    Messages? _log;
    GameState? _game;
    bool _auto;
    // An exception from the clock: the run stops and saving is refused (the step was left half done).
    string? _fault;
    double _autoTimer;
    BattleWindow? _window;
    // kind-6 messages waiting for their movie.
    readonly Queue<GameMessage> _events = new();
    MoviePlayer? _movie;
    int _targetDay;
    List<GameObject> _battleUnits = [];
    string _message = "";
    GameMenu? _menu;
    // Targeting state: the command waiting for its target.
    (int Id, List<(GameObject Object, GroupMode Mode)> Selection)? _pending;

    /// <summary>Builds the controls of the main screen when it enters the scene tree.</summary>
    public override void _Ready()
    {
        if (DemoDays == 0
            && int.TryParse(System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_DAYS"),
            out int days))
        {
            DemoDays = days;
        }

        if (DemoDays == 0 && System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_BATTLE") is { Length: > 0 })
        {
            DemoDays = 1;
        }

        if (DemoDays == 0 && System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_TACTICAL") is { Length: > 0 })
        {
            DemoDays = 1;
        }

        _map = GetNode<GalaxyMap>("Clip/Map");
        _clip = GetNode<Control>("Clip");
        _frame = GetNode<Sprite2D>("Frame");
        _info = GetNode<Label>("Hud/Info");
        _status = GetNode<Label>("Hud/Status");
        _title = new Control { Size = LogicalSize, MouseFilter = Control.MouseFilterEnum.Ignore };
        _title.Draw += DrawFilterTitle;
        GetNode("Hud").AddChild(_title);
        BuildWindowLayer();
        _research = new ResearchPanel { Position = new Vector2(372, 40), Size = new Vector2(264, 356) };
        GetNode("Hud").AddChild(_research);
        _map.HoverChanged += () => _info.Text = _map.HoverText ?? Help;
        _map.Covered = () =>
        {
            Vector2 at = GetViewport().GetMousePosition();
            return Windows.WindowAt(at) is not null || _legend is { Visible: true } l && l.GetGlobalRect().HasPoint(at);
        };

        GameFiles.Locate(this, GameDir, dir =>
        {
            if (Assets.GameDir == "")
            {
                Assets.GameDir = dir;
            }

            GameCursors.Install(this);
            try
            { _definitions = GameFiles.Definitions(dir); }
            catch (OpenSWR.Data.Mods.ModLoadException e)
            {
                // No game with a refused mod set.
                _info.Text = $"Mods not loaded: {System.Environment.NewLine}{e.Message}";
                // _gameDir stays empty: no input reaches a game without definitions.
                return;
            }
            _gameDir = dir;
            _map.Load(dir, _definitions);
            if (LoadPath is not null)
            {
                ShowSide(0, start: false);
                LoadFrom(LoadPath);
            }
            else
            {
                // Env: Empire for headless renders.
                ShowSide(Settings?.PlayerSide == SimOwner.Empire
                    || System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_SIDE") == "E" ? 1 : 0, start: false);
                StartGame(Settings);
            }
            if (DemoDays > 0)
            {
                Demo();
            }
        }, status => _info.Text = status);
    }

    /// <summary>Advances the main screen each frame.</summary>
    public override void _Process(double delta)
    {
        // Event movies do not stop it.
        if (_auto && _game is not null && _window is null)
        {
            _autoTimer += delta;
            if (_autoTimer >= DayInterval)
            {
                _autoTimer = 0;
                NextDay();
            }
        }
        // After the frame's clock work and messages.
        AdvisorFrame(delta);
    }

    /// <summary>
    /// Runs the clock to the next day (events, timers and the submitted commands), then refreshes the screen.
    /// </summary>
    void NextDay()
    {
        if (_game is null || _game.GameOver || _window is not null || _tactical is not null || _fault is not null)
        {
            return;
        }

        _targetDay = _game.Day + 1;
        Run();
    }

    /// <summary>
    /// Steps the clock towards the target day. A battle report or a battle request (host waiting) opens its window
    /// and stops here; closing the window resumes the run. The clock stays stopped from the battle start until its
    /// report is closed (host states 5-11): the report of a battle comes before the next battle's request, and nothing
    /// steps the clock while a battle window is open. Before a battle window the messages so far are built and an event
    /// movie handed out first; while one plays or waits no battle window opens, so the movie comes first; the run
    /// resumes after the last movie. Every hosted battle opens its report. openswr deviation: also when the original
    /// would build none and wait for ever).
    /// </summary>
    void Run()
    {
        GameState game = _game!;
        while (true)
        {
            if (game.BattleTrace!.Count > 0)
            {
                if (EventFirst())
                {
                    return;
                }

                BattleReport report = game.BattleTrace[0];
                game.BattleTrace.RemoveAt(0);
                OpenReport(report);
                return;
            }
            if (game.HostedBattle is { } battle
                && game.Controllers.GetValueOrDefault(_map.Side)
                is OpenSWR.Sim.Ai.HumanController { BattleAnswer: null })
            {
                if (!EventFirst())
                {
                    OpenBattleRequest(battle);
                }

                return;
            }
            if (game.Tactical is { Done: false } tactical)
            {
                if (!MovieBusy)
                {
                    OpenTactical(tactical);
                }

                return;
            }
            // A pending battle is hosted first.
            if (game.Day >= _targetDay && game.HostedBattle is null || game.GameOver)
            {
                break;
            }

            try
            { game.Clock.Step(game); }
            catch (System.Exception ex) when (ex is not System.OutOfMemoryException)
            {
                Fault(ex);
                return;
            }
        }
        if (game.GameOver)
        {
            _auto = false;
        }

        try
        {
            // The day's messages; the newest two titles also in the status line until the next day.
            List<GameMessage> added = Deliver();
            _message = string.Join("; ", added.TakeLast(2).Select(MessageFormat.Title));
            _map.Refresh();
            _research.Refresh();
            Windows.Refresh();
            UpdateStatus();
            PlayEvent();
        }
        catch (System.Exception ex) when (ex is not System.OutOfMemoryException)
        {
            Fault(ex);
        }
    }

    /// <summary>
    /// Stops the game after an unexpected error: the clock and auto-advance stop, saving is refused until a game is
    /// loaded, and the player is told.
    /// </summary>
    internal void Fault(System.Exception ex)
    {
        _fault = ex.Message;
        _auto = false;
        GD.PushError(ex.ToString());
        Assets.Confirm(GetNode("Hud"), "The game hit an error and stopped: " + ex.Message
            + "\nSaving is disabled; load a saved game.", () => { });
        UpdateStatus();
    }

    /// <summary>
    /// Kind-6 events: one at a time, a full-screen movie of the scene (message subject) with the body as
    /// caption; it ends at the movie end, on any key except Esc or on the caption button. The clock, auto-advance, the
    /// advisor and the message building run on; the movie layer takes every mouse event and key
    /// (<see cref="MoviePlayer.Swallow"/>). Battle and strike windows wait for the last queued movie
    /// (<see cref="MovieBusy"/>); an end post during the movie waits for it (<see cref="EndGame"/>).
    /// </summary>
    void PlayEvent()
    {
        if (_movie is not null || !_events.TryDequeue(out GameMessage? m))
        {
            return;
        }

        if (!Messages.EventMovies.TryGetValue(m.Subject, out string? file))
        {
            PlayEvent();
            return;
        }
        _movie = new MoviePlayer
        {
            File = file,
            Caption = MessageFormat.Body(m),
            Swallow = true,
            Finished = () => Callable.From(() =>
            {
                _movie?.QueueFree();
                _movie = null;
                if (_endPending)
                {
                    // Later event movies are dropped.
                    _events.Clear();
                    EndGame();
                    return;
                }
                // Main-screen message after an event movie: the music is picked again.
                PickMusic();
                PlayEvent();
                if (MovieBusy)
                {
                    return;
                }
                // Strikes held back by the movie.
                foreach (GameMessage? strike in _waitingStrikes.ToList())
                {
                    OpenStrike(strike);
                }

                _waitingStrikes.Clear();
                // A battle window held back by the movie.
                if (_window is null && _tactical is null && _game is { GameOver: false })
                {
                    Run();
                }
            }).CallDeferred(),
        };
        _music?.Stop();
        GetNode("Hud").AddChild(_movie);
    }

    /// <summary>
    /// Manager tick before a battle window: the messages built so far delivered, the first queued event movie
    /// handed out; true while a movie plays or waits (the battle window then opens after the last one).
    /// </summary>
    bool EventFirst()
    {
        Deliver();
        PlayEvent();
        return MovieBusy;
    }

    /// <summary>An event movie plays or waits in the queue.</summary>
    bool MovieBusy => _movie is not null || _events.Count > 0;
    // Strike messages held back by an event movie.
    readonly List<GameMessage> _waitingStrikes = [];

    BattleWaitWindow? _wait;

    TacticalScreen? _tactical;
    /// <summary>The open strike windows, oldest first: each modeless, the clock keeps running.</summary>
    readonly List<StrikeResultWindow> _strikeWindows = [];
    ZoomOutline? _zoom;

    /// <summary>
    /// Reason of the last failed <see cref="SaveTo"/> (the options screen shows it; the status line is hidden behind
    /// it).
    /// </summary>
    public static string? LastSaveError { get; private set; }

    const string TauntFile = "res://Data/openswr-taunts.json";
}
