namespace OpenSWR.Sim;

/// <summary>Controller (view) message types: posted by a side's view when one of its fields changes.</summary>
public enum ViewMessageType
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>Owner changed.</summary>
    Owner,
    /// <summary>Usable state changed.</summary>
    Usable,
    /// <summary>Object created.</summary>
    Created,
    /// <summary>Object completed.</summary>
    Completed,
    /// <summary>En-route state changed.</summary>
    Enroute,
    /// <summary>Damage state changed.</summary>
    Damaged,
    /// <summary>Support changed.</summary>
    Support,
    /// <summary>Populated flag changed.</summary>
    Populated,
    /// <summary>Explored flag changed.</summary>
    Explored,
    /// <summary>Uprising state changed.</summary>
    Uprising,
    /// <summary>Never-controlled flag changed.</summary>
    NeverBeenControlled,
    /// <summary>Battle state changed.</summary>
    Battle,
    /// <summary>Blockade state changed.</summary>
    Blockade,
    /// <summary>Production queue length changed.</summary>
    QueueCount,
    /// <summary>Mission task status changed.</summary>
    TaskStatus,
    /// <summary>Mission completion status changed.</summary>
    CompletionStatus,
    /// <summary>Parent changed.</summary>
    Parent,
    /// <summary>Object destroyed.</summary>
    Destroyed,
    /// <summary>Espionage found an extra system.</summary>
    EspionageExtraSystem,
    /// <summary>Name changed.</summary>
    Name,
}

/// <summary>
/// Frozen side view of an object: the values of its last refresh. Only the fields the sim reads through views
/// are kept (the mission phase checks, the command target check and the view location): owner, parent, Destroyed,
/// Enroute, Completed, BuilderKey, system Uprising / Populated / Explored / support, character Captured.
/// </summary>
public sealed class View
{
    /// <summary>Owner as the side last saw it.</summary>
    public Owner Owner { get; set; }
    /// <summary>Parent as the side last saw it.</summary>
    public GameObject? Parent
    {
        get => _parent;
        set
        {
            if (_parent == value)
            {
                return;
            }

            GameObject? old = _parent;
            _parent = value;
            Table?.Moved(this, old);
        }
    }
    GameObject? _parent;
    /// <summary>
    /// The table holding this view and its entry there (none: not held); keeps the table's parent index current.
    /// </summary>
    internal ViewTable? Table { get; set; }
    internal (GameObject Object, Owner Side) Entry { get; set; }
    /// <summary>The side saw the object destroyed.</summary>
    public bool Destroyed { get; set; }
    /// <summary>The side saw the object in travel.</summary>
    public bool Enroute { get; set; }
    /// <summary>EnrouteActive, read by the AI ship records.</summary>
    public bool EnrouteActive { get; set; }
    /// <summary>The side saw the system in uprising.</summary>
    public bool Uprising { get; set; }
    /// <summary>The side saw the system populated.</summary>
    public bool Populated { get; set; }
    /// <summary>The side saw the system explored.</summary>
    public bool Explored { get; set; }
    /// <summary>The side saw the character captured.</summary>
    public bool Captured { get; set; }
    /// <summary>Support the side saw in the system.</summary>
    public int Support { get; set; }
    /// <summary>The side saw the object completed.</summary>
    public bool Completed { get; set; }
    /// <summary>Created: copied by a full refresh; a fresh view has it clear. Gates the staging pass's posts.</summary>
    public bool Created { get; set; }
    /// <summary>Manufacturing manager that queued the object, as seen.</summary>
    public ManufacturingManager? BuilderKey { get; set; }
    /// <summary>System Blockade / Battle. The setters copy into live views; a frozen view keeps them.</summary>
    public bool Blockade { get; set; }
    /// <summary>The side saw a battle in the system.</summary>
    public bool Battle { get; set; }
    /// <summary>
    /// Managers: queue count at the last full refresh (posts ViewMessageType.QueueCount on a change).
    /// </summary>
    public int QueueCount { get; set; }
    /// <summary>
    /// Missions: TaskStatus / CompletionStatus at the last full refresh (posts the TaskStatus / CompletionStatus
    /// messages on a change).
    /// </summary>
    public MissionTaskStatus TaskStatus { get; set; }
    /// <summary>Completion status of the mission as seen.</summary>
    public MissionCompletion CompletionStatus { get; set; }
    /// <summary>
    /// Characters / special forces: RoleMissionKey at the last refresh, read by the owner-change refresh.
    /// </summary>
    public Mission? RoleMission { get; set; }
    /// <summary>
    /// Damaged. The setter copies into live views, and a full refresh copies it. Read by the AI ship records.
    /// </summary>
    public bool Damaged { get; set; }
    /// <summary>
    /// Usable: copied by a full refresh and the systems' position refresh; a fresh view has it clear.
    /// </summary>
    public bool Usable { get; set; }
    /// <summary>
    /// Capital ships: the speed computed from the view's Existing, hyperdrive crit counters and
    /// DestroyedReason at the last copy. Inferred shortcut: the computed speed is stored instead of its input fields
    /// (an equivalent shortcut, Inferred).
    /// </summary>
    public int Speed { get; set; }
    /// <summary>
    /// System control: copied by a full refresh and by the updates' support part A, not by the step-24 position
    /// refresh.
    /// </summary>
    public SystemControl Control { get; set; }
    /// <summary>
    /// System NeverBeenControlled: copied by every full refresh (frozen views too) and, for live views, by the real
    /// setter's copy; the step-24 position refresh and the live to frozen transition copy nothing, so the value can
    /// differ from the real flag even while live (a fresh view: clear). A change after game-ready posts the
    /// NeverBeenControlled view message.
    /// </summary>
    public bool NeverBeenControlled { get; set; }
    /// <summary>
    /// openswr extra: the day of the last frozen-view write (full refresh, live to frozen snapshot, knowledge update);
    /// 0 = never. Read only by the openswr controller and aimatch (<see cref="Knowledge.UpdatedDay"/>); no rule of the
    /// original reads it.
    /// </summary>
    public int Updated { get; set; }

