using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that saves and loads its state.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The saved parts in the order their keys appear in the save; each part loads only its own keys, so loading in the
    /// same order is safe.
    /// </summary>
    IAiPersisted[] SavedParts() =>
    [
        new SavedPart(Desk.Save, (_, json) => Desk.Load(json)),
        new SavedPart(Chat.SaveLastTaunt, (_, json) => Chat.LoadLastTaunt(json)),
        new SavedPart(Attacks.SavePassed, (_, json) => Attacks.LoadPassed(json)),
        new SavedPart(Chat.Save, (_, json) => Chat.Load(json)),
        new SavedPart(Memory.SaveSeen, (_, json) => Memory.LoadSeen(json)),
        new SavedPart(CharacterMissions.SaveLowSince, (_, json) => CharacterMissions.LoadLowSince(json)),
        Attacks,
        Defences,
        new SavedPart(Memory.SaveExperience, (_, json) => Memory.LoadExperience(json)),
        new SavedPart(CharacterMissions.SaveAgents, (game, json) => CharacterMissions.LoadAgents(json, game.Day)),
        Swarm,
        new SavedPart(CharacterMissions.SaveHuntWait, (_, json) => CharacterMissions.LoadHuntWait(json)),
        new SavedPart(Swarm.SaveSiege, (_, json) => Swarm.LoadSiege(json)),
        Bombards,
        IdleGenerals,
        Hunt,
        Blockades,
        new SavedPart(CharacterMissions.SaveRecruits, (_, json) => CharacterMissions.LoadRecruits(json)),
        Productions,
        new SavedPart(Memory.SaveGate, (_, json) => Memory.LoadGate(json)),
        new SavedPart(SystemValues.Save, (_, json) => SystemValues.Load(json)),
    ];

    /// <summary>The controller's state for a saved game.</summary>
    internal JsonObject Save()
    {
        var json = new JsonObject { ["decided"] = Decided };
        foreach (IAiPersisted part in SavedParts())
        {
            part.Save(json);
        }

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
        foreach (IAiPersisted part in SavedParts())
        {
            part.Load(game, json);
        }
    }

    /// <summary>A saved part whose save and load are methods of a service or step that saves several parts.</summary>
    sealed class SavedPart(Action<JsonObject> save, Action<GameState, JsonObject> load) : IAiPersisted
    {
        /// <inheritdoc/>
        public void Save(JsonObject json) => save(json);

        /// <inheritdoc/>
        public void Load(GameState game, JsonObject json) => load(game, json);
    }
}
