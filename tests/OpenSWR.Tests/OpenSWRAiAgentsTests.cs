using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent agent rules: which special forces can take which missions, pool training, pivots, retries, and
/// ranking.
/// </summary>
public class OpenSWRAiAgentsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game(Owner side, bool control = true)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [], PivotEvents = [], RetryRecords = [] }
        };
        Owner other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        game.Controllers[side] = control ? ai : new HumanController(side);
        game.Controllers[other] = new HumanController(other);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        return (game, ai);
    }

    /// <summary>
    /// Rule 1: an invented special-force type gets exactly the kinds whose mission mask accepts it, and none for a side
    /// it lacks.
    /// </summary>
    [GameFact]
    public void CapabilitiesFromMasks()
    {
        (GameState game, OpenSWRController _) = Game(Owner.Alliance, control: false);
        MissionRecord espionage = OpenSWRController.TypeOf(game, MissionKind.Espionage)!;
        // Its lowest mission bit.
        uint bit = Enumerable.Range(0, 32).Select(k => (uint)Math.Pow(2, k)).First(espionage.AllowsSpecialForce);
        SpecialForceRecord invented = Definitions.SpecialForces[0] with { MissionMask = bit, Alliance = 1, Empire = 0 };
        var expected =
            new MissionKind[] { MissionKind.Espionage, MissionKind.Reconnaissance, MissionKind.InciteUprising,
                MissionKind.Rescue, MissionKind.Abduction, MissionKind.Assassination,
                MissionKind.Sabotage }.Where(k => OpenSWRController.TypeOf(game, k) is { } m
                && m.AllowsSpecialForce(bit)).ToList();
        List<MissionKind> kinds = OpenSWRController.KindsFor(game, Owner.Alliance, invented);
        output.WriteLine($"bit {bit}: kinds {string.Join(",", kinds.Select(k => ((uint)k).ToString()))}");
        Assert.Equal(expected, kinds);
        Assert.Contains(MissionKind.Espionage, kinds);
        Assert.Empty(OpenSWRController.KindsFor(game, Owner.Empire, invented));
        Assert.Empty(OpenSWRController.KindsFor(game, Owner.Alliance, invented with { MissionMask = 0 }));
    }

    /// <summary>
    /// Rule 2 (user decision): with the pool short of its target, espionage types come first and every buildable type
    /// gets a training order.
    /// </summary>
    [GameFact]
    public void ShortPoolTrainsEveryTypeEspionageFirst()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        game.Clock.Step(game);
        List<OpenSWRController.AgentType> types = ai.CharacterMissions.AgentTypes(game);
        List<(OpenSWRController.AgentType Type, int Missing)> shortfall = ai.CharacterMissions.PoolShortfall(game);
        output.WriteLine("shortfall "
            + string.Join(", ",
            shortfall.Select(x
            => $"{Family.Of(x.Type.Record.Common.Ref)}:{SdRef.IndexOf(x.Type.Record.Common.Ref)}{(x.Type.Espionage ? " esp" : "")} {x.Missing}")));
        Assert.Equal(types.Count, shortfall.Count);
        int lastEspionage = shortfall.FindLastIndex(x => x.Type.Espionage),
            firstOther = shortfall.FindIndex(x => !x.Type.Espionage);
        Assert.True(lastEspionage >= 0 && (firstOther < 0 || lastEspionage < firstOther));
        List<uint> Ordered()
            => [.. ai.Recorded()
            .IssueTrace!.Where(t => t.Result.Success && t.Command.Type == CommandType.ProduceTroop
            && Family.IsSpecialForce(t.Command.Fields[0])).Select(t => t.Command.Fields[0])];
        while (game.Day < 400 && !types.All(t => Ordered().Contains(t.Record.Common.Ref)))
        {
            game.Clock.Step(game);
        }

        List<uint> ordered = Ordered();
        output.WriteLine($"day {game.Day}");
        output.WriteLine("ordered " + string.Join(", ", ordered.Select(r => r.ToString())));
        Assert.All(types, t => Assert.Contains(t.Record.Common.Ref, ordered));
    }

    /// <summary>Rule 3: a vulnerable major character starts a pivot, and the pivot ends within PivotDays.</summary>
    [GameFact]
    public void PivotStartsAndEnds()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire, control: false);
        game.Clock.Step(game);
        Character major = game.Characters.First(c => c.Owner == Owner.Alliance
            && Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
            && Knowledge.Location(game, c, Owner.Empire) is StarSystem);
        Character agent = game.Characters.First(c => c.Owner == Owner.Empire && c.Existing);
        var others = game.Systems.Where(s => s.Owner == Owner.Alliance).Take(4)
            .Select((s, i) => new OpenSWRController.Covert(MissionKind.Sabotage, s, [agent], 5 + i, 0.7)).ToList();
        var pivot = new OpenSWRController.Covert(MissionKind.Abduction, major, [agent], 200,
            MissionStep.MinChance / 100.0, []);
        ai.CharacterMissions.StartPivots(game, [.. others, pivot]);
        Assert.Single(ai.CharacterMissions.Pivots);
        int start = game.Day;
        while (ai.CharacterMissions.Pivots.Count > 0 && game.Day <= start + MissionStep.PivotDays)
        {
            game.Clock.Step(game);
            ai.CharacterMissions.EndPivots(game);
        }
        output.WriteLine(string.Join("; ",
            ai.Recorded().PivotEvents!.Select(e => $"day {e.Day} {(e.Started ? "start" : "end")} {e.Reason}")));
        Assert.Empty(ai.CharacterMissions.Pivots);
        Assert.InRange(ai.Recorded().PivotEvents!.Last().Day - start, 0, MissionStep.PivotDays);
        // A low chance starts none.
        ai.CharacterMissions.StartPivots(game, [.. others, pivot with { Success = 0.1 }]);
        Assert.Empty(ai.CharacterMissions.Pivots);
    }

    /// <summary>
    /// Rule 4: a retry after a foil waits without decoys and goes with them (max(1, known detectors), within the cap).
    /// </summary>
    [GameFact]
    public void RetryWaitsWithoutDecoys()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire, control: false);
        game.Clock.Step(game);
        StarSystem at = game.Systems.First(s => s.Owner == Owner.Empire);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        uint type = Definitions.SpecialForces.First(f => f.Empire != 0).Common.Ref;
        var forces = Enumerable.Range(0, 3)
            .Select(_ => (Agent)Objects.Create(game, type, Owner.Empire, at, completed: true)).ToList();
        var known = new OpenSWRController.CovertKnown([new OpenSWRController.Detector(30, 50),
            new OpenSWRController.Detector(30, 50)], []);
        bool Any(List<Agent> t, List<Agent> d) => true;
        // No foil: a special-force agent needs no decoy.
        Assert.NotNull(ai.CharacterMissions.AgentDecoys(game, MissionKind.Sabotage, target, known, [forces[0]], [], [],
            Any, out _));
        ai.CharacterMissions.MarkFoiledTarget(target);
        Assert.Null(ai.CharacterMissions.AgentDecoys(game, MissionKind.Sabotage, target, known, [forces[0]], [], [],
            Any, out int shortBy));
        Assert.Equal(2, shortBy);
        (List<Agent> Team, List<Agent> Decoys)? go = ai.CharacterMissions.AgentDecoys(game, MissionKind.Sabotage,
            target, known, [forces[0]], [], forces.Skip(1), Any, out _);
        Assert.NotNull(go);
        Assert.Equal(2, go!.Value.Decoys.Count);
        // The cap: a team of 3 has no room, so no decoy is needed.
        Assert.NotNull(ai.CharacterMissions.AgentDecoys(game, MissionKind.Sabotage, target, known, [.. forces], [], [],
            Any, out _));
    }

    /// <summary>Rule 5: a 65 % candidate ranks before a higher-worth 45 % one.</summary>
    [GameFact]
    public void RankByChanceThenWorth()
    {
        (GameState game, OpenSWRController _) = Game(Owner.Empire, control: false);
        var s = game.Systems.Take(3).ToList();
        var low = new OpenSWRController.Covert(MissionKind.Sabotage, s[0], [], 100, 0.45);
        var high = new OpenSWRController.Covert(MissionKind.Sabotage, s[1], [], 10, 0.65);
        var higher = new OpenSWRController.Covert(MissionKind.Sabotage, s[2], [], 20, 0.62);
        Assert.Equal([higher, high, low], OpenSWRController.Rank([low, high, higher]));
    }

    /// <summary>
    /// Rule 7 (user decision): a sabotage goes to the character when its worth is higher, with a special-force decoy.
    /// </summary>
    [GameFact]
    public void SabotageGoesToTheBetterCharacterWithADecoy()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire, control: false);
        game.Clock.Step(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        StarSystem at = game.Systems.First(s => s.Owner == Owner.Empire);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        var force = (Agent)Objects.Create(game, Definitions.SpecialForces.First(f => f.Empire != 0).Common.Ref,
            Owner.Empire, at, completed: true);
        // A weak special force.
        force.Skills[SkillIndex.Espionage] = force.Skills[SkillIndex.Combat] = 1;
        var known = new OpenSWRController.CovertKnown([new OpenSWRController.Detector(5, 0)], []);
        var characters = game.Characters.Where(c => c.Owner == Owner.Empire && c.Existing && !c.Captured).Cast<Agent>()
            .ToList();
        OpenSWRController.Covert? pick = ai.CharacterMissions.FirstAgent(game, k, MissionKind.Sabotage, target, 200,
            known, null, characters, [force], _ => true);
        Assert.NotNull(pick);
        Character agent = Assert.IsAssignableFrom<Character>(pick!.Value.Team[0]);
        (List<Agent> Team, List<Agent> Decoys)? team = ai.CharacterMissions.AgentDecoys(game, MissionKind.Sabotage,
            target, known, [agent], [], [force], (_, _) => true, out _);
        Assert.NotNull(team);
        Assert.Contains(force, team!.Value.Decoys);
    }

    /// <summary>
    /// The Agents state (decoy shortfall, foiled targets, planned systems, pivots) survives save, load, save byte-equal
    /// mid-game.
    /// </summary>
    [GameFact]
    public void AgentsStateSurvivesSaveAndLoad()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = _ => 0 };
        while ((game.Day < 200 || ai.CharacterMissions.PlannedAt.Count == 0) && game.Day < 800 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        Assert.NotEmpty(ai.CharacterMissions.PlannedAt);
        output.WriteLine($"day {game.Day}: decoy shortfall {ai.CharacterMissions.DecoyShort}, pivots {ai.CharacterMissions.Pivots.Count}, planned {ai.CharacterMissions.PlannedAt.Count}");
        // What the run left empty is set through the hooks.
        if (ai.CharacterMissions.DecoyShort == 0)
        {
            ai.CharacterMissions.DecoyShort = 2;
        }

        ai.CharacterMissions.MarkFoiledTarget(game.Systems.First(s => s.Owner == Owner.Alliance));
        if (ai.CharacterMissions.Pivots.Count == 0)
        {
            Character major = game.Characters.First(c => c.Owner == Owner.Alliance
                && Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
                && Knowledge.Location(game, c, Owner.Empire) is StarSystem);
            Character agent = game.Characters.First(c => c.Owner == Owner.Empire && c.Existing);
            ai.CharacterMissions.StartPivots(game,
                [new OpenSWRController.Covert(MissionKind.Abduction, major, [agent], 200, 0.5, [])]);
        }
        Assert.NotEmpty(ai.CharacterMissions.Pivots);
        static byte[] Save(GameState g)
        {
            using var stream = new MemoryStream();
            SaveGame.Save(g, stream);
            return stream.ToArray();
        }
        static GameState Load(byte[] save)
        {
            using var stream = new MemoryStream(save);
            return SaveGame.Load(stream, Definitions, _ => _ => 0);
        }
        static string Text(byte[] b)
            => System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        byte[] save = Save(game);
        string text = System.Text.Encoding.UTF8.GetString(save);
        foreach (string key in new[] { "decoyShort", "foiledTargets", "plannedAt", "pivots" })
        {
            Assert.Contains($"\"{key}\":", text);
        }

        GameState loaded = Load(save);
        Assert.Equal(Text(save), Text(Save(loaded)));
        var back = (OpenSWRController)loaded.Controllers[Owner.Empire];
        Assert.Equal(ai.CharacterMissions.Pivots, back.CharacterMissions.Pivots);
        Assert.Equal(ai.CharacterMissions.DecoyShort, back.CharacterMissions.DecoyShort);
    }
}
