namespace OpenSWR.Sim;

/// <summary>Command rules part: production, travel time and mission events.</summary>
public static partial class Orders
{
    // Production.

    /// <summary>
    /// Accepted manager kind per production type: ProduceFacility construction, ProduceShip shipyard, ProduceTroop
    /// training.
    /// </summary>
    static ManufacturingKind KindFor(CommandType type) => type switch
    {
        CommandType.ProduceFacility
        => ManufacturingKind.Construction,
        CommandType.ProduceShip => ManufacturingKind.Ship,
        _ => ManufacturingKind.Training
    };

    /// <summary>
    /// Count split of a production order over its managers, in target-list order: F = sum members (suspended
    /// included), q = count div F, r = count mod F, n_m = members(m)*q + min(members(m), r), then r -= min(members(m),
    /// r). F = 0 gives every manager 0.
    /// </summary>
    internal static List<int> Shares(IReadOnlyList<ManufacturingManager> managers, int count)
    {
        List<int> members = [.. managers.Select(m => Economy.Members(m).Count)];
        int f = members.Sum();
        int q = f == 0 ? 0 : count / f;
        int r = f == 0 ? 0 : count % f;
        var shares = new List<int>();
        foreach (int n in members)
        {
            shares.Add(n * q + Math.Min(n, r));
            r -= Math.Min(n, r);
        }

        return shares;
    }

    /// <summary>
    /// Validation (after the pre-check slots): per manager (class refusing the type to (WrongClass)) its TargetKey
    /// missing-only (never: TargetKey is always set; a Destroyed one meets container acceptance) and, if owned by
    /// another side, only families [20, 28) (DestinationRefused); product check (unresolvable product of [16, 64) gives
    /// (WrongClass); MaintenanceCost * count > free gives (NoMaintenance)); count split over F = sum members (suspended
    /// included): q = count div F, r = count mod F, n_m = members(m)*q + min(members(m), r), r -= min(members(m), r);
    /// per manager its queue leaves the sandbox and each node is placed by the solver at TargetKey, which gives the
    /// kept placement error. Event checks: the slot again (unchanged state, passes), the second sandbox (equal sides,
    /// not modelled), maintenance of the event's units (NoMaintenance).
    /// </summary>
    static (List<Action<GameState>>, OrderResult) ProductionEvents(GameState game, Command c, List<GameObject> targets)
    {
        uint product = c.Fields[0];
        int count = (int)c.Fields[1];
        var managers = new List<ManufacturingManager>();
        foreach (GameObject t in targets)
        {
            var m = (ManufacturingManager)t;
            // Class refuses the type.
            if (m.Kind != KindFor(c.Type))
            {
                return ([], Fail);
            }
            // TargetKey missing-only.
            if (m.TargetKey.Deleted)
            {
                return ([], Refusal.NoDestination);
            }

            if (m.TargetKey.Owner != m.Owner && !Family.IsCapitalShip(product))
            {
                return ([], Refusal.DestinationRefused);
            }

            managers.Add(m);
        }
        if (Family.Of(product) is >= Families.Troop and < Families.Mission && game.Definitions.Resolve(product) is null)
        {
            return ([], Fail);
        }

        if (game.Sides.TryGetValue(managers[0].Owner, out SideState? owner)
            && game.MaintenanceCost(product) * count > owner.MaintenanceCapacity - owner.MaintenanceAllocated)
        {
            return ([], Refusal.NoMaintenance);
        }

        List<int> shares = Shares(managers, count);
        var events = new List<Action<GameState>>();
        var counts = new List<int>();
        // First side = the command's side.
        var sandbox = new Fleets.Sandbox { Second = targets[0].Owner };
        for (int k = 0; k < managers.Count; k++)
        {
            ManufacturingManager m = managers[k];
            int n = shares[k];
            // The order cancels the queue.
            foreach (GameObject unit in m.Orders)
            {
                if (unit.Container is { } at)
                {
                    sandbox.Commit(at, unit.Type, -1);
                }
            }

            var parents = new List<GameObject>();
            for (int i = 0; i < n; i++)
            {
                // Per-node placement first runs a check: a product in no placement category gives (NotPlaceable).
                if (Fleets.Category(product) == Fleets.CapacityCategory.None)
                {
                    return ([], Refusal.NotPlaceable);
                }

                if (Fleets.Place(game, m.TargetKey, product, c.Side, c.Type, out OrderResult error,
                    sandbox) is not { } parent)
                {
                    return ([], error);
                }

                parents.Add(parent);
            }
            events.Add(g => Production(g, m, product, parents));
            counts.Add(n);
        }
        // The event check of every manager's own units. With one owner per selection and each share at most the count
        // checked above it never refuses; kept as the original's event check.
        for (int i = 0; i < managers.Count; i++)
        {
            SideState side = game.Sides[managers[i].Owner];
            if (game.MaintenanceCost(product) * counts[i] > side.MaintenanceCapacity - side.MaintenanceAllocated)
            {
                return ([], Refusal.NoMaintenance);
            }
        }
        return (events, OrderResult.Ok);
    }

