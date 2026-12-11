using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OpenSWR.Data;
using OpenSWR.Data.Advisor;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// The advisor on the strategy screen: two sprite displays per side with their idle commands,
/// the side's script (C3POACT / IMP22ACT) played through the runtime (<see cref="Advisor"/>), post-action commands
/// (guided UI steps of the briefing, the side's overview page), the briefing input hooks. The runtime ticks once per
/// frame after the frame's clock work and message building. Env OPENSWR_DEMO_ADVISOR = refuse | idle | tips | menu |
/// build (render checks); OPENSWR_DEMO_BRIEFING=1 plays the briefing from the install's renamed DLL.
/// </summary>
public partial class MainScreen
{
    // Hotspot rects per side (main and secondary hotspot ids), see AdvisorRect.
    const ushort MainIdle = AdvisorRcData.MainIdle;
    const ushort SecondaryEnd = AdvisorRcData.SecondaryEnd;
    // Module number of the briefing DLL (ALBRIEF / EMBRIEF) in a clip's voice module.
    const ushort BriefingModule = 13;

    // Sprite DLLs by path, read once: every new game or load reuses their decoded textures.
    static readonly Dictionary<string, AdvisorSprites> SpriteCache = [];
    Advisor? _advisor;
    AdvisorSprites? _sprites;
    AdvisorSprites? _briefing;
    Dictionary<uint, SptAction> _script = [];
    AdvisorDisplay? _advMain;
    AdvisorDisplay? _advSecondary;
    // Briefing input hooks (briefing action start ... step 13; original: from step 12).
    bool _hooks;

    /// <summary>
    /// The human controller's advisor for this screen: kept when the game brings one (a save), else a new one: a new
    /// game pre-requests the briefing when ALBRIEF.DLL / EMBRIEF.DLL exists (else no briefing is requested), a loaded
    /// game without advisor state gets none. Then the displays and the script of the player's side.
    /// </summary>
    void AttachAdvisor(GameState game, bool newGame)
    {
        SimOwner side = game.Settings.PlayerSide;
        bool one = side == SimOwner.Alliance;
        _sprites = Sprites(Path.Combine(_gameDir, one ? "ALSPRITE.DLL" : "EMSPRITE.DLL"));
        if (DrawLog.On)
        {
            _sprites.Module = one ? "ALSPRITE.DLL" : "EMSPRITE.DLL";
        }

        string brief = Path.Combine(_gameDir, one ? "ALBRIEF.DLL" : "EMBRIEF.DLL");
        // Env OPENSWR_DEMO_BRIEFING=1 (render check): the install's renamed copy (ALBRIEF.DLL.bak, 1.02 mod) stands in
        // for the DLL.
        if (!File.Exists(brief) && System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_BRIEFING") == "1"
            && File.Exists(brief + ".bak"))
        {
            brief += ".bak";
        }

        _briefing = File.Exists(brief) ? Sprites(brief) : null;
        if (DrawLog.On && _briefing is not null)
        {
            _briefing.Module = one ? "ALBRIEF.DLL" : "EMBRIEF.DLL";
        }

        _script = SptFile.Read(File.ReadAllBytes(Path.Combine(_gameDir, "GData", one ? "C3POACT.SPT"
            : "IMP22ACT.SPT"))).ToDictionary(a => a.Id);
        var human = (OpenSWR.Sim.Ai.HumanController)game.Controllers[side];
        human.Advisor ??= new Advisor(side, () => game.Clock.Tick, newGame ? _briefing is not null : null,
            tips: game.Settings.Column is 1 or 4);
        _advisor = human.Advisor;
        _advisor.Now = () => game.Clock.Tick;
        // Idle chatter on screen time in 250 ms ticks, also while paused (openswr).
        _advisor.IdleNow = () => (int)(_advisorSeconds * 4);
        _advisor.MessageWindow(false);
        _advisor.Play = PlayAction;
        _advisor.Post = PostCommand;
        _advisor.Flush = () => { _advMain?.Flush(); _advSecondary?.Flush(); _hooks = false; };
        _advisor.TopicSource = LoadTopics;
        _hooks = false;
        BuildDisplays();
    }

