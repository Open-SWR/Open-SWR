using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>One attack group: its target, its staging system (the own system nearest the target), the first day it was held back.</summary>
internal sealed class AttackGroup(StarSystem target)
{
    /// <summary>The target system.</summary>
    public StarSystem Target { get; set; } = target;
    /// <summary>The staging system (null = none).</summary>
    public StarSystem? Staging { get; set; }
    /// <summary>The first day the group was held back (null = not held).</summary>
    public int? HeldSince { get; set; }
    /// <summary>The group's one fleet.</summary>
    public uint? Fleet { get; set; }
}

/// <summary>
/// The attack board of one OpenSWR controller: the attack groups, written by the attack, swarm, hunt and blockade steps and read by
/// doctrine, the plan, the agents, the troops, the carriers and the rim drops; saved as "groups".
/// </summary>
internal sealed class AttackBoard
{
    readonly List<AttackGroup> _groups = [];

    /// <summary>The attack groups (first = the oldest); the steps add and remove groups.</summary>
    internal List<AttackGroup> Groups => _groups;

    /// <summary>Adds an attack group (tests).</summary>
    internal void AddGroup(StarSystem target, StarSystem? staging) => _groups.Add(new(target) { Staging = staging });

    /// <summary>Rule 4: the first group's staging system and target (null = none), and its held-back day.</summary>
    public StarSystem? Staging => _groups.FirstOrDefault()?.Staging;

    /// <summary>The staging systems of the attack groups (for the aimatch measurement).</summary>
    public IEnumerable<StarSystem> StagingSystems => _groups.Select(g => g.Staging).OfType<StarSystem>();

    /// <summary>The first group's target (null = none).</summary>
    public StarSystem? Target => _groups.FirstOrDefault()?.Target;

    /// <summary>The first group's held-back day.</summary>
    public int? HeldSince => _groups.FirstOrDefault()?.HeldSince;

    /// <summary>The attack targets (for the aimatch fleet-shape measurement).</summary>
    public IEnumerable<StarSystem> AttackTargets => _groups.Select(g => g.Target);

    /// <summary>The current attack targets.</summary>
    internal IEnumerable<StarSystem> Targets() => _groups.Select(g => g.Target).Distinct(); // (several groups may share the siege target)

    /// <summary>Writes the groups: "groups" [target, staging (0 none), held since (-1 none)(, fleet)].</summary>
    internal void Save(JsonObject j)
    {
        if (_groups.Count > 0)
        {
            j["groups"] = new JsonArray([.. _groups.Select(g => (JsonNode)(g.Fleet is { } f ? new JsonArray(g.Target.Ref, g.Staging?.Ref ?? 0, g.HeldSince ?? -1, f)
                : new JsonArray(g.Target.Ref, g.Staging?.Ref ?? 0, g.HeldSince ?? -1)))]);
        }
    }

    /// <summary>Restores <see cref="Save"/>; a save from before the multi-group format holds one group as "target" / "staging" / "heldSince".</summary>
    internal void Load(GameState game, JsonObject j)
    {
        StarSystem? System(uint r) => r == 0 ? null : game.Systems.First(s => s.Ref == r);
        if (j["groups"] is JsonArray groups)
        {
            foreach (JsonNode? e in groups)
            {
                _groups.Add(new(System((uint)e![0]!)!)
                {
                    Staging = System((uint)e[1]!),
                    HeldSince = (int)e[2]! is var h && h >= 0 ? h : null,
                    Fleet = e.AsArray().Count > 3 ? (uint)e[3]! : null
                });
            }
        }
        else if (j["target"] is { } t)
        {
            _groups.Add(new(System((uint)t)!) { Staging = j["staging"] is { } st ? System((uint)st) : null, HeldSince = (int?)j["heldSince"] });
        }
    }
}
