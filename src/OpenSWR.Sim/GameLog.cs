using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Sim;

/// <summary>One line of a game log: exactly one of the parts is set.</summary>
public sealed class LogLine
{
    /// <summary>The header line.</summary>
    public LogHeader? Header { get; set; }
    /// <summary>An executed command.</summary>
    public LogCommand? Command { get; set; }
    /// <summary>A space battle.</summary>
    public LogBattle? Battle { get; set; }
    /// <summary>A day checksum.</summary>
    public LogDay? Day { get; set; }
}

/// <summary>
/// First line: the game version, the new-game options, the mods and both controllers. StartDay is the clock day the log
/// starts on; Loaded = the game came from a save, so the log does not start at the game's beginning and cannot be
/// replayed from the seed. AiRandomState is the state of the generator the original computer player and the advisor
/// draw from, at the log's start.
/// </summary>
public sealed class LogHeader
{
    /// <summary>Format name that marks a game log file.</summary>
    public string Format { get; set; } = "";
    /// <summary>Version of the log format.</summary>
    public int FormatVersion { get; set; }
    /// <summary>Version of the game that wrote the log.</summary>
    public string GameVersion { get; set; } = "";
    /// <summary>Seed of the game generator.</summary>
    public int Seed { get; set; }
    /// <summary>Side of the human player.</summary>
    public Owner PlayerSide { get; set; }
    /// <summary>Galaxy size option.</summary>
    public int GalaxySize { get; set; }
    /// <summary>Difficulty option.</summary>
    public int Difficulty { get; set; }
    /// <summary>Victory condition option.</summary>
    public int VictoryFlag { get; set; }
    /// <summary>Both sides are human.</summary>
    public bool HeadToHead { get; set; }
    /// <summary>Computer opponent kind.</summary>
    public ComputerOpponent Opponent { get; set; }
    /// <summary>Whether this campaign suppresses natural disasters.</summary>
    public bool NoNaturalDisasters { get; set; }
    /// <summary>Whether ordinary resource losses are disabled.</summary>
    public bool NoResourceDepletion { get; set; }
    /// <summary>Whether resource discoveries are disabled.</summary>
    public bool NoResourceDiscoveries { get; set; }
    /// <summary>Whether bounty hunter attacks are disabled.</summary>
    public bool NoBountyHunters { get; set; }
    /// <summary>Whether random prisoner escapes are disabled.</summary>
    public bool NoRandomPrisonerEscapes { get; set; }
    /// <summary>Clock day the log starts on.</summary>
    public int StartDay { get; set; }
    /// <summary>The game came from a save.</summary>
    public bool Loaded { get; set; }
    /// <summary>State of the AI generator at the log start.</summary>
    public int AiRandomState { get; set; }
    /// <summary>Mods active in the game.</summary>
    public List<LogMod> Mods { get; set; } = [];
    /// <summary>Controller of each side.</summary>
    public List<LogController> Controllers { get; set; } = [];
}

/// <summary>A mod recorded in the log header.</summary>
public sealed class LogMod
{
    /// <summary>Mod id.</summary>
    public string Id { get; set; } = "";
    /// <summary>Mod version.</summary>
    public string Version { get; set; } = "";
}

/// <summary>Kinds of side controller a log records.</summary>
public enum LogControllerKind
{
    /// <summary>A human player.</summary>
    Human,
    /// <summary>The original-faithful computer opponent.</summary>
    Original,
    /// <summary>OpenSWR's own computer opponent.</summary>
    OpenSWR
}

/// <summary>
/// A side's controller at the log's start: its kind, the side's ticks per day, and the OpenSWR AI's settings.
/// </summary>
public sealed class LogController
{
    /// <summary>Side the controller plays.</summary>
    public Owner Side { get; set; }
    /// <summary>Kind of the controller.</summary>
    public LogControllerKind Kind { get; set; }
    /// <summary>Ticks per day chosen by the side.</summary>
    public int Speed { get; set; }
    /// <summary>Enabled features of the OpenSWR AI, or null.</summary>
    public List<string>? Features { get; set; }
    /// <summary>Hunt gate setting of the OpenSWR AI.</summary>
    public double HuntGate { get; set; }
}

