using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Measurement only (aimatch): why idle special forces were not used in one decision's Assign. The decision records
/// its espionage, reconnaissance and covert outcomes in the recorder's probe while it decides; this step then
/// classifies each idle own special force by the first mission kind (in Assign order: espionage, reconnaissance,
/// covert kinds) that had targets. Pure reads; no draws, no state change: play is the same with or without a probe.
/// </summary>
internal sealed class IdleProbeStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => ai.Recorder?.Probe is not null;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        ClassifyIdle(context.Game, context.Used);
    }

    /// <summary>The first reason for each idle own special force after Assign.</summary>
    internal void ClassifyIdle(GameState game, Claims used)
    {
        IdleProbe probe = ai.Recorder!.Probe!;
        probe.Day = game.Day;
        int capacity = game.Sides[ai.Side].MaintenanceCapacity;
        probe.PoolMaintenance = ai.CharacterMissions.SpecialForces(game).Sum(a => game.MaintenanceCost(a.Type));
        probe.PoolTarget = MissionStep.AgentPool * capacity;
        foreach (Agent? agent in ai.CharacterMissions.SpecialForces(game)
                     .Where(a => a.Completed && !a.OnMission && !used.Contains(a)))
        {
            (string? reason, string? detail) = Why(game, agent);
            probe.Idle.Add((agent.Type, (Missions.Location(agent) as StarSystem)?.Ref ?? 0, reason, detail));
        }
        ai.Recorder.Probe = null;
    }

    /// <summary>The first reason an idle special force was not used (letter and detail).</summary>
    (string, string) Why(GameState game, Agent agent)
    {
        IdleProbe probe = ai.Recorder!.Probe!;
        if (agent.Enroute || Missions.Location(agent) is not StarSystem)
        {
            return ("i", "travelling or not at a system");
        }

        if (ai.CharacterMissions.Reserved.ContainsKey(agent))
        {
            return ("h", "reserved for a pivot");
        }

        SpecialForceRecord? record = game.Definitions.SpecialForce(agent.Type);
        List<MissionKind> kinds = record is null ? [] : KindsFor(game, ai.Side, record);
        if (kinds.Count == 0)
        {
            return ("a", "type serves no mission kind");
        }

        bool Valid(MissionKind kind, GameObject target, List<Agent> team, List<Agent> decoys) =>
            TypeOf(game, kind) is { } missionType
            && ai.Queries.MissionValid(game, missionType.Common.Ref, team, decoys, target);

        // Espionage (enemy systems: the scouting step), then reconnaissance (unexplored systems).
        foreach ((MissionKind kind, List<(StarSystem Target, string Outcome)>? list) in new[]
            {
                (MissionKind.Espionage, probe.Espionage),
                (MissionKind.Reconnaissance, probe.Recon),
            })
        {
            if (!kinds.Contains(kind) || list.Count == 0)
            {
                continue;
            }

            if (!list.Any(x => Valid(kind, x.Target, [agent], [])))
            {
                return ("b", $"{Name(kind)}: mask rejected at every target");
            }

            var open =
                list.Where(x => x.Outcome is not ("sent" or "running")).ToList();
            if (open.Count == 0)
            {
                return kind == MissionKind.Espionage && ai.CharacterMissions.IdleShare(game) <= MissionStep.IdleReserve
                    ? ("g", $"espionage: every target covered; decoy gate (idle <= {MissionStep.IdleReserve * 100} %)")
                    : ("e", $"{Name(kind)}: every target covered; decoy target met");
            }

            string outcome = open[0].Outcome;
            return outcome switch
            {
                "budget" => ("d", "espionage budget"),
                "coverdays" => ("d", "CoverDays repeat"),
                "maxscouts" => ("i",
                    $"scouting loop gate: MaxScouts ({MissionStep.MaxScouts}) new or running scouts per decision"),
                "no free character" => ("i", "scouting loop gate: stops when no character is free"),
                "room" => ("i", $"command budget ({OrderDesk.Budget} per decision)"),
                "retry waits" => ("i", "retry waits for decoys"),
                _ => ("i", $"{Name(kind)}: {outcome}"),
            };
        }
        // Covert kinds.
        var covertKinds =
            kinds.Where(k => k is not (MissionKind.Espionage or MissionKind.Reconnaissance)).ToList();
        var considered =
            probe.Considered.Where(x => covertKinds.Contains(x.Kind)).ToList();
        if (considered.Count == 0)
        {
            return probe.CovertSkipped is { } skipped
                ? (skipped.StartsWith("MaxCovert") ? "d" : "i", $"covert step not run: {skipped}")
                : ("a", "no candidate for any kind its mask allows");
        }

        var candidates = probe.Final.Where(x => covertKinds.Contains(x.Kind)).ToList();
        var dropped =
            probe.Dropped.Where(e => covertKinds.Contains(e.Key.Kind)).ToList();
        if (candidates.Count == 0 && dropped.Count == 0)
        {
            IGrouping<string, (MissionKind Kind, GameObject Target, string Outcome)> top =
                considered.GroupBy(x => x.Outcome).OrderByDescending(g => g.Count()).First();
            return ("i", $"covert: targets considered, none a candidate (mostly: {top.Key})");
        }
        var all =
            candidates.Select(x => (x.Kind, x.Target, x.Team, Decoys: x.Decoys ?? [])).ToList();
        bool AsAgent(MissionKind kind, GameObject target) => Valid(kind, target, [agent], []);
        bool AsDecoy(MissionKind kind, GameObject target, List<Agent> team) =>
            team.Count > 0 && Valid(kind, target, team, [agent]);
        var usable =
            all.Where(x => AsAgent(x.Kind, x.Target) || AsDecoy(x.Kind, x.Target, x.Team)).ToList();
        if (usable.Count == 0 && dropped.Count == 0)
        {
            return ("b", "covert: mask rejected as agent and decoy on every candidate");
        }

        if (dropped.Count > 0 && usable.All(x => probe.Dropped.ContainsKey((x.Kind, x.Target.Ref))))
        {
            return ("d", $"covert cap: {dropped.GroupBy(e => e.Value).OrderByDescending(g => g.Count()).First().Key}");
        }

        if (probe.SuccessSkipped.Contains(agent))
        {
            return ("f", "decoy would lower estimated success");
        }

        foreach ((MissionKind Kind, GameObject Target, List<Agent> Team, List<Agent> Decoys) candidate
                 in usable.Where(x => !probe.Dropped.ContainsKey((x.Kind, x.Target.Ref))))
        {
            int room = TeamCap(candidate.Kind, candidate.Target) - candidate.Team.Count - candidate.Decoys.Count;
            int target = candidate.Team.Any(m => m is Character)
                ? CharacterTarget(candidate.Kind, candidate.Target)
                : 0;
            if (room > 0 && candidate.Decoys.Count < target)
            {
                return ("i", "decoy target not met though free (not chosen: lower-worth order or mask)");
            }

            if (room > 0 && target == 0)
            {
                return ("f",
                    $"not added: MinJoinGain (worth gain below {MissionStep.MinJoinGain * 100} % of the value)");
            }
        }
        return ("e", "team cap or decoy target met on every candidate");
    }

    /// <summary>A mission kind's name in the probe details.</summary>
    static string Name(MissionKind kind) => kind switch
    {
        MissionKind.Espionage => "espionage",
        MissionKind.Reconnaissance => "reconnaissance",
        _ => $"kind {(uint)kind}",
    };
}
