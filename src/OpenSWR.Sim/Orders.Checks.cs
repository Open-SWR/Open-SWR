using OpenSWR.Data.Dat;

namespace OpenSWR.Sim;

/// <summary>Command rules part: the check pipeline per family.</summary>
public static partial class Orders
{
    // Check pipeline (per family).

    /// <summary>
    /// Command check pipeline: pre-check (target expansion, empty (NoLocation), per event the pre-check slot then the
    /// single-owner test (NotOwner), own pre-check parts), class validation, event checks; the first error stands, a
    /// sub-step returning 0 gives (1, 1). The serial is taken by the caller only on success. Missions:
    /// <see cref="MissionEvents"/>.
    /// </summary>
    static (List<Action<GameState>> Events, OrderResult Result) BuildEvents(GameState game, Command c)
    {
        (List<GameObject> targets, OrderResult result) = Resolve(c);
        if (!result.Success)
        {
            return ([], result);
        }

        if (c.Type is CommandType.CreateMission or CommandType.CreateMoveMission)
        {
            return MissionEvents(game, c, targets);
        }

        if (targets.Count == 0)
        {
            return ([], Refusal.NoLocation);
        }
        // 1. pre-check over the event list: the pre-check slot, (missing-only lookup: never fails here), single owner.
        foreach (GameObject t in targets)
        {
            if (PreSlot(game, c, t) is { Success: false } slot)
            {
                return ([], slot);
            }

            if (t.Owner != targets[0].Owner)
            {
                return ([], Refusal.NotOwner);
            }
        }
        bool combat = c.Type is CommandType.Assault or (>= CommandType.Bombard and <= CommandType.BombardDestroy);
        // Own pre-check.
        if (c.Type == CommandType.Rename && targets.Count > 1)
        {
            return ([], Refusal.SeveralTargets);
        }

        if (combat)
        {
            // Own pre-checks: the prepared system event list: system direct (Missing), then the
            // system check; then the assault pre-check (8, 7) / (8, 5) or the bombard fleet scan (8, 6) / (8, 8).
            if (c.ArgRef is null || c.ArgRef.Destroyed)
            {
                return ([], Refusal.Missing);
            }

            if (c.ArgRef is not StarSystem)
            {
                return ([], Fail);
            }

            if (Combat.SystemCheck(game, c) is { Success: false } systemFail)
            {
                return ([], systemFail);
            }

            OrderResult check = c.Type == CommandType.Assault ? Combat.AssaultPreCheck(targets)
                : Combat.BombardCheck(game, c, targets);
            if (!check.Success)
            {
                return ([], check);
            }
        }
        // 2. class validation, 3. event checks.
        if (c.Type is >= CommandType.ProduceFacility and <= CommandType.ProduceTroop)
        {
            return ProductionEvents(game, c, targets);
        }

        if (c.Type == CommandType.SetProductionTarget)
        {
            return TargetEvents(game, c, targets);
        }

        var destinations = new List<GameObject?>();
        if (c.Type is CommandType.MoveObject or CommandType.CreateFleet)
        {
            if (c.Type == CommandType.MoveObject && MoveCheck(c, targets) is { Success: false } refused)
            {
                return ([], refused);
            }
            // CreateFleet: no resolve; the sandbox load fails.
            if (c.ArgRef is null or { Deleted: true })
            {
                return ([], Fail);
            }

            var sandbox = new Fleets.Sandbox { Second = targets[0].Owner };
            foreach (GameObject t in targets)
            {
                if (t.Container is { } from)
                {
                    sandbox.Commit(from, t.Type, -1);
                }

                if (Fleets.Place(game, c.ArgRef, t.Type, c.Side, c.Type, out OrderResult error, sandbox,
                    t) is not { } destination)
                {
                    return ([], error);
                }

                destinations.Add(destination);
            }
            // Not modelled: the MoveObject wrapper's rewrite of (NotInSystem) and (WrongDestinationKind) to
            // (RewrittenDestination) (command info set, Inferred meaning).
            for (int i = 0; i < targets.Count; i++)
            {
                if (MoveEventCheck(game, c, targets[i], destinations[i]!) is { Success: false } fail)
                {
                    return ([], fail);
                }
            }
        }
        // MissionOrder recall: after the base check, phase 4 gives (MissionNotStarted), phase not 8 gives
        // (MissionNotAtTarget).
        if (c.Type == CommandType.MissionOrder)
        {
            foreach (GameObject t in targets)
            {
                if (t is not Mission rm)
                {
                    return ([], Fail);
                }
                else if (rm.Phase == 4)
                {
                    return ([], Refusal.MissionNotStarted);
                }
                else if (rm.Phase != 8)
                {
                    return ([], Refusal.MissionNotAtTarget);
                }
            }
        }
        // SetReserved: if any target manager is Reserved, every event clears, else every event sets (a toggle over the
        // selection); read when the events are built, here at execution (Inferred: validation or execution not
        // checked).
        bool reserve = c.Type == CommandType.SetReserved && !targets.Any(t => ((ManufacturingManager)t).Reserved);
        // Event checks of the other families repeat their pre-check slots on unchanged state and pass.
        var events = new List<Action<GameState>>();
        for (int i = 0; i < targets.Count; i++)
        {
            GameObject t = targets[i];
            GameObject? destination = destinations.Count > 0 ? destinations[i] : null;
            events.Add(c.Type switch
            {
                // Scrap.
                CommandType.Scrap => g => Objects.Destroy(g, t, DestroyedReason.Scrapped),
                CommandType.MoveObject or CommandType.CreateFleet => g => Fleets.Move(g, t, destination!),
                // The views' Name message.
                CommandType.Rename => g => g.ViewMessage(ViewMessageType.Name, t),
                CommandType.CancelProduction => g =>
                {
                    foreach (GameObject u in ((ManufacturingManager)t)
                .Orders.ToList())
                    {
                        Objects.Destroy(g, u, DestroyedReason.ProductionCancelled);
                    }
                }
                ,
                // Command kind = type - ClearCommand, applied at the character's post (<see cref="SetCommandKind"/>).
                >= CommandType.ClearCommand
                and <= CommandType.MakeGeneral => g =>
                {
                    if (t is Character ch)
                    {
                        SetCommandKind(ch,
                c.Type - CommandType.ClearCommand);
                    }
                }
                ,
                // The assault event.
                CommandType.Assault => g => ((Fleet)t).Assault = true,
                // Event Bombard.
                >= CommandType.Bombard and <= CommandType.BombardDestroy => g => ((Fleet)t).Bombard = true,
                // SetReserved: Reserved := payload; the side-view copy needs nothing here (live views
                // read the real value, Knowledge.Reserved).
                CommandType.SetReserved => g => ((ManufacturingManager)t).Reserved = reserve,
                // AcknowledgeDestroyed run: the command side's view of the target acknowledges.
                CommandType.AcknowledgeDestroyed => g => Objects.Acknowledge(g, t, c.Side),
                // Rename, SetProductName: no sim effect.
                // MissionOrder recall: in phase 8 CompletionStatus := 2, set through a virtual call.
                CommandType.MissionOrder => g =>
                {
                    if (t is Mission { Phase: 8 } rm)
                    {
                        Missions.SetCompletion(g, rm,
                MissionCompletion.Aborted);
                    }
                }
                ,
                // CharacterOrder, CharacterManagerOrder: effects deferred, not modelled.
                _ => _ => { }
                ,
            });
        }
        // Assault / Bombard to BombardDestroy: the prepared system event (assault event, bombardment event) goes to the
        // FIFO after the fleet events.
        if (combat)
        {
            var s = (StarSystem)c.ArgRef!;
            events.Add(c.Type == CommandType.Assault ? g => Combat.Assault(g, s) : g => Combat.Bombard(g, s, c.Type));
        }
        return (events, OrderResult.Ok);
    }

