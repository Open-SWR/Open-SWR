using static OpenSWR.Sim.GameMath;

namespace OpenSWR.Sim;

/// <summary>
/// System state driven by support and resources: support setter and its hook (control, owner change, garrison
/// requirement, production modifier), uprisings (start, incidents, end, incite / subdue effects), the sector support
/// wave (support control notification, then sector wave notification) and the galaxy resource events of manager 249
/// (timer Disaster, timer ResourceEvent). DeathStarNearby is set by <see cref="DeathStar"/>. Not modelled: ObservedBy /
/// knowledge (the informant value), the victory check, autorouting consequences.
/// </summary>
public static partial class Systems
{
    /// <summary>Sector wave notification support change: the WavePriority queue key.</summary>
    const int WavePriority = 256;

    /// <summary>opp(s): 2 for 1, 1 for 2, 3 for 3.</summary>
    internal static Owner Opp(Owner s) => s switch
    {
        Owner.Alliance => Owner.Empire,
        Owner.Empire => Owner.Alliance,
        _ => Owner.Neutral
    };

    static bool Sided(Owner o) => o is Owner.Alliance or Owner.Empire;

    // Support.

    /// <summary>
    /// Support change for side s by delta d. Only sides 1 and 2 on a Populated system count. When a Death Star is
    /// nearby, a change in the Alliance's favour (side 1 gaining, or side 2 losing) is first divided by G
    /// DeathStarSupportChangeDivisor. The share of side s then becomes the old share plus d, clamped to 0 to 100.
    /// </summary>
    public static void ChangeSupport(GameState game, StarSystem s, Owner side, int d)
    {
        if (!Sided(side) || !s.Populated)
        {
            return;
        }

        if (s.DeathStarNearby && (side == Owner.Alliance ? d > 0 : d < 0))
        {
            d /= game.Rules.DeathStarSupportChangeDivisor;
        }

        int v = Clamp(s.SupportFor(side) + d, 0, StarSystem.FullSupport);
        SetSupport(game, s, side == Owner.Alliance ? v : StarSystem.FullSupport - v);
    }

    /// <summary>
    /// Support setter: Populated systems only, values 0 to 100, acts only on change. After the game-ready flag it runs
    /// the support hook, then for core systems it copies the value into the non-live side views.
    /// </summary>
    public static void SetSupport(GameState game, StarSystem s, int value)
    {
        if (!s.Populated || value is < 0 or > StarSystem.FullSupport || value == s.Support)
        {
            return;
        }

        s.Support = value;
        if (!game.Ready)
        {
            return;
        }

        OnSupportChanged(game, s);
        // Core systems only, and they also get the frozen copy. Rim systems have no copy.
        // The copy follows the support hook returning nonzero. Inferred: it always does here.
        if (Family.Of(s.Type) is >= Families.CoreSystem and < Families.RimSystem)
        {
            Knowledge.CopySupport(game, s);
        }
    }

    /// <summary>
    /// Support hook, in order: control (owner change, support control notification), garrison requirement,
    /// SmugglingPercent, ProductionModifier, and with Blockade timer BlockadeSupport Base set to G BlockadePopularDays
    /// when the blockading side is the popular side, otherwise G BlockadeUnpopularDays.
    /// </summary>
    static void OnSupportChanged(GameState game, StarSystem s)
    {
        StoreControl(game, s, Control(game, s));
        SetRequirement(game, s, Requirement(game, s));
        Economy.UpdateSmuggling(game, s);
        UpdateProductionModifier(game, s);
        if (s.Blockade)
        {
            TimerCatalogue.Slot(game, TimerType.BlockadeSupport, s.Ref, s)
                .SetBase(game,
                (Combat.BlockadingSide(s) == Combat.PopularSide(s) ? game.Rules.BlockadePopularDays
                : game.Rules.BlockadeUnpopularDays));
        }
    }

    /// <summary>
    /// Control, built from two parts. Support control is 3 when unpopulated; otherwise 1 when the Alliance share is at
    /// least G SupportControlShare, 2 when the Empire share is at least G SupportControlShare, else 3. Military control
    /// comes from the Usable troops directly in the system: only side 1 gives 1, only side 2 gives 2, neither gives 0,
    /// and both leave it unchanged. The owner is the military control when that is not 0, otherwise the support
    /// control.
    /// </summary>
    public static SystemControl Control(GameState game, StarSystem s)
    {
        int g = game.Rules.SupportControlShare;
        Owner support = !s.Populated ? Owner.Neutral
            : s.Support >= g ? Owner.Alliance
            : s.SupportFor(Owner.Empire) >= g ? Owner.Empire
            : Owner.Neutral;
        bool Troops(Owner side) => s.Contents.Any(o => Family.IsTroop(o.Type) && o.Usable && o.Owner == side);
        bool a = Troops(Owner.Alliance);
        bool e = Troops(Owner.Empire);
        Owner military = a && e ? s.Control.Military : a ? Owner.Alliance : e ? Owner.Empire : Owner.None;
        return new(military != Owner.None ? military : support, support, military);
    }

