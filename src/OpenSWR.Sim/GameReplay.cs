using System.Text.Json;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Sim;

/// <summary>
/// Plays a logged game (<see cref="GameLog"/>) again from its seed: before every clock step the commands the log
/// executed on that tick are submitted, the logged battle floats and commanded-battle results are fed to the battles,
/// and every day's checksum is compared with the log's. By default both sides' commands come from the log. With live
/// computer sides the computer player decides again and its commands are compared with the logged ones instead; only
/// the human's come from the log.
/// </summary>
public sealed class GameReplay
{
    /// <summary>
    /// Stands in for a logged side: no decisions, no acknowledgements (both are logged commands), the logged battle
    /// float.
    /// </summary>
    sealed class ReplayController : Controller
    {
        /// <summary>
        /// First tick-token sequence of the Alliance stand-in: above every logged Alliance sequence, below the
        /// Empire's range.
        /// </summary>
        const uint AllianceTokenSequence = 1900000000;
        /// <summary>First tick-token sequence of the Empire stand-in: above every logged Empire sequence.</summary>
        const uint EmpireTokenSequence = 4000000000;

        readonly ControllerKind _kind;
        /// <summary>Creates a stand-in controller for a logged side.</summary>
        public ReplayController(Owner side, ControllerKind kind) : base(side)
        {
            _kind = kind;
            // The tick token keeps its place after the side's commands: the logged commands carry the sequences of the
            // first game.
            NextSequence = side == Owner.Alliance ? AllianceTokenSequence : EmpireTokenSequence;
        }
        /// <summary>Kind of the logged controller.</summary>
        public override ControllerKind Kind => _kind;
        /// <summary>Battle float of the next battle.</summary>
        public double Float { get; set; }
        protected override void Start(GameState game) { }
        internal override void Receive(GameState game, ViewMessageType type, GameObject o, GameObject? a,
            GameObject? b)
        { }
        internal override double BattleFloat(GameState game, StarSystem s) => Float;
    }

    const int MaxListed = 10;

    /// <summary>Header of the replayed log.</summary>
    public LogHeader Header { get; }
    readonly List<LogCommand> _commands = [];
    readonly List<LogBattle> _battles = [];
    readonly Dictionary<int, LogDay> _days = [];
    readonly Dictionary<uint, GameObject> _objects = [];
    readonly Dictionary<Owner, Queue<LogCommand>> _liveExpected = [];
    readonly List<string> _differences = [];
    GameState? _game;
    int _nextCommand;
    int _nextBattle;
    int _battlesCompared;
    int _day;

    /// <summary>The last day the log has a command or a checksum for.</summary>
    public int LastDay { get; }
    /// <summary>The clock tick of the log's last line: the replay has nothing to feed or compare after it.</summary>
    public int LastTick { get; }
    /// <summary>
    /// The first differences from the log, in the order found (at most a few are kept; <see cref="DifferenceCount"/>
    /// counts all).
    /// </summary>
    public IReadOnlyList<string> Differences => _differences;
    /// <summary>Number of differences found.</summary>
    public int DifferenceCount { get; private set; }
    /// <summary>Number of days whose checksum was compared.</summary>
    public int DaysCompared { get; private set; }
    /// <summary>Number of logged commands submitted.</summary>
    public int CommandsSubmitted { get; private set; }

    GameReplay(LogHeader header, IEnumerable<LogLine> lines)
    {
        Header = header;
        foreach (LogLine line in lines)
        {
            if (line.Command is { } c)
            {
                _commands.Add(c);
            }
            else if (line.Battle is { } b)
            {
                _battles.Add(b);
            }
            else if (line.Day is { } d)
            {
                _days[d.Day] = d;
            }
        }
        LastDay = Math.Max(_commands.Count == 0 ? 0 : _commands[^1].Day, _days.Count == 0 ? 0 : _days.Keys.Max());
        LastTick = _commands.Select(c => c.Tick).Concat(_battles.Select(b => b.Tick))
            .Concat(_days.Values.Select(d => d.Tick)).DefaultIfEmpty(0).Max();
    }

