using OpenSWR.Sim;
using static OpenSWR.Tests.TestDraws;

namespace OpenSWR.Tests;

/// <summary>Requirement / surplus, start, Suppressing and end, incidents, incite and subdue, mission totals.</summary>
public class UprisingTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);

    /// <summary>A copy of the game generator: the draws the sim is about to make, predicted.</summary>
    static GameRandom Clone(GameState game) => new(game.Random.State);

    /// <summary>The uprising tables' maximum chance.</summary>
    const int MaximumChance = 99;

    static List<GameObject> Troops(StarSystem s, Owner side) =>
        s.Contents.Where(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == side).ToList();

    static List<Character> Characters(StarSystem s, Owner side) =>
        s.Contents.OfType<Character>().Where(c => c.Usable && c.Owner == side
        && Family.Of(c.Type) < Families.SpecialForce).ToList();

    /// <summary>
    /// A Populated Empire system with Empire share below 60, its regiments beyond the requirement removed (surplus 0).
    /// </summary>
    static StarSystem Disloyal(GameState game)
    {
        StarSystem s = game.SystemsOf(Owner.Empire).First(s => s.Populated && s.SupportFor(Owner.Empire) < 60);
        foreach (GameObject t in Troops(s, Owner.Empire).Skip(s.GarrisonRequirement))
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        game.Clock.Flush(game);
        return s;
    }

    /// <summary>
    /// req0 = ceildiv(60 - share, 10) below 60. Halved (div 2) with DeathStarNearby for owner 2, doubled while
    /// Uprising.
    /// </summary>
    [GameTheory]
    [InlineData(59, false, false, 1, 1)]
    [InlineData(49, false, false, 2, 2)]
    [InlineData(60, false, false, 0, 0)]
    [InlineData(0, false, false, 6, 6)]
    [InlineData(40, false, true, 4, 4)]
    [InlineData(40, true, false, 1, 2)]
    [InlineData(50, true, false, 0, 1)]
    [InlineData(40, true, true, 2, 4)]
    public void RequirementAndSurplus(int share, bool deathStar, bool uprising, int empire, int alliance)
    {
        GameState game = Game();
        StarSystem s = Disloyal(game);
        (s.Support, s.DeathStarNearby, s.Uprising) = (100 - share, deathStar, uprising);
        Assert.Equal(empire, Systems.Requirement(game, s));
        s.GarrisonRequirement = empire;
        Assert.Equal(s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable) - empire, Systems.Surplus(s));

        (s.Owner, s.Support) = (Owner.Alliance, share);
        Assert.Equal(alliance, Systems.Requirement(game, s));
        s.Populated = false;
        Assert.Equal(0, Systems.Requirement(game, s));
        (s.Populated, s.Owner) = (true, Owner.Neutral);
        Assert.Equal(0, Systems.Requirement(game, s));
        Assert.Equal(0, Systems.Surplus(s));
    }

    /// <summary>
    /// A lost regiment starts the uprising: requirement doubled, facilities suspended, the uprising timers start.
    /// With 2 * req regiments the uprising is Suppressing (suppress timer). The suppress timer action ends it.
    /// </summary>
    [GameFact]
    public void UprisingStartSuppressEnd()
    {
        GameState game = Game();
        StarSystem s = Disloyal(game);
        int req = s.GarrisonRequirement;
        List<GameObject> troops = Troops(s, Owner.Empire);
        Assert.True(req > 0);
        Assert.Equal((req, 0, false), (troops.Count, s.GarrisonSurplus, s.Uprising));
        var facilities = s.Contents.OfType<Facility>().Where(f => f.Existing).ToList();
        var draws = new List<(string Site, int N, int Result)>();
        game.Random.Trace = draws;

        Objects.Destroy(game, troops[0], DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        Assert.True(s.Uprising);
        Assert.False(s.Suppressing);
        Assert.Equal((2 * req, req - 1 - 2 * req), (s.GarrisonRequirement, s.GarrisonSurplus));
        Assert.All(facilities, f => Assert.True(f.Suspended));
        Assert.True(game.Timers[(TimerType.UprisingSupport, s.Ref)].Active
            && game.Timers[(TimerType.UprisingIncident, s.Ref)].Active);
        // Uprising timer start roll(70).
        Assert.Contains(draws, d => d is { Site: DrawSite.Timer, N: 71 });

        for (int i = req - 1; i < 2 * req; i++)
        {
            Objects.Create(game, Refs.EmpireArmy, Owner.Empire, s, completed: true);
        }

        game.Clock.Flush(game);
        Assert.Equal((true, true, 0), (s.Uprising, s.Suppressing, s.GarrisonSurplus));
        Assert.True(game.Timers[(TimerType.Suppress, s.Ref)].Active);
        // Suppress timer start roll(20).
        Assert.Contains(draws, d => d is { Site: DrawSite.Timer, N: 21 });

        Systems.SuppressTimer(game, s);
        game.Clock.Flush(game);
        Assert.Equal((false, false, req), (s.Uprising, s.Suppressing, s.GarrisonRequirement));
        Assert.False(game.Timers[(TimerType.Suppress, s.Ref)].Active
            || game.Timers[(TimerType.UprisingSupport, s.Ref)].Active
            || game.Timers[(TimerType.UprisingIncident, s.Ref)].Active);
        Assert.All(facilities, f => Assert.False(f.Suspended));
    }

    /// <summary>
    /// Sets the incite total so that the coming incident's key is <paramref name="key"/>; returns the predicting
    /// generator after the two key rolls.
    /// </summary>
    static GameRandom AimKey(GameState game, StarSystem s, int key)
    {
        GameRandom clone = Clone(game);
        clone.Roll(7);
        int r = clone.Roll(9) + 1 + clone.Roll(9) + 1;
        s.InciteTotal = key - (r + Systems.BaseRequirement(game, s.SupportFor(s.Owner)) - Troops(s, s.Owner).Count
            + s.SubdueTotal - Missions.Stormtroopers(s));
        return clone;
    }

    /// <summary>
    /// Key 9: u1 = 1 (a facility, DestroyedReason 8), u2 = 3 (a character's injury check). Then the support change.
    /// </summary>
    [GameFact]
    public void IncidentDestroysFacilityAndInjures()
    {
        GameState game = Game();
        StarSystem s = game.Known.Coruscant!;
        var facilities = s.Contents.Where(x => Family.IsFacility(x.Type) && x.Usable
            && x.Owner == Owner.Empire).ToList();
        List<Character> characters = Characters(s, Owner.Empire);
        Assert.NotEmpty(facilities);
        Assert.NotEmpty(characters);
        s.IncidentSupportDelta = -2;
        int share = s.SupportFor(Owner.Empire);
        GameRandom clone = AimKey(game, s, 9);
        int k1 = clone.Roll(facilities.Count - 1);
        var draws = new List<(string Site, int N, int Result)>();
        game.Random.Trace = draws;

        Systems.Incident(game, s);
        Assert.Equal([DrawSite.Informant, DrawSite.UprisingRoll, DrawSite.UprisingRoll, DrawSite.IncidentPick,
            DrawSite.CharacterPick, DrawSite.Injury],
            draws.Take(6).Select(d => d.Site));
        // roll(7).
        Assert.Equal([8], draws.Take(1).Select(d => d.N));
        Assert.Equal([facilities[k1]], facilities.Where(f => f.Destroyed));
        Assert.Equal(DestroyedReason.Incident, facilities[k1].DestroyedReason);
        Assert.Equal(share - 2, s.SupportFor(Owner.Empire));
    }

    /// <summary>
    /// Key &gt;= 12: u1 = 2 (a regiment, DestroyedReason 8), u2 = 5 (every captured character freed, State Escaped, no
    /// draw).
    /// </summary>
    [GameFact]
    public void IncidentDestroysTroopAndReleasesAll()
    {
        GameState game = Game();
        StarSystem s = game.Known.Coruscant!;
        List<GameObject> troops = Troops(s, Owner.Empire);
        List<Character> characters = Characters(s, Owner.Empire);
        Assert.NotEmpty(troops);
        foreach (Character c in characters.Take(2))
        {
            (c.State, c.Captured) = (PrisonerState.Captured, true);
        }

        GameRandom clone = AimKey(game, s, 30);
        int k = clone.Roll(troops.Count - 1);

        Systems.Incident(game, s);
        Assert.Equal([troops[k]], troops.Where(t => t.Destroyed));
        Assert.Equal(DestroyedReason.Incident, troops[k].DestroyedReason);
        Assert.All(characters.Take(2), c =>
            Assert.True(c.State == PrisonerState.Escaped && !c.Captured && c.Autorouting));
        Assert.Equal(clone.State, game.Random.State);
    }

    /// <summary>Both escape incidents are suppressed independently of troop losses.</summary>
    [GameTheory]
    [InlineData(11)]
    [InlineData(30)]
    public void NoRandomPrisonerEscapes(int key)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196,
            NoRandomPrisonerEscapes: true), Definitions);
        StarSystem s = game.Known.Coruscant!;
        List<Character> prisoners = Characters(s, Owner.Empire);
        Assert.NotEmpty(prisoners);
        foreach (Character c in prisoners)
        {
            (c.State, c.Captured) = (PrisonerState.Captured, true);
        }
        List<GameObject> troops = Troops(s, Owner.Empire);
        AimKey(game, s, key);
        Systems.Incident(game, s);
        Assert.All(prisoners, c => Assert.True(c.Captured));
        Assert.Contains(troops, t => t.Destroyed);
    }

    /// <summary>
    /// Key 11: u1 = 2, u2 = 4. c = captured count, k = roll(c - 1). The cursor passes k captured characters and picks
    /// the one under it, captured or not (k = 0: the first character, here a free one).
    /// </summary>
    [GameFact]
    public void ReleasePickQuirk()
    {
        GameState game = Game();
        StarSystem s = game.Known.Coruscant!;
        foreach (Character c in game.Characters.Where(c => c.Owner == Owner.Empire && c.Usable).Take(3))
        {
            s.Add(c);
        }

        List<Character> characters = Characters(s, Owner.Empire);
        Assert.True(characters.Count >= 3);
        foreach (Character c in characters.Skip(1).Take(2))
        {
            (c.State, c.Captured) = (PrisonerState.Captured, true);
        }

        GameRandom clone = AimKey(game, s, 11);
        int troops = Troops(s, Owner.Empire).Count;
        if (troops > 0)
        {
            clone.Roll(troops - 1);
        }

        int k = clone.Roll(1);
        Character picked = characters[k == 0 ? 0 : 2];

        Systems.Incident(game, s);
        Assert.True(picked.Autorouting);
        Assert.False(picked.Captured);
        // k = 0 frees nobody: the free first character is picked.
        Assert.Equal(k == 0, characters[2].Captured);
        Assert.True(characters[1].Captured);
    }

    static Mission Mission(GameState game, uint type, Owner side, StarSystem target, int leadership)
    {
        Character agent = game.Characters.First(c => c.Owner == side && c.Placed && c.Existing && !c.OnMission);
        agent.Skills[SkillIndex.Leadership] = leadership;
        return Missions.Create(game, type, side, target, [agent], [], 0, mandatory: false);
    }

    /// <summary>
    /// Incite success: the incident runs on the target (calm) system. TaskStatus 2, with a troop of its owner there.
    /// </summary>
    [GameFact]
    public void InciteRunsIncident()
    {
        GameState game = Game();
        StarSystem s = Disloyal(game);
        Mission m = Mission(game, Refs.InciteMission, Owner.Alliance, s, 1000);
        Assert.Equal(99, Missions.Probability(game, m, m.Team[0]));
        // u1 = u2 = 0.
        s.InciteTotal = -100;
        NextChanceSucceeds(game, MaximumChance);
        var draws = new List<(string Site, int N, int Result)>();
        game.Random.Trace = draws;
        Missions.Execute(game, m);
        Assert.Equal([DrawSite.Incite, DrawSite.Informant, DrawSite.UprisingRoll, DrawSite.UprisingRoll],
            draws.Select(d => d.Site));
        Assert.False(s.Uprising);
        Assert.Equal(MissionTaskStatus.Failed, m.TaskStatus);
    }

    /// <summary>
    /// Subdue draws nothing without Uprising. On success the owner's support changes by 1 + roll(19), then the subdue
    /// end (troops - undoubled requirement &gt;= 0 gives Uprising := 0). TaskStatus 3, Leadership + 1.
    /// </summary>
    [GameFact]
    public void SubdueEndsUprising()
    {
        GameState game = Game();
        StarSystem s = Disloyal(game);
        Mission m = Mission(game, Refs.SubdueMission, Owner.Empire, s, 1000);
        var draws = new List<(string Site, int N, int Result)>();
        game.Random.Trace = draws;
        Missions.Execute(game, m);
        Assert.Empty(draws);

        GameObject troop = Troops(s, Owner.Empire)[0];
        Objects.Destroy(game, troop, DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        // Back to req0 < the doubled requirement.
        Objects.Create(game, Refs.EmpireArmy, Owner.Empire, s, completed: true);
        game.Clock.Flush(game);
        Assert.True(s.Uprising);
        Assert.False(s.Suppressing);
        int share = s.SupportFor(Owner.Empire);
        int lead = m.Team[0].Skills[SkillIndex.Leadership];
        NextChanceSucceeds(game, MaximumChance);
        draws.Clear();
        Missions.Execute(game, m);
        Assert.Equal([DrawSite.Subdue, DrawSite.SubdueDelta], draws.Take(2).Select(d => d.Site));
        // roll(19), system owner = mission owner.
        Assert.Equal(20, draws[1].N);
        Assert.Equal(Math.Min(100, share + 1 + draws[1].Result), s.SupportFor(Owner.Empire));
        Assert.False(s.Uprising);
        Assert.Equal(MissionTaskStatus.Succeeded, m.TaskStatus);
        Assert.Equal(lead + 1, m.Team[0].Skills[SkillIndex.Leadership]);
    }

    /// <summary>
    /// Sum over incite / subdue missions in phase 8 of avgLead div 10 (subdue negated). -2 if an incite counted.
    /// </summary>
    [GameFact]
    public void MissionTotals()
    {
        GameState game = Game();
        StarSystem s = Disloyal(game);
        Mission incite = Mission(game, Refs.InciteMission, Owner.Alliance, s, 57);
        Mission late = Mission(game, Refs.InciteMission, Owner.Alliance, s, 90);
        Mission subdue = Mission(game, Refs.SubdueMission, Owner.Empire, s, 34);
        int Lead(Mission m) => Missions.Enhanced(game, m.Team[0], SkillIndex.Leadership) / 10;
        (incite.Phase, late.Phase, subdue.Phase) = (8, 9, 8);
        Missions.UprisingTotals(game, s);
        Assert.Equal((Lead(incite), -Lead(subdue), -2), (s.InciteTotal, s.SubdueTotal, s.IncidentSupportDelta));

        incite.Phase = 10;
        Missions.UprisingTotals(game, s);
        Assert.Equal((0, -Lead(subdue), 0), (s.InciteTotal, s.SubdueTotal, s.IncidentSupportDelta));
    }

    /// <summary>
    /// A core system's Uprising reaches the other side's frozen view too and posts the uprising message there. The
    /// Alliance player's controller counts the 621 alarm for an Empire core system it does not see.
    /// </summary>
    [GameFact]
    public void CoreUprisingReachesTheFrozenView()
    {
        GameState game = Game();
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance);
        game.Controllers[Owner.Alliance] = human;
        StarSystem s = game.SystemsOf(Owner.Empire).First(s => s.Populated && s.SupportFor(Owner.Empire) < 60
            && Family.Of(s.Type) == Families.CoreSystem && !Knowledge.IsLive(s, Owner.Alliance));
        foreach (GameObject t in Troops(s, Owner.Empire).Skip(s.GarrisonRequirement))
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        game.Clock.Flush(game);
        Assert.False(Knowledge.See(game, s, Owner.Alliance).Uprising);
        Objects.Destroy(game, Troops(s, Owner.Empire)[0], DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        Assert.True(s.Uprising);
        Assert.True(Knowledge.See(game, s, Owner.Alliance).Uprising);
        Assert.Contains(game.Messages, m => m.Side == Owner.Alliance && m.Type == ViewMessageType.Uprising
            && m.Object == s);
        OpenSWR.Sim.Ai.Controller.Deliver(game);
        Assert.Equal(1, human.UprisingAlarms);
    }
}