    /// <summary>Displays: each first shows its idle RCDATA as a start command (5, 5), then idles.</summary>
    void BuildDisplays()
    {
        _advMain?.QueueFree();
        _advSecondary?.QueueFree();
        AdvisorSprites sprites = _sprites!;
        _advMain = new AdvisorDisplay { Position = AdvisorRect(0).Position };
        _advSecondary = new AdvisorDisplay { Position = AdvisorRect(1).Position };
        Node hud = GetNode("Hud");
        hud.AddChild(_advMain);
        hud.AddChild(_advSecondary);
        // Under the windows.
        hud.MoveChild(_advMain, 0);
        hud.MoveChild(_advSecondary, 0);
        Texture2D main = sprites.Bitmap(sprites.Dll.Words(MainIdle)[1]);
        Texture2D second = sprites.Bitmap(sprites.Dll.Words(_side == 0 ? (ushort)AdvisorRcData.SecondaryIdleAlliance
            : (ushort)AdvisorRcData.SecondaryIdleEmpire)[1]);
        // Main hold, callback = the gate.
        _advMain.Idle = () => new StillCommand(main, 15, () => _advisor?.GateOpen());
        // Secondary hold.
        _advSecondary.Idle = () => new StillCommand(second, 15,
            () => { if (_advisor is not null) { _advisor.SecondaryIdle = 1; } });
        _advMain.Enqueue(new StillCommand(main, 5));
        _advSecondary.Enqueue(new StillCommand(second, 5));
    }

    AudioStreamPlayer? _music;
    bool _musicOn;

    /// <summary>
    /// Strategy music: the advisor's pick (UI-generator draws; the advisor's mood byte)
    /// plays MDATA.301-312 on the Music bus, only with Play Music on. Called at screen entry (new game: after the game
    /// start's catalogue lists), after an event movie, at the track's end (Inferred: the music-end notification) and
    /// when the screen comes back with Play Music turned on.
    /// </summary>
    void PickMusic()
    {
        _musicOn = FrontSettings.MusicOn;
        if (_advisor is null || !_musicOn)
        {
            _music?.Stop();
            return;
        }
        int track = _advisor.MusicTrack();
        if (_music is null)
        {
            // At the scene root, not under this screen: the options screen takes the screen out of the tree, and the
            // track plays on there (openswr: the volume sliders are heard while they move); freed with the screen.
            _music = new AudioStreamPlayer { Bus = "Music" };
            _music.Finished += PickMusic;
        }
        try
        {
            _music.Stream = AudioStreamWav.LoadFromBuffer(File.ReadAllBytes(Path.Combine(_gameDir, "MDATA",
                $"MDATA.{track}")));
            if (_music.IsInsideTree())
            {
                _music.Play();
            }
            else
            {
                // The root may be busy setting up its children: added and started at the frame's end.
                AudioStreamPlayer music = _music;
                Callable.From(() =>
                {
                    if (!IsInstanceValid(music))
                    {
                        return;
                    }

                    if (!music.IsInsideTree())
                    {
                        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(music);
                    }

                    if (FrontSettings.MusicOn)
                    {
                        music.Play();
                    }
                }).CallDeferred();
            }
        }
        catch (IOException ex)
        {
            GD.PushWarning("strategy music: " + ex.Message);
        }
    }

    /// <summary>
    /// Back from the options screen: the music switch turned on gives a new pick; still on, the track plays on; off,
    /// silence.
    /// </summary>
    public override void _EnterTree()
    {
        if (_game is null || _advisor is null)
        {
            return;
        }

        if (!FrontSettings.MusicOn)
        {
            _music?.Stop();
        }
        else if (!_musicOn || _music?.Stream is null)
        {
            PickMusic();
        }
        else if (!_music.Playing)
        {
            _music.Play();
        }

        _musicOn = FrontSettings.MusicOn;
    }

    /// <summary>
    /// Play Music switched off on the options screen: the strategy track stops at once (the screen is out of the tree).
    /// </summary>
    public void MusicSwitched()
    {
        if (!FrontSettings.MusicOn)
        {
            _music?.Stop();
        }
    }

