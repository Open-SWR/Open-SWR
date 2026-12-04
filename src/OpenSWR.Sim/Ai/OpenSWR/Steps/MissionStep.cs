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
    /// <summary>The target of the Send call in progress when it is a race target.</summary>
    StarSystem? _raceTarget;

    /// <summary>Own scouting units (Existing; on a mission or under construction too).</summary>
    List<Agent> ScoutUnits(GameState game)
    {
        HashSet<uint> types = ReconTypes(game, ai.Side);
        var units = new List<Agent>();
        foreach (GameObject o in game.Created)
        {
            if (o is Agent a && a.Owner == ai.Side && a.Existing && types.Contains(a.Type))
            {
                units.Add(a);
            }
        }

        return KeyOrder.Sorted(units, a => a.Key);
    }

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
        Seen view = Knowledge.See(game, system, ai.Side);
        int opp = ai.Side == Owner.Alliance ? 100 - view.Support : view.Support;
        int st = known.Contents(system)
            .Count(x => x.Object.Type == Refs.Stormtroopers && x.Owner == Owner.Empire && x.Usable);
        return kind == MissionKind.Diplomacy
            ? Missions.Table(game, "DIPLMSTB", Missions.Enhanced(game, agent, SkillIndex.Diplomacy) - opp + st) ?? 0
            : Missions.Table(game, "SUBDMSTB", Missions.Enhanced(game, agent, SkillIndex.Leadership) - opp + st) ?? 0;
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
            if ((early || ai.On(V7.NeutralRelease))
                && mission.Kind == MissionKind.Diplomacy
                && mission.Objective is StarSystem { } joined
                && joined.Owner == ai.Side
                && joined.SupportFor(ai.Side) >= ReleaseShare
                && (early || NeutralReleaseAllowed(game, known, mission, joined, running)))
            {
                if (mission.Phase == 8 && ai.Desk.Room)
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
            // A high-value own system below the safe share keeps its diplomacy until it is back above; under the
            // support hold so does any own system below the control share.
            if (mission.Kind == MissionKind.Diplomacy
                && mission.Objective is StarSystem { } held
                && held.Owner == ai.Side
                && ((ai.SystemValues.HighValue(held) && held.SupportFor(ai.Side) < AiQueries.SafeShare)
                    || (ai.On(V7.SupportHold) && held.SupportFor(ai.Side) < game.Rules.SupportControlShare)))
            {
                continue;
            }

            if (!_lowSince.TryGetValue(mission.Ref, out int since))
            {
                _lowSince[mission.Ref] = since = game.Day;
            }

            if (game.Day - since >= RecallDays && mission.Phase == 8 && ai.Desk.Room)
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

    /// <summary>
    /// Rule 5: the free characters go on missions in this priority order: hold home (subdue), scout (espionage, or
    /// reconnaissance where espionage is not offered; at most <see cref="MaxScouts"/>), strengthen the home sector
    /// (diplomacy), expand (diplomacy in the power base, then the frontier), covert missions worth running (highest
    /// worth first; a major character's rescue right after "hold home"; at most <see cref="MaxCovert"/> running),
    /// recruit. Per target the best-suited free character for whom the type passes there; a target with an own mission
    /// running is skipped.
    /// </summary>
    internal void Assign(GameState game, Known known, SectorMap map, Claims used)
    {
        ai.Memory.RecordSeen(game);
        EndPivots(game);
        ReserveForPivots(game, known, used);
        _decoyShort = 0;
        var free = game.Characters.Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList();
        var scoutUnits = ScoutUnits(game).Where(a => ai.Queries.FreeUnit(a, used)).ToList();
        var running = game.Missions
            .Where(m => m.Owner == ai.Side && !m.Deleted && m.CompletionStatus == MissionCompletion.None)
            .ToList();
        Recall(game, known, running, used);
        CountSupportHoldLifted(game);
        // Idle special forces alone can still go.
        if ((free.Count == 0 && scoutUnits.Count == 0 && !(FreeSpecialForces(game, used).Count > 0)) || !ai.Desk.Room)
        {
            return;
        }

        var targeted = running.Select(m => m.Objective).Where(o => o is not null).ToHashSet();
        var views = game.Systems.ToDictionary(s => s, s => Knowledge.See(game, s, ai.Side));
        int Share(StarSystem system) => ai.Side == Owner.Alliance ? views[system].Support : 100 - views[system].Support;
        bool Home(StarSystem system) => system.Sector == map.Home;

        int sentSpying = 0;
        int? spyBudget = null;
        // The decoys of one espionage; null: not enough free special forces, the mission waits.
        List<GameObject>? SpyDecoys(Agent agent, uint typeRef, StarSystem target)
        {
            if (views[target].Owner == ai.Side)
            {
                return [];
            }

            IEnumerable<Agent> pool = FreeSpecialForces(game, used).Where(a => a != agent);
            if (AgentDecoys(
                    game,
                    MissionKind.Espionage,
                    target,
                    Assume(
                        game,
                        known,
                        target,
                        KnownAt(game, known, target, true, null),
                        MedianSystem(game, known)),
                    [agent],
                    [],
                    pool,
                    (members, withDecoys) => MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, typeRef, members, withDecoys, target) is null,
                    out int shortBy) is not { } team)
            {
                _decoyShort += shortBy;
                return null;
            }
            if (_foiledTargets.Contains(target.Ref))
            {
                ai.Recorder?.RetryRecords?.Add(new(game.Day, MissionKind.Espionage, target.Ref, team.Decoys.Count));
            }

            CountFewer(MissionKind.Espionage, target, [agent], team.Decoys.Count);
            return [.. team.Decoys];
        }
        // One mission of kind (kinds tried in order) at the target with the best-suited free character it passes for.
        bool Send(StarSystem target, params MissionKind[] kinds)
        {
            bool spying = kinds.Contains(MissionKind.Espionage) && views[target].Owner != ai.Side;
            // Measurement only.
            void Spy(string outcome)
            {
                if (spying)
                {
                    ai.Recorder?.Probe?.Espionage.Add((target, outcome));
                }
            }
            if (!ai.Desk.Room || targeted.Contains(target))
            {
                Spy(ai.Desk.Room ? "running" : "room");
                return false;
            }
            foreach (MissionKind kind in kinds)
            {
                if (TypeOf(game, kind) is not { } type)
                {
                    continue;
                }
                // Rule 6: the espionage budget and no repeat on a system seen within CoverDays unless a target is
                // planned there.
                if (kind == MissionKind.Espionage
                    && views[target].Owner != ai.Side
                    && EspionageBlock(game, target, running, sentSpying, spyBudget ??= SpyBudget(game, map))
                        is { } block)
                {
                    Spy(block);
                    continue;
                }
                // Espionage by an idle special force the eligibility list offers, before a character.
                if (kind == MissionKind.Espionage && ScoutUnits(game) is var allScouts)
                {
                    foreach (Agent? force in FreeSpecialForces(game, used)
                                 .Where(a => !allScouts.Contains(a))
                                 .OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Espionage))
                                 .ThenBy(a => a.Key))
                    {
                        if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref,
                                [force], [], target) is not null)
                        {
                            continue;
                        }
                        // Rule 4: a retry at a foiled target goes only with decoys (else it waits).
                        if (SpyDecoys(force, type.Common.Ref, target) is not { } spyDecoys)
                        {
                            Spy("retry waits");
                            return false;
                        }
                        var command = new Command(CommandType.CreateMission, ai.Side)
                        {
                            Targets = [(force, GroupMode.Object)],
                            ArgRef = target,
                            Fields = [0, 0, type.Common.Ref],
                            Decoys = spyDecoys
                        };
                        if (!ai.Desk.Issue(game, command, used))
                        {
                            continue;
                        }

                        RecordEstimate(game, known, kind, target, [force], -1, -1);
                        targeted.Add(target);
                        if (views[target].Owner != ai.Side)
                        {
                            sentSpying++;
                        }

                        Spy("sent");
                        return true;
                    }
                }
                // A race target takes the nearest character whose chance passes (Palpatine, Luke and Mon Mothma stay
                // out), so it arrives first.
                bool race = target == _raceTarget;
                bool fragile = target == _fragileTarget;
                IOrderedEnumerable<Character> order = race
                    ? free.Where(c => c.Ref is not (Refs.Palpatine or Refs.Luke or Refs.Mothma))
                        .OrderBy(c => Orders.TravelDays(
                            game, (StarSystem)Missions.Location(c)!, target, Orders.Speed(game, c)))
                        .ThenBy(c => c.Key)
                    : free.OrderByDescending(c => Missions.Enhanced(game, c, SkillFor(kind))).ThenBy(c => c.Key);
                foreach (Character? character in order)
                {
                    if (!ai.Desk.Room)
                    {
                        return false;
                    }

                    // The leaders stay off the fragile systems, where an enemy force may land.
                    if (fragile && character.Ref is Refs.Luke or Refs.Mothma)
                    {
                        continue;
                    }

                    if (kind is MissionKind.Diplomacy or MissionKind.SubdueUprising
                        && Chance(game, known, kind, character, target) < (fragile ? FragileChance : _idleGate ? IdleChance : MinChance))
                    {
                        // Chance too low: a race target tries the next character; else the best-suited one is too low,
                        // so the target is skipped.
                        if (race)
                        {
                            continue;
                        }

                        break;
                    }
                    if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref,
                            [character], [], target) is not null
                        || LukeHeldBack(game, known, character, target))
                    {
                        continue;
                    }
                    // Rules 7 and 4: a character spy takes a special-force decoy against a known detector; a retry
                    // needs decoys.
                    List<GameObject>? decoys =
                        kind == MissionKind.Espionage ? SpyDecoys(character, type.Common.Ref, target) : [];
                    if (decoys is null)
                    {
                        Spy("retry waits");
                        return false;
                    }
                    var command = new Command(CommandType.CreateMission, ai.Side)
                    {
                        Targets = [(character, GroupMode.Object)],
                        ArgRef = target,
                        Fields = [0, 0, type.Common.Ref],
                        Decoys = decoys
                    };
                    if (!ai.Desk.Issue(game, command, used))
                    {
                        continue;
                    }

                    if (kind == MissionKind.Espionage && views[target].Owner != ai.Side)
                    {
                        sentSpying++;
                    }

                    if (kind == MissionKind.Espionage)
                    {
                        Spy("sent");
                    }

                    RecordEstimate(
                        game,
                        known,
                        kind,
                        target,
                        [character],
                        kind is MissionKind.Diplomacy or MissionKind.SubdueUprising
                            ? Chance(game, known, kind, character, target)
                            : -1,
                        -1);
                    if (fragile)
                    {
                        CountSupportHoldSent(target);
                    }

                    if (race && ai.Recorder is { } recorder)
                    {
                        recorder.RaceDiplomacySent++;
                    }

                    free.Remove(character);
                    targeted.Add(target);
                    return true;
                }
            }
            Spy("no valid agent");
            return false;
        }

        // Covert missions: running count, one send.
        int covert = running.Count(m => CovertKinds.Contains(m.Kind) && !LukeTrialRunning(m));
        bool training = running.Any(m => m.Kind == MissionKind.JediTraining);
        var sentKinds = new List<MissionKind>();
        void SendCovert(IEnumerable<Covert> candidates)
        {
            foreach (Covert candidate in candidates)
            {
                if ((covert >= MaxCovert && !_lukeTrialSending) || !ai.Desk.Room)
                {
                    if (ai.Recorder?.Probe is { } probe)
                    {
                        foreach (Covert later in candidates.SkipWhile(y => !y.Equals(candidate)))
                        {
                            // Measurement only.
                            probe.Dropped.TryAdd(
                                (later.Kind, later.Target.Ref), ai.Desk.Room ? "MaxCovert" : "command budget");
                        }
                    }

                    return;
                }
                // Rule 6: sabotage and incite running at most MaxSabotage / MaxIncite.
                if ((candidate.Kind == MissionKind.Sabotage
                        && running.Count(m => m.Kind == MissionKind.Sabotage)
                            + sentKinds.Count(sent => sent == MissionKind.Sabotage) >= MaxSabotage)
                    || (candidate.Kind == MissionKind.InciteUprising
                        && running.Count(m => m.Kind == MissionKind.InciteUprising)
                            + sentKinds.Count(sent => sent == MissionKind.InciteUprising) >= MaxIncite))
                {
                    ai.Recorder?.Probe?.Dropped.TryAdd(
                        (candidate.Kind, candidate.Target.Ref),
                        candidate.Kind == MissionKind.Sabotage ? "MaxSabotage" : "MaxIncite");
                    continue;
                }
                if ((candidate.Kind == MissionKind.JediTraining && training)
                    || targeted.Contains(candidate.Target)
                    || candidate.Team.Any(a => a is Character c ? !free.Contains(c) : used.Contains(a))
                    || (candidate.Decoys ?? []).Any(used.Contains)
                    || candidate.Team.Any(a => LukeHeldBack(
                        game,
                        known,
                        a,
                        candidate.Target as StarSystem
                            ?? Knowledge.Location(game, candidate.Target, ai.Side) as StarSystem)))
                {
                    continue;
                }

                var command = new Command(CommandType.CreateMission, ai.Side)
                {
                    Targets = [.. candidate.Team.Select(a => ((GameObject)a, GroupMode.Object))],
                    ArgRef = candidate.Target,
                    Fields = [0, 0, TypeOf(game, candidate.Kind)!.Common.Ref],
                    Decoys = [.. (candidate.Decoys ?? []).Cast<GameObject>()]
                };
                if (!ai.Desk.Issue(game, command, used))
                {
                    continue;
                }

                RecordEstimate(
                    game,
                    known,
                    candidate.Kind,
                    candidate.Target,
                    candidate.Team,
                    candidate.Success < 0 ? -1 : 100 * candidate.Success,
                    candidate.Worth);
                if (candidate.Kind != MissionKind.JediTraining)
                {
                    ai.Queries.RecordAge(
                        game,
                        "covert",
                        candidate.Target as StarSystem
                            ?? Knowledge.Location(game, candidate.Target, ai.Side) as StarSystem);
                }

                if (_foiledTargets.Contains(candidate.Target.Ref))
                {
                    ai.Recorder?.RetryRecords?.Add(
                        new(game.Day, candidate.Kind, candidate.Target.Ref, candidate.Decoys?.Count ?? 0));
                }

                CountFewer(candidate.Kind, candidate.Target, candidate.Team, candidate.Decoys?.Count ?? 0);
                if (ai.Recorder?.Probe is { } sentProbe)
                {
                    sentProbe.Sent[candidate.Kind] = sentProbe.Sent.GetValueOrDefault(candidate.Kind) + 1;
                }

                sentKinds.Add(candidate.Kind);
                foreach (Character member in candidate.Team.OfType<Character>())
                {
                    free.Remove(member);
                }

                foreach (Agent? member in (candidate.Decoys ?? []).Concat(candidate.Team))
                {
                    used.Claim(member);
                }

                targeted.Add(candidate.Target);
                if (!_lukeTrialSending)
                {
                    covert++;
                }

                if (candidate.Kind == MissionKind.JediTraining)
                {
                    training = true;
                }
            }
        }

        // The Empire: Mon Mothma's abduction comes before every other mission.
        if (ai.IsEmpire)
        {
            HuntMothma(game, known, free, running, targeted, used, SendCovert);
        }

        if (ai.IsEmpire)
        {
            VaderAbduct(game, known, free, targeted, used, SendCovert);
        }

        if (ai.On(V7.JediPath))
        {
            LukeTrial(game, known, free, targeted, used, SendCovert);
        }

        // 1. Hold home: subdue every own system with an Uprising, home sector first.
        foreach (StarSystem? system in game.Systems
                     .Where(s => views[s].Owner == ai.Side && views[s].Uprising && !views[s].Destroyed)
                     .OrderBy(s => map.RingOf(s))
                     .ThenBy(s => s.Key))
        {
            if (free.Count == 0)
            {
                break;
            }

            Send(system, MissionKind.SubdueUprising);
        }

        // 1b. A major character's rescue, when worth it.
        // 1a. Recruitment first while characters are left to recruit, counted as the recruit count:
        // running recruitment missions never exceed what is left.
        // Under the neutral first rule only Mon Mothma recruits here, the others after the diplomacy.
        bool neutralFirst = ai.On(V7.NeutralFirst);
        MissionRecord? recruit = TypeOf(game, MissionKind.Recruitment);
        int waiting = recruit is null ? 0 : RecruitLeft(game) - running.Count(m => m.Kind == MissionKind.Recruitment);
        void Recruit(bool mothmaOnly)
        {
            if (recruit is null)
            {
                return;
            }

            var recruiters = free.Where(c => !mothmaOnly || c.Ref == Refs.Mothma)
                .OrderByDescending(c => c.Skills[SkillIndex.Leadership])
                .ThenBy(c => c.Key)
                .ToList();
            foreach (Character? character in recruiters)
            {
                if (waiting <= 0 || !ai.Desk.Room)
                {
                    break;
                }

                if (Missions.Location(character) is not StarSystem at
                    || MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, recruit.Common.Ref, [character], [], at) is not null
                    || LukeHeldBack(game, known, character, at))
                {
                    continue;
                }

                var command = new Command(CommandType.CreateMission, ai.Side)
                {
                    Targets = [(character, GroupMode.Object)],
                    ArgRef = at,
                    Fields = [0, 0, recruit.Common.Ref]
                };
                if (!ai.Desk.Issue(game, command, used))
                {
                    continue;
                }

                RecordEstimate(game, known, MissionKind.Recruitment, at, [character], -1, -1);
                free.Remove(character);
                waiting--;
            }
        }

        Recruit(neutralFirst);
        SendCovert(CovertCandidates(game, known, map, free, targeted, rescueOnly: true, used));

        // 1c. Espionage on the own high-value border systems (at most MaxWatches running; they count as scouting).
        int watches = running.Count(m => m.Kind == MissionKind.Espionage
                && m.TargetLocation is StarSystem { } watched
                && watched.Owner == ai.Side),
            sentWatches = 0;
        int scouting = running.Count(m => m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance
            && m.Team.Any(a => a is Character));
        foreach (StarSystem system in ai.Defences.WatchTargets(game, known))
        {
            if (watches >= MaxWatches || scouting + sentWatches >= MaxScouts || free.Count == 0 || !ai.Desk.Room)
            {
                break;
            }

            if (!Send(system, MissionKind.Espionage))
            {
                continue;
            }

            ai.Defences.MarkWatched(system, game.Day);
            watches++;
            sentWatches++;
        }

        // 2. Scout: systems never seen or not seen for ScoutAgainDays, home sector first, then by ring, nearest system
        // first. The scouting special forces take the unexplored ones by reconnaissance, the characters (at most
        // MaxScouts running) the explored ones by espionage (espionage refuses an unexplored system, reconnaissance
        // refuses characters).
        StarSystem? origin = map.Home is { } homeSector
            ? game.Systems.Where(s => s.Sector == homeSector).OrderBy(s => s.Key).First()
            : null;
        // The last scout: in the last-systems endgame, sooner and where the last Empire systems are likely first.
        bool lastSystems = (ai.Recorder is not null || ai.On(V7.LastScout)) && ai.Queries.LastSystems(game);
        bool lastScout = lastSystems && ai.On(V7.LastScout);
        List<StarSystem> unscouted = Unscouted(game, views, map, origin, lastScout);
        if (TypeOf(game, MissionKind.Reconnaissance) is { } recon)
        {
            foreach (StarSystem? system in unscouted.Where(s => !views[s].Explored || lastScout))
            {
                if (scoutUnits.Count == 0 || !ai.Desk.Room)
                {
                    // Measurement only (the first target the loop left).
                    ai.Recorder?.Probe?.Recon.Add((system, ai.Desk.Room ? "no free scouting unit" : "room"));
                    break;
                }
                if (targeted.Contains(system))
                {
                    ai.Recorder?.Probe?.Recon.Add((system, "running"));
                    continue;
                }
                Agent? unit = scoutUnits.FirstOrDefault(a => MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, recon.Common.Ref, [a], [], system) is null);
                if (unit is null
                    || !ai.Desk.Issue(
                        game,
                        new Command(CommandType.CreateMission, ai.Side)
                        {
                            Targets = [(unit, GroupMode.Object)],
                            ArgRef = system,
                            Fields = [0, 0, recon.Common.Ref]
                        },
                        used))
                {
                    ai.Recorder?.Probe?.Recon.Add((system, unit is null ? "no valid unit" : "refused"));
                    continue;
                }
                ai.Recorder?.Probe?.Recon.Add((system, "sent"));
                CountLastScout(system, views[system], lastSystems);
                scoutUnits.Remove(unit);
                targeted.Add(system);
            }
        }

        int scouts = running.Count(m => m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance
            && m.Team.Any(a => a is Character)) + sentWatches;
        var explored = unscouted.Where(s => views[s].Explored).ToList();
        for (int i = 0; i < explored.Count; i++)
        {
            StarSystem system = explored[i];
            if (scouts >= MaxScouts || free.Count == 0 || !ai.Desk.Room)
            {
                // Measurement only: the targets the loop gate left.
                if (ai.Recorder?.Probe is { } probe)
                {
                    foreach (StarSystem? rest in explored.Skip(i).Where(x => views[x].Owner != ai.Side))
                    {
                        probe.Espionage.Add(
                            (rest, !ai.Desk.Room ? "room" : scouts >= MaxScouts ? "maxscouts" : "no free character"));
                    }
                }

                break;
            }
            if (Send(system, MissionKind.Espionage))
            {
                scouts++;
            }
        }

        // 3. Strengthen: every own system below the safe share, highest value first, then the home sector's neutral
        // systems, lowest support for the side first. Under the support hold the fragile own systems come first.
        var own = game.Systems
            .Where(s => views[s].Owner == ai.Side && views[s].Populated && Share(s) < AiQueries.SafeShare)
            .OrderByDescending(s => ai.SystemValues.Values.GetValueOrDefault(s.Ref))
            .ThenBy(Share)
            .ThenBy(s => s.Key)
            .ToList();
        var homeNeutrals = game.Systems
            .Where(s => Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated)
            .OrderBy(Share)
            .ThenBy(s => s.Key)
            .ToList();
        List<StarSystem> fragileOwn = ai.On(V7.SupportHold) ? FragileSystems(game, known, views, Share) : [];
        void Strengthen(IEnumerable<StarSystem> list)
        {
            foreach (StarSystem? system in list)
            {
                if (free.Count == 0)
                {
                    // The later steps need free characters, or special forces.
                    break;
                }

                _fragileTarget = fragileOwn.Contains(system) ? system : null;
                Send(system, MissionKind.Diplomacy);
                _fragileTarget = null;
            }
        }
        IEnumerable<StarSystem> ownFirst = fragileOwn.Concat(own.Where(s => !fragileOwn.Contains(s)));
        // Under the neutral first rule the own systems wait until after the neutrals.
        if (!neutralFirst)
        {
            Strengthen(ownFirst.Concat(homeNeutrals));
        }

        // 4. Expand: neutral populated systems in the power base, then the frontier; lowest ring, then highest support
        // for the side (also the safe rim systems anywhere, and those first; then every other known neutral, so free
        // characters do not sit idle while neutrals beyond the frontier are left to the enemy).
        List<StarSystem> rimPlaces = ai.Queries.EnemyPlaces(game, known);
        bool RimSafeAt(StarSystem system) => ai.Queries.RimSafe(game, system, rimPlaces);
        IEnumerable<StarSystem> expand = game.Systems
            .Where(s => !Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated && !views[s].Destroyed);
        // The Empire, early on (the Alliance under the contested neutrals, with no day limit): a populated neutral near
        // a known enemy system, where the enemy's share is at most RaceShare and an own free character arrives no later
        // than from the nearest enemy system, comes first (two enemy successes there lock it).
        List<StarSystem> enemySystems = (ai.IsEmpire && game.Day < RaceDays) || ai.On(V7.ContestedNeutrals)
            ? game.Systems.Where(s => views[s].Owner == ai.Enemy && !views[s].Destroyed).ToList()
            : [];
        bool Race(StarSystem system)
        {
            if (enemySystems.Count == 0 || 100 - Share(system) > RaceShare || free.Count == 0)
            {
                return false;
            }

            int enemy = enemySystems.Min(e => Orders.TravelDays(game, e, system, 100));
            return enemy <= ReachDays
                && free.Min(c => Orders.TravelDays(
                    game, (StarSystem)Missions.Location(c)!, system, Orders.Speed(game, c))) <= enemy;
        }
        var races = expand.Where(Race).ToHashSet();
        var ordered = expand.OrderBy(s => races.Contains(s) ? 0 : 1)
            .ThenBy(s => RimSafeAt(s) ? 0 : 1)
            .ThenBy(s => map.PowerBase.Contains(s.Sector) ? 0 : map.Frontier.Contains(s.Sector) ? 1 : 2)
            .ThenBy(s => map.RingOf(s))
            .ThenByDescending(Share)
            .ThenBy(s => s.Key)
            .ToList();
        void Expand(IEnumerable<StarSystem> list)
        {
            foreach (StarSystem system in list)
            {
                if (free.Count == 0)
                {
                    // The later steps need free characters, or special forces.
                    break;
                }

                _raceTarget = races.Contains(system) ? system : null;
                Send(system, MissionKind.Diplomacy);
                _raceTarget = null;
            }
        }
        if (neutralFirst)
        {
            StrongDiplomatsFirst(game, known, [.. homeNeutrals.Concat(ordered)], targeted, free,
                target => Send(target, MissionKind.Diplomacy));
            Expand(homeNeutrals);
        }

        Expand(ordered.Where(races.Contains));
        Expand(ordered.Where(s => !races.Contains(s)));
        if (neutralFirst)
        {
            Strengthen(ownFirst.Where(s => OwnAtRisk(game, known, s)));
            Recruit(false);
        }

        // Covert missions worth running, highest worth first.
        if (covert < MaxCovert)
        {
            List<Covert> candidates =
                CovertCandidates(game, known, map, free, targeted, rescueOnly: false, used);
            if (JediTraining(game, free) is { } jedi)
            {
                candidates.Add(jedi);
            }

            List<Covert> ranked = Rank(candidates);
            SendCovert(ranked);
        }
        else if (ai.Recorder?.Probe is { } skipped)
        {
            // Measurement only.
            skipped.CovertSkipped = $"MaxCovert ({MaxCovert} covert missions running)";
        }

        // Under the neutral first rule the diplomats still idle take the frontier neutrals at a lower chance gate.
        if (neutralFirst)
        {
            _idleGate = true;
            Strengthen(ordered.Where(s => map.Frontier.Contains(s.Sector)));
            _idleGate = false;
        }

        // The enemy systems stay in view.
        ai.Hunt.HuntScouts(game, running, targeted, used);

        // The Empire: the idle Imperial Commandos left now run subdue missions, up to SubdueTeams one-commando missions
        // on each own system in uprising that still holds own troops, the nearest first. Their attempts rarely succeed,
        // but every subdue mission waiting at the system lowers the uprising incident roll, so the incidents mostly
        // stop killing the last troops there.
        if (ai.IsEmpire && TypeOf(game, MissionKind.SubdueUprising) is { } subdue)
        {
            var commandos = FreeSpecialForces(game, used)
                .Where(a => a.Type == Refs.ImperialCommandos && Missions.Location(a) is StarSystem)
                .ToList();
            foreach (StarSystem? system in game.Systems
                         .Where(s => s.Owner == ai.Side
                             && s.Uprising
                             && !s.Destroyed
                             && s.Contents.Any(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == ai.Side))
                         .OrderBy(s => s.Key))
            {
                int teams = running.Count(m => m.Kind == MissionKind.SubdueUprising && m.Objective == system);
                while (teams < SubdueTeams && commandos.Count > 0 && ai.Desk.Room)
                {
                    Agent commando = commandos.OrderBy(x => Orders.Distance((StarSystem)Missions.Location(x)!, system))
                        .ThenBy(x => x.Key)
                        .First();
                    commandos.Remove(commando);
                    if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, subdue.Common.Ref,
                            [commando], [], system) is not null)
                    {
                        continue;
                    }

                    var command = new Command(CommandType.CreateMission, ai.Side)
                    {
                        Targets = [(commando, GroupMode.Object)],
                        ArgRef = system,
                        Fields = [0, 0, subdue.Common.Ref]
                    };
                    if (ai.Desk.Issue(game, command, used))
                    {
                        teams++;
                    }
                }
            }
        }

        // The Empire, late in the game (LateGame): idle Noghri run abductions of Mon Mothma wherever the view last
        // placed her in a system, at any age and without the hunt gate (the mission's legs follow her real location),
        // at most MothmaTeams at once: the nearest Noghri leads, Noghri in the same system go along as decoys.
        if (ai.IsEmpire
            && ai.Queries.LateGame(game)
            && TypeOf(game, MissionKind.Abduction) is { } abduction
            && game.Characters.FirstOrDefault(c => c.Ref == MonMothma) is { } mothma
            && Knowledge.See(game, mothma, ai.Side)
                is { Captured: false, Destroyed: false, Location: StarSystem mothmaAt })
        {
            int teams = running.Count(m => m.Kind == MissionKind.Abduction && m.Objective == mothma);
            var noghri = FreeSpecialForces(game, used)
                .Where(a => a.Type == Refs.NoghriCommandos && Missions.Location(a) is StarSystem)
                .ToList();
            while (teams < MothmaTeams && noghri.Count > 0 && ai.Desk.Room)
            {
                Agent lead = noghri.OrderBy(a => Orders.Distance((StarSystem)Missions.Location(a)!, mothmaAt))
                    .ThenBy(a => a.Key)
                    .First();
                var decoys = noghri.Where(a => a != lead && Missions.Location(a) == Missions.Location(lead))
                    .OrderBy(a => a.Key)
                    .Take(MothmaDecoys)
                    .ToList();
                noghri.Remove(lead);
                if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, abduction.Common.Ref,
                        [lead], [.. decoys], mothma) is not null)
                {
                    continue;
                }

                var command = new Command(CommandType.CreateMission, ai.Side)
                {
                    Targets = [(lead, GroupMode.Object)],
                    ArgRef = mothma,
                    Fields = [0, 0, abduction.Common.Ref],
                    Decoys = [.. decoys.Cast<GameObject>()]
                };
                if (!ai.Desk.Issue(game, command, used))
                {
                    continue;
                }

                foreach (Agent? decoy in decoys)
                {
                    noghri.Remove(decoy);
                }

                teams++;
            }
        }

        // 5. Recruit: fewer than RecruitBelow free characters left and no recruitment running, then the one with the
        // most leadership, at its own system (not when nothing is left to recruit).
        if (free.Count is > 0 and < RecruitBelow
            && ai.Desk.Room
            && !running.Any(m => m.Kind == MissionKind.Recruitment)
            && RecruitLeft(game) > 0)
        {
            foreach (Character? character in free.OrderByDescending(c => c.Skills[SkillIndex.Leadership])
                         .ThenBy(c => c.Key)
                         .ToList())
            {
                if (TypeOf(game, MissionKind.Recruitment) is not { } type
                    || Missions.Location(character) is not StarSystem at)
                {
                    break;
                }

                if (MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, type.Common.Ref, [character], [], at) is not null)
                {
                    continue;
                }

                var command = new Command(CommandType.CreateMission, ai.Side)
                {
                    Targets = [(character, GroupMode.Object)],
                    ArgRef = at,
                    Fields = [0, 0, type.Common.Ref]
                };
                ai.Desk.Issue(game, command, used);
                break;
            }
        }
    }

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

    /// <summary>A special-force type's skill for a kind.</summary>
    static int SkillFor(SpecialForceRecord force, MissionKind kind) => kind switch
    {
        MissionKind.Espionage or MissionKind.Reconnaissance => (int)force.Skills.Espionage.Base,
        MissionKind.InciteUprising => (int)force.Skills.Leadership.Base,
        MissionKind.Sabotage => (int)(force.Skills.Espionage.Base + force.Skills.Combat.Base) / 2,
        _ => (int)force.Skills.Combat.Base,
    };
}
