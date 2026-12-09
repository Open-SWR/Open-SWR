using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent character rules: recruitment, covert experience counts, and teams.</summary>
public class OpenSWRAiCovertTests(ITestOutputHelper output)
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

    /// <summary>
    /// An idle character with a recruitable character of the side available gets a recruitment mission before any other
    /// mission of the decision.
    /// </summary>
    [GameFact]
    public void RecruitmentFirst()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Alliance);
        Assert.Contains(game.Characters, c => Finders.DefinitionSide(c) == Owner.Alliance && !c.Existing
            && !c.Destroyed);
        game.Clock.Step(game);
        var missions = ai.Recorded()
            .IssueTrace!.Where(t => t.Result.Success && t.Command.Type == CommandType.CreateMission)
            .Select(t => t.Command).ToList();
        foreach (Command c in missions)
        {
            output.WriteLine(
                $"{OpenSWRAiFixture.Kind(c)} by {Family.Of(c.Targets[0].Target.Ref)}:{SdRef.IndexOf(c.Targets[0].Target.Ref)}");
        }

        int recruit = missions.FindIndex(c => OpenSWRAiFixture.Kind(c) == MissionKind.Recruitment);
        Assert.True(recruit >= 0, "no recruitment");
        // Only "hold home" (subdue) comes before.
        Assert.All(missions.Take(recruit), c => Assert.Equal(MissionKind.SubdueUprising, OpenSWRAiFixture.Kind(c)));
    }

    /// <summary>
    /// Recruit count: counted once at the first decision; a change of the live character list afterwards does not
    /// change it; the running recruitment missions never exceed what is left; after RecruitTotal successes no
    /// recruitment mission is ordered; the counts survive save, load, save byte-equal.
    /// </summary>
    [GameFact]
    public void RecruitCount()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Alliance);
        game.Clock.Step(game);
        int total = ai.CharacterMissions.RecruitTotal!.Value;
        Assert.True(total > 0);
        // The live list changes: one character not yet in play is gone (destroyed); the count stays.
        Character gone = game.Characters.First(c => Finders.DefinitionSide(c) == Owner.Alliance && !c.Existing
            && !c.Destroyed);
        gone.Destroyed = true;
        game.Controllers[Owner.Empire] = new ComputerController(Owner.Empire) { Rand = _ => 0 };
        while (game.Day < 300 && !game.GameOver)
        {
            game.Clock.Step(game);
            int running = game.Missions.Count(m => m.Owner == Owner.Alliance && !m.Deleted
                && m.CompletionStatus == MissionCompletion.None && m.Kind == MissionKind.Recruitment);
            Assert.True(running <= Math.Max(0, total - ai.CharacterMissions.Recruited) + 0,
                $"day {game.Day}: {running} running, {total - ai.CharacterMissions.Recruited} left");
        }
        Assert.Equal(total, ai.CharacterMissions.RecruitTotal);
        output.WriteLine($"total {total}, recruited {ai.CharacterMissions.Recruited}");
        // The counts in the save.
        byte[] save = Save(game);
        Assert.Contains("\"recruitTotal\":", System.Text.Encoding.UTF8.GetString(save));
        var loaded = (OpenSWRController)Load(save).Controllers[Owner.Alliance];
        Assert.Equal((ai.CharacterMissions.RecruitTotal, ai.CharacterMissions.Recruited),
            (loaded.CharacterMissions.RecruitTotal, loaded.CharacterMissions.Recruited));
        static string Text(byte[] b)
            => System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        Assert.Equal(Text(save), Text(Save(Load(save))));

        // After RecruitTotal successes: no recruitment mission.
        (GameState fresh, OpenSWRController? ai2) = Game(Owner.Alliance);
        fresh.Clock.Step(fresh);
        ai2.CharacterMissions.SetRecruitCounts(5, 5);
        int from = ai2.Recorded().IssueTrace!.Count;
        while (fresh.Day < 100)
        {
            fresh.Clock.Step(fresh);
        }

        Assert.DoesNotContain(ai2.Recorded().IssueTrace!.Skip(from), t => t.Result.Success
            && t.Command.Type == CommandType.CreateMission && OpenSWRAiFixture.Kind(t.Command) == MissionKind.Recruitment);
    }

    /// <summary>
    /// After 5 failed abductions (rate 0, below the minimum chance) no abduction is ordered; the counts survive save,
    /// load, save byte-equal.
    /// </summary>
    [GameFact]
    public void FailedAbductionsStopAbductions()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        MissionRecord abduction = game.Definitions.Missions.First(r => r.Common.Ref == Refs.AbductionMission);
        for (int i = 0; i < CovertMemory.ExperienceSeen; i++)
        {
            // An abduction that ends without a success seen.
            ai.Memory.ObserveMission(new Mission(abduction, SdRef.Make(98, 60000 + (uint)i))
            {
                Owner = ai.Side,
                CompletionStatus = MissionCompletion.Foiled,
            });
        }

        Assert.Equal(0, ai.Memory.ObservedRate(MissionKind.Abduction));
        while (game.Day < 200 && !game.GameOver)
        {
            game.Clock.Step(game);
        }

        Assert.DoesNotContain(ai.Recorded().IssueTrace!, t => t.Result.Success
            && t.Command.Type == CommandType.CreateMission && OpenSWRAiFixture.Kind(t.Command) == MissionKind.Abduction);
        // The counts in the save.
        byte[] save = Save(game);
        Assert.Contains("\"covertSeen\":", System.Text.Encoding.UTF8.GetString(save));
        GameState loaded = Load(save);
        static string Text(byte[] b)
            => System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        Assert.Equal(Text(save), Text(Save(loaded)));
        Assert.Equal(0,
            ((OpenSWRController)loaded.Controllers[Owner.Empire]).Memory.ObservedRate(MissionKind.Abduction));
    }

    /// <summary>
    /// The decoy estimate is the table: T(TDECOYTB, or FDECOYTB through a fleet, EnhancedEspionage - the unit's value -
    /// pct(the defender's espionage, GeneralParam.DecoyKeyPercent)).
    /// </summary>
    [GameFact]
    public void DecoyEstimateIsTheTable()
    {
        (GameState game, OpenSWRController _) = Game(Owner.Alliance);
        StarSystem at = game.Systems.First(s => s.Owner == Owner.Alliance);
        var force = (Agent)Objects.Create(game, Definitions.SpecialForces.First(f => f.Alliance != 0).Common.Ref,
            Owner.Alliance, at, completed: true);
        int esp = Missions.Enhanced(game, force, SkillIndex.Espionage);
        foreach (bool fleet in new[] { false, true })
        {
            var d = new OpenSWRController.Detector(10, DefenderEspionage: 40, Fleet: fleet);
            int key = esp - 10 - 40 * game.Rules.DecoyKeyPercent / 100;
            double expected = Math.Clamp(Missions.Table(game, fleet ? "FDECOYTB" : "TDECOYTB", key) ?? 0, 0,
                100) / 100.0;
            output.WriteLine($"fleet {fleet}: key {key}, p {expected}");
            Assert.Equal(expected, OpenSWRController.DecoyChance(game, [force], d), 6);
        }
    }

    /// <summary>
    /// Teams (greedy, mixed, cost per member, caps): an Empire game one step in, two Empire special forces of the best
    /// espionage at an own system, the free Empire characters, an Alliance target system and one known detector.
    /// </summary>
    sealed class TeamScene
    {
        public GameState Game { get; }
        public OpenSWRController Ai { get; }
        public OpenSWRController.Known Known { get; }
        public StarSystem At { get; }
        public uint Forces { get; }
        public List<Agent> SpecialForces { get; }
        public List<Character> Characters { get; }
        public StarSystem Target { get; }
        public OpenSWRController.CovertKnown Detector { get; } =
            new([new OpenSWRController.Detector(30, 50)], []);

        public TeamScene()
        {
            (Game, Ai) = OpenSWRAiCovertTests.Game(Owner.Empire);
            Game.Clock.Step(Game);
            Known = new OpenSWRController.Known(Game, Owner.Empire);
            At = Game.Systems.First(s => s.Owner == Owner.Empire);
            Forces = Definitions.SpecialForces.Where(f => f.Empire != 0)
                .OrderByDescending(f => f.Skills.Espionage.Base)
                .First().Common.Ref;
            SpecialForces = NewForces(2);
            Characters = Game.Characters.Where(c => c.Owner == Owner.Empire && c.Existing && !c.Captured)
                .OrderBy(c => c.Key).ToList();
            Target = Game.Systems.First(s => s.Owner == Owner.Alliance);
        }

        /// <summary>New special forces of the scene's type at its system.</summary>
        public List<Agent> NewForces(int n) => Enumerable.Range(0, n)
            .Select(_ => (Agent)Objects.Create(Game, Forces, Owner.Empire, At, completed: true)).ToList();

        /// <summary>Every team is allowed.</summary>
        public static bool Any(List<Agent> t, List<Agent> d) => true;
    }

    /// <summary>
    /// With one detecting unit and two eligible special forces the team grows only while worth rises (each step by at
    /// least MinJoinGain of the target's value).
    /// </summary>
    [GameFact]
    public void GreedyTeamGrowsOnlyWhileWorthRises()
    {
        var s = new TeamScene();
        (GameState game, OpenSWRController ai, OpenSWRController.Known k) = (s.Game, s.Ai, s.Known);
        List<Agent> sf = s.SpecialForces;
        (List<Agent> team, List<Agent> decoys, double worth) = ai.CharacterMissions.GrowTeam(game, k,
            MissionKind.Sabotage, s.Target, 400, s.Detector, null, sf[0], [sf[1]], TeamScene.Any);
        double single = OpenSWRController.TeamWorth(game, [sf[0]],
            [ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, sf[0], s.Target)], 400, s.Detector, []);
        output.WriteLine($"special forces: team {team.Count}, decoys {decoys.Count}, worth {single:F1} -> {worth:F1}");
        Assert.True(worth >= single);
        // The join rule.
        double minGain = MissionStep.MinJoinGain * 400;
        if (team.Count + decoys.Count > 1)
        {
            Assert.True(worth - single >= minGain);
        }
        else
        {
            Assert.True(OpenSWRController.TeamWorth(game, [sf[0]],
                [ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, sf[0], s.Target)], 400, s.Detector,
                [sf[1]]) - single < minGain
            && OpenSWRController.TeamWorth(game, sf,
                [.. sf.Select(a => ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, a, s.Target))], 400,
                s.Detector, []) - single < minGain);
        }
    }

    /// <summary>
    /// A character with two special forces against two detecting units is the sole agent, every special force a
    /// decoy (one for each detector); with no known detector there is no decoy.
    /// </summary>
    [GameFact]
    public void GreedyTeamMixesCharacterAndDecoys()
    {
        var s = new TeamScene();
        var two = new OpenSWRController.CovertKnown([new OpenSWRController.Detector(30, 50),
            new OpenSWRController.Detector(30, 50)], []);
        (List<Agent> team, List<Agent> decoys, double _) = s.Ai.CharacterMissions.GrowTeam(s.Game, s.Known,
            MissionKind.Sabotage, s.Target, 5000, two, null, s.Characters[0], s.SpecialForces, TeamScene.Any);
        output.WriteLine(
            $"mixed: agents {string.Join(",", team.Select(a => a.Ref.ToString()))}, decoys {decoys.Count}");
        Assert.All(team, a => Assert.IsAssignableFrom<Character>(a));
        Assert.Equal(2, decoys.Count);
        Assert.All(decoys, a => Assert.True(Family.IsSpecialForce(a.Type)));

        (_, decoys, _) = s.Ai.CharacterMissions.GrowTeam(s.Game, s.Known, MissionKind.Sabotage, s.Target, 5000,
            OpenSWRController.CovertKnown.None, null, s.Characters[0], s.SpecialForces, TeamScene.Any);
        Assert.Empty(decoys);
    }

    /// <summary>The small cap: espionage and sabotage teams never exceed MaxTeamSmall.</summary>
    [GameFact]
    public void GreedyTeamKeepsTheSmallCap()
    {
        var s = new TeamScene();
        Assert.Equal(OpenSWRController.MaxTeamSmall, OpenSWRController.TeamCap(MissionKind.Espionage, s.Target));
        (List<Agent> team, List<Agent> decoys, double _) = s.Ai.CharacterMissions.GrowTeam(s.Game, s.Known,
            MissionKind.Sabotage, s.Target, 100000, s.Detector, null, s.Characters[0],
            [.. s.Characters.Skip(1), .. s.SpecialForces], TeamScene.Any);
        Assert.InRange(team.Count + decoys.Count, 1, OpenSWRController.MaxTeamSmall);
    }

    /// <summary>A major character's abduction has no cap beyond worth: some value and detector count takes more.</summary>
    [GameFact]
    public void GreedyTeamForAMajorAbductionMayExceedTheSmallCap()
    {
        var s = new TeamScene();
        Character major = s.Game.Characters.First(c => c.Owner == Owner.Alliance
            && Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter);
        Assert.Equal(int.MaxValue, OpenSWRController.TeamCap(MissionKind.Abduction, major));
        List<Agent> more = s.NewForces(3);
        // (a member joins at a gain of MinJoinGain of the value; some value and detector count takes more than the
        // small cap).
        int largest = 0;
        foreach (int n in new[] { 3, 5, 8 })
        {
            foreach (int value in new[] { 300, 1000, 3000, 10000 })
            {
                var known = new OpenSWRController.CovertKnown([.. Enumerable.Repeat(new OpenSWRController.Detector(30,
                    50), n)], []);
                (List<Agent> team, List<Agent> decoys, double _) = s.Ai.CharacterMissions.GrowTeam(s.Game, s.Known,
                    MissionKind.Abduction, major, value, known, null, s.Characters[0],
                    [.. s.Characters.Skip(1), .. s.SpecialForces, .. more], TeamScene.Any);
                output.WriteLine(
                    $"major abduction, {n} detectors, value {value}: agents {team.Count}, decoys {decoys.Count}");
                largest = Math.Max(largest, team.Count + decoys.Count);
            }
        }

        Assert.True(largest > OpenSWRController.MaxTeamSmall);
    }

    /// <summary>
    /// Teams, the agent choice as a worth check: for a sabotage, an eligible idle special force whose worth is at least
    /// the best character's is chosen; with a lower worth the character is.
    /// </summary>
    [GameFact]
    public void SabotageGoesToASpecialForce()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        game.Clock.Step(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        StarSystem at = game.Systems.First(s => s.Owner == Owner.Empire);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        var force = (Agent)Objects.Create(game,
            Definitions.SpecialForces.Where(f => f.Empire != 0)
            .OrderByDescending(f => f.Skills.Espionage.Base + f.Skills.Combat.Base).First().Common.Ref,
            Owner.Empire, at, completed: true);
        var characters = game.Characters.Where(c => c.Owner == Owner.Empire && c.Existing && !c.Captured).Cast<Agent>()
            .ToList();
        // The special force between the characters: its sabotage skills at the characters' median, so some characters
        // are better, some worse.
        var skills = characters.Select(c => (c.Skills[SkillIndex.Espionage] + c.Skills[SkillIndex.Combat]) / 2).Order()
            .ToList();
        force.Skills[SkillIndex.Espionage] = force.Skills[SkillIndex.Combat] = skills[skills.Count / 2];
        int forcePicked = 0;
        int characterPicked = 0;
        // No guards (a character's skill wins) and known guards (a lost character costs its value, a special force its
        // maintenance).
        foreach (OpenSWRController.CovertKnown known in new[] { 0, 2, 5, 10, 20 }.Select(v => v == 0
            ? OpenSWRController.CovertKnown.None
                     : new OpenSWRController.CovertKnown([.. Enumerable.Repeat(new OpenSWRController.Detector(v, 0),
                         3)], [])))
        {
            double Worth(Agent a)
                => OpenSWRController.Worth(game, MissionKind.Sabotage, [a],
                ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, a, target), 200, known);
            bool Passes(Agent a) => Worth(a) > 0
                && OpenSWRController.Success(game, [a],
                ai.CharacterMissions.Attempt(game, k, MissionKind.Sabotage, a, target),
                known) >= OpenSWRController.MinCovertSuccess;
            output.WriteLine($"guards {known.Count}: special force {Worth(force):F1}; characters "
                + string.Join(", ", characters.Select(c => $"{Worth(c):F1}")));
            if (!Passes(force))
            {
                continue;
            }

            foreach (Agent c in characters.Where(Passes))
            {
                OpenSWRController.Covert? pick = ai.CharacterMissions.FirstAgent(game, k, MissionKind.Sabotage, target,
                    200, known, null, [c], [force], _ => true);
                Assert.NotNull(pick);
                if (Worth(force) >= Worth(c))
                {
                    Assert.Same(force, pick!.Value.Team[0]);
                    forcePicked++;
                }
                else
                {
                    Assert.Same(c, pick!.Value.Team[0]);
                    characterPicked++;
                }
            }
        }
        output.WriteLine($"special force chosen {forcePicked}, character chosen {characterPicked}");
        Assert.True(forcePicked > 0 && characterPicked > 0, "both directions not exercised");
    }
}