    /// <summary>
    /// Store, acting only on change. Before the game-ready flag the control hook does nothing. When the owner part
    /// changed, the owner change runs; any change posts support control notification (old, new). One system flag (no
    /// reader) is not kept.
    /// </summary>
    internal static void StoreControl(GameState game, StarSystem s, SystemControl control)
    {
        SystemControl old = s.Control;
        if (old == control)
        {
            return;
        }

        s.Control = control;
        if (!game.Ready)
        {
            return;
        }

        if (old.Owner != control.Owner)
        {
            ChangeOwner(game, s, control.Owner);
        }

        Objects.Notify(game, g => OnControlChanged(g, s, old, control));
    }

    /// <summary>
    /// req0: ceildiv(G GarrisonSupportThreshold - share, -G GarrisonSupportPerTroop) while the share is below G
    /// GarrisonSupportThreshold, else 0.
    /// </summary>
    internal static int BaseRequirement(GameState game, int share)
    {
        RuleSettings g = game.Rules;
        return share < g.GarrisonSupportThreshold
            ? CeilDiv(g.GarrisonSupportThreshold - share, -g.GarrisonSupportPerTroop) : 0;
    }

    /// <summary>
    /// req0, divided by G DeathStarSupportDivisor if DeathStarNearby and owner 2, then times G UprisingGarrisonFactor
    /// with the doubling flag.
    /// </summary>
    static int Requirement(GameState game, StarSystem s, bool doubled)
    {
        int r = BaseRequirement(game, s.SupportFor(s.Owner));
        if (s.DeathStarNearby && s.Owner == Owner.Empire)
        {
            r /= game.Rules.DeathStarSupportDivisor;
        }

        return doubled ? r * game.Rules.UprisingGarrisonFactor : r;
    }

    /// <summary>Garrison requirement: owner 1 or 2 and Populated, doubled while Uprising; else 0.</summary>
    internal static int Requirement(GameState game, StarSystem s) => Sided(s.Owner) && s.Populated
        ? Requirement(game, s, s.Uprising) : 0;

    /// <summary>Usable troops of families [16, 20) directly in the system: of any owner, or of one side.</summary>
    static int Troops(StarSystem s, Owner? side = null) => s.Contents.Count(o => Family.IsTroop(o.Type) && o.Usable
        && (side is null || o.Owner == side));

    /// <summary>
    /// Surplus: Usable troops of any owner directly in the system, minus the requirement; 0 if unowned.
    /// </summary>
    internal static int Surplus(StarSystem s) => Sided(s.Owner) ? Troops(s) - s.GarrisonRequirement : 0;

    /// <summary>
    /// Requirement setter, acting only on change. After the game-ready flag it recomputes the surplus.
    /// </summary>
    static void SetRequirement(GameState game, StarSystem s, int value)
    {
        if (value == s.GarrisonRequirement)
        {
            return;
        }

        s.GarrisonRequirement = value;
        if (game.Ready)
        {
            UpdateSurplus(game, s);
        }
    }

    /// <summary>
    /// Surplus setter, acting only on change. After the game-ready flag it updates Uprising, then Suppressing.
    /// </summary>
    internal static void UpdateSurplus(GameState game, StarSystem s)
    {
        int value = Surplus(s);
        if (value == s.GarrisonSurplus)
        {
            return;
        }

        s.GarrisonSurplus = value;
        if (!game.Ready)
        {
            return;
        }

        RecomputeUprising(game, s);
        RecomputeSuppressing(game, s);
    }

    /// <summary>
    /// Surplus hook, during setup final init: Uprising is set when the owner is 1 or 2, the system is Populated, and
    /// either Uprising was already set or the surplus is below 0. The ControlKindUprising write has no sim reader and
    /// is not kept.
    /// </summary>
    internal static void RecomputeUprising(GameState game, StarSystem s) =>
        SetUprising(game, s, Sided(s.Owner) && s.Populated && (s.Uprising || s.GarrisonSurplus < 0));

    /// <summary>
    /// Suppressing (set only on change) is true when the owner is 1 or 2, the system is Populated, Uprising is set, and
    /// the surplus is 0 or more. After the game-ready flag, timer Suppress Active follows Suppressing (Base G
    /// SuppressDays, Variance G SuppressVariance).
    /// </summary>
    internal static void RecomputeSuppressing(GameState game, StarSystem s)
    {
        bool value = Sided(s.Owner) && s.Populated && s.Uprising && s.GarrisonSurplus >= 0;
        if (value == s.Suppressing)
        {
            return;
        }

        s.Suppressing = value;
        if (!game.Ready)
        {
            return;
        }

        TimerSlot timer = TimerCatalogue.Slot(game, TimerType.Suppress, s.Ref, s);
        if (value)
        {
            timer.Start(game, game.Rules.SuppressDays, game.Rules.SuppressVariance);
        }
        else
        {
            timer.SetActive(game, false);
        }
    }

