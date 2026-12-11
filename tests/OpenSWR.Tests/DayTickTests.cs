using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Scheduler/clock/formula unit tests.
/// </summary>
public class DayTickTests
{
    /// <summary>
    /// A game with no install data: G CycleCapacityPercent = 20 (shipped value), every other parameter 0.
    /// </summary>
    static GameState Bare() => new(new GameSettings(Owner.Alliance, 1, 0, 0, 1), new GameDefinitions
    {
        Sectors = [],
        Systems = [],
        CapitalShips = [],
        Fighters = [],
        Troops = [],
        Facilities = [],
        DefenseFacilities = [],
        MajorCharacters = [],
        MinorCharacters = [],
        SpecialForces = [],
        Missions = [],
        SdFiles = [],
        Tables = [],
        SeedFamilies = [],
        GeneralParams = [new ParamTableEntry(1, 1, 4096, [20, 20, 20, 20, 20, 20, 20, 20])],
        SideParams = [],
    });

    static ActionEvent Log(List<string> log, string name, int priority = 0) => new(priority, _ => log.Add(name));

    /// <summary>The scheduler dispatches priority events first, then due timed events, then the FIFO queue.</summary>
    [Fact]
    public void DispatchOrderPriorityThenDueTimedThenFifo()
    {
        GameState game = Bare();
        Clock clock = game.Clock;
        var log = new List<string>();
        clock.PostFifo(Log(log, "fifo"));
        clock.Schedule(Log(log, "timed+1"), 1);
        clock.Schedule(Log(log, "timed0-a"), 0);
        clock.Post(Log(log, "prio16-a", 16));
        clock.Post(Log(log, "prio2", 2));
        clock.Post(Log(log, "prio16-b", 16));
        clock.Schedule(Log(log, "timed0-b"), 0);
        while (clock.DispatchOne(game))
        { }
        // Timed+1 not due on Day 1.
        Assert.Equal(["prio2", "prio16-a", "prio16-b", "timed0-a", "timed0-b", "fifo"], log);
    }

    /// <summary>Notifications posted by a timed event run before the next timed event.</summary>
    [Fact]
    public void NotificationsRunBeforeTheNextTimedEvent()
    {
        GameState game = Bare();
        Clock clock = game.Clock;
        var log = new List<string>();
        clock.Schedule(new ActionEvent(0, g => { log.Add("A"); g.Clock.Post(Log(log, "A-note", 16)); }), 0);
        clock.Schedule(Log(log, "B"), 0);
        while (clock.DispatchOne(game))
        { }
        Assert.Equal(["A", "A-note", "B"], log);
    }

    /// <summary>The day advances every ticks-per-day plus one ticks, at the faster side's speed.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(12)]
    [InlineData(60)]
    public void DayAdvancesEveryTPlusOneTicks(int ticksPerDay)
    {
        GameState game = Bare();
        // With speed 1 the first tick sets DayDue, the second advances to Day 2.
        game.Clock.Step(game);
        Assert.Equal((2, 1, 1, true), (game.Clock.Tick, game.Day, game.Clock.TicksPerDay, game.Clock.DayDue));
        // Max over both sides.
        game.Sides[Owner.Empire].Speed = ticksPerDay;
        game.Clock.Step(game);
        Assert.Equal((3, 2, ticksPerDay), (game.Clock.Tick, game.Day, game.Clock.TicksPerDay));
        for (int i = 0; i < ticksPerDay; i++)
        { Assert.Equal(2, game.Day); game.Clock.Step(game); }
        Assert.Equal((2, true), (game.Day, game.Clock.DayDue));
        game.Clock.Step(game);
        Assert.Equal(3, game.Day);
        Assert.Equal(3 + ticksPerDay + 1, game.Clock.Tick);
    }

    /// <summary>Each UI speed setting gives its ticks per day.</summary>
    [Theory]
    [InlineData(1, 600)]
    [InlineData(2, 60)]
    [InlineData(3, 12)]
    [InlineData(4, 4)]
    [InlineData(0, 60)]
    public void UiSpeedTicks(int speed, int ticks) => Assert.Equal(ticks, Clock.TicksForSpeed(speed));

