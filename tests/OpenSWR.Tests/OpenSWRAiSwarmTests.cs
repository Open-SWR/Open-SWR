using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent swarm groups: idle fleets, stale targets, and the won-assault rule.</summary>
public class OpenSWRAiSwarmTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game(bool control)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Empire) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = control ? ai : new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = control ? new ComputerController(Owner.Alliance) { Rand = _ => 0 }
            : new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    /// <summary>
    /// Rules 1 and 2: an idle fleet past IdleDays forms a group of its own; a target is shared by at most
    /// MaxShareGroups groups (the Empire: a fleet whose troop room fits shares a target whose holder's does not), the
    /// HQ siege target aside.
    /// </summary>
    [GameFact]
    public void IdleFleetsFormGroupsWithTheirOwnTargets()
    {
        (GameState game, OpenSWRController? ai) = Game(control: true);
        int most = 0;
        while (game.Day < 150 && !game.GameOver)
        {
            game.Clock.Step(game);
            List<AttackGroup> groups = ai.Board.Groups;
            most = Math.Max(most, groups.Count);
            StarSystem? siege = ai.Swarm.SiegeTarget(game);
            Assert.All(groups.Where(g => g.Target != siege).GroupBy(g => g.Target),
                t => Assert.InRange(t.Count(), 1, SwarmStep.MaxShareGroups));
            Assert.All(groups, g => Assert.NotNull(g.Fleet));
        }
        output.WriteLine($"most groups at once {most}");
        Assert.True(most >= 1);
    }

    /// <summary>Rule 2: a stale target is accepted at the median enemy fleet strength seen, refused below.</summary>
    [GameFact]
    public void StaleTargetAtTheMedian()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        ai.Swarm.SawEnemyFleets(game.Day, 100, 200, 300);
        Assert.Equal(200, ai.Swarm.MedianEnemyFleet);
        Assert.True(ai.Swarm.SwarmStaleAccept(200));
        Assert.False(ai.Swarm.SwarmStaleAccept(199));
    }

    /// <summary>
    /// GitHub issue 1: an unscouted enemy system is stale, not fresh, so on day 2 a loaded swarm fleet weaker than the
    /// median enemy fleet does not launch there (before the fix it did: 1.5 x the target's unknown, 0, known strength).
    /// </summary>
    [GameFact]
    public void WeakFleetWaitsAtAnUnscoutedTarget()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        game.Controllers[Owner.Empire] = ai;
        StarSystem target = game.Systems.Where(s => s.Owner == Owner.Alliance && ai.Queries.Unscouted(game, s))
            .OrderBy(s => s.Key).First();
        StarSystem at = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => Orders.Distance(s, target))
            .First();
        CapitalShipRecord row = game.Definitions.CapitalShips.Where(r => r.Empire != 0
            && r.TroopCapacity >= SwarmStep.SwarmTroops).OrderBy(r => r.Common.Ref).First();
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, at, completed: true);
        GameObject ship = Objects.Create(game, row.Common.Ref, Owner.Empire, fleet, completed: true);
        uint troop = game.Definitions.Troops.Where(t => t.Empire != 0).OrderBy(t => t.MaintenanceCost).First()
            .Common.Ref;
        for (int i = 0; i < SwarmStep.SwarmTroops; i++)
        {
            Objects.Create(game, troop, Owner.Empire, ship, completed: true);
        }

        game.Clock.Flush(game);
        ai.Swarm.AddSwarmGroup(target, at, fleet);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        // The median enemy fleet: far stronger.
        ai.Swarm.SawEnemyFleets(game.Day - 1, 10 * k.Strength(fleet, Owner.Empire));
        ai.Think(game);
        var launches = ai.Recorded()
            .IssueTrace!.Where(t => t.Result.Success && t.Command.ArgRef == target
            && t.Command.Targets.Any(x => x.Target == fleet)).ToList();
        output.WriteLine($"target {Family.Of(target.Ref)}:{SdRef.IndexOf(target.Ref)} from {Family.Of(at.Ref)}:{SdRef.IndexOf(at.Ref)}, fleet strength {k.Strength(fleet, Owner.Empire)}, median {ai.Swarm.MedianEnemyFleet}, launches {launches.Count}");
        Assert.Empty(launches);
    }

    /// <summary>
    /// Rule 4: after a won assault 2 troops stay (the rest re-embark) and the group moves on to the next target.
    /// </summary>
    [GameFact]
    public void WonAssaultLeavesTwoAndMovesOn()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        // The "taken" system: an own system the fleet sits at, with 5 own troops.
        StarSystem taken = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => s.Key).First();
        uint troopType = game.Definitions.Troops.First(t => t.Empire != 0).Common.Ref;
        foreach (GameObject t in taken.Contents.Where(x => Family.IsTroop(x.Type) && x.Owner == Owner.Empire).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        for (int i = 0; i < 5; i++)
        {
            Objects.Create(game, troopType, Owner.Empire, taken, completed: true);
        }

        uint ship = game.Definitions.CapitalShips.Where(r => r.Empire != 0 && r.TroopCapacity >= 2)
            .OrderBy(r => r.MaintenanceCost).First().Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, taken, completed: true);
        GameObject x0 = Objects.Create(game, ship, Owner.Empire, fleet, completed: true);
        Objects.Create(game, troopType, Owner.Empire, x0, completed: true);
        game.Clock.Flush(game);
        // 5 - 2 stay.
        Assert.Equal(3, ai.Swarm.SwarmSpareForTest(game, taken).Count);
        // The group's target was taken (now own).
        ai.Swarm.AddSwarmGroup(taken, taken, fleet);
        ai.SystemValues.RefreshValues(game);
        ai.DayDue();
        var k = new OpenSWRController.Known(game, Owner.Empire);
        ai.Attacks.Attack(game, k, new Claims(), [], ai.Queries.Sectors(game));
        AttackGroup g = Assert.Single(ai.Board.Groups, x => x.Fleet == fleet.Ref);
        output.WriteLine(
            $"staging {g.Staging?.Ref}, next target {Family.Of(g.Target.Ref)}:{SdRef.IndexOf(g.Target.Ref)}");
        Assert.Same(taken, g.Staging);
        Assert.NotSame(taken, g.Target);
        Assert.Equal(Owner.Alliance, Knowledge.See(game, g.Target, Owner.Empire).Owner);
    }

    /// <summary>
    /// The measurement changes nothing: the same orders for 120 days with no recorder and with every log on.
    /// </summary>
    [GameFact]
    public void MeasurementChangesNothing()
    {
        List<string> Orders(bool measure)
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            var ai = new OpenSWRController(Owner.Empire) { Recorder = measure ? TestRecorder.AllOn() : null };
            game.Controllers[Owner.Empire] = ai;
            game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = _ => 0 };
            foreach (SideState s in game.Sides.Values)
            {
                s.Speed = 12;
            }

            game.BattleResults = _ => null;
            var orders = new List<string>();
            game.Clock.Executed += (c, r) =>
            {
                if (c.Side == Owner.Empire && c.Type is not (CommandType.TickToken or CommandType.GameSpeed))
                {
                    orders.Add($"{(int)c.Type} {string.Join(",", c.Targets.Select(x => x.Target.Ref))} {c.ArgRef?.Ref} {string.Join(",", c.Fields)} {r.Success}");
                }
            };
            while (game.Day < 120 && !game.GameOver)
            {
                game.Clock.Step(game);
            }

            return orders;
        }
        List<string> off = Orders(false);
        Assert.NotEmpty(off);
        Assert.Equal(off, Orders(true));
    }

    /// <summary>
    /// AssaultTroops: rule 2, a swarm base's spare troops leave highest attack strength first; rule 1,
    /// the assault pick is a buildable troop with at least the cheapest troop's attack strength.
    /// </summary>
    [GameFact]
    public void AssaultTroopsLeaveStrongestFirst()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        StarSystem s = game.Systems.Where(x => x.Owner == Owner.Empire).OrderBy(x => x.Key).First();
        foreach (GameObject t in s.Contents.Where(x => Family.IsTroop(x.Type)).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        var types = Definitions.Troops.Where(t => t.Empire != 0).OrderBy(t => t.AttackStrength)
            .ThenBy(t => t.Common.Ref).ToList();
        for (int i = 0; i < 6; i++)
        {
            Objects.Create(game, types[0].Common.Ref, Owner.Empire, s, completed: true);
        }

        for (int i = 0; i < 2; i++)
        {
            Objects.Create(game, types[^1].Common.Ref, Owner.Empire, s, completed: true);
        }

        game.Clock.Flush(game);
        uint Attack(GameObject t) => Definitions.Troops.First(r => r.Common.Ref == t.Type).AttackStrength;
        List<GameObject> on = ai.Swarm.SwarmSpareForTest(game, s);
        Assert.NotEmpty(on);
        Assert.Equal(types[^1].AttackStrength, Attack(on[0]));
        Assert.Equal(on.Select(Attack).OrderByDescending(a => a), on.Select(Attack));
        uint cheapest = Research.Buildable(game, Owner.Empire, Families.TrainingFacility)
            .Where(r => Family.IsTroop(r.Common.Ref))
            .OrderBy(r => game.MaintenanceCost(r.Common.Ref)).First().Common.Ref;
        SdRecord? pick = ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, int.MaxValue);
        Assert.NotNull(pick);
        output.WriteLine($"assault pick {pick!.Common.Ref}, cheapest {cheapest}");
        Assert.True(pick.GetOrZero(SdField.TroopAttackStrength) >= Definitions.Troops.First(r
            => r.Common.Ref == cheapest).AttackStrength);
    }

    /// <summary>
    /// AssaultPrice, from the base install's troop stats: the Empire's best assault troop defends at least half as well
    /// per maintenance as its best garrison troop (rule 1 of AssaultTroops stays on), the Alliance's does not (rule 1
    /// off).
    /// </summary>
    [GameFact]
    public void AssaultTroopGarrisonsFromStats()
    {
        GameState game = OpenSWRAiTests.NewGame(874334749, Owner.Empire);
        game.Clock.Step(game);
        var empire = new OpenSWRController(Owner.Empire);
        var alliance = new OpenSWRController(Owner.Alliance);
        Assert.True(empire.Doctrine.AssaultTroopGarrisons(game));
        Assert.False(alliance.Doctrine.AssaultTroopGarrisons(game));
    }

    /// <summary>
    /// Generals: an attack group fleet at a system with a free character that can be a general and leads better than it
    /// negotiates or spies takes that minor character aboard as its general; a diplomat (diplomacy above leadership) or
    /// a major character is never taken.
    /// </summary>
    [GameFact]
    public void GroupFleetTakesAGeneral()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        int Skill(Character c, int s) => Missions.Enhanced(game, c, s);
        Character c = game.Characters.Where(c => c.Owner == Owner.Empire && c.Definition.CanBeGeneral != 0
            && Missions.Location(c) is StarSystem && Family.Of(c.Type) >= Families.MinorCharacter
                && Skill(c, SkillIndex.Leadership) >= Skill(c, SkillIndex.Diplomacy)
                    && Skill(c, SkillIndex.Leadership) >= Skill(c, SkillIndex.Espionage))
            .OrderBy(c => c.Key).First();
        var at = (StarSystem)Missions.Location(c)!;
        var others = at.Contents.OfType<Character>()
            .Where(x => x.Owner == Owner.Empire
            && (Skill(x, SkillIndex.Diplomacy) > Skill(x, SkillIndex.Leadership)
            || Family.Of(x.Type) < Families.MinorCharacter)).ToList();
        uint plain = Definitions.CapitalShips.Where(r => r.Empire != 0).OrderBy(r => r.MaintenanceCost).First()
            .Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, at, completed: true);
        Objects.Create(game, plain, Owner.Empire, fleet, completed: true);
        game.Clock.Flush(game);
        Assert.False(SwarmStep.HasGeneral(fleet));
        ai.Swarm.AssignGenerals(game, new Claims(), [fleet]);
        foreach (Command command in ai.Recorded().IssueTrace!.Select(x => x.Command))
        {
            game.Clock.Submit(command);
        }

        for (int i = 0; i < 24 && !SwarmStep.HasGeneral(fleet); i++)
        {
            game.Clock.Step(game);
        }

        output.WriteLine($"general {c.Key} leadership {Skill(c, SkillIndex.Leadership)}, kind {c.CommandKind}");
        Assert.True(SwarmStep.HasGeneral(fleet));
        Assert.All(others, x => Assert.Equal(0, x.CommandKind));
    }
}
