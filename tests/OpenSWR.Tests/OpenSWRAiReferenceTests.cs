using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The reference games run alone: no other test runs while they play.</summary>
[CollectionDefinition("AiReference", DisableParallelization = true)]
public sealed class AiReferenceCollection;

/// <summary>
/// Reference games for behaviour-preserving refactors of the OpenSWR AI (env OPENSWR_AI_REFERENCE = a folder outside
/// the repo). The AI plays each side against the original AI with no measurement hooks attached, as in the game; the
/// whole save is written every 50 days. The first run writes the saves, later runs compare every save byte for byte, so
/// a change in play, in the AI's saved state or in its key order fails.
/// </summary>
[Collection("AiReference")]
public class OpenSWRAiReferenceTests
{
    const string Folder = "OPENSWR_AI_REFERENCE";

    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A whole Empire game, played to its end (or day 4000) twice: with every measurement log on, as aimatch plays, and
    /// with none, as the game plays. Every 100 days the saves must be equal, so measurement never changes play, late
    /// game included.
    /// </summary>
    [GameTheory]
    [InlineData(200001, Owner.Empire)]
    [InlineData(200003, Owner.Empire)]
    public void RecorderChangesNothingToTheEnd(int seed, Owner openswr)
    {
        if (Environment.GetEnvironmentVariable(Folder) is not { Length: > 0 })
        {
            return;
        }

        List<string> Saves(bool recorder)
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, seed), Definitions);
            foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
            {
                int state = seed ^ (int)side;
                var ui = new UiRandom(() => state);
                game.Controllers[side] = side == openswr
                    ? new OpenSWRController(side) { Recorder = recorder ? TestRecorder.AllOn() : null }
                    : new ComputerController(side) { Rand = n => ui.Rand(n) };
                game.Sides[side].Speed = 12;
            }

            var saves = new List<string>();
            while (game.Day < 4000 && !game.GameOver)
            {
                int day = game.Day;
                game.Clock.Step(game);
                if (game.Day != day && (game.Day % 100 == 0 || game.GameOver))
                {
                    using var stream = new MemoryStream();
                    SaveGame.Save(game, stream);
                    saves.Add(System.Text.RegularExpressions.Regex.Replace(
                        System.Text.Encoding.UTF8.GetString(stream.ToArray()), "\"uiRngState\":-?[0-9]+", ""));
                }
            }

            saves.Add($"day {game.Day}, game over {game.GameOver}, winner {game.Winner}");
            return saves;
        }

        List<string> without = Saves(false);
        List<string> with = Saves(true);
        Assert.Equal(without.Count, with.Count);
        for (int i = 0; i < without.Count; i++)
        {
            Assert.True(without[i] == with[i], $"differs at save {i}: {without[^1]}");
        }
    }

    /// <summary>Saves of whole computer games match the reference folder byte for byte; skipped without the
    /// folder.</summary>
    [GameTheory]
    [InlineData(200001, 2, 0, Owner.Empire, 600)]
    [InlineData(200001, 2, 0, Owner.Alliance, 600)]
    [InlineData(900001, 3, 1, Owner.Empire, 400)]
    [InlineData(800001, 1, 2, Owner.Alliance, 400)]
    public void SavesMatchTheReference(int seed, int galaxy, int difficulty, Owner openswr, int days)
    {
        // Only a refactor check: without the folder there is nothing to compare with.
        if (Environment.GetEnvironmentVariable(Folder) is not { Length: > 0 } folder)
        {
            return;
        }
        Directory.CreateDirectory(folder);
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, galaxy, difficulty, 0, seed), Definitions);
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            int state = seed ^ (int)side;
            var ui = new UiRandom(() => state);
            game.Controllers[side] = side == openswr ? new OpenSWRController(side)
                : new ComputerController(side) { Rand = n => ui.Rand(n) };
            game.Sides[side].Speed = 12;
        }
        while (game.Day < days && !game.GameOver)
        {
            int day = game.Day;
            game.Clock.Step(game);
            if (game.Day == day || game.Day % 50 != 0)
            {
                continue;
            }

            using var stream = new MemoryStream();
            SaveGame.Save(game, stream);
            // The process-wide UI generator's state depends on the tests that ran before; neither side here draws from
            // it.
            string save =
                System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(stream.ToArray()),
                "\"uiRngState\":-?[0-9]+", "");
            string path = Path.Combine(folder, $"{seed}-{galaxy}-{difficulty}-{openswr}-{game.Day}.json");
            if (!File.Exists(path))
            {
                File.WriteAllText(path, save);
            }
            else
            {
                Assert.True(File.ReadAllText(path) == save, $"save differs at day {game.Day}: {path}");
            }
        }
    }
}
