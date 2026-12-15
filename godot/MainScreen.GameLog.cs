using System.Linq;
using Godot;
using OpenSWR.Sim;

/// <summary>
/// The debug game log of the strategy screen: one file per started or loaded game under user://gamelogs.
/// </summary>
public partial class MainScreen
{
    const string GameLogFolder = "user://gamelogs";
    // Older logs are deleted when a new one starts.
    const int KeptGameLogs = 20;
    GameLog? _gameLog;

    /// <summary>
    /// Ends the previous game's log and starts the log of <paramref name="game"/>: every command of both sides and
    /// every battle, for playing the game again in the benchmark runner. Call it after the controllers are attached and
    /// before the first tick. env OPENSWR_GAME_LOG=0 turns the log off. A log that cannot be written is a warning, not
    /// an error.
    /// </summary>
    void StartGameLog(GameState game, bool loaded)
    {
        _gameLog?.Dispose();
        _gameLog = null;
        if (System.Environment.GetEnvironmentVariable("OPENSWR_GAME_LOG") == "0")
        {
            return;
        }

        try
        {
            string folder = ProjectSettings.GlobalizePath(GameLogFolder);
            System.IO.Directory.CreateDirectory(folder);
            string name = $"game-{System.DateTime.Now:yyyyMMdd-HHmmss}-seed{game.Settings.Seed}";
            string file = System.IO.Path.Combine(folder, $"{name}.jsonl");
            // Two games started in the same second each keep their own log.
            for (int n = 2; System.IO.File.Exists(file); n++)
            {
                file = System.IO.Path.Combine(folder, $"{name}-{n}.jsonl");
            }

            _gameLog = GameLog.Attach(game, new System.IO.StreamWriter(new System.IO.FileStream(file,
                System.IO.FileMode.CreateNew)), loaded, o => ObjectName(o, title: false),
                FrontSettings.HumanActionLog);
            GD.Print($"game log: {file}");
            DeleteOldGameLogs(folder, file);
        }
        catch (System.Exception ex) when (ex is System.IO.IOException or System.UnauthorizedAccessException)
        {
            GD.PushWarning($"no game log: {ex.Message}");
        }
    }

    /// <summary>
    /// Takes over the Log Player Actions option when the screen comes back from the options screen (which takes it out
    /// of the tree), so a change made during a game applies to the running log.
    /// </summary>
    void ApplyLogOption()
    {
        if (_gameLog is not null)
        {
            _gameLog.HumanDetail = FrontSettings.HumanActionLog;
        }
    }

    /// <summary>Deletes all but the newest game logs; the log just started is always kept.</summary>
    static void DeleteOldGameLogs(string folder, string current)
    {
        foreach (string old in System.IO.Directory.GetFiles(folder, "*.jsonl").Where(f => f != current)
            .OrderByDescending(System.IO.File.GetLastWriteTimeUtc).Skip(KeptGameLogs - 1))
        {
            try
            {
                System.IO.File.Delete(old);
            }
            catch (System.Exception ex) when (ex is System.IO.IOException or System.UnauthorizedAccessException)
            {
                GD.PushWarning($"old game log not deleted: {ex.Message}");
            }
        }
    }
}
