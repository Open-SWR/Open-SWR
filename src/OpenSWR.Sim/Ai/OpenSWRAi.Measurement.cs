namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the measurement records (aimatch only; no effect on play).</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// One own troop move order (measurement): day, troop, the system it left, the step that ordered it.
    /// </summary>
    public sealed record TroopMove(int Day, uint Troop, uint From, string Step);

    /// <summary>
    /// One production order turned down by the estimate (measurement, recorded only while
    /// <see cref="IAiRecorder.IdleReasons"/> is on): the
    /// validation result, whether the build-day estimate failed (no non-suspended member) while validation passed, the
    /// estimate's
    /// maintenance over the AI's free, the product and count, the AI's free against the side's real free maintenance,
    /// the manager's
    /// system against its TargetKey, the TargetKey's owner, and whether the queue was non-empty.
    /// </summary>
    public sealed record RefusedEstimate(
        int Day, ManufacturingManager Manager, uint Product, int Count, OrderResult Validation, bool EstimateNull,
        bool MaintenanceOver, int AiFree, int RealFree, bool SameSystem, Owner TargetOwner, bool QueueNonEmpty);

    /// <summary>
    /// One swarm group decision: its fleet's capital ships and troop room, when it lacked troops the split (a / b / c),
    /// and whether it holds the siege target.
    /// </summary>
    public sealed record SwarmTroopDecision(
        int Day, uint Fleet, uint Target, int Ships, int Room, int Need, char? Short, bool Siege);

    /// <summary>
    /// One own troop landing: troops landed against the target's need, and the outcome (null while open).
    /// </summary>
    public sealed class AssaultLanding(int day, uint target, int landed, int need)
    {
        /// <summary>The landing day.</summary>
        public int Day { get; } = day;

        /// <summary>The target system's ref.</summary>
        public uint Target { get; } = target;

        /// <summary>The troops landed.</summary>
        public int Landed { get; } = landed;

        /// <summary>The troops the target needed.</summary>
        public int Need { get; } = need;

        /// <summary>The assault won; null while it is open.</summary>
        public bool? Won { get; set; }
    }

    /// <summary>One decision's first reason a group or an idle fleet launched no assault (measurement).</summary>
    public sealed record NoLaunch(int Day, bool Group, string Reason);

    /// <summary>
    /// One openswr decision against a system and the side's view age there (measurement; aimatch only).
    /// </summary>
    public sealed record IntelDecision(int Day, string Decision, int Age);

    /// <summary>One own system lost to troop assault, as the side saw it coming (measurement).</summary>
    public sealed record AssaultSeen(
        int Day,
        uint System,
        bool Seen,
        int WarningDays,
        int AttackerStrength,
        int AttackerTroops,
        int FleetStrength,
        int FleetDays);

    /// <summary>
    /// Measurement (aimatch only): one mission order as the AI decided it: kind, target, team, the estimated
    /// chance (percent; -1 = no estimate for the kind) and worth (-1 = none), and the known enemy defences at the
    /// target's
    /// system (troops, special forces, characters, fleets) from the side's views.
    /// </summary>
    public sealed record MissionEstimate(
        int Day, MissionKind Kind, GameObject Target, IReadOnlyList<Agent> Team, double Chance, double Worth,
        int Troops, int SpecialForces, int Characters, int Fleets);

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
}
