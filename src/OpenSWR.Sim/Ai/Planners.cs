namespace OpenSWR.Sim.Ai;

/// <summary>
/// Planner type numbers (the planner's type field, an int in the save format). Planners 4, 8, 9, 12 and 13 are declared
/// in their own files and are constructed through the factory in <see cref="ComputerController"/>.
/// </summary>
public enum PlannerType
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>Planner 1: construction yards, Mines and Refineries.</summary>
    Construction,
    /// <summary>Planner 2: Mines and Refineries with their own construction role.</summary>
    Mine,
    /// <summary>Planner 3: defences (surplus, shortfall and the facility template).</summary>
    Defence,
    /// <summary>Planner 4: mission operations.</summary>
    MissionOperation,
    /// <summary>Planner 5: special forces (training facilities).</summary>
    SpecialForce,
    /// <summary>Planner 6: troops (moves and training facilities).</summary>
    Troop,
    /// <summary>Planner 7: fighters for systems (moves and shipyards).</summary>
    SystemFighter,
    /// <summary>Planner 8: fleet operations.</summary>
    FleetOperation,
    /// <summary>Planner 9: fleet tasks.</summary>
    FleetTask,
    /// <summary>Planner 10: fighters for fleets (shipyards).</summary>
    FleetFighter,
    /// <summary>Planner 11: capital ships (moves and shipyards).</summary>
    CapitalShip,
    /// <summary>Planner 12: character operations.</summary>
    CharacterOperation,
    /// <summary>Planner 13: strategy (mode choice, theaters, headquarters).</summary>
    Strategy,
    /// <summary>Planner 14: names of own capital ships.</summary>
    Naming,
}

/// <summary>
/// Turn slots of the producer-facility turn: the index into the model's turn requests and the turn value.
/// </summary>
public enum TurnSlot
{
    /// <summary>Planner 1.</summary>
    Construction,
    /// <summary>Planner 2.</summary>
    Mine,
    /// <summary>Planner 6.</summary>
    Troop,
    /// <summary>Planner 10.</summary>
    FleetFighter,
    /// <summary>Planner 7.</summary>
    Fighter,
    /// <summary>Planner 5.</summary>
    SpecialForce,
    /// <summary>Planner 11.</summary>
    CapitalShip,
    /// <summary>Planner 3.</summary>
    Defence,
}

/// <summary>
/// Shared site slots of the role-list recheck (the model's site slots): the site each production planner
/// keeps for the others to fall back on. None = the planner has no own slot (planners 1, 2, 3).
/// </summary>
public enum SiteSlot
{
    /// <summary>The planner has no own site slot.</summary>
    None,
    /// <summary>Planner 6's training site.</summary>
    Troop,
    /// <summary>Planner 5's training site.</summary>
    SpecialForce,
    /// <summary>Planner 7's shipyard site.</summary>
    Fighter,
    /// <summary>Planner 10's shipyard site.</summary>
    FleetFighter,
    /// <summary>Planner 11's shipyard site.</summary>
    CapitalShip,
}

/// <summary>
/// Clone parameters of the producer-facility template: role, producer kind and its count, product mask, turn bit, N
/// sector list (need, value), N system list (exclude mask, value, second value), facility budget (p, g, maintenance), T
/// variant (by distance, else planner 5's role-construction-yard list).
/// </summary>
public sealed record Clone(SystemRole Role, ManufacturingKind Kind, Func<AiSystem, int> Count, ProductFilter Producer,
    TurnSlot TurnSlot, Func<AiSector, bool> SectorBit,
    Func<AiSector, int> SectorValue, Func<AiSystem, bool> SystemExclude, Func<AiSystem, int> SystemValue,
        Func<AiSystem, int> SecondValue, int Percent, int SharePercent,
    Func<AiSystem, int> Field, bool TurnByDistance = true, bool BothSectorLists = false);