/// <summary>
/// One executed command of either side, in execution order, with its result (refusal category and code; both 0 with
/// Ok).
/// </summary>
public sealed class LogCommand
{
    /// <summary>Clock day of the command.</summary>
    public int Day { get; set; }
    /// <summary>Clock tick of the command.</summary>
    public int Tick { get; set; }
    /// <summary>
    /// The strategy screen dispatched the command at once, after the clock step of <see cref="Tick"/> and before the
    /// next one.
    /// </summary>
    public bool BetweenSteps { get; set; }
    /// <summary>Side that issued the command.</summary>
    public Owner Side { get; set; }
    /// <summary>Command type.</summary>
    public CommandType Type { get; set; }
    /// <summary>Sequence number of the command.</summary>
    public uint Sequence { get; set; }
    /// <summary>Target object ids.</summary>
    public List<uint> Targets { get; set; } = [];
    /// <summary>Group mode of each target.</summary>
    public List<GroupMode> Modes { get; set; } = [];
    /// <summary>Reference argument, or null.</summary>
    public uint? ArgRef { get; set; }
    /// <summary>Integer argument.</summary>
    public uint ArgInt { get; set; }
    /// <summary>Extra fields of the command.</summary>
    public uint[] Fields { get; set; } = [];
    /// <summary>Decoy object ids.</summary>
    public List<uint> Decoys { get; set; } = [];
    /// <summary>Text argument, such as a new name.</summary>
    public string? Text { get; set; }
    /// <summary>The command was accepted.</summary>
    public bool Ok { get; set; }
    /// <summary>Refusal category when refused.</summary>
    public int RefusalCategory { get; set; }
    /// <summary>Refusal code when refused.</summary>
    public int RefusalCode { get; set; }
    /// <summary>Readable detail of the action when human-action logging is on and the side is human; else null.</summary>
    public LogHumanAction? Human { get; set; }
}

/// <summary>
/// Readable detail of one human command, written only when human-action logging is on. For a mission it names the
/// mission kind, the target and every team member and decoy with its loyalty; for another command it names the target
/// and the acting units.
/// </summary>
public sealed class LogHumanAction
{
    /// <summary>Mission kind of a mission-creation command, else null.</summary>
    public string? Mission { get; set; }
    /// <summary>Readable name of the target object (the target planet or character), or null.</summary>
    public string? Target { get; set; }
    /// <summary>The acting units: a mission's team and decoys, else the command's units.</summary>
    public List<LogActor> Actors { get; set; } = [];
}

/// <summary>One participant of a human action: its role, name and loyalty.</summary>
public sealed class LogActor
{
    /// <summary>Role in the action: "team" or "decoy" for a mission, else "unit".</summary>
    public string Role { get; set; } = "";
    /// <summary>Readable name of the unit.</summary>
    public string Name { get; set; } = "";
    /// <summary>Loyalty skill of the unit (0 for a unit without one).</summary>
    public int Loyalty { get; set; }
}

/// <summary>A side's battle decision float as the battle setup read it.</summary>
public sealed class LogFloat
{
    /// <summary>Side of the float.</summary>
    public Owner Side { get; set; }
    /// <summary>The logged battle float.</summary>
    public double Value { get; set; }
}

/// <summary>
/// One hosted space battle: the decision floats in the order they were read, the winner and the units lost. A battle a
/// player commanded (Tactical) is not recorded turn by turn: only its result is kept.
/// </summary>
public sealed class LogBattle
{
    /// <summary>Clock day of the battle.</summary>
    public int Day { get; set; }
    /// <summary>Clock tick of the battle.</summary>
    public int Tick { get; set; }
    /// <summary>Reference of the system.</summary>
    public uint System { get; set; }
    /// <summary>The battle was fought as a commanded tactical battle.</summary>
    public bool Tactical { get; set; }
    /// <summary>Side that won.</summary>
    public Owner Won { get; set; }
    /// <summary>Alliance units lost.</summary>
    public int AllianceLost { get; set; }
    /// <summary>Empire units lost.</summary>
    public int EmpireLost { get; set; }
    /// <summary>Floats the battle drew.</summary>
    public List<LogFloat> Floats { get; set; } = [];
    /// <summary>Result details of the battle, or null.</summary>
    public LogBattleResult? Result { get; set; }
}

/// <summary>
/// The result of a commanded battle: the side summary and one record per fighter squadron, capital ship and Death Star.
/// </summary>
public sealed class LogBattleResult
{
    /// <summary>Summary counters of the result.</summary>
    public int[] Summary { get; set; } = [];
    /// <summary>Fighter squadrons at the end.</summary>
    public List<LogFighter> Fighters { get; set; } = [];
    /// <summary>Capital ships at the end.</summary>
    public List<LogShip> Ships { get; set; } = [];
    /// <summary>Death Stars at the end.</summary>
    public List<LogDeathStar> DeathStars { get; set; } = [];
}

