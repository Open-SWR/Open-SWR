using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>The special-force pool: its shortfall, pivots, decoys and the espionage budget.</summary>
internal sealed partial class MissionStep
{
    /// <summary>Rule 1: the buildable own special-force types with their kinds, in ascending ref order.</summary>
    internal List<AgentType> AgentTypes(GameState game)
    {
        HashSet<uint> buildable = Research.Buildable(game, ai.Side, Families.TrainingFacility)
            .Where(r => Family.IsSpecialForce(r.Common.Ref))
            .Select(r => r.Common.Ref)
            .ToHashSet();
        return [.. game.Definitions.SpecialForces.Where(f => buildable.Contains(f.Common.Ref))
            .OrderBy(f => f.Common.Ref)
            .Select(f => new AgentType(f, KindsFor(game, ai.Side, f)))
            .Where(t => t.Kinds.Count > 0)];
    }

    /// <summary>
    /// Rule 2: the per-type shortfall of the pool: target maintenance = <see cref="AgentPool"/> x capacity, shared by
    /// weight; a pivot adds its team to the abduction / assassination types; the decoy shortfall of the last decision
    /// is shared by weight too. Order: espionage types first, then the largest shortfall, then ref. The total stays
    /// within <see cref="AgentShare"/>.
    /// </summary>
    internal List<(AgentType Type, int Missing)> PoolShortfall(GameState game)
    {
        List<AgentType> types = AgentTypes(game);
        if (types.Count == 0)
        {
            return [];
        }

        int capacity = game.Sides[ai.Side].MaintenanceCapacity;
        List<Agent> forces = SpecialForces(game);
        int used = forces.Sum(a => game.MaintenanceCost(a.Type));
        int room = (int)(AgentShare * capacity) - used;
        if (room <= 0)
        {
            return [];
        }

        double target = AgentPool * capacity;
        int weights = types.Sum(t => t.Weight);
        var result = new List<(AgentType Type, int Missing)>();
        foreach (AgentType type in types)
        {
            int cost = Math.Max(1, (int)type.Record.MaintenanceCost);
            double share = target * type.Weight / weights;
            int want = (int)Math.Ceiling(share / cost);
            // Any type can be a decoy: the shortfall by weight.
            want += (int)Math.Ceiling((double)_decoyShort * type.Weight / weights);
            foreach (Pivot? pivot in _pivots.Where(p => type.Kinds.Contains(p.Kind)))
            {
                want += pivot.Team;
            }

            int have = forces.Count(a => a.Type == type.Record.Common.Ref);
            if (want > have)
            {
                result.Add((type, want - have));
            }
        }
        List<(AgentType Type, int Missing)> ordered = result.OrderBy(x => x.Type.Espionage ? 0 : 1)
            .ThenByDescending(x => x.Missing)
            .ThenBy(x => x.Type.Record.Common.Ref)
            .ToList();
        // The cap: the shortfalls in order until the room is used.
        var capped = new List<(AgentType Type, int Missing)>();
        foreach ((AgentType? type, int missing) in ordered)
        {
            int cost = Math.Max(1, (int)type.Record.MaintenanceCost);
            int count = Math.Min(missing, room / cost);
            if (count <= 0)
            {
                break;
            }

            capped.Add((type, count));
            room -= count * cost;
        }
        return capped;
    }

    /// <summary>
    /// Rule 6: espionage on enemy systems running at most one per enemy sector in reach, plus one per attack group and
    /// planned covert target system.
    /// </summary>
    internal int SpyBudget(GameState game, SectorMap map) =>
        IntelReach(game, map).Select(s => s.Sector).Distinct().Count() + ai.Board.Groups.Count + _plannedAt.Count;

    /// <summary>
    /// Rule 6 for one espionage at a system the side does not own: within the budget, and not seen within
    /// <see cref="CoverDays"/> unless a target is planned there.
    /// </summary>
    string? EspionageBlock(GameState game, StarSystem target, List<Mission> running, int sent, int budget)
    {
        int spying = running.Count(m => m.Kind == MissionKind.Espionage
            && (m.TargetLocation ?? m.Objective) is StarSystem system
            && Knowledge.See(game, system, ai.Side).Owner != ai.Side) + sent;
        if (spying >= budget)
        {
            return "budget";
        }

        return ai.ViewAge(game, target) > CoverDays
            || _plannedAt.Contains(target.Ref)
            || ai.Board.Targets().Contains(target)
            ? null
            : "coverdays";
    }

