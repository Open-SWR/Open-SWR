using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// One attack group: its target, its staging system (the own system nearest the target), the first day it was held
/// back.
/// </summary>
internal sealed class AttackGroup(StarSystem target)
{
    StarSystem _target = target;

    /// <summary>The target system.</summary>
    public StarSystem Target
    {
        get => _target;
        set
        {
            if (_target != value)
            {
                Partner = null;
            }
            _target = value;
        }
    }
    /// <summary>The staging system (null = none).</summary>
    public StarSystem? Staging { get; set; }
    /// <summary>The first day the group was held back (null = not held).</summary>
    public int? HeldSince { get; set; }
    /// <summary>The group's lead fleet.</summary>
    public uint? Fleet { get; set; }
    /// <summary>The second fleet reserved until a joint launch.</summary>
    public uint? Partner { get; set; }

    internal bool Contains(Fleet fleet) => Fleet == fleet.Ref || Partner == fleet.Ref;
}

/// <summary>
/// The attack board of one OpenSWR controller: the attack groups, written by the attack, swarm, hunt and blockade steps
/// and read by doctrine, the plan, the agents, the troops, the carriers and the rim drops; saved as "groups".
/// </summary>
internal sealed class AttackBoard
{
    readonly List<AttackGroup> _groups = [];

    /// <summary>The attack groups (first = the oldest); the steps add and remove groups.</summary>
    internal List<AttackGroup> Groups => _groups;

    /// <summary>The fleet leaves its attack group.</summary>
    internal void Release(Fleet fleet) => _groups.RemoveAll(g => g.Contains(fleet));

    internal bool Assigned(Fleet fleet) => _groups.Any(g => g.Contains(fleet));

    /// <summary>Adds an attack group (tests).</summary>
    internal void AddGroup(StarSystem target, StarSystem? staging) => _groups.Add(new(target) { Staging = staging });

    /// <summary>The first group's staging system (null = none).</summary>
    public StarSystem? Staging => _groups.FirstOrDefault()?.Staging;

    /// <summary>The staging systems of the attack groups (for the aimatch measurement).</summary>
    public IEnumerable<StarSystem> StagingSystems => _groups.Select(g => g.Staging).OfType<StarSystem>();

    /// <summary>The first group's target (null = none).</summary>
    public StarSystem? Target => _groups.FirstOrDefault()?.Target;

    /// <summary>
    /// The current attack targets, each once (several groups may share the siege target); also the aimatch fleet-shape
    /// measurement.
    /// </summary>
    internal IEnumerable<StarSystem> Targets() => _groups.Select(g => g.Target).Distinct();

    /// <summary>Writes the groups: "groups" [target, staging (0 none), held since (-1 none)(, fleet)].</summary>
    internal void Save(JsonObject json)
    {
        if (_groups.Count > 0)
        {
            var groups = new JsonArray();
            foreach (AttackGroup group in _groups)
            {
                var entry = new JsonArray(group.Target.Ref, group.Staging?.Ref ?? 0, group.HeldSince ?? -1);
                if (group.Fleet is { } fleet)
                {
                    entry.Add(fleet);
                    if (group.Partner is { } partner)
                    {
                        entry.Add(partner);
                    }
                }
                groups.Add(entry);
            }
            json["groups"] = groups;
        }
    }

    /// <summary>
    /// Restores <see cref="Save"/>; a save from before the multi-group format holds one group as "target" / "staging" /
    /// "heldSince".
    /// </summary>
    internal void Load(GameState game, JsonObject json)
    {
        StarSystem? System(uint systemRef) => systemRef == 0 ? null : game.Systems.First(s => s.Ref == systemRef);
        if (json["groups"] is JsonArray groups)
        {
            foreach (JsonNode? entry in groups)
            {
                _groups.Add(new(System((uint)entry![0]!)!)
                {
                    Staging = System((uint)entry[1]!),
                    HeldSince = (int)entry[2]! is var held && held >= 0 ? held : null,
                    Fleet = entry.AsArray().Count > 3 ? (uint)entry[3]! : null,
                    Partner = entry.AsArray().Count > 4 ? (uint)entry[4]! : null
                });
            }
        }
        else if (json["target"] is { } target)
        {
            _groups.Add(new(System((uint)target)!)
            {
                Staging = json["staging"] is { } staging ? System((uint)staging) : null,
                HeldSince = (int?)json["heldSince"],
            });
        }
    }
}