    static AdvisorSprites Sprites(string path) => SpriteCache.TryGetValue(path, out AdvisorSprites? s) ? s
        : SpriteCache[path] = new AdvisorSprites(new SpriteDll(PeResources.Load(path)));

    /// <summary>
    /// Frees the music player and closes the game log when the screen is deleted (not when the options screen takes
    /// it out of the tree for a while).
    /// </summary>
    public override void _Notification(int what)
    {
        if (what != NotificationPredelete)
        {
            return;
        }

        if (_music is not null && IsInstanceValid(_music))
        {
            _music.QueueFree();
        }

        _gameLog?.Dispose();
    }

    // Screen time for the idle chatter clock.
    double _advisorSeconds;

    /// <summary>
    /// Per frame: the advisor tick, after the frame's clock work and message building; then the 300-tick tip timer (the
    /// human controller checks it every tick; here it runs per frame, so a tip posted during a day run is stamped with
    /// the day's last tick, Inferred).
    /// </summary>
    void AdvisorFrame(double delta)
    {
        _advisorSeconds += delta;
        if (_game is null || _advisor is null)
        {
            return;
        }

        _advisor.Tick();
        if (_advisor.TipTimer(_game) is { Count: > 0 } tips)
        {
            MessagesArrived(tips);
        }
    }

    /// <summary>
    /// A system sub-window opened from a sector window: the tip trigger of its group (manufacturing, fleet, planet,
    /// missions).
    /// </summary>
    internal void SubWindowTip(GroupMode mode)
    {
        AdvisorTip? tip = mode switch
        {
            GroupMode.Facilities => AdvisorTip.Manufacturing,
            GroupMode.Fleets => AdvisorTip.Fleet,
            GroupMode.Ground => AdvisorTip.Planet,
            GroupMode.Missions => AdvisorTip.Missions,
            _ => null
        };
        if (tip is { } t && _game is not null && _advisor is not null)
        {
            MessagesArrived(_advisor.TipTrigger(_game, t));
        }
    }

    /// <summary>The side's advice topic list.</summary>
    IReadOnlyList<AdviceTopic> LoadTopics() => AdviceTopic.Read(Assets.Module("TEXTSTRA.DLL"), _side == 0);

    /// <summary>
    /// Action <paramref name="id"/>: every step whose flags allow it (Translate Counterpart on, message window
    /// closed) becomes a sprite command on the main display, from module 9 or, for a briefing step, the briefing DLL; a
    /// missing DLL or RCDATA enqueues nothing.
    /// </summary>
    void PlayAction(int id)
    {
        if (!_script.TryGetValue((uint)id, out SptAction? action) || action.Enabled == 0 || _advMain is null)
        {
            return;
        }
        // openswr deviation: the hooks go on with the briefing itself, not at its step 12, so Esc skips the opening
        // clip too.
        if ((id == AdvisorSlot.Briefing.C3po || id == AdvisorSlot.Briefing.Imp) && _briefing is not null)
        {
            _hooks = true;
        }

        foreach (SptStep step in action.Steps)
        {
            if (!_advisor!.Plays(step.Commentary))
            {
                continue;
            }

            AdvisorSprites? sprites = step.Briefing ? _briefing : _sprites;
            if (sprites is null || !sprites.Dll.Has(step.RcId))
            {
                continue;
            }

            SpriteCommand command = sprites.Dll.Command(step.RcId);
            (uint p1, uint p2) = command.Parameters(step);
            if (Build(sprites, command, () => _advisor.Posted((int)p1, (int)p2)) is { } c)
            {
                _advMain.Enqueue(c);
            }
        }
    }

