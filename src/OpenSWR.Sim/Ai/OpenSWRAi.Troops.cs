using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    /// <summary>One own troop move order (measurement): day, troop, the system it left, the step that ordered it.</summary>
    public sealed record TroopMove(int Day, uint Troop, uint From, string Step);

    /// <summary>Forwards to <see cref="AiQueries.Own"/>.</summary>
    internal List<StarSystem> Own(GameState game) => Queries.Own(game);

    /// <summary>Forwards to <see cref="AiQueries.Fleets"/>.</summary>
    internal IEnumerable<Fleet> Fleets(GameState game) => Queries.Fleets(game);

    /// <summary>Forwards to <see cref="AiQueries.Idle"/>.</summary>
    bool Idle(GameState game, Fleet f, Claims used) => Queries.Idle(game, f, used);

    /// <summary>Forwards to <see cref="AiQueries.OwnTroop"/>.</summary>
    internal static bool OwnTroop(GameObject x, Owner side) => AiQueries.OwnTroop(x, side);

    /// <summary>Forwards to <see cref="AiQueries.Keep"/>.</summary>
    int Keep(StarSystem s) => Queries.Keep(s);

    /// <summary>Forwards to <see cref="AiQueries.Garrison"/>.</summary>
    int Garrison(StarSystem s) => Queries.Garrison(s);

    // ---- troops by need ----

    /// <summary>
    /// The troop need of one decision: the total, the defended systems' target garrisons (those the troops cover), the attack troops
    /// per target.
    /// </summary>
    internal sealed record TroopNeeds(int Total, Dictionary<StarSystem, int> Defend, Dictionary<StarSystem, int> Attack)
    {
        public static readonly TroopNeeds None = new(0, [], []);
    }

    /// <summary>Forwards to <see cref="AiQueries.EnemyTroops"/>.</summary>
    internal int EnemyTroops(Known k, StarSystem s) => Queries.EnemyTroops(k, s);

    /// <summary>Forwards to <see cref="AiQueries.AttackTroopsFor"/>.</summary>
    internal int AttackTroopsFor(Known k, StarSystem target) => Queries.AttackTroopsFor(k, target);

    /// <summary>
    /// The troop need, the sum of: the garrisons (rule 1's need of each own system at risk,
    /// 1 in every other populated own system); the defence garrisons beyond those (<see cref="Defence"/>: every high-value threatened
    /// system's target garrison, covered or not); the attack troops of each current target. <see cref="TroopNeeds.Defend"/> holds the
    /// systems the side's troops cover.
    /// </summary>
    internal TroopNeeds TroopNeed(GameState game, Known k)
    {
        var own = Own(game).Where(s => s.Populated).ToList();
        var (targets, covered) = Defence(game, k);
        var attack = Targets().ToDictionary(t => t, t => AttackTroopsFor(k, t));
        return new(own.Sum(Garrison) + targets.Sum(e => Math.Max(0, e.Value - Garrison(e.Key))) + attack.Values.Sum(), covered, attack);
    }

    /// <summary>Forwards to <see cref="AiQueries.OwnTroops"/>.</summary>
    internal int OwnTroops(GameState game) => Queries.OwnTroops(game);

    /// <summary>Forwards to <see cref="AiQueries.AtRisk"/>.</summary>
    bool AtRisk(StarSystem s) => Queries.AtRisk(s);

    /// <summary>Forwards to <see cref="AiQueries.Spare"/>.</summary>
    List<GameObject> Spare(StarSystem s, Claims used, GameState? assault = null) => Queries.Spare(s, used, assault);

    /// <summary>Forwards to <see cref="AiQueries.Extra"/>.</summary>
    int Extra(StarSystem s, Claims used, int keep) => Queries.Extra(s, used, keep);

    // ---- rule 3: production ----
}
