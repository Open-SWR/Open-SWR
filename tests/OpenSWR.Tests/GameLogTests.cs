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

    /// <summary>
    /// With human-action logging on, a human mission command gets a detail block: the mission kind, the resolved names,
    /// and every team member and decoy with its role and loyalty.
    /// </summary>
    [GameFact]
    public void HumanActionLogDetailsAMission()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 1, 0, Seed), Definitions);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Sides[Owner.Alliance].Speed = TicksPerDay;

        Character[] characters = [.. game.Characters.Where(c => c.Skills[SkillIndex.Loyalty] > 0).Take(2)];
        StarSystem target = game.Systems.First();
        MissionRecord mission = Definitions.Missions.First(m
            => (MissionKind)Family.Of(m.Common.Ref) == MissionKind.Espionage);
        var kind = (MissionKind)Family.Of(mission.Common.Ref);

        var text = new StringWriter();
        using (GameLog.Attach(game, text, name: o => $"NAME{o.Id}", humanDetail: true))
        {
            game.Clock.Submit(new Command(CommandType.CreateMission, Owner.Alliance)
            {
                Targets = [(characters[0], GroupMode.Object)],
                Decoys = [characters[1]],
                ArgRef = target,
                Fields = [0, 0, mission.Common.Ref],
            });
            while (game.Clock.DispatchOne(game))
            { }
        }

        string log = text.ToString();
        Assert.Contains("\"human\":{", log);
        Assert.Contains($"\"mission\":\"{kind}\"", log);
        Assert.Contains($"\"target\":\"NAME{target.Id}\"", log);
        Assert.Contains("\"role\":\"team\"", log);
        Assert.Contains("\"role\":\"decoy\"", log);
        Assert.Contains($"\"name\":\"NAME{characters[0].Id}\"", log);
        Assert.Contains("\"loyalty\":", log);
    }

    /// <summary>A new game with a human Alliance and a computer Empire, for logging single commands.</summary>
    static GameState HumanGame()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 1, 0, Seed), Definitions);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = new ComputerController(Owner.Empire);
        return game;
    }

    /// <summary>Runs the command as the strategy screen does with a player's order and returns its log line.</summary>
    static string LoggedLine(GameState game, StringWriter text, Command command)
    {
        game.Clock.Submit(command);
        while (game.Clock.DispatchOne(game))
        { }

        return text.ToString().Split('\n').Last(l => l.Contains("\"command\":"));
    }

    static Command Rename(GameState game, Owner side) => new(CommandType.Rename, side)
    {
        Targets = [(game.Characters.First(), GroupMode.Object)],
        Text = "Renamed",
    };

    /// <summary>A human command that is not a mission lists its units with the role unit and names no mission.</summary>
    [GameFact]
    public void HumanNonMissionCommandListsUnits()
    {
        GameState game = HumanGame();
        var text = new StringWriter();
        using var log = GameLog.Attach(game, text, humanDetail: true);
        string line = LoggedLine(game, text, Rename(game, Owner.Alliance));
        Assert.Contains("\"human\":{", line);
        Assert.Contains("\"role\":\"unit\"", line);
        Assert.DoesNotContain("\"mission\":", line);
    }

    /// <summary>A mission order without a mission type names no mission kind.</summary>
    [GameFact]
    public void TypelessMissionNamesNoMission()
    {
        GameState game = HumanGame();
        var text = new StringWriter();
        using var log = GameLog.Attach(game, text, humanDetail: true);
        string line = LoggedLine(game, text, new Command(CommandType.CreateMission, Owner.Alliance)
        {
            Targets = [(game.Characters.First(), GroupMode.Object)],
            ArgRef = game.Systems.First(),
            Fields = [0, 0, 0],
        });
        Assert.Contains("\"human\":{", line);
        Assert.DoesNotContain("\"mission\":", line);
    }

    /// <summary>A computer side's command gets no detail block, even with human-action logging on.</summary>
    [GameFact]
    public void ComputerCommandHasNoHumanDetail()
    {
        GameState game = HumanGame();
        var text = new StringWriter();
        using var log = GameLog.Attach(game, text, humanDetail: true);
        string line = LoggedLine(game, text, Rename(game, Owner.Empire));
        Assert.DoesNotContain("\"human\":", line);
    }

    /// <summary>Human-action logging switched on during a game applies from the next command.</summary>
    [GameFact]
    public void HumanDetailSwitchedOnAppliesToTheNextCommand()
    {
        GameState game = HumanGame();
        var text = new StringWriter();
        using var log = GameLog.Attach(game, text);
        string before = LoggedLine(game, text, Rename(game, Owner.Alliance));
        log.HumanDetail = true;
        string after = LoggedLine(game, text, Rename(game, Owner.Alliance));
        Assert.DoesNotContain("\"human\":", before);
        Assert.Contains("\"human\":{", after);
    }

    /// <summary>Without human-action logging, a command line carries no detail block.</summary>
    [GameFact]
    public void NoHumanDetailByDefault()
    {
        string log = LoggedGame();
        Assert.DoesNotContain("\"human\":", log);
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
