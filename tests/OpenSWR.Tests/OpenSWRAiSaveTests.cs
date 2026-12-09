using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Save and load of the controller, the controller kind switch and the save of marks and choices.</summary>
public class OpenSWRAiSaveTests(ITestOutputHelper output) : OpenSWRAiTests(output)
{
    /// <summary>A save taken mid-game loads back into the same controller state and saves byte-equal again.</summary>
    [GameFact]
    public void SaveAndLoadKeepTheController()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        while (game.Day < 60 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        output.WriteLine($"day {game.Day}: commands {ai.Recorded().IssueTrace!.Count(t => t.Result.Success)}, refused {ai.Recorded().IssueTrace!.Count(t => !t.Result.Success)}, " +
            $"staging {ai.Staging?.Ref}, target {ai.Target?.Ref}, refusals remembered {ai.Refusals}");
        Assert.Contains(ai.Recorded().IssueTrace!, t => t.Result.Success);
        byte[] first = Save(game);
        GameState loaded = Load(first);
        Assert.Equal(ComputerOpponent.OpenSWR, loaded.Settings.Opponent);
        OpenSWRController b = Assert.IsType<OpenSWRController>(loaded.Controllers[Owner.Empire]);
        Assert.IsType<ComputerController>(loaded.Controllers[Owner.Alliance]);
        Assert.Equal((ai.Issued, ai.Decided, ai.Staging?.Ref, ai.Target?.Ref, ai.Refusals, ai.Save().ToJsonString()),
            (b.Issued, b.Decided, b.Staging?.Ref, b.Target?.Ref, b.Refusals, b.Save().ToJsonString()));
        Assert.Equal(Text(first), Text(Save(loaded)));
        // The loaded game goes on.
        while (loaded.Day < 70 && !loaded.GameOver)
        {
            loaded.Clock.Step(loaded);
        }

        Assert.Equal(Text(Save(loaded)), Text(Save(Load(Save(loaded)))));
    }

