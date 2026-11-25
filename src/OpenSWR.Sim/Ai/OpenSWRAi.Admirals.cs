using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    /// <summary>
    /// Characters made admirals aboard attack group and blockade fleets, each with its fleet. No step adds any; the list only passes
    /// through the save.
    /// </summary>
    readonly SortedDictionary<uint, uint> _orbitAdmirals = [];

    void SaveOrbitAdmirals(JsonObject j)
    {
        if (_orbitAdmirals.Count > 0) j["orbitAdmirals"] = new JsonArray([.. _orbitAdmirals.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
    }

    void LoadOrbitAdmirals(JsonObject j)
    {
        if (j["orbitAdmirals"] is JsonArray a) foreach (var e in a) _orbitAdmirals[(uint)e![0]!] = (uint)e[1]!;
    }
}