    /// <summary>The decoys missing at the last decision (rule 4); saved.</summary>
    int _decoyShort;

    /// <summary>
    /// Targets of foiled own missions (rule 4, from the side's own CompletionStatus messages; saved).
    /// </summary>
    readonly SortedSet<uint> _foiledTargets = [];

    /// <summary>Test hook / measurement: the decoys missing at the last decision.</summary>
    internal int DecoyShort { get => _decoyShort; set => _decoyShort = value; }

    /// <summary>Test hook: a foiled own mission at the target.</summary>
    internal void MarkFoiledTarget(GameObject target) => _foiledTargets.Add(target.Ref);

    /// <summary>
    /// The systems of the last decision's covert candidates (rule 6: espionage planned there); saved.
    /// </summary>
    readonly SortedSet<uint> _plannedAt = [];

    /// <summary>Read-only view of the planned covert target systems.</summary>
    internal IReadOnlyCollection<uint> PlannedAt => _plannedAt;

    /// <summary>The running pivots (rule 3); saved.</summary>
    readonly List<Pivot> _pivots = [];

    /// <summary>Read-only view of the running pivots.</summary>
    internal IReadOnlyList<Pivot> Pivots => _pivots;

    /// <summary>
    /// Rule 3: an abduction or assassination candidate against a major character with success (decoys planned) at least
    /// the minimum chance and worth in the top band starts a pivot (one per target).
    /// </summary>
    internal void StartPivots(GameState game, IReadOnlyList<Covert> candidates)
    {
        double top = TopWorth(candidates);
        foreach (Covert candidate in candidates.Where(x => x.Kind is MissionKind.Abduction or MissionKind.Assassination
                     && Major(x.Target)
                     && x.Success >= MinChance / 100.0
                     && x.Worth >= top))
        {
            if (_pivots.Any(p => p.Target == candidate.Target.Ref)
                || Knowledge.Location(game, candidate.Target, ai.Side) is not StarSystem at)
            {
                continue;
            }

            _pivots.Add(new(
                candidate.Kind,
                candidate.Target.Ref,
                at.Ref,
                game.Day,
                candidate.Team.Count + (candidate.Decoys?.Count ?? 0)));
            ai.Recorder?.PivotEvents?.Add(new(game.Day, candidate.Kind, candidate.Target.Ref, true, "started"));
        }
    }

    /// <summary>
    /// Rule 3: a pivot ends after <see cref="PivotDays"/>, when its own mission against the target ended, or when the
    /// target left its system (side's view).
    /// </summary>
    internal void EndPivots(GameState game)
    {
        foreach (Pivot? pivot in _pivots.ToList())
        {
            // Pivot targets are characters.
            Character? target = game.Characters.FirstOrDefault(c => c.Ref == pivot.Target);
            Seen seen = target is null ? default : Knowledge.See(game, target, ai.Side);
            string? reason = game.Day - pivot.Start >= PivotDays ? "days"
                : target is null
                    || seen.Destroyed
                    || seen.Captured
                    || (Knowledge.Location(game, target, ai.Side) as StarSystem)?.Ref != pivot.System ? "target left"
                : game.Missions.Any(m => m.Owner == ai.Side
                    && m.Kind == pivot.Kind
                    && m.Objective == target
                    && m.CompletionStatus != MissionCompletion.None) ? "mission ended"
                : null;
            if (reason is null)
            {
                continue;
            }

            _pivots.Remove(pivot);
            ai.Recorder?.PivotEvents?.Add(new(game.Day, pivot.Kind, pivot.Target, false, reason));
        }
    }

