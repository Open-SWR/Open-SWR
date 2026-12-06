using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 3: production; computes the sector map the later steps use. Also the fighter wings for the threatened systems
/// and the training of the special-force pool. Owns the late-economy flag (saved as "economyOnly").
/// </summary>
internal sealed class ProductionStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>The least fighter squadrons a system's fighter garrison target asks for.</summary>
    public const int WingsMin = 2;
    /// <summary>The most fighter squadrons a system's fighter garrison target asks for.</summary>
    public const int WingsMax = 8;

    /// <summary>
    /// Late economy: construction yards order only Mines and Refineries (set below 10 % free maintenance, cleared above
    /// 25 %; saved).
    /// </summary>
    internal bool EconomyOnly { get; private set; }

    /// <summary>The production plan of the current decision; not saved.</summary>
    internal ProductionPlan CurrentPlan { get; private set; } = new("expansion", 0, 0, 0, 0, 0);

    /// <summary>Why the last <see cref="Build"/> placed nothing (measurement).</summary>
    string _buildFail = "";

    /// <inheritdoc/>
    public string Part => "production";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        context.Used.Current = "production";
        context.Map = ai.Queries.Sectors(context.Game);
        Production(context.Game, context.K, context.Used, context.Deficit, context.Map);
    }

    /// <summary>
    /// Rule 3. Construction yards first, then the other managers by their category's weighted shortfall (training:
    /// troops or special forces; shipyards: capital ships or fighters), highest first. Construction yards: a training
    /// facility when the side has none; else a shield or battery for a system that wants one (<see
    /// cref="DefenceStep.DefenceSites"/>); else, with the free maintenance at 25 % of the capacity or more, a
    /// production facility (<see cref="DoctrineService.ProductionFacility"/>) at the safe own system with room,
    /// interior before border, highest value first; else, below 25 %, whichever of Mine / Refinery has the lower total
    /// capacity, nearest the yard. Training facilities: troops for the garrisons still missing at the systems at risk,
    /// then the higher shortfall of scouting units and troops. Shipyards: the higher shortfall of capital ships (the
    /// strongest that fits) and fighters (for an own carrier in its system with room). Every order fits the free
    /// maintenance (the production window's estimate).
    /// </summary>
    internal void Production(GameState game, Known known, Claims used, int deficit, SectorMap map)
    {
        SideState state = game.Sides[ai.Side];
        ai.Recorder?.IdleReasons?.Clear();
        HashSet<uint> reconTypes = ReconTypes(game, ai.Side);
        int scoutsMissing = ai.CharacterMissions.ScoutUnitsMissing(game, map);
        // No training facility, neither Usable nor on its way (under construction, or Completed and still travelling
        // from the yard to its site: Enroute, not yet Usable) (own facilities: real state).
        bool trainingWanted = !game.Facilities.Any(f =>
            f.Owner == ai.Side && f.Existing && Family.Of(f.Type) == Families.TrainingFacility);
        // Late economy: below 10 % free maintenance only economy facilities, until back above 25 %.
        int free = state.MaintenanceCapacity - state.MaintenanceAllocated;
        if (10 * free < state.MaintenanceCapacity)
        {
            EconomyOnly = true;
        }
        else if (4 * free > state.MaintenanceCapacity)
        {
            EconomyOnly = false;
        }

        StarSystem? homeOrigin = map.Home is { } home
            ? game.Systems.Where(x => x.Sector == home).OrderBy(x => x.Key).First()
            : null;
        int capacity = state.MaintenanceCapacity;
        List<StarSystem> own = ai.Queries.Own(game);
        // The risk reserve, once per decision: the shipyards keep back what one threatened system's loss would cost.
        int reserve = ai.On(V7.RiskReserve) ? RiskReserve(game, known, own) : 0;
        if (reserve > 0 && ai.Recorder is not null)
        {
            ai.Recorder.RiskReserveSum += reserve;
            ai.Recorder.RiskReserveDecisions++;
        }

        int troops = ai.Queries.OwnTroops(game);
        ProductionPlan plan = CurrentPlan = ai.Doctrine.Plan(game, known, map);
        // The agent types ordered this decision (each facility takes the next short type).
        var agentsOrdered = new HashSet<uint>();
        List<(StarSystem? Site, SdRecord? Product)> defenceSites = ai.Doctrine.DoctrineDefenceSites(game, known);
        // A shield and a gun at the rim drops before facilities.
        defenceSites.AddRange(ai.Defences.RimDefenceSites(game));
        // Fighters ordered into each carrier this decision: the orders run only after the decision, so two yards would
        // otherwise both fill the same free room and the later order is refused at execution (Refusal.NoFighterRoom).
        var hangarOrdered = new Dictionary<Fleet, int>();
        // The usable hangar: room only on the ships the game places fighters on.
        bool usableHangar = ai.On(V7.UsableHangar);
        int HangarLeft(Fleet fleet) =>
            AiQueries.FighterRoom(game, fleet, usableHangar) - hangarOrdered.GetValueOrDefault(fleet);
        int BuildFighters(ManufacturingManager manager, SdRecord fighter, Fleet carrier, int count, ref int free)
        {
            int ordered = Build(
                game,
                CommandType.ProduceShip,
                manager,
                fighter,
                count - hangarOrdered.GetValueOrDefault(carrier),
                ref free,
                used);
            hangarOrdered[carrier] = hangarOrdered.GetValueOrDefault(carrier) + ordered;
            return ordered;
        }
        // Facilities ordered into each system this decision; several yards would otherwise take the same last energy
        // slot and the later orders are refused at execution (Refusal.NoEnergy).
        var energyOrdered = new Dictionary<StarSystem, int>();
        int EnergyLeft(StarSystem system) =>
            system.Energy - system.UsedEnergy - energyOrdered.GetValueOrDefault(system);
        Dictionary<ManufacturingManager, (StarSystem System, int Want)> wingYards = WingYards(game, known, used);
        IReadOnlyList<StarSystem> enemies = ai.Queries.EnemySystems(game);
        bool Border(StarSystem system) => enemies.Any(e => Orders.TravelDays(game, system, e, ReachSpeed) <= ReachDays);
        // The facilities do not change during the decision, so the economy family is chosen once.
        uint? economyFamily = null;
        int Capacity(uint family) => game.Facilities
            .Where(f => f.Owner == ai.Side && Family.Of(f.Type) == family && f.Usable && !f.Suspended)
            .Sum(f => f.Capacity);
        double Score(ManufacturingKind kind) => kind switch
        {
            ManufacturingKind.Construction => double.MaxValue,
            // The assault corps: with no garrison short, training orders take the maintenance the shipyards leave.
            ManufacturingKind.Training => ai.On(V7.AssaultCorps) && deficit == 0
                ? -1
                : Math.Max(plan.Troops, plan.SpecialForces),
            _ => Math.Max(plan.CapitalShips, plan.Fighters),
        };
        // Stable: else system order.
        foreach ((StarSystem? system, ManufacturingManager? manager) in own
            .SelectMany(s => ScreenViews.Managers(s, ai.Side).Select(m => (s, m)))
            .OrderByDescending(x => Score(x.m.Kind))
            .ToList())
        {
            if (!ai.Desk.Room)
            {
                if (ai.Recorder?.IdleReasons is { } reasons)
                {
                    foreach ((StarSystem _, ManufacturingManager? rest) in own
                        .SelectMany(x => ScreenViews.Managers(x, ai.Side).Select(y => (x, y)))
                        .Where(x => !reasons.ContainsKey(x.y)))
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
            // The shipyards see the free maintenance less the risk reserve; what they order still comes off the full
            // free maintenance, so the reserve is given back after their turn.
            int held = manager.Kind == ManufacturingKind.Ship ? Math.Clamp(reserve, 0, Math.Max(0, free)) : 0;
            free -= held;
            switch (manager.Kind)
            {
                case ManufacturingKind.Construction:
                    {
                        SdRecord? facility = null;
                        StarSystem? site = null;
                        // Economy only: straight to the economy facilities below.
                        if (!EconomyOnly && trainingWanted && TrainingFacility(game, free) is { } training)
                        {
                            // A training facility goes to the own system nearest the home sector with room; one at a
                            // time.
                            facility = training;
                            site = own.Where(x => EnergyLeft(x) > 0)
                                .OrderBy(map.RingOf)
                                .ThenBy(x => homeOrigin is null ? 0 : Orders.Distance(homeOrigin, x))
                                .ThenBy(x => x.Key)
                                .FirstOrDefault();
                            trainingWanted = false;
                        }
                        else if (!EconomyOnly
                            && defenceSites.FirstOrDefault() is var (at, product)
                            && at is not null
                            && game.MaintenanceCost(product!.Common.Ref) <= free)
                        {
                            // A shield or battery where the priority wants one.
                            (facility, site) = (product, at);
                            defenceSites.RemoveAt(0);
                        }
                        else if (!EconomyOnly
                            && 4 * free >= capacity
                            && ai.Doctrine.ProductionFacility(game, free) is { } productionFacility)
                        {
                            // Production facilities first.
                            facility = productionFacility;
                            site = own.Where(x => EnergyLeft(x) > 0 && !ai.Queries.AtRisk(x))
                                .OrderBy(x => Border(x) ? 1 : 0)
                                .ThenByDescending(x => ai.SystemValues.Value(game, x, map.Home))
                                .ThenBy(x => x.Key)
                                .FirstOrDefault();
                        }
                        if (ai.Recorder?.IdleReasons is not null
                            && facility is null
                            && !EconomyOnly
                            && 4 * free >= capacity)
                        {
                            Why(manager, ai.Doctrine.ProductionFacility(game, int.MaxValue) is null
                                ? "gated: production facility busy-manager + mine 25 %"
                                : "gated: production facility maintenance + mine 25 %");
                        }

                        // Rim fan-out: the free maintenance a production facility left unused develops the own
                        // unpopulated rim systems (Mines and Refineries raise the maintenance capacity).
                        bool rimEconomy = facility is null && !EconomyOnly && 4 * free >= capacity
                            && ai.On(V7.RimFanOut);
                        if (facility is null && (EconomyOnly || 4 * free < capacity || rimEconomy))
                        {
                            uint family = economyFamily ??= Capacity(Families.Mine) <= Capacity(Families.Refinery)
                                ? Families.Mine
                                : Families.Refinery;
                            facility = Pick(game, Families.ConstructionYard, family);
                            if (facility is null)
                            {
                                Why(manager, "none buildable");
                            }
                            // The own system with the most free room for it (a Mine needs a raw-material and an energy
                            // slot, a Refinery an energy slot); the yard's current site first when it has room (no
                            // retarget), then nearest the yard.
                            int RoomFor(StarSystem candidate) => family == Families.Mine
                                ? Math.Min(candidate.RawMaterials - candidate.UsedRaw, EnergyLeft(candidate))
                                : EnergyLeft(candidate);
                            site = own.Where(x => RoomFor(x) > 0 && (!rimEconomy || (!x.Populated && !x.Sector.IsCore)))
                                .OrderBy(x => x == manager.TargetKey ? 0 : 1)
                                .ThenByDescending(RoomFor)
                                .ThenBy(x => Orders.Distance(x, system))
                                .ThenBy(x => x.Key)
                                .FirstOrDefault();
                        }
                        if (facility is not null && site is null)
                        {
                            Why(manager, "no site");
                        }

                        if (facility is null || site is null)
                        {
                            break;
                        }

                        if (manager.TargetKey != site)
                        {
                            bool moved = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side)
                            {
                                Targets = [(manager, GroupMode.Object)],
                                ArgRef = site,
                            }, used);
                            if (moved)
                            {
                                // The slot this yard will order next.
                                energyOrdered[site] = energyOrdered.GetValueOrDefault(site) + 1;
                            }

                            Why(manager, moved ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            // The order follows at the next decision, once the TargetKey has moved (validation places
                            // at the current one).
                            break;
                        }
                        if (EnergyLeft(site) <= 0)
                        {
                            Why(manager, "no energy left");
                            break;
                        }
                        int ordered = Build(game, CommandType.ProduceFacility, manager, facility, 1, ref free, used);
                        energyOrdered[site] = energyOrdered.GetValueOrDefault(site) + ordered;
                        Why(manager, ordered > 0 ? "ordered" : _buildFail);
                        break;
                    }
                case ManufacturingKind.Training:
                    {
                        SdRecord? scout = scoutsMissing > 0
                            ? Research.Buildable(game, ai.Side, Families.TrainingFacility)
                                .Where(r => reconTypes.Contains(r.Common.Ref))
                                .OrderBy(r => game.MaintenanceCost(r.Common.Ref))
                                .ThenBy(r => r.Common.Ref)
                                .FirstOrDefault()
                            : null;
                        // The garrisons at risk first; then scouting units when their shortfall is the larger.
                        if (deficit == 0 && scout is not null && plan.SpecialForces >= plan.Troops)
                        {
                            int built = Build(
                                game, CommandType.ProduceTroop, manager, scout, scoutsMissing, ref free, used);
                            Why(manager, built > 0 ? "ordered" : _buildFail);
                            scoutsMissing -= built;
                            if (built > 0)
                            {
                                break;
                            }
                        }
                        // Agents: the broad pool, espionage types first, when the special forces' shortfall is the
                        // larger.
                        if (deficit == 0
                            && plan.SpecialForces >= plan.Troops
                            && TrainAgents(game, manager, ref free, used, agentsOrdered))
                        {
                            break;
                        }
                        // The best assault troop up to the attack groups' need, also while the total need is met.
                        if (ai.Doctrine.AssaultShortfall(game, known, deficit) is > 0 and var shortfall
                            && ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, free) is { } assault)
                        {
                            int built = Build(
                                game, CommandType.ProduceTroop, manager, assault, shortfall, ref free, used);
                            Why(manager, built > 0 ? "ordered" : _buildFail);
                            troops += built;
                            if (built > 0)
                            {
                                break;
                            }
                        }
                        int want = deficit > 0 ? deficit : Math.Max(0, ai.Need.Total - troops);
                        Why(manager, want > 0 ? "none buildable" : "need met");
                        if (want > 0
                            && Pick(game, Families.TrainingFacility, Families.Troop, cheapest: true) is { } troop)
                        {
                            if (deficit > 0
                                && own.FirstOrDefault(x => ai.Queries.AtRisk(x)
                                    && x.Contents.Count(y => AiQueries.OwnTroop(y, ai.Side)) < ai.Queries.Keep(x))
                                    is { } risk
                                && manager.TargetKey != risk)
                            {
                                var retarget = new Command(CommandType.SetProductionTarget, ai.Side)
                                {
                                    Targets = [(manager, GroupMode.Object)],
                                    ArgRef = risk,
                                };
                                bool retargeted = ai.Desk.Issue(game, retarget, used);
                                Why(manager, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                                // Troops at the next decision, at the at-risk system.
                                break;
                            }
                            int troopsOrdered = Build(
                                game, CommandType.ProduceTroop, manager, troop, want, ref free, used);
                            Why(manager, troopsOrdered > 0 ? "ordered" : _buildFail);
                            if (deficit > 0)
                            {
                                deficit -= troopsOrdered;
                            }

                            troops += troopsOrdered;
                            if (troopsOrdered > 0)
                            {
                                break;
                            }
                        }
                        if (deficit == 0 && scout is not null)
                        {
                            int built = Build(
                                game, CommandType.ProduceTroop, manager, scout, scoutsMissing, ref free, used);
                            if (built > 0)
                            {
                                Why(manager, "ordered");
                            }

                            scoutsMissing -= built;
                        }
                        if (deficit == 0 && manager.Orders.Count == 0 && !used.Contains(manager))
                        {
                            TrainAgents(game, manager, ref free, used, agentsOrdered);
                        }

                        break;
                    }
                case ManufacturingKind.Ship:
                    {
                        // The free room net of the fighters already queued for the carrier.
                        Fleet? carrier = system.Contents.OfType<Fleet>()
                            .Where(f => f.Owner == ai.Side
                                && f.Existing
                                && f.Completed
                                && !f.Enroute
                                && HangarLeft(f) > 0
                                && FreeHangar(game, f) - hangarOrdered.GetValueOrDefault(f) > 0)
                            .OrderBy(f => f.Key)
                            .FirstOrDefault();
                        SdRecord? fighter = ai.Doctrine.DoctrineFighter(game, known, free)
                            ?? Pick(game, Families.Shipyard, Families.Fighter, cheapest: true);
                        // A carrier with room at this yard gets its fighters first, until all its hangar room is
                        // filled.
                        bool fightersFirst = carrier is not null && fighter is not null;
                        // No carrier here: fighters that can jump for the nearest own carrier with room elsewhere (the
                        // yard's current target first), when the fighter shortfall is not the smaller one.
                        if (carrier is null
                            && plan.Fighters > 0
                            && plan.Fighters >= plan.CapitalShips
                            && ai.Doctrine.DoctrineFighter(game, known, free, jumping: true) is { } jumper
                            && ai.Doctrine.RemoteCarrier(game, manager, system, HangarLeft) is { } remote)
                        {
                            if (manager.TargetKey != remote)
                            {
                                bool retargeted = ai.Desk.Issue(
                                    game,
                                    new Command(CommandType.SetProductionTarget, ai.Side)
                                    {
                                        Targets = [(manager, GroupMode.Object)],
                                        ArgRef = remote,
                                    },
                                    used);
                                Why(manager, "remote carrier: "
                                    + (retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget"));
                            }
                            else
                            {
                                int room = AiQueries.FighterRoom(game, remote, usableHangar);
                                Why(manager, "remote carrier: "
                                    + (BuildFighters(manager, jumper, remote, room, ref free) > 0
                                        ? "ordered"
                                        : _buildFail));
                            }

                            break;
                        }
                        // The role with the largest shortfall.
                        List<SdRecord> ships = ai.Doctrine.DoctrineShip(game, known, free) is { } role ? [role] : [];
                        // The threatened system's fighters at its wing yard, after the carriers' room.
                        if (!fightersFirst
                            && wingYards.TryGetValue(manager, out (StarSystem System, int Want) wing)
                            && WingOrder(game, known, manager, system, wing, ships.FirstOrDefault(), ref free, used))
                        {
                            break;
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
                            // A target left on a fleet that travels, is gone or is elsewhere goes back to the
                            // yard's own system first; the capital ship follows at the next decision.
                            if (StaleTarget(manager, system))
                            {
                                var retarget = new Command(CommandType.SetProductionTarget, ai.Side)
                                {
                                    Targets = [(manager, GroupMode.Object)],
                                    ArgRef = system,
                                };
                                bool retargeted = ai.Desk.Issue(game, retarget, used);
                                Why(manager, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                                break;
                            }
                            bool ordered =
                                Build(game, CommandType.ProduceShip, manager, ships[0], 1, ref free, used) > 0;
                            Why(manager, ordered ? "ordered" : _buildFail);
                            if (ordered)
                            {
                                break;
                            }
                        }
                        if (fighter is null || carrier is null)
                        {
                            // No fighter order here: a target still on a fleet goes back to the yard's own system.
                            if (StaleTarget(manager, system))
                            {
                                var retarget = new Command(CommandType.SetProductionTarget, ai.Side)
                                {
                                    Targets = [(manager, GroupMode.Object)],
                                    ArgRef = system,
                                };
                                bool retargeted = ai.Desk.Issue(game, retarget, used);
                                Why(manager, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            }

                            break;
                        }
                        if (manager.TargetKey != carrier)
                        {
                            bool retargeted = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side)
                            {
                                Targets = [(manager, GroupMode.Object)],
                                ArgRef = carrier,
                            }, used);
                            Why(manager, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            // Fighters at the next decision, into the carrier.
                            break;
                        }
                        Why(manager, BuildFighters(manager, fighter, carrier, FreeHangar(game, carrier), ref free) > 0
                            ? "ordered"
                            : _buildFail);
                        break;
                    }
            }
            free += held;
        }
    }

    /// <summary>
    /// The risk reserve: the most maintenance capacity one own system carries, over the own systems at risk or within
    /// ReachDays of a known enemy fleet (as the wing needs read the threat); 0 when there is none. A system carries the
    /// side's capacity less the capacity without its Mines and Refineries, by the game's rule that the capacity is the
    /// smaller of the Mine and the Refinery capacity (Usable, not suspended).
    /// </summary>
    internal int RiskReserve(GameState game, Known known, List<StarSystem> own)
    {
        bool Counts(GameObject facility, uint family) =>
            facility is Facility { Usable: true, Suspended: false } && facility.Owner == ai.Side
            && Family.Of(facility.Type) == family;
        int mines = game.Facilities.Where(f => Counts(f, Families.Mine)).Sum(f => f.Capacity);
        int refineries = game.Facilities.Where(f => Counts(f, Families.Refinery)).Sum(f => f.Capacity);
        int capacity = Math.Min(mines, refineries);
        var fleets = ai.Queries.EnemyPlaces(game, known).Where(e => known.HasFleets(e, ai.Enemy)).ToList();
        int reserve = 0;
        foreach (StarSystem system in own.Where(s =>
            ai.Queries.AtRisk(s) || fleets.Any(e => Orders.TravelDays(game, e, s, ReachSpeed) <= ReachDays)))
        {
            int Here(uint family) =>
                system.Contents.Where(f => Counts(f, family)).Sum(f => ((Facility)f).Capacity);
            reserve = Math.Max(
                reserve,
                capacity - Math.Min(mines - Here(Families.Mine), refineries - Here(Families.Refinery)));
        }
        return reserve;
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
    /// estimate); the units ordered.
    /// </summary>
    int Build(
        GameState game,
        CommandType type,
        ManufacturingManager manager,
        SdRecord product,
        int count,
        ref int free,
        Claims used)
    {
        int cost = game.MaintenanceCost(product.Common.Ref);
        int units = Math.Min(Math.Min(count, 255), cost == 0 ? count : free / cost);
        if (units <= 0)
        {
            _buildFail = "gated: maintenance";
            return 0;
        }
        var command = new Command(type, ai.Side)
        {
            Targets = [(manager, GroupMode.Object)],
            Fields = [product.Common.Ref, (uint)units],
        };
        ProductionEstimate estimate = Economy.ProductionEstimate(game, command);
        if (!estimate.Valid || estimate.Maintenance > free)
        {
            _buildFail = "refused: estimate";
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
            return 0;
        }
        if (!ai.Desk.Issue(game, command, used))
        {
            _buildFail = ai.Desk.Room ? "refused: validate" : "budget";
            return 0;
        }
        free -= estimate.Maintenance;
        return units;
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
    /// A carrier fleet's free fighter room minus the fighters already queued for it (own shipyards aimed at it).
    /// </summary>
    int FreeHangar(GameState game, Fleet carrier) =>
        AiQueries.FighterRoom(game, carrier, ai.On(V7.UsableHangar)) - ai.Queries.Own(game)
            .SelectMany(x => ScreenViews.Managers(x, ai.Side))
            .Where(x => x.Kind == ManufacturingKind.Ship && x.TargetKey == carrier)
            .Sum(x => x.Orders.Count(o => Family.IsFighter(o.Type)));

    /// <summary>Records why a manager placed no order this decision (measurement only).</summary>
    void Why(ManufacturingManager manager, string reason)
    {
        if (ai.Recorder?.IdleReasons is { } reasons)
        {
            reasons[manager] = reason;
        }
    }

    /// <summary>
    /// Rule 2 at one training facility: the first short type not yet ordered this decision (so the facilities share the
    /// types, espionage first); true when an order was placed.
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

        int built = Build(game, CommandType.ProduceTroop, manager, product, missing, ref free, used);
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
            bool retargeted = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side)
            {
                Targets = [(manager, GroupMode.Object)],
                ArgRef = wing.System,
            }, used);
            Why(manager, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
            return retargeted;
        }
        int built = Build(game, CommandType.ProduceShip, manager, fighter, wing.Want, ref free, used);
        Why(manager, built > 0 ? "ordered" : _buildFail);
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
