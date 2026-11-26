using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Sim;

/// <summary>One line of a game log: exactly one of the parts is set.</summary>
public sealed class LogLine
{
    public LogHeader? Header { get; set; }
    public LogCommand? Command { get; set; }
    public LogBattle? Battle { get; set; }
    public LogDay? Day { get; set; }
}

/// <summary>
/// First line: the game version, the new-game options, the mods and both controllers. StartDay is the clock day the log starts
/// on; Loaded = the game came from a save, so the log does not start at the game's beginning and cannot be replayed from the seed.
/// AiRandomState is the state of the generator the original computer player and the advisor draw from, at the log's start.
/// </summary>
public sealed class LogHeader
{
    public string Format { get; set; } = "";
    public int FormatVersion { get; set; }
    public string GameVersion { get; set; } = "";
    public int Seed { get; set; }
    public Owner PlayerSide { get; set; }
    public int GalaxySize { get; set; }
    public int Difficulty { get; set; }
    public int VictoryFlag { get; set; }
    public bool HeadToHead { get; set; }
    public ComputerOpponent Opponent { get; set; }
    public int StartDay { get; set; }
    public bool Loaded { get; set; }
    public int AiRandomState { get; set; }
    public List<LogMod> Mods { get; set; } = [];
    public List<LogController> Controllers { get; set; } = [];
}

public sealed class LogMod
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
}

public enum LogControllerKind { Human, Original, OpenSWR }

/// <summary>A side's controller at the log's start: its kind, the side's ticks per day, and the OpenSWR AI's settings.</summary>
public sealed class LogController
{
    public Owner Side { get; set; }
    public LogControllerKind Kind { get; set; }
    public int Speed { get; set; }
    public List<string>? Features { get; set; }
    public double HuntGate { get; set; }
}

/// <summary>One executed command of either side, in execution order, with its result (refusal category and code; both 0 with Ok).</summary>
public sealed class LogCommand
{
    public int Day { get; set; }
    public int Tick { get; set; }
    /// <summary>The strategy screen dispatched the command at once, after the clock step of <see cref="Tick"/> and before the next one.</summary>
    public bool BetweenSteps { get; set; }
    public Owner Side { get; set; }
    public CommandType Type { get; set; }
    public uint Sequence { get; set; }
    public List<uint> Targets { get; set; } = [];
    public List<GroupMode> Modes { get; set; } = [];
    public uint? ArgRef { get; set; }
    public uint ArgInt { get; set; }
    public uint[] Fields { get; set; } = [];
    public List<uint> Decoys { get; set; } = [];
    public string? Text { get; set; }
    public bool Ok { get; set; }
    public int RefusalCategory { get; set; }
    public int RefusalCode { get; set; }
}

/// <summary>A side's battle decision float as the battle setup read it.</summary>
public sealed class LogFloat
{
    public Owner Side { get; set; }
    public double Value { get; set; }
}

/// <summary>
/// One hosted space battle: the decision floats in the order they were read, the winner and the units lost. A battle a
/// player commanded (Tactical) is not recorded turn by turn: only its result is kept.
/// </summary>
public sealed class LogBattle
{
    public int Day { get; set; }
    public int Tick { get; set; }
    public uint System { get; set; }
    public bool Tactical { get; set; }
    public Owner Won { get; set; }
    public int AllianceLost { get; set; }
    public int EmpireLost { get; set; }
    public List<LogFloat> Floats { get; set; } = [];
    public LogBattleResult? Result { get; set; }
}

/// <summary>The result of a commanded battle: the side summary and one record per fighter squadron, capital ship and Death Star.</summary>
public sealed class LogBattleResult
{
    public int[] Summary { get; set; } = [];
    public List<LogFighter> Fighters { get; set; } = [];
    public List<LogShip> Ships { get; set; } = [];
    public List<LogDeathStar> DeathStars { get; set; } = [];
}

public sealed class LogFighter
{
    public uint Unit { get; set; }
    public int Left { get; set; }
    public uint? Carrier { get; set; }
}

