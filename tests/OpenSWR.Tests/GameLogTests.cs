using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The debug game log: a logged game replays from its log to the same game, day by day.</summary>
public class GameLogTests
{
    const int Days = 150;
    const int TicksPerDay = 12;
    const int Seed = 874334749;
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>The OpenSWR AI as Empire against the original AI, logged.</summary>
    static string LoggedGame()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 1, 0, Seed,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var rand = new UiRandom(() => Seed);
        game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = n => rand.Rand(n) };
        game.Controllers[Owner.Empire] = new OpenSWRController(Owner.Empire);
        foreach (Owner side in game.Controllers.Keys)
        {
            game.Sides[side].Speed = TicksPerDay;
        }

        var text = new StringWriter();
        bool ordered = false;
        using (GameLog.Attach(game, text))
        {
            while (game.Day < Days && !game.GameOver)
            {
                game.Clock.Step(game);
                if (ordered || game.Day < 20)
                {
                    continue;
                }
                // As the strategy screen does with a player's order: dispatched at once, between two clock steps.
                ordered = true;
                game.Clock.Submit(new Command(CommandType.GameSpeed, Owner.Alliance) { ArgInt = 2 * TicksPerDay });
                while (game.Clock.DispatchOne(game))
                { }
            }
        }

        Assert.Null(game.DebugLog);
        return text.ToString();
    }

    static GameReplay Replay(string log, bool live)
    {
        var replay = GameReplay.Read(new StringReader(log));
        GameState game = replay.Create(Definitions, live ? c => c.Kind == LogControllerKind.OpenSWR
            ? replay.LiveController(c) : null : null);
        while (game.Clock.Tick < replay.LastTick && !game.GameOver)
        {
            replay.BeforeStep();
            game.Clock.Step(game);
        }
        return replay;
    }

    /// <summary>A logged game plays again from its seed to the same days and battles.</summary>
    [GameFact]
    public void LoggedGameReplaysToTheSameGame()
    {
        string log = LoggedGame();
        // The game must have had a space battle, or the replay proves less.
        Assert.Contains("\"battle\":", log);
        Assert.Contains("\"gameVersion\":\"0.1.0", log);
        Assert.Contains("\"betweenSteps\":true", log);

        GameReplay replay = Replay(log, live: false);
        Assert.True(replay.DifferenceCount == 0, replay.Report());
        Assert.True(replay.DaysCompared >= Days - 2, replay.Report());

        // The OpenSWR AI decides again and makes the logged commands.
        GameReplay live = Replay(log, live: true);
        Assert.True(live.DifferenceCount == 0, live.Report());
    }

    /// <summary>A replay reports a command that differs from the log.</summary>
    [GameFact]
    public void ReplayReportsAChangedCommand()
    {
        string[] lines = LoggedGame().Split('\n');
        int first = Array.FindIndex(lines, l => l.Contains("\"type\":\"ProduceFacility\"")
            && l.Contains("\"ok\":true"));
        // One successful build order goes missing.
        lines = [.. lines.Where((_, i) => i != first)];
        GameReplay replay = Replay(string.Join('\n', lines), live: false);
        Assert.True(replay.DifferenceCount > 0);
    }

    /// <summary>A log of a loaded game is refused for replay.</summary>
    [Fact]
    public void LoadedLogIsRefused()
    {
        string header =
            "{\"header\":{\"format\":\"openswr-gamelog\",\"formatVersion\":1,\"loaded\":true,\"startDay\":40}}";
        var replay = GameReplay.Read(new StringReader(header));
        Assert.Throws<InvalidDataException>(() => replay.Create(null!));
    }
}