    /// <summary>Last observation covering both fleets and ground defenses. Zero means unknown.</summary>
    public int DefensesUpdated { get; set; }
}

/// <summary>
/// What side s sees of an object: the real values while its view is live, else the frozen view (or record defaults).
/// </summary>
public readonly record struct Seen(Owner Owner, bool Destroyed, bool Enroute, GameObject? Location, bool Uprising,
bool Populated, bool Captured,
    int Support, bool Completed, ManufacturingManager? BuilderKey, bool Explored, bool EnrouteActive,
        bool Blockade = false, bool Battle = false);

/// <summary>
/// Knowledge / fog of war: per side, a live view (mirrors the real object) or a frozen one (last refresh). Covers the
/// live condition ObservedBy (systems, inherited by fleets, ships, fighters, troops, facilities), the system
/// knowledge updates (modes 0-12) and setup step 24. No RNG. Views are kept only as far as the sim reads them: live
/// state per side (<see cref="GameObject.LiveSides"/>) and the frozen snapshot (<see cref="GameState.Views"/>).
/// Not kept: names, positions, every field no specced sim reader uses; view-tree drops of contents apart from the
/// parent (staging) and its parent-change post; sectors and manager views (only their TargetKey,
/// <see cref="ManufacturingManager.ViewTargetKey"/>).
/// </summary>
public static partial class Knowledge
{
    static readonly Owner[] Sides = [Owner.Alliance, Owner.Empire];

    static bool IsAbode(GameObject o) => Family.Of(o.Type) == Families.Abode;

    /// <summary>
    /// Live state per side; objects never recomputed are live for their owner's side only (views are created frozen,
    /// then the owner setter's hook runs). Manufacturing managers: live when owner = side, never cached (their
    /// ObservedBy is always 0; owner 3 = both frozen).
    /// </summary>
    static SideSet Live(GameObject o) => o is ManufacturingManager ? SideSet.Only(o.Owner)
        : o.LiveSides ??= SideSet.Only(o.Owner);

    /// <summary>True when the side sees the object live.</summary>
    public static bool IsLive(GameObject o, Owner side) => Live(o)[side];