    /// <summary>
    /// The refusal memory saves each command type by name, loads back into the same refusals and saves byte-equal; a
    /// type saved as a number is refused.
    /// </summary>
    [GameFact]
    public void RefusalsSaveByName()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        game.Clock.Step(game);
        Character c = game.Characters.First(x => x.Owner == Owner.Empire && x.Existing && !x.OnMission);
        uint espionage = game.Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage)
            .Common.Ref;
        // A character is no espionage target.
        var refused = new Command(CommandType.CreateMission, Owner.Empire)
        {
            Targets = [(c, GroupMode.Object)],
            ArgRef = c,
            Fields = [0, 0, espionage]
        };
        Assert.False(ai.Desk.Valid(game, refused));
        JsonObject saved = ai.Save();
        Assert.Contains(saved["refused"]!.AsArray(), e => (string)e![0]! == nameof(CommandType.CreateMission));
        var copy = new OpenSWRController(Owner.Empire);
        copy.Load(game, 0, ai.Save());
        Assert.True(copy.Desk.Refused(refused));
        Assert.Equal(saved.ToJsonString(), copy.Save().ToJsonString());
        JsonObject numbered = ai.Save();
        numbered["refused"]![0]![0] = 7;
        Assert.ThrowsAny<Exception>(() => new OpenSWRController(Owner.Empire).Load(game, 0, numbered));
    }

    /// <summary>
    /// The system values are saved: after a load the next refresh has the values of the decision before the save as
    /// its previous values.
    /// </summary>
    [GameFact]
    public void SystemValuesSurviveLoad()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        while (game.Day < 30 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        var values = ai.SystemValues.Values.OrderBy(e => e.Key).ToList();
        Assert.NotEmpty(values);
        GameState loaded = Load(Save(game));
        var b = (OpenSWRController)loaded.Controllers[Owner.Empire];
        b.SystemValues.RefreshValues(loaded);
        Assert.Equal(values, b.SystemValues.PreviousValues.OrderBy(e => e.Key).ToList());
    }

    /// <summary>
    /// The launcher's pairing: a human side (no advisor) against the OpenSWR AI; the save has no computer object.
    /// </summary>
    [GameFact]
    public void SaveAndLoadAgainstHuman()
    {
        GameState game = NewGame(532947196, Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance) { Rand = _ => 0 };
        while (game.Day < 40 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        byte[] first = Save(game);
        GameState loaded = Load(first);
        Assert.IsType<HumanController>(loaded.Controllers[Owner.Alliance]);
        Assert.IsType<OpenSWRController>(loaded.Controllers[Owner.Empire]);
        Assert.Equal(Text(first), Text(Save(loaded)));
        while (loaded.Day < 50 && !loaded.GameOver)
        {
            loaded.Clock.Step(loaded);
        }

        Assert.Equal(Text(Save(loaded)), Text(Save(Load(Save(loaded)))));
    }

    /// <summary>
    /// Foil marks appear in a real game (seed 532947196, openswr Alliance) and save gives load gives save stays
    /// byte-equal with them.
    /// </summary>
    [GameFact]
    public void FoilMarksSaveByteEqual()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame();
        // The foil comes with the plain steps on this seed; the game's default steps play it differently.
        ai.Features = [];
        while (game.Day < 800 && !game.GameOver && !ai.Save().ContainsKey("foilMarks"))
        {
            game.Clock.Step(game);
        }

        Assert.True(ai.Save().ContainsKey("foilMarks"), "no foil by day 800");
        output.WriteLine($"day {game.Day}: {ai.Save()["foilMarks"]!.ToJsonString()}");
        byte[] first = Save(game);
        GameState loaded = Load(first);
        Assert.Equal(Text(first), Text(Save(loaded)));
        Assert.Equal(ai.Save().ToJsonString(),
            ((OpenSWRController)loaded.Controllers[Owner.Alliance]).Save().ToJsonString());
    }

    /// <summary>A save from before the `seen` field (removed from the text) loads, and the AI goes on.</summary>
    [GameFact]
    public void OldSaveWithoutSeenLoads()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        while (game.Day < 20 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        string text = System.Text.Encoding.UTF8.GetString(Save(game));
        string old = Regex.Replace(text, ",\"seen\":\\[(\\[[0-9]+,[0-9]+\\],?)*\\]", "");
        Assert.NotEqual(text, old);
        GameState loaded = Load(System.Text.Encoding.UTF8.GetBytes(old));
        Assert.IsType<OpenSWRController>(loaded.Controllers[Owner.Empire]);
        while (loaded.Day < 30 && !loaded.GameOver)
        {
            loaded.Clock.Step(loaded);
        }
    }

    /// <summary>Save gives load gives save byte-equal after chat lines were posted (the chat state is saved).</summary>
    [GameFact]
    public void SaveAndLoadWithChatLines()
    {
        (GameState game, OpenSWRController _) = AgainstHuman(874334749, Owner.Empire);
        while (game.Day < 150 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        Assert.Contains(game.Log, m => m.Category == MessageCategory.Chat);
        byte[] first = Save(game);
        GameState loaded = Load(first);
        Assert.Equal(Text(first), Text(Save(loaded)));
        ((OpenSWRController)loaded.Controllers[Owner.Empire]).Taunts = OpenSWRTaunts.Parse(File.ReadAllText(TauntFile));
        while (loaded.Day < 200 && !loaded.GameOver)
        {
            loaded.Clock.Step(loaded);
        }

        Assert.Equal(Text(Save(loaded)), Text(Save(Load(Save(loaded)))));
    }

    /// <summary>A game with the original computer opponent writes no opponent field into its save.</summary>
    [GameFact]
    public void OriginalChoiceIsNotSaved()
    {
        GameState game = Sim.NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        Assert.DoesNotContain("opponent", System.Text.Encoding.UTF8.GetString(Save(game)));
    }

    /// <summary>A save naming an unknown controller kind is refused with an error.</summary>
    [GameFact]
    public void UnknownControllerKindIsAnError()
    {
        GameState game = NewGame(532947196, Owner.Alliance);
        game.Clock.Step(game);
        string text = System.Text.Encoding.UTF8.GetString(Save(game));
        Assert.Contains("\"kind\":4", text);
        byte[] bad = System.Text.Encoding.UTF8.GetBytes(text.Replace("\"kind\":4", "\"kind\":9"));
        Assert.Throws<InvalidDataException>(() => Load(bad));
    }
}
