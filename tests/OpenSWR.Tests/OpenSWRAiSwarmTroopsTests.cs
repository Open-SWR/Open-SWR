using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Swarm step troops: troop fit to targets and the reload base of a group short of troops.</summary>
public class OpenSWRAiSwarmTroopsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Empire) { Recorder = new TestRecorder { IssueTrace = [] } };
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

    static uint Troop(GameState game, Owner side)
        => game.Definitions.Troops.Where(t => (side == Owner.Alliance ? t.Alliance : t.Empire) != 0)
        .OrderBy(t => t.MaintenanceCost).First().Common.Ref;

    /// <summary>
    /// The known enemy troops at an Alliance system set to <paramref name="n"/> (real troops, view refreshed).
    /// </summary>
    static void EnemyTroops(GameState game, StarSystem s, int n)
    {
        foreach (GameObject t in s.Contents.Where(x => Family.IsTroop(x.Type)).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        for (int i = 0; i < n; i++)
        {
            Objects.Create(game, Troop(game, Owner.Alliance), Owner.Alliance, s, completed: true);
        }

        game.Clock.Flush(game);
        Knowledge.Update(game, s, KnowledgeMode.Everything, Owner.Empire);
    }

    static Fleet FleetWithRoom(GameState game, StarSystem at, int room)
    {
        uint ship = game.Definitions.CapitalShips.Where(r => r.Empire != 0 && r.TroopCapacity == room)
            .OrderBy(r => r.Common.Ref).First().Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, at, completed: true);
        Objects.Create(game, ship, Owner.Empire, fleet, completed: true);
        game.Clock.Flush(game);
        return fleet;
    }

    /// <summary>A fleet with room 2 skips a target needing 6 and takes one needing 2.</summary>
    [GameFact]
    public void RoomFitsTarget()
    {
        (GameState game, OpenSWRController? ai) = Game();
        var targets = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).Take(2).ToList();
        // 1.5 x 3 gives 5, + 1 = 6.
        EnemyTroops(game, targets[0], 3);
        // At least 2.
        EnemyTroops(game, targets[1], 0);
        Fleet fleet = FleetWithRoom(game, game.Systems.First(s => s.Owner == Owner.Empire), 2);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Equal(6, ai.Queries.AttackTroopsFor(k, targets[0]));
        Assert.Equal(2, ai.Queries.AttackTroopsFor(k, targets[1]));
        Assert.False(ai.Swarm.FitsRoom(game, k, fleet, targets[0]));
        Assert.True(ai.Swarm.FitsRoom(game, k, fleet, targets[1]));
    }

    /// <summary>
    /// A swarm group loads its target's landing need, and at least the swarm troops (4) within the fleet's troop room;
    /// late in the game the Empire loads only the landing need.
    /// </summary>
    [GameFact]
    public void SwarmTroopsForTarget()
    {
        (GameState game, OpenSWRController? ai) = Game();
        var targets = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).Take(2).ToList();
        EnemyTroops(game, targets[0], 3);
        // A bare view: no troops, shields or yards.
        foreach (GameObject x in targets[1].Contents.Where(x => Family.Of(x.Type) is Families.PlanetaryShield
            or (>= Families.Shipyard and < Families.Mine)).ToList())
        {
            Objects.Destroy(game, x, DestroyedReason.Scrapped);
        }

        EnemyTroops(game, targets[1], 0);
        StarSystem home = game.Systems.First(s => s.Owner == Owner.Empire);
        Fleet small = FleetWithRoom(game, home, 2);
        Fleet big = FleetWithRoom(game, home, game.Definitions.CapitalShips
            .Where(r => r.Empire != 0 && r.TroopCapacity > SwarmStep.SwarmTroops).Min(r => (int)r.TroopCapacity));
        var k = new OpenSWRController.Known(game, Owner.Empire);
        int bare = ai.Attacks.LandingNeed(k, targets[1]);
        Assert.Equal((6, 1), (ai.Attacks.LandingNeed(k, targets[0]), bare));
        Assert.Equal(2, ai.Swarm.SwarmTroopsFor(game, k, small, targets[1]));
        Assert.Equal(SwarmStep.SwarmTroops, ai.Swarm.SwarmTroopsFor(game, k, big, targets[1]));
        Assert.Equal(6, ai.Swarm.SwarmTroopsFor(game, k, small, targets[0]));
        Assert.Equal(6, ai.Swarm.SwarmTroopsFor(game, k, big, targets[0]));
        Clock clock = game.Clock;
        clock.Restore(clock.Tick, AiQueries.EmpireLateDay, clock.TicksPerDay, clock.SubTick, clock.DayDue, clock.Serial);
        Assert.Equal(1, ai.Swarm.SwarmTroopsFor(game, k, big, targets[1]));
        Assert.Equal(6, ai.Swarm.SwarmTroopsFor(game, k, small, targets[0]));
    }

    /// <summary>A short group at a base without spare troops moves its base to a system with spare troops.</summary>
    [GameFact]
    public void ShortGroupReloadsWhereTroopsAre()
    {
        (GameState game, OpenSWRController? ai) = Game();
        var own = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => s.Key).ToList();
        (StarSystem empty, StarSystem? full) = (own[0], own.First(s => s != own[0] && s.Populated));
        foreach (GameObject t in empty.Contents.Where(x => Family.IsTroop(x.Type)).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        for (int i = 0; i < 8; i++)
        {
            Objects.Create(game, Troop(game, Owner.Empire), Owner.Empire, full, completed: true);
        }

        Fleet fleet = FleetWithRoom(game, empty,
            game.Definitions.CapitalShips.Where(r => r.Empire != 0 && r.TroopCapacity >= 4)
            .Min(r => (int)r.TroopCapacity));
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Alliance);
        ai.Swarm.AddSwarmGroup(target, empty, fleet);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        StarSystem? reload = ai.Swarm.ReloadBase(game, k, ai.Board.Groups[^1], fleet, new Claims());
        output.WriteLine($"base {Family.Of(empty.Ref)}:{SdRef.IndexOf(empty.Ref)} → {reload?.Ref}");
        Assert.NotNull(reload);
        Assert.True(ai.Swarm.SwarmSpareForTest(game, reload!).Count >= 1);
    }
}
