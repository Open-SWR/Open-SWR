namespace OpenSWR.Sim;

/// <summary>Fleet rules part: the placement solver.</summary>
public static partial class Fleets
{
    /// <summary>
    /// Solver: candidates = the destination; for a system the side's placeholder fleet there (new-fleet for
    /// CreateFleet, else reserve; first in key order, not Destroyed), then, only while the best so far is invalid, the
    /// capital ships of the side's Usable fleets; for a fleet its capital ships (the side's, Usable, key order). The
    /// destination is the initial best; every later candidate replaces it only if strictly better
    /// (<see cref="Better"/>). A valid best is committed to the sandbox. Null = no container.
    /// </summary>
    public static GameObject? Place(GameState game, GameObject destination, uint type, Owner side,
        CommandType commandType, Sandbox? sandbox = null, GameObject? unit = null) =>
        Place(game, destination, type, side, commandType, out _, sandbox, unit);

    /// <summary>
    /// Solver with its error: no valid candidate to the kept best's error (<see cref="Better"/>);
    /// the solver itself fails (destination not a system, fleet, capital ship or abode) gives Refusal.WrongClass.
    /// </summary>
    public static GameObject? Place(GameState game, GameObject destination, uint type, Owner side,
        CommandType commandType, out OrderResult error, Sandbox? sandbox = null, GameObject? unit = null)
    {
        GameObject? place = Solve(destination, side, commandType, c =>
        {
            OrderResult e = Accept(game, c, type, side, commandType, sandbox, unit);
            return (e, e.Success ? Remaining(game, c, type, sandbox) : 0);
        }, out error);
        if (place is not null)
        {
            sandbox?.Commit(place, type, 1);
        }

        return place;
    }

    static bool Supported(GameObject destination) =>
        destination is StarSystem or Fleet || Family.IsCapitalShip(destination.Type)
            || Family.Of(destination.Type) == Families.Abode;

    /// <summary>
    /// Candidate loop over <paramref name="evaluate"/> (error, remaining capacity; int.MaxValue = unlimited).
    /// Returns the valid best, or null with the kept best's error.
    /// </summary>
    static GameObject? Solve(GameObject destination, Owner side, CommandType commandType,
        Func<GameObject, (OrderResult Error, int Left)> evaluate, out OrderResult error)
    {
        error = Refusal.WrongClass;
        if (!Supported(destination))
        {
            return null;
        }

        GameObject best = destination;
        (OrderResult bestError, int bestLeft) = evaluate(destination);
        void Try(GameObject c)
        {
            (OrderResult e, int left) = evaluate(c);
            if (Better(e, left, bestError, bestLeft))
            {
                (best, bestError, bestLeft) = (c, e, left);
            }
        }
        List<GameObject> Ships(Fleet f) => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Owner == side
            && x.Usable).ToList();
        if (destination is StarSystem)
        {
            var fleets = destination.Contents.OfType<Fleet>().Where(f => f.Owner == side).ToList();
            bool newFleet = commandType == CommandType.CreateFleet;
            if (fleets.FirstOrDefault(f => (newFleet ? f.NewFleet : f.Reserve) && !f.Destroyed) is { } placeholder)
            {
                Try(placeholder);
            }
            // The capital-ship stage only while the best so far is invalid; once it runs every ship is compared.
            if (!bestError.Success)
            {
                foreach (GameObject? ship in fleets.Where(f => f.Usable).SelectMany(Ships).ToList())
                {
                    Try(ship);
                }
            }
        }
        else if (destination is Fleet fleet)
        {
            foreach (GameObject ship in Ships(fleet))
            {
                Try(ship);
            }
        }

