using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The experience cap from a base estimate, the useful special-force types and the espionage-idle check. Views, own messages and
/// definition data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    public const int TrialDays = 90, UsefulDays = 90;

    /// <summary>The day of the last trial per kind: no trial runs any more, kept for saves (saved).</summary>
    readonly SortedDictionary<MissionKind, int> _lastTrial = [];

    /// <summary>Per kind, the last decision day a candidate of it passed the minimum chance: no longer recorded, kept for saves (saved).</summary>
    readonly SortedDictionary<MissionKind, int> _passDay = [];

    /// <summary>The experience cap (successes + base x <see cref="ExperienceSeen"/>) / (ended + <see cref="ExperienceSeen"/>).</summary>
    internal double PriorCap(MissionKind kind, double baseEstimate)
    {
        var (succeeded, ended) = Experience(kind);
        return (succeeded + baseEstimate * ExperienceSeen) / (ended + ExperienceSeen);
    }

    /// <summary>
    /// A type is useful when it can do espionage, when it can do reconnaissance while an unexplored system is in reach
    /// (<paramref name="unexplored"/>), or when a covert kind it serves had a passing candidate within <see cref="UsefulDays"/>.
    /// </summary>
    internal bool Useful(AgentType t, int day, bool unexplored) =>
        t.Kinds.Contains(MissionKind.Espionage) || t.Kinds.Contains(MissionKind.Reconnaissance) && unexplored
        || t.Kinds.Any(k => k is not (MissionKind.Espionage or MissionKind.Reconnaissance) && _passDay.TryGetValue(k, out int d) && day - d <= UsefulDays);

    /// <summary>
    /// The unexplored systems in reach for reconnaissance: as for the scouting units, unexplored systems the views
    /// show in the power base, the frontier or ring 0-1. Inferred: the doc's "in reach" read as the scouting rule's area.
    /// </summary>
    bool UnexploredInReach(GameState game, SectorMap map) =>
        game.Systems.Any(s => Knowledge.See(game, s, Side) is { Explored: false, Destroyed: false }
            && (map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector) || map.RingOf(s) <= 1));

    /// <summary>Idle espionage-capable special forces counted as idle beyond the reserve: never.</summary>
    internal bool EspionageIdleOn(GameState game) => false;

    void SaveIdle(JsonObject j)
    {
        if (_lastTrial.Count > 0) j["trials"] = new JsonArray([.. _lastTrial.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        if (_passDay.Count > 0) j["passDays"] = new JsonArray([.. _passDay.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
    }

    void LoadIdle(JsonObject j)
    {
        if (j["trials"] is JsonArray t) foreach (var e in t) _lastTrial[(MissionKind)(uint)e![0]!] = (int)e[1]!;
        if (j["passDays"] is JsonArray p) foreach (var e in p) _passDay[(MissionKind)(uint)e![0]!] = (int)e[1]!;
    }
}
