using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's rim fan-out: an Alliance-only experimental step.</summary>
public class OpenSWRAiRimFanOutTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>A new game after its first tick, and a controller for <paramref name="side"/> with or without the step.</summary>
    static (GameState Game, OpenSWRController Ai) Setup(Owner side, bool stepOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = stepOn ? [OpenSWRController.V7.RimFanOut] : [],
        };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    /// <summary>
    /// With the step the Alliance runs more drop trips, sends a loaded fleet past a target another fleet already has,
    /// and puts targets with a free raw-material slot first; the Empire is unchanged.
    /// </summary>
    [GameFact]
    public void DropsSpreadToRawMaterialTargets()
    {
        Assert.Equal(RimDropStep.RimDropMax, Setup(Owner.Alliance, false).Ai.RimDrop.DropMax);
        Assert.Equal(RimDropStep.FanOutDropMax, Setup(Owner.Alliance, true).Ai.RimDrop.DropMax);
        Assert.Equal(Setup(Owner.Empire, false).Ai.RimDrop.DropMax, Setup(Owner.Empire, true).Ai.RimDrop.DropMax);

        List<uint> Order(Owner side, bool stepOn)
        {
            (GameState game, OpenSWRController ai) = Setup(side, stepOn);
            var fleets = ai.Queries.Fleets(game).ToList();
            var from = (StarSystem)fleets.OrderBy(f => f.Key).First().Container!;
            // A system with an own fleet in it stands for a target with a trip on the way.
            StarSystem taken = fleets.Select(f => (StarSystem)f.Container!).First(s => s != from);
            List<StarSystem> rim = [.. game.Systems.Where(s => !s.Sector.IsCore && s.Owner == Owner.Neutral)
                .OrderBy(s => Orders.Distance(from, s)).Take(2)];
            // The nearest rim system has no raw-material slot left.
            rim[0].UsedRaw = rim[0].RawMaterials;
            rim[1].RawMaterials = Math.Max(1, rim[1].RawMaterials);
            rim[1].UsedRaw = 0;
            List<uint> order = [.. ai.RimDrop.SendOrder(ai.RimDrop.FreeTargets([taken, .. rim], fleets), from)
                .Select(s => s.Ref)];
            output.WriteLine($"{side} {stepOn}: {string.Join(" ", order)} (taken {taken.Ref}, full {rim[0].Ref})");
            return order;
        }

        Assert.Equal(Order(Owner.Empire, false), Order(Owner.Empire, true));
        List<uint> with = Order(Owner.Alliance, true);
        List<uint> without = Order(Owner.Alliance, false);
        Assert.Equal(3, without.Count);
        Assert.Equal(2, with.Count);
        Assert.Equal(without.Where(with.Contains).Reverse(), with);
    }

    /// <summary>
    /// With the step, a quarter or more of the maintenance free and no production facility wanted, the Alliance
    /// construction yards aimed at an own unpopulated rim system order Mines or Refineries there; without it they
    /// order nothing.
    /// </summary>
    [GameFact]
    public void YardDevelopsOwnUnpopulatedRim()
    {
        List<string> Orders(bool stepOn, out uint site)
        {
            (GameState game, OpenSWRController ai) = Setup(Owner.Alliance, stepOn);
            StarSystem rim = game.Systems
                .Where(s => s.Owner == Owner.Neutral && !s.Sector.IsCore && !s.Populated && s.Energy > 0
                    && s.RawMaterials > 0)
                .OrderBy(s => s.Key)
                .First();
            Systems.StoreControl(game, rim, rim.Control with { Owner = Owner.Alliance });
            // The shield and gun every rim drop gets come first; here they stand already.
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                SdRecord defence = Research.Buildable(game, Owner.Alliance, Families.ConstructionYard)
                    .First(r => Family.Of(r.Common.Ref) == family);
                Objects.Create(game, defence.Common.Ref, Owner.Alliance, rim, completed: true);
            }

            // With a training facility at home a production facility is no longer wanted.
            SdRecord training = Research.Buildable(game, Owner.Alliance, Families.ConstructionYard)
                .First(r => Family.Of(r.Common.Ref) == Families.TrainingFacility);
            Objects.Create(game, training.Common.Ref, Owner.Alliance,
                game.Systems.Where(s => s.Owner == Owner.Alliance && s != rim).OrderBy(s => s.Key).First(),
                completed: true);
            rim.Energy = Math.Max(rim.Energy, rim.UsedEnergy + 1);
            // The other own systems have no free energy slot, so no other defence or facility site takes the yards.
            foreach (StarSystem other in game.Systems.Where(s => s.Owner == Owner.Alliance && s != rim))
            {
                other.UsedEnergy = other.Energy;
            }

            site = rim.Ref;
            SideState state = game.Sides[Owner.Alliance];
            output.WriteLine($"free {state.MaintenanceCapacity - state.MaintenanceAllocated} of {state.MaintenanceCapacity}");
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            // The yards already aim at the rim system, so they order there at once.
            foreach (ManufacturingManager manager in game.Systems.Where(s => s.Owner == Owner.Alliance)
                .SelectMany(s => ScreenViews.Managers(s, Owner.Alliance))
                .Where(m => m.Kind == ManufacturingKind.Construction))
            {
                manager.TargetKey = rim;
            }

            ai.Productions.Production(game, known, new Claims(), 0, ai.Queries.Sectors(game));
            return [.. ai.Recorded().IssueTrace!.Where(x => x.Result.Success)
                .Select(x => x.Command.Type == CommandType.ProduceFacility
                    ? $"{x.Command.Type} {FamilyNames.Name(Family.Of(x.Command.Fields[0]))}"
                    : $"{x.Command.Type} at {x.Command.ArgRef?.Ref}")];
        }

        List<string> with = Orders(true, out uint site);
        List<string> without = Orders(false, out _);
        output.WriteLine("with: " + string.Join("; ", with));
        output.WriteLine("without: " + string.Join("; ", without));
        bool Economy(string order) => order == $"{CommandType.ProduceFacility} {FamilyNames.Name(Families.Mine)}"
            || order == $"{CommandType.ProduceFacility} {FamilyNames.Name(Families.Refinery)}";
        Assert.Contains(with, Economy);
        Assert.DoesNotContain(without, Economy);
    }
}