/// <summary>
/// Phase numbers of the production planners, the values the original stores in the phase field.
/// <see cref="Planner.Phase"/> stays int (save format, traces), so code casts these at each use.
/// </summary>
public enum PlannerPhase
{
    /// <summary>
    /// Phase 0: the run's first phase (planner 1 walks its list here); for the others, not started yet.
    /// </summary>
    Start,
    /// <summary>Planner 2: Mine site.</summary>
    Mine,
    /// <summary>Planner 2: Refinery site.</summary>
    Refinery,
    /// <summary>The shared facility template (planners 1-3, 5-7, 10, 11).</summary>
    Facility,
    /// <summary>Planner 3: surplus site and the scrap of excess defences.</summary>
    DefenceSurplus,
    /// <summary>Planner 3: shortfall site and the scrap or order that follows it.</summary>
    DefenceShortfall,
    /// <summary>Planner 6: the four troop-move steps.</summary>
    TroopMove,
    /// <summary>Planner 6: troop production.</summary>
    TroopProduction,
    /// <summary>Planner 7: fighter moves.</summary>
    FighterMove,
    /// <summary>Planner 7: fighter production.</summary>
    FighterProduction,
    /// <summary>
    /// Planner 10: unit phase (fleet fighters). The original gives this phase only an internal number; its meaning is
    /// unknown.
    /// </summary>
    FleetFighter,
    /// <summary>Planner 5: special-force production and the character order.</summary>
    SpecialForce,
    /// <summary>Planner 11: capital-ship moves.</summary>
    CapitalMove,
    /// <summary>Planner 11: capital-ship production.</summary>
    CapitalProduction,
}

/// <summary>
/// States of the facility template (facility phase), shared by planners 2, 3, 5, 6, 7, 10 and 11. Planner 1 has its own
/// states (<see cref="ConstructionPlanner"/>). Start is the entry state of every machine (0).
/// </summary>
public enum TemplateStep
{
    /// <summary>Entered at state 0 (planners 5, 7): an empty first call.</summary>
    Start,
    /// <summary>N: new construction system.</summary>
    NewSystem,
    /// <summary>T: the turn site.</summary>
    Turn,
    /// <summary>F: scrap the other producer kinds in the build system.</summary>
    ScrapOthers,
    /// <summary>G: order count.</summary>
    Count,
    /// <summary>H: scrap one producer of the own list.</summary>
    ScrapOne,
    /// <summary>SetProductionTarget command: set the production target.</summary>
    SetTarget,
    /// <summary>ProduceFacility command: produce the facility.</summary>
    Produce,
    /// <summary>C: request, then D (hub).</summary>
    Request,
}

/// <summary>
/// Shared machinery of the production planners: own role list, list picks, commands, and the
/// producer-facility template steps R, N, T, F, G, H, SetProductionTarget / ProduceFacility, C, D with the
/// facility-phase state machine.
/// </summary>
public abstract class ProductionPlanner(PlannerType type) : Planner(type)
{
    /// <summary>The planner's own list of role systems (a key tree: key order).</summary>
    public SortedSet<StarSystem> List { get; } = new(Comparer<StarSystem>.Create((a, b) => a.Ref.CompareTo(b.Ref)));
    /// <summary>The planner's producer-facility template parameters.</summary>
    protected abstract Clone Template { get; }

    /// <summary>
    /// Facility phase: the build system, the borrowed construction manager (T), usable yards, product and count.
    /// </summary>
    public StarSystem? Build { get; protected set; }
    /// <summary>The borrowed construction manager that builds for the facility.</summary>
    public ManufacturingManager? Builder { get; protected set; }
    int _usable;
    /// <summary>
    /// Order count and product of the facility template: the planner's own count and product fields; planner 3 shares
    /// them.
    /// </summary>
    protected int _fCount;
    /// <summary>Product of the facility template, with the count above.</summary>
    protected uint _fProduct;
    // Hub set.
    StarSystem? _hub;