    /// <summary>
    /// A timer event fires while its slot serial matches; a restart makes the old event stale and it drops.
    /// </summary>
    [Fact]
    public void TimerFiresWhileSerialMatchesAndStaleEventsDrop()
    {
        GameState game = Bare();
        List<TimerRecord> timers = game.Clock.TimerTrace = [];
        TimerSlot slot = TimerCatalogue.Slot(game, TimerType.Research, Refs.AllianceSide, game.Sides[Owner.Alliance]);
        // Fires day 4, 7, ...
        slot.Start(game, 3, 0);
        game.Clock.RunUntilDay(game, 5);
        // Restart from today (day 5): new event day 7; old event (day 7) is now stale.
        slot.Start(game, 2, 0);
        game.Clock.RunUntilDay(game, 10);
        var fires = timers.Where(t => t.Fire).Select(t => (t.Day, t.Base, t.Reinserted)).ToList();
        Assert.Equal([(4, 3, true), (7, 3, false), (7, 2, true), (9, 2, true)], fires);
        // Zero variance draws nothing.
        Assert.Equal(0, game.Random.Draws);
        slot.SetActive(game, false);
        game.Clock.RunUntilDay(game, 12);
        Assert.Equal((11, false), timers.Where(t => t.Fire).Select(t => (t.Day, t.Reinserted)).Last());
    }

    /// <summary>A timer slot's serial counts only real changes of its state.</summary>
    [Fact]
    public void SlotSerialCountsOnlyChanges()
    {
        GameState game = Bare();
        TimerSlot slot = TimerCatalogue.Slot(game, TimerType.Research, 1, null);
        slot.Start(game, 5, 0);
        // Base, active (FacilityCycle first start serial 2).
        Assert.Equal(2u, slot.Serial);
        slot.SetActive(game, false);
        slot.Start(game, 9, 0);
        // Deactivate, base, activate (trace: restart serial 5).
        Assert.Equal(5u, slot.Serial);
        slot.SetActive(game, false);
        slot.Start(game, 9, 0);
        // Unchanged base (trace: second restart serial 7).
        Assert.Equal(7u, slot.Serial);
    }

    /// <summary>Production cycle length from capacity, allocation and modifier.</summary>
    [Theory]
    [InlineData(50, 0, 100, 5)]
    [InlineData(50, 10, 100, 6)]
    [InlineData(50, 11, 100, 7)]
    [InlineData(50, 50, 100, 10)]
    [InlineData(50, 0, 200, 10)]
    // pct(6, 166) = 9.
    [InlineData(50, 9, 166, 9)]
    // Capacity 0: d = 1, k = allocated.
    [InlineData(0, 3, 100, 8)]
    // pct(4, 20) = 0 gives d = 1.
    [InlineData(4, 3, 100, 8)]
    public void CycleLength(int capacity, int allocated, int modifier, int expected)
    {
        GameState game = Bare();
        var f = new Facility(Refs.Mine, Owner.Alliance, 1, 5)
        {
            Capacity = capacity,
            Allocated = allocated,
            Modifier = modifier
        };
        Economy.RecomputeCycle(game, f);
        Assert.Equal(expected, f.CycleLength);
        Assert.Equal(0, game.Random.Draws);
    }

    /// <summary>A facility going from idle to waiting rolls its startup cycle once.</summary>
    [Fact]
    public void StartupCycleRollsOnce()
    {
        GameState game = Bare();
        List<(string Site, int N, int Result)> trace = game.Random.Trace = [];
        var f = new Facility(Refs.Mine, Owner.Alliance, 1, 5) { Capacity = 50, Allocated = 10 };
        // IDLE gives WAITING sets OnStartupCycle: p = roll(6) + 3.
        Economy.SetState(game, f, FacilityState.Waiting);
        Assert.True(f.OnStartupCycle);
        Assert.Equal(new[] { (DrawSite.Cycle, 7, trace[0].Result) }, trace);
        Assert.Equal(trace[0].Result + 3, f.CycleLength);
    }

