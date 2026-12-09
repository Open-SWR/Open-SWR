using System.Collections.Immutable;
using System.Diagnostics;
using OpenSWR.AiMatch;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

const string Usage = """
    usage:
      aimatch [--games N] [--days D] [--galaxy 1|2|3] [--difficulty 0|1|2] [--seed S] [--csv out.csv] [--features none|list] [--slices F] [--parallel P] [--salt N] [--side alliance|empire]
      aimatch --replay F [--live-ai] [--days D] [--slices F] [--csv out.csv]
    The original game's folder comes from env OPENSWR_GAME_DIR. Each seed is played twice: the OpenSWR AI as Alliance, then as
    Empire, against the original AI. Seeds: S, S+1, … with --seed, else a fixed default list (reproducible runs).
    --hunt-gate G: Hunt's objective-abduction gate (default OpenSWRController.MinHuntSuccess, 0.25).
    --replay F: plays the game of the game log F (written by the game under its user folder, gamelogs) again from its seed: the logged commands
      of both sides and the logged results of commanded battles, every day compared with the log. --live-ai: the computer side decides again
      (the AI of this build with the logged settings) and its commands are compared with the logged ones. --days D stops earlier than the log.
    --salt N: shifts the original AI's decision generator seed by N (default 0): same galaxies, another draw of its decisions.
    --parallel P: up to P games at once (default 1). Every output (text, CSV, slices CSV) is written in game order, as a serial run.
    --slices F: the version 9 time slices (every 100 days, per side) as CSV to F, and the openswr-minus-original table.
    --features: the OpenSWR AI steps under test to switch on, comma-separated (the names of OpenSWRController.V7), or
      none or empty for no step.
    Defaults: --games 3 --days 400 --galaxy 1 --difficulty 1, the built-in steps (OpenSWRController.DefaultFeatures).
    """;

