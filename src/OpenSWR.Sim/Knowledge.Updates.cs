namespace OpenSWR.Sim;

/// <summary>Knowledge part: knowledge updates and the setup pass.</summary>
public static partial class Knowledge
{
    // Knowledge updates.

    static bool In(GameObject o, uint lo, uint hi) => Family.Of(o.Type) >= lo && Family.Of(o.Type) < hi;

    /// <summary>
    /// System knowledge update (mode, side), side 1 / 2 only, frozen views written. System parts per mode (base: owner,
    /// Populated; A: support; B: Uprising; full: everything kept) and contents (system ranges L1, fleets' contents L2,
    /// their ships' contents L3; full refreshes); mode Commanders also the commanders (characters with CommandKind !=
    /// 0) directly in the system and aboard every capital ship of its fleets.
    /// </summary>
    public static void Update(GameState game, StarSystem s, KnowledgeMode mode, Owner side)
    {
        if (side is not (Owner.Alliance or Owner.Empire)
            || mode is < KnowledgeMode.Support or > KnowledgeMode.Facilities)
        {
            return;
        }

        bool full = mode is KnowledgeMode.Military or KnowledgeMode.Everything or KnowledgeMode.Units;
        if (full)
        {
            Refresh(game, s, side);
            if (mode is KnowledgeMode.Military or KnowledgeMode.Everything && !IsLive(s, side))
            {
                game.Views[(s, side)].DefensesUpdated = game.Day;
            }
        }
        else if (!IsLive(s, side))
        {
            UpdateSystemParts(game, s, mode, side);
        }

        if (mode == KnowledgeMode.Commanders)
        {
            UpdateCommanders(game, s, side);
        }

        ListContents(game, s, SystemRange(mode), side);
        // Managers are not contents here: the ranges holding [160, 176) fully refresh their frozen views (the manager
        // refresh with flag 1:
        // TargetKey and queue count among them).
        if (mode is KnowledgeMode.Production or KnowledgeMode.Military or KnowledgeMode.Everything
            or KnowledgeMode.Units)
        {
            foreach (ManufacturingManager m in s.Managers.OfType<ManufacturingManager>())
            {
                Refresh(game, m, side);
            }
        }

        bool fleetContents = mode is KnowledgeMode.Fleets or KnowledgeMode.Commanders or KnowledgeMode.FleetsInDepth
            or KnowledgeMode.Military or KnowledgeMode.Everything;
        if (!fleetContents)
        {
            return;
        }

        Func<GameObject, bool>? shipRange = mode switch
        {
            KnowledgeMode.FleetsInDepth or KnowledgeMode.Everything => _ => true,
            KnowledgeMode.Military => o => In(o, Families.Troop, Families.Headquarters),
            _ => null,
        };
        // Inferred: the real fleets (the original walks the view's).
        foreach (Fleet f in s.Contents.OfType<Fleet>().ToList())
        {
            ListContents(game, f, _ => true, side);
            if (shipRange is null)
            {
                continue;
            }

            foreach (GameObject ship in f.Contents.Where(x => Family.IsCapitalShip(x.Type)).ToList())
            {
                ListContents(game, ship, shipRange, side);
            }
        }
    }

    /// <summary>
    /// System parts of a frozen view: base (Explored, Populated, owner), part A (support, control word) and part B
    /// (Uprising) by mode; each changed field posts its message.
    /// </summary>
    static void UpdateSystemParts(GameState game, StarSystem s, KnowledgeMode mode, Owner side)
    {
        if (!game.Views.TryGetValue((s, side), out View? v))
        {
            game.Views[(s, side)] = v = new View();
        }
        // Each changed field posts its message.
        Changed(game, side, ViewMessageType.Owner, s, v.Owner != s.Owner);
        Changed(game, side, ViewMessageType.Populated, s, v.Populated != s.Populated);
        Changed(game, side, ViewMessageType.Explored, s, v.Explored != s.Explored);
        // Base part: Explored, Populated, owner.
        (v.Owner, v.Populated, v.Explored) = (s.Owner, s.Populated, s.Explored);
        v.Updated = game.Day;
        // Part A: support, control word.
        if (mode is KnowledgeMode.Support or KnowledgeMode.Commanders)
        {
            Changed(game, side, ViewMessageType.Support, s, v.Support != s.Support);
            (v.Support, v.Control) = (s.Support, s.Control);
        }

        if (mode == KnowledgeMode.Commanders)
        {
            Changed(game, side, ViewMessageType.Uprising, s, v.Uprising != s.Uprising);
            v.Uprising = s.Uprising;
        }
    }