    /// <summary>Commands run only when every event queue is empty.</summary>
    [Fact]
    public void CommandsRunOnlyWhenAllQueuesAreEmpty()
    {
        GameState game = Bare();
        Clock clock = game.Clock;
        var log = new List<string>();
        // Speed messages with ticks 0 (no effect); the result callback runs right after the command.
        clock.Submit(new Command(CommandType.GameSpeed, Owner.Alliance), _ =>
            { log.Add("cmd1"); clock.Post(Log(log, "cmd1-note", 16)); clock.PostFifo(Log(log, "cmd1-msg")); });
        clock.Submit(new Command(CommandType.GameSpeed, Owner.Alliance), _ => log.Add("cmd2"));
        clock.PostFifo(Log(log, "fifo"));
        clock.Schedule(Log(log, "timed"), 0);
        while (clock.DispatchOne(game))
        { }
        Assert.Equal(["timed", "fifo", "cmd1", "cmd1-note", "cmd1-msg", "cmd2"], log);
    }

    /// <summary>A one-shot timer draws its reschedule when it fires, and the stale event then draws nothing.</summary>
    [Fact]
    public void OneShotTimerDrawsItsRescheduleThenDiesStale()
    {
        GameState game = Bare();
        List<TimerRecord> timers = game.Clock.TimerTrace = [];
        List<(string Site, int N, int Result)> trace = game.Random.Trace = [];
        TimerCatalogue.Start(game, TimerType.Dagobah, Refs.MissionManager, null, 1, 100);
        trace.Clear();
        game.Clock.RunUntilDay(game, 2);
        Assert.Equal([(DrawSite.Timer, 101)], trace.Select(t => (t.Site, t.N)));
        TimerRecord refire = timers.Last();
        Assert.True(refire is { Fire: true, Reinserted: true });
        game.Clock.RunUntilDay(game, 103);
        // The stale event draws nothing.
        Assert.Single(trace);
        Assert.False(timers.Last(t => t.Fire).Reinserted);
    }

    /// <summary>A timer whose target is outside its family range is not reinserted.</summary>
    [Fact]
    public void TimerOutsideItsFamilyRangeIsDropped()
    {
        GameState game = Bare();
        List<TimerRecord> timers = game.Clock.TimerTrace = [];
        // The FacilityCycle timer targets families 40-47.
        TimerCatalogue.Start(game, TimerType.FacilityCycle, SdRef.Make(Families.CoreSystem, 1), null, 1, 0);
        game.Clock.RunUntilDay(game, 3);
        Assert.False(timers.Single(t => t.Fire).Reinserted);
    }

    static Facility Refinery(GameState game, Owner side) =>
        new(SdRef.Make(Families.Refinery, 1), side, game.NextId(), 5) { Capacity = 50 };

    /// <summary>Material refills serve the waiting facilities in order and skip stale entries.</summary>
    [Fact]
    public void RefillsServeWaitersInOrderAndSkipStaleEntries()
    {
        GameState game = Bare();
        game.Ready = true;
        SideState side = game.Sides[Owner.Alliance];
        (Facility a, Facility b, Facility? c) = (Refinery(game, Owner.Alliance), Refinery(game, Owner.Alliance),
            Refinery(game, Owner.Alliance));
        foreach (Facility f in new[] { a, b, c })
        {
            Economy.SetState(game, f, FacilityState.Waiting);
        }

        while (game.Clock.DispatchOne(game))
        // Processing notification WAITING with raw stock 0: all three join the raw wait list.
        { }
        Assert.Equal([a, b, c], side.RefineryWaitList.Select(e => e.Facility));
        // b's entry goes stale (wait counter changed).
        Economy.SetState(game, b, FacilityState.Idle);
        // And it queues again at the tail.
        Economy.SetState(game, b, FacilityState.Waiting);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal([a, b, c, b], side.RefineryWaitList.Select(e => e.Facility));

        // A Mine delivering raw (stock 0 gives 1) posts the raw refill event.
        var mine = new Facility(Refs.Mine, Owner.Alliance, game.NextId(), 5) { Capacity = 50 };
        Economy.SetState(game, mine, FacilityState.Waiting);
        while (game.Clock.DispatchOne(game))
        // The Mine takes its point gives PROCESSING.
        { }
        Assert.Equal(FacilityState.Processing, mine.State);
        // Cycle done gives DONE gives raw + 1 gives refill.
        Economy.SetPointProcessed(game, mine, true);
        while (game.Clock.DispatchOne(game))
        { }
        // One point: head served.
        Assert.Equal(FacilityState.Processing, a.State);
        Assert.Equal(0, side.RawStock);
        Assert.Equal([b, c, b], side.RefineryWaitList.Select(e => e.Facility));
    }

