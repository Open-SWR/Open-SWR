using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    // ---- command issue ----

    /// <summary>Validate, then the outbox (forwards to <see cref="OrderDesk.Issue"/>).</summary>
    internal bool Issue(GameState game, Command c, Claims used) => Desk.Issue(game, c, used);

    /// <summary>Remembered as refused (tests; forwards to <see cref="OrderDesk.Refused"/>).</summary>
    internal bool Refused(Command c) => Desk.Refused(c);
}
