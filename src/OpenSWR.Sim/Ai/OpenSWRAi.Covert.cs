using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Covert missions of the OpenSWR AI: rescue, abduction,
/// assassination, sabotage, incite uprising and Jedi training, each run only when its worth is above 0. Inferred,
/// openswr's own
/// estimate: arithmetic on the chances of the success rule and the foil check over the detectors the
/// side's views show; no draw.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>At most this many covert missions run at a time (at most one of them Jedi training).</summary>
    public const int MaxCovert = 3;

    /// <summary>The covert mission kinds: a foil of one of them makes its kind and objective wait.</summary>
    internal static readonly MissionKind[] CovertKinds =
    [
        MissionKind.InciteUprising, MissionKind.JediTraining, MissionKind.Rescue, MissionKind.Abduction,
        MissionKind.Assassination, MissionKind.Sabotage,
    ];

    /// <summary>Days a covert kind waits before it goes for the same objective again after a foil.</summary>
    public const int CovertRetryDays = 30;

    /// <summary>
    /// One detecting unit the side's views show: its detection value (foil a4) and the defender for its kind
    /// (the commander of the matching rank aboard its fleet or in the system), whose espionage (foil a2) and combat
    /// (evasion v) count only when the views show that commander (a live view); else 0.
    /// </summary>
    public readonly record struct Detector(
        int Value, int DefenderEspionage = 0, int DefenderCombat = 0, bool Fleet = false);

    /// <summary>
    /// What the side knows of the defence at a target system: the unit pools of the encounter resolver's phase 7 (at
    /// the target
    /// after travel) and phase 9 (execution), from the side's views. A system not seen within
    /// <see cref="ScoutAgainDays"/> takes the pools of the median known enemy system (<see cref="MedianSystem"/>).
    /// </summary>
    public sealed record CovertKnown(IReadOnlyList<Detector> Phase7, IReadOnlyList<Detector> Phase9, double MinFoil = 0)
    {
        /// <summary>No known defence: both pools empty.</summary>
        public static readonly CovertKnown None = new([], []);

        /// <summary>The known units in both pools.</summary>
        public int Count => Phase7.Count + Phase9.Count;
    }

    /// <summary>
    /// Character value: a major character 100; else 10 + best skill / 4, + 15 with a command rank; + 20 for a Jedi. Not
    /// live
    /// (an enemy the views do not show): the definition's skills (base + variance / 2), its known-Jedi flag, no command
    /// rank.
    /// </summary>
    public static int CharacterValue(Character character, bool live)
    {
        bool major = Family.Of(character.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;
        Skills baseSkills = character.Definition.Skills;
        int best = live ? character.Skills.Take(SkillIndex.Loyalty).Max()
            : (int)new[]
            {
                baseSkills.Diplomacy, baseSkills.Espionage, baseSkills.ShipDesign, baseSkills.TroopTraining,
                baseSkills.FacilityDesign, baseSkills.Combat, baseSkills.Leadership,
            }.Max(s => s.Base + s.Variance / 2);
        bool jedi = live ? character.Force > 0 : character.Definition.IsKnownJedi != 0;
        int value = major ? 100 : 10 + best / 4 + (live && character.CommandKind != 0 ? 15 : 0);
        return value + (jedi ? 20 : 0);
    }

    /// <summary>
    /// Chance (0-1) that the mission is foiled: each phase pool is one pass of foil checks, 1 - product (1 - foil p)
    /// over its units
    /// (a1 the team's average EnhancedEspionage, a2 the unit's defender's espionage, a4 its detection value, a5 the
    /// team's special forces). Inferred (openswr's estimate): the decoy stage, Force detection, betrayal and the origin
    /// phases 2 / 3
    /// are left out; the phase-7 and phase-9 passes count as independent.
    /// </summary>
    public static double FoilChance(
        GameState game, IReadOnlyList<Agent> team, CovertKnown known, IReadOnlyList<Agent>? decoys = null) =>
        team.Count == 0 ? 1 : FoilChanceAfterDecoys(game, team, known, DecoyPass(game, decoys ?? [], known).Active);

    /// <summary>
    /// The foil chance of a non-empty team, given per known unit the chance it stays in the foil pass after the decoy
    /// stage.
    /// </summary>
    static double FoilChanceAfterDecoys(GameState game, IReadOnlyList<Agent> team, CovertKnown known, double[] active)
    {
        int a1 = team.Sum(a => Missions.Enhanced(game, a, SkillIndex.Espionage)) / team.Count,
            a5 = team.Count(a => Family.IsSpecialForce(a.Type));
        double through = 1;
        int i = 0;
        foreach (Detector detector in known.Phase7.Concat(known.Phase9))
        {
            through *= 1 - active[i++]
                * Math.Clamp(Missions.FoilChance(game, a1, detector.DefenderEspionage, detector.Value, a5), 0, 100)
                / 100.0;
        }

        // A foil mark of the system is the floor.
        return Math.Max(1 - through, known.MinFoil);
    }

    /// <summary>
    /// Chance (0-1) that a foiled member is lost: the evasion fails, T(RLEVADTB, EnhCombat - v) averaged over the
    /// pool units (the unit pick is uniform; v = the unit's defender's combat), or, for a minor character, the injury
    /// check then
    /// the death test GeneralParam.MinorDeathChance kill it after an evasion. Inferred: the average over both pools.
    /// </summary>
    public static double LostChance(GameState game, Agent agent, CovertKnown known)
    {
        List<Detector> units = known.Phase7.Concat(known.Phase9).ToList();
        int combat = Missions.Enhanced(game, agent, SkillIndex.Combat);
        double evade = units.Count == 0
            ? 1
            : units.Average(d =>
                Math.Clamp(Missions.Table(game, "RLEVADTB", combat - d.DefenderCombat) ?? 0, 0, 100) / 100.0);
        double death = 0;
        if (Family.Of(agent.Type) is >= Families.MinorCharacter and < Families.SpecialForce)
        {
            RuleSettings rules = game.Rules;
            death = Math.Max(rules.MissionInjuryMinChance, 100 - combat) / 100.0 * rules.MinorDeathChance / 100.0;
        }
        return 1 - evade + evade * Math.Clamp(death, 0, 1);
    }

    /// <summary>
    /// Worth = p_success * value - p_lost * loss: p_success = (1 - foil) *
    /// the success rule's chance; p_lost = foil * the lost chance (<see cref="LostChance"/>, the team's worst member);
    /// loss = the
    /// team's character value. A plain failed attempt costs nothing. Jedi training: no encounter (foil 0, loss 0). Pure
    /// arithmetic.
    /// <paramref name="attempt"/> = the success rule's p (0-100) for the team at the target, <paramref name="value"/>
    /// the target's.
    /// </summary>
    public static double Worth(
        GameState game, MissionKind kind, IReadOnlyList<Agent> team, int attempt, int value, CovertKnown known,
        IReadOnlyList<Agent>? decoys = null, double? cap = null) =>
        kind == MissionKind.JediTraining
            ? Math.Clamp(attempt, 0, 100) / 100.0 * value
            : TeamWorth(game, team, [.. team.Select(_ => attempt)], value, known, decoys ?? [], cap);

    /// <summary>
    /// Worth of a team: every agent makes its own attempt in phase 10, so the
    /// success rule's chance is 1 - product (1 - p_i) over <paramref name="attempts"/>; p_success = (1 - foil) * that,
    /// at most
    /// <paramref name="cap"/>; on a foil every member draws its own evasion: the expected loss is foil * sum lost
    /// chance * value; the
    /// decoys' expected loss comes on top (<see cref="DecoyPass"/>). One agent: the plain worth.
    /// </summary>
    /// <remarks>
    /// <paramref name="memberLoss"/>: a member's lost chance times its loss value, when the caller keeps them (same
    /// values, computed once).
    /// </remarks>
    public static double TeamWorth(
        GameState game, IReadOnlyList<Agent> team, IReadOnlyList<int> attempts, int value, CovertKnown known,
        IReadOnlyList<Agent> decoys, double? cap = null, Func<Agent, double>? memberLoss = null)
    {
        memberLoss ??= a => MemberLoss(game, a, known);
        // The decoy stage comes first: a decoyed unit drops out of the foil pass.
        (double[] Active, double Loss) decoyPass = DecoyPass(game, decoys, known, memberLoss);
        double foil = team.Count == 0 ? 1 : FoilChanceAfterDecoys(game, team, known, decoyPass.Active);
        double none = attempts.Aggregate(1.0, (x, p) => x * (1 - Math.Clamp(p, 0, 100) / 100.0));
        double success = Math.Min((1 - foil) * (1 - none), cap ?? 1);
        double lost = foil * team.Sum(memberLoss);
        return success * value - lost - decoyPass.Loss;
    }

    /// <summary>A member's lost chance times its loss value.</summary>
    internal static double MemberLoss(GameState game, Agent agent, CovertKnown known) =>
        LostChance(game, agent, known) * LossValue(game, [agent]);

    /// <summary>
    /// Loss value of a team: its characters' value (<see cref="CharacterValue"/>); a special force its own value,
    /// its maintenance x <see cref="SpecialForceValueFactor"/> (Inferred).
    /// </summary>
    static double LossValue(GameState game, IEnumerable<Agent> team) =>
        team.OfType<Character>().Sum(c => CharacterValue(c, live: true))
        + team
            .Where(a => Family.IsSpecialForce(a.Type))
            .Sum(a => game.MaintenanceCost(a.Type) * SpecialForceValueFactor);

    /// <summary>A special force's value per maintenance point.</summary>
    public const double SpecialForceValueFactor = 1.0;

    /// <summary>
    /// A team member joins when its worth gain is at least this share of the target's value; its expected loss is
    /// inside worth already.
    /// </summary>
    public const double MinJoinGain = 0.01;

    /// <summary>
    /// Decoy check p (0-1) of the decoys against one known unit: one decoy is picked at random
    /// per unit, so the mean over the decoys of T(TDECOYTB, or FDECOYTB through a fleet, EnhancedEspionage(decoy) - the
    /// unit's
    /// value - pct(the defender's EnhancedEspionage, GeneralParam.DecoyKeyPercent)) (
    /// <see cref="Missions.DecoyChance"/>). No decoy: 0.
    /// </summary>
    public static double DecoyChance(GameState game, IReadOnlyList<Agent> decoys, Detector detector) =>
        decoys.Count == 0
            ? 0
            : decoys.Average(x => Math.Clamp(
                Missions.DecoyChance(
                    game,
                    Missions.Enhanced(game, x, SkillIndex.Espionage),
                    detector.DefenderEspionage,
                    detector.Value,
                    detector.Fleet),
                0, 100) / 100.0);

    /// <summary>
    /// The decoy stage over the known units in walk order, as expected values: each unit draws
    /// one decoy at random among those left; a success decoys the unit (it drops out of the foil pass); a failure is a
    /// foil of that
    /// decoy (its lost chance at its own value) and the decoy leaves the count. Returns per unit the chance it stays in
    /// the foil pass,
    /// and the decoys' expected loss. Inferred: the remaining decoys count by their mean (the distribution over how
    /// many are left is
    /// exact, which ones are left is not); each unit is visited once.
    /// </summary>
    public static (double[] Active, double Loss) DecoyPass(
        GameState game, IReadOnlyList<Agent> decoys, CovertKnown known, Func<Agent, double>? memberLoss = null)
    {
        List<Detector> units = known.Phase7.Concat(known.Phase9).ToList();
        double[] active = Enumerable.Repeat(1.0, units.Count).ToArray();
        if (decoys.Count == 0)
        {
            return (active, 0);
        }

        double lossEach = decoys.Average(memberLoss ?? (x => MemberLoss(game, x, known)));
        var left = new double[decoys.Count + 1];
        left[decoys.Count] = 1;
        double loss = 0;
        for (int i = 0; i < units.Count; i++)
        {
            double chance = DecoyChance(game, decoys, units[i]), stays = left[0];
            var next = new double[left.Length];
            next[0] += left[0];
            for (int decoysLeft = 1; decoysLeft < left.Length; decoysLeft++)
            {
                next[decoysLeft] += left[decoysLeft] * chance;
                next[decoysLeft - 1] += left[decoysLeft] * (1 - chance);
                stays += left[decoysLeft] * (1 - chance);
                loss += left[decoysLeft] * (1 - chance) * lossEach;
            }
            (active[i], left) = (stays, next);
        }
        return (active, loss);
    }

    /// <summary>p_success = (1 - the foil chance) * the success rule's chance (0-1).</summary>
    public static double Success(GameState game, IReadOnlyList<Agent> team, int attempt, CovertKnown known) =>
        (1 - FoilChance(game, team, known)) * Math.Clamp(attempt, 0, 100) / 100.0;

    // Covert gate from experience, teams with special forces.

    /// <summary>The covert kinds whose own observed success rate caps the chance: incite, rescue, abduction.</summary>
    internal static readonly MissionKind[] ExperienceKinds =
        [MissionKind.InciteUprising, MissionKind.Rescue, MissionKind.Abduction];

    /// <summary>
    /// Until this many of a kind have ended, the observed rate is the prior <see cref="ExperiencePrior"/>.
    /// </summary>
    public const int ExperienceSeen = 5;

    /// <summary>The observed success rate of a kind until <see cref="ExperienceSeen"/> of it have ended.</summary>
    public const double ExperiencePrior = 0.1;

    /// <summary>
    /// The team cap: <see cref="MaxTeamSmall"/> for espionage, reconnaissance,
    /// sabotage, incite and the abduction, rescue or assassination of a minor character; none (worth only) for a major
    /// character's.
    /// </summary>
    internal static int TeamCap(MissionKind kind, GameObject target) =>
        kind is MissionKind.Rescue or MissionKind.Abduction or MissionKind.Assassination
        && Family.Of(target.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
            ? int.MaxValue
            : MaxTeamSmall;

    /// <summary>Members in all of a team that is not after a major character.</summary>
    public const int MaxTeamSmall = 3;

    // Stricter covert gate.

    /// <summary>
    /// The covert kinds that need p_success of at least <see cref="MinCovertSuccess"/> (a major's rescue
    /// <see cref="MinMajorRescueSuccess"/>).
    /// </summary>
    static readonly MissionKind[] GatedKinds =
    [
        MissionKind.InciteUprising, MissionKind.Rescue, MissionKind.Abduction, MissionKind.Assassination,
        MissionKind.Sabotage,
    ];

    /// <summary>The least p_success of a gated covert kind, and of the rescue of a major character.</summary>
    public const double MinCovertSuccess = 0.5, MinMajorRescueSuccess = 0.3;
    /// <summary>
    /// After <see cref="PauseFoils"/> foils of one kind within <see cref="PauseDays"/>, side-wide, that kind pauses
    /// <see cref="PauseDays"/>.
    /// </summary>
    public const int PauseFoils = 3, PauseDays = 90;

    /// <summary>The minimum p_success of a covert kind for a target (0 = no gate).</summary>
    internal static double MinSuccess(MissionKind kind, GameObject target) =>
        kind == MissionKind.Rescue && Family.Of(target.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
            ? MinMajorRescueSuccess
            : GatedKinds.Contains(kind) ? MinCovertSuccess : 0;

    // Foil marks per system.

    /// <summary>Days a foil mark lasts after the system's last foil.</summary>
    public const int FoilMarkDays = 60;

    /// <summary>One covert candidate: kind, target, team, the target's value, worth.</summary>
    internal readonly record struct Covert(
        MissionKind Kind,
        GameObject Target,
        List<Agent> Team,
        double Worth,
        double Success = -1,
        List<Agent>? Decoys = null);

    /// <summary>Forwards to <see cref="CovertMemory.RecordExperience"/>.</summary>
    internal void RecordExperience(MissionKind kind, bool succeeded) => Memory.RecordExperience(kind, succeeded);

    /// <summary>Forwards to <see cref="CovertMemory.ObservedRate"/>.</summary>
    internal double ObservedRate(MissionKind kind) => Memory.ObservedRate(kind);

    /// <summary>Forwards to <see cref="CovertMemory.MarkSeen"/>.</summary>
    internal void MarkSeen(StarSystem system, int day) => Memory.MarkSeen(system, day);

    /// <summary>Forwards to <see cref="CovertMemory.KindFoiled"/>.</summary>
    internal void KindFoiled(MissionKind kind, int day) => Memory.KindFoiled(kind, day);

    /// <summary>Forwards to <see cref="CovertMemory.Paused"/>.</summary>
    internal bool Paused(MissionKind kind, int day) => Memory.Paused(kind, day);

    /// <summary>Forwards to <see cref="CovertMemory.MarkFoil"/>.</summary>
    internal void MarkFoil(StarSystem system, int day) => Memory.MarkFoil(system, day);

    /// <summary>Forwards to <see cref="CovertMemory.FoilMark"/>.</summary>
    internal double FoilMark(StarSystem system, int day) => Memory.FoilMark(system, day);
}
