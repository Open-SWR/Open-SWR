using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    /// <summary>
    /// One own troop move order (measurement): day, troop, the system it left, the step that ordered it.
    /// </summary>
    public sealed record TroopMove(int Day, uint Troop, uint From, string Step);

    // Troops by need.

    /// <summary>
    /// The troop need of one decision: the total, the defended systems' target garrisons (those the troops cover), the
    /// attack troops
    /// per target.
    /// </summary>
    internal sealed record TroopNeeds(int Total, Dictionary<StarSystem, int> Defend, Dictionary<StarSystem, int> Attack)
    {
        /// <summary>No need.</summary>
        public static readonly TroopNeeds None = new(0, [], []);
    }

    /// <summary>
    /// The troop need, the sum of: the garrisons (rule 1's need of each own system at risk,
    /// 1 in every other populated own system); the defence garrisons beyond those (<see cref="Defence"/>: every
    /// high-value threatened
    /// system's target garrison, covered or not); the attack troops of each current target.
    /// <see cref="TroopNeeds.Defend"/> holds the
    /// systems the side's troops cover.
    /// </summary>
    internal TroopNeeds TroopNeed(GameState game, Known known)
    {
        List<StarSystem> own = Queries.Own(game).Where(s => s.Populated).ToList();
        (Dictionary<StarSystem, int>? targets, Dictionary<StarSystem, int>? covered) = Defence(game, known);
        Dictionary<StarSystem, int> attack =
            Board.Targets().ToDictionary(t => t, t => Queries.AttackTroopsFor(known, t));
        return new(
            own.Sum(Queries.Garrison)
                + targets.Sum(e => Math.Max(0, e.Value - Queries.Garrison(e.Key)))
                + attack.Values.Sum(),
            covered,
            attack);
    }

    /// <summary>Forwards to <see cref="AiQueries.AttackTroopsFor"/>.</summary>
    internal int AttackTroopsFor(Known known, StarSystem target) => Queries.AttackTroopsFor(known, target);

    /// <summary>Forwards to <see cref="AiQueries.OwnTroops"/>.</summary>
    internal int OwnTroops(GameState game) => Queries.OwnTroops(game);
}