    /// <summary>Reads a log. A cut-off last line (the game ended in a crash) is dropped.</summary>
    public static GameReplay Read(TextReader reader)
    {
        var lines = new List<LogLine>();
        string? text = reader.ReadLine();
        while (text is not null)
        {
            string? next = reader.ReadLine();
            try
            {
                if (text.Length > 0)
                {
                    lines.Add(JsonSerializer.Deserialize<LogLine>(text, GameLog.Options)
                        ?? throw new JsonException("empty line"));
                }
            }
            catch (JsonException e) when (next is not null || lines.Count == 0)
            {
                throw new InvalidDataException($"Game log line {lines.Count + 1} cannot be read: {e.Message}");
            }
            // The last line, cut off.
            catch (JsonException) { }
            text = next;
        }
        if (lines.Count == 0 || lines[0].Header is not { } header || header.Format != GameLog.Format)
        {
            throw new InvalidDataException("Not a game log: the first line is not a game log header.");
        }

        if (header.FormatVersion != GameLog.FormatVersion)
        {
            throw new InvalidDataException($"Game log format version {header.FormatVersion} is not supported (this build reads version {GameLog.FormatVersion}).");
        }

        return new GameReplay(header, lines.Skip(1));
    }

    /// <summary>
    /// The logged game's new game, ready to step: call <see cref="BeforeStep"/> before every clock step.
    /// <paramref name="live"/> gives the controller of a logged computer side that decides again (null = that side
    /// replays its logged commands); <see cref="LiveController"/> builds one from the log.
    /// </summary>
    public GameState Create(GameDefinitions definitions, Func<LogController, Controller?>? live = null)
    {
        if (Header.Loaded)
        {
            throw new InvalidDataException($"The log starts from a save loaded on day {Header.StartDay}. Only a log that starts with a new game can be replayed.");
        }

        var logged = Header.Mods.Select(m => (m.Id, m.Version)).ToList();
        if (!logged.SequenceEqual(definitions.Mods))
        {
            throw new InvalidDataException(
                $"The logged game used the mods [{string.Join(", ", logged)}]; the definitions have [{string.Join(", ", definitions.Mods)}].");
        }

        LogHeader h = Header;
        GameState game =
            NewGame.Create(new GameSettings(h.PlayerSide, h.GalaxySize, h.Difficulty, h.VictoryFlag, h.Seed,
                h.HeadToHead, h.Opponent, h.NoNaturalDisasters, h.NoResourceDepletion, h.NoResourceDiscoveries,
                h.NoBountyHunters, h.NoRandomPrisonerEscapes), definitions);
        foreach (LogController c in h.Controllers)
        {
            game.Sides[c.Side].Speed = c.Speed;
            Controller? controller = c.Kind == LogControllerKind.Human ? null : live?.Invoke(c);
            if (controller is not null)
            {
                _liveExpected[c.Side] = new(_commands.Where(x => x.Side == c.Side));
            }

            game.Controllers[c.Side] = controller
                ?? new ReplayController(c.Side,
                c.Kind == LogControllerKind.Human ? ControllerKind.Human : ControllerKind.Computer);
        }
        game.BattleResults = NextBattle;
        // The battle reports are compared with the logged battles.
        game.BattleTrace ??= [];
        game.Clock.Executed += Executed;
        (_game, _day) = (game, game.Day);
        return game;
    }

    /// <summary>
    /// The computer controller a logged side had: the OpenSWR AI with its logged settings, or the original AI drawing
    /// from the logged generator state.
    /// </summary>
    public Controller LiveController(LogController c)
    {
        if (c.Kind == LogControllerKind.Original)
        {
            var rand = new UiRandom(() => Header.AiRandomState);
            return new ComputerController(c.Side) { Rand = n => rand.Rand(n) };
        }
        var features = new List<OpenSWRController.V7>();
        foreach (string name in c.Features ?? [])
        {
            if (Enum.TryParse<OpenSWRController.V7>(name, out OpenSWRController.V7 f))
            {
                features.Add(f);
            }
            else
            {
                Differ($"the logged OpenSWR AI feature {name} does not exist in this build");
            }
        }

        return new OpenSWRController(c.Side) { Features = [.. features], HuntGate = c.HuntGate };
    }