    /// <summary>
    /// Live condition per side: owner = s or (ObservedBy_s and Completed and not Enroute). Live to frozen: the view
    /// keeps the current values (snapshot); frozen to live: full refresh of the view and of its direct contents (live
    /// content views already mirror the real objects; frozen ones whose real object left are dropped from the view
    /// tree: parent = staging). Run by the owner hook, the Usable notifier and the ObservedBy hooks.
    /// </summary>
    internal static void RecomputeLive(GameState game, GameObject o)
    {
        // Setup bypasses the setters; step 24 initialises the live states; managers: ManagerOwnerChanged.
        if (!game.Ready || o is ManufacturingManager || o.Deleted)
        {
            return;
        }

        SideSet old = Live(o);
        SideSet now = SideSet.None;
        foreach (Owner side in Sides)
        {
            if (o.Owner == side || o.Observed[side] && o.Completed && !o.Enroute)
            {
                now = now.With(side, true);
            }
        }

        if (now == old)
        {
            return;
        }

        o.LiveSides = now;
        foreach (Owner side in Sides)
        {
            bool was = old[side];
            bool live = now[side];
            if (was && !live)
            {
                Snapshot(game, o, side, fromLive: true);
            }
            else if (!was && live)
            {
                Mission? stale = Role(game, o, side);
                game.ViewRefreshed(o, side);
                // The full refresh's copy (posted by ViewRefreshed).
                if (o is StarSystem ns)
                {
                    CopyNeverControlled(game, ns, side);
                }
                // The role copy runs (context 1).
                PostRole(game, o, stale);
                // A live view mirrors the real object: its entry's frozen-period Parent / RoleMission are no state of
                // the original
                // the next live to frozen snapshot rewrites them.
                if (game.Views.TryGetValue((o, side), out View? entry))
                {
                    (entry.Parent, entry.RoleMission) = (null, null);
                }

                foreach ((GameObject x, View? v) in FrozenContentViews(game, o, side))
                {
                    // The drop, then the staging pass.
                    if (x.Container != o)
                    { Drop(game, x, side, v); Pass(game, x, side); }
                }
                // The refresh copied Destroyed / parent into the view.
                Objects.ReadyTest(game, o);
            }
        }
    }

    /// <summary>
    /// View-tree drop: the view goes into the side's view of the staging container (no system
    /// above it: location none) and posts a parent-change notification (from the old view parent to the staging
    /// container) behind the parent-refresh gates. Drops run after the refreshes, in ascending view key order (second
    /// loop of the content refresh, verified).
    /// </summary>
    static void Drop(GameState game, GameObject x, Owner side, View v)
    {
        // Already in staging, nothing.
        if (v.Parent == game.Staging)
        {
            return;
        }

        GameObject? old = v.Parent;
        v.Parent = game.Staging;
        if (game.Controllers.ContainsKey(side) && game.Ready)
        {
            game.Messages.Add((side, ViewMessageType.Parent, x, game.Staging, old));
        }
        // A view parent change: the moved object, then the old parent.
        Objects.ReadyTest(game, x);
        Objects.ReadyTest(game, old);
    }

    /// <summary>
    /// The day side s's view of o was last updated: today while live, else the frozen view's write day (0: never
    /// written).
    /// </summary>
    public static int UpdatedDay(GameState game, GameObject o, Owner side) =>
        IsLive(o, side) ? game.Day : game.Views.TryGetValue((o, side), out View? v) ? v.Updated : 0;

    /// <summary>
    /// Side s's view of o is Destroyed: live to the real flag, frozen to the view's; null = no view (fresh or deleted).
    /// </summary>
    internal static bool? ViewDestroyed(GameState game, GameObject o, Owner side) =>
        IsLive(o, side)
            ? o.Destroyed
            : game.Views.TryGetValue((o, side), out global::OpenSWR.Sim.View? v) ? v.Destroyed : null;

    /// <summary>Side s's view of o has Created set (live: the real flag; fresh: clear).</summary>
    internal static bool ViewCreated(GameState game, GameObject o, Owner side) =>
        IsLive(o, side) ? o.Created : game.Views.TryGetValue((o, side), out View? v) && v.Created;