/// <summary>End state of a fighter squadron in a battle result.</summary>
public sealed class LogFighter
{
    /// <summary>Unit id.</summary>
    public uint Unit { get; set; }
    /// <summary>Fighters left.</summary>
    public int Left { get; set; }
    /// <summary>Carrier id, or null.</summary>
    public uint? Carrier { get; set; }
}

/// <summary>End state of a capital ship in a battle result.</summary>
public sealed class LogShip
{
    /// <summary>Unit id.</summary>
    public uint Unit { get; set; }
    /// <summary>Hull points.</summary>
    public int Hull { get; set; }
    /// <summary>Speed.</summary>
    public int Speed { get; set; }
    /// <summary>Shield.</summary>
    public int Shield { get; set; }
    /// <summary>Hyperdrive.</summary>
    public int Hyperdrive { get; set; }
    /// <summary>Tractor beam.</summary>
    public int Tractor { get; set; }
    /// <summary>Weapon.</summary>
    public int Weapon { get; set; }
}

/// <summary>End state of a Death Star in a battle result.</summary>
public sealed class LogDeathStar
{
    /// <summary>Unit id.</summary>
    public uint Unit { get; set; }
    /// <summary>Hull points.</summary>
    public int Hull { get; set; }
    /// <summary>The Death Star survived.</summary>
    public bool Alive { get; set; }
}

/// <summary>
/// Written with the first command executed on a new day: a checksum of the game (game generator, serial counter, object
/// count, systems per side) that a replay compares, and the AI generator's state (not compared: the advisor draws from
/// it too).
/// </summary>
public sealed class LogDay
{
    /// <summary>Clock day of the checksum.</summary>
    public int Day { get; set; }
    /// <summary>Clock tick of the checksum.</summary>
    public int Tick { get; set; }
    /// <summary>State of the game generator.</summary>
    public int RandomState { get; set; }
    /// <summary>Number of generator draws.</summary>
    public long RandomDraws { get; set; }
    /// <summary>Serial counter.</summary>
    public uint Serial { get; set; }
    /// <summary>Object count.</summary>
    public int Objects { get; set; }
    /// <summary>Systems of the Alliance.</summary>
    public int AllianceSystems { get; set; }
    /// <summary>Systems of the Empire.</summary>
    public int EmpireSystems { get; set; }
    /// <summary>State of the AI generator.</summary>
    public int AiRandomState { get; set; }

    /// <summary>True when both checksums describe the same game state.</summary>
    public bool SameGame(LogDay other) =>
        (Day, Tick, RandomState, RandomDraws, Serial, Objects, AllianceSystems, EmpireSystems)
        == (other.Day, other.Tick, other.RandomState, other.RandomDraws, other.Serial, other.Objects,
            other.AllianceSystems, other.EmpireSystems);
}

/// <summary>
/// Debug log of a game: every executed command of both sides and every space battle, one JSON object per line, enough
/// to play the game again from its seed (<see cref="GameReplay"/>). Attach it after the controllers are set and before
/// the first tick. No sim effect, except that it seeds the AI generator if nothing has drawn from it yet.
/// </summary>
public sealed class GameLog : IDisposable
{
    /// <summary>Format name written to every log.</summary>
    public const string Format = "openswr-gamelog";
    /// <summary>Version of the log format written.</summary>
    public const int FormatVersion = 1;

    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        // A file for people to read: names and the version's plus sign as they are.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>
    /// The build's version: the sim assembly's version and, when built from a git checkout, the commit after a plus
    /// sign.
    /// </summary>
    public static string GameVersion =>
        typeof(GameLog)
            .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    readonly GameState _game;
    readonly TextWriter _writer;
    readonly List<LogFloat> _floats = [];
    readonly Func<GameObject, string>? _name;
    int _day;

    GameLog(GameState game, TextWriter writer, Func<GameObject, string>? name, bool humanDetail) =>
        (_game, _writer, _name, HumanDetail, _day) = (game, writer, name, humanDetail, game.Day);

    /// <summary>
    /// True while every human command also gets a readable detail block (<see cref="LogHumanAction"/>); the player can
    /// switch it during a game, and the change applies from the next command.
    /// </summary>
    public bool HumanDetail { get; set; }