    /// <summary>The current phase as its enum (<see cref="Planner.Phase"/> is int).</summary>
    protected PlannerPhase CurrentPhase => (PlannerPhase)Phase;

    /// <summary>An own fleet that is free.</summary>
    protected static bool OwnFree(AiFleet f) => f.Own && f.Free;
    /// <summary>An own ship that is free.</summary>
    protected static bool OwnFreeShip(AiShip s) => s.Own && s.Free;
    /// <summary>An own garrison fleet with fighter room.</summary>
    protected static bool HeldWithRoom(AiFleet f) => f.Own && f.Garrison && f.HasFighterRoom;
    /// <summary>An own free fleet with fighter room.</summary>
    protected static bool FreeWithRoom(AiFleet f) => f.Own && f.Free && f.HasFighterRoom;
    /// <summary>An own system.</summary>
    protected static bool Own(AiSystem r) => r.Own;
    /// <summary>No Uprising, no Blockade.</summary>
    protected static bool Calm(AiSystem r) => !r.Unrest;


    /// <summary>Ends the run and returns to the start phase and step.</summary>
    protected void Finish() => (Phase, State, Done) = ((int)PlannerPhase.Start, (int)TemplateStep.Start, true);

    /// <summary>The system's manager of the kind, or null without a system.</summary>
    protected static ManufacturingManager? ManagerOf(StarSystem? s, ManufacturingKind kind) => s?.Managers[(int)kind];
    /// <summary>The system's manager of the producer kind is idle over a Usable producer.</summary>
    protected static bool IsIdle(AiSystem r, ManufacturingKind k) => k switch
    {
        ManufacturingKind.Ship => r.IdleShipyard,
        ManufacturingKind.Training => r.IdleTraining,
        _ => r.IdleConstruction,
    };
    /// <summary>
    /// A role of the producer kind (construction: the roles of planners 1-3; Inferred for the template's F step).
    /// </summary>
    protected static bool HasRoleFor(AiSystem r, ManufacturingKind k) => k switch
    {
        ManufacturingKind.Ship => r.ShipyardRole,
        ManufacturingKind.Training => r.TrainingRole,
        _ => r.AnyConstructionRole,
    };
    // Clone parameters.
    /// <summary>Shipyard count of the system.</summary>
    protected static int ShipyardsOf(AiSystem r) => r.Shipyards;
    /// <summary>Training facility count of the system.</summary>
    protected static int TrainingOf(AiSystem r) => r.TrainingFacilities;
    /// <summary>Construction yard count of the system.</summary>
    protected static int YardsOf(AiSystem r) => r.ConstructionYards;
    /// <summary>Free slots of the system.</summary>
    protected static int FreeSlotsOf(AiSystem r) => r.FreeSlots;
    /// <summary>Producer family of a manufacturing kind.</summary>
    protected static uint FamilyOf(ManufacturingKind k) => k switch
    {
        ManufacturingKind.Ship => Families.Shipyard,
        ManufacturingKind.Training => Families.TrainingFacility,
        _ => Families.ConstructionYard
    };
    /// <summary>Troop regiment families [Troop, CapitalShip).</summary>
    protected static readonly uint[] TroopFamilies = [Families.Troop, Families.Troop + 1, Families.Troop + 2,
        Families.Troop + 3];
    /// <summary>Fighter squadron families [Fighter, Headquarters).</summary>
    protected static readonly uint[] FighterFamilies = [Families.Fighter, Families.Fighter + 1, Families.Fighter + 2,
        Families.Fighter + 3];

    /// <summary>
    /// Usable objects of the families, in the container's view contents (key order), owned by the side in its view.
    /// </summary>
    protected static List<GameObject> Usable(WorldModel m, GameObject s, params uint[] families) =>
        [.. m.Contents(s).Where(x => families.Contains(Family.Of(x.Type)) && m.Usable(x) && m.See(x).Owner == m.Side)];