    /// <summary>
    /// Sprite command of a type; type 17 finishes with <paramref name="finished"/> (the post command), 21 with the
    /// relay's done.
    /// </summary>
    AdvisorCommand? Build(AdvisorSprites sprites, SpriteCommand command, System.Action? finished = null)
    {
        SpriteDll dll = sprites.Dll;
        switch (command.Type)
        {
            case SpriteCommand.Clip or SpriteCommand.VoiceClip:
                if (!dll.Has(command.ResId))
                {
                    return null;
                }

                AdvisorClip clip = dll.Clip(command.ResId);
                return sprites.Clip(command.ResId, clip.VoiceModule == BriefingModule ? _briefing : _sprites);
            case SpriteCommand.Still or SpriteCommand.SecondaryStill:
                return new StillCommand(sprites.Bitmap(dll.Words(command.ResId)[0]), 2, finished);
            case SpriteCommand.Hold or SpriteCommand.SecondaryHold:
                return new StillCommand(sprites.Bitmap(dll.Words(command.ResId)[1]), command.W2 > 0 ? command.W2 : 15);
            case SpriteCommand.Relay:
                ushort[] words = dll.Words(command.ResId);
                // The secondary's commands are module 9.
                AdvisorSprites main = _sprites!;
                return new RelayCommand(sprites.Bitmap(words[1]), _advSecondary!, done =>
                    new[] { Build(main, main.Dll.Command(words[2])),
                        Build(main, main.Dll.Command(SecondaryEnd), done) }.OfType<AdvisorCommand>());
        }
        // Unregistered types play nothing.
        return null;
    }

    /// <summary>Post-action command: (2, n) guided-UI step, (3, x) the end of the game.</summary>
    void PostCommand(int p1, int p2)
    {
        if (p1 == PostKind.EndGame)
        {
            EndGame();
        }
        else if (p1 == PostKind.GuidedStep)
        {
            Guided(p2);
        }
    }

    // An end post came during an event movie.
    bool _endPending;

    /// <summary>
    /// Post type 3: end state from the victory word
    /// and the player side; 0 gives nothing (the stopped screen stays, options locked). Else (main-screen message,
    /// application states 16-19) every window and pop-up closes, the end movie plays, then the main menu (front end);
    /// no save prompt. A playing kind-6 event movie is not cut: the end waits for its end or skip, then the queued
    /// event movies are dropped.
    /// </summary>
    void EndGame()
    {
        if (_game is null || Advisor.EndMovie(Advisor.EndState(_game.VictoryState, _map.Side)) is not { } movie)
        {
            return;
        }

        if (_endPending = _movie is not null)
        {
            return;
        }

        _menu?.Close();
        Windows.Clear();
        foreach (StrikeResultWindow w in _strikeWindows.ToList())
        {
            w.QueueFree();
        }

        _strikeWindows.Clear();
        GameEnded?.Invoke(movie);
    }

    /// <summary>
    /// Options request (command): Esc, Game Controls button and the tactical Game Options page;
    /// dropped once the game-over lock is set (with the advisor's request of actions 84-87; Inferred for Esc).
    /// </summary>
    void RequestOptions()
    {
        if (_advisor is { GameOverUi: true })
        {
            return;
        }

        OptionsRequested?.Invoke();
    }

