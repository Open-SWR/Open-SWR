using OpenSWR.Sim;
using static OpenSWR.Sim.GameMath;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The manager's story flags, story check, Dagobah, bounty hunters and palace, final battle.</summary>
public class StoryTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);

    static void NextChanceFails(GameState game, int p)
    {
        while (new GameRandom(game.Random.State).Percent() < p)
        {
            game.Random.Percent();
        }
    }

    /// <summary>
    /// The Dagobah timer: LukeDagobahRequired is set and a Dagobah mission starts for the idle Luke (slot off). After
    /// the 100-day phase 8, Luke's Force becomes F + pct(F, GeneralParam.DagobahForcePercent), DagobahCompleted is set
    /// and LukeDagobahRequired is cleared.
    /// </summary>
    [GameFact]
    public void DagobahTraining()
    {
        GameState game = Game();
        Character luke = game.Known.Luke!;
        int f = luke.Force;
        StarSystem? home = luke.System;
        Story.DagobahTimer(game);
        Mission m = game.Missions[^1];
        Assert.Equal((Refs.DagobahMission, luke, game.Abode(Refs.DagobahAbode)), (m.Type, m.Team[0], m.Objective));
        Assert.False(game.Timers[(TimerType.Dagobah, Refs.MissionManager)].Active);
        Assert.True(Story.Has(game, StoryFlag.LukeDagobahRequired));

        game.Clock.RunUntilDay(game, game.Day + 120);
        Assert.Equal((11, MissionTaskStatus.Succeeded), (m.Phase, m.TaskStatus));
        Assert.Equal(f + Pct(f, game.Rules.DagobahForcePercent), luke.Force);
        Assert.True(luke.DagobahCompleted);
        Assert.False(Story.Has(game, StoryFlag.LukeDagobahRequired));

        // Dagobah is an abode, outside every system: a Return mission from there takes Luke back to where he set out.
        Assert.NotNull(home);
        game.Clock.RunUntilDay(game, game.Day + 10);
        Assert.Equal(home, luke.System);
        Assert.False(luke.OnMission);
    }

    /// <summary>Disabling bounty hunters skips the attack roll and the mission.</summary>
    [GameFact]
    public void BountyHuntersOff()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196,
            NoBountyHunters: true), Definitions);
        long draws = game.Random.Draws;
        Story.BountyTimer(game);
        Assert.Equal(draws, game.Random.Draws);
        Assert.DoesNotContain(game.Missions, m => m.Type == Refs.BountyMission);
    }

    /// <summary>
    /// The bounty timer: a hunter in Jabba's Palace starts a Bounty mission. A failed evasion captures Han (TaskStatus
    /// 3, no escape). Bounty members return to the palace. Han held there sets HanCapturedAtPalace (bounty timer off),
    /// and Palace missions start for the idle Luke and Leia.
    /// </summary>
    [GameFact]
    public void BountyHuntersTakeHanToThePalace()
    {
        GameState game = Game();
        GameObject palace = game.Abode(Refs.JabbasPalace);
        Character han = game.Known.Han!;
        Story.BountyTimer(game);
        Agent hunter = palace.Contents.OfType<Agent>().Single(a => a.Type == Refs.BountyHunter);
        Mission m = game.Missions[^1];
        Assert.Equal((Refs.BountyMission, (GameObject)han, han.System, Owner.Empire),
            (m.Type, m.Objective, (StarSystem?)m.TargetKey, hunter.Owner));
        Assert.Equal(100, Missions.Probability(game, m, hunter));

        NextChanceFails(game, Missions.Table(game, "RLEVADTB", Missions.Enhanced(game, han, SkillIndex.Combat)) ?? 0);
        Assert.True(Story.Attempt(game, m, hunter, 100));
        Assert.Equal((true, MissionTaskStatus.Succeeded, false), (han.Captured, m.TaskStatus, han.CanEscape));
        Assert.True(han.CapturedByBountyHunters);
        Assert.Same(palace, Missions.Fallback(game, hunter, flag: false));

        // Abode legs take 1 day at any speed.
        Character luke = game.Known.Luke!;
        Fleets.Travel(game, luke, luke.Container, palace);
        Assert.Equal((true, 1, game.Day + 1, (GameObject)palace),
            (luke.HyperdriveActive, game.Timers[(TimerType.Travel, luke.Ref)].Base, luke.Eta, luke.Destination));
        Objects.SetHyperdriveActive(game, luke, false);
        Objects.SetEnrouteActive(game, luke, false);

        // The Return mission's arrival, condensed: Han off missions, held in the palace.
        if (han.Mission is { } x)
        {
            Missions.Leave(game, x, han);
        }

        palace.Add(han);
        int missions = game.Missions.Count;
        game.Clock.Flush(game);
        Assert.True(Story.Has(game, StoryFlag.HanCapturedAtPalace));
        Assert.False(Story.Has(game, StoryFlag.BountyHuntersActive));
        Assert.False(game.Timers[(TimerType.BountyHunters, Refs.MissionManager)].Active);
        // Its disband message: the hunter disbands.
        Missions.Leave(game, m, hunter);
        game.Clock.Flush(game);
        Assert.Equal((true, DestroyedReason.Scrapped), (hunter.Destroyed, hunter.DestroyedReason));
        var palaceMissions = game.Missions.Skip(missions).Where(p => p.Type == Refs.PalaceMission).ToList();
        // The HanCapturedAtPalace hook refreshes the Alliance view of Han first. So the Palace missions
        // target the palace, not Han's capture location, and the flush ends.
        Assert.Same(palace, Knowledge.Location(game, han, Owner.Alliance));
        Assert.Contains(palaceMissions, p => p.Team.Any(a => a.Ref == Refs.Luke) && p.Objective == han
            && p.TargetKey == palace);
        Assert.All(palaceMissions, p => Assert.Same(palace, p.TargetKey));
    }

    /// <summary>
    /// Palace probability: EnhEsp div G PalaceEspionageDivisor + EnhCombat div G PalaceCombatDivisor. A successful
    /// attempt (chance(p)) sets TaskStatus Succeeded, raises the member's base Combat by G HanRescueCombatGain and base
    /// Espionage by G HanRescueEspionageGain, and rescues Han.
    /// </summary>
    [GameFact]
    public void PalaceRescueProbabilityAndGains()
    {
        GameState game = Game();
        Character leia = game.Known.Leia!;
        Character han = game.Known.Han!;
        game.Abode(Refs.JabbasPalace).Add(han);
        Prisoners.Capture(game, han, null);
        game.Clock.Flush(game);
        Assert.True(han.Captured);
        (leia.Skills[SkillIndex.Espionage], leia.Skills[SkillIndex.Combat]) = (50, 70);
        Mission m = Missions.Create(game, Refs.PalaceMission, Owner.Alliance, han, [leia], [], 0, mandatory: true);
        int p = (Missions.Enhanced(game, leia, SkillIndex.Espionage) / game.Rules.PalaceEspionageDivisor)
            + (Missions.Enhanced(game, leia, SkillIndex.Combat) / game.Rules.PalaceCombatDivisor);
        Assert.Equal(p, Missions.Probability(game, m, leia));

        int state = Enumerable.Range(1, 1000000).First(x => new GameRandom(x).Percent() < p);
        game.Random.Restore(state, game.Random.Draws);
        Assert.True(Story.Attempt(game, m, leia, p));
        Assert.Equal(MissionTaskStatus.Succeeded, m.TaskStatus);
        Assert.Equal(50 + game.Rules.HanRescueEspionageGain, leia.Skills[SkillIndex.Espionage]);
        Assert.Equal(70 + game.Rules.HanRescueCombatGain, leia.Skills[SkillIndex.Combat]);
        Assert.False(han.Captured);
    }

    /// <summary>
    /// A Palace mission without success captures every character member and blocks escape.
    /// </summary>
    [GameFact]
    public void PalaceFailureCapturesTheMembers()
    {
        GameState game = Game();
        Character leia = game.Known.Leia!;
        Mission m = Missions.Create(game, Refs.PalaceMission, Owner.Alliance, game.Known.Han!, [leia], [], 0,
            mandatory: true);
        Story.PalaceFailed(game, m);
        Assert.Equal((MissionTaskStatus.Failed, true, false), (m.TaskStatus, leia.Captured, leia.CanEscape));
    }

    /// <summary>
    /// Luke held with the heritage and Force &gt;= 60, Vader and Palpatine idle: Vader elsewhere gets a Move mission to
    /// Luke. All three together give FinalBattle: Luke's Force &gt;= GeneralParam.FinalBattleWinForce wins (Vader and
    /// Palpatine captured without escape), and FinalBattleReady is cleared.
    /// </summary>
    [GameFact]
    public void FinalBattle()
    {
        GameState game = Game();
        (Character luke, Character vader, Character? pal) = (game.Known.Luke!, game.Known.Vader!,
            game.Known.Palpatine!);
        StarSystem coruscant = game.Known.Coruscant!;
        StarSystem yavin = game.Known.Yavin!;
        // Placed directly (a set-parent across systems would start a travel).
        yavin.Add(vader);
        coruscant.Add(pal);
        Jedi.SetForceRank(game, luke, game.Rules.FinalBattleWinForce);
        Story.SetLukeKnowsHeritage(game, luke);
        coruscant.Add(luke);
        Prisoners.Capture(game, luke, null);
        game.Clock.Flush(game);
        Assert.Equal((true, coruscant), (luke.Captured, luke.Container));
        Mission? move = game.Missions.LastOrDefault(m => m.Type == Refs.MoveMission && m.Team.Contains(vader));
        Assert.NotNull(move);
        Assert.Same(coruscant, move.Objective);

        // The approach, condensed: Vader arrives and leaves the Move mission.
        Objects.SetHyperdriveActive(game, vader, false);
        if (vader.Mission is { } vm)
        {
            Missions.Leave(game, vm, vader);
        }

        Objects.SetEnrouteActive(game, vader, false);
        coruscant.Add(vader);
        Story.Check(game);
        Assert.True(Story.Has(game, StoryFlag.FinalBattle));
        Assert.False(Story.Has(game, StoryFlag.FinalBattleReady));
        Assert.Equal((false, true, true, false, false),
            (luke.Captured, vader.Captured, pal.Captured, vader.CanEscape, pal.CanEscape));
    }

    /// <summary>
    /// Deployment check in an abode: Han held at Jabba's Palace (owned by the Empire) and a bounty hunter there stay.
    /// Luke (Alliance) at Dagobah (neutral) autoroutes. Abodes take characters and special forces only.
    /// </summary>
    [GameFact]
    public void DeploymentCheckInAbodes()
    {
        GameState game = Game();
        GameObject palace = game.Abode(Refs.JabbasPalace);
        GameObject dagobah = game.Abode(Refs.DagobahAbode);
        (Character han, Character? luke) = (game.Known.Han!, game.Known.Luke!);
        dagobah.Add(luke);
        // Before Han is held (that sends Luke to the palace).
        Fleets.DeploymentCheck(game, luke);
        Assert.Equal((dagobah, true), (luke.Container, luke.Autorouting));
        palace.Add(han);
        Prisoners.Capture(game, han, null);
        game.Clock.Flush(game);
        Assert.True(han.Captured);
        var hunter = (Agent)Objects.Create(game, Refs.BountyHunter, Owner.Empire, palace, completed: true);
        foreach (GameObject o in new GameObject[] { han, hunter })
        {
            Fleets.DeploymentCheck(game, o);
        }

        Assert.Equal((Owner.Empire, palace, false, false), (han.Owner, han.Container, han.Destroyed, han.Autorouting));
        Assert.Equal((palace, false, false), (hunter.Container, hunter.Destroyed, hunter.Autorouting));

        Assert.False(Fleets.CanPlace(game, palace, Refs.AllianceArmy, Owner.Empire,
            CommandType.DestroyedParentPlacement));
        Assert.False(Fleets.CanPlace(game, dagobah, luke.Type, Owner.Alliance, CommandType.CreateMoveMission));
        Assert.True(Fleets.CanPlace(game, dagobah, luke.Type, Owner.Alliance, CommandType.CreateMission));
    }
    /// <summary>
    /// Experiment: an Alliance system with Luke idle in it becomes Empire-owned through the support path. Luke
    /// autoroutes and leaves on an Autorouting mission with standard encounters. With Vader idle aboard an Empire
    /// capital ship in orbit, the encounters can detect Luke through the Force and the duel can capture him; the counts
    /// below show how often each step of the chain up to the final battle happens over many seeds, against a control
    /// run with Vader held at Coruscant.
    /// </summary>
    [GameFact]
    public void LukeTakenWithVaderInOrbit()
    {
        var runs = new (string Name, bool Vader, int Force, int Seeds)[] { ("vader, force 80", true, 80, 40),
            ("no vader, force 80", false, 80, 40), ("vader, force 110", true, 110, 20) };
        var counts = new Dictionary<string, int[]>();
        foreach ((string Name, bool Vader, int Force, int Seeds) run in runs)
        {
            int[] n = new int[LukeChainSteps.Length];
            for (int seed = 1; seed <= run.Seeds; seed++)
            {
                LukeScene scene = SetUpLukeScene(seed, run.Vader, run.Force);
                if (seed == 1 && run.Vader)
                {
                    RuleSettings g = scene.Game.Rules;
                    output.WriteLine(
                        $"rules: ForceEncounterMinForce {g.ForceEncounterMinForce}, ForceDetectionOffset {g.ForceDetectionOffset}, FinalBattleMinForce {g.FinalBattleMinForce}, FinalBattleWinForce {g.FinalBattleWinForce}, HeritageWoundMaxForce {g.HeritageWoundMaxForce}; Vader Force {scene.Vader.Force}; Coruscant {scene.Game.Known.Coruscant!.Ref}");
                }

                if (seed <= 4)
                {
                    WriteOwnerChange($"{run.Name} seed {seed}", scene);
                }

                bool[] seen = PlayLukeChain(scene);
                for (int i = 0; i < seen.Length; i++)
                {
                    if (seen[i])
                    {
                        n[i]++;
                    }
                }

                output.WriteLine($"{run.Name} seed {seed}: {string.Join(" ", seen.Select(b => b ? 1 : 0))}");
            }
            counts[run.Name] = n;
            output.WriteLine(
                $"{run.Name} ({run.Seeds} seeds): {string.Join(", ", LukeChainSteps.Select((x, i) => $"{x} {n[i]}"))}");
        }
        (int[] with, int[]? without) = (counts["vader, force 80"], counts["no vader, force 80"]);
        int[] strong = counts["vader, force 110"];
        // Only a duel with Vader gives the heritage.
        Assert.Equal(0, without[1]);
        Assert.True(with[2] > without[2]);
        // Below the win Force every final battle locks Luke.
        Assert.True(with[5] > 0 && with[6] == with[5]);
        // At or above it Luke wins and is released.
        Assert.True(strong[5] > 0 && strong[6] == 0);
    }

    /// <summary>The steps of Luke's chain the experiment counts, in the order of the flags.</summary>
    static readonly string[] LukeChainSteps = ["autorouting mission", "heritage", "captured",
        "aboard Vader's ship at a tick", "move with Vader", "final battle", "no escape"];

    /// <summary>The scene after the owner change: Luke, Vader, the system, the missions before it, the draws.</summary>
    sealed record LukeScene(GameState Game, Character Luke, Character Vader, StarSystem System, int MissionsBefore,
        List<(string Site, int N, int Result)> Draws);

    /// <summary>
    /// A new game of the seed: the least defended Alliance system loses its garrison and fleets to another, gets an
    /// Empire fleet from Coruscant (with Vader aboard, or Vader held at Coruscant) and Luke at the Force; then its
    /// support drops to 0 and it turns Empire-owned.
    /// </summary>
    static LukeScene SetUpLukeScene(int seed, bool vaderAboard, int force)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 1000 + seed * 7919), Definitions);
        (Character luke, Character vader, Character? pal) = (game.Known.Luke!, game.Known.Vader!,
            game.Known.Palpatine!);
        StarSystem coruscant = game.Known.Coruscant!;
        bool Military(GameObject o) => o is Fleet || Family.IsTroop(o.Type)
            || Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters;
        var alliance = game.Systems.Where(x => x.Owner == Owner.Alliance && x.Populated).ToList();
        StarSystem s = alliance.OrderBy(x => x.Contents.Count(Military)).First();
        StarSystem elsewhere = alliance.First(x => x != s);
        foreach (GameObject o in s.Contents.Where(Military).ToList())
        {
            // The Alliance garrison and fleets leave first.
            elsewhere.Add(o);
        }

        Fleet fleet = coruscant.Contents.OfType<Fleet>().First(f => f.Owner == Owner.Empire && f.Usable
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type)));
        GameObject ship = fleet.Contents.First(x => Family.IsCapitalShip(x.Type));
        s.Add(fleet);
        if (vaderAboard)
        {
            ship.Add(vader);
        }
        else
        {
            // The control keeps Vader away from the fleet, which may carry him at setup.
            coruscant.Add(vader);
        }

        coruscant.Add(pal);
        s.Add(luke);
        Jedi.SetForceRank(game, luke, force - luke.ForceBonus);
        game.Clock.Flush(game);
        int before = game.Missions.Count;
        game.StoryTrace = [];
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        Systems.SetSupport(game, s, 0);
        game.Clock.Flush(game);
        Assert.Equal(Owner.Empire, s.Owner);
        return new LukeScene(game, luke, vader, s, before, draws);
    }

    /// <summary>Luke, the missions, the story events and the encounter draws of the owner change.</summary>
    void WriteOwnerChange(string title, LukeScene scene)
    {
        (GameState game, Character luke, StarSystem s) = (scene.Game, scene.Luke, scene.System);
        output.WriteLine(
            $"  {title} after the owner change: luke at {luke.Container?.Ref} captured {luke.Captured} mission {luke.Mission?.Kind}; S {s.Ref}");
        foreach (Mission m in game.Missions.Skip(scene.MissionsBefore))
        {
            output.WriteLine(
                $"  mission {m.Kind} origin {m.Origin?.Ref} objective {m.Objective?.Ref} phase {m.Phase} completion {m.CompletionStatus} leader {m.Leader?.Ref} team {string.Join(",", m.Team.Select(x => x.Ref))} captured {string.Join(",", m.Captured.Select(x => x.Ref))}");
        }

        foreach (StoryEvent e in game.StoryTrace!)
        {
            output.WriteLine($"  story {e.Kind} key {e.Key?.Ref} other {e.Other?.Ref} {e.Old}->{e.New}");
        }

        output.WriteLine(
            $"  draws: {string.Join(" ", scene.Draws.Where(d => d.Site is DrawSite.ForceDetect or DrawSite.EncounterCheck or DrawSite.UnitPick or DrawSite.HeritageWound).Select(d => $"{d.Site}({d.N})={d.Result}"))}");
    }

    /// <summary>Plays 60 days and returns which steps of <see cref="LukeChainSteps"/> happened.</summary>
    static bool[] PlayLukeChain(LukeScene scene)
    {
        (GameState game, Character luke, Character vader, StarSystem s) = (scene.Game, scene.Luke, scene.Vader,
            scene.System);
        bool[] seen = new bool[LukeChainSteps.Length];
        // Created and ended inside the owner-change flush.
        seen[0] = game.Missions.Skip(scene.MissionsBefore).Any(m => m.Type == Refs.AutoroutingMission && m.Origin == s);
        int end = game.Day + 60;
        while (game.Day < end)
        {
            game.Clock.Step(game);
            seen[0] |= luke.Mission?.Type == Refs.AutoroutingMission;
            seen[1] |= luke.KnowsHeritage;
            seen[2] |= luke.Captured;
            seen[3] |= luke.Captured && luke.Container == vader.Container && luke.Container is { } c
                && Family.IsCapitalShip(c.Type);
            seen[4] |= luke.Mission is { } lm && lm.Members.Contains(vader);
            seen[5] |= Story.Has(game, StoryFlag.FinalBattle);
            seen[6] |= luke.Captured && !luke.CanEscape;
        }

        return seen;
    }
}