    /// <summary>
    /// Pick a sector from the sector lists, then a system in it from the system lists (stacks rebuilt per pick).
    /// </summary>
    protected static AiSystem? SectorThenSystem(Func<IEnumerable<RankedList>> sectors,
        Func<AiSector, IEnumerable<RankedList>> systems)
    {
        var stack = new ListStack();
        foreach (RankedList l in sectors())
        {
            stack.Push(l);
        }

        if (stack.Pick() is not AiSector sector)
        {
            return null;
        }

        var inner = new ListStack();
        foreach (RankedList l in systems(sector))
        {
            inner.Push(l);
        }

        return inner.Pick() as AiSystem;
    }

    /// <summary>Pick one key from the given lists (one stack).</summary>
    protected static object? PickOne(params RankedList[] lists)
    {
        var stack = new ListStack();
        foreach (RankedList l in lists)
        {
            stack.Push(l);
        }

        return stack.Pick();
    }

    /// <summary>A command that scraps the objects.</summary>
    protected static Command Scrap(Owner side, IEnumerable<GameObject> objects) => new(CommandType.Scrap,
        side)
    { Targets = [.. objects.Select(o => (o, GroupMode.Object))] };

    /// <summary>A command that ends this run with priority +1 (the planner stays urgent for its next step).</summary>
    protected Command Urgent(Command c) { Priority++; Done = true; return c; }

    /// <summary>Facility budget from the clone parameters and the role list.</summary>
    protected int FacilityBudget(WorldModel m) =>
        m.FacilityBudget(Template.Percent, Template.SharePercent, Template.Field, List);

    /// <summary>
    /// R recheck (clones): not own / role lost gives role cleared, dropped; the first role system with producers of the
    /// kind, its manager of that kind idle and no Uprising / Blockade gives chosen. Planners 5, 6, 7, 10, 11 share
    /// their site through model slots: the own slot is cleared, a find is written to it; otherwise the fallback slots
    /// in order, each accepted only when own, with the role, producers, the idle bit and calm.
    /// </summary>
    protected AiSystem? Recheck(WorldModel m)
    {
        (SiteSlot own, SiteSlot[]? fallbacks) = Type switch
        {
            PlannerType.SpecialForce => (SiteSlot.SpecialForce, new[] { SiteSlot.Troop }),
            PlannerType.Troop => (SiteSlot.Troop, new[] { SiteSlot.SpecialForce }),
            PlannerType.SystemFighter => (SiteSlot.Fighter, new[] { SiteSlot.FleetFighter, SiteSlot.CapitalShip }),
            PlannerType.FleetFighter => (SiteSlot.FleetFighter, new[] { SiteSlot.Fighter, SiteSlot.CapitalShip }),
            PlannerType.CapitalShip => (SiteSlot.CapitalShip, new[] { SiteSlot.Fighter }),
            _ => (SiteSlot.None, Array.Empty<SiteSlot>()),
        };
        if (own != SiteSlot.None)
        {
            m.SiteSlots[(int)own] = null;
        }

        bool Fits(AiSystem r) => Template.Count(r) > 0 && IsIdle(r, Template.Kind) && Calm(r);
        foreach (StarSystem? s in List.ToList())
        {
            AiSystem r = m.Systems[s];
            if (!Own(r) || !r.HasRoleOf(Template.Role))
            {
                r.SetRole(Template.Role, false);
                List.Remove(s);
                continue;
            }

            if (Fits(r))
            {
                if (own != SiteSlot.None)
                {
                    m.SiteSlots[(int)own] = s;
                }

                return r;
            }
        }
        foreach (SiteSlot slot in fallbacks)
        {
            if (m.Record(m.SiteSlots.GetValueOrDefault((int)slot)) is { } r && Own(r) && r.HasRoleOf(Template.Role)
                && Fits(r))
            {
                return r;
            }
        }

        return null;
    }

