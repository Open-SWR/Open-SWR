using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent objectives: the abduction gate and the HQ siege, and their save fields.</summary>
public class OpenSWRAiHuntGateTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    static (GameState Game, OpenSWRController Ai) Game(Owner side)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    static StarSystem HqSystem(GameState game)
        => game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
        .MinBy(o => o.Key)!.System!;

    /// <summary>
    /// The gate refuses an abduction of Vader by an agent with EnhCombat 120 against Vader's 220 (gate 0.25): the
    /// estimate is at most T(ABDCMSTB, 120 - 220), and the target then waits.
    /// </summary>
    [GameFact]
    public void VaderAbductionRefusedAtGate()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Alliance);
        Character vader = game.Known.Vader!;
        // Where Vader sits (his home system).
        var coruscant = (StarSystem)Missions.Location(vader)!;
        Knowledge.Update(game, coruscant, KnowledgeMode.Everything, Owner.Alliance);
        game.Clock.Flush(game);
        var k = new OpenSWRController.Known(game, Owner.Alliance);
        Character agent = game.Characters.Where(c => c.Owner == Owner.Alliance && c.Existing && !c.OnMission)
            .OrderBy(c => c.Key).First(c => c.Ref != Refs.Luke);
        agent.Skills[SkillIndex.Combat] = 120;
        (agent.ForceRank, agent.ForceBonus) = (0, 0);
        int vaderCombat = Missions.Enhanced(game, vader, SkillIndex.Combat);
        output.WriteLine($"agent {Family.Of(agent.Ref)}:{SdRef.IndexOf(agent.Ref)} EnhCombat {Missions.Enhanced(game, agent, SkillIndex.Combat)}, Vader EnhCombat {vaderCombat} (definition base {vader.Definition.Skills.Combat.Base})");
        Assert.Equal(120, Missions.Enhanced(game, agent, SkillIndex.Combat));
        OpenSWRController.CovertKnown known = ai.CharacterMissions.KnownAt(game, k, coruscant, true, null);
        double estimate = ai.CharacterMissions.HuntEstimate(game, [agent], [], vader, known);
        int cap = Math.Clamp(Missions.Table(game, "ABDCMSTB", 120 - 220) ?? 0, 0, 100);
        output.WriteLine($"estimate {estimate:F3}, T(ABDCMSTB, -100) = {cap}");
        Assert.True(estimate <= cap / 100.0);
        Assert.True(estimate < OpenSWRController.MinHuntSuccess);
        Assert.Same(coruscant, Knowledge.Location(game, vader, Owner.Alliance));
        Assert.DoesNotContain(ai.CharacterMissions.HuntAbductions(game, k, [agent], new HashSet<GameObject?>(),
            new Claims()), x => x.Target == vader);
    }

    /// <summary>
    /// The gate passes an abduction of Mon Mothma alone in a system with no enemy units (Vader as the agent).
    /// </summary>
    [GameFact]
    public void MothmaAlonePasses()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        Character mothma = game.Known.Mothma!;
        Character vader = game.Known.Vader!;
        StarSystem empty = game.Systems.Where(s => s.Owner != Owner.Alliance
            && !s.Contents.Any(x => x.Owner == Owner.Alliance
            && (x is Fleet { Contents.Count: > 0 } || Family.Of(x.Type) is >= Families.Troop
            and < Families.MajorCharacter))).OrderBy(s => s.Key).First();
        Objects.SetParent(game, mothma, empty);
        Knowledge.Update(game, empty, KnowledgeMode.Everything, Owner.Empire);
        game.Clock.Flush(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Same(empty, Knowledge.Location(game, mothma, Owner.Empire));
        Assert.DoesNotContain(k.Contents(empty), v => v.Owner == Owner.Alliance && v.Object != mothma);
        List<OpenSWRController.Covert> abductions = ai.CharacterMissions.HuntAbductions(game, k, [vader],
            new HashSet<GameObject?>(), new Claims());
        output.WriteLine(string.Join(", ",
            abductions.Select(x => $"{Family.Of(x.Target.Ref)}:{SdRef.IndexOf(x.Target.Ref)} {x.Success:F3}")));
        OpenSWRController.Covert x = Assert.Single(abductions, a => a.Target == mothma);
        Assert.True(x.Success >= OpenSWRController.MinHuntSuccess);
        Assert.Contains(vader, x.Team);
    }

    /// <summary>
    /// An HQ siege group (Empire) loads at least the attack troops plus the garrison requirement at its share there.
    /// </summary>
    [GameFact]
    public void HqSiegeLoadsAttackTroopsPlusRequirement()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        StarSystem hq = HqSystem(game);
        Knowledge.Update(game, hq, KnowledgeMode.Everything, Owner.Empire);
        game.Clock.Flush(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        int attack = ai.Queries.AttackTroopsFor(k, hq),
            requirement = Systems.BaseRequirement(game, 100 - Knowledge.See(game, hq, Owner.Empire).Support);
        output.WriteLine($"attack troops {attack}, requirement {requirement}");
        Assert.True(requirement > 0);
        Assert.Equal(attack + requirement, ai.Swarm.SiegeTroopsFor(game, k, hq));
    }

    /// <summary>
    /// The objective state (hunt waits, and the siege target and HQ ruins when set) survives save, load, save
    /// byte-equal.
    /// </summary>
    [GameFact]
    public void ObjectiveStateRoundTrips()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 200001,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Empire);
        game.Controllers[Owner.Empire] = ai;
        int ui = 200000;
        var rand = new UiRandom(() => ui);
        game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = n => rand.Rand(n) };
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        while (game.Day < 150 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        string j = ai.Save().ToJsonString();
        output.WriteLine(j.Length > 400 ? j[..400] : j);
        Assert.Contains("\"huntWait\"", j);
        var copy = new OpenSWRController(Owner.Empire);
        copy.Load(game, 0, ai.Save());
        Assert.Equal(j, copy.Save().ToJsonString());
        using var a = new MemoryStream();
        SaveGame.Save(game, a);
        using var b = new MemoryStream(a.ToArray());
        GameState loaded = SaveGame.Load(b, Definitions, _ => _ => 0);
        using var c = new MemoryStream();
        SaveGame.Save(loaded, c);
        string Text(byte[] x)
            => System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(x),
            "\"uiRngState\":-?[0-9]+", "");
        Assert.Equal(Text(a.ToArray()), Text(c.ToArray()));
    }
}