    /// <summary>
    /// Uprising setter, acting only on change. After the game-ready flag, in order: every Existing processing facility
    /// (key order) is Suspended when Uprising or Blockade is set; the shipyard, training and construction managers are
    /// balanced; the garrison requirement is recomputed (this updates the surplus and Uprising, and may set Uprising
    /// again at once on a clear, nested); Garrisoned is updated; Suppressing is updated; uprising notification is
    /// posted; timer UprisingSupport and timer UprisingIncident follow Uprising (read again afterwards, so a nested
    /// change wins). ControlKindUprising is not kept.
    /// </summary>
    static void SetUprising(GameState game, StarSystem s, bool value)
    {
        if (value == s.Uprising)
        {
            return;
        }

        s.Uprising = value;
        // The copy into the live views posts the Uprising view field on change.
        game.ViewMessage(ViewMessageType.Uprising, s);
        // Before the game-ready flag the core copy into both views also runs (silently); setup step 24's full refresh
        // of every core system view copies the same value, so it is left to that refresh.
        if (!game.Ready)
        {
            return;
        }

        Suspend(game, s);
        SetRequirement(game, s, Requirement(game, s));
        Economy.UpdateGarrison(game, s);
        RecomputeSuppressing(game, s);
        Objects.Notify(game, g => OnUprisingChanged(g, s));
        RuleSettings p = game.Rules;
        (TimerSlot? support, TimerSlot? incident) = (TimerCatalogue.Slot(game, TimerType.UprisingSupport, s.Ref, s),
            TimerCatalogue.Slot(game, TimerType.UprisingIncident, s.Ref, s));
        if (s.Uprising)
        {
            support.Start(game, p.UprisingSupportDays, 0);
            incident.Start(game, p.UprisingIncidentDays,
            p.UprisingIncidentVariance);
        }
        else
        {
            support.SetActive(game, false);
            incident.SetActive(game, false);
        }
        // Core systems: both side views again, frozen ones included.
        if (Family.Of(s.Type) is >= Families.CoreSystem and < Families.RimSystem)
        {
            Knowledge.CopyUprising(game, s);
        }
    }

    /// <summary>
    /// Uprising notification handler: phase check of every Usable mission in the mission container (key order, families
    /// [80, 96)) whose TargetLocationKey is this system. A step with no sim effect runs, then the side recompute for
    /// side 1, then for side 2.
    /// </summary>
    static void OnUprisingChanged(GameState game, StarSystem s)
    {
        Missions.UprisingChanged(game, s);
        Economy.RecomputeSideTotals(game);
    }

    /// <summary>
    /// Uprising and Blockade hooks: every Existing facility (key order) is Suspended when Uprising or Blockade is set,
    /// then the shipyard, training and construction managers are balanced.
    /// </summary>
    internal static void Suspend(GameState game, StarSystem s)
    {
        SuspendFacilities(game, s);
        foreach (ManufacturingKind kind in new[] { ManufacturingKind.Ship, ManufacturingKind.Training,
            ManufacturingKind.Construction })
        {
            Economy.Balance(game, s.Managers[(int)kind]);
        }
    }

    /// <summary>
    /// Every Existing facility (key order) is Suspended when Uprising or Blockade is set. Setter with hooks, acting
    /// only on change.
    /// </summary>
    internal static void SuspendFacilities(GameState game, StarSystem s)
    {
        foreach (Facility? f in s.Contents.OfType<Facility>().Where(f => f.Existing).ToList())
        {
            Economy.SetSuspended(game, f, s.Uprising || s.Blockade);
        }
    }

    /// <summary>Timer UprisingSupport: if Uprising, support change G UprisingSupportDelta for the owner.</summary>
    internal static void UprisingSupport(GameState game, StarSystem s)
    {
        if (s.Uprising)
        {
            ChangeSupport(game, s, s.Owner, game.Rules.UprisingSupportDelta);
        }
    }

    /// <summary>
    /// Timer GarrisonSupport: if Garrisoned, owned by the Empire and not Uprising, support change G
    /// GarrisonSupportDelta for the owner.
    /// </summary>
    internal static void GarrisonSupport(GameState game, StarSystem s)
    {
        if (s.Garrisoned && s.Owner == Owner.Empire && !s.Uprising)
        {
            ChangeSupport(game, s, s.Owner, game.Rules.GarrisonSupportDelta);
        }
    }

    /// <summary>Timer Suppress: if Uprising, clears Uprising.</summary>
    internal static void SuppressTimer(GameState game, StarSystem s)
    {
        if (s.Uprising)
        {
            SetUprising(game, s, false);
        }
    }
}

/// <summary>
/// An InformantIncident pulse (message type Informants): the side views' owners after its knowledge update (null = no
/// view). UI only.
/// </summary>
public sealed record InformantReport(int Day, StarSystem System, Owner? AllianceView, Owner? EmpireView);

/// <summary>
/// A galaxy event (Disaster or ResourceEvent timer) with its value changes and destroyed facilities (message type
/// ResourceEvent). UI only.
/// </summary>
public sealed record ResourceReport(int Day, StarSystem System, bool Disaster, Owner Owner, SideSet Live, int EnergyOld,
    int EnergyNew, int RawOld, int RawNew,
    List<(GameObject Unit, SideSet Live)> Destroyed);