    /// <summary>
    /// Rule 7 and rule 4 for a grown team: the team and its decoys as <see cref="StepDecoys"/> picks them. Null: not
    /// enough free special forces (the mission waits; <paramref name="shortBy"/> the decoys missing).
    /// </summary>
    internal (List<Agent> Team, List<Agent> Decoys)? AgentDecoys(
        GameState game,
        MissionKind kind,
        GameObject target,
        CovertKnown known,
        List<Agent> team,
        List<Agent> decoys,
        IEnumerable<Agent> pool,
        Func<List<Agent>, List<Agent>, bool> valid,
        out int shortBy,
        Known? knownObjects = null,
        int value = 0,
        double? successCap = null)
    {
        return StepDecoys(
            game, kind, target, known, team, decoys, pool, valid, out shortBy, knownObjects, value, successCap);
    }

    /// <summary>
    /// The p_success of a team with its decoys (the success cap included): (1 - foil) * (1 - product (1 - p_i)).
    /// </summary>
    internal double TeamSuccess(
        GameState game,
        Known knownObjects,
        MissionKind kind,
        GameObject target,
        IReadOnlyList<Agent> team,
        IReadOnlyList<Agent> decoys,
        CovertKnown known,
        double? cap)
    {
        double none = team.Aggregate(
            1.0,
            (product, a) => product * (1 - Math.Clamp(Attempt(game, knownObjects, kind, a, target), 0, 100) / 100.0));
        return Math.Min((1 - FoilChance(game, team, known, decoys)) * (1 - none), cap ?? 1);
    }

    /// <summary>
    /// Retry measurement: an own mission's TaskStatus 3 or end for an open retry record of its kind and target.
    /// </summary>
    internal void ObserveRetry(Mission mission)
    {
        if (ai.Recorder?.RetryRecords is not { } records || mission.Objective is not { } objective)
        {
            return;
        }

        RetryRecord? retry = records.FirstOrDefault(
            x => x.Outcome is null && x.Kind == mission.Kind && x.Target == objective.Ref);
        if (retry is null)
        {
            return;
        }

        if (mission.TaskStatus == MissionTaskStatus.Succeeded)
        {
            retry.Succeeded = true;
        }

        if (mission.CompletionStatus != MissionCompletion.None)
        {
            retry.Outcome = retry.Succeeded ? "success"
                : mission.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled ? "foiled"
                : "failed";
        }
    }

    /// <summary>Saves the agent pool state ("decoyShort", "foiledTargets", "plannedAt", "pivots").</summary>
    internal void SaveAgents(JsonObject json)
    {
        if (_decoyShort > 0)
        {
            json["decoyShort"] = _decoyShort;
        }

        if (_foiledTargets.Count > 0)
        {
            json["foiledTargets"] = new JsonArray([.. _foiledTargets.Select(r => (JsonNode)r)]);
        }

        if (_plannedAt.Count > 0)
        {
            json["plannedAt"] = new JsonArray([.. _plannedAt.Select(r => (JsonNode)r)]);
        }

        if (_pivots.Count > 0)
        {
            json["pivots"] = new JsonArray(
                [.. _pivots.Select(p => (JsonNode)new JsonArray((uint)p.Kind, p.Target, p.System, p.Start, p.Team))]);
        }
    }

    /// <summary>Loads the agent pool state.</summary>
    internal void LoadAgents(JsonObject json)
    {
        _decoyShort = (int?)json["decoyShort"] ?? 0;
        if (json["foiledTargets"] is JsonArray foiled)
        {
            foreach (JsonNode? node in foiled)
            {
                _foiledTargets.Add((uint)node!);
            }
        }

        if (json["plannedAt"] is JsonArray planned)
        {
            foreach (JsonNode? node in planned)
            {
                _plannedAt.Add((uint)node!);
            }
        }

        if (json["pivots"] is JsonArray pivots)
        {
            foreach (JsonNode? entry in pivots)
            {
                _pivots.Add(new(
                    (MissionKind)(uint)entry![0]!, (uint)entry[1]!, (uint)entry[2]!, (int)entry[3]!, (int)entry[4]!));
            }
        }
    }

    /// <summary>
    /// Pivot reservations of the current decision: keyed by special force, giving the pivot's target ref (rule 4).
    /// </summary>
    readonly Dictionary<Agent, uint> _reserved = [];

