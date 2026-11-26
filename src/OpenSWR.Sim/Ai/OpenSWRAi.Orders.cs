using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    // Command issue.

    /// <summary>Validate, then the outbox (forwards to <see cref="OrderDesk.Issue"/>).</summary>
    internal bool Issue(GameState game, Command command, Claims used) => Desk.Issue(game, command, used);

    /// <summary>Remembered as refused (tests; forwards to <see cref="OrderDesk.Refused"/>).</summary>
    internal bool Refused(Command command) => Desk.Refused(command);
}
