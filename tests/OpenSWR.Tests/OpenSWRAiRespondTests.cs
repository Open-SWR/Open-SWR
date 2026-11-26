using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Measurement of enemy troop fleets heading for own systems. The Respond rules were reverted.</summary>
public class OpenSWRAiRespondTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static int Capacity(GameState game, Fleet f) =>
        f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
            .Sum(x => (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == x.Type)?.TroopCapacity
            ?? 0));

    /// <summary>
    /// An Enroute enemy fleet with troop room, shown at an own system, makes a threat to that system (the measurement's
    /// sighting).
    /// </summary>
    [GameFact]
    public void EnrouteFleetWithTroopsIsAThreat()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Empire);
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        StarSystem target = game.Systems.Where(s => s.Owner == Owner.Empire && s.Populated).OrderBy(s => s.Key).First();
        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Alliance && f.Usable && !f.Enroute
            && Capacity(game, f) > 0 && Orders.Speed(game, f) > 0)
            .OrderByDescending(f => Orders.TravelDays(game, (StarSystem)f.Container!, target, Orders.Speed(game, f)))
                .First();
        Fleets.Move(game, fleet, target);
        game.Clock.Step(game);
        Assert.True(fleet.Enroute);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        // Not seen yet.
        Assert.DoesNotContain(ai.Sightings.Threats(game, k), t => t.System == target);
        // The watch's update (WatchEspionageShowsIncomingFleets runs the real mission).
        Knowledge.Update(game, target, 10, Owner.Empire);
        k = new OpenSWRController.Known(game, Owner.Empire);
        AssaultSightings.AssaultThreat threat = Assert.Single(ai.Sightings.Threats(game, k), t => t.System == target);
        output.WriteLine(
            $"threat: strength {threat.Strength}, troops {threat.Troops}, landing in {threat.LandingDays} days");
        Assert.Contains(fleet, threat.Fleets);
        Assert.True(threat.Troops > 0 && threat.LandingDays >= 1);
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
                    orders.Add(
                        $"{(int)c.Type} {string.Join(",", c.Targets.Select(x => x.Target.Ref))} {c.ArgRef?.Ref} {string.Join(",", c.Fields)} {r.Success}");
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
}
