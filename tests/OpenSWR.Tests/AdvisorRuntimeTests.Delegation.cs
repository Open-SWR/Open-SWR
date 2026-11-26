using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Delegation helpers and the delegated planners (Manage Production, Manage Garrisons) with their cycle and save.</summary>
public partial class AdvisorRuntimeTests
{
    static GameState Delegation(Owner side) =>
        NewGame.Create(new GameSettings(side, 1, 0, 0, 532947196), OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));

    static AdvisorModel Model(GameState game, Owner side)
    {
        var m = new AdvisorModel(side) { Rand = _ => 0 };
        m.Update(game);
        return m;
    }

    /// <summary>The command slot asked frame by frame until the record is done (at most one command).</summary>
    static Command? Run(DelegatedPlanner p, GameState game, AdvisorModel m)
    {
        p.Done = false;
        for (int frame = 0; frame < 10; frame++)
        {
            Command? c = p.Step(game, m, 1);
            if (p.Done)
            {
                return c;
            }

            Assert.Null(c);
        }
        throw new InvalidOperationException("the record never finished");
    }

    static int Sq(Sector a, Sector b) => (a.Definition.X - b.Definition.X) * (a.Definition.X - b.Definition.X)
        + (a.Definition.Y - b.Definition.Y) * (a.Definition.Y - b.Definition.Y);

    /// <summary>
    /// System bits (idle producers, HQ), troop need (support 55 gives 2, Uprising x 2) and surplus
    /// (facility need f), sector sums, model totals, cap / dem.
    /// </summary>
    [GameFact]
    public void AdvisorModelRecords()
    {
        GameState game = Delegation(Owner.Alliance);
        AdvisorModel m = Model(game, Owner.Alliance);
        foreach (AdvisorSystem? r in m.Systems.Values.Where(r => r.Own && r.Populated))
        {
            StarSystem s = r.System;
            foreach ((ManufacturingKind kind, Func<AdvisorSystem, bool>? bit, uint family) in new (ManufacturingKind,
                Func<AdvisorSystem, bool>, uint)[] { (ManufacturingKind.Ship, x => x.IdleShipyard, Families.Shipyard),
                (ManufacturingKind.Training, x => x.IdleTraining, Families.TrainingFacility),
                (ManufacturingKind.Construction, x => x.IdleConstruction, Families.ConstructionYard) })
            {
                bool idle = !s.Uprising && !s.Blockade && s.Managers[(int)kind] is { Orders.Count: 0 }
                    && s.Contents.Any(x => Family.Of(x.Type) == family && x.Usable);
                Assert.Equal(idle, bit(r));
            }
            int f = (r[AdvisorValue.Mines] + r[AdvisorValue.Refineries]) / 2 + r[AdvisorValue.ConstructionYards]
                + r[AdvisorValue.Shipyards]
                + r[AdvisorValue.TrainingFacilities];
            Assert.Equal(r[AdvisorValue.Troops] - Math.Max(f, r[AdvisorValue.TroopNeed]), r[AdvisorValue.TroopSurplus]);
            Assert.Equal(r[AdvisorValue.TroopSurplus] < 0, r.TroopShortfall);
        }
        // An idle construction yard.
        Assert.Contains(m.Systems.Values, r => r.IdleConstruction);
        // The HQ.
        Assert.Contains(m.Systems.Values, r => r.Headquarters);
        // Support 55 gives need (69 - 55) div 10 + 1 = 2; Uprising doubles it.
        StarSystem own = m.Systems.Values.First(r => r.Own && r.Populated && r[AdvisorValue.Support] < 100).System;
        own.Support = 55;
        m.Update(game);
        Assert.Equal((55, 2), (m.Systems[own][AdvisorValue.Support], m.Systems[own][AdvisorValue.TroopNeed]));
        own.Uprising = true;
        m.Update(game);
        AdvisorSystem u = m.Systems[own];
        Assert.Equal(4, u[AdvisorValue.TroopNeed]);
        Assert.True(u.Uprising && u.TroopShortfall && u[AdvisorValue.TroopSurplus] < 0);
        // Uprising: no idle producer.
        Assert.False(u.IdleShipyard || u.IdleTraining || u.IdleConstruction);
        foreach (AdvisorSector sec in m.Sectors)
        {
            var mine = sec.Systems.Where(x => x.Own).ToList();
            Assert.Equal((mine.Sum(x => x[AdvisorValue.Mines]), mine.Sum(x => x[AdvisorValue.Refineries]),
                mine.Sum(x => x[AdvisorValue.ConstructionYards])),
                (sec[AdvisorSectorValue.Mines], sec[AdvisorSectorValue.Refineries],
                sec[AdvisorSectorValue.ConstructionYards]));
            Assert.Equal(-mine.Where(x => x.Uprising).Sum(x => x[AdvisorValue.TroopSurplus]),
                sec[AdvisorSectorValue.UprisingShortfall]);
            Assert.Equal(mine.Count > 0, sec.Own);
        }
        Assert.True(u.Sector!.Uprising && u.Sector[AdvisorSectorValue.UprisingShortfall] > 0);
        Assert.Equal((m.Sectors.Sum(x => x[AdvisorSectorValue.Mines]),
            m.Sectors.Sum(x => x[AdvisorSectorValue.Refineries])), (m.Mines, m.Refineries));
        Assert.Equal((game.Sides[Owner.Alliance].MaintenanceCapacity, game.Sides[Owner.Alliance].Demand),
            (m.MaintenanceCapacity, m.MaintenanceDemand));
    }

    /// <summary>
    /// Producer = an idle construction manager, product Mine only while Mines &lt; Refineries (equal gives Refinery),
    /// site = own unblockaded system with free energy (and raw material for a Mine) in the sector nearest the producer;
    /// SetProductionTarget then ProduceFacility count 1; no idle construction manager gives fail without a command.
    /// </summary>
    [GameFact]
    public void ManageProductionPicks()
    {
        GameState game = Delegation(Owner.Alliance);
        foreach (bool mine in new[] { true, false })
        {
            AdvisorModel m = Model(game, Owner.Alliance);
            m.Mines = mine ? m.Refineries - 1 : m.Refineries;
            var p = new ProductionDelegate();
            Command destination = Run(p, game, m)!;
            var manager = (ManufacturingManager)destination.Targets[0].Target;
            var site = (StarSystem)destination.ArgRef!;
            Assert.Equal((CommandType.SetProductionTarget, ManufacturingKind.Construction, 4, 1),
                (destination.Type, manager.Kind, p.Machine, p.Priority));
            Assert.True(m.Systems[manager.System] is { IdleConstruction: true, Own: true });
            AdvisorSystem sr = m.Systems[site];
            Assert.True(sr.Own && sr[AdvisorValue.FreeEnergy] > 0 && (!mine || sr[AdvisorValue.FreeRaw] > 0)
                && !sr.Blockade);
            Assert.True(Orders.Validate(game, destination).Success);
            int near = m.Sectors.Where(x => x.FreeEnergy && (!mine || x.FreeRaw))
                .Min(x => Sq(x.Sector, manager.System.Sector));
            Assert.Equal(near, Sq(site.Sector, manager.System.Sector));
            Command build = Run(p, game, m)!;
            Assert.Equal((CommandType.ProduceFacility, (GameObject)manager, mine ? Refs.Mine : Refs.Refinery, 1u, 0),
                (build.Type, build.Targets[0].Target, build.Fields[0], build.Fields[1], p.Machine));
            Assert.True(Orders.Validate(game, build).Success);
        }
        foreach (ManufacturingManager mm in game.Systems.Select(s =>
            s.Managers[(int)ManufacturingKind.Construction]).OfType<ManufacturingManager>())
        {
            mm.Orders.Add(new GameObject(Refs.Mine, Owner.Alliance, game.NextId()));
        }

        var busy = new ProductionDelegate();
        Assert.Null(Run(busy, game, Model(game, Owner.Alliance)));
        Assert.Equal(0, busy.Machine);
    }

    /// <summary>
    /// Uprising systems first; producer = an idle training manager; strongest defence troops (cheapest maintenance for
    /// an Uprising target); SetProductionTarget then ProduceTroop count 1; no free maintenance gives fail without a
    /// command.
    /// </summary>
    [GameFact]
    public void ManageGarrisonsPicks()
    {
        GameState game = Delegation(Owner.Alliance);
        var catalogue = new OpenSWR.Sim.Ai.Catalogue(game.Definitions);
        var classes = OpenSWR.Sim.Research.Buildable(game, Owner.Alliance, Families.TrainingFacility).Select(r =>
            catalogue[r.Common.Ref]).OfType<OpenSWR.Sim.Ai.Product>()
            .Where(x => x.DefenseTroop).ToList();
        Assert.NotEmpty(classes);
        foreach (bool uprising in new[] { false, true })
        {
            AdvisorModel m = Model(game, Owner.Alliance);
            var shortOf = m.Systems.Values.Where(r => r.TroopShortfall && r.Own && !r.Blockade).ToList();
            Assert.NotEmpty(shortOf);
            StarSystem? expected = null;
            if (uprising)
            {
                expected = shortOf.Last().System;
                expected.Uprising = true;
                m.Update(game);
            }
            var p = new GarrisonDelegate();
            Command destination = Run(p, game, m)!;
            var manager = (ManufacturingManager)destination.Targets[0].Target;
            var target = (StarSystem)destination.ArgRef!;
            Assert.Equal((CommandType.SetProductionTarget, ManufacturingKind.Training, 5, 1),
                (destination.Type, manager.Kind, p.Machine, p.Priority));
            Assert.True(m.Systems[manager.System] is { IdleTraining: true, Own: true });
            Assert.True(m.Systems[target] is { TroopShortfall: true, Own: true });
            if (expected is not null)
            {
                Assert.Same(expected, target);
            }

            Command build = Run(p, game, m)!;
            Assert.Equal((CommandType.ProduceTroop, (GameObject)manager, 1u, 0),
                (build.Type, build.Targets[0].Target, build.Fields[1], p.Machine));
            Product product = catalogue[build.Fields[0]]!;
            if (uprising)
            {
                // Cheapest.
                Assert.Equal(classes.Min(x => x.MaintenanceCost), product.MaintenanceCost);
            }
            else
            {
                // Strongest.
                Assert.Equal(classes.Max(x => x.DefenseStrength), product.DefenseStrength);
            }

            Assert.True(Orders.Validate(game, destination).Success);
            Assert.True(Orders.Validate(game, build).Success);
            // A loaded game keeps the target as the system itself (Advisor.LoadedKey): state 3 still reads its record
            // (audit 2026-10-26 #14) (the install has one class, so only the no-record branch's rand(1) tells them
            // apart).
            var loaded = new GarrisonDelegate { Machine = 3, Target = target, Producer = manager };
            int draws = 0;
            m.Rand = _ => { draws++; return 0; };
            Run(loaded, game, m);
            Assert.Equal(build.Fields[0], Run(loaded, game, m)!.Fields[0]);
            Assert.Equal(0, draws);
            m.Rand = _ => 0;
            if (expected is not null)
            {
                expected.Uprising = false;
            }
        }
        // No free maintenance.
        game.Sides[Owner.Alliance].Demand = game.Sides[Owner.Alliance].MaintenanceCapacity;
        var none = new GarrisonDelegate();
        Assert.Null(Run(none, game, Model(game, Owner.Alliance)));
        Assert.Equal((0, 0), (none.Machine, none.Count));
    }

    /// <summary>
    /// SetReserved toggles Reserved over the selection (any reserved gives clear all, else set all); a reserved
    /// construction manager is no delegated producer (model ReservedConstruction): with the only idle one reserved
    /// planner Production fails without a command; SetReserved again clears it. Validation: the production manager
    /// checks (foreign Refusal.NotOwner); the field survives save gives load.
    /// </summary>
    [GameFact]
    public void ReservedManagerIsSkipped()
    {
        GameState game = Delegation(Owner.Alliance);
        static OrderResult Exec(GameState g, Command c)
        {
            OrderResult r = Orders.Execute(g, c);
            while (g.Clock.DispatchOne(g))
            { }
            return r;
        }
        var yards = game.Systems.Select(s =>
            s.Managers[(int)ManufacturingKind.Construction]).OfType<ManufacturingManager>()
            .Where(m => m.Owner == Owner.Alliance && m.Existing).ToList();
        var producer = (ManufacturingManager)Run(new ProductionDelegate(), game,
            Model(game, Owner.Alliance))!.Targets[0].Target;
        foreach (ManufacturingManager? mm in yards.Where(m => m != producer))
        {
            mm.Orders.Add(new GameObject(Refs.Mine, Owner.Alliance, game.NextId()));
        }

        // The only idle one.
        Assert.Same(producer, Run(new ProductionDelegate(), game, Model(game, Owner.Alliance))!.Targets[0].Target);
        // A training or ship manager.
        ManufacturingManager other = game.Systems.SelectMany(s => s.Managers).OfType<ManufacturingManager>().First(m =>
            m != producer && m.Owner == Owner.Alliance && Economy.Members(m).Count > 0);
        Command Reserve(params ManufacturingManager[] ms) =>
            new(CommandType.SetReserved,
            Owner.Alliance)
            { Targets = [.. ms.Select(m => ((GameObject)m, GroupMode.Object))] };
        Assert.Equal(Refusal.NotOwner,
            Orders.Validate(game,
            new Command(CommandType.SetReserved, Owner.Empire) { Targets = [(producer, GroupMode.Object)] }));
        Assert.True(Exec(game, Reserve(producer)).Success);
        Assert.True(producer.Reserved);
        AdvisorModel m = Model(game, Owner.Alliance);
        Assert.True(m.Systems[producer.System].ReservedConstruction);
        var p = new ProductionDelegate();
        Assert.Null(Run(p, game, m));
        Assert.Equal(0, p.Machine);
        // Save gives load keeps it.
        using (var stream = new MemoryStream())
        {
            SaveGame.Save(game, stream);
            stream.Position = 0;
            GameState loaded = SaveGame.Load(stream, game.Definitions);
            Assert.True(loaded.Systems[game.Systems.IndexOf(producer.System)].Managers[
                (int)ManufacturingKind.Construction]!.Reserved);
        }
        // A selection with one reserved manager clears all; none reserved sets all.
        Assert.True(Exec(game, Reserve(other, producer)).Success);
        Assert.False(producer.Reserved || other.Reserved);
        Assert.True(Exec(game, Reserve(other, producer)).Success);
        Assert.True(producer.Reserved && other.Reserved);
        Assert.True(Exec(game, Reserve(producer)).Success);
        Assert.False(producer.Reserved);
        Assert.Same(producer, Run(new ProductionDelegate(), game, Model(game, Owner.Alliance))!.Targets[0].Target);
    }

    /// <summary>
    /// The cycle: the SetProductionTarget goes out through the human's outbox, runs in the next tick's stage 3, and
    /// that tick's cycle sends the Build (its record has the higher priority); a refused SetProductionTarget resets the
    /// machine and the priority; 5 delegated commands per day (the record stays current, DayDue resets); a record
    /// turned off issues nothing.
    /// </summary>
    [GameFact]
    public void DelegationCycle()
    {
        GameState game = Delegation(Owner.Alliance);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { Rand = _ => 0 };
        Advisor a = human.Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false,
            rand: _ => 0);
        game.Controllers[Owner.Alliance] = human;
        game.Sides[Owner.Alliance].Speed = Clock.TicksForSpeed(3);
        game.Clock.CommandTrace = [];
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        game.Clock.Step(game);
        // Nothing enabled.
        Assert.DoesNotContain(human.Outbox, c => c.Type != CommandType.TickToken);
        a.Toggle(278);
        game.Clock.Step(game);
        Command destination = Assert.Single(human.Outbox, c => c.Type != CommandType.TickToken);
        Assert.Equal((CommandType.SetProductionTarget, 1, 1),
            (destination.Type, a.Issued, a.Planners[Advisor.Production].Priority));
        game.Clock.Step(game);
        // Executed in stage 3.
        Assert.Contains(game.Clock.CommandTrace, c => c == destination && c.Serial != 0);
        Command build = Assert.Single(human.Outbox, c => c.Type != CommandType.TickToken);
        Assert.Equal((CommandType.ProduceFacility, destination.Targets[0].Target, 2),
            (build.Type, build.Targets[0].Target, a.Issued));
        Assert.True(destination.Sequence < build.Sequence);
        game.Clock.Step(game);
        Assert.Contains(game.Clock.CommandTrace, c => c == build && c.Serial != 0);
        var yard = (ManufacturingManager)build.Targets[0].Target;
        Assert.Single(yard.Orders);
        Assert.Same(destination.ArgRef, yard.TargetKey);

        // A refused SetProductionTarget: the site turns foreign before the command is asked for
        // (Refusal.DestinationOtherOwner) gives the failure slot.
        DelegatedPlanner p = a.Planners[Advisor.Production];
        yard.Orders.Clear();
        AdvisorModel m = Model(game, Owner.Alliance);
        p.Done = false;
        while (p.Machine != 3)
        {
            Assert.Null(p.Step(game, m, 1));
        }

        StarSystem site = ((AdvisorSystem)p.Target!).System;
        Owner owner = site.Owner;
        site.Owner = Owner.Empire;
        int issued = a.Issued;
        int queued = human.Outbox.Count;
        a.Delegate(game, human);
        Assert.Equal((0, 0, issued, queued), (p.Machine, p.Priority, a.Issued, human.Outbox.Count));
        site.Owner = owner;

        // The budget used up: no command, the record stays current; DayDue resets the count.
        a.Issued = Advisor.DailyBudget;
        a.Delegate(game, human);
        Assert.Equal((Advisor.Production, queued), (a.Current, human.Outbox.Count));
        a.DayDue();
        a.Delegate(game, human);
        Assert.Equal((CommandType.SetProductionTarget, 1, queued + 1),
            (human.Outbox[^1].Type, a.Issued, human.Outbox.Count));
        // Turned off between the SetProductionTarget and the Build: nothing is issued; not the current record, so its
        // machine, keys and priority wait; turned on again it is the urgent pick and sends the pending Build.
        a.Toggle(278);
        a.Delegate(game, human);
        Assert.Equal((queued + 1, 4, 1), (human.Outbox.Count, p.Machine, p.Priority));
        // Its SetProductionTarget executed meanwhile (stage 3).
        ((ManufacturingManager)p.Producer!).TargetKey = ((AdvisorSystem)p.Target!).System;
        a.Toggle(278);
        a.Delegate(game, human);
        Assert.Equal((CommandType.ProduceFacility, queued + 2, 0, 0),
            (human.Outbox[^1].Type, human.Outbox.Count, p.Machine, p.Priority));
    }

    /// <summary>
    /// Both toggles on: the issue phase zeroes the asked record's priority, so after each SetProductionTarget + Build
    /// pair the round-robin pick moves to the other planner (Production and Garrisons alternate).
    /// </summary>
    [GameFact]
    public void DelegationAlternatesWithBothToggles()
    {
        GameState game = Delegation(Owner.Alliance);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { Rand = _ => 0 };
        Advisor a = human.Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false,
            rand: _ => 0);
        game.Controllers[Owner.Alliance] = human;
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        a.Toggle(278);
        a.Toggle(277);
        var sent = new List<CommandType>();
        for (int i = 0; i < 8; i++)
        {
            // Keep the budget out of the way.
            a.DayDue();
            int before = human.Outbox.Count;
            a.Delegate(game, human);
            // One command per cycle.
            Assert.Equal(before + 1, human.Outbox.Count);
            sent.Add(human.Outbox[^1].Type);
        }
        CommandType first = sent[0] == CommandType.SetProductionTarget && sent[1] == CommandType.ProduceFacility
            ? CommandType.ProduceFacility : CommandType.ProduceTroop, second = first == CommandType.ProduceFacility
            ? CommandType.ProduceTroop : CommandType.ProduceFacility;
        Assert.Equal([CommandType.SetProductionTarget, first, CommandType.SetProductionTarget, second,
            CommandType.SetProductionTarget, first, CommandType.SetProductionTarget, second], sent);
    }

    /// <summary>
    /// The planners' fields ride in the advisor entry; save gives load gives save byte-equal; the Build follows after
    /// the load.
    /// </summary>
    [GameFact]
    public void DelegationSaveRoundTrip()
    {
        var definitions = OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path);
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), definitions);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance)
        {
            Rand = _ => 0,
            Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false, rand: _ => 0)
        };
        game.Controllers[Owner.Alliance] = human;
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        human.Advisor.Toggle(277);
        // The SetProductionTarget decided.
        game.Clock.Step(game);
        DelegatedPlanner p = human.Advisor.Planners[Advisor.Garrisons];
        Assert.Equal(5, p.Machine);
        static byte[] Save(GameState g)
        { using var s = new MemoryStream(); SaveGame.Save(g, s); return s.ToArray(); }
        static string Text(byte[] b) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        byte[] bytes = Save(game);
        GameState loaded = SaveGame.Load(new MemoryStream(bytes), definitions);
        Assert.Equal(Text(bytes), Text(Save(loaded)));
        var lh = (OpenSWR.Sim.Ai.HumanController)loaded.Controllers[Owner.Alliance];
        Advisor a = lh.Advisor!;
        a.Rand = _ => 0;
        DelegatedPlanner q = a.Planners[Advisor.Garrisons];
        Assert.Equal((p.Machine, p.Priority, p.Count, p.Product, human.Advisor.Issued),
            (q.Machine, q.Priority, q.Count, q.Product, a.Issued));
        OpenSWR.Sim.Ai.Controller.StartGame(loaded);
        loaded.Clock.Step(loaded);
        Command build = lh.Outbox.Single(c => c.Type == CommandType.ProduceTroop);
        Assert.Equal(((GameObject)p.Producer!).Ref, build.Targets[0].Target.Ref);
    }
}
