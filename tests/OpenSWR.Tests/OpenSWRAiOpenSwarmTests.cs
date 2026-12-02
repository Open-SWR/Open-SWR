using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's open swarm: an Alliance-only experimental step.</summary>
public class OpenSWRAiOpenSwarmTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The thresholds: the view shows at least one Empire system and the side owns one and a half times as many.
    /// </summary>
    [Fact]
    public void DominanceThresholds()
    {
        Assert.True(AiQueries.DominantHold(2, 3));
        Assert.False(AiQueries.DominantHold(2, 2));
        Assert.False(AiQueries.DominantHold(0, 50));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.OpenSwarm] }
            .On(OpenSWRController.V7.OpenSwarm));
    }

    /// <summary>
    /// Two main groups and more fleets idle past the idle days: with the step and dominance one of them forms a third
    /// group, but not at a target with a known Empire fleet; without the step, or without dominance, none does.
    /// </summary>
    [GameFact]
    public void ThirdGroupFormsOnlyWhileDominant()
    {
        bool ThirdGroup(bool stepOn, bool dominant, bool fleetAtTarget = false)
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
            game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
            foreach (SideState side in game.Sides.Values)
            {
                side.Speed = 12;
            }

            game.BattleResults = _ => null;
            if (dominant)
            {
                foreach (StarSystem system in game.Systems.Where(s => s.Owner != Owner.Empire && !s.Destroyed))
                {
                    Systems.StoreControl(game, system, system.Control with { Owner = Owner.Alliance });
                }
            }

            var ai = new OpenSWRController(Owner.Alliance)
            {
                Features = stepOn
                    ? [OpenSWRController.V7.LineFleet, OpenSWRController.V7.OpenSwarm]
                    : [OpenSWRController.V7.LineFleet],
            };
            uint ship = game.Definitions.CapitalShips.Where(r => r.Alliance != 0 && r.TroopCapacity >= 2)
                .OrderBy(r => r.MaintenanceCost).First().Common.Ref;
            Fleet NewFleet(StarSystem at)
            {
                var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, at, completed: true);
                Objects.Create(game, ship, Owner.Alliance, fleet, completed: true);
                return fleet;
            }

            var stagings = game.Systems.Where(s => s.Owner == Owner.Alliance).OrderBy(s => s.Key).Take(4).ToList();
            List<Fleet> fleets = [.. stagings.Take(3).Select(NewFleet)];
            game.Clock.Flush(game);
            var enemies = game.Systems
                .Where(s => Knowledge.See(game, s, Owner.Alliance) is { Owner: Owner.Empire, Destroyed: false })
                .OrderBy(s => s.Key)
                .ToList();
            // The only free target: an Empire system, or a system where the view shows an Empire fleet.
            StarSystem free = enemies[2];
            if (fleetAtTarget)
            {
                free = stagings[3];
                uint enemyShip = game.Definitions.CapitalShips.Where(r => r.Empire != 0)
                    .OrderBy(r => r.MaintenanceCost).First().Common.Ref;
                var enemyFleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, free, completed: true);
                Objects.Create(game, enemyShip, Owner.Empire, enemyFleet, completed: true);
            }

            game.Clock.Flush(game);
            // The first decision starts the fleets' idle days.
            ai.Swarm.SwarmAttack(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims(), enemies, [],
                _ => null);
            int start = game.Day;
            while (game.Day <= start + SwarmStep.IdleDays)
            {
                game.Clock.Step(game);
            }

            var known = new OpenSWRController.Known(game, Owner.Alliance);
            ai.Swarm.AddSwarmGroup(enemies[0], stagings[0], fleets[0]);
            ai.Swarm.AddSwarmGroup(enemies[1], stagings[1], fleets[1]);
            ai.SystemValues.RefreshValues(game);
            ai.DayDue();
            Assert.Equal(fleetAtTarget, known.Fleets(free, Owner.Empire).Count > 0);
            Assert.Equal(dominant, ai.Queries.Dominant(game));
            ai.Swarm.SwarmAttack(game, known, new Claims(), enemies, [enemies[0], enemies[1], free], _ => null);
            List<AttackGroup> extra = [.. ai.Board.Groups.Skip(2)];
            output.WriteLine(
                $"step {stepOn}, own {ai.Queries.Own(game).Count}, Empire seen {enemies.Count}, extra groups {extra.Count}");
            Assert.All(extra, g => Assert.Same(free, g.Target));
            return extra.Count > 0;
        }

        Assert.True(ThirdGroup(stepOn: true, dominant: true));
        Assert.False(ThirdGroup(stepOn: true, dominant: true, fleetAtTarget: true));
        Assert.False(ThirdGroup(stepOn: false, dominant: true));
        Assert.False(ThirdGroup(stepOn: true, dominant: false));
    }
}