public sealed class LogShip
{
    public uint Unit { get; set; }
    public int Hull { get; set; }
    public int Speed { get; set; }
    public int Shield { get; set; }
    public int Hyperdrive { get; set; }
    public int Tractor { get; set; }
    public int Weapon { get; set; }
}

public sealed class LogDeathStar
{
    public uint Unit { get; set; }
    public int Hull { get; set; }
    public bool Alive { get; set; }
}

/// <summary>
/// Written with the first command executed on a new day: a checksum of the game (game generator, serial counter, object count,
/// systems per side) that a replay compares, and the AI generator's state (not compared: the advisor draws from it too).
/// </summary>
public sealed class LogDay
{
    public int Day { get; set; }
    public int Tick { get; set; }
    public int RandomState { get; set; }
    public long RandomDraws { get; set; }
    public uint Serial { get; set; }
    public int Objects { get; set; }
    public int AllianceSystems { get; set; }
    public int EmpireSystems { get; set; }
    public int AiRandomState { get; set; }

    public bool SameGame(LogDay other) =>
        (Day, Tick, RandomState, RandomDraws, Serial, Objects, AllianceSystems, EmpireSystems)
        == (other.Day, other.Tick, other.RandomState, other.RandomDraws, other.Serial, other.Objects, other.AllianceSystems, other.EmpireSystems);
}

