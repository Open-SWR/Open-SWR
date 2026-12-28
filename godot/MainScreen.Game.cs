using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>Strategy screen part: saving, loading, game start, side frames and controllers.</summary>
public partial class MainScreen
{
    /// <summary>Saves the game to a file; true on success.</summary>
    public bool SaveTo(string file)
    {
        LastSaveError = null;
        string path = ProjectSettings.GlobalizePath(file);
        string tmp = path + ".tmp";
        if (_fault is not null)
        {
            _message = LastSaveError = "the game stopped on an error";
            UpdateStatus();
            return false;
        }
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            _game!.Windows.Clear();
            // The window descriptors.
            _game.Windows.AddRange(Windows.Snapshot());
            // The old save stays until the new one is complete (a refused save or a crash mid-write keeps it)
            // gzip: the JSON compresses ~13 x ; SaveGame.Load reads both forms.
            using (System.IO.FileStream file_ = System.IO.File.Create(tmp))
            {
                using (var stream = new System.IO.Compression.GZipStream(file_,
                    System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                {
                    SaveGame.Save(_game!, stream);
                }

                // On disk before the rename replaces the old save (a power loss must not leave an empty save).
                file_.Flush(true);
            }

            System.IO.File.Move(tmp, path, true);
            _message = $"saved day {_game!.Day} to {file}";
            UpdateStatus();
            return true;
        }
        // Any failure keeps the old save and removes the temp file.
        catch (System.Exception ex) when (ex is not System.OutOfMemoryException)
        {
            _message = "save failed: " + ex.Message;
            LastSaveError = ex.Message;
            try
            { System.IO.File.Delete(tmp); }
            catch (System.Exception d)
                when (d is System.IO.IOException or System.UnauthorizedAccessException)
            { }
        }
        UpdateStatus();
        return false;
    }

    /// <summary>Loads a game from a file; true on success.</summary>
    public bool LoadFrom(string file)
    {
        string path = ProjectSettings.GlobalizePath(file);
        GameState game;
        try
        {
            using System.IO.FileStream stream = System.IO.File.OpenRead(path);
            game = SaveGame.Load(stream, _definitions!);
        }
        catch (System.Exception ex)
            when (ex is System.IO.IOException or System.UnauthorizedAccessException or System.IO.InvalidDataException)
        {
            _message = ex is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException
                ? $"no save at {file}" : "load failed: " + ex.Message;
            // No status line without a game.
            if (_game is null)
            {
                _info.Text = _message;
            }

            UpdateStatus();
            return false;
        }
        // The mode shown before the load (a fresh screen: 128).
        int shown = _filter;
        Only(null);
        Windows.Clear();
        ShowSide(game.Settings.PlayerSide == SimOwner.Alliance ? 0 : 1, start: false);
        AttachControllers(game);
        StartGameLog(game, loaded: true);
        _game = game;
        _fault = null;
        AttachAdvisor(game, newGame: false);
        // Screen entry.
        PickMusic();
        _galaxySize = game.Settings.GalaxySize;
        _auto = false;
        _speed = game.Sides[game.Settings.PlayerSide].Speed switch
        {
            SpeedLevel.SlowestTicks => SpeedLevel.Slowest,
            SpeedLevel.FastTicks => SpeedLevel.Fast,
            SpeedLevel.FastestTicks => SpeedLevel.Fastest,
            _ => SpeedLevel.Normal,
            // The saved ticks per day.
        };
        // The saved messages come with the game.
        _log = new Messages(game, game.Settings.PlayerSide, _map.DisplayName, VoicePick);
        LightMessageButtons();
        _map.Side = game.Settings.PlayerSide;
        _map.Selected = null;
        _map.Game = game;
        // The saved filter mode alone: the one-system modes come back with an empty list and no title;
        // 601 once when it differs from the mode shown before the load and is not 128. ShowSide has reset the map to
        // 128 already, so an equal mode is re-applied silently (Inferred: the original screen keeps what it shows).
        if (game.FilterMode != MapFilter.Off)
        {
            SetFilter(game.FilterMode, sound: MapFilter.LoadSound(shown, game.FilterMode));
        }
        // openswr: the legend starts collapsed into its button.
        HideLegend();
        // The saved windows, silently.
        Windows.Reopen(game.Windows, ReopenWindow);
        _message = $"loaded day {game.Day} from {file}";
        UpdateStatus();
        return true;
    }

    void ShowSide(int side, bool start = true)
    {
        _side = side;
        (Texture2D? texture, Rect2I viewport) = Frame(Frames[side].Bitmap);
        _frame.Texture = texture;
        // Upscaled frames still cover 640 x 480.
        _frame.Scale = LogicalSize / texture.GetSize();
        _clip.Position = viewport.Position;
        _clip.Size = viewport.Size;
        // Galaxy bitmap 1:1 at the side's origin under the frame.
        _map.Position = Frames[side].Origin - _clip.Position;
        // A load re-applies the saved mode afterwards (LoadFrom).
        SetFilter(MapFilter.Off);
        BuildFrame();
        if (start)
        {
            StartGame();
        }
    }

    /// <summary>
    /// Single player: the player's side gets a human controller, the other side the computer controller the settings
    /// choose (the original AI or the OpenSWR AI). Saves with controllers bring their own.
    /// </summary>
    void AttachControllers(GameState game)
    {
        if (game.Controllers.Count == 0)
        {
            SimOwner player = game.Settings.PlayerSide;
            SimOwner computer = player == SimOwner.Alliance ? SimOwner.Empire : SimOwner.Alliance;
            game.Controllers[player] = new OpenSWR.Sim.Ai.HumanController(player);
            game.Controllers[computer] = game.Settings.Opponent switch
            {
                ComputerOpponent.OpenSWR => new OpenSWR.Sim.Ai.OpenSWRController(computer),
                _ => new OpenSWR.Sim.Ai.ComputerController(computer),
            };
        }
        // Battle window.
        foreach (HumanController c in game.Controllers.Values.OfType<OpenSWR.Sim.Ai.HumanController>())
        {
            c.AskBattles = true;
        }
        // Battle reports waiting for their window; each is removed when its window opens.
        game.BattleTrace = [];
        CloseWindow();
        _events.Clear();
        _movie?.QueueFree();
        _movie = null;
        _waitingStrikes.Clear();
        CloseWait();
        // A load from the options opened in a tactical battle (Load stays enabled there).
        _tactical?.QueueFree();
        _tactical = null;
        // A targeting state or a strike window of the old game must not act on the new one.
        EndTargeting();
        _battleUnits = [];
        foreach (StrikeResultWindow? w in _strikeWindows.ToList())
        {
            w.QueueFree();
        }

        _strikeWindows.Clear();
        // Ship names (planner 14).
        foreach (ComputerController c in game.Controllers.Values.OfType<OpenSWR.Sim.Ai.ComputerController>())
        {
            c.Strings = _map.Text;
        }

        foreach (OpenSWRController c in game.Controllers.Values.OfType<OpenSWR.Sim.Ai.OpenSWRController>())
        {
            // System names and its chat lines (new game and load; chat off: none).
            (c.Names, c.Taunts) = (_map.DisplayName, FrontSettings.ComputerChat ? LoadTaunts() : null);
        }
    }

    /// <summary>
    /// The OpenSWR AI's chat lines (<see cref="TauntFile"/>, read on every attach so edits apply to the next game);
    /// missing or malformed: a warning and no chat lines.
    /// </summary>
    static OpenSWR.Sim.Ai.OpenSWRTaunts? LoadTaunts()
    {
        if (!FileAccess.FileExists(TauntFile))
        {
            GD.PushWarning($"{TauntFile} is missing: the OpenSWR AI sends no chat lines.");
            return null;
        }
        try
        {
            return OpenSWR.Sim.Ai.OpenSWRTaunts.Parse(FileAccess.GetFileAsString(TauntFile));
        }
        catch (System.IO.InvalidDataException e)
        {
            GD.PushWarning($"{TauntFile}: {e.Message} The OpenSWR AI sends no chat lines.");
            return null;
        }
    }

    void CloseWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.Closed = null;
        _window.QueueFree();
        _window = null;
    }