    /// <summary>
    /// Commanders (characters with a command kind) directly in the system and aboard every capital ship of its fleets.
    /// </summary>
    static void UpdateCommanders(GameState game, StarSystem s, Owner side)
    {
        List<GameObject> containers = [s, .. s.Contents.OfType<Fleet>()
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type)))];
        foreach (GameObject container in containers)
        {
            // Refresh the Existing commanders directly in it; drop view commanders no longer there (real
            // CommandKind, Inferred).
            foreach (Character c in container.Contents.OfType<Character>()
                .Where(c => Family.Of(c.Type) < Families.SpecialForce && c.Existing
                    && c.CommandKind != CommandKind.None).ToList())
            {
                Refresh(game, c, side);
            }

            foreach ((GameObject x, View? v) in FrozenContentViews(game, container, side))
            {
                if (x is Character { CommandKind: not CommandKind.None } && x.Container != container)
                {
                    Drop(game, x, side, v);
                    Pass(game, x, side);
                }
            }
        }
    }

    /// <summary>The system contents a mode refreshes.</summary>
    static Func<GameObject, bool> SystemRange(KnowledgeMode mode) => mode switch
    {
        KnowledgeMode.Ground => o => In(o, Families.Troop, Families.Headquarters)
            || In(o, Families.IonCannon, Families.Shipyard),
        KnowledgeMode.Production => o => In(o, Families.ConstructionManager, Families.ManagerEnd)
        || In(o, Families.Shipyard, Families.MajorCharacter),
        KnowledgeMode.Fleets or KnowledgeMode.Commanders or KnowledgeMode.FleetsInDepth => o => o is Fleet,
        KnowledgeMode.Military => o => In(o, Families.Headquarters, Families.MajorCharacter)
        || In(o, Families.Troop, Families.Headquarters) || In(o, Families.ConstructionManager, Families.ManagerEnd)
        || o is Fleet,
        KnowledgeMode.Characters => o => In(o, Families.MajorCharacter, Families.Mission),
        KnowledgeMode.Everything => _ => true,
        KnowledgeMode.Units => o => In(o, Families.Troop, Families.Mission)
        || In(o, Families.ConstructionManager, Families.ManagerEnd),
        KnowledgeMode.Facilities => o => In(o, Families.Headquarters, Families.MajorCharacter),
        _ => _ => false,
    };

    /// <summary>
    /// Refresh the real contents in range, then drop (+ staging pass) the side's content views in range whose real
    /// object is no longer in the container, ascending key.
    /// </summary>
    static void ListContents(GameState game, GameObject container, Func<GameObject, bool> range, Owner side)
    {
        foreach (GameObject o in container.Contents.Where(range).ToList())
        {
            Refresh(game, o, side);
        }

        foreach (GameObject x in ContentViews(game, container, side)
            .Where(x => range(x) && x.Container != container))
        {
            Drop(game, x, side, game.Views[(x, side)]);
            Pass(game, x, side);
        }
    }

    /// <summary>
    /// Manager refresh (full and position): a frozen view takes the TargetKey (live views mirror it).
    /// </summary>
    static void CopyTargetKey(ManufacturingManager m, Owner side)
    {
        if (!IsLive(m, side))
        {
            m.ViewTargetKey[(int)side] = m.TargetKey;
        }
    }

    /// <summary>
    /// Side s's view of a manager's TargetKey: the real one while live, else the frozen view's (null: never refreshed).
    /// </summary>
    public static GameObject? TargetKey(ManufacturingManager m, Owner side) => IsLive(m, side) ? m.TargetKey
        : m.ViewTargetKey[(int)side];

    /// <summary>
    /// Side s's view of a manager's Reserved: the real one while live. shortcut: a frozen view reads false (the copy
    /// into frozen views is not kept: no reader of a foreign manager's Reserved); keep a per-side copy when one
    /// appears.
    /// </summary>
    public static bool Reserved(ManufacturingManager m, Owner side) => IsLive(m, side) && m.Reserved;

    /// <summary>
    /// Side s's view of a manager's queue count: the real one while live, else the frozen view's (fresh view: 0).
    /// </summary>
    public static int QueueCount(GameState game, ManufacturingManager m, Owner side) =>
        IsLive(m, side) ? m.Orders.Count : game.Views.TryGetValue((m, side), out View? v) ? v.QueueCount : 0;

    /// <summary>
    /// Manager owner change, steps 1-2 (the manager's owner already the
    /// new one (it follows its system; destroyed: 3): 1. old side o in {1, 2}: its still-live view takes the new owner
    /// and posts a ViewMessageType.Owner post to o, then freezes with the values it has now (queue count and TargetKey
    /// before the cancel); 2. new side n in {1, 2}: frozen to live full refresh, posting per differing field (Parent,
    /// Owner, Usable, Created, Completed, QueueCount; the other manager posts and the DeploymentKey post are not kept:
    /// no reader). The owner-change post is the caller's.
    /// </summary>
    internal static void ManagerOwnerChanged(GameState game, ManufacturingManager m, Owner old)
    {
        if (!game.Ready)
        {
            return;
        }

        if (old is Owner.Alliance or Owner.Empire)
        {
            Changed(game, old, ViewMessageType.Owner, m, true);
            Snapshot(game, m, old, fromLive: true);
        }
        if (m.Owner is Owner.Alliance or Owner.Empire)
        {
            game.ViewRefreshed(m, m.Owner);
        }
    }

    /// <summary>
    /// Side s's view of a system's control: real while live, else the frozen view's (a fresh view: no control).
    /// </summary>
    public static SystemControl Control(GameState game, StarSystem s, Owner side) =>
        IsLive(s, side) ? s.Control : game.Views.TryGetValue((s, side), out View? v) ? v.Control : default;

    /// <summary>
    /// Update at an object's location if it is a system (duel pairing / final battle: mode Commanders).
    /// </summary>
    internal static void UpdateAt(GameState game, GameObject o, KnowledgeMode mode, params Owner[] sides)
    {
        if (o.System is not { } s)
        {
            return;
        }

        foreach (Owner side in sides)
        {
            Update(game, s, mode, side);
        }
    }

    /// <summary>
    /// Update for an object (object, side): with a location and a parent: mode Fleets on the location only if it is a
    /// system and the direct parent is not (aboard something); then always a full refresh of the object's own view for
    /// the side.
    /// </summary>
    internal static void Reveal(GameState game, GameObject o, Owner side)
    {
        if (o.Container is not { } parent || Missions.Location(o) is not { } location)
        {
            return;
        }

        if (location is StarSystem s && parent is not StarSystem)
        {
            Update(game, s, KnowledgeMode.Fleets, side);
        }

        Refresh(game, o, side);
    }

    /// <summary>Core-system owner-change hook: modes Facilities and Production for both sides.</summary>
    internal static void CoreOwnerFollowUp(GameState game, StarSystem s)
    {
        foreach (Owner side in Sides)
        { Update(game, s, KnowledgeMode.Facilities, side); Update(game, s, KnowledgeMode.Production, side); }
    }

    /// <summary>
    /// Character / special-force owner-change hook: old owner 1 or 2 to full refresh of that side's view; a
    /// stale RoleMissionKey in it is copied and posts the agent-mission notification (FactKind.AgentMission) (view
    /// value to current, its lock handler included). Managers: the same hook after the cancelled units' notifications,
    /// so the old owner's frozen view ends with the queue count and TargetKey of that moment. Other classes post no
    /// owner-change notification here.
    /// </summary>
    internal static void OwnerFollowUp(GameState game, GameObject o, Owner old)
    {
        if (old is Owner.Alliance or Owner.Empire)
        {
            Refresh(game, o, old);
        }
    }

    /// <summary>
    /// Mission finalize part (classes [81, 116) except 88, at phase 10 and on entering 11), only if LastPhase >= 5 or
    /// TargetLocation = Origin: a system target location to mode Commanders for the owner; then the owner's view of a
    /// non-system, non-abode ObjectiveKey seen at the target location gets a full refresh.
    /// </summary>
    internal static void Finalize(GameState game, Mission m)
    {
        if (m.Kind is < MissionKind.Diplomacy or > MissionKind.Pickup or MissionKind.JediTraining
            || !(m.LastPhase >= MissionPhase.Arrival || m.TargetLocation == m.Origin))
        {
            return;
        }

        if (m.TargetLocation is StarSystem s)
        {
            Update(game, s, KnowledgeMode.Commanders, m.Owner);
        }

        if (m.Objective is { } o && o is not StarSystem && !IsAbode(o) && m.TargetLocation is { } t
            && See(game, o, m.Owner).Location == t)
        {
            Refresh(game, o, m.Owner);
        }
    }

    /// <summary>
    /// Setup step 24 (sides Inferred both): frozen views only. Every system: the "position" refresh (context A,
    /// systems: parent and Usable / Created / Completed / Existing; owner 3, not Populated stay), so every system view
    /// is a valid mission target; core systems [144, 146) and their facilities [32, 48): full refresh; Yavin: mode
    /// Everything for side 2. Manager refreshes keep only the TargetKey of every frozen manager view (Inferred: every
    /// system's managers); sector refreshes are not kept (a sector is not an object here).
    /// </summary>
    internal static void Setup(GameState game)
    {
        // Live states after setup: every view live for its owner's side only (system ObservedBy is computed only after
        // game-ready, so ObservedBy is clear for every side).
        foreach (GameObject o in game.Systems.Concat(game.Created).Concat(game.Characters))
        {
            o.LiveSides = SideSet.Only(o.Owner);
        }
        // Manager refresh hooks: ObservedBy forced for both sides; live for both
        // (Inferred: Completed and not Enroute, consistent with the run-3 acknowledgement), so a refreshed mission view
        // is dropped
        // at the final move.
        game.MissionManager.Observed = SideSet.Both;
        game.MissionManager.LiveSides = SideSet.Both;
        foreach (StarSystem s in game.Systems)
        {
            foreach (Owner side in Sides.Where(side => !IsLive(s, side)))
            {
                if (!game.Views.TryGetValue((s, side), out View? v))
                {
                    game.Views[(s, side)] = v = new View { Owner = Owner.Neutral };
                }

                (v.Completed, v.Created) = (s.Completed, s.Created);
                v.Usable = s.Usable;
            }
        }

        foreach (ManufacturingManager m in game.Systems.SelectMany(s => s.Managers).OfType<ManufacturingManager>())
        {
            foreach (Owner side in Sides)
            {
                CopyTargetKey(m, side);
            }
        }

        foreach (StarSystem s in game.Systems
            .Where(s => Family.Of(s.Type) is >= Families.CoreSystem and < Families.RimSystem))
        {
            foreach (Owner side in Sides)
            {
                Refresh(game, s, side);
                foreach (GameObject f in s.Contents.Where(x => In(x, Families.Headquarters, Families.MajorCharacter))
                    .ToList())
                {
                    Refresh(game, f, side);
                }
            }
        }

        Update(game, game.Known.Yavin!, KnowledgeMode.Everything, Owner.Empire);
    }
}