    /// <summary>
    /// Event pre-check slot per family: every slot resolves its target direct (missing or Destroyed (Missing)) except
    /// AcknowledgeDestroyed (no check). Scrap: the generic check. Rename: fleets and capital ships get the generic
    /// check, characters / special forces pass, others (CannotRename). MoveObject / CreateFleet: fleets, capital ships,
    /// fighters, troops, the headquarters: the generic check; characters / special forces: pass; others
    /// (CannotRename)), then the headquarters blockade rule. ProduceFacility to ProduceTroop, SetReserved: manager
    /// resolver (another class to (1, 1)), the generic check, a non-Suspended member (AllSuspended). CancelProduction:
    /// manager resolver, the generic check, a non-empty queue (EmptyQueue). SetProductionTarget: manager resolver, the
    /// generic check. Combat fleets: fleet resolver (another family to (1, 1)), the generic check, a Completed
    /// non-Enroute capital ship ((NotCompleted) / (Enroute) / (8, 1)); Assault also the Blockade flag (8, 7). Other
    /// types (Inferred): the generic check.
    /// </summary>
    static OrderResult PreSlot(GameState game, Command c, GameObject t)
    {
        if (c.Type == CommandType.AcknowledgeDestroyed)
        {
            return OrderResult.Ok;
        }

        bool combat = c.Type is CommandType.Assault or (>= CommandType.Bombard and <= CommandType.BombardDestroy);
        bool manager = c.Type is (>= CommandType.ProduceFacility and <= CommandType.SetProductionTarget)
            or CommandType.SetReserved;
        // Resolver: wrong family.
        if (combat && t is not Fleet || manager && t is not ManufacturingManager)
        {
            return Fail;
        }

        if (t.Destroyed)
        {
            return Refusal.Missing;
        }

        uint f = Family.Of(t.Type);
        switch (c.Type)
        {
            // Fleets / capital ships the generic check, characters / special forces pass, others (CannotRename).
            case CommandType.Rename:
                return t is Fleet || Family.IsCapitalShip(t.Type) ? Check(c, t) : f is >= Families.MajorCharacter
                    and < Families.Mission ? OrderResult.Ok : Refusal.CannotRename;
            case CommandType.MoveObject or CommandType.CreateFleet:
                if (MovedByGenericCheck(f) && Check(c, t) is { Success: false } fail)
                {
                    return fail;
                }

                if (!MovedByGenericCheck(f) && f is not (>= Families.MajorCharacter and < Families.Mission))
                {
                    return Refusal.CannotRename;
                }

                return HeadquartersBlockade(game, t);
            // The generic check, then a non-empty queue (EmptyQueue).
            case CommandType.CancelProduction:
                if (Check(c, t) is { Success: false } cancelFail)
                {
                    return cancelFail;
                }

                return ((ManufacturingManager)t).Orders.Count > 0 ? OrderResult.Ok : Refusal.EmptyQueue;
            // SetReserved: the event slot runs the same checks.
            case (>= CommandType.ProduceFacility and <= CommandType.ProduceTroop) or CommandType.SetReserved:
                if (Check(c, t) is { Success: false } managerFail)
                {
                    return managerFail;
                }

                return Economy.Members((ManufacturingManager)t)
                    .Any(x => !x.Suspended) ? OrderResult.Ok : Refusal.AllSuspended;
            case CommandType.Assault:
                return Check(c, t) is { Success: false } fleetFail ? fleetFail : Combat.AssaultFleetCheck(t);
            case >= CommandType.Bombard and <= CommandType.BombardDestroy:
                return Check(c, t) is { Success: false } bombardFail ? bombardFail : Combat.ShipCheck(t);
            default:
                return Check(c, t);
        }
    }

