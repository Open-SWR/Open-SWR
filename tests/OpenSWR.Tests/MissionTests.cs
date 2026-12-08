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
    /// Encounter resolver in phase 2 (nibble 2, at the origin): the garrison troops directly in the system form the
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
}
