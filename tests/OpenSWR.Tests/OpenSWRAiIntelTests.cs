using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent teams: the join rule and the cap; View.Updated; unscouted systems.</summary>
public class OpenSWRAiIntelTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game(Owner side)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        Owner other = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        game.Controllers[side] = ai;
        game.Controllers[other] = new HumanController(other);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        return (game, ai);
    }

    static uint Kind(Command c) => Family.Of(c.Fields[2]);

    static byte[] Save(GameState game)
    {
        using var stream = new MemoryStream();
        SaveGame.Save(game, stream);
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

    /// <summary>
    /// A team with a known detector takes a special-force decoy when the decoy's worth gain is at least MinJoinGain of
    /// the target's value.
    /// </summary>
    [GameFact]
    public void DecoyJoinsAtMinJoinGain()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        game.Clock.Step(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        StarSystem at = game.Systems.First(s => s.Owner == Owner.Empire);
        var sf = (Agent)Objects.Create(game,
            Definitions.SpecialForces.Where(f => f.Empire != 0).OrderByDescending(f => f.Skills.Espionage.Base).First()
            .Common.Ref,
            Owner.Empire, at, completed: true);
        Character agent = game.Characters.Where(c => c.Owner == Owner.Empire && c.Existing && !c.Captured)
            .OrderBy(c => c.Key).First();
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        var known = new OpenSWRController.CovertKnown([new OpenSWRController.Detector(30, 50)], []);
        foreach (int value in new[] { 50, 200, 1000, 5000 })
        {
            int attempt = ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, agent, target);
            double alone = OpenSWRController.TeamWorth(game, [agent], [attempt], value, known, []);
            double decoyed = OpenSWRController.TeamWorth(game, [agent], [attempt], value, known, [sf]);
            (List<Agent> team, List<Agent> decoys, double worth) = ai.CharacterMissions.GrowTeam(game, k,
                MissionKind.Sabotage, target, value, known, null, agent, [sf], (_, _) => true);
            output.WriteLine($"value {value}: worth {alone:F2} → with decoy {decoyed:F2} (gain {decoyed - alone:F2}, min {MissionStep.MinJoinGain * value:F2}); decoys {decoys.Count}");
            bool joins = decoyed > alone && decoyed - alone >= MissionStep.MinJoinGain * value;
            Assert.Equal(joins, decoys.Contains(sf));
            Assert.Equal([agent], team);
            if (value == 5000)
            {
                Assert.True(joins, "the decoy does not join a high-value target");
            }
        }
        // No detector known: no decoy.
        Assert.Empty(ai.CharacterMissions.GrowTeam(game, k, MissionKind.Sabotage, target, 5000,
            OpenSWRController.CovertKnown.None, null, agent, [sf], (_, _) => true).Decoys);
    }

    /// <summary>
    /// An espionage team stays within MaxTeamSmall (3): the cap, and every espionage the AI orders over 200 days.
    /// </summary>
    [GameFact]
    public void EspionageTeamWithinThree()
    {
        Assert.Equal(3, OpenSWRController.MaxTeamSmall);
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        Assert.Equal(3, OpenSWRController.TeamCap(MissionKind.Espionage, game.Systems[0]));
        game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = _ => 0 };
        while (game.Day < 200 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        var spying = ai.Recorded()
            .IssueTrace!.Where(t => t.Result.Success && t.Command.Type == CommandType.CreateMission
            && Kind(t.Command) == 82).Select(t => t.Command).ToList();
        output.WriteLine($"espionage orders {spying.Count}");
        Assert.NotEmpty(spying);
        Assert.All(spying, c => Assert.InRange(c.Targets.Count + c.Decoys.Count, 1, OpenSWRController.MaxTeamSmall));
    }

    /// <summary>
    /// View.Updated: a frozen-view write sets it to the day; a live view counts as today; it survives save, load, save
    /// byte-equal.
    /// </summary>
    [GameFact]
    public void ViewUpdatedSetAndSaved()
    {
        (GameState game, OpenSWRController _) = Game(Owner.Alliance);
        while (game.Day < 5)
        {
            game.Clock.Step(game);
        }

        StarSystem s = game.Systems.First(x => x.Owner == Owner.Empire && !Knowledge.IsLive(x, Owner.Alliance));
        int before = Knowledge.UpdatedDay(game, s, Owner.Alliance);
        Assert.True(before < game.Day);
        // A full knowledge update (espionage's mode 10) writes the frozen view.
        Knowledge.Update(game, s, 10, Owner.Alliance);
        Assert.Equal(game.Day, game.Views[(s, Owner.Alliance)].Updated);
        Assert.Equal(game.Day, Knowledge.UpdatedDay(game, s, Owner.Alliance));
        StarSystem own = game.Systems.First(x => x.Owner == Owner.Alliance);
        Assert.True(Knowledge.IsLive(own, Owner.Alliance));
        Assert.Equal(game.Day, Knowledge.UpdatedDay(game, own, Owner.Alliance));
        int day = game.Day;
        byte[] save = Save(game);
        Assert.Contains("\"updated\":", System.Text.Encoding.UTF8.GetString(save));
        GameState loaded = Load(save);
        Assert.Equal(day, loaded.Views[(loaded.Systems.First(x => x.Ref == s.Ref), Owner.Alliance)].Updated);
        Assert.Equal(Text(save), Text(Save(loaded)));
    }

    /// <summary>
    /// GitHub issue 1: on day 1 an enemy system the side never looked at (setup views included) is not fresh; a live
    /// one is.
    /// </summary>
    [GameFact]
    public void UnscoutedEnemySystemIsNotFreshOnDayOne()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        Assert.Equal(1, game.Day);
        var enemy = game.Systems.Where(s => s.Owner == Owner.Alliance && !Knowledge.IsLive(s, Owner.Empire)).ToList();
        Assert.NotEmpty(enemy);
        Assert.All(enemy, s => Assert.True(ai.Queries.Unscouted(game, s)));
        Assert.All(enemy, s => Assert.False(ai.Queries.Fresh(game, s)));
        StarSystem own = game.Systems.First(s => s.Owner == Owner.Empire && Knowledge.IsLive(s, Owner.Empire));
        Assert.True(ai.Queries.Fresh(game, own));
    }
}
