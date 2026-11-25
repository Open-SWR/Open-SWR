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

    /// <summary>Forwards to <see cref="AiQueries.FleetTroops"/>.</summary>
    List<GameObject> FleetTroops(Fleet f, Claims used) => Queries.FleetTroops(f, used);

    // ---- rule 1: garrisons ----

    /// <summary>
    /// Rule 1: every own system at risk (support share below <see cref="SafeShare"/> or an
    /// Uprising) needs max(1, garrison requirement) troops, counting those on the way and under construction; spare troops of the
    /// nearest own systems move there. Then the defended systems short of their target garrison, in priority order. Returns the
    /// troops still missing at the systems at risk (rule 3 trains them first).
    /// </summary>
    internal int Garrisons(GameState game, Claims used)
    {
        var own = Own(game);
        int missing = 0;
        foreach (var s in own.Where(AtRisk))
        {
            int have = s.Contents.Count(x => OwnTroop(x, Side));
            int need = Keep(s);
            foreach (var from in own.Where(x => x != s && !AtRisk(x)).OrderBy(x => Orders.Distance(x, s)).ThenBy(x => x.Key))
                foreach (var troop in Spare(from, used))
                {
                    if (have >= need || !Room) break;
                    if (Issue(game, Move(Side, troop, s), used)) have++;
                }
            missing += Math.Max(0, need - have);
        }
        foreach (var s in Need.Defend.Keys.Where(x => !AtRisk(x) && own.Contains(x)))
        {
            int have = s.Contents.Count(x => OwnTroop(x, Side));
            // the spare troops of the other own systems not at risk, nearest first
            var sources = own.Where(x => x != s && !AtRisk(x)).OrderBy(x => Orders.Distance(x, s)).ThenBy(x => x.Key).Select(x => (At: x, Troops: Spare(x, used))).ToList();
            foreach (var (_, troops) in sources)
                foreach (var troop in troops)
                {
                    if (have >= Keep(s) || !Room) break;
                    if (Issue(game, Move(Side, troop, s), used)) have++;
                }
        }
        return missing;
    }

    // ---- rule 2: defence ----

    /// <summary>
    /// Rule 2: an own system with known enemy fleets (seen there, or seen Enroute there: the FleetsEnroute map filter's reading) where the own
    /// fleets' known strength is below the enemy's gets the nearest idle own fleet that brings it level; if none would, the own idle
    /// fleets there leave for the nearest own system without known enemy fleets. Every own fleet at a threatened system is then committed for the day
    /// (rule 4 does not gather it); returns the threatened systems.
    /// </summary>
    internal List<StarSystem> Defence(GameState game, Known k, Claims used)
    {
        var own = Own(game);
        var threatened = own.Where(s => k.Fleets(s, Enemy).Count > 0).ToList();
        return DefenceV6(game, k, used, own, threatened);
    }

    /// <summary>Rule 2 by the known strength sums.</summary>
    List<StarSystem> DefenceV6(GameState game, Known k, Claims used, List<StarSystem> own, List<StarSystem> threatened)
    {
        int Enemies(StarSystem s) => k.Fleets(s, Enemy).Sum(f => k.Strength(f, Enemy));
        int Mine(StarSystem s) => Fleets(game).Where(f => f.Container == s).Sum(f => k.Strength(f, Side));
        foreach (var f in Fleets(game).Where(f => f.Container is StarSystem x && threatened.Contains(x) && Mine(x) >= Enemies(x)).ToList()) used.Claim(f);
        foreach (var s in threatened)
        {
            if (!Room) break;
            int enemy = Enemies(s), mine = Mine(s);
            if (mine >= enemy) continue;
            var help = Fleets(game).Where(f => f.Container is StarSystem x && !threatened.Contains(x) && Idle(game, f, used) && mine + k.Strength(f, Side) >= enemy)
                .OrderBy(f => Orders.Distance((StarSystem)f.Container!, s)).ThenBy(f => f.Key).FirstOrDefault();
            if (help is not null && Issue(game, Move(Side, help, s), used)) continue;
            var safe = own.Where(x => x != s && !threatened.Contains(x)).OrderBy(x => Orders.Distance(x, s)).ThenBy(x => x.Key).FirstOrDefault();
            if (safe is null) continue;
            foreach (var f in Fleets(game).Where(f => f.Container == s && Idle(game, f, used)).OrderBy(f => f.Key).ToList())
                Issue(game, Move(Side, f, safe), used);
        }
        foreach (var f in Fleets(game).Where(f => f.Container is StarSystem x && threatened.Contains(x))) used.Claim(f);
        return threatened;
    }

    // ---- rule 3: production ----
}
