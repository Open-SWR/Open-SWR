using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that saves and loads its state.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>The controller's state for a saved game.</summary>
    internal JsonObject Save()
    {
        var json = new JsonObject { ["decided"] = Decided };
        Desk.Save(json);
        Chat.SaveLastTaunt(json);
        Attacks.SavePassed(json);
        Chat.Save(json);
        Memory.SaveSeen(json);
        CharacterMissions.SaveLowSince(json);
        Attacks.Save(json);
        Defences.Save(json);
        Memory.SaveExperience(json);
        CharacterMissions.SaveAgents(json);
        Swarm.Save(json);
        CharacterMissions.SaveHuntWait(json);
        Swarm.SaveSiege(json);
        Bombards.Save(json);
        IdleGenerals.Save(json);
        Hunt.Save(json);
        Blockades.Save(json);
        CharacterMissions.SaveRecruits(json);
        Productions.Save(json);
        Memory.SaveGate(json);
        SystemValues.Save(json);
        return json;
    }

    /// <summary>Restores the controller's state from a saved game; without saved state only the issued count.</summary>
    internal void Load(GameState game, int issued, JsonObject? json)
    {
        Issued = issued;
        if (json is null)
        {
            return;
        }

        Decided = (int)json["decided"]!;
        Attacks.Load(game, json);
        Defences.Load(game, json);
        Memory.LoadExperience(json);
        CharacterMissions.LoadAgents(json, game.Day);
        Swarm.Load(game, json);
        CharacterMissions.LoadHuntWait(json);
        Swarm.LoadSiege(json);
        Bombards.Load(game, json);
        IdleGenerals.Load(game, json);
        Hunt.Load(game, json);
        Blockades.Load(game, json);
        CharacterMissions.LoadRecruits(json);
        Productions.Load(game, json);
        Memory.LoadGate(json);
        Desk.Load(json);
        Chat.Load(json);
        Attacks.LoadPassed(json);
        Memory.LoadSeen(json);
        CharacterMissions.LoadLowSince(json);
        SystemValues.Load(json);
    }
}
