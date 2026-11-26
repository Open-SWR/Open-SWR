using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 3: production; computes the sector map the later steps use. Also the fighter wings for the threatened systems and the
/// training of the special-force pool. Owns the late-economy flag (saved as "economyOnly").
/// </summary>
internal sealed class ProductionStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>Late economy: construction yards order only Mines and Refineries (set below 10 % free maintenance, cleared above 25 %; saved).</summary>
    internal bool EconomyOnly { get; private set; }

    /// <summary>The production plan of the current decision; not saved.</summary>
    internal ProductionPlan CurrentPlan { get; private set; } = new("expansion", 0, 0, 0, 0, 0);

    /// <summary>Why the last <see cref="Build"/> placed nothing (measurement).</summary>
    string _buildFail = "";

    /// <inheritdoc/>
    public string Part => "production";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "production";
        c.Map = ai.Queries.Sectors(c.Game);
        Production(c.Game, c.K, c.Used, c.Deficit, c.Map);
    }

    /// <summary>
    /// Rule 3. Construction yards first, then the other managers by their category's weighted shortfall (training: troops
    /// or special forces; shipyards: capital ships or fighters), highest first. Construction yards: a training facility when the side
    /// has none; else a shield or battery for a system that wants one (<see cref="DefenceSites"/>); else, with the free
    /// maintenance at 25 % of the capacity or more, a production facility (<see cref="ProductionFacility"/>) at the safe own system
    /// with room, interior before border, highest value first; else, below 25 %, whichever of Mine / Refinery has the lower total
    /// capacity, nearest the yard. Training facilities: troops for the garrisons still missing at the systems at risk, then the higher
    /// shortfall of scouting units and troops. Shipyards: the higher shortfall of capital ships (the strongest that fits) and fighters
    /// (for an own carrier in its system with room). Every order fits the free maintenance (the production window's estimate).
    /// </summary>
    internal void Production(GameState game, Known k, Claims used, int deficit, SectorMap map)
    {
        SideState state = game.Sides[ai.Side];
        ai.Recorder?.IdleReasons?.Clear();
        HashSet<uint> reconTypes = ReconTypes(game, ai.Side);
        int scoutsMissing = ai.CharacterMissions.ScoutUnitsMissing(game, map);
        // no training facility, neither Usable nor on its way (under construction, or Completed and still travelling from
        // the yard to its site: Enroute, not yet Usable) (own facilities: real state)
        bool trainingWanted = !game.Facilities.Any(f => f.Owner == ai.Side && f.Existing && Family.Of(f.Type) == Families.TrainingFacility);
        // late economy: below 10 % free maintenance only economy facilities, until back above 25 %
        int free0 = state.MaintenanceCapacity - state.MaintenanceAllocated;
        if (10 * free0 < state.MaintenanceCapacity)
        {
            EconomyOnly = true;
        }
        else if (4 * free0 > state.MaintenanceCapacity)
        {
            EconomyOnly = false;
        }

        StarSystem? homeOrigin = map.Home is { } home ? game.Systems.Where(x => x.Sector == home).OrderBy(x => x.Key).First() : null;
        int free = state.MaintenanceCapacity - state.MaintenanceAllocated, capacity = state.MaintenanceCapacity;
        List<StarSystem> own = ai.Queries.Own(game);
        int troops = ai.Queries.OwnTroops(game);
        ProductionPlan plan = CurrentPlan = ai.Doctrine.Plan(game, k, map);
        var agentsOrdered = new HashSet<uint>(); // the agent types ordered this decision (each facility takes the next short type)
        List<(StarSystem? Site, SdRecord? Product)> defenceSites = ai.Doctrine.DoctrineDefenceSites(game, k);
        defenceSites.AddRange(ai.RimDefenceSites(game)); // a shield and a gun at the rim drops before facilities
        // fighters ordered into each carrier this decision: the orders run only after the decision, so two yards would otherwise
        // both fill the same free room and the later order is refused at execution (category 20, code 1)
        var hangarOrdered = new Dictionary<Fleet, int>();
        int HangarLeft(Fleet f) => FighterRoom(game, f) - hangarOrdered.GetValueOrDefault(f);
        int BuildFighters(ManufacturingManager m, SdRecord fighter, Fleet carrier, int count, ref int free)
        {
            int n = Build(game, CommandType.ProduceShip, m, fighter, count - hangarOrdered.GetValueOrDefault(carrier), ref free, used);
            hangarOrdered[carrier] = hangarOrdered.GetValueOrDefault(carrier) + n;
            return n;
        }
        // facilities ordered into each system this decision; several yards would otherwise take the same last energy
        // slot and the later orders are refused at execution (category 144, code 1)
        var energyOrdered = new Dictionary<StarSystem, int>();
        int EnergyLeft(StarSystem x) => x.Energy - x.UsedEnergy - energyOrdered.GetValueOrDefault(x);
        Dictionary<ManufacturingManager, (StarSystem System, int Want)> wingYards = WingYards(game, k, used);
        var enemies = game.Systems.Where(x => Knowledge.See(game, x, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy).ToList();
        bool Border(StarSystem x) => enemies.Any(e => Orders.TravelDays(game, x, e, 100) <= ReachDays);
        Sector? home2 = map.Home;
        int Capacity(uint family) => game.Facilities.Where(f => f.Owner == ai.Side && Family.Of(f.Type) == family && f.Usable && !f.Suspended).Sum(f => f.Capacity);
        double Score(ManufacturingKind kind) => kind switch
        {
            ManufacturingKind.Construction => double.MaxValue,
            ManufacturingKind.Training => Math.Max(plan.Troops, plan.SpecialForces),
            _ => Math.Max(plan.CapitalShips, plan.Fighters),
        };
        foreach ((StarSystem? s, ManufacturingManager? m) in own.SelectMany(s => ScreenViews.Managers(s, ai.Side).Select(m => (s, m)))
                     .OrderByDescending(x => Score(x.m.Kind)).ToList()) // stable: else system order
        {
            if (!ai.Desk.Room)
            {
                if (ai.Recorder?.IdleReasons is { } reasons)
                {
                    foreach ((StarSystem _, ManufacturingManager? rest) in own.SelectMany(x => ScreenViews.Managers(x, ai.Side).Select(y => (x, y))).Where(x => !reasons.ContainsKey(x.y)))
                    {
                        Why(rest, rest.Orders.Count > 0 ? "busy" : "budget");
                    }
                }

                return;
            }
            if (used.Contains(m) || m.Orders.Count > 0 || !Economy.Members(m).Any(f => !f.Suspended))
            {
                Why(m, m.Orders.Count > 0 ? "busy" : used.Contains(m) ? "used" : Economy.Members(m).Any() ? "suspended" : "no facility");
                continue;
            }
            Why(m, "no order");
            switch (m.Kind)
            {
                case ManufacturingKind.Construction:
                    {
                        SdRecord? facility = null;
                        StarSystem? site = null;
                        if (EconomyOnly)
                        { } // straight to the economy facilities below
                        else if (trainingWanted && TrainingFacility(game, free) is { } t)
                        {
                            // a training facility goes to the own system nearest the home sector with room; one at a time
                            facility = t;
                            site = own.Where(x => EnergyLeft(x) > 0).OrderBy(map.RingOf).ThenBy(x => homeOrigin is null ? 0 : Orders.Distance(homeOrigin, x)).ThenBy(x => x.Key).FirstOrDefault();
                            trainingWanted = false;
                        }
                        else if (defenceSites.FirstOrDefault() is var (at, product) && at is not null && game.MaintenanceCost(product!.Common.Ref) <= free)
                        {
                            (facility, site) = (product, at); // a shield or battery where the priority wants one
                            defenceSites.RemoveAt(0);
                        }
                        else if (4 * free >= capacity && ai.Doctrine.ProductionFacility(game, free) is { } p)
                        {
                            facility = p; // production facilities first
                            site = own.Where(x => EnergyLeft(x) > 0 && !ai.Queries.AtRisk(x)).OrderBy(x => Border(x) ? 1 : 0).ThenByDescending(x => ai.SystemValues.Value(game, x, home2)).ThenBy(x => x.Key).FirstOrDefault();
                        }
                        if (ai.Recorder?.IdleReasons is not null && facility is null && !EconomyOnly && 4 * free >= capacity)
                        {
                            Why(m, ai.Doctrine.ProductionFacility(game, int.MaxValue) is null ? "gated: production facility busy-manager + mine 25 %" : "gated: production facility maintenance + mine 25 %");
                        }

                        if (facility is null && (EconomyOnly || 4 * free < capacity))
                        {
                            uint family = Capacity(Families.Mine) <= Capacity(Families.Refinery) ? Families.Mine : Families.Refinery;
                            facility = Pick(game, Families.ConstructionYard, family);
                            if (facility is null)
                            {
                                Why(m, "none buildable");
                            }
                            // the own system with the most free room for it (a Mine needs a raw-material and an energy slot, a
                            // Refinery an energy slot); the yard's current site first when it has room (no retarget), then nearest the yard
                            int RoomFor(StarSystem x) => family == Families.Mine ? Math.Min(x.RawMaterials - x.UsedRaw, EnergyLeft(x)) : EnergyLeft(x);
                            site = own.Where(x => RoomFor(x) > 0).OrderBy(x => x == m.TargetKey ? 0 : 1).ThenByDescending(RoomFor)
                                    .ThenBy(x => Orders.Distance(x, s)).ThenBy(x => x.Key).FirstOrDefault();
                        }
                        if (facility is not null && site is null)
                        {
                            Why(m, "no site");
                        }

                        if (facility is null || site is null)
                        {
                            break;
                        }

                        if (m.TargetKey != site)
                        {
                            bool moved = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = site }, used);
                            if (moved)
                            {
                                energyOrdered[site] = energyOrdered.GetValueOrDefault(site) + 1; // the slot this yard will order next
                            }

                            Why(m, moved ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            break; // the order follows at the next decision, once the TargetKey has moved (validation places at the current one)
                        }
                        if (EnergyLeft(site) <= 0)
                        {
                            Why(m, "no energy left");
                            break;
                        }
                        int ordered = Build(game, CommandType.ProduceFacility, m, facility, 1, ref free, used);
                        energyOrdered[site] = energyOrdered.GetValueOrDefault(site) + ordered;
                        Why(m, ordered > 0 ? "ordered" : _buildFail);
                        break;
                    }
                case ManufacturingKind.Training:
                    {
                        SdRecord? scout = scoutsMissing > 0 ? Research.Buildable(game, ai.Side, Families.TrainingFacility).Where(r => reconTypes.Contains(r.Common.Ref))
                            .OrderBy(r => game.MaintenanceCost(r.Common.Ref)).ThenBy(r => r.Common.Ref).FirstOrDefault() : null;
                        // the garrisons at risk first; then scouting units when their shortfall is the larger
                        if (deficit == 0 && scout is not null && plan.SpecialForces >= plan.Troops)
                        {
                            int built = Build(game, CommandType.ProduceTroop, m, scout, scoutsMissing, ref free, used);
                            Why(m, built > 0 ? "ordered" : _buildFail);
                            scoutsMissing -= built;
                            if (built > 0)
                            {
                                break;
                            }
                        }
                        // agents: the broad pool, espionage types first, when the special forces' shortfall is the larger
                        if (deficit == 0 && plan.SpecialForces >= plan.Troops && TrainAgents(game, m, ref free, used, agentsOrdered))
                        {
                            break;
                        }
                        // the best assault troop up to the attack groups' need, also while the total need is met
                        if (ai.Doctrine.AssaultShortfall(game, deficit) is > 0 and var shortfall && ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, free) is { } assault)
                        {
                            int built = Build(game, CommandType.ProduceTroop, m, assault, shortfall, ref free, used);
                            Why(m, built > 0 ? "ordered" : _buildFail);
                            troops += built;
                            if (built > 0)
                            {
                                break;
                            }
                        }
                        int want = deficit > 0 ? deficit : Math.Max(0, ai.Need.Total - troops);
                        Why(m, want > 0 ? "none buildable" : "need met");
                        if (want > 0 && Pick(game, Families.TrainingFacility, Families.Troop, cheapest: true) is { } troop)
                        {
                            if (deficit > 0 && own.FirstOrDefault(x => ai.Queries.AtRisk(x) && x.Contents.Count(y => AiQueries.OwnTroop(y, ai.Side)) < ai.Queries.Keep(x)) is { } risk && m.TargetKey != risk)
                            {
                                Why(m, ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = risk }, used) ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                                break; // troops at the next decision, at the at-risk system
                            }
                            int n = Build(game, CommandType.ProduceTroop, m, troop, want, ref free, used);
                            Why(m, n > 0 ? "ordered" : _buildFail);
                            if (deficit > 0)
                            {
                                deficit -= n;
                            }

                            troops += n;
                            if (n > 0)
                            {
                                break;
                            }
                        }
                        if (deficit == 0 && scout is not null)
                        {
                            int built = Build(game, CommandType.ProduceTroop, m, scout, scoutsMissing, ref free, used);
                            if (built > 0)
                            {
                                Why(m, "ordered");
                            }

                            scoutsMissing -= built;
                        }
                        if (deficit == 0 && m.Orders.Count == 0 && !used.Contains(m))
                        {
                            TrainAgents(game, m, ref free, used, agentsOrdered);
                        }

                        break;
                    }
                case ManufacturingKind.Ship:
                    {
                        // the free room net of the fighters already queued for the carrier
                        Fleet? carrier = s.Contents.OfType<Fleet>().Where(f => f.Owner == ai.Side && f.Existing && f.Completed && !f.Enroute && HangarLeft(f) > 0
                            && FreeHangar(game, f) - hangarOrdered.GetValueOrDefault(f) > 0)
                            .OrderBy(f => f.Key).FirstOrDefault();
                        SdRecord? fighter = ai.Doctrine.DoctrineFighter(game, k, free) ?? Pick(game, Families.Shipyard, Families.Fighter, cheapest: true);
                        // a carrier with room at this yard gets its fighters first, until all its hangar room is filled
                        bool fightersFirst = carrier is not null && fighter is not null;
                        // no carrier here: fighters that can jump for the nearest own carrier with room elsewhere (the yard's
                        // current target first), when the fighter shortfall is not the smaller one
                        if (carrier is null && plan.Fighters > 0 && plan.Fighters >= plan.CapitalShips
                            && ai.Doctrine.DoctrineFighter(game, k, free, jumping: true) is { } jumper && ai.Doctrine.RemoteCarrier(game, m, s, HangarLeft) is { } remote)
                        {
                            if (m.TargetKey != remote)
                            {
                                ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = remote }, used);
                            }
                            else
                            {
                                BuildFighters(m, jumper, remote, FighterRoom(game, remote), ref free);
                            }

                            break;
                        }
                        var buildable = Research.Buildable(game, ai.Side, Families.Shipyard).Where(r => Family.IsCapitalShip(r.Common.Ref) && !DeathStar.IsDeathStar(r.Common.Ref)).ToList();
                        List<SdRecord> ships = ai.Doctrine.DoctrineShip(game, k, free) is { } role ? [role] : []; // the role with the largest shortfall
                                                                                                                  // the threatened system's fighters at its wing yard, after the carriers' room
                        if (!fightersFirst && wingYards.TryGetValue(m, out (StarSystem System, int Want) wing)
                            && WingOrder(game, k, m, s, wing, ships.FirstOrDefault(), ref free, used))
                        {
                            break;
                        }

                        Why(m, ships.Count > 0 ? "refused" : buildable.Count > 0 ? "gated: maintenance" : "none buildable");
                        if (!fightersFirst && ships.Count > 0)
                        {
                            // a target left on a fleet that travels, is gone or is elsewhere goes back to the
                            // yard's own system first; the capital ship follows at the next decision
                            if (StaleTarget(m, s))
                            {
                                Why(m, ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = s }, used) ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                                break;
                            }
                            bool ordered = Build(game, CommandType.ProduceShip, m, ships[0], 1, ref free, used) > 0;
                            Why(m, ordered ? "ordered" : _buildFail);
                            if (ordered)
                            {
                                break;
                            }
                        }
                        if (fighter is null || carrier is null)
                        {
                            // no fighter order here: a target still on a fleet goes back to the yard's own system
                            if (StaleTarget(m, s))
                            {
                                Why(m, ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = s }, used) ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            }

                            break;
                        }
                        if (m.TargetKey != carrier)
                        {
                            Why(m, ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = carrier }, used) ? "retarget" : ai.Desk.Room ? "refused" : "budget");
                            break; // fighters at the next decision, into the carrier
                        }
                        Why(m, BuildFighters(m, fighter, carrier, FreeHangar(game, carrier), ref free) > 0 ? "ordered" : _buildFail);
                        break;
                    }
            }
        }
    }

    /// <summary>
    /// The training facility a construction yard would order now, or null: buildable, its maintenance within
    /// <paramref name="free"/>, and no manufacturing waiting for refined material (the Refinery comes first then). Whether the side
    /// already has one is the caller's test.
    /// </summary>
    internal SdRecord? TrainingFacility(GameState game, int free) =>
        game.Sides[ai.Side].ManufacturingWaitList.Count == 0 && Pick(game, Families.ConstructionYard, Families.TrainingFacility) is { } t && game.MaintenanceCost(t.Common.Ref) <= free ? t : null;

    /// <summary>The buildable product of the manager family in [family, family + 4) (the strongest, or the cheapest in maintenance).</summary>
    internal SdRecord? Pick(GameState game, uint manager, uint family, bool cheapest = false)
    {
        IEnumerable<SdRecord> list = Research.Buildable(game, ai.Side, manager).Where(r => Family.Of(r.Common.Ref) >= family && Family.Of(r.Common.Ref) < family + (family is Families.Troop or Families.Fighter ? 4u : 1u));
        return (cheapest ? list.OrderBy(r => game.MaintenanceCost(r.Common.Ref)) : list.OrderByDescending(r => game.MaintenanceCost(r.Common.Ref))).ThenBy(r => r.Common.Ref).FirstOrDefault();
    }

    /// <summary>A production order of up to <paramref name="count"/> units the free maintenance allows (the production window's estimate); the units ordered.</summary>
    int Build(GameState game, CommandType type, ManufacturingManager m, SdRecord product, int count, ref int free, Claims used)
    {
        int cost = game.MaintenanceCost(product.Common.Ref);
        int n = Math.Min(Math.Min(count, 255), cost == 0 ? count : free / cost);
        if (n <= 0)
        {
            _buildFail = "gated: maintenance";
            return 0;
        }
        var c = new Command(type, ai.Side) { Targets = [(m, GroupMode.Object)], Fields = [product.Common.Ref, (uint)n] };
        ProductionEstimate estimate = Economy.ProductionEstimate(game, c);
        if (!estimate.Valid || estimate.Maintenance > free)
        {
            _buildFail = "refused: estimate";
            if (ai.Recorder is { IdleReasons: not null, RefusedEstimates: { } refusedEstimates })
            {
                SideState side = game.Sides[ai.Side];
                StarSystem? targetSystem = m.TargetKey as StarSystem ?? m.TargetKey?.System;
                refusedEstimates.Add(new(game.Day, m, product.Common.Ref, n, Orders.Validate(game, c),
                    c.Targets.Select(t => t.Target).OfType<ManufacturingManager>().Any(x => Economy.EstimateDays(game, x, product.Common.Ref, n, false) is null),
                    estimate.Maintenance > free, free, side.MaintenanceCapacity - side.MaintenanceAllocated, targetSystem == m.System,
                    m.TargetKey?.Owner ?? Owner.Neutral, m.Orders.Count > 0));
            }
            return 0;
        }
        if (!ai.Desk.Issue(game, c, used))
        {
            _buildFail = ai.Desk.Room ? "refused: validate" : "budget";
            return 0;
        }
        free -= estimate.Maintenance;
        return n;
    }

    /// <summary>
    /// A shipyard's target that is not its own system and is Enroute, Destroyed or not in the yard's system (a
    /// fleet that left: capital-ship orders would be placed there and refused).
    /// </summary>
    static bool StaleTarget(ManufacturingManager m, StarSystem s) =>
        m.TargetKey is { } t && t != s && (t.Enroute || t.Destroyed || (t as StarSystem ?? t.System) != s);

    /// <summary>A carrier fleet's free fighter room minus the fighters already queued for it (own shipyards aimed at it).</summary>
    int FreeHangar(GameState game, Fleet carrier) =>
        FighterRoom(game, carrier) - ai.Queries.Own(game).SelectMany(x => ScreenViews.Managers(x, ai.Side)).Where(x => x.Kind == ManufacturingKind.Ship && x.TargetKey == carrier)
            .Sum(x => x.Orders.Count(o => Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters));

    void Why(ManufacturingManager m, string reason)
    {
        if (ai.Recorder?.IdleReasons is { } reasons)
        {
            reasons[m] = reason;
        }
    }

    /// <summary>
    /// Rule 2 at one training facility: the first short type not yet ordered this decision (so the facilities share the types,
    /// espionage first); true when an order was placed.
    /// </summary>
    bool TrainAgents(GameState game, ManufacturingManager m, ref int free, Claims used, HashSet<uint> ordered)
    {
        List<(AgentType Type, int Missing)> shortfall = ai.CharacterMissions.PoolShortfall(game);
        if (shortfall.Count == 0)
        {
            return false;
        }

        (AgentType? type, int missing) = shortfall.FirstOrDefault(x => !ordered.Contains(x.Type.Record.Common.Ref)) is { Type: not null } x ? x : shortfall[0];
        if (game.Definitions.Resolve(type.Record.Common.Ref) is not { } product)
        {
            return false;
        }

        int built = Build(game, CommandType.ProduceTroop, m, product, missing, ref free, used);
        if (built <= 0)
        {
            return false;
        }

        ordered.Add(type.Record.Common.Ref);
        ai.NoteTrained(game); // measurement only
        Why(m, "ordered");
        return true;
    }

    /// <summary>
    /// The own systems short of their fighter garrison target, by priority (value x (1 + known enemy units in reach)), with the
    /// shortfall: target - own fighters in the system (queued and travelling ones included: they are placed at the order). A
    /// blockaded system is left out.
    /// </summary>
    internal List<(StarSystem System, int Want)> WingNeeds(GameState game, Known k)
    {
        var places = ai.EnemyPlaces(game, k).Where(e => k.Fleets(e, ai.Enemy).Count > 0).ToList();
        var needs = new List<(StarSystem System, int Want, int Enemy)>();
        foreach (StarSystem? s in ai.Queries.Own(game).Where(s => !s.Blockade))
        {
            var units = places.Where(e => Orders.TravelDays(game, e, s, 100) <= ReachDays).SelectMany(e => k.Fleets(e, ai.Enemy)).SelectMany(f => k.Contents(f)).ToList();
            int enemy = units.Count(v => Family.IsCapitalShip(v.Object.Type) || v.In(Families.Fighter, Families.Headquarters)) + units.Sum(v => k.Contents(v.Object).Count(c => c.In(Families.Fighter, Families.Headquarters)));
            if (enemy == 0)
            {
                continue;
            }

            int have = s.Contents.Count(x => x.Owner == ai.Side && Family.Of(x.Type) is >= Families.Fighter and < Families.Headquarters);
            if (WingTarget(enemy) > have)
            {
                needs.Add((s, WingTarget(enemy) - have, enemy));
            }
        }
        return [.. needs.OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref) * (1 + x.Enemy)).ThenBy(x => x.System.Key).Select(x => (x.System, x.Want))];
    }

    /// <summary>
    /// The wing yards: per system of <see cref="WingNeeds"/> in priority order, the idle ship manager with a working shipyard in
    /// the own system nearest to it (a manager serves one system).
    /// </summary>
    internal Dictionary<ManufacturingManager, (StarSystem System, int Want)> WingYards(GameState game, Known k, Claims used)
    {
        var yards = new Dictionary<ManufacturingManager, (StarSystem, int)>();
        var managers = ai.Queries.Own(game).SelectMany(s => ScreenViews.Managers(s, ai.Side).Where(m => m.Kind == ManufacturingKind.Ship && m.Orders.Count == 0 && !used.Contains(m)
                && Economy.Members(m).Any(f => !f.Suspended))
            .Select(m => (System: s, Manager: m))).ToList();
        foreach ((StarSystem System, int Want) need in WingNeeds(game, k))
        {
            ManufacturingManager? nearest = managers.Where(x => !yards.ContainsKey(x.Manager)).OrderBy(x => Orders.Distance(x.System, need.System)).ThenBy(x => x.System.Key)
                .Select(x => x.Manager).FirstOrDefault();
            if (nearest is null)
            {
                break;
            }

            yards[nearest] = need;
        }
        return yards;
    }

    /// <summary>
    /// A wing yard's turn: the fighter (<see cref="DoctrineFighter"/>, one that can jump when the system is elsewhere; else the
    /// cheapest at the yard's own system), unless the maintenance cannot pay both it and <paramref name="ship"/> and own fighters
    /// >= own capital ships x 2. Retargets the yard first (the fighters follow at the next decision). True: the yard's turn is used.
    /// </summary>
    bool WingOrder(GameState game, Known k, ManufacturingManager m, StarSystem s, (StarSystem System, int Want) wing, SdRecord? ship, ref int free, Claims used)
    {
        bool here = wing.System == s;
        if ((ai.Doctrine.DoctrineFighter(game, k, free, jumping: !here) ?? (here ? Pick(game, Families.Shipyard, Families.Fighter, cheapest: true) : null)) is not { } fighter)
        {
            return false;
        }

        if (ship is not null && game.MaintenanceCost(fighter.Common.Ref) * wing.Want + game.MaintenanceCost(ship.Common.Ref) > free)
        {
            var units = game.Created.Where(o => o.Owner == ai.Side && o.Existing).ToList();
            if (units.Count(o => Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters) >= 2 * units.Count(o => Family.IsCapitalShip(o.Type)))
            {
                return false;
            }
        }
        if (m.TargetKey != wing.System)
        {
            bool retargeted = ai.Desk.Issue(game, new Command(CommandType.SetProductionTarget, ai.Side) { Targets = [(m, GroupMode.Object)], ArgRef = wing.System }, used);
            Why(m, retargeted ? "retarget" : ai.Desk.Room ? "refused" : "budget");
            return retargeted;
        }
        int n = Build(game, CommandType.ProduceShip, m, fighter, wing.Want, ref free, used);
        Why(m, n > 0 ? "ordered" : _buildFail);
        return n > 0;
    }

    /// <inheritdoc/>
    public void Save(JsonObject j)
    {
        if (EconomyOnly)
        {
            j["economyOnly"] = true;
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject j)
    {
        EconomyOnly = (bool?)j["economyOnly"] ?? false;
    }
}