    /// <summary>Read-only view of the pivot reservations.</summary>
    internal IReadOnlyDictionary<Agent, uint> Reserved => _reserved;

    /// <summary>
    /// Rule 1 (with the decisions): on an enemy-held system with fewer known detectors than
    /// <see cref="AssumedDetectors"/>, the median known enemy system's detectors stand in; when it has none, one
    /// detector with the detection value of the cheapest troop type the enemy side can field (definition data), no
    /// commander, on TDECOYTB. Inferred: planning only. The foil mark stays.
    /// </summary>
    internal CovertKnown Assume(
        GameState game, Known knownObjects, StarSystem at, CovertKnown known, StarSystem? median)
    {
        if (known.Count >= AssumedDetectors || Knowledge.See(game, at, ai.Side).Owner != ai.Enemy)
        {
            return known;
        }

        if (median is not null && median != at && Pools(game, knownObjects, median, true) is { Count: > 0 } pools)
        {
            return pools with { MinFoil = known.MinFoil };
        }

        TroopRecord? troop = game.Definitions.Troops
            .Where(t => (ai.Enemy == Owner.Alliance ? t.Alliance : t.Empire) != 0)
            .OrderBy(t => t.MaintenanceCost)
            .ThenBy(t => t.Common.Ref)
            .FirstOrDefault();
        return troop is null
            ? known
            : new CovertKnown([], [new Detector(Detection(game, troop.Common.Ref))], known.MinFoil);
    }

    /// <summary>
    /// Rule 4 (with the decisions): each running pivot reserves free special forces up to its team size, the types that
    /// can run its kind first, then the lowest worth for it; reserved ones are kept out of every other mission's
    /// decoys.
    /// </summary>
    internal void ReserveForPivots(GameState game, Known knownObjects, Claims used)
    {
        _reserved.Clear();
        List<Agent> free = FreeSpecialForces(game, used);
        foreach (Pivot pivot in _pivots)
        {
            if (game.Characters.FirstOrDefault(c => c.Ref == pivot.Target) is not { } target
                || Knowledge.Location(game, target, ai.Side) is not StarSystem at)
            {
                continue;
            }

            CovertKnown known = KnownAt(game, knownObjects, at, true, null);
            int value = CharacterValue(target, ScreenViews.Sees(target, ai.Side));
            bool Capable(Agent candidate) =>
                game.Definitions.SpecialForces.FirstOrDefault(f => f.Common.Ref == candidate.Type) is { } definition
                && KindsFor(game, ai.Side, definition).Contains(pivot.Kind);
            foreach (Agent? agent in free.Where(a => !_reserved.ContainsKey(a))
                         .OrderBy(a => Capable(a) ? 0 : 1)
                         .ThenBy(a => Worth(
                             game, pivot.Kind, [a], Attempt(game, knownObjects, pivot.Kind, a, target), value, known))
                         .ThenBy(a => a.Key)
                         .Take(pivot.Team)
                         .ToList())
            {
                _reserved[agent] = pivot.Target;
            }
        }
    }

