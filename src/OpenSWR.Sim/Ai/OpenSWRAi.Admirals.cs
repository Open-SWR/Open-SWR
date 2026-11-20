using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// OrbitAdmirals: when a landing takes a system, the enemy characters there flee and each own unit in orbit gets a foil check; a
/// foiled flight meets one of those units, and the fleeing character evades against the combat of that unit's commander (an
/// admiral for a capital ship; none, so no combat, without one). At most <see cref="OrbitAdmiralsMax"/> free minor characters
/// that can be admirals and whose combat is their best skill become admirals aboard the attack group and blockade fleets, the
/// nearest first. An admiral whose fleet leaves those jobs gives up the command and is free for missions again. Runs before the
/// attack step, so the general step does not take a character already on its way to be an admiral. Views and own data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>OrbitAdmirals: the most admirals at once.</summary>
    public const int OrbitAdmiralsMax = 2;

    /// <summary>OrbitAdmirals: each admiral (or character on its way to be one) with its fleet. Saved.</summary>
    readonly SortedDictionary<uint, uint> _orbitAdmirals = [];

    /// <summary>A free minor character that can be an admiral and whose combat is not below its diplomacy and espionage and above its leadership (leaders stay generals).</summary>
    bool AdmiralCandidate(GameState game, Character c, HashSet<GameObject> used)
    {
        if (!Free(c, used) || c.Definition.CanBeAdmiral == 0 || Family.Of(c.Type) < Families.MinorCharacter) return false;
        int combat = Missions.Enhanced(game, c, SkillIndex.Combat);
        return combat >= Missions.Enhanced(game, c, SkillIndex.Diplomacy) && combat >= Missions.Enhanced(game, c, SkillIndex.Espionage)
            && combat > Missions.Enhanced(game, c, SkillIndex.Leadership);
    }

    Command MakeAdmiral(Character c) => new(CommandType.MakeAdmiral, Side) { Targets = [(c, GroupMode.Object)] };

    void OrbitAdmirals(GameState game, HashSet<GameObject> used)
    {
        var jobs = Fleets(game).Where(f => _blockades.ContainsKey(f.Ref) || _groups.Any(g => g.Fleet == f.Ref)).ToDictionary(f => f.Ref);
        foreach (var (r, fleetRef) in _orbitAdmirals.ToList())
        {
            if (game.Characters.FirstOrDefault(x => x.Ref == r) is not { Existing: true, Captured: false } c) { _orbitAdmirals.Remove(r); continue; }
            if (c.Enroute || used.Contains(c)) continue;
            if (jobs.TryGetValue(fleetRef, out var f) && c.Container?.Container == f)
            {
                if (c.CommandKind == 0) Issue(game, MakeAdmiral(c), used);
                continue;
            }
            // the fleet left its job, or the character did not reach it: the command ends and the character is free again
            if (c.CommandKind == CommandKind.Admiral) Issue(game, new Command(CommandType.ClearCommand, Side) { Targets = [(c, GroupMode.Object)] }, used);
            _orbitAdmirals.Remove(r);
        }
        foreach (var f in jobs.Values.Where(f => !f.Enroute && f.Container is StarSystem && !_orbitAdmirals.ContainsValue(f.Ref)).OrderBy(f => f.Key))
        {
            if (_orbitAdmirals.Count >= OrbitAdmiralsMax || !Room) return;
            var at = (StarSystem)f.Container!;
            if (Combat.Commander(f, at, CommandKind.Admiral) is not null) continue;
            if (f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault() is not { } ship) continue;
            var pick = game.Characters.Where(c => AdmiralCandidate(game, c, used))
                .OrderBy(c => Orders.Distance((StarSystem)Missions.Location(c)!, at)).ThenByDescending(c => Missions.Enhanced(game, c, SkillIndex.Combat)).ThenBy(c => c.Key).FirstOrDefault();
            if (pick is null || !Issue(game, Move(Side, pick, ship), used)) continue;
            _orbitAdmirals[pick.Ref] = f.Ref;
            if (Missions.Location(pick) == at) Issue(game, MakeAdmiral(pick), used);
        }
    }

    void SaveOrbitAdmirals(JsonObject j)
    {
        if (_orbitAdmirals.Count > 0) j["orbitAdmirals"] = new JsonArray([.. _orbitAdmirals.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
    }

    void LoadOrbitAdmirals(JsonObject j)
    {
        if (j["orbitAdmirals"] is JsonArray a) foreach (var e in a) _orbitAdmirals[(uint)e![0]!] = (uint)e[1]!;
    }
}