    /// <summary>An idled facility keeps its progress point and restarts with a full cycle.</summary>
    [Fact]
    public void IdledFacilityKeepsItsPointAndRestartsAFullCycle()
    {
        GameState game = Bare();
        game.Ready = true;
        var f = new Facility(SdRef.Make(Families.ConstructionYard, 1), Owner.Alliance, game.NextId(),
            4)
        { CycleLength = 4 };
        game.Sides[Owner.Alliance].RefinedStock = 1;
        Economy.SetState(game, f, FacilityState.Waiting);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal((FacilityState.Processing, 1 + 4), (f.State, f.CompletionDay));
        game.Clock.RunUntilDay(game, 3);
        // Going IDLE keeps PointPresent.
        Economy.SetState(game, f, FacilityState.Idle);
        Assert.True(f.PointPresent);
        Assert.Equal(0, f.CompletionDay);
        // Woken: WAITING gives PROCESSING at once, full cycle from today.
        Economy.SetState(game, f, FacilityState.Waiting);
        Assert.Equal((FacilityState.Processing, 3 + 4), (f.State, f.CompletionDay));
    }

    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>Covers maintenance cap and autoscrap.</summary>
    [GameFact]
    public void MaintenanceCapAndAutoscrap()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        SideState side = game.Sides[Owner.Alliance];
        int mines = game.Facilities.Count(f => f.Owner == Owner.Alliance && Family.Of(f.Type) == Families.Mine);
        int refineries = game.Facilities.Count(f => f.Owner == Owner.Alliance
            && Family.Of(f.Type) == Families.Refinery);
        Assert.Equal(50 * Math.Min(mines, refineries), side.MaintenanceCapacity);
        Assert.Equal(side.Demand > side.MaintenanceCapacity, side.Exceeded);

        // Push demand over capacity: exceeded gives Maintenance timer every G MaintenanceEnforcementDays = 10 days, one
        // autoscrap per firing (the unit destroyed as a maintenance scrap, demand recomputed; the timer stops once
        // demand fits).
        StarSystem yavin = game.Known.Yavin!;
        int cost = game.MaintenanceCost(Refs.AllianceArmy);
        for (int i = (side.MaintenanceCapacity - side.Demand) / cost + 1; i > 0; i--)
        {
            yavin.Add(new GameObject(Refs.AllianceArmy, Owner.Alliance, game.NextId()));
        }

