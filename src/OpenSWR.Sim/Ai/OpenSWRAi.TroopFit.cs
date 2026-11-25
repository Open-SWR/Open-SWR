namespace OpenSWR.Sim.Ai;

/// <summary>
/// With the enemy down to its last systems, swarm targets within the fleet's troop room and reloads where spare troops are.
/// Views and own data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    bool FittingTroops => _lastReload;

    /// <summary>The most enemy systems the view shows for the troop-room rules to act.</summary>
    public const int LastReloadSystems = 2;

    // this decision's test (the view shows the enemy owning at most LastReloadSystems systems). Groups at the last
    // enemy systems otherwise wait for ever at a base with no spare troops, short of the troops a landing needs
    bool _lastReload;

    /// <summary>Per attack target ref, the first decision day a landing there was held (saved; nothing adds to it now, a loaded entry is removed).</summary>
    readonly SortedDictionary<uint, int> _orbitWait = [];

    /// <summary>The target's attack troops fit the fleet's troop room.</summary>
    internal bool FitsRoom(GameState game, Known k, Fleet f, StarSystem target) => AttackTroopsFor(k, target) <= FleetRoom(game, f);

    /// <summary>
    /// For a group short of troops with no spare at its base, the nearest own system whose spare troops cover
    /// what it lacks (null: none, keep today's behaviour). Lack = the group's troops - the troops aboard its fleet.
    /// </summary>
    internal StarSystem? ReloadBase(GameState game, Known k, AttackGroup g, Fleet f, HashSet<GameObject> used)
    {
        if (g.Staging is not { } s || SwarmSpare(game, s, used).Count > 0) return null;
        int lack = SwarmTroopsFor(game, k, f, g.Target) - TroopsAboard([f]);
        if (lack <= 0) return null;
        return Own(game).Where(x => x != s && SwarmSpare(game, x, used).Count >= lack).OrderBy(x => Orders.Distance(s, x)).ThenBy(x => x.Key).FirstOrDefault();
    }

    /// <summary>Every landing is allowed (kept for the tests).</summary>
    internal bool LandAllowed(Known k, IEnumerable<Fleet> there, StarSystem target) => true;

    void SaveTroopFit(System.Text.Json.Nodes.JsonObject j)
    {
        if (_orbitWait.Count > 0) j["orbitWait"] = new System.Text.Json.Nodes.JsonArray([.. _orbitWait.Select(e => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonArray(e.Key, e.Value))]);
    }

    void LoadTroopFit(System.Text.Json.Nodes.JsonObject j)
    {
        if (j["orbitWait"] is System.Text.Json.Nodes.JsonArray a) foreach (var e in a) _orbitWait[(uint)e![0]!] = (int)e[1]!;
    }
}
