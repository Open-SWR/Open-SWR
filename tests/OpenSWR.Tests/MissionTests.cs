using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Mission execution, the encounter resolver and the assassination wound.</summary>
public class MissionTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);

    static List<Character> FreeAgents(GameState game, Owner side) => [.. game.Characters.Where(c => c.Owner == side
        && c.Placed && c.Existing && c.Container is StarSystem && !c.OnMission)];

    /// <summary>
    /// Execution: characters attempt lowest p first. The generator is set so that the first percent draw lies between
    /// the two members' chances and the second is at or above both: lowest first fails twice (two attempt draws,
    /// TaskStatus Failed), highest first would have succeeded at once.
    /// </summary>
    [GameFact]
    public void ExecutionAttemptsLowestChanceFirst()
    {
        GameState game = Game();
        List<Character> agents = FreeAgents(game, Owner.Alliance);
        (Character low, Character high) = (agents[0], agents[1]);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Neutral && s.Populated);
        Mission m = Missions.Create(game, Refs.DiplomacyMission, Owner.Alliance, target, [high, low], [], 0,
            mandatory: false);
        low.Skills[SkillIndex.Diplomacy] = 0;
        high.Skills[SkillIndex.Diplomacy] = 200;
        int pLow = Missions.Probability(game, m, low)!.Value;
        int pHigh = Missions.Probability(game, m, high)!.Value;
        Assert.True(pLow < pHigh);
        int state = Enumerable.Range(1, 1000000).First(s =>
        {
            var r = new GameRandom(s);
            int first = r.Percent();
            return first >= pLow && first < pHigh && r.Percent() >= pHigh;
        });
        game.Random.Restore(state, game.Random.Draws);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];

        Missions.Execute(game, m);

        Assert.Equal(2, draws.Count(d => d.Site == DrawSite.Diplomacy));
        Assert.Equal(MissionTaskStatus.Failed, m.TaskStatus);
    }

    /// <summary>
    /// Encounter resolver in phase 2 (at the origin): the garrison troops directly in the system form the
    /// unit pool only when the system belongs to the opposing side (O). An opposing system with troops gives foil
    /// checks (at most one per troop); an own system gives no draw at all.
    /// </summary>
    [GameFact]
    public void PhaseTwoPoolsOnlyAnOpposingGarrison()
    {
        GameState game = Game();
        uint espionage = game.Definitions.Missions
            .First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        static int Troops(StarSystem s) => s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable);
        // Phase 2 pools no fleet units, so the systems' fleets do not matter.
        StarSystem hostile = game.Systems.First(s => s.Owner == Owner.Empire && s.Populated);
        StarSystem own = game.Systems.First(s => s.Owner == Owner.Alliance && s.Populated);
        hostile.Add(new GameObject(Refs.EmpireArmy, Owner.Empire, game.NextId()));
        own.Add(new GameObject(Refs.EmpireArmy, Owner.Alliance, game.NextId()));
        List<Character> agents = FreeAgents(game, Owner.Alliance);
        int Run(StarSystem x, Character agent)
        {
            Mission m = Missions.Create(game, espionage, Owner.Alliance, x, [agent], [], 0, mandatory: false,
                origin: x);
            (m.Phase, m.LastPhase) = (2, 2);
            List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
            Missions.Encounters(game, m);
            game.Random.Trace = null;
            return draws.Count(d => d.Site == DrawSite.EncounterCheck);
        }

        // Own system: not O, so nothing is pooled and nothing is drawn.
        Assert.Equal(0, Run(own, agents[0]));
        int checks = Run(hostile, agents[1]);
        Assert.InRange(checks, 1, Troops(hostile));
    }

    /// <summary>
    /// Assassination wound: a major target is only wounded (no death-test draw, never destroyed); a minor target draws
    /// the death test after every wound and dies with DestroyedReason Assassination.
    /// </summary>
    [GameFact]
    public void AssassinationKillsOnlyMinorCharacters()
    {
        GameState game = Game();
        Character major = game.Known.Vader!;
        Character minor = game.Characters.First(c => Family.Of(c.Type) is >= Families.MinorCharacter
            and < Families.SpecialForce && c.Existing && c.Placed);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        for (int i = 0; i < 50; i++)
        {
            Missions.Wound(game, major);
        }

        Assert.False(major.Destroyed);
        Assert.True(major.Injury > 0);
        Assert.DoesNotContain(draws, d => d.Site == DrawSite.Death);

        draws.Clear();
        int wounds = 0;
        while (!minor.Destroyed && wounds < 100)
        {
            Missions.Wound(game, minor);
            wounds++;
        }

        Assert.True(minor.Destroyed);
        Assert.Equal(DestroyedReason.Assassination, minor.DestroyedReason);
        Assert.Equal(wounds, draws.Count(d => d.Site == DrawSite.Death));
    }

    /// <summary>Puts the generator in a state whose next draws satisfy <paramref name="wanted"/>.</summary>
    static void ForceDraws(GameState game, Func<GameRandom, bool> wanted)
    {
        int state = Enumerable.Range(1, 1000000).First(s => wanted(new GameRandom(s)));
        game.Random.Restore(state, game.Random.Draws);
    }

    static Agent SpecialForce(GameState game, Owner side) => game.Created.OfType<Agent>().First(a =>
        Family.IsSpecialForce(a.Type) && a.Owner == side && a.Existing && a.Container is StarSystem && !a.OnMission);

    /// <summary>
    /// Runs a successful espionage execution against <paramref name="target"/> and checks the extra-system reveal:
    /// n = add + roll(roll) and min(n, candidates) picks i = roll(len - 1) over the shrinking list, where the
    /// candidates are the Usable systems of families [144, hi) with the target's owner, the target excluded.
    /// </summary>
    static void CheckReveal(GameState game, Owner side, StarSystem target, int add, int roll, uint hi)
    {
        Character agent = FreeAgents(game, side)[0];
        agent.Skills[SkillIndex.Espionage] = 200;
        Mission m = Missions.Create(game, Refs.EspionageMission, side, target, [agent], [], 0, mandatory: false);
        int p = Missions.Probability(game, m, agent)!.Value;
        ForceDraws(game, r => r.Percent() < p);
        int candidates = game.Systems.Count(x => Family.Of(x.Type) >= Families.CoreSystem && Family.Of(x.Type) < hi
            && x.Usable && x.Owner == target.Owner && x != target);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        Missions.Execute(game, m);
        game.Random.Trace = null;

        Assert.Equal(MissionTaskStatus.Succeeded, m.TaskStatus);
        (string _, int n, int result) = draws.Single(d => d.Site == DrawSite.EspionageReveal);
        Assert.Equal(roll + 1, n);
        int picks = Math.Min(add + result, candidates);
        Assert.Equal(Enumerable.Range(0, picks).Select(i => candidates - i),
            draws.Where(d => d.Site == DrawSite.RevealPick).Select(d => d.N));
    }

    /// <summary>
    /// Espionage reveal, plain enemy core system: n = G EspionageRevealAdd + roll(G EspionageRevealRoll) over core
    /// systems only. A target that is not the opponent's draws no reveal.
    /// </summary>
    [GameFact]
    public void EspionageRevealsCoreSystemsOfTheTargetOwner()
    {
        GameState game = Game();
        RuleSettings g = game.Rules;
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Empire && s.Type != Refs.Coruscant
            && Family.Of(s.Type) < Families.RimSystem
            && !s.Contents.Any(x => Family.Of(x.Type) is >= Families.Headquarters and < Families.IonCannon));
        CheckReveal(game, Owner.Alliance, target, g.EspionageRevealAdd, g.EspionageRevealRoll, Families.RimSystem);

        GameState own = Game();
        StarSystem neutral = own.Systems.First(s => s.Owner == Owner.Neutral && Family.Of(s.Type) < Families.RimSystem);
        Character agent = FreeAgents(own, Owner.Alliance)[0];
        agent.Skills[SkillIndex.Espionage] = 200;
        Mission m = Missions.Create(own, Refs.EspionageMission, Owner.Alliance, neutral, [agent], [], 0,
            mandatory: false);
        int p = Missions.Probability(own, m, agent)!.Value;
        ForceDraws(own, r => r.Percent() < p);
        List<(string Site, int N, int Result)> draws = own.Random.Trace = [];
        Missions.Execute(own, m);
        Assert.Equal(MissionTaskStatus.Succeeded, m.TaskStatus);
        Assert.DoesNotContain(draws, d => d.Site is DrawSite.EspionageReveal or DrawSite.RevealPick);
    }

    /// <summary>
    /// Espionage reveal at an Empire-owned Coruscant: n = G CoruscantRevealAdd + roll(G CoruscantRevealRoll) over core
    /// and rim systems.
    /// </summary>
    [GameFact]
    public void EspionageAtCoruscantRevealsCoreAndRim()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        Assert.Equal(Owner.Empire, coruscant.Owner);
        Assert.DoesNotContain(coruscant.Contents, x => Family.Of(x.Type) is >= Families.Headquarters
            and < Families.IonCannon && x.Usable);
        CheckReveal(game, Owner.Alliance, coruscant, game.Rules.CoruscantRevealAdd, game.Rules.CoruscantRevealRoll,
            Families.Abode);
    }

    /// <summary>
    /// Espionage reveal at a core system holding a Usable headquarters: n = G HqRevealAdd + roll(G HqRevealRoll) over
    /// core and rim systems.
    /// </summary>
    [GameFact]
    public void EspionageAtAHeadquartersRevealsCoreAndRim()
    {
        GameState game = Game();
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance && s.Populated
            && Family.Of(s.Type) < Families.RimSystem);
        target.Add(new GameObject(Refs.HeadquartersType, Owner.Alliance, game.NextId()));
        CheckReveal(game, Owner.Empire, target, game.Rules.HqRevealAdd, game.Rules.HqRevealRoll, Families.Abode);
    }

    /// <summary>
    /// Force detection: an opposing Force user (Force at least G ForceEncounterMinForce) directly in an opposing system
    /// meets the member: p = Force(a) + Force(b) + G ForceDetectionOffset when both Forces are nonzero, chance(p) only
    /// when p &gt; 0; a detection of a Team member foils the mission.
    /// </summary>
    [GameFact]
    public void ForceDetectionChanceFromBothForces()
    {
        MissionCompletion Run(int memberForce, bool detected, out List<(string Site, int N, int Result)> draws)
        {
            GameState game = Game();
            StarSystem x = game.Systems.First(s => s.Owner == Owner.Empire && s.Populated);
            foreach (GameObject t in x.Contents.Where(o => Family.IsTroop(o.Type) || o is Character).ToList())
            {
                Objects.Destroy(game, t, DestroyedReason.Scrapped);
            }

            game.Clock.Flush(game);
            Character vader = game.Known.Vader!;
            Character luke = game.Known.Luke!;
            x.Add(vader);
            (vader.ForceRank, vader.ForceBonus) = (game.Rules.ForceEncounterMinForce + 30, 0);
            (luke.ForceRank, luke.ForceBonus) = (memberForce, 0);
            int p = vader.Force + memberForce + game.Rules.ForceDetectionOffset;
            Mission m = Missions.Create(game, Refs.EspionageMission, Owner.Alliance, x, [luke], [], 0,
                mandatory: false, origin: x);
            (m.Phase, m.LastPhase) = (2, 2);
            ForceDraws(game, r => (r.Percent() < p) == detected);
            draws = game.Random.Trace = [];
            Missions.Encounters(game, m);
            game.Random.Trace = null;
            return m.CompletionStatus;
        }

        Assert.NotEqual(MissionCompletion.None, Run(40, true, out List<(string Site, int N, int Result)> hit));
        Assert.Equal(DrawSite.ForceDetect, hit[0].Site);
        Assert.Equal(MissionCompletion.None, Run(40, false, out List<(string Site, int N, int Result)> miss));
        Assert.Equal(DrawSite.ForceDetect, miss[0].Site);
        Assert.Equal(MissionCompletion.None, Run(0, false, out List<(string Site, int N, int Result)> none));
        Assert.DoesNotContain(none, d => d.Site == DrawSite.ForceDetect);
    }

    /// <summary>
    /// Leader choice (a movement mission puts its leader in Team, the others in Decoy): a higher rank wins (major 3,
    /// minor 2, special force 1); on an equal rank strictly higher leadership wins, else the first in key order.
    /// </summary>
    [GameFact]
    public void LeaderIsTheHighestRankThenLeadership()
    {
        GameState game = Game();
        List<Character> agents = FreeAgents(game, Owner.Alliance);
        Character major = agents.First(c => Family.Of(c.Type) < Families.MinorCharacter);
        List<Character> minors = [.. agents.Where(c => Family.Of(c.Type) >= Families.MinorCharacter)
            .OrderBy(c => c.Ref).Take(2)];
        Agent special = SpecialForce(game, Owner.Alliance);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        Agent Leader(params Agent[] team) => Missions.Create(game, Refs.MoveMission, Owner.Alliance, target, team, [],
            0, mandatory: false).Team.Single();

        major.Skills[SkillIndex.Leadership] = 0;
        minors[0].Skills[SkillIndex.Leadership] = 100;
        Assert.Same(major, Leader(minors[0], special, major));
        Assert.Same(minors[0], Leader(minors[0], special));
        minors[1].Skills[SkillIndex.Leadership] = 100;
        Assert.Same(minors[0], Leader(minors[0], minors[1]));
        minors[1].Skills[SkillIndex.Leadership] = 150;
        Assert.Same(minors[1], Leader(minors[0], minors[1]));
    }

    /// <summary>
    /// Speed rule on entering phase 2: every character member gets MissionHyperdriveModifier = G HanHyperdriveModifier
    /// when Han is on the mission, not captured, and no special force is a member; else G HyperdriveModifier.
    /// </summary>
    [GameFact]
    public void HanSpeedsUpHisMissionWithoutSpecialForces()
    {
        GameState game = Game();
        RuleSettings g = game.Rules;
        Assert.NotEqual(g.HyperdriveModifier, g.HanHyperdriveModifier);
        Character han = game.Known.Han!;
        Character leia = game.Known.Leia!;
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance && s != han.System);
        int? Speed(Character c, params Agent[] team)
        {
            Mission m = Missions.Create(game, Refs.MoveMission, Owner.Alliance, target, team, [], 0, mandatory: false);
            game.Clock.Flush(game);
            Assert.True(m.LastPhase >= MissionPhase.LeaderSelection);
            int? v = c.MissionHyperdriveModifier;
            foreach (Agent a in m.Members.ToList())
            {
                Missions.Leave(game, m, a);
            }

            game.Clock.Flush(game);
            return v;
        }

        Assert.Equal(g.HanHyperdriveModifier, Speed(leia, han, leia));
        Assert.Equal(g.HyperdriveModifier, Speed(leia, leia));
        Assert.Equal(g.HyperdriveModifier, Speed(han, han, SpecialForce(game, Owner.Alliance)));
    }

    /// <summary>
    /// Return-mission encounter codes from the source mission (phases 2, 3, 7, 9): 0, 1, 1, 4; when the source's
    /// LastPhase is above 6 and its CompletionStatus is 7 (target destroyed), phases 2 and 3 become 3 and 0; when
    /// LastPhase is above 4 but not above 6, phases 2 and 3 become 0.
    /// </summary>
    [GameFact]
    public void ReturnMissionEncountersFollowTheSourceMission()
    {
        EncounterCodes Return(int lastPhase, MissionCompletion status)
        {
            GameState game = Game();
            Character han = game.Known.Han!;
            StarSystem enemy = game.Systems.First(s => s.Owner == Owner.Empire && s.Populated);
            Mission m = Missions.Create(game, Refs.EspionageMission, Owner.Alliance, enemy, [han], [], 0,
                mandatory: false);
            Assert.True(m.Record.HasEncounters);
            (m.Phase, m.LastPhase) = (lastPhase, lastPhase);
            enemy.Add(han);
            Missions.SetCompletion(game, m, status);
            game.Clock.Flush(game);
            return game.Missions.Last(x => x.Type == Refs.ReturnMission).Encounters;
        }

        Assert.Equal(new EncounterCodes(0, 1, 1, 4), Return(3, MissionCompletion.TargetDestroyed));
        Assert.Equal(new EncounterCodes(0, 0, 1, 4), Return(5, MissionCompletion.TargetDestroyed));
        Assert.Equal(new EncounterCodes(0, 1, 1, 4), Return(7, MissionCompletion.Done));
        Assert.Equal(new EncounterCodes(3, 0, 1, 4), Return(7, MissionCompletion.TargetDestroyed));
    }
}
