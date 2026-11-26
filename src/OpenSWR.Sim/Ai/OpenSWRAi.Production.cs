using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    /// <summary>Free fighter places over a fleet's capital ships (own fleet: real contents).</summary>
    internal static int FighterRoom(GameState game, Fleet f) => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing).Sum(ship =>
        (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == ship.Type)?.FighterCapacity ?? 0) - ship.Contents.Count(y => Family.Of(y.Type) is >= Families.Fighter and < Families.Headquarters));

    internal static int TroopRoom(GameState game, GameObject ship) =>
        (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == ship.Type)?.TroopCapacity ?? 0) - ship.Contents.Count(y => Family.IsTroop(y.Type));

    // ---- rule 4: attack (OpenSWRAi.Attack.cs) ----

    /// <summary>Forwards to <see cref="AiQueries.TroopsAboard"/>.</summary>
    int TroopsAboard(IEnumerable<Fleet> group) => Queries.TroopsAboard(group);

    /// <summary>Forwards to <see cref="AiQueries.Carrying"/>.</summary>
    bool Carrying(Fleet f) => Queries.Carrying(f);

    /// <summary>
    /// The launch: the group (value >= 1.5 x <paramref name="defence"/>, a troop aboard) in one move. Refused as one order: every
    /// fleet's own move is validated first, the refused ones drop out, and the rest go only if they still meet both conditions and
    /// the day's budget covers all of them (no piecemeal launch, no lead fleet sent alone by accident).
    /// </summary>
    internal bool Launch(GameState game, List<Fleet> gathered, StarSystem target, int defence, Func<Fleet, int> value, Claims used, int troops = 1, Known? k = null,
        Func<List<Fleet>, bool>? accept = null)
    {
        bool Predicted(List<Fleet> group) => group.Sum(value) >= 1.5 * defence;
        bool Ready(List<Fleet> group) => group.Count > 0 && group.Any(Carrying) && TroopsAboard(group) >= troops && (accept ?? Predicted)(group);
        if (!Ready(gathered) || !Room) return false;
        if (Issue(game, new Command(CommandType.Move, Side) { Targets = [.. gathered.Select(f => ((GameObject)f, GroupMode.Object))], ArgRef = target }, used)) return true;
        var valid = gathered.Where(f => Valid(game, Move(Side, f, target))).ToList();
        if (!Ready(valid) || Budget - Issued < valid.Count) return false;
        foreach (var f in valid) Issue(game, Move(Side, f, target), used);
        return true;
    }

    // ---- save ----
}
