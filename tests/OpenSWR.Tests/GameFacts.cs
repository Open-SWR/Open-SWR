namespace OpenSWR.Tests;

/// <summary>Fact that runs only when the original game install is available (OPENSWR_GAME_DIR).</summary>
public sealed class GameFactAttribute : FactAttribute
{
    /// <summary>Skips the test when the game install or an extra input is missing.</summary>
    public GameFactAttribute(params string[] extraEnvVars) => Skip = GameDir.MissingInput(extraEnvVars);
}

/// <summary>Theory that runs only when the original game install is available.</summary>
public sealed class GameTheoryAttribute : TheoryAttribute
{
    /// <summary>Creates the theory; it runs only when the install and the extra env vars are available.</summary>
    public GameTheoryAttribute(params string[] extraEnvVars) => Skip = GameDir.MissingInput(extraEnvVars);
}

/// <summary>Location of the original game install used by the tests.</summary>
public static class GameDir
{
    /// <summary>Name of the environment variable that holds the game install folder.</summary>
    public const string EnvVar = "OPENSWR_GAME_DIR";
    /// <summary>Game install folder taken from the environment.</summary>
    public static string Path => Environment.GetEnvironmentVariable(EnvVar)!;
    /// <summary>Full path of a file inside the game install.</summary>
    public static string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>
    /// The skip reason when a required env var is missing, else null. With OPENSWR_REQUIRE_GAME=1 nothing is skipped: a
    /// test without its input fails, so a lost env var cannot give a green run that covers almost nothing.
    /// </summary>
    internal static string? MissingInput(string[] extraEnvVars)
    {
        if (Environment.GetEnvironmentVariable("OPENSWR_REQUIRE_GAME") == "1")
        {
            return null;
        }

        foreach (string name in extraEnvVars.Prepend(EnvVar))
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
            {
                return $"{name} not set";
            }
        }

        return null;
    }
}
