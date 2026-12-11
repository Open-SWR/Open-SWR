namespace OpenSWR.Sim.Ai;

/// <summary>
/// Planner 1: construction yards, Mines, Refineries. p = 4. Phase 0 (A list walk, B new construction system, C
/// request, D hub) and facility phase states 1-10 (one state per call).
/// </summary>
public sealed class ConstructionPlanner() : ProductionPlanner(PlannerType.Construction)
{
    /// <summary>Planner 1's own states in the facility phase.</summary>
    enum ConstructionState
    {
        Start,
        /// <summary>Clear the request bit; advance the turn when it is ours.</summary>
        Turn,
        /// <summary>E: choose the build system.</summary>
        ChooseSystem,
        /// <summary>F: scrap the other producer kinds in the chosen system.</summary>
        ScrapOthers,
        /// <summary>G: order count.</summary>
        Count,
        /// <summary>H: scrap one construction yard.</summary>
        ScrapOne,
        /// <summary>Mine / Refinery site (no order count).</summary>
        Site,
        /// <summary>K: scrap in the chosen system (only without role bits).</summary>
        SiteScrap,
        /// <summary>SetProductionTarget command: set the production target.</summary>
        SetTarget,
        /// <summary>ProduceFacility command: produce the facility.</summary>
        Produce,
        /// <summary>C: request.</summary>
        Request,
    }

    const int Percent = 4;
    /// <summary>Production template of this planner: role, producer kind, counters and budget numbers.</summary>
    protected override Clone Template { get; } = new(SystemRole.Construction, ManufacturingKind.Construction, YardsOf,
        ProductFilter.ConstructionYard, TurnSlot.Construction,
        x => x.ConstructionSlot, x => x.ConstructionYards, r => r.AnyConstructionRole || r.Unrest, YardsOf, FreeSlotsOf,
            4, 100,
        r => r.ConstructionMaintenance);
    /// <summary>Chosen system, construction manager, product, count, free slots, yards.</summary>
    public StarSystem? Chosen { get; private set; }
    /// <summary>The construction manager chosen to build.</summary>
    public ManufacturingManager? Manager { get; private set; }
    /// <summary>The product chosen to build.</summary>
    public uint Product { get; private set; }
    /// <summary>How many to build.</summary>
    public int Count { get; private set; }
    int _free;
    int _yards;

    /// <summary>Runs one step of the planner and returns the command it issues, if any.</summary>
    public override Command? Step(GameState game, ComputerController controller)
    {
        if (Status != PlannerStatus.Active)
        {
            Finish();
            return null;
        }

        WorldModel m = controller.Model;
        if (CurrentPhase is not (PlannerPhase.Start or PlannerPhase.Facility))
        {
            (Phase, State) = ((int)PlannerPhase.Start, (int)ConstructionState.Start);
            return null;
        }

        return CurrentPhase == PlannerPhase.Start ? Phase0(m) : Construction(m, controller.Side);
    }

    static void TakeRole(AiSystem r) => r.TakeConstructionRole();