        Economy.RecomputeSideTotals(game);
        Assert.True(side.Exceeded);
        Assert.Equal(side.MaintenanceCapacity, side.MaintenanceAllocated);
        var units = game.Systems.SelectMany(Descendants).ToList();
        List<TimerRecord> timers = game.Clock.TimerTrace = [];
        game.Sides[Owner.Alliance].Speed = 4;
        // Past the day-21 firing.
        game.Clock.RunUntilDay(game, 22);
        // A stale firing (timer stopped) acts on nothing.
        var fires = timers.Where(t => t.Fire && t.Reinserted && t.Type == TimerType.Maintenance).Select(t =>
            t.Day).ToList();
        Assert.Equal(11, fires[0]);
        Assert.True(fires.SequenceEqual([11]) || fires.SequenceEqual([11, 21]));
        var scrapped = units.Concat(game.Created).Distinct().Where(o => o.AutoscrapRequested).ToList();
        Assert.Equal(fires.Count, scrapped.Count);
        Assert.All(scrapped, o =>
            Assert.True(o.Destroyed && o.DestroyedReason == DestroyedReason.MaintenanceScrap && !o.Existing));
        Assert.DoesNotContain(game.Systems.SelectMany(Descendants), o => o.AutoscrapRequested);
        Assert.Equal(side.Demand > side.MaintenanceCapacity, side.Exceeded);
    }

    static IEnumerable<GameObject> Descendants(GameObject o) => o.Contents.SelectMany(c => Descendants(c).Prepend(c));

    /// <summary>The construction yards build an order.</summary>
    [GameFact]
    public void ConstructionYardsBuildAnOrder()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        // FACLCRTB: one Construction Yard.
        StarSystem coruscant = game.Known.Coruscant!;
        var yards = coruscant.Contents.OfType<Facility>().Where(f =>
            Family.Of(f.Type) == Families.ConstructionYard).ToList();
        // Balancing wakes the smallest rate first.
        Facility yard = yards.MinBy(f => f.ProcessingRate)!;
        ManufacturingManager manager = coruscant.Managers[(int)ManufacturingKind.Construction];
        int cost = game.RefinedMaterialCost(Refs.Mine);
        Assert.True(cost > 0);
        game.Sides[Owner.Empire].RefinedStock = cost;
        // A production order creates the unit (Created, not Completed) in the manager's TargetKey (default own system);
        // its existing notification joins the queue and balancing wakes the yard, whose processing notification takes a
        // refined point gives PROCESSING.
        OrderResult result = Orders.Execute(game,
            new Command(CommandType.ProduceFacility, Owner.Empire)
            {
                Targets = [(manager, GroupMode.Object)],
                Fields = [Refs.Mine, 1]
            });
        Assert.True(result.Success);
        while (game.Clock.DispatchOne(game))
        { }
        GameObject unit = Assert.Single(manager.Orders);
        Assert.Same(coruscant, unit.Container);
        Assert.Equal(FacilityState.Processing, yard.State);
        Assert.Equal(game.Day + yard.ProcessingRate, yard.CompletionDay);

        game.Sides[Owner.Empire].Speed = 4;
        int start = game.Day;
        game.Clock.RunUntilDay(game, start + cost * yards.Max(f => f.ProcessingRate));
        // One point per facility cycle, `cost` points; Completed notification dequeues.
        Assert.Empty(manager.Orders);
        Assert.Equal((true, true, true, true, true, false, false, false, false, false, false, false, false),
            (unit.Created, unit.Completed, unit.Constructed, unit.Existing,
            // Same system: no travel.
            unit.Usable, unit.Destroyed, unit.Enroute, unit.EnrouteActive, unit.Damaged, unit.HyperdriveActive,
            unit.Autorouting, unit.Locked, unit.ReadyForDelete));
        // Reset when empty.
        Assert.Equal((0, 0), (manager.CompletedPoints, manager.Overflow));
        // Need 0 gives back to IDLE.
        Assert.All(yards, f => Assert.Equal(FacilityState.Idle, f.State));
    }

    /// <summary>
    /// UI build estimate E(m, type, n, withProgress): no non-suspended member gives none; with members d0 =
    /// ceildiv(need * 100, R) refined to the first day producing the need; more units take at least as long.
    /// </summary>
    [GameFact]
    public void BuildEstimate()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);
        ManufacturingManager m = game.Systems.Select(s => s.Managers[(int)ManufacturingKind.Ship]).First(x =>
            x is not null && Economy.Members(x).Count == 1);
        Facility f = Economy.Members(m)[0];
        uint type = SdRef.Make(Families.Fighter, 1);
        int need = game.RefinedMaterialCost(type);
        int expected = Enumerable.Range(0, 10000).First(d => d / f.ProcessingRate >= need);
        Assert.Equal(expected, Economy.EstimateDays(game, m, type, 1, false));
        Assert.True(Economy.EstimateDays(game, m, type, 2, false) >= expected);
        ManufacturingManager empty = game.Systems.Select(s => s.Managers[(int)ManufacturingKind.Ship]).First(x =>
            x is not null && Economy.Members(x).Count == 0);
        Assert.Null(Economy.EstimateDays(game, empty, type, 1, false));
    }

    /// <summary>
    /// Timer GarrisonSupport: a Garrisoned Empire system without Uprising gets the support change G
    /// GarrisonSupportDelta for the Empire; a Garrisoned Alliance system is left alone. The shipped value is 0, so the
    /// test sets it.
    /// </summary>
    [GameFact]
    public void GarrisonSupportTimerChangesEmpireSupport()
    {
        var defs = GameDefinitions.Load(GameDir.Path);
        const int delta = 5;
        defs.GeneralParams.Insert(0, new ParamTableEntry(0, 0, (uint)GeneralParam.GarrisonSupportDelta,
            [delta, delta, delta, delta, delta, delta, delta, delta]));
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), defs);
        Assert.Equal(delta, game.Rules.GarrisonSupportDelta);
        StarSystem empire = game.Systems.First(s => s.Owner == Owner.Empire && s.Garrisoned && !s.Uprising
            && s.Populated && s.SupportFor(Owner.Empire) <= 100 - delta);
        StarSystem alliance = game.Systems.First(s => s.Owner == Owner.Alliance && s.Garrisoned && s.Populated);
        Assert.True(TimerCatalogue.Slot(game, TimerType.GarrisonSupport, empire.Ref, empire).Active);
        int before = empire.SupportFor(Owner.Empire);
        int allianceBefore = alliance.Support;

        Systems.GarrisonSupport(game, empire);
        Systems.GarrisonSupport(game, alliance);

        Assert.Equal(before + delta, empire.SupportFor(Owner.Empire));
        Assert.Equal(allianceBefore, alliance.Support);
    }

    /// <summary>
    /// SmugglingPercent, the worked examples: an Empire system with Empire share 37 (base 25), no fleet and no
    /// fighters, 4 Empire troops directly in it gives v = 25 - 4 * 2 = 17, stored -17; two capital ships in an Empire
    /// fleet there give 25 - 20 - 8 below 0, so 0.
    /// </summary>
    [GameFact]
    public void SmugglingPercentWorkedExamples()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        StarSystem s = game.Systems.First(x => x.Populated && !x.DeathStarNearby && !x.Contents.Any(o => o.Existing));
        (s.Owner, s.Support) = (Owner.Empire, 63);
        for (int i = 0; i < 4; i++)
        {
            s.Add(new GameObject(Refs.EmpireArmy, Owner.Empire, game.NextId()));
        }

        Assert.Equal(-17, Economy.SmugglingPercent(game, s));

        Fleet fleet = s.Add(new Fleet(SdRef.Make(Families.Fleet, 4), Owner.Empire, game.NextId()));
        uint ship = Definitions.CapitalShips.First(r => r.Empire != 0 && !DeathStar.IsDeathStar(r.Common.Ref)).Common.Ref;
        fleet.Add(new GameObject(ship, Owner.Empire, game.NextId()));
        fleet.Add(new GameObject(ship, Owner.Empire, game.NextId()));

        Assert.Equal(0, Economy.SmugglingPercent(game, s));
    }

    /// <summary>A ship manager of an Alliance system without shipyards, with members of the given rates.</summary>
    static (GameState Game, ManufacturingManager Manager, List<Facility> Members) Yard(params int[] rates)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        StarSystem s = game.Systems.First(x => x.Owner == Owner.Alliance
            && Economy.Members(x.Managers[(int)ManufacturingKind.Ship]).Count == 0);
        uint yard = Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == Families.Shipyard).Common.Ref;
        List<Facility> members = [.. rates.Select(r => s.Add(new Facility(yard, Owner.Alliance, game.NextId(), r)))];
        game.Sides[Owner.Alliance].RefinedStock = 0;
        return (game, s.Managers[(int)ManufacturingKind.Ship], members);
    }

    /// <summary>
    /// Balancing: need = TotalRequired - Overflow - Completed. Waking picks the IDLE member with the smallest
    /// ProcessingRate, idling picks the WAITING one with the largest; ties go to the first in key order.
    /// </summary>
    [GameFact]
    public void BalancingPicksByRateAndKeyOrder()
    {
        (GameState game, ManufacturingManager m, List<Facility> f) = Yard(5, 3, 3, 7);
        uint ship = Definitions.CapitalShips.First(r => r.Alliance != 0).Common.Ref;
        m.Orders.Add(new GameObject(ship, Owner.Alliance, game.NextId()) { Completed = false, BuilderKey = m });
        int cost = Economy.TotalRequired(game, m);
        FacilityState[] States() => [.. f.Select(x => x.State)];
        (FacilityState idle, FacilityState waiting) = (FacilityState.Idle, FacilityState.Waiting);

        // Need 1: the first of the two rate-3 members.
        m.CompletedPoints = cost - 1;
        Economy.Balance(game, m);
        Assert.Equal([idle, waiting, idle, idle], States());
        // Need 3: the other rate-3 member, then rate 5.
        m.CompletedPoints = cost - 3;
        Economy.Balance(game, m);
        Assert.Equal([waiting, waiting, waiting, idle], States());
        // Need 1: idle the largest (5), then the first of the equal maxima (the first rate-3 member).
        m.CompletedPoints = cost - 1;
        Economy.Balance(game, m);
        Assert.Equal([idle, idle, waiting, idle], States());
    }

    /// <summary>
    /// The same-Required carry-over: when the head completes with Completed = Required and Overflow &gt;= Required,
    /// and the next order has the same Required, the queue update writes the unchanged Completed, no hook runs and the
    /// next order does not complete.
    /// </summary>
    [GameFact]
    public void SameRequiredOverflowDoesNotCompleteTheNextOrder()
    {
        (GameState game, ManufacturingManager m, List<Facility> _) = Yard(5);
        uint ship = Definitions.CapitalShips.First(r => r.Alliance != 0).Common.Ref;
        GameObject Unit() => m.System.Add(new GameObject(ship, Owner.Alliance, game.NextId())
        {
            Completed = false,
            Constructed = false,
            BuilderKey = m
        });
        (GameObject first, GameObject second) = (Unit(), Unit());
        m.Orders.AddRange([first, second]);
        int required = Economy.Required(game, m);
        (m.CompletedPoints, m.Overflow) = (required, required);

        first.Completed = true;
        Economy.UpdateQueue(game, m, first);

        Assert.Equal([second], m.Orders);
        Assert.Equal((required, 0), (m.CompletedPoints, m.Overflow));
        Assert.False(second.Completed);
        Assert.False(second.Constructed);
    }

    /// <summary>
    /// ProductionModifier = trunc(100 * G ProductionModifierBase / s), s = the owner's support share (0 counts as 1),
    /// for an Alliance or Empire owner; 100 for a neutral owner. A change reaches only the Usable Mines and Refineries.
    /// </summary>
    [GameFact]
    public void ProductionModifierFromOwnerShare()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        int b = game.Rules.ProductionModifierBase;
        StarSystem s = game.Systems.First(x => x.Populated && x.Owner == Owner.Empire);
        uint mine = Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == Families.Mine).Common.Ref;
        Facility usable = s.Add(new Facility(mine, Owner.Empire, game.NextId(), 5));
        Facility building = s.Add(new Facility(mine, Owner.Empire, game.NextId(), 5) { Usable = false });

        s.Support = 60;
        Systems.UpdateProductionModifier(game, s);
        Assert.Equal(100 * b / 40, s.ProductionModifier);
        Assert.Equal((100 * b / 40, 100), (usable.Modifier, building.Modifier));

        s.Support = 100;
        Systems.UpdateProductionModifier(game, s);
        Assert.Equal(100 * b, s.ProductionModifier);

        s.Support = 33;
        Systems.UpdateProductionModifier(game, s);
        Assert.Equal(100 * b / 67, s.ProductionModifier);

        s.Owner = Owner.Neutral;
        Systems.UpdateProductionModifier(game, s);
        Assert.Equal(100, s.ProductionModifier);
    }

    /// <summary>
    /// An Empire system without Existing contents and Mines or Refineries of the given owners added to it.
    /// </summary>
    static (GameState Game, StarSystem System, List<GameObject> Facilities) Facilities(uint family,
        params Owner[] owners)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        StarSystem s = game.Systems.First(x => !x.Contents.Any(o => o.Existing));
        s.Owner = Owner.Empire;
        uint type = Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == family).Common.Ref;
        List<GameObject> added = [.. owners.Select(o => (GameObject)s.Add(new Facility(type, o, game.NextId(), 5)))];
        return (game, s, added);
    }

    /// <summary>
    /// Mines check: u = the owner's Existing Mines. When R &lt; u, the first max(0, Mines of any owner - R) Mines in
    /// key order overflow (a Mine is destroyed); the used count is min(u, R). No draw.
    /// </summary>
    [GameFact]
    public void MinesCheckOverflowsTheFirstMinesInKeyOrder()
    {
        (GameState game, StarSystem s, List<GameObject> mines) = Facilities(Families.Mine, Owner.Alliance,
            Owner.Empire, Owner.Empire, Owner.Empire);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        (s.Energy, s.RawMaterials) = (10, 3);
        Systems.MinesCheck(game, s);
        Assert.All(mines, m => Assert.False(m.Destroyed));
        Assert.Equal(3, s.UsedRaw);

        s.RawMaterials = 2;
        Systems.MinesCheck(game, s);
        Assert.Equal([true, true, false, false], mines.Select(m => m.Destroyed));
        Assert.Equal(DestroyedReason.Overflow, mines[0].DestroyedReason);
        Assert.Equal(2, s.UsedRaw);
        Assert.Empty(draws);
    }

    /// <summary>
    /// Facilities check: u = the owner's Existing facilities. When E &lt; u, k = max(0, facilities of any owner - E)
    /// picks, each i = roll(len - 1) over the shrinking candidate list in key order; the used count is min(u, E).
    /// </summary>
    [GameFact]
    public void FacilitiesCheckPicksOverflowsByRoll()
    {
        (GameState game, StarSystem s, List<GameObject> refineries) = Facilities(Families.Refinery, Owner.Empire,
            Owner.Empire, Owner.Empire, Owner.Empire);
        (s.Energy, s.RawMaterials) = (2, 0);
        int state = Enumerable.Range(1, 1000000).First(x =>
        {
            var r = new GameRandom(x);
            return r.Roll(3) == 3 && r.Roll(2) == 0;
        });
        game.Random.Restore(state, game.Random.Draws);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        Systems.FacilitiesCheck(game, s);
        Assert.Equal([(DrawSite.EnergyOverflow, 4), (DrawSite.EnergyOverflow, 3)],
            draws.Select(d => (d.Site, d.N)));
        Assert.Equal([true, false, false, true], refineries.Select(f => f.Destroyed));
        Assert.Equal(2, s.UsedEnergy);
    }

    /// <summary>
    /// Facilities check: the Alliance headquarters is left out of the candidates when the system holds a headquarters
    /// facility and k is below the candidate count.
    /// </summary>
    [GameFact]
    public void FacilitiesCheckSparesTheHeadquarters()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 12345), Definitions);
        GameObject hq = game.Created.First(o => o.Ref == Refs.Headquarters);
        StarSystem s = hq.System!;
        List<GameObject> facilities = [.. s.Contents.Where(x => Family.IsFacility(x.Type) && x.Existing)];
        int u = facilities.Count(x => x.Owner == s.Owner);
        Assert.True(u >= 2);
        (s.Energy, s.RawMaterials) = (u - 1, 0);
        List<(string Site, int N, int Result)> draws = game.Random.Trace = [];
        Systems.FacilitiesCheck(game, s);
        int k = facilities.Count - (u - 1);
        Assert.Equal(Enumerable.Range(0, k).Select(i => facilities.Count - 1 - i),
            draws.Where(d => d.Site == DrawSite.EnergyOverflow).Select(d => d.N));
        Assert.False(hq.Destroyed);
    }
}