    /// <summary>
    /// Production target SetProductionTarget, validation (after the pre-check slots: manager direct, the generic
    /// check): the destination missing-only (NoDestination); a destination of another owner with any queued unit that
    /// is not a capital ship [20, 28) gives (DestinationRefused) (empty queues pass). One sandbox, per manager in list
    /// order: empty queue - the destination direct (Destroyed (NoDestination)), then construction: owner != command
    /// side (DestinationOtherOwner), != the managers' owner (DestinationRefused), not Completed
    /// (DestinationNotCompleted), Enroute (DestinationEnroute), not a system (NotInSystem); shipyard / training: not
    /// Completed (DestinationNotCompleted), Enroute (DestinationEnroute), not a system / fleet / capital ship
    /// (NotInSystem). Non-empty queue: the queue leaves the sandbox, then each queued unit (queue order) gets its own
    /// solver container under SetProductionTarget, giving the kept placement error. Event checks repeat the slot
    /// (passes); not modelled: the side's view of the manager (unreachable after the generic check) and the second
    /// sandbox (equal sides).
    /// </summary>
    static (List<Action<GameState>>, OrderResult) TargetEvents(GameState game, Command c, List<GameObject> targets)
    {
        var managers = targets.Cast<ManufacturingManager>().ToList();
        Owner side = managers[0].Owner;
        // Missing-only: a deleted key.
        if (c.ArgRef is not { Deleted: false } d)
        {
            return ([], Refusal.NoDestination);
        }

        if (d.Owner != side && managers.Any(m => m.Orders.Any(u => !Family.IsCapitalShip(u.Type))))
        {
            return ([], Refusal.DestinationRefused);
        }
        // First side = the command's side.
        var sandbox = new Fleets.Sandbox { Second = side };
        var events = new List<Action<GameState>>();
        foreach (ManufacturingManager m in managers)
        {
            var nodes = new List<(GameObject Unit, GameObject Container)>();
            if (m.Orders.Count == 0)
            {
                OrderResult refused = EmptyQueueTarget(d, m.Kind, c.Side, side);
                if (!refused.Success)
                {
                    return ([], refused);
                }
            }
            else
            {
                foreach (GameObject unit in m.Orders)
                {
                    if (unit.Container is { } at)
                    {
                        sandbox.Commit(at, unit.Type, -1);
                    }
                }

                foreach (GameObject unit in m.Orders)
                {
                    if (Fleets.Place(game, d, unit.Type, c.Side, CommandType.SetProductionTarget, out OrderResult error,
                        sandbox, unit) is not { } container)
                    {
                        return ([], error);
                    }

                    nodes.Add((unit, container));
                }
            }
            events.Add(g => Target(g, m, d, nodes));
        }
        return (events, OrderResult.Ok);
    }