    /// <summary>The generic check: fleets, troops, capital ships, fighters and the headquarters (family 32).</summary>
    static bool MovedByGenericCheck(uint family) => family is >= Families.Fleet and < Families.Headquarters
        or Families.Headquarters;

    /// <summary>
    /// Move pre-check part: an object that can travel, of families [32, 34) (headquarters), in
    /// a system with Blockade gives (Blockaded) when withdraw(S, F) is less than 31 (S, F as for WithdrawPercent).
    /// </summary>
    internal static OrderResult HeadquartersBlockade(GameState game, GameObject t) =>
        Family.Of(t.Type) is >= Families.Headquarters
        and < Families.IonCannon && Fleets.CanTravel(t) && t.System is { Blockade: true } s
        && Combat.Withdraw(game, s) < 31
            ? Refusal.Blockaded : OrderResult.Ok;

    /// <summary>
    /// Move validation: side = the first target's owner; the destination missing-only (NoDestination) (a Destroyed one
    /// passes and meets container acceptance); a destination of another owner is refused (DestinationRefused) unless
    /// all targets are fleets / capital ships, or all are troops and the destination is a system with Existing and
    /// without Populated (Inferred reading). The sandbox move per target is in BuildEvents.
    /// </summary>
    static OrderResult MoveCheck(Command c, List<GameObject> targets)
    {
        // Missing-only: a deleted key.
        if (c.ArgRef is not { Deleted: false } d)
        {
            return Refusal.NoDestination;
        }

        if (d.Owner == targets[0].Owner)
        {
            return OrderResult.Ok;
        }

        bool ships = targets.All(t => Family.Of(t.Type) is >= Families.Fleet
            and < Families.Troop || Family.IsCapitalShip(t.Type));
        bool troops = targets.All(t => Family.IsTroop(t.Type)) && d is StarSystem { Existing: true, Populated: false };
        return ships || troops ? OrderResult.Ok : Refusal.DestinationRefused;
    }

    /// <summary>
    /// Move event check: target direct (Missing); target class check (fleets, capital ships, fighters, troops,
    /// characters, special forces: the generic check; others (CannotRename)); a fresh sandbox (side = the target's
    /// owner) re-places the target directly into the chosen container to its acceptance error; for an object that can
    /// travel, to another system: speed 0 gives (CannotTravel), a troop whose container's owner differs from its own
    /// gives (DestinationRefused).
    /// </summary>
    static OrderResult MoveEventCheck(GameState game, Command c, GameObject t, GameObject destination)
    {
        if (t.Destroyed)
        {
            return Refusal.Missing;
        }

        uint family = Family.Of(t.Type);
        if (!MovedByGenericCheck(family) && family is not (>= Families.MajorCharacter and < Families.Mission))
        {
            return Refusal.CannotRename;
        }

        if (Check(c, t) is { Success: false } fail)
        {
            return fail;
        }

        var sandbox = new Fleets.Sandbox { Second = t.Owner };
        if (t.Container is { } from)
        {
            sandbox.Commit(from, t.Type, -1);
        }

        if (Fleets.Accept(game, destination, t.Type, t.Owner, c.Type, sandbox, t) is { Success: false } placement)
        {
            return placement;
        }

        if (Fleets.CanTravel(t) && Missions.Location(t) != Missions.Location(destination))
        {
            if (Speed(game, t) == 0)
            {
                return Refusal.CannotTravel;
            }

            if (Family.IsTroop(t.Type) && destination.Owner != t.Owner)
            {
                return Refusal.DestinationRefused;
            }
        }
        return OrderResult.Ok;
    }
}