    /// <summary>
    /// Guided-UI step (2, n) (C-3PO / IMP-22): map display filters, one-system lists
    /// with a custom title (list = SD indexes: Coruscant 265, Yavin 289, or "X's system" = the first system up the
    /// player's view of X: the HQ, Mothma, Luke, Palpatine, Vader), the input hooks (step 12) and the Advice step (step
    /// 13).
    /// </summary>
    void Guided(int n)
    {
        bool imp = _side != 0;
        const uint Coruscant = Refs.CoruscantIndex, Yavin = Refs.YavinIndex, Hq = Refs.Headquarters,
            Mothma = Refs.Mothma;
        // The steps both sides share; the rest are per side, the same number meaning another filter on the other side.
        (int Mode, int Title, uint Of)? shared = n switch
        {
            1 or 11 => (FilterModes.PopularSupportVariant, 0, 0),
            14 => (FilterModes.AdvisorOwnControlled, 0, 0),
            5 => (FilterModes.IdleFleets, 0, 0),
            6 => (FilterModes.AdvisorDefenses, 0, 0),
            9 => (MapFilter.Off, 0, 0),
            15 => (FilterModes.AdvisorEnemyControlled, 0, 0),
            17 => (FilterModes.AdvisorUnexplored, 0, 0),
            _ => null,
        };
        (int Mode, int Title, uint Of) AllianceStep(AllianceGuidedStep s) => s switch
        {
            AllianceGuidedStep.OwnControlled => (FilterModes.AdvisorOwnControlled, 0, 0),
            AllianceGuidedStep.HeadquartersList => (FilterModes.AdvisorListAlliance, StrategyTexts.GuidedHeadquarters,
                Hq),
            AllianceGuidedStep.EmpireCoruscantList or AllianceGuidedStep.EmpireCoruscantListAt8
                or AllianceGuidedStep.EmpireCoruscantListAt14 =>
                (FilterModes.AdvisorListEmpire, StrategyTexts.GuidedCoruscant, Coruscant),
            AllianceGuidedStep.MothmaList => (FilterModes.AdvisorListAlliance, StrategyTexts.GuidedMothma, Mothma),
            AllianceGuidedStep.EnemyUncontrolled => (FilterModes.AdvisorEnemyUncontrolled, 0, 0),
            AllianceGuidedStep.YavinList => (FilterModes.AdvisorListAlliance, StrategyTexts.GuidedYavin, Yavin),
            AllianceGuidedStep.LukeList => (FilterModes.AdvisorListAlliance, StrategyTexts.GuidedLuke, Refs.Luke),
            _ => (0, 0, 0),
        };
        (int Mode, int Title, uint Of) EmpireStep(EmpireGuidedStep s) => s switch
        {
            EmpireGuidedStep.CoruscantList or EmpireGuidedStep.CoruscantListAt12 => (FilterModes.AdvisorListEmpire,
                StrategyTexts.GuidedCoruscant, Coruscant),
            EmpireGuidedStep.YavinList or EmpireGuidedStep.YavinListAt8 or EmpireGuidedStep.YavinListAt14 =>
                (FilterModes.AdvisorListAlliance, StrategyTexts.GuidedYavin, Yavin),
            EmpireGuidedStep.Unexplored => (FilterModes.AdvisorUnexplored, 0, 0),
            EmpireGuidedStep.PalpatineList => (FilterModes.AdvisorListEmpire, StrategyTexts.GuidedPalpatine,
                Refs.Palpatine),
            EmpireGuidedStep.OwnUncontrolled => (FilterModes.AdvisorOwnUncontrolled, 0, 0),
            EmpireGuidedStep.VaderList => (FilterModes.AdvisorListEmpire, StrategyTexts.GuidedVader, Refs.Vader),
            _ => (0, 0, 0),
        };
        (int Mode, int Title, uint Of) step = shared
            ?? (imp ? EmpireStep((EmpireGuidedStep)n) : AllianceStep((AllianceGuidedStep)n));
        if (n == GuidedStep.InstallInputHooks)
        {
            _hooks = true;
        }
        else if (n == GuidedStep.OpenAdvice)
        {
            AdviceStep();
        }
        else if (step.Mode != 0)
        {
            int[]? list = step.Of switch
            {
                0 => null,
                // A bare SD index, no family byte.
                _ when SdRef.FamilyOf(step.Of) == 0 => [(int)step.Of],
                _ => _game!.Created.Concat(_game.Characters).FirstOrDefault(o => o.Ref == step.Of) is { } x
                    && Knowledge.Location(_game, x, _map.Side) is StarSystem at
                        ? [(int)new OpenSWR.Data.Dat.SdRef(at.Type).Index] : [],
            };
            SetFilter(step.Mode, list);
            if (step.Title != 0)
            {
                SetTitle(Assets.Stra(step.Title));
            }
        }
    }

    /// <summary>
    /// Step 13: the message window closes; tips on, topic list built (kind-7 burst) and the Advice tab opened; hooks
    /// removed.
    /// </summary>
    void AdviceStep()
    {
        if (Windows.Find(WindowKind.Messages) is { } open)
        {
            Windows.Close(open, sound: false);
        }

        _hooks = false;
        if (_advisor!.TipsOff)
        {
            return;
        }

        MessagesArrived(_advisor.BuildTopics(_game!));
        OpenMessages(MessageTab.Advice);
    }