    /// <summary>
    /// N new system: the own list's own calm system with free slots and the fewest producers (first on ties); none: a
    /// sector list (a second by a rank value, dir Descending, only when the list is non-empty; planner 2 always pushes
    /// both) and a system list (own, excl the clone's mask and Coruscant; a second by the clone's second value only
    /// then) gives role, joins the list. Sets
    /// <see cref="Build"/>.
    /// </summary>
    protected bool NewSystem(WorldModel m)
    {
        AiSystem? best = null;
        foreach (StarSystem s in List)
        {
            if (m.Systems[s] is var r && Own(r) && Calm(r) && r.FreeSlots > 0
                && (best is null || Template.Count(r) < Template.Count(best)))
            {
                best = r;
            }
        }

        if (best is null)
        {
            bool second = List.Count > 0;
            Func<AiSystem, bool> excl = r => Template.SystemExclude(r) || r.Coruscant;
            Func<AiSector, bool> need = Template.SectorBit;
            best = SectorThenSystem(
                () => second || Template.BothSectorLists
                    ? [m.SectorList(x => need(x), Template.SectorValue, RankOrder.Ascending),
                    m.SectorList(x => need(x), x => x.EnemySystems,
                    RankOrder.Descending)] : [m.SectorList(x => need(x), Template.SectorValue, RankOrder.Ascending)],
                x => second ? [m.SystemList(x, r => r.Own && !excl(r), Template.SystemValue, RankOrder.Ascending),
                    m.SystemList(x, r => r.Own && !excl(r), Template.SecondValue,
                    RankOrder.Ascending)] : [m.SystemList(x, r => r.Own && !excl(r), Template.SystemValue,
                    RankOrder.Ascending)]);
            if (best is null)
            {
                return false;
            }

            best.SetRole(Template.Role, true);
            List.Add(best.System);
        }
        Build = best.System;
        return true;
    }

    /// <summary>
    /// T turn site: the nearest sector (distance to the build system, dir Descending; planner 5: by a rank value, dir
    /// Ascending) with an idle construction role, in it the own calm system with the construction role and an idle
    /// construction yard by a rank value (dir Ascending) gives its construction manager; usable yards = yards - 1 when
    /// above 1.
    /// </summary>
    protected bool TurnSite(WorldModel m)
    {
        if (Build is null)
        {
            return false;
        }

        AiSystem? site = SectorThenSystem(
            () => [Template.TurnByDistance
                ? m.SectorDistanceList(Build, x => x.IdleConstructionRole, RankOrder.Descending)
                : m.SectorList(x => x.IdleConstructionRole, x => x.RoleConstructionYards, RankOrder.Ascending)],
            x => [m.SystemList(x, r => r.IdleConstruction && r.ConstructionRole && r.Own && !r.Unrest,
                r => r.ConstructionYards, RankOrder.Ascending)]);
        if (site is null)
        {
            return false;
        }

        Builder = ManagerOf(site.System, ManufacturingKind.Construction);
        _usable = site.ConstructionYards > 1 ? site.ConstructionYards - 1 : site.ConstructionYards;
        return true;
    }

    /// <summary>
    /// F scrap in a system: Usable producers of the other kinds unless the system holds their role (family order), all
    /// Usable Death Star shields; nothing and no free energy: the first Usable Refinery (own Mines &lt; Refineries or
    /// no Mine there), else the first Usable Mine.
    /// </summary>
    protected static List<GameObject> ScrapOthers(WorldModel m, StarSystem s, ManufacturingKind kind)
    {
        AiSystem r = m.Systems[s];
        var take = new List<GameObject>();
        foreach (ManufacturingKind k in new[] { ManufacturingKind.Ship, ManufacturingKind.Training,
            ManufacturingKind.Construction })
        {
            if (k != kind && !HasRoleFor(r, k))
            {
                take.AddRange(Usable(m, s, FamilyOf(k)));
            }
        }

        take.AddRange(Usable(m, s, Families.DeathStarShield));
        if (take.Count == 0 && r.FreeEnergy == 0)
        {
            if (m.Mines < m.Refineries || r.Mines == 0)
            {
                take.AddRange(Usable(m, s, Families.Refinery).Take(1));
            }
            else
            {
                take.AddRange(Usable(m, s, Families.Mine).Take(1));
            }
        }
        return take;
    }