    /// <summary>
    /// Rules 2-4 for one team: a character-led team takes <see cref="DecoysCharacter"/>
    /// decoys (a major character's abduction, rescue or assassination <see cref="DecoysMajor"/>), within the team cap;
    /// special-force espionage takes 1 while the idle pool exceeds <see cref="IdleReserve"/>. Decoys come from the free
    /// special forces outside other missions' pivot reservations, the lowest worth as agents for the mission first, and
    /// never lower the estimated success. Fewer free than the target: the mission goes with what is free; a retry still
    /// waits below max(1, known detectors).
    /// </summary>
    internal (List<Agent> Team, List<Agent> Decoys)? StepDecoys(
        GameState game,
        MissionKind kind,
        GameObject target,
        CovertKnown known,
        List<Agent> team,
        List<Agent> decoys,
        IEnumerable<Agent> pool,
        Func<List<Agent>, List<Agent>, bool> valid,
        out int shortBy,
        Known? knownObjects,
        int value,
        double? successCap)
    {
        shortBy = 0;
        int room = TeamCap(kind, target) - team.Count;
        bool character = team.Any(a => a is Character);
        int want = character
            ? CharacterTarget(kind, target)
            : kind == MissionKind.Espionage && IdleShare(game) > IdleReserve ? 1 : 0;
        int retry = _foiledTargets.Contains(target.Ref) ? Math.Max(1, known.Count) : 0;
        want = Math.Min(Math.Max(want, retry), room);
        retry = Math.Min(retry, room);
        var picked = new List<Agent>(decoys);
        if (picked.Count < want)
        {
            IEnumerable<Agent> order = pool.Where(a => Family.IsSpecialForce(a.Type)
                && !team.Contains(a)
                && !picked.Contains(a)
                && (!_reserved.TryGetValue(a, out uint pivot) || pivot == target.Ref));
            // The lowest worth as agents for this mission first (espionage: the lowest espionage skill).
            order = knownObjects is not null && kind != MissionKind.Espionage
                ? order.OrderBy(a => Worth(game, kind, [a], Attempt(game, knownObjects, kind, a, target), value, known))
                    .ThenBy(a => a.Key)
                : order.OrderBy(a => Missions.Enhanced(game, a, SkillIndex.Espionage)).ThenBy(a => a.Key);
            foreach (Agent? candidate in order.ToList())
            {
                if (picked.Count >= want)
                {
                    break;
                }

                if (!valid(team, [.. picked, candidate]))
                {
                    continue;
                }
                // A decoy never lowers a character team's estimated success (rounding: equal counts as not lower).
                if (character && knownObjects is not null && kind != MissionKind.Espionage
                    && TeamSuccess(game, knownObjects, kind, target, team, [.. picked, candidate], known, successCap)
                        < TeamSuccess(game, knownObjects, kind, target, team, picked, known, successCap) - 1e-9)
                {
                    // Measurement only.
                    ai.Recorder?.Probe?.SuccessSkipped.Add(candidate);
                    continue;
                }
                picked.Add(candidate);
            }
        }
        if (picked.Count < retry)
        {
            shortBy = retry - picked.Count;
            return null;
        }
        return (team, picked);
    }

    /// <summary>
    /// Counts a character-led mission sent with fewer decoys than its target within the cap (rule 7).
    /// </summary>
    void CountFewer(MissionKind kind, GameObject target, IReadOnlyList<Agent> team, int decoys)
    {
        if (team.Any(a => a is Character)
            && decoys < Math.Min(CharacterTarget(kind, target), TeamCap(kind, target) - team.Count)
            && ai.Recorder is not null)
        {
            ai.Recorder.FewerDecoys++;
        }
    }

    /// <summary>
    /// Idle own special forces (Completed, no mission) as a share of all own special forces; decoys on missions count
    /// as busy.
    /// </summary>
    internal double IdleShare(GameState game)
    {
        List<Agent> all = SpecialForces(game);
        return all.Count == 0 ? 0 : (double)all.Count(a => !a.OnMission && a.Completed) / all.Count;
    }

    /// <summary>
    /// The known enemy systems in reach: the side's views show them enemy-owned and not destroyed, in a power-base or
    /// frontier sector or within <see cref="ReachDays"/> of an own system. Ascending key.
    /// </summary>
    internal List<StarSystem> IntelReach(GameState game, SectorMap map)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        return [.. game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var owner, Destroyed: false }
                && owner == ai.Enemy
                && (map.PowerBase.Contains(s.Sector)
                    || map.Frontier.Contains(s.Sector)
                    || own.Any(ownSystem => Orders.TravelDays(game, ownSystem, s, 100) <= ReachDays)))
            .OrderBy(s => s.Key)];
    }

    /// <summary>
    /// The top covert band (rules 3 and 6): worth at least the upper quartile of the decision's candidates (Inferred:
    /// the doc names the band, not its edge).
    /// </summary>
    static double TopWorth(IReadOnlyList<Covert> candidates)
    {
        List<double> worths = candidates.Select(x => x.Worth).Order().ToList();
        return worths.Count == 0 ? double.MaxValue : worths[Math.Min(worths.Count - 1, 3 * worths.Count / 4)];
    }
}
