using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Production; computes the sector map the later steps use. Also the fighter wings for the threatened systems
/// and the training of the special-force pool. Owns the late-economy flag (saved as "economyOnly").
/// </summary>
internal sealed class ProductionStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>The most units one production order of this AI asks for (this AI's own cap).</summary>
    public const int MaxUnitsPerOrder = 255;

    /// <summary>The least fighter squadrons a system's fighter garrison target asks for.</summary>
    public const int WingsMin = 2;
    /// <summary>The most fighter squadrons a system's fighter garrison target asks for.</summary>
    public const int WingsMax = 8;

    /// <summary>Late economy starts below this percent of free maintenance.</summary>
    public const int EconomyOnlyStartPercent = 10;
    /// <summary>Late economy ends above this percent of free maintenance.</summary>
    public const int EconomyOnlyEndPercent = 25;
    /// <summary>
    /// Construction yards order a production facility from this percent of free maintenance, else an economy facility.
    /// </summary>
    public const int ProductionFacilityPercent = 25;

    /// <summary>
    /// Late economy: construction yards order only Mines and Refineries (set below <see cref="EconomyOnlyStartPercent"/>
    /// free maintenance, cleared above <see cref="EconomyOnlyEndPercent"/>; saved).
    /// </summary>
    internal bool EconomyOnly { get; private set; }

    /// <summary>The production plan of the current decision; not saved.</summary>
    internal ProductionPlan CurrentPlan { get; private set; } = new("expansion", 0, 0, 0, 0);

    /// <inheritdoc/>
    public string Part => "production";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        context.Used.Current = "production";
        context.Map = ai.Queries.Sectors(context.Game);
        Production(context.Game, context.Known, context.Used, context.Deficit, context.Map);
    }

    /// <summary>
    /// Construction yards first, then the other managers by their category's weighted shortfall (training: troops or
    /// special forces; shipyards: capital ships or fighters), highest first. Construction yards: a training facility
    /// when the side has none; else a gun or shield for a system that wants one (<see
    /// cref="DoctrineService.DoctrineDefenceSites"/>, then <see cref="DefenceStep.RimDefenceSites"/>); else, with the
    /// free maintenance at <see cref="ProductionFacilityPercent"/> of the capacity or more, a production facility (<see
    /// cref="DoctrineService.ProductionFacility"/>) at the safe own system with room, interior before border, highest
    /// value first; else whichever of Mine / Refinery has the lower total capacity, nearest the yard. Training
    /// facilities: troops for the garrisons still missing at the systems at risk, then the higher shortfall of scouting
    /// units and troops. Shipyards: the higher shortfall of capital ships (the
    /// strongest that fits) and fighters (for an own carrier in its system with room). Every order fits the free
    /// maintenance (the production window's estimate).
    /// </summary>
    internal void Production(GameState game, Known known, Claims used, int deficit, SectorMap map)
    {
        SideState state = game.Sides[ai.Side];
        ai.Recorder?.IdleReasons?.Clear();
        var round = new ProductionRound(game, known, used, map)
        {
            Deficit = deficit,
            ReconTypes = ReconTypes(game, ai.Side),
            ScoutsMissing = ai.CharacterMissions.ScoutUnitsMissing(game, map),
            // No training facility, neither Usable nor on its way (under construction, or Completed and still
            // travelling from the yard to its site: Enroute, not yet Usable) (own facilities: real state).
            TrainingWanted = !game.Facilities.Any(f =>
                f.Owner == ai.Side && f.Existing && Family.Of(f.Type) == Families.TrainingFacility),
            Free = state.MaintenanceCapacity - state.MaintenanceAllocated,
        };
        // Late economy: below the start percent of free maintenance only economy facilities, until back above the end
        // percent.
        if (FreeBelow(round.Free, state.MaintenanceCapacity, EconomyOnlyStartPercent))
        {
            EconomyOnly = true;
        }
        else if (100 * round.Free > EconomyOnlyEndPercent * state.MaintenanceCapacity)
        {
            EconomyOnly = false;
        }

        round.HomeOrigin = map.Home is { } home
            ? game.Systems.Where(x => x.Sector == home).OrderBy(x => x.Key).First()
            : null;
        round.Capacity = state.MaintenanceCapacity;
        round.Own = ai.Queries.Own(game);
        round.Troops = ai.Queries.OwnTroops(game);
        ProductionPlan plan = round.Plan = CurrentPlan = ai.Doctrine.Plan(game, known, map);
        round.DefenceSites = ai.Doctrine.DoctrineDefenceSites(game, known);
        // A shield and a gun at the rim drops before facilities.
        round.DefenceSites.AddRange(ai.Defences.RimDefenceSites(game));
        // The usable hangar: room only on the ships the game places fighters on.
        round.UsableHangar = ai.IsAlliance;
        round.WingYards = WingYards(game, known, used);
        round.Enemies = ai.Queries.EnemySystems(game);
        double Score(ManufacturingKind kind) => kind switch
        {
            ManufacturingKind.Construction => double.MaxValue,
            // The assault corps: with no garrison short, training orders take the maintenance the shipyards leave.
            ManufacturingKind.Training => Math.Max(plan.Troops, plan.SpecialForces),
            _ => Math.Max(plan.CapitalShips, plan.Fighters),
        };
        List<(StarSystem System, ManufacturingManager Manager)> managers =
            [.. round.Own.SelectMany(s => ScreenViews.Managers(s, ai.Side).Select(m => (s, m)))];
        // Stable: else system order.
        foreach ((StarSystem? system, ManufacturingManager? manager) in managers
            .OrderByDescending(x => Score(x.Manager.Kind))
            .ToList())
        {
            if (!ai.Desk.Room)
            {
                if (ai.Recorder?.IdleReasons is { } reasons)
                {
                    foreach ((StarSystem _, ManufacturingManager? rest) in managers
                        .Where(x => !reasons.ContainsKey(x.Manager)))
                    {
                        Why(rest, rest.Orders.Count > 0 ? "busy" : "budget");
                    }
                }

                return;
            }
            if (used.Contains(manager) || manager.Orders.Count > 0 || !Economy.Members(manager).Any(f => !f.Suspended))
            {
                Why(manager, manager.Orders.Count > 0
                    ? "busy"
                    : used.Contains(manager) ? "used" : Economy.Members(manager).Any() ? "suspended" : "no facility");
                continue;
            }
            Why(manager, "no order");
            switch (manager.Kind)
            {
                case ManufacturingKind.Construction:
                    ConstructionTurn(round, system, manager);
                    break;
                case ManufacturingKind.Training:
                    TrainingTurn(round, manager);
                    break;
                case ManufacturingKind.Ship:
                    ShipyardTurn(round, system, manager);
                    break;
            }
        }
    }

    /// <summary>The free maintenance is below this percent of the capacity.</summary>
    static bool FreeBelow(int free, int capacity, int percent) => 100 * free < percent * capacity;

    /// <summary>
    /// A construction yard's turn: a training facility, a wanted gun or shield, a production facility, or an economy
    /// facility, at its site; a yard whose target is elsewhere is retargeted first (the order follows next decision).
    /// </summary>
    void ConstructionTurn(ProductionRound round, StarSystem system, ManufacturingManager manager)
    {
        (GameState game, Claims used) = (round.Game, round.Used);
        (SdRecord? facility, StarSystem? site) = ChooseConstruction(round);
        if (ai.Recorder?.IdleReasons is not null
            && facility is null
            && !EconomyOnly
            && !FreeBelow(round.Free, round.Capacity, ProductionFacilityPercent))
        {
            Why(manager, ai.Doctrine.ProductionFacility(game, int.MaxValue) is null
                ? "gated: production facility busy-manager + mine 25 %"
                : "gated: production facility maintenance + mine 25 %");
        }

        if (facility is null && (EconomyOnly || FreeBelow(round.Free, round.Capacity, ProductionFacilityPercent)))
        {
            (facility, site) = EconomyConstruction(round, system, manager);
        }
        if (facility is not null && site is null)
        {
            Why(manager, "no site");
        }

        if (facility is null || site is null)
        {
            return;
        }

        if (manager.TargetKey != site)
        {
            if (Retarget(game, manager, site, used))
            {
                // The slot this yard will order next.
                round.EnergyOrdered[site] = round.EnergyOrdered.GetValueOrDefault(site) + 1;
            }
            // The order follows at the next decision, once the TargetKey has moved (validation places at the current
            // one).
            return;
        }
        if (round.EnergyLeft(site) <= 0)
        {
            Why(manager, "no energy left");
            return;
        }
        (int ordered, string outcome) =
            Build(game, CommandType.ProduceFacility, manager, facility, 1, ref round.Free, used);
        round.EnergyOrdered[site] = round.EnergyOrdered.GetValueOrDefault(site) + ordered;
        Why(manager, outcome);
    }

    /// <summary>
    /// A construction yard's first choices: a training facility, a wanted gun or shield, or a production facility,
    /// with its site; none in the late economy.
    /// </summary>
    (SdRecord? Facility, StarSystem? Site) ChooseConstruction(ProductionRound round)
    {
        (GameState game, SectorMap map) = (round.Game, round.Map);
        List<StarSystem> own = round.Own;
        SdRecord? facility = null;
        StarSystem? site = null;
        // Economy only: straight to the economy facilities.
        if (!EconomyOnly && round.TrainingWanted && TrainingFacility(game, round.Free) is { } training)
        {
            // A training facility goes to the own system nearest the home sector with room; one at a time.
            facility = training;
            site = own.Where(x => round.EnergyLeft(x) > 0)
                .OrderBy(map.RingOf)
                .ThenBy(x => round.HomeOrigin is null ? 0 : Orders.Distance(round.HomeOrigin, x))
                .ThenBy(x => x.Key)
                .FirstOrDefault();
            round.TrainingWanted = false;
        }
        else if (!EconomyOnly
            && round.DefenceSites.FirstOrDefault() is var (at, product)
            && at is not null
            && game.MaintenanceCost(product!.Common.Ref) <= round.Free)
        {
            // A shield or battery where the priority wants one.
            (facility, site) = (product, at);
            round.DefenceSites.RemoveAt(0);
        }
        else if (!EconomyOnly
            && !FreeBelow(round.Free, round.Capacity, ProductionFacilityPercent)
            && ai.Doctrine.ProductionFacility(game, round.Free) is { } productionFacility)
        {
            // Production facilities first.
            facility = productionFacility;
            site = own.Where(x => round.EnergyLeft(x) > 0 && !ai.Queries.AtRisk(x))
                .OrderBy(x => Border(round, x) ? 1 : 0)
                .ThenByDescending(x => ai.SystemValues.Value(game, x, map.Home))
                .ThenBy(x => x.Key)
                .FirstOrDefault();
        }
        return (facility, site);
    }

    /// <summary>
    /// A construction yard's economy facility: whichever of Mine / Refinery has the lower total capacity, at the own
    /// system with the most free room for it.
    /// </summary>
    (SdRecord? Facility, StarSystem? Site) EconomyConstruction(
        ProductionRound round, StarSystem system, ManufacturingManager manager)
    {
        GameState game = round.Game;
        // The facilities do not change during the decision, so the economy family is chosen once.
        uint family = round.EconomyFamily ??= Capacity(game, Families.Mine) <= Capacity(game, Families.Refinery)
            ? Families.Mine
            : Families.Refinery;
        SdRecord? facility = Pick(game, Families.ConstructionYard, family);
        if (facility is null)
        {
            Why(manager, "none buildable");
        }
        // The own system with the most free room for it (a Mine needs a raw-material and an energy slot, a Refinery an
        // energy slot); the yard's current site first when it has room (no retarget), then nearest the yard.
        int RoomFor(StarSystem candidate) => family == Families.Mine
            ? Math.Min(candidate.RawMaterials - candidate.UsedRaw, round.EnergyLeft(candidate))
            : round.EnergyLeft(candidate);
        StarSystem? site = round.Own.Where(x => RoomFor(x) > 0)
            .OrderBy(x => x == manager.TargetKey ? 0 : 1)
            .ThenByDescending(RoomFor)
            .ThenBy(x => Orders.Distance(x, system))
            .ThenBy(x => x.Key)
            .FirstOrDefault();
        return (facility, site);
    }

    /// <summary>
    /// A training facility's turn: scouting units, special forces, assault troops, garrison troops (retargeted to the
    /// system at risk first), whichever comes first by the shortfalls.
    /// </summary>
    void TrainingTurn(ProductionRound round, ManufacturingManager manager)
    {
        (GameState game, Known known, Claims used) = (round.Game, round.Known, round.Used);
        ProductionPlan plan = round.Plan;
        SdRecord? scout = round.ScoutsMissing > 0
            ? Research.Buildable(game, ai.Side, Families.TrainingFacility)
                .Where(r => round.ReconTypes.Contains(r.Common.Ref))
                .OrderBy(r => game.MaintenanceCost(r.Common.Ref))
                .ThenBy(r => r.Common.Ref)
                .FirstOrDefault()
            : null;
        // The garrisons at risk first; then scouting units when their shortfall is the larger.
        if (round.Deficit == 0 && scout is not null && plan.SpecialForces >= plan.Troops)
        {
            (int built, string outcome) = BuildScouts(round, manager, scout);
            Why(manager, outcome);
            if (built > 0)
            {
                return;
            }
        }
        // Agents: the broad pool, espionage types first, when the special forces' shortfall is the larger.
        if (round.Deficit == 0
            && plan.SpecialForces >= plan.Troops
            && TrainAgents(game, manager, ref round.Free, used, round.AgentsOrdered))
        {
            return;
        }
        // The best assault troop up to the attack groups' need, also while the total need is met.
        if (ai.Doctrine.AssaultShortfall(game, known, round.Deficit) is > 0 and var shortfall
            && ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, round.Free) is { } assault)
        {
            (int built, string outcome) = Build(
                game, CommandType.ProduceTroop, manager, assault, shortfall, ref round.Free, used);
            Why(manager, outcome);
            round.Troops += built;
            if (built > 0)
            {
                return;
            }
        }
        int want = round.Deficit > 0 ? round.Deficit : Math.Max(0, ai.Need.Total - round.Troops);
        Why(manager, want > 0 ? "none buildable" : "need met");
        if (want > 0
            && Pick(game, Families.TrainingFacility, Families.Troop, cheapest: true) is { } troop)
        {
            if (round.Deficit > 0
                && round.Own.FirstOrDefault(x => ai.Queries.AtRisk(x)
                    && x.Contents.Count(y => AiQueries.OwnTroop(y, ai.Side)) < ai.Queries.Keep(x))
                    is { } risk
                && manager.TargetKey != risk)
            {
                Retarget(game, manager, risk, used);
                // Troops at the next decision, at the at-risk system.
                return;
            }
            (int troopsOrdered, string outcome) = Build(
                game, CommandType.ProduceTroop, manager, troop, want, ref round.Free, used);
            Why(manager, outcome);
            if (round.Deficit > 0)
            {
                round.Deficit -= troopsOrdered;
            }

            round.Troops += troopsOrdered;
            if (troopsOrdered > 0)
            {
                return;
            }
        }
        if (round.Deficit == 0 && scout is not null)
        {
            if (BuildScouts(round, manager, scout).Units > 0)
            {
                Why(manager, "ordered");
            }
        }
        if (round.Deficit == 0 && manager.Orders.Count == 0 && !used.Contains(manager))
        {
            TrainAgents(game, manager, ref round.Free, used, round.AgentsOrdered);
        }
    }

    /// <summary>The missing scouting units of this type, as far as the free maintenance allows.</summary>
    (int Units, string Outcome) BuildScouts(ProductionRound round, ManufacturingManager manager, SdRecord scout)
    {
        (int built, string outcome) = Build(
            round.Game, CommandType.ProduceTroop, manager, scout, round.ScoutsMissing, ref round.Free, round.Used);
        round.ScoutsMissing -= built;
        return (built, outcome);
    }

    /// <summary>
    /// A shipyard's turn: fighters for a carrier with room here or elsewhere, the threatened systems' wings, the
    /// capital ship with the largest shortfall; a target left elsewhere is retargeted first.
    /// </summary>
    void ShipyardTurn(ProductionRound round, StarSystem system, ManufacturingManager manager)
    {
        (GameState game, Known known, Claims used) = (round.Game, round.Known, round.Used);
        ProductionPlan plan = round.Plan;
        // The free room net of the fighters ordered this decision (queued fighters already sit in the carrier's ships,
        // so the room counts them).
        Fleet? carrier = system.Contents.OfType<Fleet>()
            .Where(f => f.Owner == ai.Side
                && f.Existing
                && f.Completed
                && !f.Enroute
                && round.HangarLeft(f) > 0)
            .OrderBy(f => f.Key)
            .FirstOrDefault();
        SdRecord? fighter = ai.Doctrine.DoctrineFighter(game, known, round.Free)
            ?? Pick(game, Families.Shipyard, Families.Fighter, cheapest: true);
        // A carrier with room at this yard gets its fighters first, until all its hangar room is filled.
        bool fightersFirst = carrier is not null && fighter is not null;
        // No carrier here: fighters that can jump for the nearest own carrier with room elsewhere (the yard's current
        // target first), when the fighter shortfall is not the smaller one.
        if (carrier is null
            && plan.Fighters > 0
            && plan.Fighters >= plan.CapitalShips
            && ai.Doctrine.DoctrineFighter(game, known, round.Free, jumping: true) is { } jumper
            && ai.Doctrine.RemoteCarrier(game, manager, system, round.HangarLeft) is { } remote)
        {
            if (manager.TargetKey != remote)
            {
                Retarget(game, manager, remote, used, "remote carrier: ");
            }
            else
            {
                int room = AiQueries.FighterRoom(game, remote, round.UsableHangar);
                Why(manager, "remote carrier: " + BuildFighters(round, manager, jumper, remote, room).Outcome);
            }

            return;
        }
        // The role with the largest shortfall.
        List<SdRecord> ships = ai.Doctrine.DoctrineShip(game, known, round.Free) is { } role ? [role] : [];
        // The threatened system's fighters at its wing yard, after the carriers' room.
        if (!fightersFirst
            && round.WingYards.TryGetValue(manager, out (StarSystem System, int Want) wing)
            && WingOrder(game, known, manager, system, wing, ships.FirstOrDefault(), ref round.Free, used))
        {
            return;
        }

        // Measurement only, so the buildable ships are looked up only for a recorder.
        if (ai.Recorder?.IdleReasons is not null)
        {
            Why(manager, ships.Count > 0 ? "refused"
                : Research.Buildable(game, ai.Side, Families.Shipyard)
                    .Any(r => Family.IsCapitalShip(r.Common.Ref) && !DeathStar.IsDeathStar(r.Common.Ref))
                    ? "gated: maintenance"
                    : "none buildable");
        }
        if (!fightersFirst && ships.Count > 0)
        {
            // A stale target goes back to the yard's own system first; the capital ship follows at the next decision.
            if (ResetStaleTarget(game, manager, system, used))
            {
                return;
            }
            (int built, string outcome) =
                Build(game, CommandType.ProduceShip, manager, ships[0], 1, ref round.Free, used);
            Why(manager, outcome);
            if (built > 0)
            {
                return;
            }
        }
        if (fighter is null || carrier is null)
        {
            // No fighter order here: a target still on a fleet goes back to the yard's own system.
            ResetStaleTarget(game, manager, system, used);
            return;
        }
        if (manager.TargetKey != carrier)
        {
            Retarget(game, manager, carrier, used);
            // Fighters at the next decision, into the carrier.
            return;
        }
        int carrierRoom = AiQueries.FighterRoom(game, carrier, round.UsableHangar);
        Why(manager, BuildFighters(round, manager, fighter, carrier, carrierRoom).Outcome);
    }

    /// <summary>
    /// Fighters for a carrier, net of those ordered into it this decision: the orders run only after the decision, so
    /// two yards would otherwise both fill the same free room and the later order is refused at execution
    /// (Refusal.NoFighterRoom).
    /// </summary>
    (int Units, string Outcome) BuildFighters(
        ProductionRound round,
        ManufacturingManager manager,
        SdRecord fighter,
        Fleet carrier,
        int count)
    {
        (int ordered, string outcome) = Build(
            round.Game,
            CommandType.ProduceShip,
            manager,
            fighter,
            count - round.HangarOrdered.GetValueOrDefault(carrier),
            ref round.Free,
            round.Used);
        round.HangarOrdered[carrier] = round.HangarOrdered.GetValueOrDefault(carrier) + ordered;
        return (ordered, outcome);
    }

    /// <summary>
    /// Moves the manager's production target and records the outcome (with a prefix, measurement only); true when the
    /// order went out.
    /// </summary>
    bool Retarget(GameState game, ManufacturingManager manager, GameObject to, Claims used, string why = "")
    {
        bool moved = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side)
        {
            Targets = [(manager, GroupMode.Object)],
            ArgRef = to,
        }, used);
        Why(manager, why + (moved ? "retarget" : ai.Desk.Room ? "refused" : "budget"));
        return moved;
    }

    /// <summary>A system within reach of a known enemy system.</summary>
    static bool Border(ProductionRound round, StarSystem system) =>
        round.Enemies.Any(e => Orders.TravelDays(round.Game, system, e, ReachSpeed) <= ReachDays);

    /// <summary>The side's usable, working capacity of a facility family.</summary>
    int Capacity(GameState game, uint family) => game.Facilities
        .Where(f => f.Owner == ai.Side && Family.Of(f.Type) == family && f.Usable && !f.Suspended)
        .Sum(f => f.Capacity);

    /// <summary>
    /// One production decision's inputs and running counts: the free maintenance, the shortfalls left and what the
    /// managers before ordered (agent types, fighters per carrier, facilities per system).
    /// </summary>
    sealed class ProductionRound(GameState game, Known known, Claims used, SectorMap map)
    {
        public GameState Game { get; } = game;
        public Known Known { get; } = known;
        public Claims Used { get; } = used;
        public SectorMap Map { get; } = map;
        public ProductionPlan Plan { get; set; } = null!;
        public List<StarSystem> Own { get; set; } = [];
        public HashSet<uint> ReconTypes { get; set; } = [];
        public StarSystem? HomeOrigin { get; set; }
        public int Capacity { get; set; }
        public bool UsableHangar { get; set; }
        public Dictionary<ManufacturingManager, (StarSystem System, int Want)> WingYards { get; set; } = [];
        public IReadOnlyList<StarSystem> Enemies { get; set; } = [];
        public List<(StarSystem? Site, SdRecord? Product)> DefenceSites { get; set; } = [];

        /// <summary>The free maintenance left (a field: the orders take it by reference).</summary>
        public int Free;
        public int Deficit { get; set; }
        public int Troops { get; set; }
        public int ScoutsMissing { get; set; }
        public bool TrainingWanted { get; set; }

        /// <summary>The economy family, chosen once per decision.</summary>
        public uint? EconomyFamily { get; set; }

        /// <summary>The agent types ordered this decision (each facility takes the next short type).</summary>
        public HashSet<uint> AgentsOrdered { get; } = [];

        /// <summary>Fighters ordered into each carrier this decision.</summary>
        public Dictionary<Fleet, int> HangarOrdered { get; } = [];

        /// <summary>
        /// Facilities ordered into each system this decision; several yards would otherwise take the same last energy
        /// slot and the later orders are refused at execution (Refusal.NoEnergy).
        /// </summary>
        public Dictionary<StarSystem, int> EnergyOrdered { get; } = [];

        /// <summary>The usable hangar room of a carrier, net of the fighters ordered into it this decision.</summary>
        public int HangarLeft(Fleet fleet) =>
            AiQueries.FighterRoom(Game, fleet, UsableHangar) - HangarOrdered.GetValueOrDefault(fleet);

        /// <summary>The free energy slots of a system, net of the facilities ordered into it this decision.</summary>
        public int EnergyLeft(StarSystem system) =>
            system.Energy - system.UsedEnergy - EnergyOrdered.GetValueOrDefault(system);
    }

    /// <summary>
    /// The training facility a construction yard would order now, or null: buildable, its maintenance within
    /// <paramref name="free"/>, and no manufacturing waiting for refined material (the Refinery comes first then).
    /// Whether the side already has one is the caller's test.
    /// </summary>
    internal SdRecord? TrainingFacility(GameState game, int free) =>
        game.Sides[ai.Side].ManufacturingWaitList.Count == 0
        && Pick(game, Families.ConstructionYard, Families.TrainingFacility) is { } facility
        && game.MaintenanceCost(facility.Common.Ref) <= free
            ? facility
            : null;

    /// <summary>
    /// The buildable product of the manager in the family (any troop family for the troops, any fighter family for the
    /// fighters): the strongest, or the cheapest in maintenance.
    /// </summary>
    internal SdRecord? Pick(GameState game, uint manager, uint family, bool cheapest = false)
    {
        IEnumerable<SdRecord> list = Research.Buildable(game, ai.Side, manager)
            .Where(r => family switch
            {
                Families.Troop => Family.IsTroop(r.Common.Ref),
                Families.Fighter => Family.IsFighter(r.Common.Ref),
                _ => Family.Of(r.Common.Ref) == family,
            });
        return (cheapest
                ? list.OrderBy(r => game.MaintenanceCost(r.Common.Ref))
                : list.OrderByDescending(r => game.MaintenanceCost(r.Common.Ref)))
            .ThenBy(r => r.Common.Ref)
            .FirstOrDefault();
    }

    /// <summary>
    /// A production order of up to <paramref name="count"/> units the free maintenance allows (the production window's
    /// estimate): the units ordered, and "ordered" or why nothing was placed (measurement).
    /// </summary>
    (int Units, string Outcome) Build(
        GameState game,
        CommandType type,
        ManufacturingManager manager,
        SdRecord product,
        int count,
        ref int free,
        Claims used)
    {
        int cost = game.MaintenanceCost(product.Common.Ref);
        int units = Math.Min(Math.Min(count, MaxUnitsPerOrder), cost == 0 ? count : free / cost);
        if (units <= 0)
        {
            return (0, "gated: maintenance");
        }
        var command = new Command(type, ai.Side)
        {
            Targets = [(manager, GroupMode.Object)],
            Fields = [product.Common.Ref, (uint)units],
        };
        ProductionEstimate estimate = Economy.ProductionEstimate(game, command);
        if (!estimate.Valid || estimate.Maintenance > free)
        {
            if (ai.Recorder is { IdleReasons: not null, RefusedEstimates: { } refusedEstimates })
            {
                SideState side = game.Sides[ai.Side];
                StarSystem? targetSystem = manager.TargetKey as StarSystem ?? manager.TargetKey?.System;
                refusedEstimates.Add(new(
                    game.Day,
                    manager,
                    product.Common.Ref,
                    units,
                    Orders.Validate(game, command),
                    command.Targets
                        .Select(t => t.Target)
                        .OfType<ManufacturingManager>()
                        .Any(x => Economy.EstimateDays(game, x, product.Common.Ref, units, false) is null),
                    estimate.Maintenance > free,
                    free,
                    side.MaintenanceCapacity - side.MaintenanceAllocated,
                    targetSystem == manager.System,
                    manager.TargetKey?.Owner ?? Owner.Neutral,
                    manager.Orders.Count > 0));
            }
            return (0, "refused: estimate");
        }
        if (!ai.Desk.Issue(game, command, used))
        {
            return (0, ai.Desk.Room ? "refused: validate" : "budget");
        }
        free -= estimate.Maintenance;
        return (units, "ordered");
    }

    /// <summary>
    /// A shipyard's target that is not its own system and is Enroute, Destroyed or not in the yard's system (a
    /// fleet that left: capital-ship orders would be placed there and refused).
    /// </summary>
    static bool StaleTarget(ManufacturingManager manager, StarSystem system) =>
        manager.TargetKey is { } target
        && target != system
        && (target.Enroute || target.Destroyed || (target as StarSystem ?? target.System) != system);

    /// <summary>
    /// A stale target (<see cref="StaleTarget"/>) goes back to the yard's own system; true when the target was stale.
    /// </summary>
    bool ResetStaleTarget(GameState game, ManufacturingManager manager, StarSystem system, Claims used)
    {
        if (!StaleTarget(manager, system))
        {
            return false;
        }

        Retarget(game, manager, system, used);
        return true;
    }

    /// <summary>Records why a manager placed no order this decision (measurement only).</summary>
    void Why(ManufacturingManager manager, string reason)
    {
        if (ai.Recorder?.IdleReasons is { } reasons)
        {
            reasons[manager] = reason;
        }
    }

    /// <summary>
    /// The agent pool's training at one training facility: the first short type not yet ordered this decision (so the
    /// facilities share the types, espionage first); true when an order was placed.
    /// </summary>
    bool TrainAgents(GameState game, ManufacturingManager manager, ref int free, Claims used, HashSet<uint> ordered)
    {
        List<(AgentType Type, int Missing)> shortfall = ai.CharacterMissions.PoolShortfall(game);
        if (shortfall.Count == 0)
        {
            return false;
        }

        (AgentType? type, int missing) = shortfall.FirstOrDefault(x => !ordered.Contains(x.Type.Record.Common.Ref))
            is { Type: not null } next
            ? next
            : shortfall[0];
        if (game.Definitions.Resolve(type.Record.Common.Ref) is not { } product)
        {
            return false;
        }

        int built = Build(game, CommandType.ProduceTroop, manager, product, missing, ref free, used).Units;
        if (built <= 0)
        {
            return false;
        }

        ordered.Add(type.Record.Common.Ref);
        // Measurement only.
        NoteTrained(game);
        Why(manager, "ordered");
        return true;
    }

    /// <summary>
    /// The own systems short of their fighter garrison target, by priority (value x (1 + known enemy units in reach)),
    /// with the shortfall: target - own fighters in the system (queued and travelling ones included: they are placed at
    /// the order). A blockaded system is left out.
    /// </summary>
    internal List<(StarSystem System, int Want)> WingNeeds(GameState game, Known known)
    {
        var places = ai.Queries.EnemyPlaces(game, known).Where(e => known.HasFleets(e, ai.Enemy)).ToList();
        var needs = new List<(StarSystem System, int Want, int Enemy)>();
        foreach (StarSystem? system in ai.Queries.Own(game).Where(s => !s.Blockade))
        {
            var units = places
                .Where(e => Orders.TravelDays(game, e, system, ReachSpeed) <= ReachDays)
                .SelectMany(e => known.Fleets(e, ai.Enemy))
                .SelectMany(f => known.Contents(f))
                .ToList();
            int enemy = units.Count(v =>
                    Family.IsCapitalShip(v.Object.Type) || Family.IsFighter(v.Object.Type))
                + units.Sum(v => known.Contents(v.Object).Count(c => Family.IsFighter(c.Object.Type)));
            if (enemy == 0)
            {
                continue;
            }

            int have = system.Contents.Count(x =>
                x.Owner == ai.Side && Family.IsFighter(x.Type));
            if (WingTarget(enemy) > have)
            {
                needs.Add((system, WingTarget(enemy) - have, enemy));
            }
        }
        return [.. needs
            .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref) * (1 + x.Enemy))
            .ThenBy(x => x.System.Key)
            .Select(x => (x.System, x.Want))];
    }

    /// <summary>
    /// The wing yards: per system of <see cref="WingNeeds"/> in priority order, the idle ship manager with a working
    /// shipyard in the own system nearest to it (a manager serves one system).
    /// </summary>
    internal Dictionary<ManufacturingManager, (StarSystem System, int Want)> WingYards(
        GameState game,
        Known known,
        Claims used)
    {
        var yards = new Dictionary<ManufacturingManager, (StarSystem, int)>();
        var managers = ai.Queries.Own(game)
            .SelectMany(s => ScreenViews.Managers(s, ai.Side)
                .Where(m => m.Kind == ManufacturingKind.Ship
                    && m.Orders.Count == 0
                    && !used.Contains(m)
                    && Economy.Members(m).Any(f => !f.Suspended))
                .Select(m => (System: s, Manager: m)))
            .ToList();
        foreach ((StarSystem System, int Want) need in WingNeeds(game, known))
        {
            ManufacturingManager? nearest = managers
                .Where(x => !yards.ContainsKey(x.Manager))
                .OrderBy(x => Orders.Distance(x.System, need.System))
                .ThenBy(x => x.System.Key)
                .Select(x => x.Manager)
                .FirstOrDefault();
            if (nearest is null)
            {
                break;
            }

            yards[nearest] = need;
        }
        return yards;
    }

    /// <summary>
    /// A wing yard's turn: the fighter (<see cref="DoctrineService.DoctrineFighter"/>, one that can jump when the
    /// system is elsewhere; else the cheapest at the yard's own system), unless the maintenance cannot pay both it and
    /// <paramref name="ship"/> and own fighters >= own capital ships x 2. Retargets the yard first (the fighters follow
    /// at the next decision). True: the yard's turn is used.
    /// </summary>
    bool WingOrder(
        GameState game,
        Known known,
        ManufacturingManager manager,
        StarSystem system,
        (StarSystem System, int Want) wing,
        SdRecord? ship,
        ref int free,
        Claims used)
    {
        bool here = wing.System == system;
        if ((ai.Doctrine.DoctrineFighter(game, known, free, jumping: !here)
            ?? (here ? Pick(game, Families.Shipyard, Families.Fighter, cheapest: true) : null)) is not { } fighter)
        {
            return false;
        }

        if (ship is not null
            && game.MaintenanceCost(fighter.Common.Ref) * wing.Want + game.MaintenanceCost(ship.Common.Ref) > free)
        {
            var units = game.Created.Where(o => o.Owner == ai.Side && o.Existing).ToList();
            if (units.Count(o => Family.IsFighter(o.Type))
                >= 2 * units.Count(o => Family.IsCapitalShip(o.Type)))
            {
                return false;
            }
        }
        if (manager.TargetKey != wing.System)
        {
            return Retarget(game, manager, wing.System, used);
        }
        (int built, string outcome) = Build(game, CommandType.ProduceShip, manager, fighter, wing.Want, ref free, used);
        Why(manager, outcome);
        return built > 0;
    }

    /// <summary>
    /// Measurement: counts a special-force training order placed while more than half of the pool was idle.
    /// </summary>
    internal void NoteTrained(GameState game)
    {
        if (ai.CharacterMissions.IdleShare(game) > 0.5 && ai.Recorder is not null)
        {
            ai.Recorder.TrainedWhileIdle++;
        }
    }

    /// <summary>The fighter garrison target for this many known enemy fighters and capital ships in reach.</summary>
    internal static int WingTarget(int enemy) => Math.Clamp((enemy + 3) / 4, WingsMin, WingsMax);

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (EconomyOnly)
        {
            json["economyOnly"] = true;
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        EconomyOnly = (bool?)json["economyOnly"] ?? false;
    }
}