    /// <summary>
    /// Runs the logged commands the strategy screen dispatched since the last clock step, then submits the ones the
    /// coming step executed (those of a live side excepted).
    /// </summary>
    public void BeforeStep()
    {
        GameState game = _game ?? throw new InvalidOperationException("Create the game first.");
        CompareBattles();
        for (; _nextCommand < _commands.Count; _nextCommand++)
        {
            LogCommand c = _commands[_nextCommand];
            if (c.Tick > (c.BetweenSteps ? game.Clock.Tick : game.Clock.Tick + 1))
            {
                break;
            }

            if (_liveExpected.ContainsKey(c.Side))
            {
                continue;
            }

            if (Build(c) is not { } command)
            {
                Differ($"day {c.Day}: the logged {c.Side} {c.Type} names an object this game does not have");
                continue;
            }
            CommandsSubmitted++;
            game.Clock.Submit(command, result =>
            {
                if (result.Success != c.Ok || !c.Ok
                    && (result.Category, result.Code) != (c.RefusalCategory, c.RefusalCode))
                {
                    Differ($"day {game.Day}: {c.Side} {c.Type} gave {Text(result)}; the log has {(c.Ok ? "ok" : $"refusal ({c.RefusalCategory}, {c.RefusalCode})")}");
                }
            });
            if (c.BetweenSteps)
            {
                while (game.Clock.DispatchOne(game))
                { }
            }
        }
    }

    static string Text(OrderResult r) => r.Success ? "ok" : $"refusal ({r.Category}, {r.Code})";

    Command? Build(LogCommand c)
    {
        var targets = c.Targets.Select(Find).ToList();
        var decoys = c.Decoys.Select(Find).ToList();
        GameObject? arg = c.ArgRef is { } r ? Find(r) : null;
        if (targets.Contains(null) || decoys.Contains(null) || c.ArgRef is not null && arg is null)
        {
            return null;
        }

        return new Command(c.Type, c.Side)
        {
            Targets = [.. targets.Select((t, i) => (t!, c.Modes[i]))],
            ArgRef = arg,
            ArgInt = c.ArgInt,
            Fields = c.Fields,
            Decoys = [.. decoys.Select(d => d!)],
            Sequence = c.Sequence,
            Text = c.Text,
        };
    }

    /// <summary>The object with this reference; the index is rebuilt when a reference is new.</summary>
    GameObject? Find(uint reference)
    {
        if (_objects.TryGetValue(reference, out GameObject? found))
        {
            return found;
        }

        GameState game = _game!;
        _objects.Clear();
        void Add(GameObject o)
        {
            if (!_objects.TryAdd(o.Ref, o))
            {
                return;
            }

            foreach (GameObject inside in o.Contents)
            {
                Add(inside);
            }
        }
        foreach (GameObject o in game.Systems.Concat<GameObject>(game.Systems.SelectMany(s => s.Managers))
            .Concat(game.Created)
            .Concat(game.Characters).Concat(game.Fleets).Concat(game.Facilities).Concat(game.Missions)
                     .Append(game.Staging).Append(game.MissionManager))
        {
            Add(o);
        }

        return _objects.GetValueOrDefault(reference);
    }

    void Executed(Command command, OrderResult result)
    {
        GameState game = _game!;
        if (game.Day != _day)
        {
            _day = game.Day;
            if (_days.TryGetValue(_day, out LogDay? logged))
            {
                DaysCompared++;
                LogDay now = GameLog.Checksum(game);
                if (!logged.SameGame(now))
                {
                    Differ($"day {_day}: the game differs from the log (tick {now.Tick} / {logged.Tick}, generator draws {now.RandomDraws} / {logged.RandomDraws}, serial {now.Serial} / {logged.Serial}, "
                        + $"objects {now.Objects} / {logged.Objects}, Alliance systems {now.AllianceSystems} / {logged.AllianceSystems}, Empire systems {now.EmpireSystems} / {logged.EmpireSystems})");
                }
            }
        }
        if (command.Type == CommandType.TickToken
            || !_liveExpected.TryGetValue(command.Side, out Queue<LogCommand>? expected))
        {
            return;
        }

        string made = JsonSerializer.Serialize(GameLog.Describe(game, command, result), GameLog.Options);
        if (!expected.TryDequeue(out LogCommand? want))
        {
            Differ($"day {game.Day}: the live {command.Side} side made a command after the log's last: {made}");
        }
        else if (JsonSerializer.Serialize(want, GameLog.Options) is var wanted && wanted != made)
        {
            Differ($"day {game.Day}: the live {command.Side} side made {made}; the log has {wanted}");
        }
    }

