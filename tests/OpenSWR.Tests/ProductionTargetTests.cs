using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Target (the target command), owner change cancels the queue, destinations and Blockade, lost destinations.
/// </summary>
public class ProductionTargetTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static uint ShipType =>
        Definitions.CapitalShips.First(r => r.Empire != 0 && Family.Of(r.Common.Ref) < Families.DeathStar).Common.Ref;
    static uint FighterType => Definitions.Fighters.First(r => r.Empire != 0).Common.Ref;

    /// <summary>
    /// Empire game; a shipyard manager with members in a system that is neither Coruscant nor an HQ, and a second own
    /// system.
    /// </summary>
    static (GameState Game, StarSystem Home, StarSystem Other, ManufacturingManager Yard) Setup()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 401859171), Definitions);
        game.Sides[Owner.Empire].MaintenanceCapacity += 100_000;
        bool Plain(StarSystem s) => s.Type != Refs.Coruscant && s != game.HeadquartersSystem && !s.Blockade;
        StarSystem home = game.SystemsOf(Owner.Empire).First(s => Plain(s)
            && Economy.Members(s.Managers[(int)ManufacturingKind.Ship]).Count > 0);
        StarSystem other = game.SystemsOf(Owner.Empire).First(s => s != home && Plain(s));
        return (game, home, other, home.Managers[(int)ManufacturingKind.Ship]);
    }

    /// <summary>Owner change through the control: no troops left, Alliance support 100.</summary>
    static void ToAlliance(GameState game, StarSystem s)
    {
        foreach (GameObject troop in s.Contents.Where(o => Family.IsTroop(o.Type)).ToList())
        {
            troop.Remove();
        }

        s.Populated = true;
        Systems.SetSupport(game, s, 100);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal(Owner.Alliance, s.Owner);
    }

    static OrderResult Run(GameState game, Command c)
    {
        OrderResult r = Orders.Execute(game, c);
        while (game.Clock.DispatchOne(game))
        { }
        return r;
    }

    static OrderResult Target(GameState game, ManufacturingManager m, GameObject d) =>
        Run(game, new Command(CommandType.SetProductionTarget, Owner.Empire)
        {
            Targets = [(m, GroupMode.Object)],
            ArgRef = d
        });

    static OrderResult Order(GameState game, ManufacturingManager m, uint product,
        CommandType type = CommandType.ProduceShip) =>
        Run(game, new Command(type, Owner.Empire) { Targets = [(m, GroupMode.Object)], Fields = [product, 1] });

    /// <summary>
    /// Fighters ordered into a carrier fleet are created inside its carrier at order time, so the fleet's free fighter
    /// room already counts the queue (the AI subtracts only the fighters ordered in its current decision).
    /// </summary>
    [GameFact]
    public void QueuedFightersFillTheCarrierRoom()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        uint carrierType = Definitions.CapitalShips
            .First(r => r.Empire != 0 && r.FighterCapacity > 0 && Family.Of(r.Common.Ref) < Families.DeathStar)
            .Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, home, completed: true);
        GameObject carrier = Objects.Create(game, carrierType, Owner.Empire, fleet, completed: true);
        int room = AiQueries.FighterRoom(game, fleet);
        Assert.True(room > 0);
        Assert.True(Target(game, m, fleet).Success);
        Assert.True(Order(game, m, FighterType).Success);
        GameObject queued = Assert.Single(m.Orders);
        Assert.Same(carrier, queued.Container);
        Assert.Equal(room - 1, AiQueries.FighterRoom(game, fleet));
    }

    /// <summary>
    /// Over a non-empty queue each queued unit is placed by the solver and moved at once (no travel, points kept).
    /// The ship made the reserve placeholder real at order time. Emptied, it is destroyed (destroyed reason Scrapped).
    /// </summary>
    [GameFact]
    public void TargetMovesTheQueueWithoutTravel()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Order(game, m, ShipType).Success);
        GameObject unit = Assert.Single(m.Orders);
        Fleet reserve = Assert.IsType<Fleet>(unit.Container);
        Assert.Same(home, reserve.Container);
        Assert.Equal((true, true, true, true, false),
            (reserve.Reserve, reserve.Real, reserve.Existing, reserve.Completed, reserve.Usable));
        m.Overflow = 7;
        (int CompletedPoints, int Overflow) points = (m.CompletedPoints, m.Overflow);

        Assert.True(Target(game, m, other).Success);
        Assert.Same(other, m.TargetKey);
        Assert.Same(unit, Assert.Single(m.Orders));
        Fleet into = Assert.IsType<Fleet>(unit.Container);
        Assert.Equal((other, true), ((GameObject?)into.Container, into.Reserve));
        Assert.False(unit.EnrouteActive || unit.HyperdriveActive);
        Assert.Equal(points, (m.CompletedPoints, m.Overflow));
        Assert.Equal((true, DestroyedReason.Scrapped), (reserve.Destroyed, reserve.DestroyedReason));
    }

    /// <summary>
    /// With a TargetKey of another owner only capital ships [family 20, family 28) may be ordered. Fighters give
    /// (DestinationRefused).
    /// </summary>
    [GameFact]
    public void FighterRefusedWithForeignTargetKey()
    {
        (GameState game, StarSystem _, StarSystem _, ManufacturingManager? m) = Setup();
        StarSystem neutral = game.SystemsOf(Owner.Neutral).First(s => !s.Blockade);
        // Shipyard, empty queue: no owner test.
        Assert.True(Target(game, m, neutral).Success);
        Assert.Equal(Refusal.DestinationRefused, Order(game, m, FighterType));
        Assert.True(Order(game, m, ShipType).Success);
        // The side's reserve placeholder there.
        Assert.Same(neutral, m.Orders.Single().Container!.Container);
    }

    /// <summary>
    /// Validation: owner rule over queued non-capital-ship units. Construction: (DestinationOtherOwner), (NotInSystem).
    /// Null gives (NoDestination).
    /// </summary>
    [GameFact]
    public void TargetValidation()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        StarSystem neutral = game.SystemsOf(Owner.Neutral).First(s => !s.Blockade);
        Assert.True(Order(game, m, FighterType).Success);
        Assert.Equal(Refusal.DestinationRefused, Target(game, m, neutral));
        Assert.Equal(Refusal.NoDestination, Target(game, m, null!));
        ManufacturingManager construction = home.Managers[(int)ManufacturingKind.Construction];
        Assert.Equal(Refusal.DestinationOtherOwner, Target(game, construction, neutral));
        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).First(f => f.Owner == Owner.Empire
            && f.Usable);
        Assert.Equal(Refusal.NotInSystem, Target(game, construction, fleet));
    }

    /// <summary>
    /// The producing system's owner change cancels the whole queue (reason ProductionCancelled, no refund), wherever
    /// the units sit. The emptied queue resets TargetKey to the own system. The emptied reserve fleet is destroyed
    /// (destroyed reason Scrapped) and the reserve is re-created.
    /// </summary>
    [GameFact]
    public void OwnerChangeCancelsTheQueue()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Target(game, m, other).Success);
        Assert.True(Order(game, m, ShipType).Success);
        GameObject unit = m.Orders.Single();
        var reserve = (Fleet)unit.Container!;
        int stock = game.Sides[Owner.Empire].RefinedStock;
        var log = new Messages(game, Owner.Empire, c => $"#{c.StringId}");
        var newOwner = new Messages(game, Owner.Alliance, c => $"#{c.StringId}");
        Assert.Equal((true, false, 1),
            (Knowledge.IsLive(m, Owner.Empire), Knowledge.IsLive(m, Owner.Alliance),
            Knowledge.QueueCount(game, m, Owner.Empire)));

        ToAlliance(game, home);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal(Owner.Alliance, home.Owner);
        Assert.Equal((true, DestroyedReason.ProductionCancelled), (unit.Destroyed, unit.DestroyedReason));
        Assert.Empty(m.Orders);
        Assert.Same(home, m.TargetKey);
        Assert.Equal(stock, game.Sides[Owner.Empire].RefinedStock);
        Assert.Equal((true, DestroyedReason.Scrapped), (reserve.Destroyed, reserve.DestroyedReason));
        Assert.Single(other.Contents.OfType<Fleet>(), f => f.Owner == Owner.Empire && f.Reserve && !f.Destroyed);
        // Manager views: live <=> owner = side. The old owner's frozen view takes the values at the owner-change
        // message (after the cancel: count 0, TargetKey reset). "Idle on {1}" only for the new owner (old owner: none).
        Assert.Equal((false, true), (Knowledge.IsLive(m, Owner.Empire), Knowledge.IsLive(m, Owner.Alliance)));
        Assert.Equal((home, 0), (Knowledge.TargetKey(m, Owner.Empire), Knowledge.QueueCount(game, m, Owner.Empire)));
        Assert.DoesNotContain(log.Update(), x => x.Type == MessageType.QueueEmpty);
        Assert.Equal(home.Ref, Assert.Single(newOwner.Update(), x => x.Type == MessageType.QueueEmpty).Subject);
    }

    /// <summary>
    /// Issue #6: the manufacturing window lists another side's managers. Their rows read the frozen view, which a
    /// mode-10 update (espionage) fully refreshes (queue count and TargetKey). Commands stay own-only.
    /// </summary>
    [GameFact]
    public void EnemyManagersShowTheirLastKnownState()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Target(game, m, other).Success);
        Assert.True(Order(game, m, ShipType).Success);
        Assert.Contains(m, ScreenViews.ManagerRows(home));
        Assert.Empty(ScreenViews.Managers(home, Owner.Alliance));
        Assert.Equal(0, Knowledge.QueueCount(game, m, Owner.Alliance));
        // No manager range: nothing.
        Knowledge.Update(game, home, KnowledgeMode.Ground, Owner.Alliance);
        Assert.Equal(0, Knowledge.QueueCount(game, m, Owner.Alliance));
        Knowledge.Update(game, home, KnowledgeMode.Everything, Owner.Alliance);
        Assert.Equal((1, other),
            (Knowledge.QueueCount(game, m, Owner.Alliance), Knowledge.TargetKey(m, Owner.Alliance)));
        // The frozen manager view survives save gives load gives save.
        using (var first = new MemoryStream())
        {
            SaveGame.Save(game, first);
            GameState loaded = SaveGame.Load(new MemoryStream(first.ToArray()), Definitions);
            ManufacturingManager lm = loaded.Systems.Single(s =>
                s.Key == home.Key).Managers[(int)ManufacturingKind.Ship]!;
            Assert.Equal((1, other.Key),
                (Knowledge.QueueCount(loaded, lm, Owner.Alliance), Knowledge.TargetKey(lm, Owner.Alliance)!.Key));
            using var second = new MemoryStream();
            SaveGame.Save(loaded, second);
            Assert.Equal(first.ToArray(), second.ToArray());
        }
        Assert.False(Orders.Validate(game,
            new Command(CommandType.SetProductionTarget, Owner.Alliance)
            {
                Targets = [(m, GroupMode.Object)],
                ArgRef = home
            }).Success);
        Assert.False(Orders.Validate(game,
            new Command(CommandType.ProduceShip, Owner.Alliance)
            {
                Targets = [(m, GroupMode.Object)],
                Fields = [ShipType, 1]
            }).Success);
    }

    /// <summary>
    /// After an owner change the new owner gets "Idle on {1}" when its frozen view count or the real count was not 0
    /// before (here only a stale frozen count). An owner change to 3 gives nobody the message.
    /// </summary>
    [GameFact]
    public void IdleAfterAnyOwnerChange()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        m.Orders.Add(new GameObject(SdRef.Make(Families.CapitalShip, 1), Owner.Empire, game.NextId()));
        // A frozen Alliance view seen with a queue (e.g. by espionage).
        Knowledge.Refresh(game, m, Owner.Alliance);
        m.Orders.Clear();
        Assert.Equal((1, 0),
            (Knowledge.QueueCount(game, m, Owner.Alliance), Knowledge.QueueCount(game, m, Owner.Empire)));
        var empire = new Messages(game, Owner.Empire, c => $"#{c.StringId}");
        var alliance = new Messages(game, Owner.Alliance, c => $"#{c.StringId}");
        ToAlliance(game, home);
        Assert.DoesNotContain(empire.Update(), x => x.Type == MessageType.QueueEmpty);
        Assert.Equal(home.Ref, Assert.Single(alliance.Update(), x => x.Type == MessageType.QueueEmpty).Subject);

        (game, home, _, m) = Setup();
        Assert.True(Order(game, m, ShipType).Success);
        empire = new Messages(game, Owner.Empire, c => $"#{c.StringId}");
        alliance = new Messages(game, Owner.Alliance, c => $"#{c.StringId}");
        foreach (GameObject troop in home.Contents.Where(o => Family.IsTroop(o.Type)).ToList())
        {
            troop.Remove();
        }

        // The Populated path: support control 3, no troops gives a neutral owner.
        home.Populated = false;
        Systems.StoreControl(game, home, Systems.Control(game, home));
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal((Owner.Neutral, 0), (home.Owner, m.Orders.Count));
        Assert.DoesNotContain(empire.Update(), x => x.Type == MessageType.QueueEmpty);
        Assert.DoesNotContain(alliance.Update(), x => x.Type == MessageType.QueueEmpty);
    }

    /// <summary>
    /// Destination owner change: the queued unit autoroutes, the builder's system first. It is moved without travel and
    /// stays in the queue.
    /// </summary>
    [GameFact]
    public void UnfinishedUnitAutoroutesToTheBuilder()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Target(game, m, other).Success);
        Assert.True(Order(game, m, FighterType).Success);
        GameObject unit = m.Orders.Single();
        Assert.Same(other, unit.Container);

        ToAlliance(game, other);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.False(unit.Destroyed);
        Assert.Same(home, unit.Container);
        Assert.False(unit.EnrouteActive);
        Assert.Same(unit, Assert.Single(m.Orders));
    }

    /// <summary>
    /// Placements under the build and target commands into a blockaded system are refused. Facilities fail. Troops /
    /// fighters fall through to own capital ships with room. Capital ships still go to the reserve placeholder.
    /// </summary>
    [GameFact]
    public void BlockadeRefusesPlacement()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager _) = Setup();
        home.Blockade = true;
        Assert.Null(Fleets.Place(game, home, Refs.Mine, Owner.Empire, CommandType.ProduceFacility));
        Assert.True(((Fleet)Fleets.Place(game, home, ShipType, Owner.Empire, CommandType.ProduceShip)!).Reserve);
        // Has a Construction Yard.
        StarSystem coruscant = game.Known.Coruscant!;
        ManufacturingManager construction = coruscant.Managers[(int)ManufacturingKind.Construction];
        coruscant.Blockade = true;
        Assert.Equal(Refusal.Blockaded, Order(game, construction, Refs.Mine, CommandType.ProduceFacility));
        coruscant.Blockade = false;
        Assert.True(Order(game, construction, Refs.Mine, CommandType.ProduceFacility).Success);

        uint carrier = Definitions.CapitalShips.First(r => r.Empire != 0 && Family.Of(r.Common.Ref) < Families.DeathStar
            && Definitions.Resolve(r.Common.Ref)!.Get(SdField.FighterCapacity) > 0).Common.Ref;
        Fleet fleet = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        fleet.Add(new GameObject(carrier, Owner.Empire, game.NextId()));
        GameObject aboard = Fleets.Place(game, home, FighterType, Owner.Empire, CommandType.ProduceShip)!;
        Assert.True(Family.IsCapitalShip(aboard.Type) && aboard.Container is Fleet { Usable: true } f
            && f.Container == home);
        home.Blockade = false;
        Assert.Same(home, Fleets.Place(game, home, FighterType, Owner.Empire, CommandType.ProduceShip));
    }
    static uint Hull(int fighters, int troops) =>
        Definitions.CapitalShips.First(r => r.Empire != 0 && Family.Of(r.Common.Ref) < Families.DeathStar
        && Definitions.Resolve(r.Common.Ref)!.Get(SdField.FighterCapacity) == fighters
        && (troops < 0 || Definitions.Resolve(r.Common.Ref)!.Get(SdField.TroopCapacity) == troops)).Common.Ref;

    /// <summary>
    /// Placement errors: no valid container gives the TargetKey's own error. The solver failing gives (1, 1).
    /// </summary>
    [GameFact]
    public void PlacementErrorsAreTheTargetKeys()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        StarSystem coruscant = game.Known.Coruscant!;
        ManufacturingManager construction = coruscant.Managers[(int)ManufacturingKind.Construction];
        int facilities = coruscant.Contents.Count(o => o.Existing && Family.IsFacility(o.Type));
        coruscant.Energy = facilities;
        Assert.Equal(Refusal.NoEnergy, Order(game, construction, Refs.Mine, CommandType.ProduceFacility));
        coruscant.Energy = facilities + 5;
        coruscant.RawMaterials = coruscant.Contents.Count(o => o.Existing && Family.Of(o.Type) == Families.Mine);
        Assert.Equal(Refusal.NoRawMaterials, Order(game, construction, Refs.Mine, CommandType.ProduceFacility));

        // A capital ship without hangar / barracks as TargetKey: (20, 1) for fighters, (20, 2) for troops. For its
        // fleet, the full Usable own ship's (20, 1) replaces the fleet's acceptance error (WrongDestinationKind).
        Fleet fleet = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        GameObject ship = fleet.Add(new GameObject(Hull(0, 0), Owner.Empire, game.NextId()));
        Assert.True(Target(game, m, ship).Success);
        Assert.Equal(Refusal.NoFighterRoom, Order(game, m, FighterType));
        Fleets.Place(game, ship, Refs.EmpireArmy, Owner.Empire, CommandType.ProduceTroop, out OrderResult troops);
        Assert.Equal(Refusal.NoTroopRoom, troops);
        Assert.True(Target(game, m, fleet).Success);
        Assert.True(ship.Usable && fleet.Usable);
        Assert.Equal(Refusal.NoFighterRoom, Order(game, m, FighterType));
        Fleets.Place(game, ship, ShipType, Owner.Empire, CommandType.ProduceShip, out OrderResult shipInShip);
        Assert.Equal(Refusal.WrongDestinationKind, shipInShip);
        GameObject troop = home.Contents.First(o => Family.IsTroop(o.Type));
        Assert.Null(Fleets.Place(game, troop, FighterType, Owner.Empire, CommandType.ProduceShip,
            out OrderResult solver));
        Assert.Equal(Refusal.WrongClass, solver);
    }

    /// <summary>
    /// A placeholder is refused (DestinationNotCompleted) over an empty queue, but takes a queued ship (solver
    /// exemption).
    /// </summary>
    [GameFact]
    public void PlaceholderDestination()
    {
        (GameState game, StarSystem _, StarSystem other, ManufacturingManager? m) = Setup();
        Fleet placeholder = other.Contents.OfType<Fleet>().First(f => f.Owner == Owner.Empire && f.Reserve);
        Assert.False(placeholder.Completed);
        Assert.Equal(Refusal.DestinationNotCompleted, Target(game, m, placeholder));
        Assert.True(Order(game, m, ShipType).Success);
        Assert.True(Target(game, m, placeholder).Success);
        Assert.Same(placeholder, m.Orders.Single().Container);
    }

    /// <summary>
    /// Owner change or destruction of the target resets the TargetKey of managers with an
    /// empty queue to their own system. A manager with a queue keeps it.
    /// </summary>
    [GameFact]
    public void TargetKeyResetsWhenTheTargetIsLost()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Target(game, m, other).Success);
        ToAlliance(game, other);
        Assert.Same(home, m.TargetKey);

        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).First(f => f.Owner == Owner.Empire
            && f.Usable);
        Assert.True(Target(game, m, fleet).Success);
        Objects.Destroy(game, fleet, DestroyedReason.Scrapped);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Same(home, m.TargetKey);

        StarSystem neutral = game.SystemsOf(Owner.Neutral).First(s => !s.Blockade);
        Assert.True(Target(game, m, neutral).Success);
        // Recomputed by the side totals above.
        game.Sides[Owner.Empire].MaintenanceCapacity += 100_000;
        Assert.True(Order(game, m, ShipType).Success);
        ToAlliance(game, neutral);
        Assert.Same(neutral, m.TargetKey);
    }

    /// <summary>
    /// Manager Existing hook: a destroyed manager cancels its queue (reason ProductionCancelled) and is neutral.
    /// </summary>
    [GameFact]
    public void DestroyedManagerCancelsItsQueue()
    {
        (GameState game, StarSystem _, StarSystem other, ManufacturingManager? m) = Setup();
        Assert.True(Target(game, m, other).Success);
        Assert.True(Order(game, m, ShipType).Success);
        GameObject unit = m.Orders.Single();
        Objects.Destroy(game, m, DestroyedReason.Other);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal((true, DestroyedReason.ProductionCancelled), (unit.Destroyed, unit.DestroyedReason));
        Assert.Empty(m.Orders);
        Assert.Equal(Owner.Neutral, m.Owner);
    }
    /// <summary>
    /// Placement error priority: acceptance (destroyed, owner, then Blockade) before capacity. The Death Star limit
    /// (system family, 3) is a second-record capacity error, reported only without acceptance or first-record capacity
    /// errors.
    /// </summary>
    [GameFact]
    public void PlacementErrorPriority()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        OrderResult Error(GameObject at, uint type, CommandType command, GameObject? unit = null)
        {
            Fleets.Place(game, at, type, Owner.Empire, command, out OrderResult e, unit: unit);
            return e;
        }
        StarSystem neutral = game.SystemsOf(Owner.Neutral).First(x => !x.Blockade);
        neutral.Blockade = true;
        Assert.Equal(Refusal.DestinationOtherOwner, Error(neutral, Refs.Mine, CommandType.ProduceFacility));
        neutral.Destroyed = true;
        Assert.Equal(Refusal.NoDestination, Error(neutral, Refs.Mine, CommandType.ProduceFacility));
        home.Blockade = true;
        home.Energy = 0;
        Assert.Equal(Refusal.Blockaded, Error(home, Refs.Mine, CommandType.ProduceFacility));
        home.Blockade = false;
        Assert.Equal(Refusal.NoEnergy, Error(home, Refs.Mine, CommandType.ProduceFacility));

        uint deathStar = Definitions.CapitalShips.First(r => Family.Of(r.Common.Ref) is >= Families.DeathStar
            and < Families.Fighter).Common.Ref;
        Fleet here = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        Objects.Create(game, deathStar, Owner.Empire, here, completed: true);
        Fleet other = game.Systems.First(x =>
            x != home).Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        Objects.Create(game, deathStar, Owner.Empire, other, completed: true);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.Equal(Refusal.DeathStarLimit, Error(home, other.Type, CommandType.MoveObject, other));
        home.Blockade = true;
        // A fleet under the move-object command ignores Blockade.
        Assert.Equal(Refusal.DeathStarLimit, Error(home, other.Type, CommandType.MoveObject, other));
        Assert.Equal(Refusal.Blockaded, Error(home, other.Type, CommandType.CreateFleet, other));

        // Build and target commands: a TargetKey that no longer resolves (Destroyed; kept by a manager with a queue)
        // gives (NoDestination).
        home.Blockade = false;
        Assert.True(Target(game, m, here).Success);
        // Recomputed since Setup.
        game.Sides[Owner.Empire].MaintenanceCapacity += 100_000;
        Assert.Equal(OrderResult.Ok, Order(game, m, ShipType));
        Objects.Destroy(game, here, DestroyedReason.Scrapped);
        while (game.Clock.DispatchOne(game))
        { }
        Assert.NotEmpty(m.Orders);
        Assert.Same(here, m.TargetKey);
        game.Sides[Owner.Empire].MaintenanceCapacity += 100_000;
        // Missing-only resolve passes; the fleet's acceptance refuses.
        Assert.Equal(Refusal.NoDestination, Order(game, m, ShipType));
    }
    /// <summary>
    /// Two sides: (DestinationOtherOwner) when the container's owner is not the first side (the command's).
    /// (DestinationRefused) when it is not the second side (the targets' owner). Reachable only when a command's side
    /// differs from its targets' owner, since the generic order check refuses that first.
    /// </summary>
    [GameFact]
    public void SecondSideMismatch()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        var other = new Fleets.Sandbox { Second = Owner.Alliance };
        Fleets.Place(game, home, Refs.Mine, Owner.Empire, CommandType.ProduceFacility, out OrderResult system, other);
        Assert.Equal(Refusal.DestinationRefused, system);
        Fleet fleet = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        Fleets.Place(game, fleet, ShipType, Owner.Empire, CommandType.ProduceShip, out OrderResult ships,
            new Fleets.Sandbox { Second = Owner.Alliance });
        Assert.Equal(Refusal.DestinationRefused, ships);
        Fleets.Place(game, fleet, ShipType, Owner.Alliance, CommandType.ProduceShip, out OrderResult first,
            new Fleets.Sandbox { Second = Owner.Empire });
        Assert.Equal(Refusal.DestinationOtherOwner, first);
        // The generic object check runs in the pre-check slot: a foreign manager gives (NotOwner).
        Assert.Equal(Refusal.NotOwner,
            Run(game, new Command(CommandType.ProduceShip, Owner.Alliance)
            {
                Targets = [(m, GroupMode.Object)],
                Fields = [ShipType, 1]
            }));
    }
    static OrderResult Move(GameState game, GameObject unit, GameObject destination,
        CommandType type = CommandType.MoveObject) =>
        Run(game, new Command(type, Owner.Empire) { Targets = [(unit, GroupMode.Object)], ArgRef = destination });

    /// <summary>
    /// Move errors: the destination's kept solver error. Check order: owner rule before the generic check.
    /// </summary>
    [GameFact]
    public void MoveErrors()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager _) = Setup();
        StarSystem enemy = game.SystemsOf(Owner.Alliance).First(x => x.Populated && !x.Blockade);
        Fleet fleet = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        GameObject ship = fleet.Add(new GameObject(Hull(0, 0), Owner.Empire, game.NextId()));
        GameObject fighter = home.Add(new GameObject(FighterType, Owner.Empire, game.NextId()));
        GameObject troop = home.Add(new GameObject(Refs.EmpireArmy, Owner.Empire, game.NextId()));

        // Own ship, no hangar.
        Assert.Equal(Refusal.NoFighterRoom, Move(game, fighter, ship));
        // Own ship, no barracks.
        Assert.Equal(Refusal.NoTroopRoom, Move(game, troop, ship));
        Assert.True(ship.Usable && fleet.Usable);
        // Own fleet, all ships full: the first ship's.
        Assert.Equal(Refusal.NoFighterRoom, Move(game, fighter, fleet));
        // Owner rule.
        Assert.Equal(Refusal.DestinationRefused, Move(game, troop, enemy));
        troop.Completed = false;
        // Before the generic check (1, 2).
        Assert.Equal(Refusal.DestinationRefused, Move(game, troop, enemy));
        troop.Completed = true;
        Fleet enemyFleet = enemy.Contents.OfType<Fleet>().FirstOrDefault(f => f.Owner == Owner.Alliance && f.Usable)
            ?? enemy.Add(new Fleet(Refs.Fleet, Owner.Alliance, game.NextId()) { Real = true });
        // Ships exempt from the owner rule.
        Assert.Equal(Refusal.DestinationOtherOwner, Move(game, ship, enemyFleet));
        Fleet other = game.Systems.First(x =>
            x != home).Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        other.Add(new GameObject(ShipType, Owner.Empire, game.NextId()));
        Assert.Null(Fleets.Place(game, fleet, other.Type, Owner.Empire, CommandType.MoveObject,
            out OrderResult intoFleet, unit: other));
        // A fleet into a fleet.
        Assert.Equal(Refusal.WrongDestinationKind, intoFleet);

        StarSystem blockaded = game.SystemsOf(Owner.Empire).First(x => x != home
            && !x.Contents.OfType<Fleet>().Any(f => f.Owner == Owner.Empire && f.Usable));
        blockaded.Blockade = true;
        Assert.Equal(Refusal.Blockaded, Move(game, troop, blockaded));
        // An own Usable fleet there whose ships are all full: the first ship's capacity error replaces the system's
        // (system family, 4). The placeholder's (WrongDestinationKind) does not.
        Fleet guard = blockaded.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true });
        guard.Add(new GameObject(Hull(0, 0), Owner.Empire, game.NextId()));
        guard.Add(new GameObject(Hull(0, 0), Owner.Empire, game.NextId()));
        Assert.True(guard.Usable);
        Assert.Equal(Refusal.NoTroopRoom, Move(game, troop, blockaded));
        Assert.Equal(Refusal.NoFighterRoom, Move(game, fighter, blockaded));
        guard.Usable = false;
        // The fleet is not Usable: ships not tried.
        Assert.Equal(Refusal.Blockaded, Move(game, troop, blockaded));
        // Fleets under the move-object command: owner / Blockade forgiven.
        Assert.True(Move(game, fleet, enemy).Success);
    }
    /// <summary>
    /// Event checks after class validation: production (manager generic check, a non-Suspended member (manager family,
    /// 3)), moves (Destroyed (Missing), facilities (CannotRename), Enroute (Enroute)). That command accepts a Destroyed
    /// target.
    /// </summary>
    [GameFact]
    public void EventChecks()
    {
        (GameState game, StarSystem home, StarSystem _, ManufacturingManager? m) = Setup();
        m.Completed = false;
        Assert.Equal(Refusal.NotCompleted, Order(game, m, ShipType));
        m.Completed = true;
        List<Facility> members = Economy.Members(m);
        foreach (Facility f in members)
        {
            f.Suspended = true;
        }

        Assert.Equal(Refusal.AllSuspended, Order(game, m, ShipType));
        foreach (Facility f in members)
        {
            f.Suspended = false;
        }

        GameObject troop = home.Add(new GameObject(Refs.EmpireArmy, Owner.Empire, game.NextId()));
        GameObject facility = home.Contents.First(o => Family.IsFacility(o.Type));
        StarSystem other = game.SystemsOf(Owner.Empire).First(x => x != home && !x.Blockade);
        Assert.Equal(Refusal.CannotRename, Move(game, facility, home));
        troop.Enroute = true;
        Assert.Equal(Refusal.Enroute, Move(game, troop, other));
        (troop.Enroute, troop.Destroyed) = (false, true);
        Assert.Equal(Refusal.Missing, Move(game, troop, other));
        Assert.True(Run(game,
            new Command(CommandType.AcknowledgeDestroyed,
            Owner.Empire)
            { Targets = [(troop, GroupMode.Object)] }).Success);
    }
    /// <summary>
    /// Speed 0 to another system gives (CannotTravel). Headquarters leaving a blockade gives (system family, 4) when
    /// withdraw &lt; 31. The move sub-commands execute in order and stop at the first failure (earlier ones stay
    /// executed).
    /// </summary>
    [GameFact]
    public void MoveRulesAndPartialComposite()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager _) = Setup();
        Character agent = game.Characters.First(c => c.Owner == Owner.Empire && c.Usable && !c.OnMission
            && c.System is { Owner: Owner.Empire } s && s != other);
        agent.MissionHyperdriveModifier = 0;
        Assert.Equal(Refusal.CannotTravel, Move(game, agent, other));
        agent.MissionHyperdriveModifier = null;

        uint hqType = Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == Families.Headquarters).Common.Ref;
        GameObject hq = home.Add(new GameObject(hqType, Owner.Empire, game.NextId()));
        home.Blockade = true;
        for (int i = 0; i < 35; i++)
        {
            // Withdraw 100 - 2*35 = 30.
            home.Add(new GameObject(FighterType, Owner.Alliance, game.NextId()));
        }

        // The headquarters is movable (generic check).
        Assert.Equal(Refusal.Blockaded, Move(game, hq, other));
        home.Blockade = false;

        GameObject facility = home.Contents.First(o => Family.IsFacility(o.Type)
            && Family.Of(o.Type) != Families.Headquarters);
        var composite = new Command(CommandType.Move,
            Owner.Empire)
        { Targets = [(agent, GroupMode.Object), (facility, GroupMode.Object)], ArgRef = other };
        int missions = game.Missions.Count;
        // The mission sub-command ran, the move of the facility is refused.
        Assert.Equal(Refusal.CannotRename, Run(game, composite));
        Assert.Equal(missions + 1, game.Missions.Count);
        Assert.Same(agent, game.Missions.Last().Team.Single());
    }
    /// <summary>
    /// Two commands with a non-empty queue, and mission class validation (type, placement).
    /// </summary>
    [GameFact]
    public void FamilyChecks()
    {
        (GameState game, StarSystem home, StarSystem other, ManufacturingManager? m) = Setup();
        GameObject troop = home.Add(new GameObject(Refs.EmpireArmy, Owner.Empire, game.NextId()));
        Character agent = game.Characters.First(c => c.Owner == Owner.Empire && c.Usable && !c.OnMission
            && c.System is { Owner: Owner.Empire });
        Fleet fleet = game.Fleets.First(f => f.Owner == Owner.Empire && f.Usable);
        OrderResult Name(GameObject t) =>
            Run(game, new Command(CommandType.Rename, Owner.Empire) { Targets = [(t, GroupMode.Object)] });
        Assert.Equal(Refusal.CannotRename, Name(troop));
        Assert.True(Name(agent).Success);
        Assert.True(Name(fleet).Success);

        Assert.Equal(Refusal.EmptyQueue,
            Run(game, new Command(CommandType.CancelProduction, Owner.Empire) { Targets = [(m, GroupMode.Object)] }));
        Assert.True(Order(game, m, ShipType).Success);
        Assert.True(Run(game,
            new Command(CommandType.CancelProduction, Owner.Empire) { Targets = [(m, GroupMode.Object)] }).Success);
        Assert.Empty(m.Orders);

        OrderResult Mission(uint type, GameObject target) =>
            Run(game, new Command(CommandType.CreateMoveMission, Owner.Empire)
            {
                Targets = [(agent, GroupMode.Object)],
                ArgRef = target,
                Fields = [0, 0, type]
            });
        Assert.Equal(Refusal.NoMissionType, Mission(0, other));
        // (64, 147) returns 0.
        Assert.Equal(Refusal.WrongClass, Mission(SdRef.Make(65, 16777215), other));
        Character buddy = game.Characters.First(c => c.Owner == Owner.Empire && c != agent && c.Usable);
        // A character is no container.
        Assert.Equal(Refusal.WrongClass, Mission(Refs.MoveMission, buddy));

        // Team and Decoys are placed together: every member must fit the one container.
        GameObject noBarracks = home.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()) { Real = true })
            .Add(new GameObject(Hull(0, 0), Owner.Empire, game.NextId()));
        Assert.Null(Fleets.PlaceGroup(game, noBarracks, [agent, troop], Owner.Empire, CommandType.CreateMission,
            out OrderResult group, new Fleets.Sandbox()));
        Assert.Equal(Refusal.NoTroopRoom, group);
        Assert.Same(noBarracks,
            Fleets.PlaceGroup(game, noBarracks, [agent, buddy], Owner.Empire, CommandType.CreateMission, out _,
            new Fleets.Sandbox()));
    }
    /// <summary>
    /// A mission sub-command to a fleet places the team on one of its capital ships. ObjectiveKey and TargetKey are
    /// that ship. Group record errors: (NotPlaceable) no category, (Missing) Destroyed, (NotCreated) not Created.
    /// </summary>
    [GameFact]
    public void MissionPlacementSetsTheKeys()
    {
        (GameState game, StarSystem _, StarSystem _, ManufacturingManager _) = Setup();
        Fleet fleet = game.Fleets.First(f => f.Owner == Owner.Empire && f.Usable && f.System is { Owner: Owner.Empire }
            && game.Characters.Any(c => c.Owner == Owner.Empire && c.Usable && !c.OnMission && c.System == f.System
            && c.Container is StarSystem));
        Character agent = game.Characters.First(c => c.Owner == Owner.Empire && c.Usable && !c.OnMission
            && c.System == fleet.System && c.Container is StarSystem);
        GameObject ship = fleet.Contents.First(x => Family.IsCapitalShip(x.Type) && x.Usable);
        Assert.True(Run(game,
            new Command(CommandType.CreateMoveMission, Owner.Empire)
            {
                Targets = [(agent, GroupMode.Object)],
                ArgRef = fleet,
                Fields = [0, 0, Refs.MoveMission]
            }).Success);
        Mission mission = game.Missions.Last();
        Assert.Equal((ship, ship), (mission.Objective, mission.TargetKey));

        var sandbox = new Fleets.Sandbox();
        Character other = game.Characters.First(c => c.Owner == Owner.Empire && c != agent && c.Placed);
        Assert.Null(Fleets.PlaceGroup(game, fleet.System!, [other, fleet.System!], Owner.Empire,
            CommandType.CreateMission, out OrderResult none, sandbox));
        Assert.Equal(Refusal.NotPlaceable, none);
        other.Created = false;
        Assert.Null(Fleets.PlaceGroup(game, fleet.System!, [other], Owner.Empire, CommandType.CreateMission,
            out OrderResult created, sandbox));
        Assert.Equal(Refusal.NotCreated, created);
        (other.Created, other.Destroyed) = (true, true);
        Assert.Null(Fleets.PlaceGroup(game, fleet.System!, [other], Owner.Empire, CommandType.CreateMission,
            out OrderResult destroyed, sandbox));
        Assert.Equal(Refusal.Missing, destroyed);
    }
}