    /// <summary>
    /// Side s's view of o has content views (live views of real contents, frozen views parented to o).
    /// </summary>
    internal static bool HasContentViews(GameState game, GameObject o, Owner side)
    {
        foreach (GameObject x in o.Contents)
        {
            if (IsLive(x, side))
            {
                return true;
            }
        }

        foreach (GameObject x in game.Views.ParentedTo(o, side))
        {
            if (!IsLive(x, side))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Parent copy of a frozen view, run by the parent setter for side 1 then side 2 before the parent-change hook:
    /// a frozen view whose view parent OP is live for that side and is not the new real parent is dropped into staging
    /// (parent change post OP to staging); a frozen OP: nothing (the stale parent stays); no view or no view parent:
    /// nothing (Inferred: the copy needs both views). Live views move with the real object (the setter's parent-change
    /// post). After a move or a drop the staging pass runs on the view (<see cref="Pass"/>; per side: side 1 copy and
    /// pass, then side 2).
    /// </summary>
    internal static void ParentCopy(GameState game, GameObject o, GameObject parent)
    {
        // Setup bypasses the setters.
        if (!game.Ready)
        {
            return;
        }

        foreach (Owner side in Sides)
        {
            if (IsLive(o, side))
            {
                Pass(game, o, side);
            }
            else if (game.Views.TryGetValue((o, side), out View? v) && v.Parent is { } op && op != parent
                && IsLive(op, side))
            {
                Drop(game, o, side, v);
                Pass(game, o, side);
            }
        }
    }

    /// <summary>
    /// Side s's view parent: the real container while the view is live, else the frozen view's parent (fresh view:
    /// none).
    /// </summary>
    public static GameObject? ViewParent(GameState game, GameObject x, Owner side) =>
        IsLive(x, side) ? x.Container : game.Views.TryGetValue((x, side), out View? v) ? v.Parent : null;

    /// <summary>
    /// Side s's frozen views parented to o with their entries, in ascending key order, taken before any of them
    /// changes.
    /// </summary>
    static List<(GameObject Object, View View)> FrozenContentViews(GameState game, GameObject o, Owner side) =>
        [.. game.Views.ParentedTo(o, side).Where(x => !IsLive(x, side)).OrderBy(x => x.Key)
            .Select(x => (x, game.Views[(x, side)]))];

    /// <summary>
    /// Side s's content views of o in ascending key order: live views of its real contents and frozen views whose
    /// parent is o.
    /// </summary>
    static List<GameObject> ContentViews(GameState game, GameObject o, Owner side)
    {
        var views = new List<GameObject>();
        foreach (GameObject x in o.Contents)
        {
            if (IsLive(x, side))
            {
                views.Add(x);
            }
        }
        // A frozen view's object is not live, so it is never one of the live contents above.
        foreach (GameObject x in game.Views.ParentedTo(o, side))
        {
            if (!IsLive(x, side))
            {
                views.Add(x);
            }
        }

        return [.. views.OrderBy(x => x.Key)];
    }

    /// <summary>
    /// Staging pass on side s's view of x: only when the view's parent chain reaches the staging container;
    /// first on its content views (recursively), then on the view: real x Destroyed, not Locked and its real parent
    /// staging: its content views are dropped into staging (parent-change post each, ascending key, Inferred order),
    /// the side's context flag is set to the view's Created flag; characters / special forces: the class pass
    /// (<see cref="RoleClear"/>); a frozen view then takes Destroyed: a change posts the Destroyed view message (parent
    /// staging) when the flag is set (the side's controller acknowledges with AcknowledgeDestroyed); finally the view
    /// itself is dropped (nothing when already in staging). Every class. Repeating it posts nothing new.
    /// </summary>
    static void Pass(GameState game, GameObject x, Owner side)
    {
        if (!InStaging(game, x, side))
        {
            return;
        }

        foreach (GameObject c in ContentViews(game, x, side))
        {
            Pass(game, c, side);
        }

        if (!x.Destroyed || x.Locked || x.Container != game.Staging)
        {
            return;
        }

        foreach (GameObject c in ContentViews(game, x, side))
        {
            // Live content views: none (the real object is empty at staging).
            if (game.Views.TryGetValue((c, side), out View? cv))
            {
                Drop(game, c, side, cv);
            }
        }

        bool live = IsLive(x, side);
        View? pv = null;
        if (!live && (!game.Views.TryGetValue((x, side), out pv) || pv.Parent is null))
        {
            // A fresh view (no entry, or none parent) sits in the side's staging view: it takes Destroyed silently
            // below
            // (not Created: no Destroyed view message, no strike entry, no role post; Drop finds it in staging).
            (pv ??= game.Views[(x, side)] = new View { Owner = Owner.Neutral }).Parent = game.Staging;
        }

        bool flag = live ? x.Created : pv!.Created;
        if (x is Agent a)
        {
            RoleClear(game, a, side, flag, pv);
        }

        if (pv is null)
        {
            return;
        }

        if (!pv.Destroyed)
        {
            pv.Destroyed = true;
            if (flag && game.Controllers.ContainsKey(side) && game.Ready)
            {
                game.Messages.Add((side, ViewMessageType.Destroyed, x, game.Staging, null));
            }
            // This Destroyed view message joins the strike's group (UI only).
            if (flag)
            {
                Combat.StrikeStaged(game, x, side, pv.Completed);
            }
            // View Destroyed write.
            Objects.ReadyTest(game, x);
        }
        Drop(game, x, side, pv);
    }

    /// <summary>
    /// Pass's parent-chain test: side s's view of x reaches the staging container. A non-live view without an entry or
    /// with a none parent is a fresh view, which the original parents to the side's staging view from its creation:
    /// it counts as reaching staging. Roots without a real container (systems, sectors; the galaxy is never inserted)
    /// do not (Inferred: openswr keeps no galaxy / sector parents). <see cref="ViewParent"/> stays as it is for its
    /// other callers.
    /// </summary>
    static bool InStaging(GameState game, GameObject x, Owner side)
    {
        for (GameObject? p = x; p is not null; p = ViewParent(game, p, side))
        {
            if (p == game.Staging)
            {
                return true;
            }

            if (!IsLive(p, side) && p.Container is not null
                && !(game.Views.TryGetValue((p, side), out View? v) && v.Parent is not null))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Writes the view's frozen copy. <paramref name="fromLive"/>: the live to frozen transition, where the view
    /// already held the real values (no field changes, so no ready-test trigger; the entry's own values are no state
    /// then).
    /// </summary>
    static View Snapshot(GameState game, GameObject o, Owner side, bool fromLive = false)
    {
        if (!game.Views.TryGetValue((o, side), out View? v))
        {
            game.Views[(o, side)] = v = new View();
        }

        (GameObject? oldParent, bool wasDestroyed) = (v.Parent, v.Destroyed);
        v.Owner = o.Owner;
        v.Parent = o.Container;
        v.Destroyed = o.Destroyed;
        v.Enroute = o.Enroute;
        v.EnrouteActive = o.EnrouteActive;
        v.Completed = o.Completed;
        v.Created = o.Created;
        v.BuilderKey = o.BuilderKey;
        if (o is Agent a)
        {
            v.RoleMission = a.Mission;
        }

        if (o is StarSystem s)
        {
            (v.Uprising, v.Populated, v.Support, v.Explored, v.Blockade, v.Battle, v.Control) = (s.Uprising,
                s.Populated, s.Support, s.Explored, s.Blockade, s.Battle, s.Control);
        }
        // Full refresh only.
        if (o is StarSystem ns && !fromLive)
        {
            v.NeverBeenControlled = ns.NeverBeenControlled;
        }

        if (o is ManufacturingManager m)
        {
            (m.ViewTargetKey[(int)side], v.QueueCount) = (m.TargetKey, m.Orders.Count);
        }

        if (o is Mission ms)
        {
            (v.TaskStatus, v.CompletionStatus) = (ms.TaskStatus, ms.CompletionStatus);
        }

        if (o is Character c)
        {
            v.Captured = c.Captured;
        }

        v.Damaged = o.Damaged;
        v.Usable = o.Usable;
        if (Family.IsCapitalShip(o.Type))
        {
            v.Speed = Orders.Speed(game, o);
        }

        v.Updated = game.Day;
        if (fromLive && o is StarSystem)
        {
            v.DefensesUpdated = game.Day;
        }
        // View Destroyed write / view parent change.
        if (!fromLive && (v.Destroyed != wasDestroyed || v.Parent != oldParent))
        {
            Objects.ReadyTest(game, o);
            if (v.Parent != oldParent)
            {
                Objects.ReadyTest(game, oldParent);
            }
        }
        return v;
    }
}
