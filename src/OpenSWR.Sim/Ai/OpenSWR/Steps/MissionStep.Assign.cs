using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The mission decision: the phases that send the free characters and special forces on missions, in priority order.
/// </summary>
internal sealed partial class MissionStep
{
    IEnumerable<Command> QueuedScouts(GameState game) =>
        ai.Outbox.Concat(game.Clock.PendingCommands).Where(c => c.Side == ai.Side
            && c.Type == CommandType.CreateMission
            && (MissionKind)Family.Of(c.Fields[2]) is MissionKind.Espionage or MissionKind.Reconnaissance);

    List<Mission> Running(GameState game) =>
        [.. game.Missions.Where(m => m.Owner == ai.Side && !m.Deleted && m.CompletionStatus == MissionCompletion.None)];

    // Attack planning runs before mission assignment. Count orders not yet dispatched by the clock.
    void IncludeQueuedScouts(MissionPlan plan)
    {
        foreach (Command command in QueuedScouts(plan.Game))
        {
            plan.Targeted.Add(command.ArgRef);
            if (command.Targets.Any(t => t.Target is Character))
            {
                plan.CharacterScouts++;
            }
            if ((MissionKind)Family.Of(command.Fields[2]) == MissionKind.Espionage)
            {
                plan.SentSpying++;
            }
        }
    }

