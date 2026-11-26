using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    internal JsonObject Save()
    {
        var j = new JsonObject { ["decided"] = Decided };
        Desk.Save(j);
        Chat.SaveLastTaunt(j);
        if (_passed.Count > 0) j["passed"] = new JsonArray([.. _passed.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        Chat.Save(j);
        Memory.SaveSeen(j);
        CharacterMissions.SaveLowSince(j);
        SaveAttack(j);
        Defences.Save(j);
        SaveExperience(j);
        CharacterMissions.SaveAgents(j);
        SaveSwarm(j);
        CharacterMissions.SaveHuntWait(j);
        SaveObjectives(j);
        Bombards.Save(j);
        IdleGenerals.Save(j);
        Hunt.Save(j);
        Blockades.Save(j);
        CharacterMissions.SaveRecruits(j);
        Productions.Save(j);
        SaveGate(j);
        return j;
    }

    internal void Load(GameState game, int issued, JsonObject? j)
    {
        Issued = issued;
        if (j is null) return;
        Decided = (int)j["decided"]!;
        LoadAttack(game, j);
        Defences.Load(game, j);
        LoadExperience(j);
        CharacterMissions.LoadAgents(j);
        LoadSwarm(j);
        CharacterMissions.LoadHuntWait(j);
        LoadObjectives(j);
        Bombards.Load(game, j);
        IdleGenerals.Load(game, j);
        Hunt.Load(game, j);
        Blockades.Load(game, j);
        CharacterMissions.LoadRecruits(j);
        Productions.Load(game, j);
        LoadGate(j);
        Desk.Load(j);
        Chat.Load(j);
        if (j["passed"] is JsonArray passed) foreach (var e in passed) _passed[(uint)e![0]!] = (int)e[1]!;
        Memory.LoadSeen(j);
        CharacterMissions.LoadLowSince(j);
    }
}