    /// <summary>
    /// The battle start asks for a recorded result: sets the logged floats and gives the logged result of a commanded
    /// battle.
    /// </summary>
    BattleResult? NextBattle(StarSystem s)
    {
        GameState game = _game!;
        var stands = game.Controllers.Values.OfType<ReplayController>().ToList();
        foreach (ReplayController c in stands)
        {
            c.Float = 0.0;
        }
        // The logged game was left at this battle's request (the log ends before its result): nothing to feed or
        // compare.
        if (_nextBattle >= _battles.Count && game.Clock.Tick >= LastTick)
        {
            return null;
        }

        if (_nextBattle >= _battles.Count || _battles[_nextBattle].System != s.Ref)
        {
            Differ($"day {game.Day}: the battle at system {s.Ref} is not the log's next battle");
            return null;
        }
        LogBattle b = _battles[_nextBattle++];
        foreach (ReplayController c in stands)
        {
            // A commanded battle that ended in a withdraw read the floats twice: the replay only makes the second read.
            if (b.Floats.LastOrDefault(f => f.Side == c.Side) is { } last)
            {
                c.Float = last.Value;
            }
        }
        if (b.Result is not { } r)
        {
            return null;
        }

        GameObject Unit(uint reference) => Find(reference)
            ?? throw new InvalidDataException(
                $"day {game.Day}: the logged battle result names unit {reference}, which this game does not have");
        return new BattleResult(false, r.Summary,
            r.Fighters.ToDictionary(f => Unit(f.Unit),
            f => new FighterResult(f.Left, f.Carrier is { } carrier ? Unit(carrier) : null)),
            r.Ships.ToDictionary(x => Unit(x.Unit),
            x => new ShipResult(x.Hull, x.Speed, x.Shield, x.Hyperdrive, x.Tractor, x.Weapon)),
            r.DeathStars.ToDictionary(x => Unit(x.Unit), x => new DeathStarResult(x.Hull, x.Alive)));
    }

    /// <summary>
    /// Every battle hosted since the last call against the logged battle of the same number: winner and units lost.
    /// </summary>
    void CompareBattles()
    {
        List<BattleReport> reports = _game?.BattleTrace ?? [];
        for (; _battlesCompared < reports.Count && _battlesCompared < _battles.Count; _battlesCompared++)
        {
            (BattleReport now, LogBattle? logged) = (reports[_battlesCompared], _battles[_battlesCompared]);
            if ((now.System.Ref, now.Won, now.AllianceLost, now.EmpireLost)
                != (logged.System, logged.Won, logged.AllianceLost, logged.EmpireLost))
            {
                Differ($"day {now.Day}: the battle at system {now.System.Ref} was won by {now.Won} with {now.AllianceLost} Alliance and {now.EmpireLost} Empire units lost; "
                    + $"the log has system {logged.System}, {logged.Won}, {logged.AllianceLost} and {logged.EmpireLost}");
            }
        }
    }

    void Differ(string what)
    {
        DifferenceCount++;
        if (_differences.Count < MaxListed)
        {
            _differences.Add(what);
        }
    }

    /// <summary>The comparison in words: the days compared and the first differences.</summary>
    public string Report()
    {
        CompareBattles();
        string head = $"replay: {CommandsSubmitted} logged commands submitted, {DaysCompared} days and {_battlesCompared} battles compared, {DifferenceCount} differences";
        return DifferenceCount == 0 ? head
            : head + Environment.NewLine + string.Join(Environment.NewLine, _differences.Select(d => "  " + d));
    }
}
