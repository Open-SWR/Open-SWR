using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 4 of the OpenSWR AI:
/// attack groups, each with its own target, staging system and patience clock; recently lost systems are the
/// first-choice targets. Runs the fleet hunt, the blockades and the swarm in that order; each swarm group's turn is
/// <see cref="Run(GameState, Known, Claims, AttackGroup, List{Fleet})"/>.
/// </summary>
internal sealed partial class AttackStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>A system lost to the enemy is a counter-attack target for this many days.</summary>
    public const int CounterDays = 60;

    /// <summary>Days a target may stay too strong for the gathered fleets before it is passed over.</summary>
    public const int TargetPatienceDays = 10;
    /// <summary>Days a passed-over target stays passed over.</summary>
    public const int PassDays = 30;

    /// <summary>
    /// A group launches only with at least this many times the known strength of the target's defence, so that it
    /// wins with ships to spare.
    /// </summary>
    public const double LaunchMargin = 1.5;

    /// <summary>The attack groups (the attack board's list; the steps add and remove groups).</summary>
    List<AttackGroup> _groups => ai.Board.Groups;

    /// <summary>
    /// Systems lost to the enemy, by system ref: the decision day of the loss (kept <see cref="CounterDays"/>) and its
    /// value then.
    /// </summary>
    readonly SortedDictionary<uint, (int Day, int Value)> _lost = [];

    /// <summary>Targets passed over: per system ref, the first day they count again. Saved as "passed".</summary>
    readonly SortedDictionary<uint, int> _passed = [];

    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "attack loading";
        }

        context.Used.Current = "attack loading";
        Attack(context.Game, context.K, context.Used, context.Threatened, context.Map);
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "other";
        }
    }

    /// <summary>
    /// A loss to the enemy (from the owner changes of the decision): the system becomes a counter-attack target.
    /// </summary>
    internal void MarkLost(StarSystem system, int day, int? value = null) =>
        _lost[system.Ref] = (day, value ?? (ai.SystemValues.Values.TryGetValue(system.Ref, out int current)
            ? current
            : ai.SystemValues.PreviousValues.GetValueOrDefault(system.Ref)));

    /// <summary>
    /// Rule 4. Candidates: known enemy systems within <see cref="ReachDays"/> (speed 100) of an own system that is not
    /// threatened, not passed over; ordered: lost within <see cref="CounterDays"/> first (counter-attack; highest value
    /// at the loss first), then power base, frontier, the rest; within that the weakest known defence, then the
    /// nearest. The strikes and the blockades go first, then the swarm groups take these candidates.
    /// </summary>
    internal void Attack(GameState game, Known known, Claims used, List<StarSystem> threatened, SectorMap map)
    {
        var bases = ai.Queries.Own(game).Where(s => !threatened.Contains(s)).ToList();
        // Measurement only.
        ResolveLandings(game);
        foreach (uint systemRef in _passed.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList())
        {
            _passed.Remove(systemRef);
        }

        foreach (uint systemRef in _lost
            .Where(e => game.Day - e.Value.Day >= CounterDays)
            .Select(e => e.Key)
            .ToList())
        {
            _lost.Remove(systemRef);
        }

        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .OrderBy(s => s.Key)
            .ToList();
        int Counter(StarSystem system) => _lost.ContainsKey(system.Ref) ? 0 : 1;
        int Group(StarSystem system) =>
            map.PowerBase.Contains(system.Sector) ? 0 : map.Frontier.Contains(system.Sector) ? 1 : 2;
        int From(StarSystem system) => bases.Count == 0 ? int.MaxValue : bases.Min(b => Orders.Distance(b, system));
        var candidates = enemies
            .Where(s => !_passed.ContainsKey(s.Ref)
                && bases.Any(b => Orders.TravelDays(game, b, s, ReachSpeed) <= ReachDays))
            .OrderBy(Counter)
            .ThenByDescending(s => _lost.TryGetValue(s.Ref, out (int Day, int Value) l) ? l.Value : 0)
            .ThenBy(Group)
            .ThenBy(s => known.Strength(s, ai.Enemy))
            .ThenBy(From)
            .ThenBy(s => s.Key)
            .ToList();

        StarSystem? Stage(StarSystem target) =>
            // The power base is preferred only among the systems within reach of the target.
            bases.OrderBy(s => Orders.TravelDays(game, s, target, ReachSpeed) <= ReachDays ? 0 : 1)
                .ThenBy(s => map.PowerBase.Contains(s.Sector) ? 0 : 1)
                .ThenBy(s => Orders.Distance(s, target))
                .ThenBy(s => s.Key)
                .FirstOrDefault();
        // Strikes against enemy fleets seen near a base.
        ai.Hunt.HuntFleets(game, known, used, bases);
        // Fleets in orbit of the enemy's mining systems suspend their facilities.
        ai.Blockades.BlockadeFleets(game, known, used, bases);
        // One group per idle fleet.
        ai.Swarm.SwarmAttack(game, known, used, enemies, candidates, Stage);
    }

    /// <summary>
    /// The losses for the save, after the groups: groups [target, staging (0 none), held since (-1 none)], losses
    /// [system, day].
    /// </summary>
    public void Save(JsonObject json)
    {
        ai.Board.Save(json);
        if (_lost.Count > 0)
        {
            json["lost"] = new JsonArray(
                [.. _lost.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value.Day, e.Value.Value))]);
        }
    }

    /// <summary>
    /// Restores <see cref="Save"/>; a save from before the multi-group format holds one group as "target" / "staging" /
    /// "heldSince".
    /// </summary>
    public void Load(GameState game, JsonObject json)
    {
        ai.Board.Load(game, json);
        if (json["lost"] is JsonArray lost)
        {
            foreach (JsonNode? e in lost)
            {
                _lost[(uint)e![0]!] = ((int)e[1]!, e.AsArray().Count > 2 ? (int)e[2]! : 0);
            }
        }
    }

    /// <summary>Writes the targets passed over ("passed": [system, first day they count again]).</summary>
    internal void SavePassed(JsonObject json)
    {
        if (_passed.Count > 0)
        {
            json["passed"] = new JsonArray([.. _passed.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Restores <see cref="SavePassed"/>.</summary>
    internal void LoadPassed(JsonObject json)
    {
        if (json["passed"] is JsonArray passed)
        {
            foreach (JsonNode? e in passed)
            {
                _passed[(uint)e![0]!] = (int)e[1]!;
            }
        }
    }
}