    /// <summary>
    /// Briefing hooks: keys swallowed (Esc up skips), mouse button down skips, ups swallowed, moves pass.
    /// </summary>
    bool BriefingInput(InputEvent e)
    {
        if (!_hooks || _advisor is null)
        {
            return false;
        }

        switch (e)
        {
            case InputEventKey k:
                if (!k.Pressed && k.Keycode == Key.Escape)
                {
                    _advisor.Skip();
                }

                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } b:
                if (b.Pressed)
                {
                    _advisor.Skip();
                }

                break;
            default:
                return false;
        }
        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>
    /// Order result for the advisor: a validation refusal goes to the pair event; an accepted order plays the major
    /// character's acknowledgement voice, then <see cref="Advisor.Accepted"/>.
    /// </summary>
    void AdvisorOrder(Command command, OrderResult valid)
    {
        if (_advisor is null)
        {
            return;
        }

        if (!valid.Success)
        {
            _advisor.Refused(valid, command, _game);
            return;
        }
        int wave = Messages.DagobahFirst(command) ? VoicePick(AdvisorRcData.DagobahFirstVoices) : 0;
        if (wave == 0 && Messages.Acknowledgement(command) is var list and > 0)
        {
            wave = VoicePick(list);
        }

        PlayVoice(wave);
        _advisor.Accepted(command);
    }

    /// <summary>
    /// Voice variant list of the side's sprite DLL, drawn through the advisor's UI-generator source; a missing list
    /// (e.g. 310) is silent without a draw.
    /// </summary>
    int VoicePick(int list) =>
        _sprites is null || !_sprites.Dll.Has((ushort)list) ? 0
            : Advisor.Voice(_sprites.Dll.Words((ushort)list), _advisor?.Rand ?? (n => UiRandom.Shared.Rand(n)));

    /// <summary>
    /// Plays a sprite-DLL WAVE (module 9) on the Sound bus (Inferred: the effects volume), not looped, mixed.
    /// </summary>
    internal void PlayVoice(int wave) => Assets.PlaySound(Voice(wave));

    AudioStream? Voice(int wave) => wave == 0 ? null : _sprites?.Wave((ushort)wave);

    /// <summary>
    /// Uprising alarm: 621 when the player's controller got view message 331 with the new value set (a live system
    /// entering Uprising, any core system, a view refreshed to Uprising); 620 on a planetary assault by or against the
    /// player. Each played once after each run of ticks (openswr adaptation of "at once"), on the same player pool; the
    /// never-controlled count is only cleared.
    /// </summary>
    void UprisingAlarm(GameState game)
    {
        if (game.Controllers.GetValueOrDefault(_map.Side) is not OpenSWR.Sim.Ai.HumanController human)
        {
            return;
        }

        if (human.UprisingAlarms > 0)
        {
            Assets.PlaySound(StrategySfx.UprisingAlarm);
        }
        // openswr deviation: 620 on a planetary assault by or against the player, not on first sight of a
        // never-controlled system.
        if (human.AssaultAlarms > 0)
        {
            Assets.PlaySound(StrategySfx.AssaultAlarm);
        }

        (human.UprisingAlarms, human.NeverControlledAlarms, human.AssaultAlarms) = (0, 0, 0);
    }

    AudioStreamPlayer? _messageSound;
    AudioStreamPlayer? _messageVoice;

    /// <summary>
    /// A message displayed in the message window: the previous message's sound and voice stop, then its
    /// sound (STRATEGY WAVE) and voice (sprite-DLL WAVE) start together on two dedicated players. Closing the window
    /// does not stop them.
    /// </summary>
    internal void PlayMessage(GameMessage m)
    {
        if (_messageSound is null)
        {
            AddChild(_messageSound = new AudioStreamPlayer { Bus = "Sound" });
            AddChild(_messageVoice = new AudioStreamPlayer { Bus = "Sound" });
        }
        _messageSound.Stop();
        _messageVoice!.Stop();
        foreach ((AudioStreamPlayer? player,
            AudioStream? stream)
            in new[] { (_messageSound, m.Sound != 0 ? Assets.Wave((ushort)m.Sound, "STRATEGY.DLL") : null),
            (_messageVoice, Voice(m.Voice)) })
        {
            if (stream is not null)
            {
                player.Stream = stream;
                player.Play();
            }
        }
    }

