namespace OpenSWR.Sim.Ai;

/// <summary>
/// Measurement only (aimatch): why idle special forces were not used in one decision's Assign. The controller records
/// the
/// decision's espionage, reconnaissance and covert outcomes while it decides, then classifies each idle own special
/// force by
/// the first mission kind (in Assign order: espionage, reconnaissance, covert kinds) that had targets. Pure reads; no
/// draws, no
/// state change: play is the same with or without a probe.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>One decision's probe; set by aimatch before the decision, filled by it.</summary>
    public sealed class IdleProbe
    {
        /// <summary>The decision day.</summary>
        public int Day { get; internal set; }
        /// <summary>
        /// Per idle special force: type, system ref (0: none), the reason letter (a-i) and its detail.
        /// </summary>
        public List<(uint Type, uint System, string Reason, string Detail)> Idle { get; } = [];
        /// <summary>
        /// Covert candidates per kind before the pivots, the decoy waits and the abduction / assassination band rule.
        /// </summary>
        public Dictionary<MissionKind, int> CandidatesBefore { get; } = [];
        /// <summary>Covert candidates per kind after the pivots, the decoy waits and the band rule.</summary>
        public Dictionary<MissionKind, int> CandidatesAfter { get; } = [];
        /// <summary>Missions sent per kind.</summary>
        public Dictionary<MissionKind, int> Sent { get; } = [];
        /// <summary>The maintenance of the side's special-force pool.</summary>
        public int PoolMaintenance { get; internal set; }
        /// <summary>The pool target in maintenance points.</summary>
        public double PoolTarget { get; internal set; }
        /// <summary>The espionage targets and their outcome in this decision.</summary>
        internal List<(StarSystem Target, string Outcome)> Espionage { get; } = [];
        /// <summary>The reconnaissance targets and their outcome in this decision.</summary>
        internal List<(StarSystem Target, string Outcome)> Recon { get; } = [];
        /// <summary>The covert targets considered and their outcome.</summary>
        public List<(MissionKind Kind, GameObject Target, string Outcome)> Considered { get; } = [];
        /// <summary>The covert candidates left after the band rule.</summary>
        internal List<Covert> Final { get; } = [];
        /// <summary>The covert candidates a cap dropped, with the cap's name.</summary>
        internal Dictionary<(MissionKind Kind, uint Target), string> Dropped { get; } = [];
        /// <summary>The special forces left out as decoys because they would lower the estimated success.</summary>
        internal HashSet<Agent> SuccessSkipped { get; } = [];
        /// <summary>Why the covert step did not run at this decision (null: it ran).</summary>
        internal string? CovertSkipped { get; set; }
    }

    /// <summary>
    /// Measurement: counts a special-force training order placed while more than half of the pool was idle.
    /// </summary>
    internal void NoteTrained(GameState game)
    {
        if (CharacterMissions.IdleShare(game) > 0.5 && Recorder is not null)
        {
            Recorder.TrainedWhileIdle++;
        }
    }

    /// <summary>The first reason for each idle own special force after Assign.</summary>
    internal void ClassifyIdle(GameState game, Claims used)
    {
        IdleProbe probe = Recorder!.Probe!;
        probe.Day = game.Day;
        int capacity = game.Sides[Side].MaintenanceCapacity;
        probe.PoolMaintenance = CharacterMissions.SpecialForces(game).Sum(a => game.MaintenanceCost(a.Type));
        probe.PoolTarget = AgentPool * capacity;
        foreach (Agent? agent in CharacterMissions.SpecialForces(game)
                     .Where(a => a.Completed && !a.OnMission && !used.Contains(a)))
        {
            (string? reason, string? detail) = Why(game, agent);
            probe.Idle.Add((agent.Type, (Missions.Location(agent) as StarSystem)?.Ref ?? 0, reason, detail));
        }
        Recorder.Probe = null;
    }

    (string, string) Why(GameState game, Agent agent)
    {
        IdleProbe probe = Recorder!.Probe!;
        if (agent.Enroute || Missions.Location(agent) is not StarSystem)
        {
            return ("i", "travelling or not at a system");
        }

        if (CharacterMissions.Reserved.ContainsKey(agent))
        {
            return ("h", "reserved for a pivot");
        }

        SpecialForceRecord? record = game.Definitions.SpecialForces.FirstOrDefault(f => f.Common.Ref == agent.Type);
        List<MissionKind> kinds = record is null ? [] : KindsFor(game, Side, record);
        if (kinds.Count == 0)
        {
            return ("a", "type serves no mission kind");
        }

        bool Valid(MissionKind kind, GameObject target, List<Agent> team, List<Agent> decoys) =>
            TypeOf(game, kind) is { } missionType
            && MissionEligibility.Validate(
                game, CommandType.CreateMission, Side, missionType.Common.Ref, team, decoys, target) is null;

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

            List<(StarSystem Target, string Outcome)> open =
                list.Where(x => x.Outcome is not ("sent" or "running")).ToList();
            if (open.Count == 0)
            {
                return kind == MissionKind.Espionage && CharacterMissions.IdleShare(game) <= IdleReserve
                    ? ("g", "espionage: every target covered; decoy gate (idle <= 25 %)")
                    : ("e", $"{Name(kind)}: every target covered; decoy target met");
            }

            string outcome = open[0].Outcome;
            return outcome switch
            {
                "budget" => ("d", "espionage budget (espionage rule 6)"),
                "coverdays" => ("d", "CoverDays repeat"),
                "maxscouts" => ("i", "scouting loop gate: MaxScouts (2) new or running scouts per decision"),
                "no free character" => ("i", "scouting loop gate: stops when no character is free"),
                "room" => ("i", "command budget (10 per decision)"),
                "retry waits" => ("i", "retry waits for decoys (espionage rule 4)"),
                _ => ("i", $"{Name(kind)}: {outcome}"),
            };
        }
        // Covert kinds.
        List<MissionKind> covertKinds =
            kinds.Where(k => k is not (MissionKind.Espionage or MissionKind.Reconnaissance)).ToList();
        List<(MissionKind Kind, GameObject Target, string Outcome)> considered =
            probe.Considered.Where(x => covertKinds.Contains(x.Kind)).ToList();
        if (considered.Count == 0)
        {
            return probe.CovertSkipped is { } skipped
                ? (skipped.StartsWith("MaxCovert") ? "d" : "i", $"covert step not run: {skipped}")
                : ("a", "no candidate for any kind its mask allows");
        }

        List<Covert> candidates = probe.Final.Where(x => covertKinds.Contains(x.Kind)).ToList();
        List<KeyValuePair<(MissionKind Kind, uint Target), string>> dropped =
            probe.Dropped.Where(e => covertKinds.Contains(e.Key.Kind)).ToList();
        if (candidates.Count == 0 && dropped.Count == 0)
        {
            IGrouping<string, (MissionKind Kind, GameObject Target, string Outcome)> top =
                considered.GroupBy(x => x.Outcome).OrderByDescending(g => g.Count()).First();
            return ("i", $"covert: targets considered, none a candidate (mostly: {top.Key})");
        }
        List<(MissionKind Kind, GameObject Target, List<Agent> Team, List<Agent> Decoys)> all =
            candidates.Select(x => (x.Kind, x.Target, x.Team, Decoys: x.Decoys ?? [])).ToList();
        bool AsAgent(MissionKind kind, GameObject target) => Valid(kind, target, [agent], []);
        bool AsDecoy(MissionKind kind, GameObject target, List<Agent> team) =>
            team.Count > 0 && Valid(kind, target, team, [agent]);
        List<(MissionKind Kind, GameObject Target, List<Agent> Team, List<Agent> Decoys)> usable =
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
                return ("f", "not added: MinJoinGain (worth gain below 1 % of the value)");
            }
        }
        return ("e", "team cap or decoy target met on every candidate");
    }

    static string Name(MissionKind kind) => kind switch
    {
        MissionKind.Espionage => "espionage",
        MissionKind.Reconnaissance => "reconnaissance",
        _ => $"kind {(uint)kind}",
    };
}
