using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>The objective abductions: Mon Mothma for the Empire, and Vader's targets.</summary>
internal sealed partial class MissionStep
{
    /// <summary>Whether an object is one of the enemy side's objective characters.</summary>
    bool EnemyObjective(GameObject target) =>
        target is Character character && ObjectiveRefs(ai.Enemy).Contains(character.Ref);

    /// <summary>
    /// A target that failed the gate waits while the view shows it in that system: per character ref, the system ref.
    /// Saved.
    /// </summary>
    readonly SortedDictionary<uint, uint> _huntWait = [];

    /// <summary>
    /// The gate's estimate: the attempt chance T(ABDCMSTB, best member's EnhCombat - target's EnhCombat)
    /// (<see cref="Attempt"/>) times the no-foil chance at the target's location (<see cref="FoilChance"/>: every known
    /// enemy unit of the resolver's walk, after the decoy pass).
    /// </summary>
    internal double HuntEstimate(
        GameState game,
        Known knownObjects,
        List<Agent> team,
        List<Agent> decoys,
        Character target,
        CovertKnown known) =>
        (1 - FoilChance(game, team, known, decoys))
        * Math.Clamp(
            Missions.Table(
                game,
                "ABDCMSTB",
                team.Max(a => Missions.Enhanced(game, a, SkillIndex.Combat)) - TargetCombat(game, target)) ?? 0,
            0,
            100) / 100.0;

    /// <summary>
    /// The target's EnhCombat for the estimate: live, the real value; else from the definition (Inferred, as
    /// CharacterValue: base + variance / 2), with the Force bonus (Missions.Enhanced's b + b * Force / 100) at the
    /// definition's Jedi level (base + variance / 2) for a definition-known Jedi (Vader 220, as the definitions give
    /// it).
    /// </summary>
    internal int TargetCombat(GameState game, Character character)
    {
        if (ScreenViews.Sees(character, ai.Side))
        {
            return Missions.Enhanced(game, character, SkillIndex.Combat);
        }

        CharacterRecord definition = character.Definition;
        int baseCombat = (int)(definition.Skills.Combat.Base + definition.Skills.Combat.Variance / 2);
        return definition.IsKnownJedi != 0
            ? baseCombat
                + GameMath.Pct(baseCombat, (int)(definition.JediLevel.Base + definition.JediLevel.Variance / 2))
            : baseCombat;
    }