int games = 3;
int days = 400;
int galaxy = 1;
int difficulty = 1;
int parallel = 1;
int salt = 0;
// --side: play only the games with the OpenSWR AI as that side.
Owner? onlySide = null;
int? seed = null;
string? csv = null;
string? slicesCsv = null;
string? replayFile = null;
bool liveAi = false;
bool daysGiven = false;
ImmutableHashSet<OpenSWRController.V7> features = OpenSWR.Sim.Ai.OpenSWRController.DefaultFeatures;
double huntGate = OpenSWR.Sim.Ai.OpenSWRController.MinHuntSuccess;
try
{
    for (int i = 0; i < args.Length; i++)
    {
        int Next() => int.Parse(args[++i]);
        switch (args[i])
        {
            case "--games":
                games = Next();
                break;
            case "--days":
                days = Next();
                daysGiven = true;
                break;
            case "--replay":
                replayFile = args[++i];
                break;
            case "--live-ai":
                liveAi = true;
                break;
            case "--galaxy":
                galaxy = Next();
                break;
            case "--difficulty":
                difficulty = Next();
                break;
            case "--seed":
                seed = Next();
                break;
            case "--csv":
                csv = args[++i];
                break;
            case "--slices":
                slicesCsv = args[++i];
                break;
            case "--parallel":
                parallel = Next();
                break;
            case "--salt":
                salt = Next();
                break;
            case "--side":
                onlySide = Enum.Parse<Owner>(args[++i], ignoreCase: true);
                break;
            case "--hunt-gate":
                huntGate = double.Parse(args[++i],
                System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "--features":
                string list = args[++i];
                features = OpenSWR.Sim.Ai.OpenSWRController.ParseFeatures(list)
                    ?? throw new FormatException($"unknown features '{list}'");
                break;
            default:
                throw new FormatException($"unknown argument '{args[i]}'");
        }
    }
    if (games < 1 || days < 1 || galaxy is < 1 or > 3 || difficulty is < 0 or > 2
        || parallel < 1)
    {
        throw new FormatException("argument out of range");
    }
}
catch (Exception e) when (e is FormatException or IndexOutOfRangeException)
{
    Console.Error.WriteLine(e.Message);
    Console.Error.WriteLine(Usage);
    return 2;
}

string? dir = Environment.GetEnvironmentVariable("OPENSWR_GAME_DIR");
if (string.IsNullOrWhiteSpace(dir) || !File.Exists(Path.Combine(dir, "STRATEGY.DLL")))
{
    Console.Error.WriteLine(
        "Set OPENSWR_GAME_DIR to the original game's folder (the one holding STRATEGY.DLL and GData).");
    return 2;
}
var definitions = GameDefinitions.Load(dir);
using StreamWriter? output = csv is null ? null : new StreamWriter(csv);
output?.WriteLine(Match.CsvHeader);
using StreamWriter? slicesOutput = slicesCsv is null ? null : new StreamWriter(slicesCsv);
slicesOutput?.WriteLine(SliceRecorder.CsvHeader);

Console.WriteLine(
    $"OpenSWR AI version 7 features: {string.Join(",", features.OrderBy(f => f))}; hunt gate {huntGate.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
var results = new List<GameResult>();
var recorders = new List<(GameResult, SliceRecorder)>();
var total = Stopwatch.StartNew();
// Each game owns its state: its GameState and its two controllers' generators (the openswr controller draws nothing,
// the original AI gets its own UiRandom), so games are independent and may run at once. Process-wide UiRandom.Shared is
// not drawn by a match (checked at the end). The shared definitions are read-only; their Index maps are built once
// here, before any game.
definitions.Resolve(Refs.Stormtroopers);
GameReplay? replay = null;
if (replayFile is not null)
{
    try
    {
        using var reader = new StreamReader(replayFile);
        replay = GameReplay.Read(reader);
    }
    catch (Exception e) when (e is IOException or InvalidDataException)
    {
        Console.Error.WriteLine(e.Message);
        return 2;
    }
    LogHeader h = replay.Header;
    (galaxy, difficulty, parallel) = (h.GalaxySize, h.Difficulty, 1);
    // Without --days: to the log's last tick.
    days = daysGiven ? days : replay.LastDay + 1;
    Console.WriteLine(
        $"replay of {replayFile}: game version {h.GameVersion} (this build {GameLog.GameVersion}), player {h.PlayerSide}, opponent {h.Opponent}, AI generator state {h.AiRandomState}, logged to day {replay.LastDay}{(liveAi ? ", computer side live" : "")}");
}
var jobs = new List<(int Game, int Seed, Owner Side)>();
// A replay is one game; the side reported as openswr is the logged computer side.
if (replay is not null)
{
    jobs.Add((1, replay.Header.Seed,
    replay.Header.PlayerSide == Owner.Alliance ? Owner.Empire : Owner.Alliance));
}

for (int g = 0; g < games && replay is null; g++)
{
    int s = seed is { } first ? first + g : Match.DefaultSeeds[g % Match.DefaultSeeds.Length];
    foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
    {
        if (onlySide is null || side == onlySide)
        {
            jobs.Add((jobs.Count + 1, s, side));
        }
    }
}
// One game: its text and CSV lines are buffered, then written in game order.
(GameResult Result, SliceRecorder? Recorder, string Text, List<string> Csv) Run((int Game, int Seed, Owner Side) job)
{
    var text = new System.Text.StringBuilder();
    var lines = new List<string>();
    text.AppendLine(
        $"game {job.Game}: seed {job.Seed}, galaxy {galaxy}, difficulty {difficulty}, openswr plays {job.Side}, player settings column: {replay?.Header.PlayerSide ?? Match.PlayerSide}");
    SliceRecorder? recorder = slicesCsv is null ? null : new SliceRecorder();
    GameResult r = Match.Play(definitions, job.Game, job.Seed, job.Side, galaxy, difficulty, days, features: features,
        huntGate: huntGate, salt: salt, slices: recorder, replay: replay, liveAi: liveAi, row: c =>
    {
        text.AppendLine(Match.Row(c));
        if (output is not null)
        {
            lines.AddRange(Match.Csv(c));
        }
    });
    text.AppendLine(
        $"  result: {r.Result} (day {r.Day}, openswr share {r.OpenSWRShare:P1}, {r.Wall.TotalSeconds:F1} s)");
    text.AppendLine(Match.TickLine(r));
    if (recorder is not null)
    {
        text.AppendLine(
        $"  empire score: {recorder.Objectives.EmpireScore}, empire conditions {recorder.Objectives.EmpireMet} of 3 ({recorder.Objectives.EmpireScoreParts})");
        text.AppendLine(
            $"  alliance conditions {recorder.Objectives.AllianceMet} of 3 ({recorder.Objectives.AllianceScoreParts})");
    }

    text.AppendLine("  openswr missions: " + (r.Missions.Count == 0 ? "none"
        : string.Join(", ",
        r.Missions.Select(m
        => $"{Match.MissionName(m.Key)} {m.Value.Started} ({m.Value.Succeeded} ok / {m.Value.Failed} failed / {m.Value.Ended} foiled or ended early)"))));
    if (replay is not null)
    {
        text.AppendLine("  "
        + replay.Report().Replace(Environment.NewLine, Environment.NewLine + "  "));
    }

    return (r, recorder, text.ToString(), lines);
}
void Emit((GameResult Result, SliceRecorder? Recorder, string Text, List<string> Csv) done)
{
    Console.Write(done.Text);
    if (output is not null)
    {
        foreach (string line in done.Csv)
        {
            output.WriteLine(line);
        }
    }

    results.Add(done.Result);
    if (slicesOutput is not null)
    {
        foreach (string line in SliceRecorder.Csv(done.Result))
        {
            slicesOutput.WriteLine(line);
        }
    }

    if (done.Recorder is not null)
    {
        recorders.Add((done.Result, done.Recorder));
    }
}
if (parallel == 1)
{
    foreach ((int Game, int Seed, Owner Side) job in jobs)
    {
        Emit(Run(job));
    }
}
else
{
    // Up to `parallel` games at once; each finished game is written as soon as every earlier one is.
    using var gate = new SemaphoreSlim(parallel);
    var tasks = jobs.Select(job => Task.Run(async () =>
    {
        await gate.WaitAsync();
        try
        { return Run(job); }
        finally { gate.Release(); }
    })).ToList();
    foreach (Task<(GameResult Result, SliceRecorder? Recorder, string Text, List<string> Csv)>? task in tasks)
    {
        Emit(task.Result);
    }
}
if (UiRandom.Shared.State != -1)
{
    Console.Error.WriteLine(
    "warning: the process-wide UiRandom was drawn; parallel games may then differ from a serial run");
}

Console.WriteLine();
Console.Write(Match.Summary(results));
Console.Write(Match.TickTable(results));
Console.Write(MaintenanceProbe.Table(results));
Console.Write(ShipTypes.Table(results));
Console.Write(Retakes.Table(results));
if (slicesCsv is not null)
{
    Console.WriteLine();
    Console.Write(SliceRecorder.DiffTable(results));
    Console.WriteLine();
    Console.Write(SliceRecorder.ReasonTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.RefusalTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.IntelTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.AgentsTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.RespondTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.NoLaunchTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.TroopRoomTable(recorders));
    Console.WriteLine();
    Console.Write(SliceRecorder.UprisingAgeTable(results));
    Console.WriteLine();
    Console.Write(UprisingRecorder.Table([.. recorders.Select(x => (x.Item1, x.Item2.Uprisings))]));
    Console.WriteLine();
    Console.Write(BombardRecorder.Table([.. recorders.Select(x => (x.Item1, x.Item2.Bombard))]));
    Console.Write(BombardRecorder.AssaultTable([.. recorders.Select(x => (x.Item1, x.Item2.Bombard))]));
    Console.Write(BombardRecorder.DetailTable([.. recorders.Select(x => (x.Item1, x.Item2.Bombard))]));
    Console.WriteLine();
    Console.Write(ObjectivesRecorder.Table([.. recorders.Select(x => (x.Item1, x.Item2.Objectives))]));
    Console.WriteLine();
    Console.Write(FleetShapeRecorder.Table([.. recorders.Select(x => (x.Item1, x.Item2.FleetShape))]));
    Console.WriteLine();
    Console.Write(IdleProbeRecorder.Table([.. recorders.Select(x => (x.Item1, x.Item2.IdleProbes))], definitions));
    Console.WriteLine();
    Console.Write(AgentRecorder.Tables([.. recorders.Select(x => (x.Item1, x.Item2.Agents))],
        type => TypeName(definitions, type)));
    Console.WriteLine();
    Console.Write(CharacterRecorder.Tables([.. recorders.Select(x => (x.Item1, x.Item2.Characters))]));
}
Console.WriteLine($"total wall time {total.Elapsed.TotalSeconds:F1} s");
return 0;

// Special-force type by its ref, the mission kinds that accept it (from the masks), skills and maintenance.
static string TypeName(OpenSWR.Data.Dat.GameDefinitions d, uint type)
{
    SpecialForceRecord? f = d.SpecialForces.FirstOrDefault(x => x.Common.Ref == type);
    if (f is null)
    {
        return $"{Family.Of(type)}:{SdRef.IndexOf(type)}";
    }

    IEnumerable<string> kinds = d.Missions
        .Where(r => !r.Unlisted && f.MissionMask != 0 && r.AllowsSpecialForce(f.MissionMask))
        .Select(r => OpenSWR.Sim.Family.Of(r.Common.Ref)).Distinct().Order()
        .Select(k => Match.MissionName((MissionKind)k)[..3]);
    return $"{Family.Of(type)}:{SdRef.IndexOf(type)} {string.Join("+", kinds)} e{f.Skills.Espionage.Base}c{f.Skills.Combat.Base}m{f.MaintenanceCost}";
}
