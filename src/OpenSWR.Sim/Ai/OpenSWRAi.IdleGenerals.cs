using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Idle generals (Empire side): a defending troop's duel subtracts the system general's leadership, and a general in the system also
/// raises the foil chance against enemy missions there. After the missions are assigned, each own minor character left idle directly
/// in an own system without a general becomes its general. Such a general stays free for missions: a mission team may hold a general.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The characters made system generals by this step (saved as "idleGenerals").</summary>
    readonly SortedSet<uint> _idleGenerals = [];

    /// <summary>A system general made by this step (Empire side), still free for missions.</summary>
    internal bool IdleGeneral(Character c) => IsEmpire && c.CommandKind == CommandKind.General && _idleGenerals.Contains(c.Ref);

    /// <summary>After the missions: each own system without a general gets the idle minor character there with the best leadership.</summary>
    internal void PostIdleGenerals(GameState game, Claims used)
    {
        _idleGenerals.RemoveWhere(r => game.Characters.FirstOrDefault(c => c.Ref == r) is not { Existing: true, CommandKind: CommandKind.General });
        var idle = game.Characters.Where(c => c.CommandKind == 0 && Free(c, used) && c.Definition.CanBeGeneral != 0 && Family.Of(c.Type) >= Families.MinorCharacter
            && c.Container is StarSystem at && at.Owner == Side && Combat.Commander(null, at, CommandKind.General) is null
            // only in systems that hold enemy prisoners (rescue teams meet the general's foil there)
            && at.Contents.OfType<Character>().Any(p => p.Captured && p.Owner == Side));
        foreach (var group in idle.GroupBy(c => (StarSystem)c.Container!).OrderBy(g => g.Key.Key))
        {
            if (!Room) return;
            var best = group.OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key).First();
            if (Issue(game, new Command(CommandType.MakeGeneral, Side) { Targets = [(best, GroupMode.Object)] }, used)) _idleGenerals.Add(best.Ref);
        }
    }

    void SaveIdleGenerals(JsonObject j)
    {
        if (_idleGenerals.Count > 0) j["idleGenerals"] = new JsonArray([.. _idleGenerals.Select(r => (JsonNode)r)]);
    }

    void LoadIdleGenerals(JsonObject j)
    {
        if (j["idleGenerals"] is JsonArray a) foreach (var e in a) _idleGenerals.Add((uint)e!);
    }
}
