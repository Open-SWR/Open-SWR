using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    /// <summary>Systems taken from or lost to the other side since the last decision (forwards to <see cref="ChatLines.OwnerChanges"/>).</summary>
    internal void OwnerChanges(GameState game, Known? k = null) => Chat.OwnerChanges(game, k);

    /// <summary>The attack's chat line once an own fleet has arrived (forwards to <see cref="ChatLines.Arrivals"/>).</summary>
    internal void Arrivals(GameState game) => Chat.Arrivals(game);

    // ---- command issue ----

    /// <summary>Refusal key of a command (forwards to <see cref="OrderDesk.KeyOf"/>).</summary>
    static (CommandType, uint, uint, uint) KeyOf(Command c) => OrderDesk.KeyOf(c);

    /// <summary>Remembered as refused (tests; forwards to <see cref="OrderDesk.Refused"/>).</summary>
    internal bool Refused(Command c) => Desk.Refused(c);

    /// <summary>Validation only, with the refusal remembered (forwards to <see cref="OrderDesk.Valid"/>).</summary>
    bool Valid(GameState game, Command c) => Desk.Valid(game, c);

    /// <summary>Budget left this day (forwards to <see cref="OrderDesk.Room"/>).</summary>
    bool Room => Desk.Room;

    /// <summary>Validate, then the outbox (forwards to <see cref="OrderDesk.Issue"/>).</summary>
    internal bool Issue(GameState game, Command c, Claims used) => Desk.Issue(game, c, used);

    /// <summary>A move order of one object (forwards to <see cref="OrderDesk.Move"/>).</summary>
    static Command Move(Owner side, GameObject o, GameObject to) => OrderDesk.Move(side, o, to);
}
