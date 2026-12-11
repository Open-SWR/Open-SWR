using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Controller timing (scripted planners), the UI generator, and the world model of a new game.</summary>
public class AiTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// Planner with a fixed command script: call n of its step returns script(game, n); finish = done after each step.
    /// </summary>
    sealed class Script(PlannerType type, Func<GameState, int, Command?> script, bool finish = true) : Planner(type)
    {
        int _n;
        /// <summary>Runs one scripted step and marks the planner done as configured.</summary>
        public override Command? Step(GameState game, ComputerController controller)
        {
            Command? c = script(game, _n++);
            Done = finish || c is null;
            return c;
        }
    }

    /// <summary>
    /// Player Alliance (human, side 1), computer Empire (side 2) with planner 1 replaced by <paramref name="planner"/>.
    /// </summary>
    static (GameState Game, ComputerController Ai, List<Command> Trace) Game(Func<PlannerType, Planner?> planner)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var ai = new ComputerController(Owner.Empire) { PlannerFactory = t => planner(t) ?? new Planner(t) };
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = ai;
        game.Clock.CommandTrace = [];
        return (game, ai, game.Clock.CommandTrace);
    }

    static ManufacturingManager Manager(GameState game) =>
        // SetReserved validates like a production order.
        game.Systems.Where(s => s.Owner == Owner.Empire).SelectMany(s => s.Managers).First(m => m.Completed
        && Economy.Members(m).Any(f => !f.Suspended));
    static Command Reserve(GameState game) =>
        new(CommandType.SetReserved, Owner.Empire) { Targets = [(Manager(game), 0)] };

    /// <summary>
    /// Tokens numbered per side (side 1 from 1, side 2 from 2001000961); a command decided in tick T runs in T + 1,
    /// submitted before that tick's token; side 1's pending commands run before side 2's (lowest sequence first).
    /// </summary>
    [GameFact]
    public void TokensAndDecisionTiming()
    {
        (GameState game, ComputerController _, List<Command>? trace) = Game(t => t == PlannerType.Construction
            ? new Script(PlannerType.Construction, (g, n) => n == 0 ? Reserve(g) : null) : null);
        Controller human = game.Controllers[Owner.Alliance];
        // Tick T: tokens only; the AI decides its SetReserved.
        game.Clock.Step(game);
        Assert.Equal([(CommandType.TickToken, 1u), (CommandType.TickToken, 2000000001u)],
            trace.Select(c => (c.Type, c.Sequence)));
        human.Append(new Command(CommandType.SetReserved,
            Owner.Alliance)
        {
            Targets = [(game.Systems.Where(s => s.Owner == Owner.Alliance).SelectMany(s =>
            s.Managers).First(m => m.Completed && Economy.Members(m).Any(f => !f.Suspended)), 0)]
        });
        trace.Clear();
        // Tick T + 1.
        game.Clock.Step(game);
        Assert.Equal([(CommandType.SetReserved, Owner.Alliance, 2u), (CommandType.TickToken, Owner.Alliance, 3u),
            (CommandType.SetReserved, Owner.Empire, 2000000002u), (CommandType.TickToken, Owner.Empire, 2000000003u)],
            trace.Select(c => (c.Type, c.Side, c.Sequence)));
        // Executed (serial taken).
        Assert.All(trace.Where(c => c.Type == CommandType.SetReserved), c => Assert.NotEqual(0u, c.Serial));
    }

    /// <summary>
    /// At most 10 counted commands per budget period (one day); Rename not counted; reset after the DayDue tick's
    /// think.
    /// </summary>
    [GameFact]
    public void BudgetPerDay()
    {
        (GameState game, ComputerController ai, List<Command>? trace) = Game(t => t == PlannerType.Construction
            ? new Script(PlannerType.Construction, (g, n) => n % 2 == 0 ? Reserve(g)
            : new Command(CommandType.Rename,
            Owner.Empire)
            { Targets = [(g.Characters.First(c => c.Owner == Owner.Empire && c.Placed), 0)] },
            finish: false) : null);
        game.Sides[Owner.Alliance].Speed = Clock.TicksForSpeed(4);
        var decided = new List<(int Day, int Counted, int Renames)>();
        for (int i = 0; i < 12; i++)
        {
            game.Clock.Step(game);
            // The outbox holds this tick's decisions (and its token-free acks).
            var issued = ai.Outbox.Where(c => c.Type is CommandType.SetReserved or CommandType.Rename).ToList();
            decided.Add((game.Day, issued.Count(c => c.Type == CommandType.SetReserved),
                issued.Count(c => c.Type == CommandType.Rename)));
            // Reset on the DayDue tick.
            Assert.Equal(game.Clock.DayDue ? 0 : ai.Issued, ai.Issued);
        }
        foreach (IGrouping<int, (int Day, int Counted, int Renames)> g in decided.GroupBy(d => d.Day).Where(g =>
            g.Count() == 4))
        {
            Assert.Equal(10, g.Sum(d => d.Counted));
        }

        // The first cycle spends the day's budget; renames do not count.
        Assert.Equal((10, 9), (decided[0].Counted, decided[0].Renames));
    }

    /// <summary>
    /// The AcknowledgeDestroyed for an object destroyed in tick T + 1 is appended at delivery, before that tick's
    /// planner command, so it runs first in T + 2; not counted.
    /// </summary>
    [GameFact]
    public void AcknowledgementBeforePlannerCommand()
    {
        GameObject? scrapped = null;
        (GameState game, ComputerController ai, List<Command>? trace) = Game(t => t == PlannerType.Construction
            ? new Script(PlannerType.Construction, (g, n) => n switch
        {
            0 => new Command(CommandType.Scrap,
                Owner.Empire)
            {
                Targets = [(scrapped = g.Created.First(o => o.Owner == Owner.Empire
                && Family.Of(o.Type) == Families.Mine && o.Usable), 0)]
            },
            1 => Reserve(g),
            _ => null,
        }) : null);
        // T: decide the scrap.
        game.Clock.Step(game);
        // T + 1: the scrap runs; delivery acknowledges, think decides the SetReserved.
        game.Clock.Step(game);
        Assert.True(scrapped!.Destroyed);
        trace.Clear();
        // T + 2.
        game.Clock.Step(game);
        var empire = trace.Where(c => c.Side == Owner.Empire).ToList();
        Assert.Equal([CommandType.AcknowledgeDestroyed, CommandType.SetReserved, CommandType.TickToken],
            empire.Select(c => c.Type));
        Assert.Same(scrapped, empire[0].Targets[0].Target);
        Assert.True(empire[0].Sequence < empire[1].Sequence);
        // The human acknowledges only its own objects.
        Assert.DoesNotContain(trace, c => c.Type == CommandType.AcknowledgeDestroyed && c.Side == Owner.Alliance);
    }

    /// <summary>
    /// Lazy seed; rand(n &lt;= 1) neither seeds nor steps; the first draw steps from the seed itself (run 1: s =
    /// 553016217).
    /// </summary>
    [Fact]
    public void UiGeneratorFirstDraw()
    {
        var ui = new UiRandom(() => 553016217);
        Assert.Equal(0, ui.Rand(1));
        Assert.Equal(-1, ui.State);
        ui.Rand(10);
        Assert.Equal(943862136, ui.State);
        Assert.Equal(41358L * 553016217 % int.MaxValue, ui.State);
    }

    /// <summary>
    /// Records of a new game (Empire model): every sector with its 10 systems, own-system count, Coruscant record
    /// with garrison target K384 = 9, enemy major known through its view (allegiance flag), own Vader (victory
    /// character, major, own); notifications dirty the system and its sector; the update clears them.
    /// </summary>
    [GameFact]
    public void WorldModelOfNewGame()
    {
        (GameState game, ComputerController ai, List<Command> _) = Game(_ => null);
        game.Clock.Step(game);
        WorldModel m = ai.Model;
        Assert.False(m.Dirty);
        Assert.Equal(game.Sectors.Count, m.Sectors.Count);
        Assert.All(m.Sectors, s => Assert.Equal(10, s.Systems.Count));
        Assert.Equal(10 * game.Sectors.Count, m.SystemSlots);
        Assert.Equal(game.Systems.Count(s => Knowledge.See(game, s, Owner.Empire).Owner == Owner.Empire), m.OwnSystems);
        AiSystem coruscant = m.Systems[game.Known.Coruscant!];
        Assert.True(coruscant.KeySystem && coruscant.Coruscant && coruscant.Own);
        Assert.True(coruscant.GarrisonTarget >= 9);
        Assert.Equal(coruscant.Troops, game.Known.Coruscant!.Contents.Count(x => Family.IsTroop(x.Type) && x.Existing));
        AiAgent luke = m.Agents[Refs.Luke];
        Assert.True(luke.Enemy && luke.VictoryCharacter && luke.Major);
        AiAgent vader = m.Agents[Refs.Vader];
        Assert.True(vader.Own && vader.VictoryCharacter && vader.Character && !vader.Enemy);
        List<MissionRecord> types = MissionEligibility.TypesForTeam(game, Owner.Empire, [game.Known.Vader!], []);
        Assert.NotEmpty(types);
        // Capability probe.
        Assert.Equal(types.Any(t => t.Common.Ref == Refs.DiplomacyMission), vader.Can.Diplomacy);
        Assert.Equal(types.Any(t => t.Common.Ref == Refs.AssassinationMission), vader.Can.Assassination);
        // Every view gets a record.
        Assert.All(game.Characters.Where(c => c.Placed), c => Assert.True(m.Agents.ContainsKey(c.Ref)));

        GameObject mine = game.Created.First(o => o.Owner == Owner.Empire && Family.Of(o.Type) == Families.Mine);
        AiSystem record = m.Systems[mine.System!];
        m.Changed(game, mine);
        Assert.True(record.Dirty && record.Sector!.Dirty && m.Dirty);
        m.Update(game);
        Assert.False(record.Dirty || record.Sector!.Dirty || m.Dirty);
    }

    /// <summary>
    /// Validation without execution: no serial, no events; composites validate each sub-command.
    /// </summary>
    [GameFact]
    public void ValidateDoesNotExecute()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        Fleet fleet = game.Fleets.First(f => f.Owner == Owner.Empire && f.Usable);
        StarSystem to = game.Systems.First(s => s.Owner == Owner.Empire && s != fleet.System);
        uint serial = game.Clock.Serial;
        Assert.True(Orders.Validate(game,
            new Command(CommandType.Move, Owner.Empire)
            {
                Targets = [(fleet, GroupMode.Object)],
                ArgRef = to
            }).Success);
        Assert.Equal(Refusal.NotOwner,
            Orders.Validate(game,
            new Command(CommandType.Move, Owner.Alliance) { Targets = [(fleet, GroupMode.Object)], ArgRef = to }));
        Assert.Equal(serial, game.Clock.Serial);
        Assert.Same(fleet.System, fleet.Container);
        Assert.False(fleet.Enroute);
    }

    /// <summary>
    /// Controllers and their outbox survive a save; the UI generator state is written, not restored.
    /// </summary>
    [GameFact]
    public void ControllersSaved()
    {
        (GameState game, ComputerController _, List<Command> _) = Game(t => t == PlannerType.Construction
            ? new Script(PlannerType.Construction, (g, n) => n == 0 ? Reserve(g) : null) : null);
        game.Clock.Step(game);
        using var stream = new MemoryStream();
        SaveGame.Save(game, stream);
        stream.Position = 0;
        GameState loaded = SaveGame.Load(stream, Definitions);
        Assert.IsType<HumanController>(loaded.Controllers[Owner.Alliance]);
        ComputerController ai = Assert.IsType<ComputerController>(loaded.Controllers[Owner.Empire]);
        Assert.Equal(game.Controllers[Owner.Empire].NextSequence, ai.NextSequence);
        Assert.Equal([(CommandType.SetReserved, 2000000002u)], ai.Outbox.Select(c => (c.Type, c.Sequence)));
        Assert.Equal(((ComputerController)game.Controllers[Owner.Empire]).Issued, ai.Issued);
    }

    /// <summary>
    /// Insertion in candidate order, one rand(10) per equal comparison (&lt; 5 gives before), ranks in list order; the
    /// pick sums ranks over the pushed lists, a key missing from one is dropped, ties keep the earliest of the first
    /// list.
    /// </summary>
    [Fact]
    public void RankedListsAndPick()
    {
        var flips = new Queue<int>([7, 2]);
        int draws = 0;
        int Rand(int n)
        { Assert.Equal(10, n); draws++; return flips.Dequeue(); }
        // z vs y: no draw; z vs x: equal gives 7 >= 5 gives after x.
        var a = new RankedList([("x", 5), ("y", 3), ("z", 5)], RankOrder.Ascending, Rand);
        Assert.Equal(["y", "x", "z"], a.Entries.Select(e => (string)e.Key));
        Assert.Equal(1, draws);
        // Descending: z, w, x.
        var b = new RankedList([("x", 1), ("z", 9), ("w", 4)], RankOrder.Descending, Rand);
        Assert.Equal(["z", "w", "x"], b.Entries.Select(e => (string)e.Key));
        var stack = new ListStack();
        stack.Push(a);
        stack.Push(b);
        // y missing from b gives dropped; x 2 + 3 = 5 beats z 3 + 1 = 4.
        Assert.Equal("x", stack.Pick());
        Assert.Equal("z", stack.Pick());
        Assert.Null(stack.Pick());
    }

    /// <summary>
    /// No requests: the first field takes the second, which shifts right; with requests the turn moves right (wrapping)
    /// to the next requesting bit and consumes it.
    /// </summary>
    [Fact]
    public void ProducerFacilityTurn()
    {
        var m = new WorldModel(Owner.Empire) { Turn = 0, NextTurn = 1 };
        m.AdvanceTurn();
        Assert.Equal((1, 2), (m.Turn, m.NextTurn));
        m.TurnRequests[0] = m.TurnRequests[4] = true;
        m.AdvanceTurn();
        Assert.Equal((4, true, 1), (m.Turn, m.TurnRequests[0], m.TurnRequests.Count(x => x)));
        m.AdvanceTurn();
        // Wraps from the last slot to the first.
        Assert.Equal((0, 0), (m.Turn, m.TurnRequests.Count(x => x)));
    }

    /// <summary>
    /// Catalogue records: production facilities (class mask by family, ProcessingRate), special-force classes,
    /// capital-ship size classes, MaintenanceCost.
    /// </summary>
    [GameFact]
    public void ProductCatalogue()
    {
        var c = new Catalogue(Definitions);
        Product yard = c[SdRef.Make(Families.ConstructionYard, 3)]!;
        Assert.True(yard.ConstructionYard && !yard.Shipyard && !yard.TrainingFacility);
        Assert.Equal((int)Definitions.SdFiles.SelectMany(f => f.Records).First(r =>
            r.Common.Ref == SdRef.Make(Families.ConstructionYard, 3)).U32At(36), yard.MaintenanceCost);
        Assert.Equal(yard.ProcessingRate, yard.Value(Criterion.ProcessingRate));
        Assert.Equal(1, c[Refs.ProbeDroids]!.SpecialForceKind);
        Assert.Equal(4, c[Refs.BothanSpies]!.SpecialForceKind);
        foreach (CapitalShipRecord ship in Definitions.CapitalShips.Where(s =>
            Family.Of(s.Common.Ref) < Families.DeathStar))
        {
            Product p = c[ship.Common.Ref]!;
            Assert.Equal((p.Hull < 1100, p.Hull is >= 1100 and < 2000, p.Hull >= 2000),
                (p.SmallHull, p.MediumHull, p.LargeHull));
        }
        // Mines have no record.
        Assert.Null(c[Refs.Mine]);
    }

    /// <summary>
    /// Capital-ship scores (not for the Death Star class). Per arc (fore, aft, port, starboard at file offsets 76, 88,
    /// 100, 112) turbolaser T, ion I and laser L. Versus ships: v = 100 T + 100 I + 100 L div 6, the first arc with the
    /// largest v, score = WeaponRechargeRate (file 180) x v div (T + I + L), 0 when every v is 0. Versus fighters: w =
    /// 10 L + 10 T div 2 on the first arc with the largest w, score = Maneuverability (file 64) x WeaponRechargeRate x w
    /// div (T + L). Fighters, with squadron size n (file 160), fore ion i and laser l (file 80, 84): versus ships (100 i
    /// + 100 l div 6) x n div (l + i) when positive; versus fighters t + Shield (file 56) x t div 8 with t = l x
    /// Maneuverability x n x 10 div l, when l is above 0.
    /// </summary>
    [GameFact]
    public void ShipAndFighterScores()
    {
        var c = new Catalogue(Definitions);
        int ships = 0, fighters = 0;
        foreach (SdRecord r in Definitions.SdFiles.SelectMany(f => f.Records))
        {
            if (c[r.Common.Ref] is not { } p)
            {
                continue;
            }

            int U(int offset) => (int)r.U32At(offset);
            uint family = Family.Of(r.Common.Ref);
            if (family is >= Families.CapitalShip and < Families.DeathStar)
            {
                var arcs = new[] { 76, 88, 100, 112 }.Select(o => (T: U(o), I: U(o + 4), L: U(o + 8))).ToList();
                int V((int T, int I, int L) a) => 100 * a.T + 100 * a.I + 100 * a.L / 6;
                int W((int T, int I, int L) a) => 10 * a.L + 10 * a.T / 2;
                (int T, int I, int L) mv = arcs.First(a => V(a) == arcs.Max(V));
                (int T, int I, int L) mw = arcs.First(a => W(a) == arcs.Max(W));
                Assert.Equal(V(mv) > 0 ? U(180) * V(mv) / (mv.T + mv.I + mv.L) : 0, p.Firepower);
                Assert.Equal(W(mw) > 0 ? U(64) * U(180) * W(mw) / (mw.T + mw.L) : 0, p.AntiFighterFirepower);
                ships += p.Firepower > 0 && p.AntiFighterFirepower > 0 ? 1 : 0;
            }
            else if (family is >= Families.Fighter and < Families.Headquarters)
            {
                (int n, int i, int l, int man) = (U(160), U(80), U(84), U(64));
                int fire = l + i == 0 ? 0 : (100 * i + 100 * l / 6) * n / (l + i);
                int t = l > 0 ? l * man * n * 10 / l : 0;
                Assert.Equal(Math.Max(fire, 0), p.Firepower);
                Assert.Equal(l > 0 ? t + U(56) * t / 8 : 0, p.AntiFighterFirepower);
                fighters += p.Firepower > 0 && p.AntiFighterFirepower > 0 ? 1 : 0;
            }
        }

        Assert.True(ships > 0 && fighters > 0);
    }

    /// <summary>
    /// Facility budget pct(cap, p) x g div 100 less the planner's systems' field; unit budget (p x cap div 100) x f div
    /// 100 less the units' figure; either is 0 when capacity less demand is below it.
    /// </summary>
    [GameFact]
    public void PlannerBudgets()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var m = new WorldModel(Owner.Empire) { MaintenanceCapacity = 1010, MaintenanceDemand = 0 };
        StarSystem[] list = [game.Systems[0], game.Systems[1]];
        m.Systems[list[0]] = new AiSystem(list[0], m) { ConstructionMaintenance = 5 };
        m.Systems[list[1]] = new AiSystem(list[1], m) { ConstructionMaintenance = 7 };
        int Facility(int p, int g) => m.FacilityBudget(p, g, r => r.ConstructionMaintenance, list);
        // 1010 x 4 div 100 = 40; 40 - 12.
        Assert.Equal(28, Facility(4, 100));
        // 1010 x 22 div 100 = 222; 222 x 30 div 100 = 66; 66 - 12.
        Assert.Equal(54, Facility(22, 30));
        // 22 x 1010 div 100 = 222; 222 x 80 div 100 = 177; 177 - 50.
        Assert.Equal(127, m.UnitBudget(22, 80, 50));
        // A negative budget passes the capacity test.
        Assert.Equal(-23, m.UnitBudget(3, 90, 50));
        m.MaintenanceDemand = 1010 - 27;
        Assert.Equal((0, 0), (Facility(4, 100), m.UnitBudget(22, 80, 50)));
        m.MaintenanceDemand = 1010 - 28;
        Assert.Equal(28, Facility(4, 100));
    }

    /// <summary>
    /// The model's diplomacy targets are the sectors' sum div 5 + 1, its enemy supported systems the sectors' sum div 6
    /// + 1, each only when the sum is positive.
    /// </summary>
    [GameFact]
    public void DiplomacyTargetsAreScaled()
    {
        (GameState game, ComputerController ai, List<Command> _) = Game(_ => null);
        game.Clock.Step(game);
        WorldModel m = ai.Model;
        int targets = m.Sectors.Sum(x => x.DiplomacyTargets), supported = m.Sectors.Sum(x => x.EnemySupported);
        Assert.True(targets > 0);
        Assert.Equal(targets / 5 + 1, m.DiplomacyTargets);
        Assert.Equal(supported > 0 ? supported / 6 + 1 : 0, m.EnemySupported);
    }

    // Planner 8 binds a fleet op to a theater (sector key) with the task of its kind; a task
    // base is an own system claimed with C 262144 (types 1-3 drop 196608).
    /// <summary>
    /// Game start runs side 1's controller, then side 2's (the human's advisor lists too), all n = 10, before the first
    /// tick.
    /// </summary>
    [GameFact]
    public void GameStartDrawsInSideOrder()
    {
        foreach (Owner human in new[] { Owner.Alliance, Owner.Empire })
        {
            GameState game = NewGame.Create(new GameSettings(human, 1, 0, 0, 874334749), Definitions);
            var ui = new UiRandom(() => 12345);
            var draws = new List<(Owner Side, int N)>();
            Owner computer = human == Owner.Alliance ? Owner.Empire : Owner.Alliance;
            game.Controllers[human] = new HumanController(human)
            {
                Rand = n =>
                { draws.Add((human, n)); return ui.Rand(n); }
            };
            game.Controllers[computer] = new ComputerController(computer)
            {
                Rand = n =>
                { draws.Add((computer, n)); return ui.Rand(n); }
            };
            int tick = game.Clock.Tick;
            Controller.StartGame(game);
            Assert.Equal(tick, game.Clock.Tick);
            Assert.All(draws, d => Assert.Equal(10, d.N));
            Assert.Contains(draws, d => d.Side == Owner.Empire);
            // Side 1 first.
            Assert.Equal(draws.OrderBy(d => d.Side).ToList(), draws);
            int n = draws.Count;
            // Once only.
            Controller.StartGame(game);
            Assert.Equal(n, draws.Count);
        }
    }

    /// <summary>
    /// The strategy slot's battle value: the cap 0.9 at a system that is not own or has no usable fighters, 0 at an own
    /// key system, else the own / enemy fleet strength there (the own strength when no enemy is there), capped at 0.9.
    /// </summary>
    [GameFact]
    public void BattleFloatFollowsTheStrengthRatio()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var ai = new ComputerController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = ai;
        game.Clock.RunUntilDay(game, 30);
        bool capSeen = false;
        bool keySeen = false;
        foreach (StarSystem s in game.Systems)
        {
            double expected;
            if (ai.Model.Record(s) is not { } r || !r.Own || r.UsableFighters <= 0)
            {
                expected = 0.9;
                capSeen = true;
            }
            else if (r.KeySystem)
            {
                expected = 0.0;
                keySeen = true;
            }
            else
            {
                var here = ai.Model.FleetRecords().Where(f => f.Location == s).ToList();
                double own = here.Where(f => f.Own).Sum(f => f.Firepower);
                double enemy = here.Where(f => !f.Own).Sum(f => f.Firepower);
                expected = Math.Min(0.9, enemy > 0 ? own / enemy : own);
            }

            Assert.Equal(expected, ai.BattleFloat(game, s));
        }

        Assert.True(capSeen);
        Assert.True(keySeen);
    }

    /// <summary>
    /// The battle value at an own, non-key system with usable fighters: own / enemy fleet strength of the fleets there,
    /// capped at 0.9; with no enemy strength the own strength (so 0 without own strength, the cap with any). A system
    /// that is not own or has no usable fighters gives 0.9, an own key system 0.
    /// </summary>
    [GameFact]
    public void BattleFloatCases()
    {
        (GameState game, ComputerController ai, List<Command> _) = Game(_ => null);
        game.Clock.Step(game);
        WorldModel m = ai.Model;
        StarSystem s = game.Systems[0];
        var r = new AiSystem(s, m) { Own = true, UsableFighters = 1 };
        m.Systems[s] = r;
        var fleets = game.Systems.SelectMany(x => x.Contents.OfType<Fleet>()).Take(4).ToList();
        double At(params (bool Own, int Firepower)[] here)
        {
            m.FleetsById.Clear();
            for (int i = 0; i < here.Length; i++)
            {
                m.FleetsById[fleets[i].Ref] = new AiFleet(fleets[i])
                {
                    Location = s,
                    Own = here[i].Own,
                    Firepower = here[i].Firepower
                };
            }

            // A strong enemy fleet elsewhere is not counted.
            m.FleetsById[fleets[3].Ref] = new AiFleet(fleets[3]) { Location = game.Systems[1], Firepower = 10000 };
            return ai.BattleFloat(game, s);
        }

        Assert.Equal(0.25, At((true, 100), (false, 400)));
        Assert.Equal(0.5, At((true, 100), (true, 100), (false, 400)));
        Assert.Equal(0.9, At((true, 500), (false, 400)));
        Assert.Equal(0.0, At());
        Assert.Equal(0.0, At((true, 0)));
        Assert.Equal(0.9, At((true, 1)));
        r.KeySystem = true;
        Assert.Equal(0.0, At((true, 100), (false, 400)));
        r.UsableFighters = 0;
        Assert.Equal(0.9, At((true, 100), (false, 400)));
        (r.UsableFighters, r.KeySystem, r.Own) = (1, false, false);
        Assert.Equal(0.9, At((true, 100), (false, 400)));
    }

    /// <summary>A fleet operation is bound to a theater and a base.</summary>
    [GameFact]
    public void FleetOperationBindsTheaterAndBase()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var ai = new ComputerController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Controllers[Owner.Empire] = ai;
        game.Clock.RunUntilDay(game, 30);
        WorldModel m = ai.Model;
        // Created only while every op has the 67108864 field.
        FleetOp op = Assert.Single(m.FleetOps.Values);
        Assert.NotNull(op.Theater);
        Assert.Equal(op.Key, op.Theater!.FleetOpKey);
        Assert.Equal(op.Theater.TheaterKind, op.TaskKind);
        // Types 1-3 clear C 196608; types 4-6 mark 327680 / 393216 (type 5).
        if (m.Record(op.Base) is { } b)
        {
            Assert.True(b.Own && b.Base
                && (op.Task!.Type switch
                {
                    FleetTaskType.Strike or FleetTaskType.Scout
                or FleetTaskType.Reserve => !(b.AssaultBase || b.DefenseBase),
                    FleetTaskType.Defence => b.DefenseBase,
                    _ => b.AssaultBase
                }));
        }
        // The task targets make shortfalls: the op takes own ships, each record keyed to the op.
        Assert.NotEmpty(op.Ships);
        Assert.All(op.Ships, s => Assert.True(s.Own && s.OpKey == op.Key));
        Assert.All(op.Fleets, f => Assert.Equal(op.Key, f.OpKey));
    }

    /// <summary>
    /// Fleet-op requests create object classes; attach counts and sets the three count fields; retire detaches.
    /// </summary>
    [Fact]
    public void ObjectOpsAttachToTheirFleetOp()
    {
        Assert.Same(OpClass.Espionage, OpClass.Of(MissionKind.Espionage, 0));
        Assert.False(OpClass.Of(MissionKind.Espionage, 6)!.Object);
        Assert.Same(OpClass.Abduction, OpClass.Of(MissionKind.Abduction, 4));
        Assert.False(OpClass.Of(MissionKind.Abduction, 0)!.Object);
        var m = new WorldModel(Owner.Empire);
        var fo = new FleetOp(1)
        {
            Entry = 7,
            RequestKind = 105
        };
        MissionOp op = MissionOps.Create(m, MissionKind.Sabotage, 0)!;
        // Object ops are not counted with the system ops.
        Assert.Equal(0, m.SystemOps(op.Class.Index));
        MissionOps.Attach(m, fo, op);
        Assert.Equal((0, 1, 7), (fo.RequestKind, fo.ObjectOps(op.Class.Index), op.Priority));
        Assert.Same(fo, op.FleetOp);
        MissionOps.Retire(m, op);
        Assert.Equal(0, fo.ObjectOps(op.Class.Index));
        Assert.Empty(fo.MissionOps);
    }

    /// <summary>Setup step 23 stores the used energy / raw counts; the AI system record reads them.</summary>
    [GameFact]
    public void UsedCountsAreStoredAtSetup()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        foreach (StarSystem s in game.Systems)
        {
            Assert.Equal(Math.Min(s.Contents.Count(x => Family.IsFacility(x.Type) && x.Existing && x.Owner == s.Owner),
                s.Energy), s.UsedEnergy);
            Assert.Equal(Math.Min(s.Contents.Count(x => Family.Of(x.Type) == Families.Mine && x.Existing
                && x.Owner == s.Owner), s.RawMaterials), s.UsedRaw);
        }
        Assert.Contains(game.Systems, s => s.UsedEnergy > 0);
    }
    /// <summary>
    /// The op holds its character as a key: once the record is detached, planner 12 state 4 finds the op selectable
    /// whatever the record's last flags, and the team keep sees no record (Assigned cleared, the pick runs).
    /// </summary>
    [GameFact]
    public void DetachedCharacterOpIsSelectable()
    {
        (GameState game, ComputerController ai, List<Command> _) = Game(_ => null);
        game.Clock.Step(game);
        WorldModel m = ai.Model;
        AiAgent general = m.Agents.Values.First(a => a.Agent.Owner == Owner.Empire
            && Family.Of(a.Agent.Type) is >= Families.MajorCharacter and < Families.SpecialForce);
        var op = new CharacterOp(1, CharacterOpType.GeneralAtSystem) { Character = general, Assigned = true };
        m.CharacterOps[op.Key] = op;
        general.CharacterOpKey = op.Key;
        // Its Move command mission.
        general.OnMission = true;
        Assert.False(CharacterOpPlanner.Selectable(m, op));
        // The general dies on the mission.
        m.Detach(general.Agent);
        Assert.True(CharacterOpPlanner.Selectable(m, op));
        Assert.False(CharacterOpPlanner.KeepCheck(m, op));
        Assert.False(op.Assigned);
    }
    /// <summary>
    /// Three member fleets in key order, each with a bombard claim at its Death Star target (BombardDestroy every
    /// visit).
    /// </summary>
    static (WorldModel M, FleetOp Op, FleetTask Task, List<AiFleet> Fleets) StrikeSetup()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        var m = new WorldModel(Owner.Empire);
        StarSystem sys = game.Systems[0];
        m.Systems[sys] = new AiSystem(sys, m) { VictoryCharacters = 1 };
        var op = new FleetOp(1);
        var task = new FleetTask(FleetTaskType.Strike) { State = (int)FleetTaskState.Strike };
        var fleets = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).OrderBy(f => f.Ref).Take(3)
            .Select(f => new AiFleet(f) { Location = sys, Target = sys }).ToList();
        foreach (AiFleet f in fleets)
        {
            f.BombardClaim = f.DeathStar = true;
            m.FleetsById[f.Fleet.Ref] = f;
            op.Fleets.Add(f);
        }
        return (m, op, task, fleets);
    }

    static Fleet? StrikeFleet(Command? c) => c?.Targets[0].Item1 as Fleet;

    /// <summary>
    /// The strike cursor is a fleet key: each command moves it to the successor; the last fleet's command comes
    /// back done in the same call (cursor none).
    /// </summary>
    [GameFact]
    public void StrikeLastCommandComesDone()
    {
        (WorldModel m, FleetOp op, FleetTask task, List<AiFleet>? f) = StrikeSetup();
        (Command? c, bool done) = FleetOps.Strike(m, op, task, Owner.Empire);
        Assert.Equal((f[0].Fleet, false, f[1].Fleet.Ref), (StrikeFleet(c), done, task.Strike));
        (c, done) = FleetOps.Strike(m, op, task, Owner.Empire);
        Assert.Equal((f[1].Fleet, false, f[2].Fleet.Ref), (StrikeFleet(c), done, task.Strike));
        (c, done) = FleetOps.Strike(m, op, task, Owner.Empire);
        Assert.Equal((f[2].Fleet, true, (uint?)null), (StrikeFleet(c), done, task.Strike));
    }

    /// <summary>
    /// The cursor's fleet leaves between two calls gives the next call restarts at the lowest key.
    /// </summary>
    [GameFact]
    public void StrikeRestartsWhenTheCursorFleetLeaves()
    {
        (WorldModel m, FleetOp op, FleetTask task, List<AiFleet>? f) = StrikeSetup();
        FleetOps.Strike(m, op, task, Owner.Empire);
        op.Fleets.Remove(f[1]);
        (Command? c, bool done) = FleetOps.Strike(m, op, task, Owner.Empire);
        Assert.Equal((f[0].Fleet, false, f[2].Fleet.Ref), (StrikeFleet(c), done, task.Strike));
    }

    /// <summary>
    /// A fleet below the cursor leaves gives no fleet is skipped.
    /// </summary>
    [GameFact]
    public void StrikeSkipsNoFleetWhenAnEarlierOneLeaves()
    {
        (WorldModel m, FleetOp op, FleetTask task, List<AiFleet>? f) = StrikeSetup();
        FleetOps.Strike(m, op, task, Owner.Empire);
        FleetOps.Strike(m, op, task, Owner.Empire);
        op.Fleets.Remove(f[0]);
        (Command? c, bool done) = FleetOps.Strike(m, op, task, Owner.Empire);
        Assert.Equal((f[2].Fleet, true), (StrikeFleet(c), done));
    }
}
