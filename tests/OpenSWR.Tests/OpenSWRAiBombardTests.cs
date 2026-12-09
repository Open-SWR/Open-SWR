using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent Bombard step: own fleets with bombardment bombard enemy garrisons; when the step runs for each side;
/// the bombard admirals.
/// </summary>
public partial class OpenSWRAiBombardTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    /// <summary>
    /// A new game (Alliance side) with the Alliance's weakest fleet with bombardment moved into an Empire-held system
    /// whose view shows Empire troops, no Empire fleet (moved out) and Alliance support below 50 %.
    /// </summary>
    static (GameState Game, OpenSWRController Ai, Fleet Fleet, StarSystem Target) Setup()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Alliance) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        var k0 = new OpenSWRController.Known(game, Owner.Alliance);
        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Alliance && f.Usable && !f.Enroute && Combat.FleetBombard(game, f) > 0)
            .OrderBy(f => k0.Strength(f, Owner.Alliance)).ThenBy(f => f.Key).First();
        StarSystem target = game.Systems.Where(s => s.Owner == Owner.Empire && s.Support < 50
            && s.Contents.Any(x => Family.IsTroop(x.Type) && x.Owner == Owner.Empire && x.Existing)).OrderBy(s => s.Key)
                .First();
        // The Empire's fleets there leave for another Empire system: a weak (empty) orbit.
        StarSystem elsewhere = game.Systems.Where(s => s.Owner == Owner.Empire && s != target).OrderBy(s => s.Key)
            .First();
        foreach (Fleet f in target.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire).ToList())
        {
            Objects.SetParent(game, f, elsewhere);
        }

        Objects.SetParent(game, fleet, target);
        // The own fleet makes the system's view live (no flush: no arrival handling).
        Knowledge.RecomputeSystem(game, target);
        return (game, ai, fleet, target);
    }

    static List<Command> Bombards(OpenSWRController ai)
        => [.. ai.Recorded()
        .IssueTrace!.Where(x => x.Result.Success && x.Command.Type is >= CommandType.Bombard
        and <= CommandType.BombardDestroy).Select(x => x.Command)];

    /// <summary>
    /// A fleet with bombardment in an enemy system with a weak orbit bombards (the bombard order at that system, the
    /// fleet a target).
    /// </summary>
    [GameFact]
    public void WeakOrbitBombards()
    {
        (GameState game, OpenSWRController ai, Fleet? fleet, StarSystem? target) = Setup();
        ai.Bombards.Bombard(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims());
        output.WriteLine($"fleet {Family.Of(fleet.Ref)}:{SdRef.IndexOf(fleet.Ref)} bombard {Combat.FleetBombard(game, fleet)} at {Family.Of(target.Ref)}:{SdRef.IndexOf(target.Ref)}");
        Command c = Assert.Single(Bombards(ai));
        Assert.Equal(CommandType.Bombard, c.Type);
        Assert.Same(target, c.ArgRef);
        Assert.Contains(c.Targets, t => t.Target == fleet);
        Assert.Equal(1, ai.Recorded().Bombards);
    }

    /// <summary>A known enemy fleet stronger than the bombarding fleets blocks the bombardment.</summary>
    [GameFact]
    public void StrongEnemyFleetBlocks()
    {
        (GameState game, OpenSWRController ai, Fleet? fleet, StarSystem? target) = Setup();
        var k0 = new OpenSWRController.Known(game, Owner.Empire);
        Fleet enemy = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Empire && f.Usable && !f.Enroute)
            .OrderByDescending(f => k0.Strength(f, Owner.Empire)).ThenBy(f => f.Key).First();
        Objects.SetParent(game, enemy, target);
        Knowledge.RecomputeSystem(game, target);
        var k = new OpenSWRController.Known(game, Owner.Alliance);
        output.WriteLine(
            $"enemy fleet strength {k.Strength(enemy, Owner.Empire)}, own {k.Strength(fleet, Owner.Alliance)}");
        Assert.True(k.Strength(enemy, Owner.Empire) > k.Strength(fleet, Owner.Alliance));
        ai.Bombards.Bombard(game, k, new Claims());
        Assert.Empty(Bombards(ai));
    }

    /// <summary>
    /// The 5-day cooldown: no second bombardment of the system before <c>BombardStep.BombardDays</c> days,
    /// one after.
    /// </summary>
    [GameFact]
    public void CooldownHolds()
    {
        (GameState game, OpenSWRController ai, Fleet? fleet, StarSystem? target) = Setup();
        OpenSWRController.Known K() => new(game, Owner.Alliance);
        // The clock's arrival handling of a fleet set into the system by hand makes it Enroute: each check takes a
        // fresh fleet.
        var fresh = new Queue<Fleet>(game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f != fleet && f.Owner == Owner.Alliance && f.Usable && !f.Enroute
                && Combat.FleetBombard(game, f) > 0).OrderBy(f => f.Key));
        void Fresh()
        {
            Objects.SetParent(game, fresh.Dequeue(), target);
            Knowledge.RecomputeSystem(game, target);
        }
        ai.Bombards.Bombard(game, K(), new Claims());
        Assert.Single(Bombards(ai));
        // Same day.
        ai.Bombards.Bombard(game, K(), new Claims());
        Assert.Single(Bombards(ai));
        int first = game.Day;
        // Both sides are human controllers: the AI's orders never run, nothing is bombarded.
        while (game.Day < first + BombardStep.BombardDays - 1)
        {
            game.Clock.Step(game);
        }

        Fresh();
        ai.Bombards.Bombard(game, K(), new Claims());
        Assert.Single(Bombards(ai));
        while (game.Day < first + BombardStep.BombardDays)
        {
            game.Clock.Step(game);
        }

        Fresh();
        output.WriteLine($"day {first} → {game.Day}, {Bombards(ai).Count} bombardments");
        ai.Bombards.Bombard(game, K(), new Claims());
        Assert.Equal(2, Bombards(ai).Count);
        Assert.All(Bombards(ai), c => Assert.Same(target, c.ArgRef));
    }

    /// <summary>The cooldown survives save, then load.</summary>
    [GameFact]
    public void CooldownSaved()
    {
        (GameState game, OpenSWRController ai, Fleet _, StarSystem _) = Setup();
        ai.Bombards.Bombard(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims());
        string j = ai.Save().ToJsonString();
        Assert.Contains("\"bombarded\"", j);
        var copy = new OpenSWRController(Owner.Alliance);
        copy.Load(game, 0, ai.Save());
        Assert.Equal(j, copy.Save().ToJsonString());
    }
}