        error = bestError;
        return bestError.Success ? best : null;
    }

    /// <summary>
    /// The new candidate against the best: a candidate with an acceptance error never wins; one with acceptance OK
    /// beats a best whose acceptance failed (even with its own capacity error); both accepted: a capacity error never
    /// wins, capacity OK beats a capacity error; both valid: unlimited beats limited, two unlimited never replace, two
    /// limited to strictly larger remaining. Refusal.WrongDestinationKind is an acceptance error. So with no valid
    /// candidate the destination's own error is kept unless a later candidate with only a capacity error replaced a
    /// destination whose acceptance failed (e.g. a fighter to an own fleet with full ships gives the first ship's
    /// Refusal.NoFighterRoom).
    /// </summary>
    static bool Better(OrderResult e, int left, OrderResult best, int bestLeft)
    {
        if (!e.Success && !IsCapacityError(e))
        {
            return false;
        }

        if (!best.Success && !IsCapacityError(best))
        {
            return true;
        }

        if (!e.Success)
        {
            return false;
        }

        return !best.Success || left > bestLeft;
    }

    /// <summary>
    /// Remaining capacity of a valid candidate for the unit; int.MaxValue = unlimited (a system's facility limit is
    /// left out: no other candidate takes facilities).
    /// </summary>
    static int Remaining(GameState game, GameObject container, uint type, Sandbox? sandbox)
    {
        if (!Family.IsCapitalShip(container.Type))
        {
            return int.MaxValue;
        }

        sandbox ??= new Sandbox();
        SdRecord r = game.Definitions.Resolve(container.Type)!;
        return Family.IsFighter(type)
            ? r.Get(SdField.FighterCapacity) - sandbox.Count(container, Families.Fighter, Families.Headquarters)
            : Family.IsTroop(type)
                ? r.Get(SdField.TroopCapacity)
                    - sandbox.Count(container, Families.Troop, Families.CapitalShip) : int.MaxValue;
    }

    /// <summary>Capacity category of a unit type, in the order the placement groups take them.</summary>
    internal enum CapacityCategory
    {
        /// <summary>Not placeable.</summary>
        None,
        /// <summary>Capital ships.</summary>
        CapitalShips,
        /// <summary>Death-Star class ships.</summary>
        DeathStars,
        /// <summary>Fighters.</summary>
        Fighters,
        /// <summary>Facilities other than Mines.</summary>
        Facilities,
        /// <summary>Mines.</summary>
        Mines,
        /// <summary>Characters and special forces.</summary>
        Agents,
        /// <summary>Troops.</summary>
        Troops,
        /// <summary>Fleets.</summary>
        Fleets,
        /// <summary>Missions.</summary>
        Missions,
    }

    /// <summary>Capacity category of a unit type.</summary>
    internal static CapacityCategory Category(uint type) => Family.Of(type) switch
    {
        >= Families.CapitalShip and < Families.DeathStar => CapacityCategory.CapitalShips,
        >= Families.DeathStar and < Families.Fighter => CapacityCategory.DeathStars,
        >= Families.Fighter and < Families.Headquarters => CapacityCategory.Fighters,
        Families.Mine => CapacityCategory.Mines,
        >= Families.Headquarters and < Families.MajorCharacter => CapacityCategory.Facilities,
        >= Families.MajorCharacter and < Families.Mission => CapacityCategory.Agents,
        >= Families.Troop and < Families.CapitalShip => CapacityCategory.Troops,
        >= Families.Fleet and < Families.Troop => CapacityCategory.Fleets,
        >= Families.Mission and < Families.Sector => CapacityCategory.Missions,
        _ => CapacityCategory.None,
    };

    static bool IsCapacityError(OrderResult e) => e == Refusal.NoEnergy || e == Refusal.NoRawMaterials
        || e == Refusal.DeathStarLimit || e.Category == Families.CapitalShip;

    /// <summary>
    /// One solver run for a group placed together (mission Team then Decoy lists): one unit record built
    /// in list order (per member: in no category Refusal.NotPlaceable, Destroyed Refusal.Missing, not Created
    /// Refusal.NotCreated; the build stops at the first); the demand per category = the Existing members of it (sandbox
    /// mode 3); the members leave their places; then the candidate loop of
    /// <see cref="Place(GameState, GameObject, uint, Owner, CommandType, Sandbox, GameObject)"/> once with the summed
    /// demand (a candidate's error: acceptance errors before capacity errors, in category order; characters / special
    /// forces are unlimited wherever accepted); unsupported destination gives Refusal.WrongClass.
    /// </summary>
    public static GameObject? PlaceGroup(GameState game, GameObject destination, IReadOnlyList<GameObject> units,
        Owner side, CommandType commandType, out OrderResult error, Sandbox sandbox)
    {
        error = OrderResult.Ok;
        foreach (GameObject u in units)
        {
            error = Category(u.Type) == CapacityCategory.None ? Refusal.NotPlaceable
                : u.Destroyed ? Refusal.Missing : !u.Created ? Refusal.NotCreated : OrderResult.Ok;
            if (!error.Success)
            {
                return null;
            }
        }
        if (!Supported(destination))
        {
            error = Refusal.WrongClass;
            return null;
        }
        foreach (GameObject u in units)
        {
            if (u.Container is { } from)
            {
                sandbox.Commit(from, u.Type, -1);
            }
        }

        var groups = units.GroupBy(u => Category(u.Type)).OrderBy(g => g.Key).ToList();
        (OrderResult, int) Fit(GameObject c)
        {
            var results = groups.Select(g =>
            {
                Sandbox trial = sandbox.Copy();
                var members = g.Where(u => u.Existing).ToList();
                GameObject first = members.FirstOrDefault() ?? g.First();
                // Summed demand: the others first, then the fit of one.
                foreach (GameObject? u in members.Skip(1))
                {
                    trial.Commit(c, u.Type, 1);
                }

                return Accept(game, c, first.Type, side, commandType, trial, first);
            }).Where(e => !e.Success).ToList();
            return (results.FirstOrDefault(e => !IsCapacityError(e), results.FirstOrDefault(OrderResult.Ok)),
                int.MaxValue);
        }
        GameObject? place = Solve(destination, side, commandType, Fit, out error);
        if (place is not null)
        {
            foreach (GameObject u in units)
            {
                sandbox.Commit(place, u.Type, 1);
            }
        }

        return place;
    }

    /// <summary>
    /// Capacity model (demand 1 per unit and category). Systems: capital ships not accepted; base acceptance (Inferred:
    /// owner = the side) forgiven for fleets under MoveObject, characters / special forces under CreateMission, troops
    /// under MoveObject in an Explored, unpopulated, owner-3 system, never under CreateMoveMission; Blockade refuses
    /// Refusal.Blockaded except fleets under MoveObject, characters / special forces under CreateMission /
    /// CreateMoveMission and DestroyedParentPlacement; facilities [32, 48) need Energy - Existing facilities (any
    /// owner) - 1 >= 0, Mines also RawMaterial - Existing Mines - 1 >= 0. Fleets and capital ships first need the base
    /// acceptance (never forgiven). Fleets: capital ships only. Capital ships: fighters up to FighterCapacity, troops
    /// up to TroopCapacity, characters and special forces without limit. Nothing else holds units.
    /// </summary>
    public static bool CanPlace(GameState game, GameObject container, uint type, Owner side, CommandType commandType,
        Sandbox? sandbox = null, GameObject? unit = null) =>
        Accept(game, container, type, side, commandType, sandbox, unit).Success;

    /// <summary>
    /// <see cref="CanPlace"/> with the candidate's error, acceptance errors before capacity errors: system destroyed
    /// Refusal.NoDestination, other owner Refusal.DestinationOtherOwner, Blockade Refusal.Blockaded; class does not
    /// take the category Refusal.WrongDestinationKind; Energy Refusal.NoEnergy, RawMaterial Refusal.NoRawMaterials
    /// (Inferred), then the second-record Death Star limit Refusal.DeathStarLimit; fleets / capital ships: base
    /// acceptance owner Refusal.DestinationOtherOwner, not Completed Refusal.DestinationNotCompleted, Destroyed
    /// Refusal.NoDestination, Enroute Refusal.DestinationEnroute; capital ship full: fighters Refusal.NoFighterRoom,
    /// troops Refusal.NoTroopRoom.
    /// </summary>
    internal static OrderResult Accept(GameState game, GameObject container, uint type, Owner side,
        CommandType commandType, Sandbox? sandbox = null, GameObject? unit = null)
    {
        sandbox ??= new Sandbox();
        // Closed parent of a flag-0 destination search.
        if (sandbox.Closed(container))
        {
            return Refusal.DestinationClosed;
        }

        uint t = Family.Of(type);
        bool agent = t is >= Families.MajorCharacter and < Families.Mission;
        // Abode: characters / special forces only, unlimited, else Refusal.WrongDestinationKind; base acceptance owner
        // != side
        // Refusal.DestinationOtherOwner, forgiven only for them under CreateMission; no Blockade test.
        if (Family.Of(container.Type) == Families.Abode)
        {
            return !agent ? Refusal.WrongDestinationKind
                : container.Owner == side && container.Owner == (sandbox.Second ?? side)
                    || commandType == CommandType.CreateMission ? OrderResult.Ok
                : container.Owner != side ? Refusal.DestinationOtherOwner : Refusal.DestinationRefused;
        }

        return container is StarSystem s ? SystemAccept(s, type, side, commandType, sandbox, unit)
            : UnitAccept(game, container, type, side, sandbox);
    }

    /// <summary>Acceptance and capacity of a system destination.</summary>
    static OrderResult SystemAccept(StarSystem s, uint type, Owner side, CommandType commandType, Sandbox sandbox,
        GameObject? unit)
    {
        uint t = Family.Of(type);
        bool fleet = t is >= Families.Fleet and < Families.Troop;
        bool agent = t is >= Families.MajorCharacter and < Families.Mission;
        bool troop = Family.IsTroop(type);
        bool fleetMove = fleet && commandType == CommandType.MoveObject;
        bool agentMission = agent && commandType == CommandType.CreateMission;
        // Error priority: acceptance errors (accept slot), then the capacity slot's "does not take the
        // category" Refusal.WrongDestinationKind, then first-record capacity errors, then second-record ones.
        // Accept slot: destroyed system Refusal.NoDestination unless forgiven (fleets under MoveObject, characters
        // / special forces under CreateMission,
        // base acceptance owner Refusal.DestinationOtherOwner unless forgiven; Blockade Refusal.Blockaded only
        // without an
        // acceptance error and unless exempt.
        if (s.Destroyed && !(fleetMove || agentMission))
        {
            return Refusal.NoDestination;
        }
        // Base acceptance (owner != first side Refusal.DestinationOtherOwner, != second side
        // Refusal.DestinationRefused; Completed / Enroute never fire for a
        // system), cleared by the command-type forgiveness.
        bool forgiven = fleetMove || agentMission
            || troop && commandType == CommandType.MoveObject && s.Explored && s.Owner == Owner.Neutral
                && !s.Populated;
        if (!forgiven && s.Owner != side)
        {
            return Refusal.DestinationOtherOwner;
        }

        if (!forgiven && s.Owner != (sandbox.Second ?? side))
        {
            return Refusal.DestinationRefused;
        }

        if (s.Blockade
            && !(fleetMove || agent && commandType is CommandType.CreateMission or CommandType.CreateMoveMission
                || commandType == CommandType.DestroyedParentPlacement))
        {
            return Refusal.Blockaded;
        }

        if (Family.IsCapitalShip(type))
        {
            return Refusal.WrongDestinationKind;
        }

        if (Family.IsFacility(type)
            && s.Energy - sandbox.Count(s, Families.Headquarters, Families.MajorCharacter) - 1 < 0)
        {
            return Refusal.NoEnergy;
        }

        if (t == Families.Mine && s.RawMaterials - sandbox.Count(s, Families.Mine, Families.Refinery) - 1 < 0)
        {
            return Refusal.NoRawMaterials;
        }
        // Second record.
        return DeathStar.Room(s, sandbox, unit, type) ? OrderResult.Ok : Refusal.DeathStarLimit;
    }

    /// <summary>Acceptance and capacity of a fleet or capital ship destination.</summary>
    static OrderResult UnitAccept(GameState game, GameObject container, uint type, Owner side, Sandbox sandbox)
    {
        uint t = Family.Of(type);
        // Base acceptance for fleets and capital ships, every category and command type: owner = side (second side
        // the same), Completed (fleets: only when not a placeholder), not Destroyed, not Enroute.
        bool placeholder = container is Fleet fp && (fp.Reserve || fp.NewFleet);
        if (container is Fleet || Family.IsCapitalShip(container.Type))
        {
            if (container.Owner != side)
            {
                return Refusal.DestinationOtherOwner;
            }

            if (container.Owner != (sandbox.Second ?? side))
            {
                return Refusal.DestinationRefused;
            }

            if (!placeholder && !container.Completed)
            {
                return Refusal.DestinationNotCompleted;
            }

            if (container.Destroyed)
            {
                return Refusal.NoDestination;
            }

            if (container.Enroute)
            {
                return Refusal.DestinationEnroute;
            }
        }
        // A Death Star into a fleet: the fleet's records only (unlimited).
        if (container is Fleet)
        {
            return Family.IsCapitalShip(type) ? OrderResult.Ok : Refusal.WrongDestinationKind;
        }

        if (!Family.IsCapitalShip(container.Type))
        {
            return Refusal.WrongDestinationKind;
        }

        SdRecord r = game.Definitions.Resolve(container.Type)!;
        if (Family.IsFighter(type))
        {
            return r.Get(SdField.FighterCapacity) - sandbox.Count(container, Families.Fighter, Families.Headquarters)
                >= 1 ? OrderResult.Ok : Refusal.NoFighterRoom;
        }

        if (Family.IsTroop(type))
        {
            return r.Get(SdField.TroopCapacity) - sandbox.Count(container, Families.Troop, Families.CapitalShip) >= 1
                ? OrderResult.Ok : Refusal.NoTroopRoom;
        }

        return t is >= Families.MajorCharacter and < Families.Mission ? OrderResult.Ok : Refusal.WrongDestinationKind;
    }
}
