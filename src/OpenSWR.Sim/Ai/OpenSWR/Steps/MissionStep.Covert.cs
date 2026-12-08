using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The covert missions: team growth, the known detectors at a target, the attempt chance, the candidates.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>
    /// The greedy team: from <paramref name="first"/>, repeatedly add the member of
    /// <paramref name="pool"/> - a further agent, or a special force as a decoy (only with a known detecting unit) -
    /// whose addition raises <see cref="TeamWorth"/> most; stop when none raises it. <paramref name="valid"/> checks a
    /// team (eligibility).
    /// </summary>
    internal (List<Agent> Team, List<Agent> Decoys, double Worth) GrowTeam(
        GameState game,
        Known known,
        MissionKind kind,
        GameObject target,
        int value,
        CovertKnown covertKnown,
        double? cap,
        Agent first,
        IReadOnlyList<Agent> pool,
        Func<List<Agent>, List<Agent>, bool> valid)
    {
        var team = new List<Agent> { first };
        var decoys = new List<Agent>();
        var attempts = new Dictionary<Agent, int>();
        var losses = new Dictionary<Agent, double>();
        double Loss(Agent agent) =>
            losses.TryGetValue(agent, out double loss) ? loss : losses[agent] = MemberLoss(game, agent, covertKnown);
        double WorthOf(List<Agent> members, List<Agent> withDecoys) => TeamWorth(
            game,
            members,
            [.. members.Select(a => attempts.TryGetValue(a, out int attempt)
                ? attempt
                : attempts[a] = Attempt(game, known, kind, a, target))],
            value,
            covertKnown,
            withDecoys,
            cap,
            Loss);
        double worth = WorthOf(team, decoys);
        int max = TeamCap(kind, target);
        var rejected = new HashSet<(Agent, bool)>();
        while (team.Count + decoys.Count < max)
        {
            (List<Agent> Team, List<Agent> Decoys, Agent Member, bool Decoy, double Worth)? best = null;
            foreach (Agent? candidate in pool.Where(a => !team.Contains(a) && !decoys.Contains(a)))
            {
                bool force = Family.IsSpecialForce(candidate.Type);
                foreach (bool decoy in force && covertKnown.Count > 0 ? new[] { false, true } : [false])
                {
                    if (rejected.Contains((candidate, decoy)))
                    {
                        continue;
                    }
                    // Mixed teams: with a named character in the team every special force is a decoy, only characters
                    // are agents.
                    List<Agent> members;
                    List<Agent> withDecoys;
                    if (decoy)
                    {
                        (members, withDecoys) = (team, [.. decoys, candidate]);
                    }
                    else if (force && team.Any(x => x is Character))
                    {
                        continue;
                    }
                    else if (!force && team.Any(x => Family.IsSpecialForce(x.Type)))
                    {
                        (members, withDecoys) = (
                            [.. team.Where(x => x is Character), candidate],
                            [.. decoys, .. team.Where(x => Family.IsSpecialForce(x.Type))]);
                    }
                    else
                    {
                        (members, withDecoys) = ([.. team, candidate], decoys);
                    }

                    double candidateWorth = WorthOf(members, withDecoys);
                    // A member joins when its gain is at least MinJoinGain of the target's value.
                    if (candidateWorth > worth
                        && candidateWorth - worth >= MinJoinGain * value
                        && candidateWorth > (best?.Worth ?? double.MinValue))
                    {
                        best = (members, withDecoys, candidate, decoy, candidateWorth);
                    }
                }
            }
            if (best is not { } add)
            {
                break;
            }

            if (!valid(add.Team, add.Decoys))
            {
                rejected.Add((add.Member, add.Decoy));
                continue;
            }
            (team, decoys, worth) = (add.Team, add.Decoys, add.Worth);
        }
        return (team, decoys, worth);
    }

    /// <summary>
    /// The single agent of a covert candidate: the first of the 3 best-suited characters (by the kind's skill) that
    /// passes the stricter gate, has worth above 0 and is valid; and the same among <paramref name="forces"/>: the
    /// special force is chosen when its worth is at least the character's. Null: none.
    /// </summary>
    internal Covert? FirstAgent(
        GameState game,
        Known known,
        MissionKind kind,
        GameObject target,
        int value,
        CovertKnown covertKnown,
        double? cap,
        IEnumerable<Agent> characters,
        IEnumerable<Agent> forces,
        Func<List<Agent>, bool> valid)
    {
        Covert? Try(Agent agent)
        {
            List<Agent> team = [agent];
            int attempt = Attempt(game, known, kind, agent, target);
            double success = Math.Min(Success(game, team, attempt, covertKnown), cap ?? 1);
            if (success < MinSuccess(kind, target))
            {
                // The stricter gate.
                return null;
            }

            double worth = Worth(game, kind, team, attempt, value, covertKnown, cap: cap);
            if (worth <= 0 || !valid(team))
            {
                return null;
            }

            return new(kind, target, team, worth, success);
        }
        Covert? First(IEnumerable<Agent> agents)
        {
            foreach (Agent? candidate in agents.OrderByDescending(a => CovertSkill(game, kind, a))
                         .ThenBy(a => a.Key)
                         .Take(3))
            {
                if (Try(candidate) is { } covert)
                {
                    return covert;
                }
            }

            return null;
        }
        Covert? best = First(characters);
        if (First(forces) is { } force && (best is null || force.Worth >= best.Value.Worth))
        {
            best = force;
        }

        return best;
    }

    /// <summary>Own special forces (Existing; on a mission or under construction too), a new list each call.</summary>
    internal List<Agent> SpecialForces(GameState game) => ai.ListsFor(game) is { } lists
        ? [.. lists.SpecialForces ??= FindSpecialForces(game)]
        : FindSpecialForces(game);

    List<Agent> FindSpecialForces(GameState game)
    {
        var forces = new List<Agent>();
        foreach (GameObject o in game.Created)
        {
            if (Family.IsSpecialForce(o.Type) && o is Agent a && a.Owner == ai.Side && a.Existing)
            {
                forces.Add(a);
            }
        }

        return KeyOrder.Sorted(forces, a => a.Key);
    }

    /// <summary>Own scouting units (Existing; on a mission or under construction too), a new list each call.</summary>
    List<Agent> ScoutUnits(GameState game) => ai.ListsFor(game) is { } lists
        ? [.. lists.ScoutUnits ??= FindScoutUnits(game)]
        : FindScoutUnits(game);

    List<Agent> FindScoutUnits(GameState game)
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

    /// <summary>Own special forces free for a mission now (<see cref="AiQueries.FreeUnit"/>).</summary>
    internal List<Agent> FreeSpecialForces(GameState game, Claims used) =>
        [.. SpecialForces(game).Where(a => ai.Queries.FreeUnit(a, used))];

    /// <summary>
    /// The known pools at a system for an objective, from the side's views, Usable units only:
    /// - phase 7 (`A`): with an enemy fleet there (`F`) and no own Usable ion cannon (the first ion cannon type,
    ///   `C`): the enemy fleets' capital ships and their fighters;
    /// - phase 9: an objective that is the system or sits directly in it (`T`): the system's own troops when the enemy
    ///   owns it (`O`; no fighters); else, with `F`: the fleets' capital ships and fighters again.
    /// Defenders: the commander of the unit's kind (the admiral for ships, the commander for fighters, the general for
    /// troops) aboard the fleet's ships, else directly in the system, only if the views show it live. A stale system
    /// takes <paramref name="median"/>'s pools (none without one).
    /// </summary>
    internal CovertKnown KnownAt(
        GameState game, Known known, StarSystem system, bool objectiveInSystem, StarSystem? median) =>
        (ai.Memory.Stale(game, system)
            ? median is null || median == system
                ? CovertKnown.None
                : Pools(game, known, median, objectiveInSystem)
            : Pools(game, known, system, objectiveInSystem))
        with
        { MinFoil = ai.Memory.FoilMark(system, game.Day) };

    /// <summary>The pools of <see cref="KnownAt"/> at a system the side has seen (no foil mark).</summary>
    CovertKnown Pools(GameState game, Known known, StarSystem system, bool objectiveInSystem)
    {
        IReadOnlyList<ViewObject> here = known.Contents(system);
        bool owned = Knowledge.See(game, system, ai.Side).Owner == ai.Enemy;
        bool cannon = here.Any(v => v.Owner == ai.Side && v.Usable && v.Object.Type == Refs.IonCannonType);
        var commanders = here.Where(v => v.Object is Character && ScreenViews.Sees(v.Object, ai.Side))
            .Select(v => (Character)v.Object)
            .Where(c => c.Owner == ai.Enemy)
            .ToList();
        Detector Unit(GameObject unit, int kind, IEnumerable<Character> aboard)
        {
            Character? commander = aboard.Concat(owned ? commanders : []).FirstOrDefault(x => x.CommandKind == kind);
            return new(
                Detection(game, unit.Type),
                commander is null ? 0 : Missions.Enhanced(game, commander, SkillIndex.Espionage),
                commander is null ? 0 : Missions.Enhanced(game, commander, SkillIndex.Combat));
        }
        var fleet = new List<Detector>();
        foreach (ViewObject fleetView in here.Where(v => v.Object is Fleet && v.Owner == ai.Enemy && v.Usable))
        {
            var ships = known.Contents(fleetView.Object)
                .Where(v => Family.IsCapitalShip(v.Object.Type) && v.Usable)
                .ToList();
            var aboard = ships.SelectMany(x => known.Contents(x.Object))
                .Where(v => v.Object is Character && ScreenViews.Sees(v.Object, ai.Side))
                .Select(v => (Character)v.Object)
                .ToList();
            foreach (ViewObject ship in ships)
            {
                fleet.Add(Unit(ship.Object, CommandKind.Admiral, aboard) with { Fleet = true });
                fleet.AddRange(known.Contents(ship.Object)
                    .Where(v => Family.IsFighter(v.Object.Type) && v.Usable)
                    .Select(v => Unit(v.Object, CommandKind.Commander, aboard) with { Fleet = true }));
            }
        }
        List<Detector> phase7 = fleet.Count > 0 && !cannon ? fleet : [];
        List<Detector> phase9 = objectiveInSystem
            ? owned
                ? [.. here.Where(v => v.Owner == ai.Enemy && v.Usable && v.In(Families.Troop, Families.CapitalShip))
                    .Select(v => Unit(v.Object, CommandKind.General, []))]
                : []
            : fleet;
        return new(phase7, phase9);
    }

    /// <summary>
    /// The median known enemy system of this decision by the size of its known pools (seen within
    /// <see cref="ScoutAgainDays"/>), for stale targets.
    /// </summary>
    internal StarSystem? MedianSystem(GameState game, Known known)
    {
        // Worked out once per decision: the views and the seen days do not change while the missions are assigned.
        DecisionLists? lists = ai.ListsFor(game);
        if (lists is not null
            && _median is { } cached
            && ReferenceEquals(cached.Lists, lists)
            && ReferenceEquals(cached.Known, known))
        {
            return cached.Median;
        }

        var ranked = ai.Queries.EnemySystems(game)
            .Where(s => !ai.Memory.Stale(game, s))
            .Select(s => (s, Pools(game, known, s, true).Count))
            .OrderBy(x => x.Count)
            .ThenBy(x => x.s.Key)
            .ToList();
        StarSystem? median = ranked.Count == 0 ? null : ranked[ranked.Count / 2].s;
        _median = lists is null ? null : (lists, known, median);
        return median;
    }

    /// <summary>The median system of the decision in progress, with the lists and view it was worked out for.</summary>
    (DecisionLists Lists, Known Known, StarSystem? Median)? _median;

    /// <summary>
    /// The success rule's p for one member at the target, from the side's knowledge (enemy skills: live values, else
    /// the definition's).
    /// </summary>
    internal int Attempt(GameState game, Known known, MissionKind kind, Agent agent, GameObject target)
    {
        int AgentSkill(int skill) => Missions.Enhanced(game, agent, skill);
        int Lookup(string table, int key) => Missions.Table(game, table, key) ?? 0;
        int Combat(Character character) => ScreenViews.Sees(character, ai.Side)
            ? Missions.Enhanced(game, character, SkillIndex.Combat)
            : (int)character.Definition.Skills.Combat.Base;
        (int opp, int st) = target is StarSystem system ? Opposition(game, known, system) : (0, 0);
        return kind switch
        {
            MissionKind.InciteUprising => Lookup("INCTMSTB", AgentSkill(SkillIndex.Leadership) - opp - st),
            MissionKind.Rescue => Lookup("RESCMSTB", AgentSkill(SkillIndex.Combat)),
            MissionKind.Abduction when target is Character victim =>
                Lookup("ABDCMSTB", AgentSkill(SkillIndex.Combat) - Combat(victim)),
            MissionKind.Assassination when target is Character victim =>
                Lookup("ASSNMSTB", AgentSkill(SkillIndex.Combat) - Combat(victim)),
            MissionKind.Sabotage =>
                Lookup("SBTGMSTB", (AgentSkill(SkillIndex.Espionage) + AgentSkill(SkillIndex.Combat)) / 2),
            _ => 0,
        };
    }

    /// <summary>A rescue of a major character (the rescue-only pass runs these first).</summary>
    static bool MajorRescue(Covert candidate) => candidate.Kind == MissionKind.Rescue
        && Family.Of(candidate.Target.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;

    /// <summary>
    /// The covert candidates with worth above 0, highest first. Per target
    /// the best-suited free character (by the type's skill) for whom the eligibility list offers the type there.
    /// <paramref name="rescueOnly"/>: only rescues of major characters (they go right after "hold home").
    /// </summary>
    internal List<Covert> CovertCandidates(
        GameState game,
        Known known,
        SectorMap map,
        List<Character> free,
        ISet<GameObject?> targeted,
        bool rescueOnly,
        Claims? usedAgents = null)
    {
        var result = new List<Covert>();
        // The idle own special forces (agents and decoys); one candidate each.
        List<Agent> freeForces = FreeSpecialForces(game, usedAgents ?? new Claims());
        var reserved = new HashSet<Agent>();
        var pending = new List<(int Index, int Value, CovertKnown Known, double? Cap, uint Type, GameObject Target)>();
        var usedNow = new HashSet<Agent>();
        // Grows the pending teams, best single-agent worth first (members are not taken from a better mission).
        void GrowPending()
        {
            foreach ((int index, int value, CovertKnown? covertKnown, double? cap, uint typeRef, GameObject? target)
                     in pending.OrderByDescending(x => result[x.Index].Worth).ThenBy(x => x.Index))
            {
                Covert chosen = result[index];
                if (chosen.Team.Any(a => a is Character c ? usedNow.Contains(c) : false))
                {
                    // Its agent went to a better mission.
                    result[index] = chosen with { Worth = double.NegativeInfinity };
                    continue;
                }
                var pool = free.Cast<Agent>()
                    .Concat(freeForces)
                    .Where(a => !reserved.Contains(a) && !usedNow.Contains(a) && !chosen.Team.Contains(a)
                        && (!_reserved.TryGetValue(a, out uint pivot) || pivot == target.Ref))
                    .Distinct()
                    .ToList();
                (List<Agent>? team, List<Agent>? decoys, double worth) = GrowTeam(
                    game,
                    known,
                    chosen.Kind,
                    target,
                    value,
                    covertKnown,
                    cap,
                    chosen.Team[0],
                    pool,
                    (members, withDecoys) => MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, typeRef, members, withDecoys, target) is null);
                // Character agents take special-force decoys against a known detector; a retry needs decoys
                // (rules 7, 4).
                IEnumerable<Agent> left = pool.Where(a => !team.Contains(a) && !decoys.Contains(a));
                if (AgentDecoys(
                        game,
                        chosen.Kind,
                        target,
                        covertKnown,
                        team,
                        decoys,
                        left,
                        (members, withDecoys) => MissionEligibility.Validate(
                            game, CommandType.CreateMission, ai.Side, typeRef, members, withDecoys, target) is null,
                        out int shortBy,
                        known,
                        value,
                        cap) is not { } agents)
                {
                    // A major character's rescue is the rescue-only pass's: the full pass meets it again.
                    if (rescueOnly || !MajorRescue(chosen))
                    {
                        _decoyShort += shortBy;
                    }

                    // Waits for decoys.
                    result[index] = chosen with { Worth = double.NegativeInfinity };
                    continue;
                }
                (team, decoys) = agents;
                worth = TeamWorth(
                    game,
                    team,
                    [.. team.Select(a => Attempt(game, known, chosen.Kind, a, target))],
                    value,
                    covertKnown,
                    decoys,
                    cap);
                chosen = chosen with
                {
                    Success = TeamSuccess(game, known, chosen.Kind, target, team, decoys, covertKnown, cap)
                };
                result[index] = chosen with { Team = team, Decoys = decoys, Worth = worth };
                foreach (Agent? member in team.Concat(decoys))
                {
                    usedNow.Add(member);
                }
            }
            pending.Clear();
        }
        if (free.Count == 0 && freeForces.Count == 0)
        {
            return result;
        }

        IReadOnlyList<StarSystem> enemySystems = ai.Queries.EnemySystems(game);
        // Stale targets take its pools; the foil is computed per candidate team.
        StarSystem? median = MedianSystem(game, known);
        // The board does not change during the mission step.
        HashSet<StarSystem> attackTargets = [.. ai.Board.Targets()];
        bool Important(StarSystem system) => attackTargets.Contains(system)
            || map.PowerBase.Contains(system.Sector)
            || map.Frontier.Contains(system.Sector);

        void Consider(MissionKind kind, GameObject target, StarSystem at, int value)
        {
            // Measurement only.
            void Note(string outcome) => ai.Recorder?.Probe?.Considered.Add((kind, target, outcome));
            if (targeted.Contains(target)
                || value <= 0
                || TypeOf(game, kind) is not { } type
                || ai.Memory.Paused(kind, game.Day))
            {
                Note(targeted.Contains(target) ? "own mission running"
                    : ai.Memory.Paused(kind, game.Day) ? "kind paused"
                    : "no value or type");
                return;
            }
            if (ai.Memory.Foiled.TryGetValue((kind, target.Ref), out int foiled)
                && game.Day - foiled < CovertMemory.CovertRetryDays)
            {
                Note("foiled within CovertRetryDays");
                return;
            }
            // T: the objective is the system or sits directly in it (its view parent).
            CovertKnown covertKnown = KnownAt(
                game,
                known,
                at,
                target is StarSystem || Knowledge.ViewParent(game, target, ai.Side) is StarSystem,
                median);
            // Assumed detectors on enemy-held systems.
            covertKnown = Assume(game, known, at, covertKnown, median);
            // The observed success rate caps the chance.
            double? cap = ExperienceKinds.Contains(kind) ? ai.Memory.ObservedRate(kind) : null;
            bool teams = TeamKinds.Contains(kind);
            List<Agent> forces = teams ? freeForces.Where(a => !reserved.Contains(a)).ToList() : [];
            bool Fits(List<Agent> team) =>
                MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [], target) is null;
            Covert? best = FirstAgent(game, known, kind, target, value, covertKnown, cap, free, forces, Fits);
            // Then decoys and further agents while they raise the worth.
            if (teams)
            {
                if (best is { } single && Family.IsSpecialForce(single.Team[0].Type))
                {
                    reserved.Add(single.Team[0]);
                }
                // The greedy team grows after every candidate is known, in worth order.
                if (best is not null)
                {
                    pending.Add((result.Count, value, covertKnown, cap, type.Common.Ref, target));
                }
            }
            if (best is { } pick)
            {
                result.Add(pick);
            }

            Note(best is null ? "no agent passed the gate or worth" : "candidate");
        }

        // Rescue: own characters the side's views show captured and arrived (not Enroute) at a system.
        foreach (Character? character in game.Characters
                     .Where(c => Finders.DefinitionSide(c) == ai.Side)
                     .OrderBy(c => c.Key))
        {
            if (Knowledge.See(game, character, ai.Side)
                    is { Captured: true, Destroyed: false, Enroute: false, Location: StarSystem at }
                && (!rescueOnly
                    || Family.Of(character.Type) is >= Families.MajorCharacter and < Families.MinorCharacter))
            {
                Consider(MissionKind.Rescue, character, at, CharacterValue(character, live: true));
            }
        }

        if (rescueOnly)
        {
            GrowPending();
            return Rank(result.Where(x => !double.IsNegativeInfinity(x.Worth)));
        }

        // Abduction / assassination: enemy characters the views show at a system.
        foreach (Character? character in game.Characters.OrderBy(c => c.Key))
        {
            if (Knowledge.See(game, character, ai.Side)
                    is { Owner: var owner, Captured: false, Destroyed: false, Location: StarSystem at }
                && owner == ai.Enemy)
            {
                int value = CharacterValue(character, ScreenViews.Sees(character, ai.Side));
                Consider(MissionKind.Abduction, character, at, value + 10);
                Consider(MissionKind.Assassination, character, at, value);
            }
        }
        // Sabotage: per known enemy system the most valuable unit or facility its views show (stale systems: contents
        // unknown).
        foreach (StarSystem? system in enemySystems.Where(s => !ai.Memory.Stale(game, s)).OrderBy(s => s.Key))
        {
            int Score(GameObject unit) =>
                (Family.Of(unit.Type) is >= Families.Headquarters and < Families.MajorCharacter
                    ? game.MaintenanceCost(unit.Type) * 5
                    : known.Value(unit.Type))
                * (Important(system) ? 2 : 1);
            IEnumerable<GameObject> units = known.Contents(system)
                .Where(v => v.Owner == ai.Enemy
                    && v.Completed
                    && Family.Of(v.Object.Type) is >= Families.Troop and < Families.MajorCharacter
                    && !DeathStar.IsDeathStar(v.Object.Type))
                .Select(v => v.Object)
                .Concat(known.Contents(system)
                    .Where(v => v.Owner == ai.Enemy && v.Object is Fleet)
                    .SelectMany(fleetView => known.Contents(fleetView.Object))
                    .Where(v => v.Completed
                        && Family.IsCapitalShip(v.Object.Type)
                        && !DeathStar.IsDeathStar(v.Object.Type))
                    .Select(v => v.Object));
            if (units.OrderByDescending(Score).ThenBy(o => o.Key).FirstOrDefault() is { } best)
            {
                Consider(MissionKind.Sabotage, best, system, Score(best));
            }
        }
        // Incite: enemy systems where the views show the enemy's support share below 50.
        foreach (StarSystem? system in enemySystems.OrderBy(s => s.Key))
        {
            if (Knowledge.See(game, system, ai.Side) is { Populated: true } view
                && (ai.Side == Owner.Alliance ? 100 - view.Support : view.Support) < 50)
            {
                Consider(
                    MissionKind.InciteUprising,
                    system,
                    system,
                    map.PowerBase.Contains(system.Sector) || map.Frontier.Contains(system.Sector) ? 30 : 10);
            }
        }

        GrowPending();
        // Pivots (rule 3); abduction / assassination only for pivot targets or the top band (rule 6); rank (rule 5).
        if (ai.Recorder?.Probe is { } probe)
        {
            foreach (Covert candidate in result)
            {
                probe.CandidatesBefore[candidate.Kind] = probe.CandidatesBefore.GetValueOrDefault(candidate.Kind) + 1;
                if (double.IsNegativeInfinity(candidate.Worth))
                {
                    probe.Dropped.TryAdd(
                        (candidate.Kind, candidate.Target.Ref), "waits for decoys or its agent went elsewhere");
                }
            }
        }

        result.RemoveAll(x => double.IsNegativeInfinity(x.Worth));
        StartPivots(game, result);
        double top = TopWorth(result);
        if (ai.Recorder?.Probe is { } probe2)
        {
            foreach (Covert candidate in result.Where(x => x.Kind is MissionKind.Abduction or MissionKind.Assassination
                         && x.Worth < top
                         && _pivots.All(p => p.Target != x.Target.Ref)))
            {
                probe2.Dropped.TryAdd((candidate.Kind, candidate.Target.Ref), "abduction / assassination band rule");
            }
        }

        result.RemoveAll(x => x.Kind is MissionKind.Abduction or MissionKind.Assassination
            && x.Worth < top
            && _pivots.All(p => p.Target != x.Target.Ref));
        if (ai.Recorder?.Probe is { } probe3)
        {
            foreach (Covert candidate in result)
            {
                probe3.CandidatesAfter[candidate.Kind] = probe3.CandidatesAfter.GetValueOrDefault(candidate.Kind) + 1;
            }

            probe3.Final.AddRange(result);
        }
        _plannedAt.Clear();
        foreach (Covert candidate in result)
        {
            if ((candidate.Target as StarSystem ?? Knowledge.Location(game, candidate.Target, ai.Side) as StarSystem)
                is { } at)
            {
                _plannedAt.Add(at.Ref);
            }
        }

        return Rank(result);
    }

    /// <summary>
    /// Jedi training (worth 40, no loss): a free teacher and a free student at the same system, when the list offers it
    /// there.
    /// </summary>
    internal Covert? JediTraining(GameState game, List<Character> free)
    {
        if (TypeOf(game, MissionKind.JediTraining) is not { } type)
        {
            return null;
        }

        foreach (Character? teacher in free.Where(c => c.Definition.IsJediTrainer != 0)
                     .OrderByDescending(c => c.Force)
                     .ThenBy(c => c.Key))
        {
            foreach (Character? student in free.Where(c => c != teacher
                             && c.Force > 0
                             && c.Force < teacher.Force
                             && Missions.Location(c) == Missions.Location(teacher))
                         .OrderBy(c => c.Key))
            {
                if (Missions.Location(teacher) is not StarSystem at)
                {
                    break;
                }

                List<Agent> team = [teacher, student];
                if (MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [], at) is not null)
                {
                    continue;
                }

                double worth = Worth(
                    game, MissionKind.JediTraining, team, teacher.Force - student.Force, 40, CovertKnown.None);
                if (worth > 0)
                {
                    return new(MissionKind.JediTraining, at, team, worth);
                }
            }
        }

        return null;
    }

    /// <summary>The kinds a special force may run as the agent (espionage goes through <c>Send</c>).</summary>
    static readonly MissionKind[] TeamKinds =
    [
        MissionKind.InciteUprising, MissionKind.Rescue, MissionKind.Abduction, MissionKind.Assassination,
        MissionKind.Sabotage
    ];

    /// <summary>The detection value of a unit type's definition (0 when the type has no definition).</summary>
    static int Detection(GameState game, uint type) =>
        game.Definitions.Resolve(type) is { } definition ? definition.Get(SdField.Detection) : 0;

    /// <summary>The covert skill of a kind, for choosing the best-suited member.</summary>
    static int CovertSkill(GameState game, MissionKind kind, Agent agent) => kind switch
    {
        MissionKind.InciteUprising => Missions.Enhanced(game, agent, SkillIndex.Leadership),
        MissionKind.Sabotage => (Missions.Enhanced(game, agent, SkillIndex.Espionage)
            + Missions.Enhanced(game, agent, SkillIndex.Combat)) / 2,
        _ => Missions.Enhanced(game, agent, SkillIndex.Combat),
    };

    /// <summary>
    /// Records a covert mission just sent (measurement only): its estimate, the view age at the target, a retry of a
    /// foiled target, a team short of decoys, and the probe's sent count.
    /// </summary>
    void RecordCovertSent(GameState game, Known known, Covert candidate)
    {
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
                candidate.Target as StarSystem ?? Knowledge.Location(game, candidate.Target, ai.Side) as StarSystem);
        }

        if (_foiledTargets.ContainsKey(candidate.Target.Ref))
        {
            ai.Recorder?.RetryRecords?.Add(
                new(game.Day, candidate.Kind, candidate.Target.Ref, candidate.Decoys?.Count ?? 0));
        }

        CountFewer(candidate.Kind, candidate.Target, candidate.Team, candidate.Decoys?.Count ?? 0);
        if (ai.Recorder?.Probe is { } probe)
        {
            probe.Sent[candidate.Kind] = probe.Sent.GetValueOrDefault(candidate.Kind) + 1;
        }
    }
}