    // Random seed in [1, 2147483646]. The original derives it from the C runtime rand(), seeded by time.
    void StartGame(GameSettings? settings = null)
    {
        // Env OPENSWR_DEMO_SEED: a fixed seed for headless renders; env OPENSWR_DEMO_OPPONENT=openswr: the OpenSWR AI
        // as the opponent.
        if (!int.TryParse(System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_SEED"), out int fixedSeed))
        {
            fixedSeed = 0;
        }

        ComputerOpponent opponent = System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_OPPONENT") == "openswr"
            ? ComputerOpponent.OpenSWR : FrontSettings.Opponent;
        settings ??= new GameSettings(_side == 0 ? SimOwner.Alliance : SimOwner.Empire, _galaxySize, Difficulty: 1,
            VictoryFlag: 0, fixedSeed > 0 ? fixedSeed : (int)GD.RandRange(1, 2147483646), Opponent: opponent);
        settings = settings with
        {
            NoNaturalDisasters = !FrontSettings.EventEnabled(CampaignEvent.NaturalDisasters),
            NoResourceDepletion = !FrontSettings.EventEnabled(CampaignEvent.ResourceDepletion),
            NoResourceDiscoveries = !FrontSettings.EventEnabled(CampaignEvent.ResourceDiscoveries),
            NoBountyHunters = !FrontSettings.EventEnabled(CampaignEvent.BountyHunters),
            NoRandomPrisonerEscapes = !FrontSettings.EventEnabled(CampaignEvent.RandomPrisonerEscapes)
        };
        SimOwner side = settings.PlayerSide;
        int seed = settings.Seed;
        _galaxySize = settings.GalaxySize;
        GameState game = NewGame.Create(settings, _definitions!);
        AttachControllers(game);
        StartGameLog(game, loaded: false);
        _game = game;
        _fault = null;
        AttachAdvisor(game, newGame: true);
        // Game start before the first tick: both controllers, then the music pick.
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        PickMusic();
        _log = new Messages(game, side, _map.DisplayName, VoicePick);
        LightMessageButtons();
        Only(null);
        Windows.Clear();
        _auto = false;
        // Game start, sent as the speed command (60 ticks per day).
        _speed = SpeedLevel.Normal;
        _map.Side = side;
        SendSpeed();
        _message = $"new game, galaxy size {_galaxySize} ({game.Systems.Count} systems), seed {seed}";
        _map.Selected = null;
        _map.Game = game;
        // openswr choice: a new game opens on the Loyalty filter (original: the plain map).
        SetFilter(FilterModes.PopularSupportVariant, sound: false);
        // openswr: the legend starts collapsed into its button.
        HideLegend();
        _info.Text = Help;
        UpdateStatus();
    }

    (Texture2D, Rect2I) Frame(ushort bitmap)
    {
        if (_frames.TryGetValue(bitmap, out (Texture2D Texture, Rect2I Viewport) cached))
        {
            return cached;
        }

        Image image = GameFiles.LoadBitmap(_gameDir, "STRATEGY.DLL", bitmap);
        image.Convert(Image.Format.Rgba8);
        Rect2I viewport = BlueRegion(image, new Vector2I(image.GetWidth() / 2, image.GetHeight() / 3));
        for (int y = 0; y < image.GetHeight(); y++)
        {
            for (int x = 0; x < image.GetWidth(); x++)
            {
                if (IsKey(image.GetPixel(x, y)))
                {
                    image.SetPixel(x, y, Colors.Transparent);
                }
            }
        }

        var texture = ImageTexture.CreateFromImage(image);
        DrawLog.Register(texture, "STRATEGY.DLL", bitmap, image.GetSize(), Assets.ColourKey);
        return _frames[bitmap] = (texture, viewport);
    }

    static bool IsKey(Color c) => c.R8 == 0 && c.G8 == 0 && c.B8 == 255;

    // Bounding box of the colour-key area connected to `start` (4-neighbour flood fill).
    static Rect2I BlueRegion(Image image, Vector2I start)
    {
        int w = image.GetWidth();
        int h = image.GetHeight();
        bool[] seen = new bool[w * h];
        var stack = new Stack<Vector2I>([start]);
        Vector2I min = start;
        Vector2I max = start;
        while (stack.Count > 0)
        {
            Vector2I p = stack.Pop();
            if (p.X < 0 || p.Y < 0 || p.X >= w || p.Y >= h || seen[p.Y * w + p.X] || !IsKey(image.GetPixelv(p)))
            {
                continue;
            }

            seen[p.Y * w + p.X] = true;
            min = new Vector2I(Mathf.Min(min.X, p.X), Mathf.Min(min.Y, p.Y));
            max = new Vector2I(Mathf.Max(max.X, p.X), Mathf.Max(max.Y, p.Y));
            stack.Push(p + Vector2I.Right);
            stack.Push(p + Vector2I.Left);
            stack.Push(p + Vector2I.Down);
            stack.Push(p + Vector2I.Up);
        }
        return new Rect2I(min, max - min + Vector2I.One);
    }
}
