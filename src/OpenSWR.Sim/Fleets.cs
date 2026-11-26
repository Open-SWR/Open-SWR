using OpenSWR.Data.Dat;
namespace OpenSWR.Sim;

/// <summary>
/// Unit movement (departure, travel, arrival), placeholder fleets, the placement solver, the deployment check and the
/// Battle/Blockade evaluation. Battle consequences are in <see cref="Combat"/>.
/// </summary>
public static partial class Fleets
{
    /// <summary>Fleet type SdRef of placeholders.</summary>
    // Family 8, index 4.
    const uint FleetType = 134217732;

    /// <summary>
    /// A capital ship (20-27) of the fleet's owner that is Existing, Completed and not EnrouteActive.
    /// </summary>
    internal static bool HasReadyShip(Fleet f) =>
        f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Owner == f.Owner && x.Existing && x.Completed
            && !x.EnrouteActive);

    /// <summary>Can travel. Base: Constructed. Fleets need a ready capital ship.</summary>
    internal static bool CanTravel(GameObject o) => o is Fleet f ? HasReadyShip(f) : o.Constructed;

    // Departure, travel, arrival.

    /// <summary>
    /// Move (manager 249), the run of the Move order event and of mission travel: an object that cannot travel is only
    /// re-parented; else, if HyperdriveActive is clear, EnrouteActive := (locations differ); unless Destroyed,
    /// parent := destination. Its handler starts the travel.
    /// </summary>
    public static void Move(GameState game, GameObject o, GameObject destination)
    {
        if (!CanTravel(o))
        { SetParent(game, o, destination); return; }
        if (!o.HyperdriveActive)
        {
            Objects.SetEnrouteActive(game, o, Missions.Location(o) != Missions.Location(destination));
        }

        if (!o.Destroyed)
        {
            SetParent(game, o, destination);
        }
    }

    /// <summary>
    /// Set parent with the fleet override: a fleet accepts a system; moved into a fleet it stays and every content
    /// that is Existing and Completed is re-parented into the destination fleet (each with its own handler); other
    /// destinations are refused.
    /// </summary>
    public static void SetParent(GameState game, GameObject o, GameObject destination)
    {
        if (o is not Fleet fleet || destination is StarSystem)
        { Objects.SetParent(game, o, destination); return; }
        if (destination is not Fleet target)
        {
            return;
        }

        foreach (GameObject? x in fleet.Contents.Where(x => x.Existing && x.Completed).ToList())
        {
            Objects.SetParent(game, x, target);
        }
    }

    /// <summary>
    /// Travel start (249) from the location of <paramref name="from"/> to that of <paramref name="to"/>: only if the
    /// object can travel, HyperdriveActive is clear and both locations exist and differ. t = travel days between
    /// two systems, else (an abode end) 1; EnrouteActive := 1, travel timer Base := t (Variance 0), DepDest := the
    /// destination location, HyperdriveActive := 1 (slot Active to roll(0), post the HyperdriveChanged notification),
    /// ETA := Day + t.
    /// </summary>
    public static void Travel(GameState game, GameObject o, GameObject? from, GameObject? to)
    {
        if (!CanTravel(o) || o.HyperdriveActive)
        {
            return;
        }

        GameObject? a = from is null ? null : Missions.Location(from);
        GameObject? b = to is null ? null : Missions.Location(to);
        if (a is null || b is null || a == b)
        {
            return;
        }

        int t = a is StarSystem x && b is StarSystem y ? Orders.TravelDays(game, x, y, Orders.Speed(game, o)) : 1;
        Objects.SetEnrouteActive(game, o, true);
        TimerCatalogue.Slot(game, TimerType.Travel, o.Ref, o).SetBase(game, t);
        o.Destination = b;
        Objects.SetHyperdriveActive(game, o, true);
        o.Eta = game.Day + t;
    }

    /// <summary>
    /// HyperdriveChanged handler: skipped for a Destroyed object. Characters and special forces (48-63): on 1 to 0
    /// their mission runs its arrival check. Others: if <see cref="NewLeg"/> reports arrival, EnrouteActive := 0
    /// (Usable cascade, notifications); no container change, no deployment.
    /// </summary>
    internal static void OnHyperdriveChanged(GameState game, GameObject o, bool value)
    {
        if (o.Destroyed)
        {
            return;
        }

        if (Family.Of(o.Type) is >= Families.MajorCharacter and < Families.Mission)
        {
            if (!value && o is Agent { Mission: { } m })
            {
                Missions.ArrivalCheck(game, m);
            }

            return;
        }
        if (NewLeg(game, o))
        {
            Objects.SetEnrouteActive(game, o, false);
        }
    }

    /// <summary>
    /// Manager 249 new-leg check: if the location differs from DepDest (re-parented in hyperspace), a new leg from
    /// DepDest to the location; returns arrived = not HyperdriveActive.
    /// </summary>
    internal static bool NewLeg(GameState game, GameObject o)
    {
        if (o.Destination is { } departure && Missions.Location(o) != departure)
        {
            Travel(game, o, departure, o);
        }

        return !o.HyperdriveActive;
    }

    /// <summary>
    /// Deployment check (249), no RNG: 1. not Destroyed but the parent is: the parent-destroyed hook (Completed and not
    /// EnrouteActive: Inferred "destroyed with the parent", not modelled; else Autorouting; characters by their own
    /// rule); 2. unless Autorouting or Destroyed: the parent's acceptance (same owner; systems also accept troops of
    /// any owner when unpopulated) refused to capture; 3. unless Autorouting or Destroyed: sandbox side = owner, type
    /// 1008, mode 1 (Usable), the object placed into its current parent (its own demand counts only if it is not
    /// Usable, Inferred), refused to overflow; 4. unless Autorouting or Destroyed: if (not Completed and located away
    /// from its BuilderKey's system) or Enroute, in a blockaded system whose blockading side differs from its owner,
    /// and not a fleet or capital ship to overflow.
    /// </summary>
    internal static void DeploymentCheck(GameState game, GameObject o)
    {
        if (!o.Destroyed && o.Container is { Destroyed: true })
        {
            ParentDestroyed(game, o, cascade: false);
        }

        bool Done() => o.Autorouting || o.Destroyed;
        if (Done() || o.Container is not { } parent)
        {
            return;
        }

        if (o.Owner != parent.Owner && !(parent is StarSystem { Populated: false } && Family.IsTroop(o.Type)))
        {
            Systems.Capture(game, o, parent.Owner);
        }

        if (Done())
        {
            return;
        }

        var sandbox = new Sandbox(mode: 1);
        // Already counted in the parent: adds nothing (Inferred).
        if (o.Usable)
        {
            sandbox.Commit(parent, o.Type, -1);
        }

        if (!CanPlace(game, parent, o.Type, o.Owner, CommandType.DestroyedParentPlacement, sandbox, o))
        {
            Systems.Overflow(game, o);
        }

        if (Done())
        {
            return;
        }

        if ((!o.Completed && o.System != o.BuilderKey?.System || o.Enroute) && o.System is { Blockade: true } s
            && Combat.BlockadingSide(s) != o.Owner && o is not Fleet && !Family.IsCapitalShip(o.Type))
        {
            Systems.Overflow(game, o);
        }
    }

    /// <summary>
    /// Parent destroyed, object hook (<paramref name="cascade"/> = argument 1 from the parent's Destroyed hook,
    /// else 0 from the deployment check): characters (<see cref="Prisoners.ParentDestroyed"/>); fleets:
    /// nothing; special forces: cascade to not EnrouteActive and not Destroyed to destroyed with the parent, deployment
    /// to  not OnMission and not Destroyed to Autorouting; others (argument ignored): Completed and not EnrouteActive
    /// to destroyed with the parent, else Autorouting unless Destroyed.
    /// </summary>
    internal static void ParentDestroyed(GameState game, GameObject o, bool cascade)
    {
        if (o is Character c)
        {
            Prisoners.ParentDestroyed(game, c);
        }
        else if (o is Fleet)
        {
            return;
        }
        else if (Family.IsSpecialForce(o.Type))
        {
            if (cascade)
            {
                if (!o.EnrouteActive && !o.Destroyed)
                {
                    DestroyedWithParent(game, o);
                }
            }
            else if (o is Agent { OnMission: false, Destroyed: false })
            {
                Objects.SetAutorouting(game, o);
            }
        }
        else if (o.Completed && !o.EnrouteActive)
        {
            DestroyedWithParent(game, o);
        }
        else if (!o.Destroyed)
        {
            Objects.SetAutorouting(game, o);
        }
    }

    /// <summary>
    /// If the direct parent is Destroyed, DestroyedReason := the parent's (its own full Destroyed hook runs at once,
    /// depth-first inside the parent's content loop; loss records and refunds follow from its parent change).
    /// </summary>
    static void DestroyedWithParent(GameState game, GameObject o)
    {
        if (o.Container is { Destroyed: true } p)
        {
            Objects.Destroy(game, o, p.DestroyedReason);
        }
    }

    // Placement solver.

    /// <summary>
    /// The validation's sandbox: unit commits per container (add 1 placed, -1 removed) on top of the real contents, so
    /// the units of one order compete for the same capacity; contents count by the sandbox mode (1 Usable, 3 Existing).
    /// </summary>
    public sealed class Sandbox(int mode = 3)
    {
        /// <summary>
        /// Second side: command sandboxes take the targets' common owner (the first side is the side passed to the
        /// solver = the command's side); null = no separate second side (equal to the first).
        /// </summary>
        public Owner? Second { get; init; }
        readonly List<(GameObject Container, uint Type, int Add)> _commits = [];
        readonly HashSet<GameObject> _closed = [];
        /// <summary>Records that a container gains or loses units of a type in the trial.</summary>
        public void Commit(GameObject container, uint type, int add) => _commits.Add((container, type, add));
        /// <summary>All nine category records of the container := error Refusal.DestinationClosed.</summary>
        internal void Close(GameObject container) => _closed.Add(container);
        internal bool Closed(GameObject container) => _closed.Contains(container);
        internal Sandbox Copy()
        {
            var copy = new Sandbox(mode) { Second = Second };
            copy._commits.AddRange(_commits);
            copy._closed.UnionWith(_closed);
            return copy;
        }

        /// <summary>
        /// Units of families [lo, hi) in the container: direct contents matching the mode plus the commits.
        /// </summary>
        internal int Count(GameObject container, uint lo, uint hi) =>
            container.Contents.Count(x => (mode == 1 ? x.Usable : x.Existing) && Family.Of(x.Type) >= lo
                && Family.Of(x.Type) < hi)
            + _commits.Where(c => c.Container == container && Family.Of(c.Type) >= lo && Family.Of(c.Type) < hi)
                .Sum(c => c.Add);
    }
}

