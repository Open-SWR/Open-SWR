using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Production, facilities, economy, garrisons, carriers and the per-day budget.</summary>
public class OpenSWRAiProductionTests(ITestOutputHelper output) : OpenSWRAiTests(output)
{
    /// <summary>
    /// A construction yard whose destination system has no energy left moves its destination first (the target command)
    /// and orders the Mine / Refinery at the next decision, so the order is never validated against the old destination
    /// (no refusal for the old destination).
    /// </summary>
    [GameFact]
    public void ConstructionRetargetsThenBuilds()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        // The day's own decision has run.
        game.Clock.Step(game);
        ManufacturingManager yard = game.Systems.Where(x => x.Owner == Owner.Empire)
            .SelectMany(x => ScreenViews.Managers(x, Owner.Empire))
            .First(m => m.Kind == ManufacturingKind.Construction && m.Orders.Count == 0
                && Economy.Members(m).Count > 0);
        var full = (StarSystem)yard.TargetKey;
        int facilities = full.Contents.Count(x => Family.IsFacility(x.Type) && x.Existing);
        // No room at the current destination.
        (full.Energy, full.UsedEnergy) = (facilities, facilities);
        Assert.Contains(game.Systems, x => x.Owner == Owner.Empire && x != full && x.Energy > x.UsedEnergy);
        void Decide()
        {
            SideState side = game.Sides[Owner.Empire];
            // Free 0: below the cheapest unit, so a Mine or Refinery is wanted.
            side.MaintenanceAllocated = side.MaintenanceCapacity;
            // A fresh budget.
            ai.DayDue();
            ai.Productions.Production(game, new OpenSWRController.Known(game, Owner.Empire), new Claims(), 0,
                ai.Queries.Sectors(game));
        }
        int from = ai.Recorded().IssueTrace!.Count;
        Decide();
        Assert.Contains(ai.Recorded().IssueTrace!.Skip(from), t => t.Command.Type == CommandType.SetProductionTarget
            && t.Command.Targets[0].Target == yard && t.Result.Success);
        // The destination command runs.
        game.Clock.Step(game);
        Assert.NotEqual(full, yard.TargetKey);
        Decide();
        var trace = ai.Recorded().IssueTrace!.Skip(from)
            .Where(t => t.Command.Type == CommandType.ProduceFacility && t.Command.Targets[0].Target == yard).ToList();
        Assert.Contains(trace, t => t.Result.Success && Family.Of(t.Command.Fields[0]) is Families.Mine
            or Families.Refinery);
        Assert.DoesNotContain(trace, t => !t.Result.Success);
    }

    /// <summary>
    /// The training facility only when its maintenance fits: the seed 532947196 Alliance (none) with free maintenance
    /// below it orders a Mine or Refinery (or moves a yard for one) instead of nothing.
    /// </summary>
    [GameFact]
    public void TrainingFacilityWaitsForMaintenance()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame();
        SideState side = game.Sides[Owner.Alliance];
        SdRecord training = Research.Buildable(game, Owner.Alliance, Families.ConstructionYard)
            .First(r => Family.Of(r.Common.Ref) == Families.TrainingFacility);
        int cost = game.MaintenanceCost(training.Common.Ref);
        output.WriteLine($"training facility {Family.Of(training.Common.Ref)}:{SdRef.IndexOf(training.Common.Ref)} maintenance {cost}");
        Assert.True(cost > 0, "the training facility costs no maintenance: the condition cannot bind");
        // The choice itself: not below its maintenance, not while manufacturing waits for refined material.
        Assert.Null(ai.Productions.TrainingFacility(game, cost - 1));
        Assert.Equal(training.Common.Ref, ai.Productions.TrainingFacility(game, cost)?.Common.Ref);
        Facility waiting = game.Facilities.First(f => f.Owner == Owner.Alliance);
        side.ManufacturingWaitList.Add(new(waiting, 0));
        Assert.Null(ai.Productions.TrainingFacility(game, cost));
        side.ManufacturingWaitList.Clear();
        // Free below the facility's maintenance, and below the cheapest unit (so that a Mine or Refinery is wanted at
        // all).
        int cheapest = Research.Buildable(game, Owner.Alliance, Families.Shipyard)
            .Where(r => Family.IsCapitalShip(r.Common.Ref))
            .Concat(Research.Buildable(game, Owner.Alliance, Families.TrainingFacility)
                .Where(r => Family.IsTroop(r.Common.Ref)))
            .Select(r => game.MaintenanceCost(r.Common.Ref)).Where(c => c > 0).Min();
        side.MaintenanceAllocated = side.MaintenanceCapacity - (Math.Min(cost, cheapest) - 1);
        ai.DayDue();
        ai.Productions.Production(game, new OpenSWRController.Known(game, Owner.Alliance), new Claims(), 0,
            ai.Queries.Sectors(game));
        var issued = ai.Recorded().IssueTrace!.Where(t => t.Result.Success).Select(t => t.Command).ToList();
        foreach (Command c in issued)
        {
            output.WriteLine(
                $"{(int)c.Type} [{string.Join(",", c.Fields.Select(f => f.ToString()))}] -> {c.ArgRef?.Ref}");
        }

        Assert.DoesNotContain(issued, c => c.Type == CommandType.ProduceFacility
            && Family.Of(c.Fields[0]) == Families.TrainingFacility);
        Assert.Contains(issued, c => c.Type == CommandType.ProduceFacility && Family.Of(c.Fields[0]) is Families.Mine
            or Families.Refinery);
    }

    /// <summary>
    /// Version 6 production plan: the phase is expansion before day 150 and the weighted shortfalls lie within 0-1.5;
    /// production facilities first: the chosen kind has no idle manager and every kind before it in the order
    /// (shipyard, training facility, construction yard) has one; over 400 days the side adds shipyards (the unused
    /// maintenance after day 200 is logged).
    /// </summary>
    [GameFact]
    public void ProductionPlanAndFacilitiesFirst()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        game.Clock.Step(game);
        OpenSWRController.ProductionPlan plan = ai.Productions.CurrentPlan;
        Assert.Equal("expansion", plan.Phase);
        int yardsAtStart = game.Facilities.Count(f => f.Owner == Owner.Empire && f.Usable
            && Family.Of(f.Type) == Families.Shipyard);
        var unused = new List<double>();
        while (game.Day < 400 && !game.GameOver)
        {
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            plan = ai.Productions.CurrentPlan;
            Assert.All([plan.Troops, plan.CapitalShips, plan.Fighters, plan.SpecialForces, plan.Defence],
                x => Assert.InRange(x, 0, 1.5));
            if (game.Day < 150)
            {
                Assert.Equal("expansion", plan.Phase);
            }

            SideState side = game.Sides[Owner.Empire];
            if (game.Day > 200 && side.MaintenanceCapacity > 0)
            {
                unused.Add(1 - (double)side.MaintenanceAllocated / side.MaintenanceCapacity);
            }
            // The facility order.
            var managers = game.Systems.Where(s => s.Owner == Owner.Empire)
                .SelectMany(s => ScreenViews.Managers(s, Owner.Empire))
                .Where(m => Economy.Members(m).Any(f => !f.Suspended)).ToList();
            bool Idle(ManufacturingKind kind) => managers.Any(m => m.Kind == kind && m.Orders.Count == 0);
            if (ai.Doctrine.ProductionFacility(game, 100000) is { } facility)
            {
                ManufacturingKind kind = Family.Of(facility.Common.Ref) switch
                {
                    Families.Shipyard => ManufacturingKind.Ship,
                    Families.TrainingFacility => ManufacturingKind.Training,
                    _ => ManufacturingKind.Construction
                };
                Assert.False(Idle(kind));
                foreach (ManufacturingKind before
                    in new[] { ManufacturingKind.Ship, ManufacturingKind.Training,
                    ManufacturingKind.Construction }.TakeWhile(x => x != kind))
                {
                    Assert.True(Idle(before));
                }
            }
        }
        int yards = game.Facilities.Count(f => f.Owner == Owner.Empire && f.Usable
            && Family.Of(f.Type) == Families.Shipyard);
        output.WriteLine($"shipyards {yardsAtStart} → {yards}; unused maintenance after day 200 {unused.Average():P0}; phase {ai.Productions.CurrentPlan.Phase}");
        Assert.True(yards > yardsAtStart);
    }

    /// <summary>
    /// Version 6 defence by value: every defence target is a high-value own system (the top third by value) with
    /// threat, its target is at least 2 (this Empire keeps dear troops, so LeanCost leaves it no threat targets: see
    /// LeanCostThreatGarrisons); the covered ones are targets and fit the troops left after the at-risk garrisons; the
    /// defence sites are at most 3 own systems, each wanting a shield or a battery it lacks; a lost entry keeps its
    /// value through save gives load gives save byte-equal.
    /// </summary>
    [GameFact]
    public void DefenceByValue()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        int targets = 0;
        int covered = 0;
        int sites = 0;
        while (game.Day < 300 && !game.GameOver)
        {
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            var k = new OpenSWRController.Known(game, Owner.Empire);
            var own = game.Systems.Where(s => s.Owner == Owner.Empire).ToList();
            int high = own.Count(ai.SystemValues.HighValue);
            Assert.InRange(high, own.Count / 3, (own.Count + 2) / 3);
            (Dictionary<StarSystem, int> t, Dictionary<StarSystem, int>? c) = ai.Defences.GarrisonTargets(game, k);
            foreach ((StarSystem s, int n) in t)
            {
                Assert.True(ai.SystemValues.HighValue(s) && s.Owner == Owner.Empire,
                    $"day {game.Day}: target {Family.Of(s.Ref)}:{SdRef.IndexOf(s.Ref)} not high-value own");
                Assert.True(n >= 2);
            }
            Assert.All(c, e => Assert.Equal(t[e.Key], e.Value));
            Assert.True(c.Values.Sum() <= ai.Queries.OwnTroops(game));
            foreach ((StarSystem? site, SdRecord? product) in ai.Defences.DefenceSites(game, k))
            {
                Assert.Equal(Owner.Empire, site!.Owner);
                uint family = Family.Of(product!.Common.Ref);
                Assert.True(family is Families.Gun or Families.PlanetaryShield);
                Assert.DoesNotContain(site.Contents, x => x.Owner == Owner.Empire && x.Existing
                    && Family.Of(x.Type) == family);
                sites++;
            }
            Assert.True(ai.Defences.DefenceSites(game, k).Count <= 3);
            targets += t.Count;
            covered += c.Count;
        }
        output.WriteLine($"defence targets {targets}, covered {covered}, defence sites {sites}");
        Assert.True(sites > 0);
        // A lost enemy system in reach keeps its value at the loss through a save.
        var mine = game.Systems.Where(s => s.Owner == Owner.Empire).ToList();
        var inReach = game.Systems.Where(s => Knowledge.See(game, s,
            Owner.Empire) is { Owner: Owner.Alliance, Destroyed: false }
            && mine.Any(b => Orders.TravelDays(game, b, s, 100) <= OpenSWRController.ReachDays)
                && ai.Board.Groups.All(g => g.Target != s)).OrderBy(s => s.Key).ToList();
        Assert.NotEmpty(inReach);
        ai.Attacks.MarkLost(inReach[^1], game.Day, 50);
        byte[] first = Save(game);
        Assert.Contains($"[{inReach[^1].Ref},{game.Day},50]", System.Text.Encoding.UTF8.GetString(first));
        Assert.Equal(Text(first), Text(Save(Load(first))));
    }

    /// <summary>
    /// LeanCost: a side whose cheapest buildable troop costs more than LeanTroopMaintenance keeps no threat garrisons
    /// (only the watched held systems stay targets). In the install both sides start with dear troops; by day 300 the
    /// Alliance has researched a cheap one and the Empire has not.
    /// </summary>
    [GameFact]
    public void LeanCostThreatGarrisons()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        var alliance = new OpenSWRController(Owner.Alliance);
        Assert.True(ai.Defences.CheapestTroopMaintenance(game) > DefenceStep.LeanTroopMaintenance);
        Assert.True(alliance.Defences.CheapestTroopMaintenance(game) > DefenceStep.LeanTroopMaintenance);
        int threatened = 0;
        while (game.Day < 300 && !game.GameOver)
        {
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            var k = new OpenSWRController.Known(game, Owner.Empire);
            (Dictionary<StarSystem, int> targets, Dictionary<StarSystem, int> _) = ai.Defences.GarrisonTargets(game, k);
            var held = ai.Defences.Incomings.Values.Where(x => x.Hold && x.System.Populated).Select(x => x.System)
                .ToHashSet();
            Assert.True(ai.Defences.CheapestTroopMaintenance(game) > DefenceStep.LeanTroopMaintenance);
            Assert.All(targets.Keys, s => Assert.Contains(s, held));
            // The defence sites are own systems with threat: a populated high-value one not held would be a threat
            // target with cheap troops.
            threatened += ai.Defences.DefenceSites(game, k).Select(x => x.Site!).Distinct()
                .Count(s => s.Populated && ai.SystemValues.HighValue(s) && !ai.Defences.Incomings.ContainsKey(s));
        }
        output.WriteLine($"day {game.Day}: high-value systems with threat left without a target {threatened}; cheapest troop maintenance Empire {ai.Defences.CheapestTroopMaintenance(game)}, Alliance {alliance.Defences.CheapestTroopMaintenance(game)}");
        Assert.True(threatened > 0);
        Assert.True(alliance.Defences.CheapestTroopMaintenance(game) <= DefenceStep.LeanTroopMaintenance);
    }

    /// <summary>
    /// Version 7 late economy: while economy-only (set below 10 % free maintenance, cleared above 25 %) the
    /// construction yards order only Mines and Refineries; every Mine / Refinery order goes to a site with a free slot
    /// for it; the flag survives save gives load gives save byte-equal. Logs the destination retargets per construction
    /// build (the suspected churn).
    /// </summary>
    [GameFact]
    public void LateEconomy()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        var retargets = new Dictionary<GameObject, List<uint>>();
        int builds = 0;
        int economy = 0;
        int economyOnlyDays = 0;
        int yardDays = 0;
        int idleDays = 0;
        while (game.Day < 800 && !game.GameOver)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            if (ai.Productions.EconomyOnly)
            {
                economyOnlyDays++;
            }

            foreach (ManufacturingManager m in game.Systems.Where(x => x.Owner == Owner.Empire)
                .SelectMany(x => ScreenViews.Managers(x, Owner.Empire))
                .Where(m => m.Kind == ManufacturingKind.Construction && Economy.Members(m).Any(f => !f.Suspended)))
            {
                (yardDays, idleDays) = (yardDays + 1, idleDays + (m.Orders.Count == 0 ? 1 : 0));
            }

            SideState side = game.Sides[Owner.Empire];
            foreach ((Command Command, OrderResult Result) t in ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success
                && t.Command.Targets[0].Target is ManufacturingManager { Kind: ManufacturingKind.Construction }))
            {
                var m = (ManufacturingManager)t.Command.Targets[0].Target;
                if (t.Command.Type == CommandType.SetProductionTarget)
                {
                    if (!retargets.TryGetValue(m, out List<uint>? l))
                    {
                        retargets[m] = l = [];
                    }

                    l.Add(t.Command.ArgRef!.Ref);
                }
                if (t.Command.Type != CommandType.ProduceFacility)
                {
                    continue;
                }

                builds++;
                uint family = Family.Of(t.Command.Fields[0]);
                if (ai.Productions.EconomyOnly)
                {
                    Assert.True(family is Families.Mine or Families.Refinery,
                        $"day {game.Day}: {t.Command.Fields[0]} while economy-only");
                }

                if (family is not (Families.Mine or Families.Refinery))
                {
                    continue;
                }

                economy++;
                var site = (StarSystem)m.TargetKey!;
                Assert.True(site.Energy > site.UsedEnergy - 1
                    && (family == Families.Refinery || site.RawMaterials > site.UsedRaw - 1),
                    $"day {game.Day}: no room at {Family.Of(site.Ref)}:{SdRef.IndexOf(site.Ref)}");
            }
        }
        int flips = retargets.Values.Sum(l => l.Zip(l.Skip(2)).Count(x => x.First == x.Second));
        output.WriteLine($"day {game.Day}: construction builds {builds} (mines / refineries {economy}), retargets {retargets.Values.Sum(l => l.Count)}, A-B-A {flips}, economy-only decisions {economyOnlyDays}");
        Assert.True(economyOnlyDays > 0);
        Assert.True(economy > 0);
        output.WriteLine($"economy-only at the end {ai.Productions.EconomyOnly}; construction managers idle at {idleDays} of {yardDays} manager-decisions");
        byte[] first = Save(game);
        Assert.Equal(ai.Productions.EconomyOnly,
            System.Text.Encoding.UTF8.GetString(first).Contains("\"economyOnly\":true"));
        Assert.Equal(Text(first), Text(Save(Load(first))));
    }

    /// <summary>
    /// Version 7 fighters and carriers: fighters go into an own fleet (a carrier at the yard, or one elsewhere for
    /// fighters that can jump) or into a threatened own system (its wing); own fleets with fighter room gather at own
    /// shipyard systems (sampled every 50 days, the travelling ones aside); fighters are ordered. Logs the fighter
    /// orders per 100 days and the free maintenance (fighters need maintenance: a full economy blocks them).
    /// </summary>
    [GameFact]
    public void FightersAndCarriers()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        int[] periods = new int[6];
        int withRoom = 0;
        int atYards = 0;
        var free = new List<string>();
        while (game.Day < 600 && !game.GameOver)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided != decided && game.Day % 50 == 0 && game.Day > 100)
            {
                var yards = game.Systems.Where(x => x.Owner == Owner.Empire
                    && x.Contents.Any(f => f.Owner == Owner.Empire && f.Usable
                    && Family.Of(f.Type) == Families.Shipyard)).ToHashSet();
                var fleets = game.Systems.SelectMany(x => x.Contents.OfType<Fleet>())
                    .Where(f => f.Owner == Owner.Empire && f.Existing && !f.Enroute).ToList();
                int Room(Fleet f) => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)
                    .Sum(x => (int)game.Definitions.CapitalShips.First(r => r.Common.Ref == x.Type)
                        .FighterCapacity - x.Contents.Count(y => Family.Of(y.Type) is >= Families.Fighter
                        and < Families.Headquarters));
                withRoom += fleets.Count(f => Room(f) > 0);
                atYards += fleets.Count(f => Room(f) > 0 && yards.Contains((StarSystem)f.Container!));
                SideState side = game.Sides[Owner.Empire];
                free.Add($"{game.Day}:{side.MaintenanceCapacity - side.MaintenanceAllocated}/{side.MaintenanceCapacity}");
            }
            foreach ((Command Command, OrderResult Result) t in ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && t.Command.Type == CommandType.ProduceShip
                && Family.Of(t.Command.Fields[0]) is >= Families.Fighter and < Families.Headquarters))
            {
                var m = (ManufacturingManager)t.Command.Targets[0].Target;
                periods[(game.Day - 1) / 100] += (int)t.Command.Fields[1];
                Assert.True(m.TargetKey is Fleet { Owner: Owner.Empire } or StarSystem { Owner: Owner.Empire },
                    $"day {game.Day}: fighters not into an own fleet or system");
            }
        }
        output.WriteLine(
            $"fighters ordered per 100 days {string.Join(",", periods)}; fleets with room at yards {atYards} of {withRoom}; free maintenance {string.Join(" ", free)}");
        Assert.True(periods.Sum() > 0);
        Assert.True(2 * atYards >= withRoom);
    }

    /// <summary>
    /// The usable hangar (an Alliance-only experimental step). An own fleet elsewhere holds the side's only free
    /// fighter room, on a capital ship still under construction; the game places fighters only on Usable ships, so a
    /// fighter order aimed at that fleet is refused. Without the step the shipyards aim their fighters at the fleet
    /// and, once aimed, place no order; with it they leave the fleet alone and order a capital ship.
    /// </summary>
    [GameFact]
    public void UsableHangarSkipsCarriersNotYetUsable()
    {
        static bool Fighter(uint type) => Family.Of(type) is >= Families.Fighter and < Families.Headquarters;
        void Check(bool stepOn)
        {
            GameState game = Sim.NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, DefaultSeed,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            var ai = new OpenSWRController(Owner.Alliance)
            {
                Recorder = new TestRecorder { IssueTrace = [], IdleReasons = [] },
                Features = stepOn ? [OpenSWRController.V7.UsableHangar] : [],
            };
            game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
            game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
            game.BattleResults = _ => null;
            game.Clock.Step(game);
            // Maintenance is not what decides here: every order below fits.
            game.Sides[Owner.Alliance].MaintenanceCapacity += 100_000;
            uint fighter = Research.Buildable(game, Owner.Alliance, Families.Shipyard)
                .First(r => Fighter(r.Common.Ref)).Common.Ref;
            // The hangars of the starting fleets are full, so no other fleet has fighter room.
            foreach (GameObject ship in ai.Queries.Fleets(game).SelectMany(f => f.Contents)
                .Where(x => Family.IsCapitalShip(x.Type)).ToList())
            {
                int room = (int)Definitions.CapitalShips.First(r => r.Common.Ref == ship.Type).FighterCapacity
                    - ship.Contents.Count(y => Fighter(y.Type));
                for (int i = 0; i < room; i++)
                {
                    Objects.Create(game, fighter, Owner.Alliance, ship, completed: true);
                }
            }

            Assert.All(ai.Queries.Fleets(game), f => Assert.Equal(0, AiQueries.FighterRoom(game, f)));
            ManufacturingManager yard = ai.Queries.Own(game)
                .SelectMany(s => ScreenViews.Managers(s, Owner.Alliance))
                .First(m => m.Kind == ManufacturingKind.Ship && m.Orders.Count == 0
                    && Economy.Members(m).Any(f => !f.Suspended));
            StarSystem elsewhere = ai.Queries.Own(game).First(s => s != yard.System);
            uint carrierType = Definitions.CapitalShips
                .First(r => r.Alliance != 0 && r.FighterCapacity > 0).Common.Ref;
            var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, elsewhere, completed: true);
            GameObject carrier = Objects.Create(game, carrierType, Owner.Alliance, fleet, completed: false);
            Assert.True(carrier.Existing && !carrier.Usable);
            Assert.True(fleet.Existing && fleet.Completed && !fleet.Enroute);
            Assert.True(AiQueries.FighterRoom(game, fleet) > 0);
            Assert.Equal(0, AiQueries.FighterRoom(game, fleet, usableOnly: true));

            var known = new OpenSWRController.Known(game, Owner.Alliance);
            bool AimedAtFleet((Command Command, OrderResult Result) t) =>
                t.Result.Success && t.Command.Type == CommandType.SetProductionTarget && t.Command.ArgRef == fleet;
            bool YardOrdered((Command Command, OrderResult Result) t) =>
                t.Result.Success && t.Command.Type == CommandType.ProduceShip && t.Command.Targets[0].Target == yard;
            ai.Productions.Production(game, known, new Claims(), 0, ai.Queries.Sectors(game));
            OpenSWRController.ProductionPlan plan = ai.Productions.CurrentPlan;
            Assert.True(plan.Fighters > 0 && plan.Fighters >= plan.CapitalShips);
            List<(Command Command, OrderResult Result)> first = [.. ai.Recorded().IssueTrace!];
            if (stepOn)
            {
                Assert.DoesNotContain(first, AimedAtFleet);
                Assert.Contains(first, t => YardOrdered(t) && Family.IsCapitalShip(t.Command.Fields[0]));
                Assert.Equal("ordered", ai.Recorded().IdleReasons![yard]);
                return;
            }

            Assert.Contains(first, t => AimedAtFleet(t) && t.Command.Targets[0].Target == yard);
            Assert.DoesNotContain(first, YardOrdered);
            Assert.Equal("remote carrier: retarget", ai.Recorded().IdleReasons![yard]);
            // The destination command has run: the game refuses the fighters, and the yard's turn ends there.
            yard.TargetKey = fleet;
            Assert.Equal(Refusal.WrongDestinationKind, Orders.Validate(game,
                new Command(CommandType.ProduceShip, Owner.Alliance)
                {
                    Targets = [(yard, GroupMode.Object)],
                    Fields = [fighter, 1],
                }));
            ai.DayDue();
            ai.Productions.Production(game, known, new Claims(), 0, ai.Queries.Sectors(game));
            Assert.DoesNotContain(ai.Recorded().IssueTrace!.Skip(first.Count), YardOrdered);
            Assert.Equal("remote carrier: refused: estimate", ai.Recorded().IdleReasons![yard]);
        }

        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.UsableHangar] }
            .On(OpenSWRController.V7.UsableHangar));
        Check(stepOn: false);
        Check(stepOn: true);
    }

    /// <summary>
    /// The risk reserve (an Alliance-only experimental step). An own system with a Mine and a Refinery is in uprising
    /// (at risk), and the free maintenance is exactly the cheapest capital ship's. Without the step a shipyard orders
    /// it; with the step the shipyards keep back that system's share of the maintenance capacity and order no capital
    /// ship, while a training facility still orders troops from the full free maintenance.
    /// </summary>
    [GameFact]
    public void RiskReserveHoldsBackShipOrders()
    {
        static bool Fighter(uint type) => Family.Of(type) is >= Families.Fighter and < Families.Headquarters;
        void Check(bool stepOn)
        {
            GameState game = Sim.NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, DefaultSeed,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            var ai = new OpenSWRController(Owner.Alliance)
            {
                Recorder = new TestRecorder { IssueTrace = [], IdleReasons = [] },
                Features = stepOn ? [OpenSWRController.V7.RiskReserve] : [],
            };
            game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
            game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
            game.BattleResults = _ => null;
            game.Clock.Step(game);
            // The hangars of the starting fleets are full, so the yards have no carrier to fill.
            uint fighter = Research.Buildable(game, Owner.Alliance, Families.Shipyard)
                .First(r => Fighter(r.Common.Ref)).Common.Ref;
            foreach (GameObject ship in ai.Queries.Fleets(game).SelectMany(f => f.Contents)
                .Where(x => Family.IsCapitalShip(x.Type)).ToList())
            {
                int room = (int)Definitions.CapitalShips.First(r => r.Common.Ref == ship.Type).FighterCapacity
                    - ship.Contents.Count(y => Fighter(y.Type));
                for (int i = 0; i < room; i++)
                {
                    Objects.Create(game, fighter, Owner.Alliance, ship, completed: true);
                }
            }

            bool Producing(GameObject f, uint family) =>
                f is Facility { Usable: true, Suspended: false } && f.Owner == Owner.Alliance
                && Family.Of(f.Type) == family;
            StarSystem risk = ai.Queries.Own(game)
                .Where(s => s.Populated
                    && s.Contents.Any(f => Producing(f, Families.Mine))
                    && s.Contents.Any(f => Producing(f, Families.Refinery)))
                .OrderBy(s => s.Key)
                .First();
            risk.Uprising = true;
            Assert.True(ai.Queries.AtRisk(risk));
            Assert.Contains(ai.Queries.Own(game), s => s != risk
                && s.Contents.Any(f => Producing(f, Families.Mine))
                && s.Contents.Any(f => Producing(f, Families.Refinery)));

            int cheapestShip = Research.Buildable(game, Owner.Alliance, Families.Shipyard)
                .Where(r => Family.IsCapitalShip(r.Common.Ref) && !DeathStar.IsDeathStar(r.Common.Ref))
                .Min(r => game.MaintenanceCost(r.Common.Ref));
            // The reserve of the system at risk alone: the capacity less the capacity without its Mines and Refineries.
            int Capacity(uint family, bool withRisk) => game.Facilities
                .Where(f => Producing(f, family) && (withRisk || f.System != risk))
                .Sum(f => f.Capacity);
            int expected = Math.Min(Capacity(Families.Mine, true), Capacity(Families.Refinery, true))
                - Math.Min(Capacity(Families.Mine, false), Capacity(Families.Refinery, false));
            var view = new OpenSWRController.Known(game, Owner.Alliance);
            Assert.Equal(expected, ai.Productions.RiskReserve(game, view, [risk]));
            Assert.Equal(0, ai.Productions.RiskReserve(game, view, []));
            Assert.True(expected >= cheapestShip, $"reserve {expected} below the cheapest capital ship {cheapestShip}");
            SideState side = game.Sides[Owner.Alliance];
            side.MaintenanceAllocated = side.MaintenanceCapacity - cheapestShip;
            output.WriteLine($"step {stepOn}: capacity {side.MaintenanceCapacity}, free {cheapestShip}");

            List<ManufacturingManager> managers = [.. ai.Queries.Own(game)
                .SelectMany(s => ScreenViews.Managers(s, Owner.Alliance))
                .Where(m => m.Orders.Count == 0 && Economy.Members(m).Any(f => !f.Suspended))];
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            // The shipyards alone: every other manager is taken.
            var shipsOnly = new Claims();
            foreach (ManufacturingManager other in managers.Where(m => m.Kind != ManufacturingKind.Ship))
            {
                shipsOnly.Claim(other);
            }

            ai.Productions.Production(game, known, shipsOnly, 0, ai.Queries.Sectors(game));
            List<(Command Command, OrderResult Result)> first = [.. ai.Recorded().IssueTrace!];
            bool shipOrdered = first.Any(t => t.Result.Success && t.Command.Type == CommandType.ProduceShip
                && Family.IsCapitalShip(t.Command.Fields[0]));
            Assert.Equal(!stepOn, shipOrdered);
            Assert.Equal(stepOn, ai.Recorded().RiskReserveSum > 0);
            if (stepOn)
            {
                Assert.DoesNotContain(first, t => t.Result.Success && t.Command.Type == CommandType.ProduceShip
                    && Fighter(t.Command.Fields[0]));
            }

            // The training facilities alone, aimed at the system at risk: troops from the full free maintenance.
            var trainingOnly = new Claims();
            foreach (ManufacturingManager other in managers.Where(m => m.Kind != ManufacturingKind.Training))
            {
                trainingOnly.Claim(other);
            }

            // The side starts with no training facility: one at the system at risk.
            uint trainingType = Research.Buildable(game, Owner.Alliance, Families.ConstructionYard)
                .First(r => Family.Of(r.Common.Ref) == Families.TrainingFacility).Common.Ref;
            Objects.Create(game, trainingType, Owner.Alliance, risk, completed: true);
            ManufacturingManager training = ScreenViews.Managers(risk, Owner.Alliance)
                .First(m => m.Kind == ManufacturingKind.Training);
            Assert.Contains(Economy.Members(training), f => !f.Suspended);
            training.TargetKey = risk;
            ai.DayDue();
            ai.Productions.Production(game, known, trainingOnly, 1, ai.Queries.Sectors(game));
            Assert.Contains(ai.Recorded().IssueTrace!.Skip(first.Count), t => t.Result.Success
                && t.Command.Type == CommandType.ProduceTroop && t.Command.Targets[0].Target == training);
        }

        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.RiskReserve] }
            .On(OpenSWRController.V7.RiskReserve));
        Check(stepOn: false);
        Check(stepOn: true);
    }

    /// <summary>At most <c>OrderDesk.Budget</c> counted commands per day.</summary>
    [GameFact]
    public void DailyBudget()
    {
        GameState game = NewGame(401859171, Owner.Alliance);
        var ai = (OpenSWRController)game.Controllers[Owner.Alliance];
        // One decision per day, on the tick the day begins: count the issued commands between those ticks.
        int count = 0;
        int decided = 0;
        int total = 0;
        while (game.Day < 30)
        {
            game.Clock.Step(game);
            int now = ai.Recorded().IssueTrace!.Count(t => t.Result.Success);
            if (ai.Decided != decided)
            {
                (decided, count) = (ai.Decided, 0);
            }

            count += now - total;
            total = now;
            Assert.InRange(count, 0, OrderDesk.Budget);
        }
        Assert.True(total > 0);
    }
}