    internal bool ScoutAssault(GameState game, Known known, Claims used, StarSystem target)
    {
        List<Mission> running = Running(game);
        if (QueuedScouts(game).Any(c => c.ArgRef == target)
            || running.Any(m => m.Objective == target && m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance))
        {
            return true;
        }

        EndPivots(game);
        ReserveForPivots(game, known, used);
        var plan = new MissionPlan(game, known, ai.Queries.Sectors(game), used, [], [], running, ai.Side);
        IncludeQueuedScouts(plan);
        if (plan.CharacterScouts < MaxScouts)
        {
            plan.Free.AddRange(game.Characters.Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key));
        }
        if (plan.Views[target].Explored && Send(plan, target, false, MissionKind.Espionage))
        {
            return true;
        }
        return TypeOf(game, MissionKind.Reconnaissance) is { } recon
            && ScoutUnits(game).FirstOrDefault(a => ai.Queries.FreeUnit(a, used)
                && ai.Queries.MissionValid(game, recon.Common.Ref, [a], [], target)) is { } unit
            && ai.Desk.Issue(game, OrderDesk.CreateMission(ai.Side, [unit], target, recon.Common.Ref), used);
    }

    /// <summary>
    /// The free characters go on missions in this priority order: hold home (subdue), scout (espionage, or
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
        _plannedAt.Clear();
        var free = game.Characters.Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList();
        var scoutUnits = ScoutUnits(game).Where(a => ai.Queries.FreeUnit(a, used)).ToList();
        List<Mission> running = Running(game);
        Recall(game, known, running, used);
        // Idle special forces alone can still go.
        if ((free.Count == 0 && scoutUnits.Count == 0 && !(FreeSpecialForces(game, used).Count > 0)) || !ai.Desk.Room)
        {
            return;
        }

        var plan = new MissionPlan(game, known, map, used, free, scoutUnits, running, ai.Side);
        if (game.Settings.Difficulty == 2)
        {
            IncludeQueuedScouts(plan);
        }
        // The Empire: Mon Mothma's abduction comes before every other mission, then Vader's abductions.
        if (ai.IsEmpire)
        {
            HuntMothma(game, known, free, running, plan.Targeted, used, candidates => SendCovert(plan, candidates));
            VaderAbduct(game, known, free, plan.Targeted, used, candidates => SendCovert(plan, candidates));
        }

        HoldHome(plan);
        RecruitFirst(plan);
        // 1b. A major character's rescue, when worth it.
        SendCovert(plan, CovertCandidates(game, known, map, free, plan.Targeted, rescueOnly: true, used));
        int sentWatches = Watch(plan);
        Scout(plan, sentWatches);
        Strengthen(plan);
        Expand(plan);
        SendCovertWorth(plan);
        // The enemy systems stay in view.
        ai.Hunt.HuntScouts(game, running, plan.Targeted, used);
        CommandoSubdue(plan);
        NoghriAbductMothma(plan);
        Recruit(plan);
    }

    /// <summary>
    /// The decoys of one espionage; null: not enough free special forces, the mission waits.
    /// </summary>
    List<GameObject>? SpyDecoys(MissionPlan plan, Agent agent, uint typeRef, StarSystem target)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        Claims used = plan.Used;
        Dictionary<StarSystem, Seen> views = plan.Views;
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
                (members, withDecoys) => ai.Queries.MissionValid(game, typeRef, members, withDecoys, target),
                out int shortBy) is not { } team)
        {
            _decoyShort += shortBy;
            return null;
        }
        if (_foiledTargets.ContainsKey(target.Ref))
        {
            ai.Recorder?.RetryRecords?.Add(new(game.Day, MissionKind.Espionage, target.Ref, team.Decoys.Count));
        }

        CountFewer(MissionKind.Espionage, target, [agent], team.Decoys.Count);
        return [.. team.Decoys];
    }

    /// <summary>
    /// One mission of kind (kinds tried in order) at the target with the best-suited free character it passes for; a
    /// race target takes the nearest character instead.
    /// </summary>
    bool Send(MissionPlan plan, StarSystem target, bool race, params MissionKind[] kinds)
    {
        GameState game = plan.Game;
        SectorMap map = plan.Map;
        List<Mission> running = plan.Running;
        HashSet<GameObject?> targeted = plan.Targeted;
        Dictionary<StarSystem, Seen> views = plan.Views;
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
            // The espionage budget and no repeat on a system seen within CoverDays unless a target is
            // planned there.
            if (kind == MissionKind.Espionage
                && views[target].Owner != ai.Side
                && EspionageBlock(game, target, running, plan.SentSpying, plan.SpyBudget ??= SpyBudget(game, map))
                    is { } block)
            {
                Spy(block);
                continue;
            }
            // Espionage by an idle special force the eligibility list offers, before a character.
            if (kind == MissionKind.Espionage && SendSpecialForceSpy(plan, target, type, Spy) is { } spySent)
            {
                return spySent;
            }

            if (SendCharacter(plan, target, race, kind, type, Spy) is { } sent)
            {
                return sent;
            }
        }
        Spy("no valid agent");
        return false;
    }

    /// <summary>
    /// Espionage at the target by the best free special force that is not a scouting unit: true when sent, false when
    /// the send must stop (a retry waits for decoys), null when none could go.
    /// </summary>
    bool? SendSpecialForceSpy(MissionPlan plan, StarSystem target, MissionRecord type, Action<string> spy)
    {
        GameState game = plan.Game;
        Claims used = plan.Used;
        List<Agent> allScouts = ScoutUnits(game);
        foreach (Agent? force in FreeSpecialForces(game, used)
                     .Where(a => !allScouts.Contains(a))
                     .OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Espionage))
                     .ThenBy(a => a.Key))
        {
            if (!ai.Queries.MissionValid(game, type.Common.Ref, [force], [], target))
            {
                continue;
            }
            // A retry at a foiled target goes only with decoys (else it waits).
            if (SpyDecoys(plan, force, type.Common.Ref, target) is not { } spyDecoys)
            {
                spy("retry waits");
                return false;
            }
            Command command =
                OrderDesk.CreateMission(ai.Side, [force], target, type.Common.Ref, spyDecoys);
            if (!ai.Desk.Issue(game, command, used))
            {
                continue;
            }

            RecordEstimate(game, plan.Known, MissionKind.Espionage, target, [force], -1, -1);
            plan.Targeted.Add(target);
            plan.SentNow.Add((MissionKind.Espionage, target));
            if (plan.Views[target].Owner != ai.Side)
            {
                plan.SentSpying++;
            }

            spy("sent");
            return true;
        }
        return null;
    }

    /// <summary>
    /// One mission of the kind at the target by the best-suited free character it passes for (a race target: the
    /// nearest): true when sent, false when the send must stop (no room, or a retry waits for decoys), null when no
    /// character could go.
    /// </summary>
    bool? SendCharacter(
        MissionPlan plan, StarSystem target, bool race, MissionKind kind, MissionRecord type, Action<string> spy)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        Dictionary<StarSystem, Seen> views = plan.Views;
        // A race target takes the nearest character whose chance passes (Palpatine, Luke and Mon Mothma stay out), so
        // it arrives first.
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

            bool chanced = kind is MissionKind.Diplomacy or MissionKind.SubdueUprising;
            int chance = chanced ? Chance(game, known, kind, character, target) : -1;
            if (chanced && chance < MinChance)
            {
                // Chance too low: a race target tries the next character; else the best-suited one is too low,
                // so the target is skipped.
                if (race)
                {
                    continue;
                }

                break;
            }
            if (!ai.Queries.MissionValid(game, type.Common.Ref, [character], [], target))
            {
                continue;
            }
            // A character spy takes a special-force decoy against a known detector; a retry needs decoys.
            List<GameObject>? decoys =
                kind == MissionKind.Espionage ? SpyDecoys(plan, character, type.Common.Ref, target) : [];
            if (decoys is null)
            {
                spy("retry waits");
                return false;
            }
            if (!ai.Desk.Issue(
                    game, OrderDesk.CreateMission(ai.Side, [character], target, type.Common.Ref, decoys), used))
            {
                continue;
            }

            if (kind == MissionKind.Espionage && views[target].Owner != ai.Side)
            {
                plan.SentSpying++;
            }

            if (kind == MissionKind.Espionage)
            {
                spy("sent");
            }

            RecordEstimate(
                game,
                known,
                kind,
                target,
                [character],
                chance,
                -1);
            if (race && ai.Recorder is { } recorder)
            {
                recorder.RaceDiplomacySent++;
            }

            free.Remove(character);
            plan.Targeted.Add(target);
            plan.SentNow.Add((kind, target));
            return true;
        }
        return null;
    }

    /// <summary>
    /// Sends the covert candidates in order while fewer than <see cref="MaxCovert"/> covert missions run and the day's
    /// budget lasts.
    /// </summary>
    void SendCovert(MissionPlan plan, IEnumerable<Covert> candidates)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        List<Mission> running = plan.Running;
        HashSet<GameObject?> targeted = plan.Targeted;
        List<(MissionKind Kind, GameObject Target)> sentNow = plan.SentNow;
        List<MissionKind> sentKinds = plan.SentKinds;
        foreach (Covert candidate in candidates)
        {
            if (plan.Covert >= MaxCovert || !ai.Desk.Room)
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
            // Sabotage and incite running at most MaxSabotage / MaxIncite.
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
            if ((candidate.Kind == MissionKind.JediTraining && plan.Training)
                || targeted.Contains(candidate.Target)
                || candidate.Team.Any(a => a is Character c ? !free.Contains(c) : used.Contains(a))
                || (candidate.Decoys ?? []).Any(used.Contains))
            {
                continue;
            }

            uint typeRef = TypeOf(game, candidate.Kind)!.Common.Ref;
            Command command =
                OrderDesk.CreateMission(ai.Side, candidate.Team, candidate.Target, typeRef, candidate.Decoys);
            if (!ai.Desk.Issue(game, command, used))
            {
                continue;
            }

            RecordCovertSent(game, known, candidate);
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
            sentNow.Add((candidate.Kind, candidate.Target));
            plan.Covert++;

            if (candidate.Kind == MissionKind.JediTraining)
            {
                plan.Training = true;
            }
        }
    }

    /// <summary>1. Hold home: subdue every own system with an Uprising, home sector first.</summary>
    void HoldHome(MissionPlan plan)
    {
        GameState game = plan.Game;
        SectorMap map = plan.Map;
        List<Character> free = plan.Free;
        Dictionary<StarSystem, Seen> views = plan.Views;
        foreach (StarSystem? system in game.Systems
                     .Where(s => views[s].Owner == ai.Side && views[s].Uprising && !views[s].Destroyed)
                     .OrderBy(s => map.RingOf(s))
                     .ThenBy(s => s.Key))
        {
            if (free.Count == 0)
            {
                break;
            }

            Send(plan, system, false, MissionKind.SubdueUprising);
        }
    }

    /// <summary>1a. Recruitment while characters are left to recruit.</summary>
    void RecruitFirst(MissionPlan plan)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        List<Mission> running = plan.Running;
        List<(MissionKind Kind, GameObject Target)> sentNow = plan.SentNow;
        // 1a. Recruitment first while characters are left to recruit, counted as the recruit count:
        // running recruitment missions never exceed what is left.
        MissionRecord? recruit = TypeOf(game, MissionKind.Recruitment);
        int waiting = recruit is null ? 0 : RecruitLeft(game) - running.Count(m => m.Kind == MissionKind.Recruitment);
        if (recruit is not null)
        {
            foreach (Character? character in ByLeadership(free))
            {
                if (waiting <= 0 || !ai.Desk.Room)
                {
                    break;
                }

                if (Missions.Location(character) is not StarSystem at
                    || !ai.Queries.MissionValid(game, recruit.Common.Ref, [character], [], at))
                {
                    continue;
                }

                if (!ai.Desk.Issue(game, OrderDesk.CreateMission(ai.Side, [character], at, recruit.Common.Ref), used))
                {
                    continue;
                }

                RecordEstimate(game, known, MissionKind.Recruitment, at, [character], -1, -1);
                free.Remove(character);
                sentNow.Add((MissionKind.Recruitment, at));
                waiting--;
            }
        }
    }

    /// <summary>1c. Espionage on the own high-value border systems; returns the watches sent.</summary>
    int Watch(MissionPlan plan)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        List<Character> free = plan.Free;
        List<Mission> running = plan.Running;
        // 1c. Espionage on the own high-value border systems (at most MaxWatches running; they count as scouting).
        int watches = running.Count(m => m.Kind == MissionKind.Espionage
                && m.TargetLocation is StarSystem { } watched
                && watched.Owner == ai.Side),
            sentWatches = 0;
        int scouting = plan.CharacterScouts;
        foreach (StarSystem system in ai.Defences.WatchTargets(game, known))
        {
            if (watches >= MaxWatches || scouting + sentWatches >= MaxScouts || free.Count == 0 || !ai.Desk.Room)
            {
                break;
            }

            if (!Send(plan, system, false, MissionKind.Espionage))
            {
                continue;
            }

            ai.Defences.MarkWatched(system, game.Day);
            watches++;
            sentWatches++;
        }

        return sentWatches;
    }

    /// <summary>2. Scout: reconnaissance by the scouting units, espionage by the characters.</summary>
    void Scout(MissionPlan plan, int sentWatches)
    {
        GameState game = plan.Game;
        SectorMap map = plan.Map;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        List<Agent> scoutUnits = plan.ScoutUnits;
        HashSet<GameObject?> targeted = plan.Targeted;
        Dictionary<StarSystem, Seen> views = plan.Views;
        // 2. Scout: systems never seen or not seen for ScoutAgainDays, home sector first, then by ring, nearest system
        // first. The scouting special forces take the unexplored ones by reconnaissance, the characters (at most
        // MaxScouts running) the explored ones by espionage (espionage refuses an unexplored system, reconnaissance
        // refuses characters).
        StarSystem? origin = map.Home is { } homeSector
            ? game.Systems.Where(s => s.Sector == homeSector).OrderBy(s => s.Key).First()
            : null;
        // The last scout: in the last-systems endgame, sooner and where the last Empire systems are likely first.
        bool lastScout = ai.IsAlliance && ai.Queries.LastSystems(game);
        // Measurement only: the endgame as the recorder counts it, with or without the last scout.
        bool lastSystems = ai.Recorder is not null && (lastScout || ai.Queries.LastSystems(game));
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
                Agent? unit =
                    scoutUnits.FirstOrDefault(a => ai.Queries.MissionValid(game, recon.Common.Ref, [a], [], system));
                if (unit is null
                    || !ai.Desk.Issue(game, OrderDesk.CreateMission(ai.Side, [unit], system, recon.Common.Ref), used))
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

        int scouts = plan.CharacterScouts + sentWatches;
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
            if (Send(plan, system, false, MissionKind.Espionage))
            {
                scouts++;
            }
        }
    }

    /// <summary>3. Strengthen: diplomacy on the weak own systems, then the home sector's neutrals.</summary>
    void Strengthen(MissionPlan plan)
    {
        GameState game = plan.Game;
        List<Character> free = plan.Free;
        Dictionary<StarSystem, Seen> views = plan.Views;
        // 3. Strengthen: every own system below the safe share, highest value first, then the home sector's neutral
        // systems, lowest support for the side first.
        var own = game.Systems
            .Where(s => views[s].Owner == ai.Side && views[s].Populated && plan.Share(s) < AiQueries.SafeShare)
            .OrderByDescending(s => ai.SystemValues.Values.GetValueOrDefault(s.Ref))
            .ThenBy(plan.Share)
            .ThenBy(s => s.Key)
            .ToList();
        var homeNeutrals = game.Systems
            .Where(s => plan.Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated)
            .OrderBy(plan.Share)
            .ThenBy(s => s.Key)
            .ToList();
        foreach (StarSystem system in own.Concat(homeNeutrals))
        {
            if (free.Count == 0)
            {
                // The later steps need free characters, or special forces.
                break;
            }

            Send(plan, system, false, MissionKind.Diplomacy);
        }
    }

    /// <summary>4. Expand: diplomacy on the neutral systems, the race targets first.</summary>
    void Expand(MissionPlan plan)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        SectorMap map = plan.Map;
        List<Character> free = plan.Free;
        Dictionary<StarSystem, Seen> views = plan.Views;
        // 4. Expand: neutral populated systems in the power base, then the frontier; lowest ring, then highest support
        // for the side (also the safe rim systems anywhere, and those first; then every other known neutral, so free
        // characters do not sit idle while neutrals beyond the frontier are left to the enemy).
        List<StarSystem> rimPlaces = ai.Queries.EnemyPlaces(game, known);
        bool RimSafeAt(StarSystem system) => ai.Queries.RimSafe(game, system, rimPlaces);
        IEnumerable<StarSystem> expand = game.Systems
            .Where(s => !plan.Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated && !views[s].Destroyed);
        // The Empire, early on: a populated neutral near a known enemy system, where the enemy's share is at most RaceShare and an own free character arrives no later
        // than from the nearest enemy system, comes first (two enemy successes there lock it).
        List<StarSystem> enemySystems = ai.IsEmpire && game.Day < RaceDays
            ? game.Systems.Where(s => views[s].Owner == ai.Enemy && !views[s].Destroyed).ToList()
            : [];
        bool Race(StarSystem system)
        {
            if (enemySystems.Count == 0 || 100 - plan.Share(system) > RaceShare || free.Count == 0)
            {
                return false;
            }

            int enemy = enemySystems.Min(e => Orders.TravelDays(game, e, system, ReachSpeed));
            return enemy <= ReachDays
                && free.Min(c => Orders.TravelDays(
                    game, (StarSystem)Missions.Location(c)!, system, Orders.Speed(game, c))) <= enemy;
        }
        var races = expand.Where(Race).ToHashSet();
        var ordered = expand.OrderBy(s => races.Contains(s) ? 0 : 1)
            .ThenBy(s => RimSafeAt(s) ? 0 : 1)
            .ThenBy(s => map.PowerBase.Contains(s.Sector) ? 0 : map.Frontier.Contains(s.Sector) ? 1 : 2)
            .ThenBy(s => map.RingOf(s))
            .ThenByDescending(plan.Share)
            .ThenBy(s => s.Key)
            .ToList();
        void SendDiplomats(IEnumerable<StarSystem> list)
        {
            foreach (StarSystem system in list)
            {
                if (free.Count == 0)
                {
                    // The later steps need free characters, or special forces.
                    break;
                }

                Send(plan, system, races.Contains(system), MissionKind.Diplomacy);
            }
        }
        SendDiplomats(ordered.Where(races.Contains));
        SendDiplomats(ordered.Where(s => !races.Contains(s)));
    }

    /// <summary>The covert missions worth running, highest worth first.</summary>
    void SendCovertWorth(MissionPlan plan)
    {
        GameState game = plan.Game;
        Known known = plan.Known;
        SectorMap map = plan.Map;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        HashSet<GameObject?> targeted = plan.Targeted;
        // Covert missions worth running, highest worth first.
        if (plan.Covert < MaxCovert)
        {
            List<Covert> candidates =
                CovertCandidates(game, known, map, free, targeted, rescueOnly: false, used);
            if (JediTraining(game, free) is { } jedi)
            {
                candidates.Add(jedi);
            }

            List<Covert> ranked = Rank(candidates);
            SendCovert(plan, ranked);
        }
        else if (ai.Recorder?.Probe is { } skipped)
        {
            // Measurement only.
            skipped.CovertSkipped = $"MaxCovert ({MaxCovert} covert missions running)";
        }
    }

    /// <summary>The Empire: subdue missions by the idle Imperial Commandos on the own systems in uprising.</summary>
    void CommandoSubdue(MissionPlan plan)
    {
        GameState game = plan.Game;
        Claims used = plan.Used;
        List<Mission> running = plan.Running;
        List<(MissionKind Kind, GameObject Target)> sentNow = plan.SentNow;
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
                int teams = running.Count(m => m.Kind == MissionKind.SubdueUprising && m.Objective == system)
                    + sentNow.Count(s => s.Kind == MissionKind.SubdueUprising && s.Target == system);
                while (teams < SubdueTeams && commandos.Count > 0 && ai.Desk.Room)
                {
                    Agent commando = commandos.OrderBy(x => Orders.Distance((StarSystem)Missions.Location(x)!, system))
                        .ThenBy(x => x.Key)
                        .First();
                    commandos.Remove(commando);
                    if (!ai.Queries.MissionValid(game, subdue.Common.Ref, [commando], [], system))
                    {
                        continue;
                    }

                    if (ai.Desk.Issue(
                            game, OrderDesk.CreateMission(ai.Side, [commando], system, subdue.Common.Ref), used))
                    {
                        teams++;
                    }
                }
            }
        }
    }

    /// <summary>The Empire, late in the game: abductions of Mon Mothma by the idle Noghri.</summary>
    void NoghriAbductMothma(MissionPlan plan)
    {
        GameState game = plan.Game;
        Claims used = plan.Used;
        List<Mission> running = plan.Running;
        List<(MissionKind Kind, GameObject Target)> sentNow = plan.SentNow;
        // The Empire, late in the game (LateGame): idle Noghri run abductions of Mon Mothma wherever the view last
        // placed her in a system, at any age and without the hunt gate (the mission's legs follow her real location),
        // at most MothmaTeams at once: the nearest Noghri leads, Noghri in the same system go along as decoys.
        if (ai.IsEmpire
            && ai.Queries.LateGame(game)
            && TypeOf(game, MissionKind.Abduction) is { } abduction
            && game.Characters.FirstOrDefault(c => c.Ref == Refs.Mothma) is { } mothma
            && Knowledge.See(game, mothma, ai.Side)
                is { Captured: false, Destroyed: false, Location: StarSystem mothmaAt })
        {
            int teams = running.Count(m => m.Kind == MissionKind.Abduction && m.Objective == mothma)
                + sentNow.Count(s => s.Kind == MissionKind.Abduction && s.Target == mothma);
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
                if (!ai.Queries.MissionValid(game, abduction.Common.Ref, [lead], decoys, mothma))
                {
                    continue;
                }

                if (!ai.Desk.Issue(
                        game, OrderDesk.CreateMission(ai.Side, [lead], mothma, abduction.Common.Ref, decoys), used))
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
    }

    /// <summary>Recruiters in the order they go: the most leadership first, then key order.</summary>
    static List<Character> ByLeadership(List<Character> free) =>
        [.. free.OrderByDescending(c => c.Skills[SkillIndex.Leadership]).ThenBy(c => c.Key)];

    /// <summary>5. Recruit: the free character with the most leadership, when few are left.</summary>
    void Recruit(MissionPlan plan)
    {
        GameState game = plan.Game;
        Claims used = plan.Used;
        List<Character> free = plan.Free;
        List<Mission> running = plan.Running;
        List<(MissionKind Kind, GameObject Target)> sentNow = plan.SentNow;
        // 5. Recruit: fewer than RecruitBelow free characters left and no recruitment running, then the one with the
        // most leadership, at its own system (not when nothing is left to recruit).
        if (free.Count is > 0 and < RecruitBelow
            && ai.Desk.Room
            && !running.Any(m => m.Kind == MissionKind.Recruitment)
            && !sentNow.Any(s => s.Kind == MissionKind.Recruitment)
            && RecruitLeft(game) > 0)
        {
            foreach (Character? character in ByLeadership(free))
            {
                if (TypeOf(game, MissionKind.Recruitment) is not { } type
                    || Missions.Location(character) is not StarSystem at)
                {
                    break;
                }

                if (!ai.Queries.MissionValid(game, type.Common.Ref, [character], [], at))
                {
                    continue;
                }

                ai.Desk.Issue(game, OrderDesk.CreateMission(ai.Side, [character], at, type.Common.Ref), used);
                break;
            }
        }
    }

    /// <summary>
    /// One mission decision's lists: the free characters and scouting units, the running missions, the targets taken,
    /// the missions sent now, the side's view of every system, and the counts the sends keep.
    /// </summary>
    sealed class MissionPlan(
        GameState game,
        Known known,
        SectorMap map,
        Claims used,
        List<Character> free,
        List<Agent> scoutUnits,
        List<Mission> running,
        Owner side)
    {
        public GameState Game { get; } = game;
        public Known Known { get; } = known;
        public SectorMap Map { get; } = map;
        public Claims Used { get; } = used;
        public List<Character> Free { get; } = free;
        public List<Agent> ScoutUnits { get; } = scoutUnits;
        public List<Mission> Running { get; } = running;

        /// <summary>The targets of the running missions and of those sent now.</summary>
        public HashSet<GameObject?> Targeted { get; } =
            running.Select(m => m.Objective).Where(o => o is not null).ToHashSet();

        /// <summary>The missions sent this decision; the running list holds only the ones sent before.</summary>
        public List<(MissionKind Kind, GameObject Target)> SentNow { get; } = [];

        /// <summary>The side's view of every system.</summary>
        public Dictionary<StarSystem, Seen> Views { get; } =
            game.Systems.ToDictionary(s => s, s => Knowledge.See(game, s, side));

        /// <summary>Espionage missions sent now at systems the side does not own.</summary>
        public int SentSpying { get; set; }
        /// <summary>Character scouts already running or ordered before regular assignment.</summary>
        public int CharacterScouts { get; set; } = running.Count(m =>
            m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance && m.Team.Any(a => a is Character));

        /// <summary>The espionage budget, worked out on first use.</summary>
        public int? SpyBudget { get; set; }

        /// <summary>Covert missions running or sent now.</summary>
        public int Covert { get; set; } = running.Count(m => CovertKinds.Contains(m.Kind));

        /// <summary>A Jedi training runs or was sent now.</summary>
        public bool Training { get; set; } = running.Any(m => m.Kind == MissionKind.JediTraining);

        /// <summary>The covert kinds sent now.</summary>
        public List<MissionKind> SentKinds { get; } = [];

        /// <summary>The side's support share at a system, from its view.</summary>
        public int Share(StarSystem system) =>
            side == Owner.Alliance ? Views[system].Support : 100 - Views[system].Support;

        /// <summary>The system lies in the home sector.</summary>
        public bool Home(StarSystem system) => system.Sector == Map.Home;
    }
}