    /// <summary>
    /// Result of the G count: an order, H scrap one when the budget is negative, or nothing.
    /// </summary>
    protected enum OrderCountResult
    {
        /// <summary>Scrap one object.</summary>
        ScrapOne,
        /// <summary>Do nothing.</summary>
        None,
        /// <summary>Order the count.</summary>
        Order
    }

    /// <summary>
    /// G count: b &gt; 0 gives the producer type with the smallest ProcessingRate, count = b div its cost clamped to
    /// the usable yards, free slots and free energy (Order); b &lt; 0 gives ScrapOne (H); else None.
    /// </summary>
    protected OrderCountResult OrderCount(WorldModel m)
    {
        // G zeroes the count first.
        _fCount = 0;
        int b = FacilityBudget(m);
        if (b < 0)
        {
            return OrderCountResult.ScrapOne;
        }

        if (b == 0 || m.Record(Build) is not { } r
            || m.PickProduct(Families.ConstructionYard, Template.Producer, Criterion.ProcessingRate,
            RankOrder.Descending) is not ({ } product, > 0 and var cost))
        {
            return OrderCountResult.None;
        }

        _fCount = Math.Min(Math.Min(b / cost, _usable), Math.Min(r.FreeSlots, r.FreeEnergy));
        _fProduct = product.Type;
        return _fCount > 0 ? OrderCountResult.Order : OrderCountResult.None;
    }

    /// <summary>
    /// H scrap one: the own list: a system without producers is dropped (role cleared); one with a Usable facility and
    /// >= 2 producers, or 1 when the list holds more than one system (then dropped) gives its first Usable producer
    /// gives Scrap.
    /// </summary>
    protected Command? ScrapOne(WorldModel m, Owner side)
    {
        foreach (StarSystem? s in List.ToList())
        {
            AiSystem r = m.Systems[s];
            if (Template.Count(r) == 0)
            {
                r.SetRole(Template.Role, false);
                List.Remove(s);
                continue;
            }

            if (!r.UsableProducer)
            {
                continue;
            }

            if (Template.Count(r) == 1)
            {
                if (List.Count <= 1)
                {
                    continue;
                }

                r.SetRole(Template.Role, false);
                List.Remove(s);
            }
            if (Usable(m, s, FamilyOf(Template.Kind)).FirstOrDefault() is { } x)
            {
                return Scrap(side, [x]);
            }
        }
        return null;
    }

    /// <summary>
    /// C request: b = facility budget; b >= 1: one sector (bit, value dir Ascending) picked once; when its value is
    /// &gt; 0 its systems (own, excl the clone's mask and Coruscant, by the count field dir Ascending) are popped until
    /// one with producers and field &lt;= b gives joins the list with the role; else, with at most one listed system
    /// without producers, the cheapest-rate producer's cost &lt;= b gives request bit. <see cref="Build"/> is set to
    /// the joined system, else none.
    /// </summary>
    protected void Request(WorldModel m)
    {
        // C resets it at its start and sets it only to its own pick.
        Build = null;
        // Planner 5's clone returns here when its role list holds 2 or more systems: no budget, no sector list
        // (no draws), no join, no request bit. The clones of 1-3, 6, 7 have no such gate; 10 / 11 not rechecked.
        if (Type == PlannerType.SpecialForce && List.Count >= 2)
        {
            return;
        }

        int b = FacilityBudget(m);
        AiSystem? found = null;
        // Planner 3's clone pushes the sector list on its local stack but picks from the planner's own stack, which is
        // always empty there: the list is built (its tie draws) and nothing is picked or joined.
        Func<AiSector, bool> need = Template.SectorBit;
        if (Type == PlannerType.Defence)
        {
            if (b >= 1)
            {
                m.SectorList(x => need(x), Template.SectorValue, RankOrder.Ascending);
            }
        }
        else if (b >= 1
            && PickOne(m.SectorList(x => need(x), Template.SectorValue, RankOrder.Ascending)) is AiSector sector
            && Template.SectorValue(sector) > 0)
        {
            var systems = new ListStack();
            systems.Push(m.SystemList(sector, r => r.Own && !Template.SystemExclude(r) && !r.Coruscant, Template.Count,
                RankOrder.Ascending));
            while (systems.Pick() is AiSystem s)
            {
                if (Template.Count(s) > 0 && Template.Field(s) <= b)
                {
                    found = s;
                    break;
                }
            }
        }
        if (found is not null)
        {
            found.SetRole(Template.Role, true);
            List.Add(found.System);
            Build = found.System;
        }
        else if (List.Count <= 1 && (List.Count == 0 || Template.Count(m.Systems[List.Min!]) == 0)
            && m.PickProduct(Families.ConstructionYard, Template.Producer, Criterion.ProcessingRate,
                RankOrder.Descending) is ({ }, var cost) && cost <= b)
        {
            m.TurnRequests[(int)Template.TurnSlot] = true;
        }
    }