    /// <summary>
    /// Destination check of a manager with an empty queue: Destroyed (NoDestination); construction: owner != command
    /// side (DestinationOtherOwner), != the managers' owner (DestinationRefused); then not Completed
    /// (DestinationNotCompleted), Enroute (DestinationEnroute); not a system (construction) or not a system / fleet /
    /// capital ship (shipyard / training) (NotInSystem).
    /// </summary>
    static OrderResult EmptyQueueTarget(GameObject d, ManufacturingKind kind, Owner commandSide, Owner side)
    {
        if (d.Destroyed)
        {
            return Refusal.NoDestination;
        }

        bool construction = kind == ManufacturingKind.Construction;
        if (construction && d.Owner != commandSide)
        {
            return Refusal.DestinationOtherOwner;
        }

        if (construction && d.Owner != side)
        {
            return Refusal.DestinationRefused;
        }

        if (!d.Completed)
        {
            return Refusal.DestinationNotCompleted;
        }

        if (d.Enroute)
        {
            return Refusal.DestinationEnroute;
        }

        bool system = d is StarSystem;
        bool placeable = construction ? system : system || d is Fleet || Family.IsCapitalShip(d.Type);
        return placeable ? OrderResult.Ok : Refusal.NotInSystem;
    }

    /// <summary>
    /// Target event: TargetKey := destination, then each node's unit is re-parented into its container in list order,
    /// without any capacity, owner, Blockade, Destroyed or Completed test (the walk stops only on a key deleted from
    /// the registry, which the sim never does). A queued unit is not Constructed, so it moves at once without travel
    /// and keeps the manager's points.
    /// </summary>
    static void Target(GameState game, ManufacturingManager m, GameObject destination,
        List<(GameObject Unit, GameObject Container)> nodes)
    {
        m.TargetKey = destination;
        foreach ((GameObject unit, GameObject? container) in nodes)
        {
            Objects.SetParent(game, unit, container);
        }
    }

    /// <summary>
    /// Production event: cancel the queue (every queued unit DestroyedReason ProductionCancelled, no refund: not
    /// Completed), then create the units node by node (owner = manager's owner, Created 1, Completed 0) in each node's
    /// parent, BuilderKey := manager. A production order replaces the queue.
    /// </summary>
    static void Production(GameState game, ManufacturingManager m, uint product, List<GameObject> parents)
    {
        foreach (GameObject unit in m.Orders.ToList())
        {
            Objects.Destroy(game, unit, DestroyedReason.ProductionCancelled);
        }

        foreach (GameObject parent in parents)
        {
            Objects.Create(game, product, m.Owner, parent, completed: false).BuilderKey = m;
        }
    }

    // Travel time.

    /// <summary>
    /// Days: dist = isqrt'(dx^2 + dy^2) over the systems' SD X/Y; t = ((dist div G TravelDistanceDivisor) * speed)
    /// div 100; dist != 0 and t = 0 to 1.
    /// </summary>
    public static int TravelDays(GameState game, StarSystem from, StarSystem to, int speed)
    {
        int dist = Distance(from, to);
        int t = dist / game.Rules.TravelDistanceDivisor * speed / 100;
        return dist != 0 && t == 0 ? 1 : t;
    }