    Command? Phase0(WorldModel m)
    {
        // (A).
        AiSystem? chosen = null;
        foreach (StarSystem? s in List.ToList())
        {
            AiSystem r = m.Systems[s];
            if (!Own(r) || !r.ConstructionRole)
            {
                r.SetRole(SystemRole.Construction, false);
                List.Remove(s);
                continue;
            }

            if (r.IdleConstruction && Calm(r))
            {
                chosen = r;
                break;
            }

            if (List.Count == 1 && r.ConstructionYards == 0)
            {
                r.SetRole(SystemRole.Construction, false);
                List.Remove(s);
            }
        }
        // (B).
        if (chosen is null && List.Count == 0)
        {
            AiSystem? sys = SectorThenSystem(
                () => [m.SectorList(x => x.IdleConstruction, x => x.EnemySystems, RankOrder.Descending),
                    m.SectorList(x => x.IdleConstruction, x => x.ConstructionYards, RankOrder.Ascending),
                    m.SectorList(x => x.IdleConstruction, x => x.Energy, RankOrder.Ascending)],
                x => [m.SystemList(x, r => r.IdleConstruction && r.Own && !r.AnyConstructionRole,
                    r => r.ConstructionYards, RankOrder.Ascending),
                    m.SystemList(x, r => r.IdleConstruction && r.Own && !r.AnyConstructionRole, r => r.Support,
                    RankOrder.Ascending),
                    m.SystemList(x, r => r.IdleConstruction && r.Own && !r.AnyConstructionRole, r => r.FreeSlots,
                        RankOrder.Ascending)]);
            sys ??= SectorThenSystem(() => [m.SectorList(x => x.AllHeld, x => x.RoleConstructionYards,
                RankOrder.Ascending)], x => [m.SystemList(x, r => r.Own, r => r.ConstructionYards,
                RankOrder.Ascending)]);
            if (sys is null)
            {
                // B ended without a system.
                m.NoConstructionSite = true;
            }
            else
            {
                TakeRole(sys);
                List.Add(sys.System);
                if (sys.IdleConstruction)
                {
                    // From B the state restarts.
                    (chosen, State) = (sys, (int)ConstructionState.Start);
                }
            }
        }
        if (chosen is not null)
        {
            // Entering the facility phase from A keeps the state.
            Manager = ManagerOf(chosen.System, ManufacturingKind.Construction);
            _yards = chosen.ConstructionYards;
            Phase = (int)PlannerPhase.Facility;
            return null;
        }
        if (!(m.Turn == (int)Template.TurnSlot && !m.NoConstructionSite))
        {
            Chosen = null;
            Request(m);
        }

        Hub(m);
        Done = true;
        return null;
    }