    /// <summary>
    /// D hub: the list's system with strictly the most producers of the planner's own kind
    /// (planners 1-3, 5-6, 7 / 10 / 11; from 0) and garrison &gt; 0 whose hub mark, if any, is this planner's own;
    /// the old hub loses its hub mark, the chosen one (if any) gets it. Direct writes: nothing is dirtied.
    /// </summary>
    protected void Hub(WorldModel m)
    {
        Func<AiSystem, int> field = Type switch
        {
            PlannerType.Construction or PlannerType.Mine
            or PlannerType.Defence => YardsOf,
            PlannerType.SpecialForce or PlannerType.Troop => TrainingOf,
            _ => ShipyardsOf
        };
        AiSystem? best = null;
        int most = 0;
        foreach (StarSystem s in List)
        {
            AiSystem r = m.Systems[s];
            if (field(r) > most && r.UsableTroops > 0 && (!r.Hub || s == _hub))
            {
                (best, most) = (r, field(r));
            }
        }
        if (_hub is not null)
        {
            m.Systems[_hub].Hub = false;
        }

        _hub = best?.System;
        if (best is not null)
        {
            best.Hub = true;
        }
    }

    /// <summary>
    /// Mine (J) / Refinery (I) site of planner 1 (planner 3 has its own): sector lists then system lists; fallback by
    /// distance to the construction manager (dir Descending).
    /// </summary>
    protected static AiSystem? MineOrRefinerySite(WorldModel m, GameObject? manager, bool refinery)
    {
        (Func<AiSector, bool>? sectorReq, Func<AiSector, int>[]? sectorBy, Func<AiSystem, bool>? systemReq,
            Func<AiSystem, bool>? systemExcl, Func<AiSystem, int>[]? systemBy, Func<AiSector, bool>? fallbackSector,
            Func<AiSystem, bool>? fallbackSystem) = refinery
            ? ((Func<AiSector, bool>)(x => x.RefinerySite),
                new Func<AiSector, int>[] { x => x.Support, x => x.FreeEnergy },
                (Func<AiSystem, bool>)(r => r.RefinerySite && r.Own),
                    (Func<AiSystem, bool>)(r => r.HasRole || r.Unrest),
                new Func<AiSystem, int>[] { r => r.FreeEnergy, r => r.Support },
                    (Func<AiSector, bool>)(x => x.HasFreeEnergy), (Func<AiSystem, bool>)(r => r.HasFreeEnergy))
            : ((Func<AiSector, bool>)(x => x.MineSite),
                [x => x.Support, x => x.FreeRawMaterial, x => x.FreeEnergy],
                (Func<AiSystem, bool>)(r => r.MineSite), (Func<AiSystem, bool>)(r => false),
                [r => r.FreeRawMaterial, r => r.Support, r => r.FreeEnergy],
                    (Func<AiSector, bool>)(x => x.HasFreeRawMaterial),
                (Func<AiSystem, bool>)(r => r.HasFreeRawMaterial));
        AiSystem? site = SectorThenSystem(() => sectorBy.Select(o => m.SectorList(x => sectorReq(x), o,
            RankOrder.Ascending)),
            x => systemBy.Select(o => m.SystemList(x, r => systemReq(r) && !systemExcl(r), o, RankOrder.Ascending)));
        if (site is not null || manager is null)
        {
            return site;
        }

        return SectorThenSystem(() => [m.SectorDistanceList(manager, x => fallbackSector(x), RankOrder.Descending)],
            x => [m.SystemDistanceList(x, manager, r => fallbackSystem(r), RankOrder.Descending)]);
    }