    /// <summary>
    /// The objective abductions with the gate: per found enemy objective character (the view places it in a system, not
    /// older than <see cref="HuntAgeDays"/>, not captured) the abductor is the free character or special force the list
    /// offers there with the highest EnhCombat (Jedi with their Force bonus, <see cref="Missions.Enhanced"/>), then the
    /// decoys; it goes when <see cref="HuntEstimate"/> reaches <see cref="HuntGate"/>, else the target waits until the
    /// view shows it elsewhere. Highest estimate first.
    /// </summary>
    internal List<Covert> HuntAbductions(
        GameState game, Known knownObjects, List<Character> free, ISet<GameObject?> targeted, Claims used)
    {
        var result = new List<Covert>();
        if (TypeOf(game, MissionKind.Abduction) is not { } type)
        {
            return result;
        }

        StarSystem? median = MedianSystem(game, knownObjects);
        List<Agent> forces = FreeSpecialForces(game, used);
        foreach (Character? character in game.Characters.Where(EnemyObjective).OrderBy(c => c.Key))
        {
            Seen seen = Knowledge.See(game, character, ai.Side);
            if (targeted.Contains(character)
                || seen.Captured
                || seen.Destroyed
                || seen.Location is not StarSystem at
                || game.Day - Knowledge.UpdatedDay(game, character, ai.Side) > HuntAgeDays)
            {
                continue;
            }

            if (_huntWait.TryGetValue(character.Ref, out uint waitAt))
            {
                if (waitAt == at.Ref)
                {
                    continue;
                }

                _huntWait.Remove(character.Ref);
            }
            CovertKnown known = Assume(
                game,
                knownObjects,
                at,
                KnownAt(game, knownObjects, at, Knowledge.ViewParent(game, character, ai.Side) is StarSystem, median),
                median);
            List<Agent> pool = free.Cast<Agent>()
                .Concat(forces)
                .Where(a => !used.Contains(a) && result.All(x => !x.Team.Contains(a) && !(x.Decoys ?? []).Contains(a)))
                .ToList();
            bool Valid(List<Agent> team, List<Agent> decoys) =>
                MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [.. decoys], character) is null;
            Agent? agent = pool.Where(a => Valid([a], []))
                .OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Combat))
                .ThenBy(a => a.Key)
                .FirstOrDefault();
            if (agent is null)
            {
                continue;
            }

            List<Agent> team = [agent], decoys = [];
            if (AgentDecoys(game, MissionKind.Abduction, character, known, team, [], pool.Where(a => a != agent), Valid,
                    out _, knownObjects) is { } planned)
            {
                (team, decoys) = planned;
            }

            double estimate = HuntEstimate(game, knownObjects, team, decoys, character, known);
            if (estimate < ai.HuntGate)
            {
                _huntWait[character.Ref] = at.Ref;
                continue;
            }
            result.Add(new(MissionKind.Abduction, character, team, 0, estimate, decoys));
        }
        return [.. result.OrderByDescending(x => x.Success).ThenBy(x => x.Target.Key)];
    }

    /// <summary>
    /// The abduction of Mon Mothma (the gate and estimate of <see cref="HuntAbductions"/>), one running at a time.
    /// </summary>
    void HuntMothma(
        GameState game,
        Known knownObjects,
        List<Character> free,
        List<Mission> running,
        ISet<GameObject?> targeted,
        Claims used,
        Action<IEnumerable<Covert>> sendCovert)
    {
        if (running.Any(m => m.Kind == MissionKind.Abduction && m.Objective is Character { Ref: MonMothma }))
        {
            return;
        }

        sendCovert(HuntAbductions(game, knownObjects, free, targeted, used)
            .Where(x => x.Target.Ref == MonMothma)
            .Take(1));
    }

    /// <summary>
    /// A free Vader (with decoys) abducts the best of <see cref="VaderTargets"/> the view places directly in a system,
    /// seen at most <see cref="HuntAgeDays"/> ago, at most <see cref="MaxVaderDays"/> away, at an estimate of at least
    /// <see cref="MinVaderSuccess"/>. Han and Chewbacca have no Force, so they never detect him; Luke is a target only
    /// while seen with Force below the Force encounter minimum, since from it his detection pairs the two in a duel
    /// Vader can lose.
    /// </summary>
    void VaderAbduct(
        GameState game,
        Known knownObjects,
        List<Character> free,
        ISet<GameObject?> targeted,
        Claims used,
        Action<IEnumerable<Covert>> sendCovert)
    {
        if (free.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader
            || used.Contains(vader)
            || TypeOf(game, MissionKind.Abduction) is not { } type)
        {
            return;
        }

        StarSystem? median = MedianSystem(game, knownObjects);
        List<Agent> forces = FreeSpecialForces(game, used);
        Covert? best = null;
        double bestValue = 0;
        foreach (Character? character in game.Characters.Where(c => VaderTargets.Contains(c.Ref)).OrderBy(c => c.Key))
        {
            Seen seen = Knowledge.See(game, character, ai.Side);
            if (targeted.Contains(character)
                || seen.Captured
                || seen.Destroyed
                || seen.Location is not StarSystem at
                || game.Day - Knowledge.UpdatedDay(game, character, ai.Side) > HuntAgeDays)
            {
                continue;
            }

            if (Knowledge.ViewParent(game, character, ai.Side) != at || HuntDays(game, [vader], at) > MaxVaderDays)
            {
                continue;
            }

            if (character.Ref == Refs.Luke
                && !(ScreenViews.Sees(character, ai.Side) && character.Force < game.Rules.ForceEncounterMinForce))
            {
                continue;
            }

            bool Valid(List<Agent> team, List<Agent> decoys) =>
                MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [.. decoys], character) is null;
            if (!Valid([vader], []))
            {
                continue;
            }

            CovertKnown known = Assume(game, knownObjects, at, KnownAt(game, knownObjects, at, true, median), median);
            IEnumerable<Agent> pool = free.Cast<Agent>().Concat(forces).Where(a => a != vader && !used.Contains(a));
            (List<Agent>? team, List<Agent>? decoys) =
                AgentDecoys(
                    game, MissionKind.Abduction, character, known, [vader], [], pool, Valid, out _, knownObjects)
                    is { } planned
                    ? planned
                    : ([vader], []);
            double estimate = HuntEstimate(game, knownObjects, team, decoys, character, known);
            if (estimate >= MinVaderSuccess && (best is null || estimate > bestValue))
            {
                best = new(MissionKind.Abduction, character, team, 0, estimate, decoys);
                bestValue = estimate;
            }
        }
        if (best is { } order)
        {
            sendCovert([order]);
        }
    }

    /// <summary>Saves the hunt waits ("huntWait").</summary>
    internal void SaveHuntWait(JsonObject json)
    {
        if (_huntWait.Count > 0)
        {
            json["huntWait"] = new JsonArray([.. _huntWait.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Loads the hunt waits.</summary>
    internal void LoadHuntWait(JsonObject json)
    {
        if (json["huntWait"] is JsonArray waits)
        {
            foreach (JsonNode? entry in waits)
            {
                _huntWait[(uint)entry![0]!] = (uint)entry[1]!;
            }
        }
    }

    /// <summary>Mon Mothma's character ref.</summary>
    const uint MonMothma = Refs.Mothma;

    /// <summary>The objective characters of a side: Alliance Luke and Mon Mothma, Empire Vader and Palpatine.</summary>
    static uint[] ObjectiveRefs(Owner side) =>
        side == Owner.Alliance ? [Refs.Luke, MonMothma] : [Refs.Vader, Refs.Palpatine];

    /// <summary>
    /// Travel days of a team to <paramref name="to"/>: the slowest member, each as a travel start (Fleets.Travel) from
    /// its location.
    /// </summary>
    internal static int HuntDays(GameState game, IEnumerable<Agent> team, StarSystem to) =>
        team.Max(a => Missions.Location(a) is not { } from || from == to
            ? 0
            : from is StarSystem fromSystem ? Orders.TravelDays(game, fromSystem, to, Orders.Speed(game, a)) : 1);

    /// <summary>
    /// Vader's abduction targets (Han and Chewbacca, and Luke while his Force is seen below the Force encounter
    /// minimum).
    /// </summary>
    static readonly uint[] VaderTargets = [Refs.Han, Refs.Chewbacca, Refs.Luke];
}
