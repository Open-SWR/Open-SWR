using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 5: missions for the free characters and special forces (scouting, diplomacy, subdue, recall, the covert
/// missions, the objective abductions, recruitment). Owns the mission-side state: the low-chance days, the race target,
/// the recruit counts, the agent pool's pivots, decoy shortfall, foiled and planned targets, the pivot reserve and the
/// hunt waits. Its saved keys sit at several places of the controller's save (lowSince, the agent keys, huntWait, the
/// recruit counts), so it has one save method per place.
/// </summary>
internal sealed partial class MissionStep(OpenSWRController ai) : IAiStep
{
    /// <summary>
    /// Scouting units still to build: <see cref="ScoutUnitsWanted"/> while the views show unexplored systems in the
    /// power base, the frontier or ring 0-1, minus those the side has.
    /// </summary>
    internal int ScoutUnitsMissing(GameState game, SectorMap map)
    {
        bool unexplored = game.Systems.Any(s => Knowledge.See(game, s, ai.Side) is { Explored: false, Destroyed: false }
            && (map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector) || map.RingOf(s) <= 1));
        return unexplored ? Math.Max(0, ScoutUnitsWanted - ScoutUnits(game).Count) : 0;
    }

    /// <summary>
    /// Running diplomacy / subdue missions whose chance is below <see cref="RecallChance"/>: per mission ref, the first
    /// such decision day.
    /// </summary>
    readonly SortedDictionary<uint, int> _lowSince = [];

    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        context.Used.Current = "missions";
        Assign(context.Game, context.K, context.Map, context.Used);
    }

    /// <summary>
    /// The attempt chance (%) of diplomacy or subdue for one member at a system:
    /// T(DIPLMSTB, EnhDipl - share(sys, opp) + nST), T(SUBDMSTB, EnhLead - share(sys, opp) + nST); the member's real
    /// skill (an own unit), the opponent's share and the Stormtrooper Regiments (nST) from the side's view of the
    /// system.
    /// </summary>
    internal int Chance(GameState game, Known known, MissionKind kind, Agent agent, StarSystem system)
    {
        (int opp, int st) = Opposition(game, known, system);
        return kind == MissionKind.Diplomacy
            ? Missions.Table(game, "DIPLMSTB", Missions.Enhanced(game, agent, SkillIndex.Diplomacy) - opp + st) ?? 0
            : Missions.Table(game, "SUBDMSTB", Missions.Enhanced(game, agent, SkillIndex.Leadership) - opp + st) ?? 0;
    }

    /// <summary>
    /// The opponent's support share at a system and the Usable Stormtrooper Regiments there, both from the side's view
    /// of the system.
    /// </summary>
    (int Opponent, int Stormtroopers) Opposition(GameState game, Known known, StarSystem system)
    {
        int support = Knowledge.See(game, system, ai.Side).Support;
        return (
            ai.Side == Owner.Alliance ? 100 - support : support,
            known.Contents(system)
                .Count(x => x.Object.Type == Refs.Stormtroopers && x.Owner == Owner.Empire && x.Usable));
    }

    /// <summary>
    /// Recall (MissionOrder command, the mission's order: CompletionStatus := 2, accepted in phase 8 only) of a running
    /// diplomacy or subdue whose best member's attempt chance has been below <see cref="RecallChance"/> for
    /// <see cref="RecallDays"/>. The Empire: before <see cref="RaceDays"/> also a diplomacy on an own system whose own
    /// share has reached <see cref="ReleaseShare"/> (a mission there runs on to full support), so the diplomat is free
    /// for the contested neutrals; the Alliance under the neutral release the same while a core neutral is winnable.
    /// </summary>
    void Recall(GameState game, Known known, List<Mission> running, Claims used)
    {
        // The Empire's commando subdue missions are left out: they are kept for the incident key.
        var watched = running.Where(m => m.Kind is MissionKind.Diplomacy or MissionKind.SubdueUprising
                && m.Objective is StarSystem
                && !(ai.IsEmpire && m.Kind == MissionKind.SubdueUprising && m.Team.All(a => a is not Character)))
            .ToList();
        foreach (uint missionRef in _lowSince.Keys.Where(r => watched.All(m => m.Ref != r)).ToList())
        {
            _lowSince.Remove(missionRef);
        }

        foreach (Mission? mission in watched)
        {
            bool early = ai.IsEmpire && game.Day < RaceDays;
            bool releases = early || ai.On(V7.NeutralRelease);
            if (releases
                && mission.Kind == MissionKind.Diplomacy
                && mission.Objective is StarSystem { } joined
                && joined.Owner == ai.Side
                && joined.SupportFor(ai.Side) >= ReleaseShare
                && (early || NeutralReleaseAllowed(game, known, mission, joined, running)))
            {
                if (mission.Phase == WorkPhase && ai.Desk.Room)
                {
                    var command = new Command(CommandType.MissionOrder, ai.Side)
                    {
                        Targets = [(mission, GroupMode.Object)]
                    };
                    if (ai.Desk.Issue(game, command, used) && !early && ai.Recorder is { } recorder)
                    {
                        recorder.NeutralReleases++;
                    }
                }

                continue;
            }
            int best = mission.Team
                .Select(a => Chance(game, known, mission.Kind, a, (StarSystem)mission.Objective!))
                .DefaultIfEmpty(0)
                .Max();
            if (best >= RecallChance)
            {
                _lowSince.Remove(mission.Ref);
                continue;
            }
            // A high-value own system below the safe share keeps its diplomacy until it is back above.
            if (mission.Kind == MissionKind.Diplomacy
                && mission.Objective is StarSystem { } held
                && held.Owner == ai.Side
                && ai.SystemValues.HighValue(held)
                && held.SupportFor(ai.Side) < AiQueries.SafeShare)
            {
                continue;
            }

            if (!_lowSince.TryGetValue(mission.Ref, out int since))
            {
                _lowSince[mission.Ref] = since = game.Day;
            }

            if (game.Day - since >= RecallDays && mission.Phase == WorkPhase && ai.Desk.Room)
            {
                var command = new Command(CommandType.MissionOrder, ai.Side)
                {
                    Targets = [(mission, GroupMode.Object)]
                };
                ai.Desk.Issue(game, command, used);
            }
        }
    }

    /// <summary>
    /// Records a sent mission's estimate and the enemy units the side's views show at its target (measurement only).
    /// </summary>
    void RecordEstimate(
        GameState game,
        Known known,
        MissionKind kind,
        GameObject target,
        IReadOnlyList<Agent> team,
        double chance,
        double worth)
    {
        if (ai.Recorder?.MissionEstimates is not { } estimates)
        {
            return;
        }

        StarSystem? at = target as StarSystem ?? Knowledge.Location(game, target, ai.Side) as StarSystem;
        List<ViewObject> seen = at is null ? [] : known.Contents(at).Where(v => v.Owner == ai.Enemy).ToList();
        estimates.Add(new(
            game.Day,
            kind,
            target,
            [.. team],
            chance,
            worth,
            seen.Count(v => v.In(Families.Troop, Families.CapitalShip)),
            seen.Count(v => v.In(Families.SpecialForce, Families.Mission)),
            seen.Count(v => v.In(Families.MajorCharacter, Families.SpecialForce)),
            seen.Count(v => v.Object is Fleet)));
    }

    /// <summary>
    /// The recruit count: the side's characters not yet in play, counted once at
    /// the first decision that needs it (Inferred: a player knows this from the side's roster); null until then. Saved.
    /// </summary>
    internal int? RecruitTotal { get; private set; }

    /// <summary>
    /// Own recruitment successes (the side's own TaskStatus messages for the recruitment kind, TaskStatus 3). Saved.
    /// </summary>
    internal int Recruited { get; set; }

    /// <summary>
    /// Characters left to recruit: <see cref="RecruitTotal"/> - <see cref="Recruited"/> (the total counted on first
    /// use).
    /// </summary>
    internal int RecruitLeft(GameState game)
    {
        RecruitTotal ??= game.Characters
            .Count(c => Finders.DefinitionSide(c) == ai.Side && !c.Existing && !c.Destroyed);
        return Math.Max(0, RecruitTotal.Value - Recruited);
    }

    /// <summary>Test hook: the recruit counts.</summary>
    internal void SetRecruitCounts(int total, int recruited) => (RecruitTotal, Recruited) = (total, recruited);

    /// <summary>Saves the low-chance days of the running diplomacy / subdue missions ("lowSince").</summary>
    internal void SaveLowSince(JsonObject json)
    {
        if (_lowSince.Count > 0)
        {
            json["lowSince"] = new JsonArray([.. _lowSince.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Loads the low-chance days of the running diplomacy / subdue missions.</summary>
    internal void LoadLowSince(JsonObject json)
    {
        if (json["lowSince"] is JsonArray low)
        {
            foreach (JsonNode? entry in low)
            {
                _lowSince[(uint)entry![0]!] = (int)entry[1]!;
            }
        }
    }

    /// <summary>Saves the recruit counts ("recruitTotal", "recruited").</summary>
    internal void SaveRecruits(JsonObject json)
    {
        if (RecruitTotal is { } total)
        {
            json["recruitTotal"] = total;
        }

        if (Recruited > 0)
        {
            json["recruited"] = Recruited;
        }
    }

    /// <summary>Loads the recruit counts.</summary>
    internal void LoadRecruits(JsonObject json)
    {
        RecruitTotal = (int?)json["recruitTotal"];
        Recruited = (int?)json["recruited"] ?? 0;
    }

    /// <summary>
    /// The skill a mission type's success uses: diplomacy, espionage (espionage / reconnaissance), leadership
    /// (recruitment, subdue).
    /// </summary>
    static int SkillFor(MissionKind kind) => kind switch
    {
        MissionKind.Diplomacy => SkillIndex.Diplomacy,
        MissionKind.Espionage or MissionKind.Reconnaissance => SkillIndex.Espionage,
        _ => SkillIndex.Leadership
    };
}