    /// <summary>
    /// Build helper target: the Destination order is validated and sent like a delegated order (dispatched at once like
    /// openswr's player orders, Inferred; a refusal goes to the pair event); then the production window opens with the
    /// prepared Build command, watched until the player confirms it (action 35 or 28).
    /// </summary>
    void HelperTarget(GameObject? target)
    {
        GameState game = _game!;
        if (_advisor?.HelperPick(game, target) is not var (destination, build))
        {
            _message = "";
            UpdateStatus();
            return;
        }
        OrderResult valid = Orders.Validate(game, destination);
        if (!valid.Success)
        {
            _advisor.Refused(valid, destination, game);
            _message = $"{RowLabel(CommandIds.Of(destination.Type))}: refused ({(int)valid.Category}, {(int)valid.Code})";
            UpdateStatus();
            return;
        }
        Orders.Submit(game, destination);
        while (game.Clock.DispatchOne(game))
        { }
        _map.Refresh();
        Windows.Refresh();
        _advisor.Watch(build);
        OpenProduction(build);
        _message = "";
        UpdateStatus();
    }

    /// <summary>
    /// Env OPENSWR_DEMO_DELEGATE = 115 | 116 | both: Manage Garrisons / Production turned on before the demo days;
    /// after them the status line lists the delegated orders (outbox sequence != 0: manager to destination / product)
    /// and the last one's manufacturing window opens.
    /// </summary>
    void DemoDelegate(bool start)
    {
        if (_advisor is null || _game is null
            || System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_DELEGATE") is not { Length: > 0 } d)
        {
            return;
        }

        if (start)
        {
            if (d is "115" or "both")
            {
                _advisor.Toggle(AdvisorMenu.ManageGarrisons);
            }

            if (d is "116" or "both")
            {
                _advisor.Toggle(AdvisorMenu.ManageProduction);
            }

            _game.Clock.CommandTrace = [];
            return;
        }
        var sent = _game.Clock.CommandTrace!.Where(c => c.Side == _map.Side && c.Sequence != 0
            && c.Type is CommandType.SetProductionTarget or CommandType.ProduceFacility or CommandType.ProduceTroop)
            .ToList();
        _message = $"delegated {sent.Count}: "
            + string.Join(", ",
            sent.TakeLast(6)
            .Select(c => $"{c.Type} {Family.Of(c.Targets[0].Target.Ref)}:{SdRef.IndexOf(c.Targets[0].Target.Ref)}"
            + (c.ArgRef is { } r ? $">{Family.Of(r.Ref)}:{SdRef.IndexOf(r.Ref)}" : $" {c.Fields[0]}")));
        UpdateStatus();
        if (sent.LastOrDefault()?.Targets[0].Target is ManufacturingManager m)
        {
            GoTo(m);
        }
    }

    /// <summary>
    /// Env OPENSWR_DEMO_ADVISOR = refuse (a refused order twice) | idle (a research message code) | tips (Agent Advice
    /// on) | menu (the window menu) | build (Build Ships at the first own fleet's system).
    /// </summary>
    void DemoAdvisor(string mode)
    {
        if (_advisor is null || _game is null)
        {
            return;
        }

        switch (mode)
        {
            case "refuse":
                // A mission without a team.
                var c = new Command(CommandType.CreateMission, _map.Side) { Fields = [0, 0, 0] };
                Submit(c);
                Submit(new Command(CommandType.CreateMission, _map.Side) { Fields = [0, 0, 0] });
                break;
            case "idle":
                // Research complete: the droid relay and the comment.
                _advisor.MessageCode(AdvisorCode.ResearchComplete);
                break;
            // Agent Advice on (as at Novice): the briefing's Advice step opens the Advice tab with the kind-7 topics.
            case "tips":
                if (_advisor.TipsOff)
                {
                    _advisor.Toggle(AdvisorMenu.Tips);
                }

                break;
            case "menu":
                OpenAdvisorMenu(AdvisorRect(0).GetCenter(), window: true);
                break;
            // Build Ships aimed at the first own fleet's system: the production window with the helper's shipyard.
            case "build":
                AdvisorCommand(AdvisorMenu.BuildShips);
                if (_game.Systems.SelectMany(OwnFleets).FirstOrDefault()?.System is { } at)
                {
                    EndTargeting();
                    HelperTarget(at);
                }
                break;
        }
    }
}
