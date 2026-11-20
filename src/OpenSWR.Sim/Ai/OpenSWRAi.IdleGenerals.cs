using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// IdleGenerals (Empire side): a defending troop's duel subtracts the system general's leadership, and a general in the system also
/// raises the foil chance against enemy missions there. After the missions are assigned, each own minor character left idle directly
/// in an own system without a general becomes its general. Such a general stays free for missions: a mission team may hold a general.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>IdleGenerals: the characters made system generals by this step (saved as "idleGenerals").</summary>
    readonly SortedSet<uint> _idleGenerals = [];

    /// <summary>A system general made by IdleGenerals, still free for missions.</summary>
    bool IdleGeneral(Character c) => (On(V7.IdleGenerals) || On(V7.JailGenerals) || On(V7.RodGenerals)) && c.CommandKind == CommandKind.General && _idleGenerals.Contains(c.Ref);

    /// <summary>After the missions: each own system without a general gets the idle minor character there with the best leadership.</summary>
    void PostIdleGenerals(GameState game, HashSet<GameObject> used)
    {
        _idleGenerals.RemoveWhere(r => game.Characters.FirstOrDefault(c => c.Ref == r) is not { Existing: true, CommandKind: CommandKind.General });
        var idle = game.Characters.Where(c => c.CommandKind == 0 && Free(c, used) && c.Definition.CanBeGeneral != 0 && Family.Of(c.Type) >= Families.MinorCharacter
            && c.Container is StarSystem at && at.Owner == Side && Combat.Commander(null, at, CommandKind.General) is null
            // JailGenerals: only in systems that hold enemy prisoners (rescue teams meet the general's foil there)
            && (On(V7.IdleGenerals) || at.Contents.OfType<Character>().Any(p => p.Captured && p.Owner == Side)));
        foreach (var group in idle.GroupBy(c => (StarSystem)c.Container!).OrderBy(g => g.Key.Key))
        {
            if (!Room) return;
            var best = group.OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key).First();
            if (Issue(game, new Command(CommandType.MakeGeneral, Side) { Targets = [(best, GroupMode.Object)] }, used)) _idleGenerals.Add(best.Ref);
        }
    }

    /// <summary>
    /// RodGenerals: the enemy's character missions in a sector go first to a system its views show with both an own character and a
    /// general. Each sector with at least two own systems and no general gets one: the idle minor character with the best leadership
    /// in the own system holding the most own units and no own major character. The other own systems of the sector stay without one.
    /// </summary>
    void PostRodGenerals(GameState game, HashSet<GameObject> used)
    {
        _idleGenerals.RemoveWhere(r => game.Characters.FirstOrDefault(c => c.Ref == r) is not { Existing: true, CommandKind: CommandKind.General });
        foreach (var sector in game.Systems.Where(s => s.Owner == Side).GroupBy(s => s.Sector).OrderBy(g => g.Min(s => s.Key)))
        {
            if (!Room) return;
            var own = sector.ToList();
            if (own.Count < 2 || own.Any(s => Combat.Commander(null, s, CommandKind.General) is not null)) continue;
            var pick = own.Where(s => !s.Contents.OfType<Character>().Any(c => c.Owner == Side && Family.Of(c.Type) < Families.MinorCharacter))
                .Select(s => (System: s, Units: s.Contents.Count(x => x.Owner == Side) + s.Contents.OfType<Fleet>().Where(f => f.Owner == Side).Sum(f => f.Contents.Count),
                    General: s.Contents.OfType<Character>().Where(c => c.CommandKind == 0 && Free(c, used) && c.Definition.CanBeGeneral != 0 && Family.Of(c.Type) >= Families.MinorCharacter)
                        .OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key).FirstOrDefault()))
                .Where(x => x.General is not null).OrderByDescending(x => x.Units).ThenBy(x => x.System.Key).FirstOrDefault();
            if (pick.General is { } general && Issue(game, new Command(CommandType.MakeGeneral, Side) { Targets = [(general, GroupMode.Object)] }, used)) _idleGenerals.Add(general.Ref);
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
