using Godot;
using OpenSWR.Sim;

/// <summary>
/// The debug game log of the strategy screen: one file per started or loaded game under user://gamelogs.
/// </summary>
public partial class MainScreen
{
    const string GameLogFolder = "user://gamelogs";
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
            string file = System.IO.Path.Combine(folder,
                $"game-{System.DateTime.Now:yyyyMMdd-HHmmss}-seed{game.Settings.Seed}.jsonl");
            _gameLog = GameLog.Attach(game, new System.IO.StreamWriter(file), loaded);
            GD.Print("game log: " + file);
        }
        catch (System.Exception ex) when (ex is System.IO.IOException or System.UnauthorizedAccessException)
        {
            GD.PushWarning("no game log: " + ex.Message);
        }
    }

    /// <summary>Releases what the main screen holds when it leaves the scene tree.</summary>
    public override void _ExitTree() => _gameLog?.Dispose();
}
