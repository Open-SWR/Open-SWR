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
        Attacks.SavePassed(j);
        Chat.Save(j);
        Memory.SaveSeen(j);
        CharacterMissions.SaveLowSince(j);
        Attacks.Save(j);
        Defences.Save(j);
        Memory.SaveExperience(j);
        CharacterMissions.SaveAgents(j);
        Swarm.Save(j);
        CharacterMissions.SaveHuntWait(j);
        Swarm.SaveSiege(j);
        Bombards.Save(j);
        IdleGenerals.Save(j);
        Hunt.Save(j);
        Blockades.Save(j);
        CharacterMissions.SaveRecruits(j);
        Productions.Save(j);
        Memory.SaveGate(j);
        return j;
    }

    internal void Load(GameState game, int issued, JsonObject? j)
    {
        Issued = issued;
        if (j is null)
        {
            return;
        }

        Decided = (int)j["decided"]!;
        Attacks.Load(game, j);
        Defences.Load(game, j);
        Memory.LoadExperience(j);
        CharacterMissions.LoadAgents(j);
        Swarm.Load(game, j);
        CharacterMissions.LoadHuntWait(j);
        Swarm.LoadSiege(j);
        Bombards.Load(game, j);
        IdleGenerals.Load(game, j);
        Hunt.Load(game, j);
        Blockades.Load(game, j);
        CharacterMissions.LoadRecruits(j);
        Productions.Load(game, j);
        Memory.LoadGate(j);
        Desk.Load(j);
        Chat.Load(j);
        Attacks.LoadPassed(j);
        Memory.LoadSeen(j);
        CharacterMissions.LoadLowSince(j);
    }
}