    Command? Construction(WorldModel m, Owner side)
    {
        switch ((ConstructionState)State)
        {
            // The first call of the facility phase only sets state 1.
            case ConstructionState.Start:
                State = (int)ConstructionState.Turn;
                return null;
            case ConstructionState.Turn:
                m.TurnRequests[(int)Template.TurnSlot] = false;
                if (m.Turn != (int)Template.TurnSlot)
                {
                    State = (int)ConstructionState.Request;
                    return null;
                }

                m.AdvanceTurn();
                State = (int)ConstructionState.ChooseSystem;
                return null;
            // (E).
            case ConstructionState.ChooseSystem:
                {
                    AiSystem? best = null;
                    foreach (StarSystem s in List)
                    {
                        if (m.Systems[s] is var r && Own(r) && Calm(r) && r.FreeSlots > 0
                            && (best is null || r.ConstructionYards < best.ConstructionYards))
                        {
                            best = r;
                        }
                    }

                    if (best is null)
                    {
                        best = SectorThenSystem(
                            () => [m.SectorList(x => x.ConstructionSlot, x => x.EnemySystems, RankOrder.Descending),
                                m.SectorList(x => x.ConstructionSlot, x => x.ConstructionYards, RankOrder.Ascending),
                                m.SectorList(x => x.ConstructionSlot, x => x.Energy, RankOrder.Ascending)],
                            x => [m.SystemList(x, r => r.Own && !r.AnyConstructionRole && !r.Unrest && !r.Coruscant,
                                r => r.ConstructionYards, RankOrder.Ascending),
                                m.SystemList(x, r => r.Own && !r.AnyConstructionRole && !r.Unrest && !r.Coruscant,
                                r => r.Support, RankOrder.Ascending),
                            m.SystemList(x, r => r.Own && !r.AnyConstructionRole && !r.Unrest && !r.Coruscant,
                                r => r.FreeSlots, RankOrder.Ascending)]);
                        if (best is null)
                        {
                            Finish();
                            return null;
                        }

                        TakeRole(best);
                        List.Add(best.System);
                    }
                    (Chosen, _free) = (best.System, best.FreeSlots);
                    State = (int)ConstructionState.ScrapOthers;
                    return null;
                }
            // (F).
            case ConstructionState.ScrapOthers:
                {
                    AiSystem r = m.Systems[Chosen!];
                    var take = new List<GameObject>();
                    if (!r.ShipyardRole)
                    {
                        take.AddRange(Usable(m, Chosen!, Families.Shipyard));
                    }

                    if (!r.TrainingRole)
                    {
                        take.AddRange(Usable(m, Chosen!, Families.TrainingFacility));
                    }

                    take.AddRange(Usable(m, Chosen!, Families.DeathStarShield));
                    if (take.Count == 0 && r.FreeEnergy == 0)
                    {
                        if (m.Mines < m.Refineries || r.Mines == 0)
                        {
                            take.AddRange(Usable(m, Chosen!, Families.Refinery).Take(1));
                        }
                        else
                        {
                            take.AddRange(Usable(m, Chosen!, Families.Mine).Take(1));
                        }
                    }
                    State = (int)ConstructionState.Count;
                    if (take.Count == 0)
                    {
                        return null;
                    }

                    Priority++;
                    Done = true;
                    return Scrap(side, take);
                }
            // (G).
            case ConstructionState.Count:
                {
                    if (m.Record(Chosen) is not { } r)
                    {
                        Finish();
                        return null;
                    }

                    int b = m.FacilityBudget(Percent, 100, r => r.ConstructionMaintenance, List);
                    if (b < 0)
                    {
                        State = (int)ConstructionState.ScrapOne;
                        return null;
                    }

                    int count = 0;
                    if (b > 0 && m.PickProduct(Families.ConstructionYard, ProductFilter.ConstructionYard,
                        Criterion.ProcessingRate, RankOrder.Descending) is ({ } product, > 0 and var cost))
                    {
                        count = Math.Min(Math.Min(b / cost, Math.Min(_free, r.FreeEnergy)), _yards);
                        Product = product.Type;
                    }
                    if (count > 0)
                    {
                        Count = count;
                        State = (int)ConstructionState.SetTarget;
                    }
                    else
                    {
                        State = (int)ConstructionState.Site;
                    }

                    return null;
                }
            // (H).
            case ConstructionState.ScrapOne:
                foreach (StarSystem? s in List.ToList())
                {
                    AiSystem r = m.Systems[s];
                    if (r.ConstructionYards == 0)
                    {
                        r.SetRole(SystemRole.Construction, false);
                        List.Remove(s);
                        continue;
                    }

                    if (!r.UsableProducer)
                    {
                        continue;
                    }

                    if (r.ConstructionYards == 1)
                    {
                        if (List.Count <= 1)
                        {
                            break;
                        }

                        r.SetRole(SystemRole.Construction, false);
                        List.Remove(s);
                    }
                    if (Usable(m, s, Families.ConstructionYard).FirstOrDefault() is { } yard)
                    {
                        Finish();
                        return Scrap(side, [yard]);
                    }
                }
                Finish();
                return null;
            case ConstructionState.Site:
                {
                    bool refinery = m.Refineries < m.Mines;
                    Product = refinery ? Refs.Refinery : Refs.Mine;
                    AiSystem? site = MineOrRefinerySite(m, Manager, refinery);
                    // No site: phase 0 / state 0, then falls through into K on the previous system.
                    if (site is null)
                    {
                        (Phase, State) = ((int)PlannerPhase.Start, (int)ConstructionState.Start);
                    }
                    else
                    {
                        (Chosen, Count, State) = (site.System, 1, (int)ConstructionState.SiteScrap);
                    }

                    goto case ConstructionState.SiteScrap;
                }
            // (K).
            case ConstructionState.SiteScrap:
                {
                    State = (int)ConstructionState.SetTarget;
                    if (Chosen is null || m.Systems[Chosen].HasRole)
                    {
                        return null;
                    }

                    List<GameObject> take = Usable(m, Chosen, Families.Shipyard, Families.TrainingFacility,
                        Families.ConstructionYard);
                    if (take.Count == 0)
                    {
                        return null;
                    }

                    Priority++;
                    Done = true;
                    return Scrap(side, take);
                }
            case ConstructionState.SetTarget:
                if (Manager is null || Chosen is null)
                {
                    Finish();
                    return null;
                }

                Priority++;
                Done = true;
                State = (int)ConstructionState.Produce;
                return new Command(CommandType.SetProductionTarget, side)
                {
                    Targets = [(Manager, GroupMode.Object)],
                    ArgRef = Chosen
                };
            case ConstructionState.Produce:
                Finish();
                return Manager is null ? null
                    : new Command(CommandType.ProduceFacility, side)
                    {
                        Targets = [(Manager, GroupMode.Object)],
                        Fields = [Product, (uint)Count]
                    };
            // (C) request.
            case ConstructionState.Request:
                Chosen = null;
                Request(m);
                Finish();
                return null;
            default:
                Finish();
                return null;
        }
    }


}
