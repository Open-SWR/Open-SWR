using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>The covert missions: team growth, the known detectors at a target, the attempt chance, the candidates.</summary>
internal sealed partial class MissionStep
{
    /// <summary>
    /// The greedy team: from <paramref name="first"/>, repeatedly add the member of
    /// <paramref name="pool"/> - a further agent, or a special force as a decoy (only with a known detecting unit) - whose addition
    /// raises <see cref="TeamWorth"/> most; stop when none raises it. <paramref name="valid"/> checks a team (eligibility).
    /// </summary>
    internal (List<Agent> Team, List<Agent> Decoys, double Worth) GrowTeam(GameState game, Known k, MissionKind kind, GameObject target, int value, CovertKnown known,
        double? cap, Agent first, IReadOnlyList<Agent> pool, Func<List<Agent>, List<Agent>, bool> valid)
    {
        var team = new List<Agent> { first };
        var decoys = new List<Agent>();
        var attempts = new Dictionary<Agent, int>();
        var losses = new Dictionary<Agent, double>();
        double Loss(Agent a) => losses.TryGetValue(a, out double l) ? l : losses[a] = MemberLoss(game, a, known);
        double W(List<Agent> t, List<Agent> d) => TeamWorth(game, t, [.. t.Select(a => attempts.TryGetValue(a, out int p) ? p : attempts[a] = Attempt(game, k, kind, a, target))], value, known, d, cap, Loss);
        double worth = W(team, decoys);
        int max = TeamCap(kind, target);
        var rejected = new HashSet<(Agent, bool)>();
        while (team.Count + decoys.Count < max)
        {
            (List<Agent> Team, List<Agent> Decoys, Agent Member, bool Decoy, double Worth)? best = null;
            foreach (Agent? a in pool.Where(a => !team.Contains(a) && !decoys.Contains(a)))
            {
                bool force = Family.IsSpecialForce(a.Type);
                foreach (bool decoy in force && known.Count > 0 ? new[] { false, true } : [false])
                {
                    if (rejected.Contains((a, decoy)))
                    {
                        continue;
                    }
                    // mixed teams: with a named character in the team every special force is a decoy, only characters are agents
                    List<Agent> t, d;
                    if (decoy)
                    {
                        (t, d) = (team, [.. decoys, a]);
                    }
                    else if (force && team.Any(x => x is Character))
                    {
                        continue;
                    }
                    else if (!force && team.Any(x => Family.IsSpecialForce(x.Type)))
                    {
                        (t, d) = ([.. team.Where(x => x is Character), a], [.. decoys, .. team.Where(x => Family.IsSpecialForce(x.Type))]);
                    }
                    else
                    {
                        (t, d) = ([.. team, a], decoys);
                    }

                    double w = W(t, d);
                    // a member joins when its gain is at least MinJoinGain of the target's value
                    if (w > worth && w - worth >= MinJoinGain * value && w > (best?.Worth ?? double.MinValue))
                    {
                        best = (t, d, a, decoy, w);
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
    /// The single agent of a covert candidate: the first of the 3 best-suited characters (by the kind's skill) that passes the
    /// stricter gate, has worth above 0 and is valid; and the same among <paramref name="forces"/>: the
    /// special force is chosen when its worth is at least the character's. Null: none.
    /// </summary>
    internal Covert? FirstAgent(GameState game, Known k, MissionKind kind, GameObject target, int value, CovertKnown known, double? cap,
        IEnumerable<Agent> characters, IEnumerable<Agent> forces, Func<List<Agent>, bool> valid)
    {
        Covert? Try(Agent c)
        {
            List<Agent> team = [c];
            int attempt = Attempt(game, k, kind, c, target);
            double success = Math.Min(Success(game, team, attempt, known), cap ?? 1);
            if (success < MinSuccess(kind, target))
            {
                return null; // the stricter gate
            }

            double worth = Worth(game, kind, team, attempt, value, known, cap: cap);
            if (worth <= 0 || !valid(team))
            {
                return null;
            }

            return new(kind, target, team, worth, success);
        }
        Covert? First(IEnumerable<Agent> agents)
        {
            foreach (Agent? a in agents.OrderByDescending(a => CovertSkill(game, kind, a)).ThenBy(a => a.Key).Take(3))
            {
                if (Try(a) is { } x)
                {
                    return x;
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

    /// <summary>Own special forces (Existing; on a mission or under construction too).</summary>
    internal List<Agent> SpecialForces(GameState game) =>
        [.. game.Created.OfType<Agent>().Where(a => a.Owner == ai.Side && a.Existing && Family.IsSpecialForce(a.Type)).OrderBy(a => a.Key)];

    /// <summary>Own special forces free for a mission now (<see cref="FreeUnit"/>).</summary>
    internal List<Agent> FreeSpecialForces(GameState game, Claims used) => [.. SpecialForces(game).Where(a => ai.Queries.FreeUnit(a, used))];

    /// <summary>
    /// The known pools at a system for an objective, from the side's views, Usable units only:
    /// - phase 7 (`A`): with an enemy fleet there (`F`) and no own Usable ion cannon (ion cannon family 34, Index 1, `C`): the enemy
    ///   fleets' capital ships and their fighters;
    /// - phase 9: an objective that is the system or sits directly in it (`T`): the system's own troops when the enemy
    ///   owns it (`O`; no fighters); else, with `F`: the fleets' capital ships and fighters again.
    /// Defenders: the commander of the unit's kind (CommandKind 2 ships, 1 fighters, 3 troops) aboard the fleet's ships, else directly
    /// in the system, only if the views show it live. A stale system takes <paramref name="median"/>'s pools (none without one).
    /// </summary>
    internal CovertKnown KnownAt(GameState game, Known k, StarSystem s, bool objectiveInSystem, StarSystem? median) =>
        (ai.Memory.Stale(game, s) ? median is null || median == s ? CovertKnown.None : Pools(game, k, median, objectiveInSystem) : Pools(game, k, s, objectiveInSystem))
        with
        { MinFoil = ai.Memory.FoilMark(s, game.Day) };

    /// <summary>The pools of <see cref="KnownAt"/> at a system the side has seen (no foil mark).</summary>
    CovertKnown Pools(GameState game, Known k, StarSystem s, bool objectiveInSystem)
    {
        IReadOnlyList<ViewObject> here = k.Contents(s);
        bool owned = Knowledge.See(game, s, ai.Side).Owner == ai.Enemy;
        bool cannon = here.Any(v => v.Owner == ai.Side && v.Usable && v.Object.Type == Refs.IonCannonType);
        var commanders = here.Where(v => v.Object is Character && ScreenViews.Sees(v.Object, ai.Side)).Select(v => (Character)v.Object).Where(c => c.Owner == ai.Enemy).ToList();
        Detector Unit(GameObject unit, int kind, IEnumerable<Character> aboard)
        {
            Character? c = aboard.Concat(owned ? commanders : []).FirstOrDefault(x => x.CommandKind == kind);
            return new(Detection(game, unit.Type), c is null ? 0 : Missions.Enhanced(game, c, SkillIndex.Espionage), c is null ? 0 : Missions.Enhanced(game, c, SkillIndex.Combat));
        }
        var fleet = new List<Detector>();
        foreach (ViewObject f in here.Where(v => v.Object is Fleet && v.Owner == ai.Enemy && v.Usable))
        {
            var ships = k.Contents(f.Object).Where(v => Family.IsCapitalShip(v.Object.Type) && v.Usable).ToList();
            var aboard = ships.SelectMany(x => k.Contents(x.Object)).Where(v => v.Object is Character && ScreenViews.Sees(v.Object, ai.Side)).Select(v => (Character)v.Object).ToList();
            foreach (ViewObject ship in ships)
            {
                fleet.Add(Unit(ship.Object, 2, aboard) with { Fleet = true });
                fleet.AddRange(k.Contents(ship.Object).Where(v => v.In(Families.Fighter, Families.Headquarters) && v.Usable).Select(v => Unit(v.Object, 1, aboard) with { Fleet = true }));
            }
        }
        List<Detector> phase7 = fleet.Count > 0 && !cannon ? fleet : [];
        List<Detector> phase9 = objectiveInSystem
            ? owned ? [.. here.Where(v => v.Owner == ai.Enemy && v.Usable && v.In(Families.Troop, Families.CapitalShip)).Select(v => Unit(v.Object, 3, []))] : new List<Detector>()
            : fleet;
        return new(phase7, phase9);
    }

    /// <summary>The median known enemy system of this decision by the size of its known pools (seen within <see cref="ScoutAgainDays"/>), for stale targets.</summary>
    internal StarSystem? MedianSystem(GameState game, Known k)
    {
        var known = game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy && !ai.Memory.Stale(game, s))
            .Select(s => (s, Pools(game, k, s, true).Count)).OrderBy(x => x.Count).ThenBy(x => x.s.Key).ToList();
        return known.Count == 0 ? null : known[known.Count / 2].s;
    }

    /// <summary>The success rule's p for one member at the target, from the side's knowledge (enemy skills: live values, else the definition's).</summary>
    internal int Attempt(GameState game, Known k, MissionKind kind, Agent a, GameObject target)
    {
        int E(int skill) => Missions.Enhanced(game, a, skill);
        int T(string table, int key) => Missions.Table(game, table, key) ?? 0;
        int Combat(Character c) => ScreenViews.Sees(c, ai.Side) ? Missions.Enhanced(game, c, SkillIndex.Combat) : (int)c.Definition.Skills.Combat.Base;
        var sys = target as StarSystem;
        int opp = sys is null ? 0 : ai.Side == Owner.Alliance ? 100 - Knowledge.See(game, sys, ai.Side).Support : Knowledge.See(game, sys, ai.Side).Support;
        int st = sys is null ? 0 : k.Contents(sys).Count(v => v.Object.Type == Refs.Stormtroopers && v.Owner == Owner.Empire && v.Usable);
        return kind switch
        {
            MissionKind.InciteUprising => T("INCTMSTB", E(SkillIndex.Leadership) - opp - st),
            MissionKind.Rescue => T("RESCMSTB", E(SkillIndex.Combat)),
            MissionKind.Abduction when target is Character c => T("ABDCMSTB", E(SkillIndex.Combat) - Combat(c)),
            MissionKind.Assassination when target is Character c => T("ASSNMSTB", E(SkillIndex.Combat) - Combat(c)),
            MissionKind.Sabotage => T("SBTGMSTB", (E(SkillIndex.Espionage) + E(SkillIndex.Combat)) / 2),
            _ => 0,
        };
    }

    /// <summary>
    /// The covert candidates with worth above 0, highest first. Per target
    /// the best-suited free character (by the type's skill) for whom the eligibility list offers the type there. <paramref name="rescueOnly"/>:
    /// only rescues of major characters (they go right after "hold home").
    /// </summary>
    internal List<Covert> CovertCandidates(GameState game, Known k, SectorMap map, List<Character> free, ISet<GameObject?> targeted, bool rescueOnly,
        Claims? usedAgents = null)
    {
        var result = new List<Covert>();
        // the idle own special forces (agents and decoys); one candidate each
        List<Agent> freeForces = FreeSpecialForces(game, usedAgents ?? new Claims());
        var reserved = new HashSet<Agent>();
        var pending = new List<(int Index, int Value, CovertKnown Known, double? Cap, uint Type, GameObject Target)>();
        var usedNow = new HashSet<Agent>();
        // grows the pending teams, best single-agent worth first (members are not taken from a better mission)
        void GrowPending()
        {
            foreach ((int index, int value, CovertKnown? known, double? cap, uint typeRef, GameObject? target) in pending.OrderByDescending(x => result[x.Index].Worth).ThenBy(x => x.Index))
            {
                Covert chosen = result[index];
                if (chosen.Team.Any(a => a is Character c ? usedNow.Contains(c) : false))
                {
                    result[index] = chosen with { Worth = double.NegativeInfinity }; // its agent went to a better mission
                    continue;
                }
                var pool = free.Cast<Agent>().Concat(freeForces).Where(a => !reserved.Contains(a) && !usedNow.Contains(a) && !chosen.Team.Contains(a)).Distinct().ToList();
                (List<Agent>? team, List<Agent>? decoys, double worth) = GrowTeam(game, k, chosen.Kind, target, value, known, cap, chosen.Team[0], pool,
                    (t, d) => MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, typeRef, t, d, target) is null);
                // Character agents take special-force decoys against a known detector; a retry needs decoys (rules 7, 4)
                IEnumerable<Agent> left = pool.Where(a => !team.Contains(a) && !decoys.Contains(a));
                if (AgentDecoys(game, chosen.Kind, target, known, team, decoys, left, (t, d) => MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, typeRef, t, d, target) is null, out int shortBy, k, value, cap) is not { } agents)
                {
                    _decoyShort += shortBy;
                    result[index] = chosen with { Worth = double.NegativeInfinity }; // waits for decoys
                    continue;
                }
                (team, decoys) = agents;
                worth = TeamWorth(game, team, [.. team.Select(a => Attempt(game, k, chosen.Kind, a, target))], value, known, decoys, cap);
                chosen = chosen with { Success = TeamSuccess(game, k, chosen.Kind, target, team, decoys, known, cap) };
                result[index] = chosen with { Team = team, Decoys = decoys, Worth = worth };
                foreach (Agent? a in team.Concat(decoys))
                {
                    usedNow.Add(a);
                }
            }
            pending.Clear();
        }
        if (free.Count == 0 && freeForces.Count == 0)
        {
            return result;
        }

        var enemySystems = game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy).ToList();
        StarSystem? median = MedianSystem(game, k); // stale targets take its pools; the foil is computed per candidate team
        bool Important(StarSystem s) => ai.Board.Targets().Contains(s) || map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector);

        void Consider(MissionKind kind, GameObject target, StarSystem at, int value)
        {
            void Note(string outcome) => ai.Recorder?.Probe?.Considered.Add((kind, target, outcome)); // measurement only
            if (targeted.Contains(target) || value <= 0 || TypeOf(game, kind) is not { } type || ai.Memory.Paused(kind, game.Day))
            {
                Note(targeted.Contains(target) ? "own mission running" : ai.Memory.Paused(kind, game.Day) ? "kind paused" : "no value or type");
                return;
            }
            if (ai.Memory.Foiled.TryGetValue((kind, target.Ref), out int foiled) && game.Day - foiled < CovertRetryDays)
            {
                Note("foiled within CovertRetryDays");
                return;
            }
            // T: the objective is the system or sits directly in it (its view parent)
            CovertKnown known = KnownAt(game, k, at, target is StarSystem || Knowledge.ViewParent(game, target, ai.Side) is StarSystem, median);
            known = Assume(game, k, at, known, median); // assumed detectors on enemy-held systems
            // the observed success rate caps the chance
            double? cap = ExperienceKinds.Contains(kind) ? ai.Memory.ObservedRate(kind) : null;
            bool teams = TeamKinds.Contains(kind);
            List<Agent> forces = teams ? freeForces.Where(a => !reserved.Contains(a)).ToList() : [];
            bool Fits(List<Agent> team) => MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [], target) is null;
            Covert? best = FirstAgent(game, k, kind, target, value, known, cap, free, forces, Fits);
            // then decoys and further agents while they raise the worth
            if (teams)
            {
                if (best is { } single && Family.IsSpecialForce(single.Team[0].Type))
                {
                    reserved.Add(single.Team[0]);
                }
                // the greedy team grows after every candidate is known, in worth order
                if (best is not null)
                {
                    pending.Add((result.Count, value, known, cap, type.Common.Ref, target));
                }
            }
            if (best is { } pick)
            {
                result.Add(pick);
            }

            Note(best is null ? "no agent passed the gate or worth" : "candidate");
        }

        // rescue: own characters the side's views show captured and arrived (not Enroute) at a system
        foreach (Character? c in game.Characters.Where(c => Finders.DefinitionSide(c) == ai.Side).OrderBy(c => c.Key))
        {
            if (Knowledge.See(game, c, ai.Side) is { Captured: true, Destroyed: false, Enroute: false, Location: StarSystem at }
                && (!rescueOnly || Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter))
            {
                Consider(MissionKind.Rescue, c, at, CharacterValue(c, live: true));
            }
        }

        if (rescueOnly)
        {
            GrowPending();
            return Rank(result.Where(x => !double.IsNegativeInfinity(x.Worth)));
        }

        // abduction / assassination: enemy characters the views show at a system
        foreach (Character? c in game.Characters.OrderBy(c => c.Key))
        {
            if (Knowledge.See(game, c, ai.Side) is { Owner: var o, Captured: false, Destroyed: false, Location: StarSystem at } && o == ai.Enemy)
            {
                int value = CharacterValue(c, ScreenViews.Sees(c, ai.Side));
                Consider(MissionKind.Abduction, c, at, value + 10);
                Consider(MissionKind.Assassination, c, at, value);
            }
        }
        // sabotage: per known enemy system the most valuable unit or facility its views show (stale systems: contents unknown)
        foreach (StarSystem? s in enemySystems.Where(s => !ai.Memory.Stale(game, s)).OrderBy(s => s.Key))
        {
            int Score(GameObject o) => (Family.Of(o.Type) is >= Families.Headquarters and < Families.MajorCharacter ? game.MaintenanceCost(o.Type) * 5 : k.Value(o.Type)) * (Important(s) ? 2 : 1);
            IEnumerable<GameObject> units = k.Contents(s).Where(v => v.Owner == ai.Enemy && v.Completed && Family.Of(v.Object.Type) is >= Families.Troop and < Families.MajorCharacter && !DeathStar.IsDeathStar(v.Object.Type))
                .Select(v => v.Object)
                .Concat(k.Contents(s).Where(v => v.Owner == ai.Enemy && v.Object is Fleet).SelectMany(f => k.Contents(f.Object))
                    .Where(v => v.Completed && Family.IsCapitalShip(v.Object.Type) && !DeathStar.IsDeathStar(v.Object.Type)).Select(v => v.Object));
            if (units.OrderByDescending(Score).ThenBy(o => o.Key).FirstOrDefault() is { } best)
            {
                Consider(MissionKind.Sabotage, best, s, Score(best));
            }
        }
        // incite: enemy systems where the views show the enemy's support share below 50
        foreach (StarSystem? s in enemySystems.OrderBy(s => s.Key))
        {
            if (Knowledge.See(game, s, ai.Side) is { Populated: true } v && (ai.Side == Owner.Alliance ? 100 - v.Support : v.Support) < 50)
            {
                Consider(MissionKind.InciteUprising, s, s, map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector) ? 30 : 10);
            }
        }

        GrowPending();
        // pivots (rule 3); abduction / assassination only for pivot targets or the top band (rule 6); rank (rule 5)
        if (ai.Recorder?.Probe is { } probe)
        {
            foreach (Covert x in result)
            {
                probe.CandidatesBefore[x.Kind] = probe.CandidatesBefore.GetValueOrDefault(x.Kind) + 1;
                if (double.IsNegativeInfinity(x.Worth))
                {
                    probe.Dropped.TryAdd((x.Kind, x.Target.Ref), "waits for decoys or its agent went elsewhere");
                }
            }
        }

        result.RemoveAll(x => double.IsNegativeInfinity(x.Worth));
        StartPivots(game, result);
        double top = TopWorth(result);
        if (ai.Recorder?.Probe is { } probe2)
        {
            foreach (Covert x in result.Where(x => x.Kind is MissionKind.Abduction or MissionKind.Assassination && x.Worth < top && _pivots.All(p => p.Target != x.Target.Ref)))
            {
                probe2.Dropped.TryAdd((x.Kind, x.Target.Ref), "abduction / assassination band rule");
            }
        }

        result.RemoveAll(x => x.Kind is MissionKind.Abduction or MissionKind.Assassination && x.Worth < top && _pivots.All(p => p.Target != x.Target.Ref));
        if (ai.Recorder?.Probe is { } probe3)
        {
            foreach (Covert x in result)
            {
                probe3.CandidatesAfter[x.Kind] = probe3.CandidatesAfter.GetValueOrDefault(x.Kind) + 1;
            }

            probe3.Final.AddRange(result);
        }
        _plannedAt.Clear();
        foreach (Covert x in result)
        {
            if ((x.Target as StarSystem ?? Knowledge.Location(game, x.Target, ai.Side) as StarSystem) is { } at)
            {
                _plannedAt.Add(at.Ref);
            }
        }

        return Rank(result);
    }

    /// <summary>Jedi training (worth 40, no loss): a free teacher and a free student at the same system, when the list offers it there.</summary>
    internal Covert? JediTraining(GameState game, List<Character> free)
    {
        if (TypeOf(game, MissionKind.JediTraining) is not { } type)
        {
            return null;
        }

        foreach (Character? teacher in free.Where(c => c.Definition.IsJediTrainer != 0).OrderByDescending(c => c.Force).ThenBy(c => c.Key))
        {
            foreach (Character? student in free.Where(c => c != teacher && c.Force > 0 && c.Force < teacher.Force && Missions.Location(c) == Missions.Location(teacher))
                         .OrderBy(c => c.Key))
            {
                if (Missions.Location(teacher) is not StarSystem at)
                {
                    break;
                }

                List<Agent> team = [teacher, student];
                if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [], at) is not null)
                {
                    continue;
                }

                double worth = Worth(game, MissionKind.JediTraining, team, teacher.Force - student.Force, 40, CovertKnown.None);
                if (worth > 0)
                {
                    return new(MissionKind.JediTraining, at, team, worth);
                }
            }
        }

        return null;
    }

    /// <summary>The kinds a special force may run as the agent (espionage goes through <c>Send</c>).</summary>
    static readonly MissionKind[] TeamKinds = [MissionKind.InciteUprising, MissionKind.Rescue, MissionKind.Abduction, MissionKind.Assassination, MissionKind.Sabotage];

    static int Detection(GameState game, uint type) => game.Definitions.Resolve(type) is { } r ? r.Get(SdField.Detection) : 0;

    /// <summary>The covert skill of a kind, for choosing the best-suited member.</summary>
    static int CovertSkill(GameState game, MissionKind kind, Agent a) => kind switch
    {
        MissionKind.InciteUprising => Missions.Enhanced(game, a, SkillIndex.Leadership),
        MissionKind.Sabotage => (Missions.Enhanced(game, a, SkillIndex.Espionage) + Missions.Enhanced(game, a, SkillIndex.Combat)) / 2,
        _ => Missions.Enhanced(game, a, SkillIndex.Combat),
    };
}
