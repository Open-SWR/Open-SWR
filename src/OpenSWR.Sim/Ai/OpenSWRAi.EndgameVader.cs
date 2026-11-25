using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The Empire view of the Alliance HQ, and the landing waits for Vader: a landing never waits for him, so the wait days per target
/// system only pass through the save. No draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The day a landing first waited for Vader, per target system. Saved.</summary>
    readonly SortedDictionary<uint, int> _vaderWait = [];

    /// <summary>The Empire view shows the Alliance HQ destroyed (or there is no HQ object).</summary>
    bool HqDown(GameState game) => HqObject(game) is not { } hq || Knowledge.See(game, hq, Side).Destroyed;

    /// <summary>A landing at the target waits for Vader: never.</summary>
    bool AwaitVader(GameState game, StarSystem target) => false;

    void SaveEndgame(JsonObject j)
    {
        if (_vaderWait.Count > 0) j["vaderWait"] = new JsonArray([.. _vaderWait.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
    }

    void LoadEndgame(JsonObject j)
    {
        if (j["vaderWait"] is JsonArray a) foreach (var e in a) _vaderWait[(uint)e![0]!] = (int)e[1]!;
    }
}
