using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>Strategy screen part: battle windows, tactical battles, strikes and strike results.</summary>
public partial class MainScreen
{
    void Open(BattleWindow window)
    {
        // The report closes the wait window.
        if (window is BattleReportWindow)
        {
            CloseWait();
        }

        // The battle window plays its own music.
        _music?.Stop();
        _window = window;
        window.Closed += () =>
        {
            _window = null;
            _map.Refresh();
            if (window is not BattleStartWindow)
            {
                PickMusic();
                Run();
                return;
            }
            // The battle wait window from the decision until the report window opens (simulate, retreat and take
            // command alike, after any event movie) or Alt+W; not saved.
            ShowWait();
            Run();
        };
        GetNode("Hud").AddChild(window);
    }

    void ShowWait()
    {
        _wait?.QueueFree();
        _wait = new BattleWaitWindow(MapRect, _map.Side == SimOwner.Alliance);
        GetNode("Hud").AddChild(_wait);
    }

    void CloseWait()
    {
        _wait?.QueueFree();
        _wait = null;
    }

    /// <summary>
    /// Battle request: the units present are kept for the report; the answer goes to the human controller.
    /// </summary>
    void OpenBattleRequest(StarSystem s)
    {
        GameState game = _game!;
        if (game.Controllers.GetValueOrDefault(_map.Side) is not OpenSWR.Sim.Ai.HumanController human)
        {
            return;
        }

        _battleUnits = BattleUnits(s);
        _auto = false;
        Open(new BattleStartWindow(game, s, _map.Side, _map.DisplayName,
            BattleEngine.RetreatEnabled(game, s, _map.Side), f => human.BattleAnswer = f,
            () => (human.BattleAnswer, human.TakeCommand) = (0.0, true)));
        _message = "battle at " + _map.DisplayName(s.Definition.Common);
        UpdateStatus();
    }

    /// <summary>A tactical battle is on screen, including the options screen opened from it.</summary>
    internal bool InTactical => _tactical is not null;

    /// <summary>
    /// Host state 20: the tactical screen over everything; the clock waits. When the battle is done the screen
    /// goes and the run resumes (the host applies the result, state 8 if withdrawn, then the report).
    /// </summary>
    void OpenTactical(TacticalBattle battle)
    {
        if (_tactical is not null)
        {
            return;
        }

        _auto = false;
        _music?.Stop();
        _tactical = new TacticalScreen(battle, _definitions!)
        {
            OptionsRequested = RequestOptions,
            Finished = () => Callable.From(() =>
            {
                _tactical?.QueueFree();
                _tactical = null;
                PickMusic();
                Run();
            }).CallDeferred(),
            // Back to the strategy screen with the clock stopped; the battle's result is not applied.
            Faulted = ex => Callable.From(() =>
            {
                _tactical?.QueueFree();
                _tactical = null;
                Fault(ex);
            }).CallDeferred(),
        };
        var layer = new CanvasLayer { Layer = 50 };
        layer.AddChild(_tactical);
        AddChild(layer);
        _tactical.TreeExiting += () => layer.QueueFree();
    }

    /// <summary>Post-battle report. Go to system shows its details; go to fleet opens it in the fleet panel.</summary>
    void OpenReport(BattleReport report)
    {
        GameState game = _game!;
        Fleet? fleet = report.System.Contents.OfType<Fleet>().FirstOrDefault(f => f.Owner == _map.Side && f.Usable);
        List<GameObject> units = _battleUnits.Count > 0 ? _battleUnits : BattleUnits(report.System);
        _battleUnits = [];
        Open(new BattleReportWindow(game, report, _map.Side, _map.DisplayName, units, s => GoTo(s, planet: true),
            fleet, f => GoTo(f)));
    }

    /// <summary>
    /// The battle's units (ships, fighters, troops) plus the characters and special forces aboard, for the report
    /// pages.
    /// </summary>
    static List<GameObject> BattleUnits(StarSystem s) =>
        [.. Combat.Units(s),
            .. All(s).Where(o => (o is Character || Family.IsSpecialForce(o.Type)) && o.Usable
            && o.Owner is SimOwner.Alliance or SimOwner.Empire)];

    /// <summary>
    /// Bombardment / assault by the selected fleet on its system, dispatched at once like a move. The result window
    /// is not opened here: the strike's message (<see cref="Messages"/>) is the attacker's kind 7, whose
    /// add opens it.
    /// </summary>
    void Strike(Fleet fleet, CommandType type)
    {
        if (fleet.System is not { } s)
        {
            return;
        }

        OrderResult? result = Submit(new Command(type, _map.Side)
        {
            Targets = [(fleet, GroupMode.Object)],
            ArgRef = s
        });
        if (result is not { Success: true })
        {
            _message = $"order refused ({result?.Category}, {result?.Code})";
            UpdateStatus();
            return;
        }
        Deliver();
        // A planet destroyed by the strike: its movie first, the strike window after it.
        PlayEvent();
    }

    /// <summary>
    /// The messages since the last update (per message): advisor feed and lighting, kind 6 queued, and a kind-7 strike
    /// opens its window at once (the defender's kind 3 opens nothing). Returns the added messages.
    /// </summary>
    List<GameMessage> Deliver()
    {
        List<GameMessage> added = _log!.Update();
        UprisingAlarm(_game!);
        MessagesArrived(added);
        foreach (GameMessage? m in added.Where(m => m.Kind == MessageKinds.Event))
        {
            _events.Enqueue(m);
        }

        foreach (GameMessage? strike in added.Where(m => m.Kind == MessageKinds.Strike))
        {
            // After the last queued event movie.
            if (MovieBusy)
            {
                _waitingStrikes.Add(strike);
            }
            // Each kind-7 add opens its own window.
            else
            {
                OpenStrike(strike);
            }
        }

        return added;
    }

    /// <summary>The newest open strike window. It takes the keys, as the last focused window.</summary>
    StrikeResultWindow? NewestStrike => _strikeWindows.LastOrDefault();

    /// <summary>
    /// The strike window on a strike message; <paramref name="reopen"/> = the message window's memory. Not a
    /// battle window: it does not hold the clock. Every call opens a new window on top (no search);
    /// the others stay. The memory is single: a window opened with it takes it from the older ones.
    /// </summary>
    internal void OpenStrike(GameMessage m, System.Action? reopen = null)
    {
        if (_game is null)
        {
            return;
        }

        if (reopen is not null)
        {
            foreach (StrikeResultWindow w in _strikeWindows)
            {
                w.Reopen = null;
            }
        }

        StrikeResultWindow window = null!;
        window = new StrikeResultWindow(_game, _map.DisplayName, _map.Side, m, (s, fleets) =>
        {
            SectorWindow sector = Windows.OpenSector(s.Sector);
            // The fleet sub-window (fleets mode).
            if (fleets)
            {
                (int X, int Y) picture = ScreenViews.PicturePosition(s);
                OpenSystemWindow(s, GroupMode.Fleets, sector.GetGlobalRect().Position
                    + new Vector2(picture.X + 37, picture.Y));
            }
        })
        { Reopen = reopen };
        window.Closed = () => _strikeWindows.Remove(window);
        _strikeWindows.Add(window);
        GetNode("Hud").AddChild(window);
    }
}