    /// <summary>
    /// Starts the log of <paramref name="game"/> on <paramref name="writer"/> (closed by Dispose) and writes the
    /// header. With <paramref name="humanDetail"/> on, every human command also gets a readable detail block
    /// (<see cref="LogHumanAction"/>); <paramref name="name"/> resolves an object to its display name for it (the raw
    /// family and index without one).
    /// </summary>
    public static GameLog Attach(GameState game, TextWriter writer, bool loaded = false,
        Func<GameObject, string>? name = null, bool humanDetail = false)
    {
        var log = new GameLog(game, writer, name, humanDetail);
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
                NoNaturalDisasters = settings.NoNaturalDisasters,
                NoResourceDepletion = settings.NoResourceDepletion,
                NoResourceDiscoveries = settings.NoResourceDiscoveries,
                NoBountyHunters = settings.NoBountyHunters,
                NoRandomPrisonerEscapes = settings.NoRandomPrisonerEscapes,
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
        var d = new LogController
        {
            Side = c.Side,
            Speed = game.Sides[c.Side].Speed,
            Kind = c is OpenSWRController ? LogControllerKind.OpenSWR : c is ComputerController
                ? LogControllerKind.Original : LogControllerKind.Human
        };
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
            // A crash keeps the log up to the day before.
            _writer.Flush();
        }
        if (c.Type != CommandType.TickToken)
        {
            LogCommand line = Describe(_game, c, result);
            if (HumanDetail && IsHuman(c.Side))
            {
                line.Human = HumanAction(c);
            }

            Write(new LogLine { Command = line });
        }
    }

    bool IsHuman(Owner side) =>
        _game.Controllers.TryGetValue(side, out Controller? controller)
        && controller is not (ComputerController or OpenSWRController);

    /// <summary>The readable detail of a human command: mission kind and target (when a mission), and every unit.</summary>
    LogHumanAction HumanAction(Command c)
    {
        string Name(GameObject o) => _name?.Invoke(o) ?? $"{Family.Of(o.Type)}:{SdRef.IndexOf(o.Type)}";
        // A mission order without a mission type (0) is logged like any other command.
        bool mission = c.Type is CommandType.CreateMission or CommandType.CreateMoveMission && c.Fields.Length >= 3
            && c.Fields[2] != 0;
        LogActor Actor(GameObject o, string role) =>
            new() { Role = role, Name = Name(o), Loyalty = o is Agent a ? a.Skills[SkillIndex.Loyalty] : 0 };
        var action = new LogHumanAction
        {
            Mission = mission ? ((MissionKind)Family.Of(c.Fields[2])).ToString() : null,
            Target = c.ArgRef is { } target ? Name(target) : null,
        };
        action.Actors.AddRange(c.Targets.Select(t => Actor(t.Target, mission ? "team" : "unit")));
        action.Actors.AddRange(c.Decoys.Select(d => Actor(d, "decoy")));
        return action;
    }

    /// <summary>A battle setup read a side's decision float.</summary>
    internal void Float(Owner side, double value) => _floats.Add(new LogFloat { Side = side, Value = value });

    /// <summary>
    /// A hosted battle has ended; <paramref name="tactical"/> is the result of a battle a player commanded, else null.
    /// </summary>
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
                    Fighters = [.. tactical.Fighters.Select(f => new LogFighter
                    { Unit = f.Key.Ref, Left = f.Value.Left, Carrier = f.Value.Carrier?.Ref })],
                    Ships = [.. tactical.Ships.Select(x => new LogShip
                    {
                        Unit = x.Key.Ref,
                        Hull = x.Value.Hull,
                        Speed = x.Value.Speed,
                        Shield = x.Value.Shield,
                        Hyperdrive = x.Value.Hyperdrive,
                        Tractor = x.Value.Tractor,
                        Weapon = x.Value.Weapon
                    })],
                    DeathStars = [.. tactical.DeathStars.Select(x => new LogDeathStar
                    { Unit = x.Key.Ref, Hull = x.Value.Hull, Alive = x.Value.Alive })],
                },
            },
        });
        _floats.Clear();
        _writer.Flush();
    }

    void Write(LogLine line) => _writer.WriteLine(JsonSerializer.Serialize(line, Options));

    /// <summary>Stops logging and closes the file.</summary>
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