/// <summary>
/// Debug log of a game: every executed command of both sides and every space battle, one JSON object per line, enough to play
/// the game again from its seed (<see cref="GameReplay"/>). Attach it after the controllers are set and before the first tick.
/// No sim effect, except that it seeds the AI generator if nothing has drawn from it yet.
/// </summary>
public sealed class GameLog : IDisposable
{
    public const string Format = "openswr-gamelog";
    public const int FormatVersion = 1;

    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // a file for people to read: names and the version's plus sign as they are
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>The build's version: the sim assembly's version and, when built from a git checkout, the commit after a plus sign.</summary>
    public static string GameVersion =>
        typeof(GameLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    readonly GameState _game;
    readonly TextWriter _writer;
    readonly List<LogFloat> _floats = [];
    int _day;

    GameLog(GameState game, TextWriter writer) => (_game, _writer, _day) = (game, writer, game.Day);

    /// <summary>Starts the log of <paramref name="game"/> on <paramref name="writer"/> (closed by Dispose) and writes the header.</summary>
    public static GameLog Attach(GameState game, TextWriter writer, bool loaded = false)
    {
        var log = new GameLog(game, writer);
        UiRandom.Shared.EnsureSeeded();
        GameSettings settings = game.Settings;
        log.Write(new LogLine
        {
            Header = new LogHeader
            {
                Format = Format,
                FormatVersion = FormatVersion,
                GameVersion = GameVersion,
                Seed = settings.Seed,
                PlayerSide = settings.PlayerSide,
                GalaxySize = settings.GalaxySize,
                Difficulty = settings.Difficulty,
                VictoryFlag = settings.VictoryFlag,
                HeadToHead = settings.HeadToHead,
                Opponent = settings.Opponent,
                StartDay = game.Day,
                Loaded = loaded,
                AiRandomState = UiRandom.Shared.State,
                Mods = [.. game.Definitions.Mods.Select(m => new LogMod { Id = m.Id, Version = m.Version })],
                Controllers = [.. game.Controllers.Values.Select(c => Describe(game, c))],
            },
        });
        writer.Flush();
        game.DebugLog = log;
        game.Clock.Executed += log.Executed;
        return log;
    }

    static LogController Describe(GameState game, Controller c)
    {
        var d = new LogController { Side = c.Side, Speed = game.Sides[c.Side].Speed, Kind = c is OpenSWRController ? LogControllerKind.OpenSWR : c is ComputerController ? LogControllerKind.Original : LogControllerKind.Human };
        if (c is OpenSWRController ai)
        {
            (d.Features, d.HuntGate) = ([.. ai.Features.Select(f => f.ToString()).Order()], ai.HuntGate);
        }

        return d;
    }

    /// <summary>The checksum line of the game as it is now.</summary>
    public static LogDay Checksum(GameState game) => new()
    {
        Day = game.Day,
        Tick = game.Clock.Tick,
        RandomState = game.Random.State,
        RandomDraws = game.Random.Draws,
        Serial = game.Clock.Serial,
        Objects = game.Created.Count,
        AllianceSystems = game.Systems.Count(s => s.Owner == Owner.Alliance),
        EmpireSystems = game.Systems.Count(s => s.Owner == Owner.Empire),
        AiRandomState = UiRandom.Shared.State,
    };

    internal static LogCommand Describe(GameState game, Command c, OrderResult result) => new()
    {
        Day = game.Day,
        Tick = game.Clock.Tick,
        BetweenSteps = !game.Clock.Stepping,
        Side = c.Side,
        Type = c.Type,
        Sequence = c.Sequence,
        Targets = [.. c.Targets.Select(t => t.Target.Ref)],
        Modes = [.. c.Targets.Select(t => t.Mode)],
        ArgRef = c.ArgRef?.Ref,
        ArgInt = c.ArgInt,
        Fields = c.Fields,
        Decoys = [.. c.Decoys.Select(o => o.Ref)],
        Text = c.Text,
        Ok = result.Success,
        RefusalCategory = result.Success ? 0 : result.Category,
        RefusalCode = result.Success ? 0 : result.Code,
    };

    void Executed(Command c, OrderResult result)
    {
        if (_game.Day != _day)
        {
            _day = _game.Day;
            Write(new LogLine { Day = Checksum(_game) });
            _writer.Flush(); // a crash keeps the log up to the day before
        }
        if (c.Type != CommandType.TickToken)
        {
            Write(new LogLine { Command = Describe(_game, c, result) });
        }
    }

    /// <summary>A battle setup read a side's decision float.</summary>
    internal void Float(Owner side, double value) => _floats.Add(new LogFloat { Side = side, Value = value });

    /// <summary>A hosted battle has ended; <paramref name="tactical"/> is the result of a battle a player commanded, else null.</summary>
    internal void Battle(StarSystem s, BattleResult? tactical, IReadOnlyList<GameObject> units)
    {
        Write(new LogLine
        {
            Battle = new LogBattle
            {
                Day = _game.Day,
                Tick = _game.Clock.Tick,
                System = s.Ref,
                Tactical = tactical is not null,
                Won = s.BattleWon,
                Floats = [.. _floats],
                AllianceLost = units.Count(u => u.Destroyed && u.Owner == Owner.Alliance),
                EmpireLost = units.Count(u => u.Destroyed && u.Owner == Owner.Empire),
                Result = tactical is null ? null : new LogBattleResult
                {
                    Summary = tactical.S,
                    Fighters = [.. tactical.Fighters.Select(f => new LogFighter { Unit = f.Key.Ref, Left = f.Value.Left, Carrier = f.Value.Carrier?.Ref })],
                    Ships = [.. tactical.Ships.Select(x => new LogShip { Unit = x.Key.Ref, Hull = x.Value.Hull, Speed = x.Value.Speed, Shield = x.Value.Shield, Hyperdrive = x.Value.Hyperdrive, Tractor = x.Value.Tractor, Weapon = x.Value.Weapon })],
                    DeathStars = [.. tactical.DeathStars.Select(x => new LogDeathStar { Unit = x.Key.Ref, Hull = x.Value.Hull, Alive = x.Value.Alive })],
                },
            },
        });
        _floats.Clear();
        _writer.Flush();
    }

    void Write(LogLine line) => _writer.WriteLine(JsonSerializer.Serialize(line, Options));

    public void Dispose()
    {
        _game.Clock.Executed -= Executed;
        if (_game.DebugLog == this)
        {
            _game.DebugLog = null;
        }

        _writer.Dispose();
    }
}