    /// <summary>Dist = isqrt'(dx^2 + dy^2) over the systems' SD X/Y.</summary>
    public static int Distance(StarSystem a, StarSystem b)
    {
        int dx = a.Definition.X - b.Definition.X;
        int dy = a.Definition.Y - b.Definition.Y;
        return Isqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// isqrt' = floor(sqrt n), except 0 for n &lt;= 0, 1 for n in {1, 2, 3}, and floor(sqrt n) - 1 when n = 4^k (k >=
    /// 1).
    /// </summary>
    public static int Isqrt(int n)
    {
        if (n <= 0)
        {
            return 0;
        }

        if (n <= 3)
        {
            return 1;
        }

        int s = (int)Math.Sqrt(n);
        while (s * s > n)
        {
            s--;
        }

        while ((s + 1) * (s + 1) <= n)
        {
            s++;
        }

        int k = n;
        while (k % 4 == 0)
        {
            k /= 4;
        }
        // n is a power of 4.
        return k == 1 ? s - 1 : s;
    }

    /// <summary>
    /// Speed percentage (larger = slower). Capital ships (0 unless Existing): Hyperdrive - m1, if 0 HyperdriveIfDamaged
    /// - m2, if 0 (the DestroyedReason check is not modelled: 0) 100; m1 = Hyperdrive * PrimaryHyperdriveModifier, m2 =
    /// HyperdriveIfDamaged * BackupHyperdriveModifier. Fighters: modifiers 0, so Hyperdrive, else HyperdriveIfDamaged,
    /// else 100 (0 unless Existing). Characters: MissionHyperdriveModifier (initial G HyperdriveModifier) if Existing,
    /// else 0. Fleets: over their Completed, not EnrouteActive capital ships in key order, the first sets v, a slower
    /// one (larger value) or speed 0 replaces it, so the slowest ship decides; 0 sticks; no ship to 0. Others: G
    /// HyperdriveModifier if Existing, else 0.
    /// </summary>
    public static int Speed(GameState game, GameObject o)
    {
        uint f = Family.Of(o.Type);
        if (f is >= Families.CapitalShip and < Families.Headquarters)
        {
            bool fighter = f >= Families.Fighter;
            // Fighters too.
            if (!o.Existing)
            {
                return 0;
            }

            SdRecord r = game.Definitions.Resolve(o.Type)!;
            int primary = r.Get(SdField.Hyperdrive);
            int backup = r.Get(SdField.HyperdriveIfDamaged);
            int v = primary - (fighter ? 0 : primary * o.Critical(CriticalSlot.PrimaryHyperdrive));
            if (v == 0)
            {
                v = backup - (fighter ? 0 : backup * o.Critical(CriticalSlot.BackupHyperdrive));
            }

            return v == 0 ? 100 : v;
        }
        if (o is Character c)
        {
            return c.Existing ? c.MissionHyperdriveModifier ?? game.Rules.HyperdriveModifier : 0;
        }

        if (f is >= Families.Fleet and < Families.Troop)
        {
            int? v = null;
            foreach (GameObject ship in o.Contents
                .Where(x => Family.IsCapitalShip(x.Type) && x.Completed && !x.EnrouteActive))
            {
                int s = Speed(game, ship);
                if (v is null || (v != 0 && (s > v || s == 0)))
                {
                    v = s;
                }
            }
            return v ?? 0;
        }
        return o.Existing ? game.Rules.HyperdriveModifier : 0;
    }

    /// <summary>
    /// Command kind at the character's post (the system or the fleet): a kind 1-3 held by another own character of the
    /// post (directly in the same system, or aboard the capital ships of the same fleet) is cleared, so each kind has
    /// one holder per post. Inferred (user observation of the original: the previous holder silently loses it).
    /// </summary>
    static void SetCommandKind(Character ch, int kind)
    {
        if (kind != CommandKind.None)
        {
            IEnumerable<GameObject> post = ch.Container is { } ship && Family.IsCapitalShip(ship.Type)
                && ship.Container is Fleet f
                ? f.Contents.Where(x => Family.IsCapitalShip(x.Type)).SelectMany(x => x.Contents)
                : ch.Container?.Contents ?? [];
            foreach (Character other in post.OfType<Character>()
                .Where(o => o != ch && o.Owner == ch.Owner && o.CommandKind == kind).ToList())
            {
                other.CommandKind = CommandKind.None;
            }
        }
        ch.CommandKind = kind;
    }

    // Missions.

    /// <summary>
    /// Mission creation (CreateMission / CreateMoveMission, one event for the mission manager): team = the targets
    /// (characters, special forces), decoys = the second list, type = Fields[2] (a MISSNSD record), UserID = Fields[0],
    /// ObjectiveKey = TargetKey = ArgRef; validation: <see cref="MissionEligibility.Validate"/>.
    /// </summary>
    static (List<Action<GameState>>, OrderResult) MissionEvents(GameState game, Command c, List<GameObject> targets)
    {
        uint type = c.Fields[2];
        uint userId = c.Fields[0];
        // Pre-check slot (always present): team resolve, common location.
        if (MissionEligibility.PreCheck(game, c.Side, c.Type, targets, c.Decoys) is { } pre)
        {
            return ([], pre);
        }
        // Class validation.
        if (targets.Count == 0 && c.Decoys.Count == 0)
        {
            return ([], Refusal.NoLocation);
        }

        if (targets.Count > 0 && targets[0].Destroyed)
        {
            return ([], Refusal.Missing);
        }
        // The fixed "none" type (Inferred: SdRef 0).
        if (type == 0)
        {
            return ([], Refusal.NoMissionType);
        }
        // The original sets its unknown-type mission refusal but returns 0, which gives (WrongClass).
        if (game.Definitions.Missions.All(m => m.Common.Ref != type))
        {
            return ([], Fail);
        }

        Owner side = targets.Count > 0 ? targets[0].Owner : c.Side;
        if (side is not (Owner.Alliance or Owner.Empire))
        {
            return ([], Refusal.NotOwner);
        }
        // The side's view of the ArgRef (every object has one until deleted).
        if (c.ArgRef is null or { Deleted: true })
        {
            return ([], Refusal.NoTargetLocation);
        }
        // Callback 0: the TargetKey (its own errors refuse); movement types with a foreign TargetKey
        // (DestinationRefused); then Team and Decoys placed together into one container at the TargetKey (side = the
        // first member's owner, mode 3), giving the kept error, a TargetKey that is no container gives (WrongClass).
        // Event fields (step 9): Header.ArgRef := the ArgRef if the chosen container is the TargetKey, else the
        // container; the event's container field is set to the container; the mission takes ObjectiveKey :=
        // Header.ArgRef, TargetKey := that field.
        (GameObject? key, OrderResult? keyError) = MissionEligibility.TargetKey(game, type, side, c.ArgRef);
        if (keyError is { } ke)
        {
            return ([], ke);
        }
        // No TargetKey known: no placement (Inferred).
        GameObject objective = c.ArgRef;
        GameObject targetKey = c.ArgRef;
        if (key is not null)
        {
            if (Family.Of(type) is >= Families.Mission and < Families.AgentMission && Knowledge.See(game, key, side)
                .Owner != side)
            {
                return ([], Refusal.DestinationRefused);
            }

            var sandbox = new Fleets.Sandbox { Second = side };
            if (Fleets.PlaceGroup(game, key, [.. targets, .. c.Decoys], side, c.Type, out OrderResult error,
                sandbox) is not { } container)
            {
                return ([], error);
            }

            (objective, targetKey) = container == key ? (c.ArgRef, key) : (container, container);
        }
        // Event check: the full validation chain.
        if (MissionEligibility.Validate(game, c.Type, c.Side, type, targets, c.Decoys, c.ArgRef) is { } refused)
        {
            return ([], refused);
        }

        var team = targets.Cast<Agent>().ToList();
        var decoys = c.Decoys.Cast<Agent>().ToList();
        // Event run: the chain again on the event fields, then creation; a failing
        // re-check creates nothing (no object, no CompletionStatus, no mission serial).
        return ([g =>
        {
            if (MissionEligibility.Validate(g, c.Type, c.Side, type, team, decoys, objective) is null)
            {
                Missions.Create(g, type, c.Side, objective, team, decoys, userId, mandatory: false,
                    targetKey: targetKey);
            } }], OrderResult.Ok);
    }
}