    // Facility phase (state machine: TemplateStep).

    /// <summary>Back to the unit phase, run finished.</summary>
    protected virtual void Exit() => Finish();
    /// <summary>N found nothing: default back to the unit phase.</summary>
    protected virtual Command? NewSystemFailed(WorldModel m, Owner side) { Exit(); return null; }
    /// <summary>Enters the facility phase at its new-system step.</summary>
    protected void EnterFacility() => (Phase, State) = ((int)PlannerPhase.Facility, (int)TemplateStep.NewSystem);

    /// <summary>
    /// N gives turn (own request bit cleared; the turn is ours: advance it, then T) gives F gives G (order / H / back)
    /// gives SetProductionTarget gives ProduceFacility; not our turn or no T site gives C + D (the turn advances only
    /// with a T site).
    /// </summary>
    protected Command? Facility(WorldModel m, Owner side)
    {
        switch ((TemplateStep)State)
        {
            // Entered at state 0 (planners 5, 7): an empty first call.
            case TemplateStep.Start:
                State = (int)TemplateStep.NewSystem;
                return null;
            case TemplateStep.NewSystem:
                if (NewSystem(m))
                {
                    State = (int)TemplateStep.Turn;
                    return null;
                }

                return NewSystemFailed(m, side);
            case TemplateStep.Turn:
                m.TurnRequests[(int)Template.TurnSlot] = false;
                State = (int)TemplateStep.Request;
                // Only the turn holder with a site advances the turn; without a site it keeps the turn and requests.
                if (m.Turn == (int)Template.TurnSlot && TurnSite(m))
                {
                    m.AdvanceTurn();
                    State = (int)TemplateStep.ScrapOthers;
                }
                return null;
            case TemplateStep.ScrapOthers:
                State = (int)TemplateStep.Count;
                return ScrapOthers(m, Build!, Template.Kind) is { Count: > 0 } take ? Urgent(Scrap(side, take)) : null;
            case TemplateStep.Count:
                switch (OrderCount(m))
                {
                    case OrderCountResult.Order:
                        State = (int)TemplateStep.SetTarget;
                        return null;
                    case OrderCountResult.ScrapOne:
                        State = (int)TemplateStep.ScrapOne;
                        return null;
                    default:
                        Exit();
                        return null;
                }
            case TemplateStep.ScrapOne:
                {
                    Command? c = ScrapOne(m, side);
                    Exit();
                    return c;
                }
            case TemplateStep.SetTarget:
                if (Builder is null || Build is null)
                {
                    Exit();
                    return null;
                }

                State = (int)TemplateStep.Produce;
                return Urgent(new Command(CommandType.SetProductionTarget,
                    side)
                { Targets = [(Builder, GroupMode.Object)], ArgRef = Build });
            case TemplateStep.Produce:
                Exit();
                return new Command(CommandType.ProduceFacility, side)
                {
                    Targets = [(Builder!, GroupMode.Object)],
                    Fields = [_fProduct, (uint)_fCount]
                };
            // TemplateStep.Request.
            default:
                Request(m);
                Hub(m);
                Exit();
                return null;
        }
    }
}
