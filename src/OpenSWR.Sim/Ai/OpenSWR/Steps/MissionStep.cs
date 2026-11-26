using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 5: missions for the free characters and special forces (scouting, diplomacy, subdue, recall, the covert missions, the
/// objective abductions, recruitment). Owns the mission-side state: the low-chance days, the race target, the recruit counts, the
/// agent pool's pivots, decoy shortfall, foiled and planned targets, the pivot reserve and the hunt waits. Its saved keys sit at
/// several places of the controller's save (lowSince, the agent keys, huntWait, the recruit counts), so it has one save method per place.
/// </summary>
internal sealed partial class MissionStep(OpenSWRController ai) : IAiStep
{
    /// <summary>The target of the Send call in progress when it is a race target.</summary>
    StarSystem? _raceTarget;

    /// <summary>Own scouting units (Existing; on a mission or under construction too).</summary>
    List<Agent> ScoutUnits(GameState game)
    {
        HashSet<uint> types = ReconTypes(game, ai.Side);
        return [.. game.Created.OfType<Agent>().Where(a => a.Owner == ai.Side && a.Existing && types.Contains(a.Type)).OrderBy(a => a.Key)];
    }

    /// <summary>Scouting units still to build: <see cref="ScoutUnitsWanted"/> while the views show unexplored systems in the power base, the frontier or ring 0-1, minus those the side has.</summary>
    internal int ScoutUnitsMissing(GameState game, SectorMap map)
    {
        bool unexplored = game.Systems.Any(s => Knowledge.See(game, s, ai.Side) is { Explored: false, Destroyed: false }
            && (map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector) || map.RingOf(s) <= 1));
        return unexplored ? Math.Max(0, ScoutUnitsWanted - ScoutUnits(game).Count) : 0;
    }

    /// <summary>Running diplomacy / subdue missions whose chance is below <see cref="RecallChance"/>: per mission ref, the first such decision day.</summary>
    readonly SortedDictionary<uint, int> _lowSince = [];

    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        c.Used.Current = "missions";
        Assign(c.Game, c.K, c.Map, c.Used);
    }

    /// <summary>
    /// The attempt chance (%) of diplomacy or subdue for one member at a system:
    /// T(DIPLMSTB, EnhDipl - share(sys, opp) + nST), T(SUBDMSTB, EnhLead - share(sys, opp) + nST); the member's real skill (an own
    /// unit), the opponent's share and the Stormtrooper Regiments (nST) from the side's view of the system.
    /// </summary>
    internal int Chance(GameState game, Known k, MissionKind kind, Agent a, StarSystem s)
    {
        Seen v = Knowledge.See(game, s, ai.Side);
        int opp = ai.Side == Owner.Alliance ? 100 - v.Support : v.Support;
        int st = k.Contents(s).Count(x => x.Object.Type == Refs.Stormtroopers && x.Owner == Owner.Empire && x.Usable);
        return kind == MissionKind.Diplomacy
            ? Missions.Table(game, "DIPLMSTB", Missions.Enhanced(game, a, SkillIndex.Diplomacy) - opp + st) ?? 0
            : Missions.Table(game, "SUBDMSTB", Missions.Enhanced(game, a, SkillIndex.Leadership) - opp + st) ?? 0;
    }

    /// <summary>
    /// Recall (MissionOrder command, the mission's order: CompletionStatus := 2, accepted in phase 8 only) of a running
    /// diplomacy or subdue whose best member's attempt chance has been below <see cref="RecallChance"/> for <see cref="RecallDays"/>.
    /// The Empire: before <see cref="RaceDays"/> also a diplomacy on an own system whose own share has reached <see cref="ReleaseShare"/>
    /// (a mission there runs on to full support), so the diplomat is free for the contested neutrals.
    /// </summary>
    void Recall(GameState game, Known k, List<Mission> running, Claims used)
    {
        var watched = running.Where(m => m.Kind is MissionKind.Diplomacy or MissionKind.SubdueUprising && m.Objective is StarSystem
            && !(ai.IsEmpire && m.Kind == MissionKind.SubdueUprising && m.Team.All(a => a is not Character))).ToList(); // the Empire's commando subdue missions: kept for the incident key
        foreach (var r in _lowSince.Keys.Where(r => watched.All(m => m.Ref != r)).ToList())
        {
            _lowSince.Remove(r);
        }

        foreach (Mission? m in watched)
        {
            if (ai.IsEmpire && game.Day < RaceDays && m.Kind == MissionKind.Diplomacy && m.Objective is StarSystem { } joined
                && joined.Owner == ai.Side && joined.SupportFor(ai.Side) >= ReleaseShare)
            {
                if (m.Phase == 8 && ai.Desk.Room)
                {
                    ai.Desk.Issue(game, new Command(CommandType.MissionOrder, ai.Side) { Targets = [(m, GroupMode.Object)] }, used);
                }

                continue;
            }
            int best = m.Team.Select(a => Chance(game, k, m.Kind, a, (StarSystem)m.Objective!)).DefaultIfEmpty(0).Max();
            if (best >= RecallChance)
            {
                _lowSince.Remove(m.Ref);
                continue;
            }
            // a high-value own system below the safe share keeps its diplomacy until it is back above
            if (m.Kind == MissionKind.Diplomacy && m.Objective is StarSystem { } held && held.Owner == ai.Side && ai.SystemValues.HighValue(held) && held.SupportFor(ai.Side) < SafeShare)
            {
                continue;
            }

            if (!_lowSince.TryGetValue(m.Ref, out int since))
            {
                _lowSince[m.Ref] = since = game.Day;
            }

            if (game.Day - since >= RecallDays && m.Phase == 8 && ai.Desk.Room)
            {
                ai.Desk.Issue(game, new Command(CommandType.MissionOrder, ai.Side) { Targets = [(m, GroupMode.Object)] }, used);
            }
        }
    }

    void RecordEstimate(GameState game, Known k, MissionKind kind, GameObject target, IReadOnlyList<Agent> team, double chance, double worth)
    {
        if (ai.Recorder?.MissionEstimates is not { } estimates)
        {
            return;
        }

        StarSystem? at = target as StarSystem ?? Knowledge.Location(game, target, ai.Side) as StarSystem;
        List<ViewObject> seen = at is null ? [] : k.Contents(at).Where(v => v.Owner == ai.Enemy).ToList();
        estimates.Add(new(game.Day, kind, target, [.. team], chance, worth, seen.Count(v => v.In(Families.Troop, Families.CapitalShip)), seen.Count(v => v.In(Families.SpecialForce, Families.Mission)),
            seen.Count(v => v.In(Families.MajorCharacter, Families.SpecialForce)), seen.Count(v => v.Object is Fleet)));
    }

    /// <summary>
    /// The recruit count: the side's characters not yet in play, counted once at
    /// the first decision that needs it (Inferred: a player knows this from the side's roster); null until then. Saved.
    /// </summary>
    internal int? RecruitTotal { get; private set; }

    /// <summary>Own recruitment successes (the side's own TaskStatus messages for the recruitment kind, TaskStatus 3). Saved.</summary>
    internal int Recruited { get; set; }

    /// <summary>Characters left to recruit: <see cref="RecruitTotal"/> - <see cref="Recruited"/> (the total counted on first use).</summary>
    internal int RecruitLeft(GameState game)
    {
        RecruitTotal ??= game.Characters.Count(c => Finders.DefinitionSide(c) == ai.Side && !c.Existing && !c.Destroyed);
        return Math.Max(0, RecruitTotal.Value - Recruited);
    }

    /// <summary>Test hook: the recruit counts.</summary>
    internal void SetRecruitCounts(int total, int recruited) => (RecruitTotal, Recruited) = (total, recruited);

    /// <summary>
    /// Rule 5: the free characters go on missions in this priority order: hold home (subdue), scout (espionage, or
    /// reconnaissance where espionage is not offered; at most <see cref="MaxScouts"/>), strengthen the home sector (diplomacy),
    /// expand (diplomacy in the power base, then the frontier), covert missions worth running (highest worth first; a major
    /// character's rescue right after "hold home"; at most <see cref="MaxCovert"/> running), recruit. Per target the best-suited
    /// free character for whom the type passes there; a target with an own mission running is skipped.
    /// </summary>
    internal void Assign(GameState game, Known k, SectorMap map, Claims used)
    {
        ai.Memory.RecordSeen(game);
        EndPivots(game);
        ReserveForPivots(game, k, used);
        _decoyShort = 0;
        var free = game.Characters.Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList();
        var scoutUnits = ScoutUnits(game).Where(a => ai.Queries.FreeUnit(a, used)).ToList();
        var running = game.Missions.Where(m => m.Owner == ai.Side && !m.Deleted && m.CompletionStatus == MissionCompletion.None).ToList();
        Recall(game, k, running, used);
        // (idle special forces alone can still go)
        if (free.Count == 0 && scoutUnits.Count == 0 && !(FreeSpecialForces(game, used).Count > 0) || !ai.Desk.Room)
        {
            return;
        }

        var targeted = running.Select(m => m.Objective).Where(o => o is not null).ToHashSet();
        var views = game.Systems.ToDictionary(s => s, s => Knowledge.See(game, s, ai.Side));
        int Share(StarSystem s) => ai.Side == Owner.Alliance ? views[s].Support : 100 - views[s].Support;
        bool Home(StarSystem s) => s.Sector == map.Home;

        int sentSpying = 0;
        int? spyBudget = null;
        // the decoys of one espionage; null: not enough free special forces, the mission waits
        List<GameObject>? SpyDecoys(Agent agent, uint typeRef, StarSystem target)
        {
            if (views[target].Owner == ai.Side)
            {
                return [];
            }

            IEnumerable<Agent> pool = FreeSpecialForces(game, used).Where(a => a != agent);
            if (AgentDecoys(game, MissionKind.Espionage, target, Assume(game, k, target, KnownAt(game, k, target, true, null), MedianSystem(game, k)), [agent], [], pool,
                    (t, d) => MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, typeRef, t, d, target) is null, out int shortBy) is not { } team)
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
        // one mission of kind (kinds tried in order) at the target with the best-suited free character it passes for
        bool Send(StarSystem target, params MissionKind[] kinds)
        {
            bool spying = kinds.Contains(MissionKind.Espionage) && views[target].Owner != ai.Side;
            void Spy(string outcome)
            { if (spying)
                {
                    ai.Recorder?.Probe?.Espionage.Add((target, outcome));
                }
            } // measurement only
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
                // rule 6: the espionage budget and no repeat on a system seen within CoverDays unless a target is planned there
                if (kind == MissionKind.Espionage && views[target].Owner != ai.Side && EspionageBlock(game, target, running, sentSpying, spyBudget ??= SpyBudget(game, map)) is { } block)
                {
                    Spy(block);
                    continue;
                }
                // espionage by an idle special force the eligibility list offers, before a character
                if (kind == MissionKind.Espionage && ScoutUnits(game) is var allScouts)
                {
                    foreach (Agent? a in FreeSpecialForces(game, used).Where(a => !allScouts.Contains(a)).OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Espionage)).ThenBy(a => a.Key))
                    {
                        if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref, [a], [], target) is not null)
                        {
                            continue;
                        }
                        // rule 4: a retry at a foiled target goes only with decoys (else it waits)
                        if (SpyDecoys(a, type.Common.Ref, target) is not { } spyDecoys)
                        {
                            Spy("retry waits");
                            return false;
                        }
                        if (!ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(a, GroupMode.Object)], ArgRef = target, Fields = [0, 0, type.Common.Ref], Decoys = spyDecoys }, used))
                        {
                            continue;
                        }

                        RecordEstimate(game, k, kind, target, [a], -1, -1);
                        targeted.Add(target);
                        if (views[target].Owner != ai.Side)
                        {
                            sentSpying++;
                        }

                        Spy("sent");
                        return true;
                    }
                }
                // a race target takes the nearest character whose chance passes (Palpatine stays out), so it arrives first
                bool race = target == _raceTarget;
                IOrderedEnumerable<Character> order = race ? free.Where(c => c.Ref != Refs.Palpatine).OrderBy(c => Orders.TravelDays(game, (StarSystem)Missions.Location(c)!, target, Orders.Speed(game, c))).ThenBy(c => c.Key)
                    : free.OrderByDescending(c => Missions.Enhanced(game, c, SkillFor(kind))).ThenBy(c => c.Key);
                foreach (Character? c in order)
                {
                    if (!ai.Desk.Room)
                    {
                        return false;
                    }

                    if (kind is MissionKind.Diplomacy or MissionKind.SubdueUprising && Chance(game, k, kind, c, target) < MinChance)
                    { if (race) { continue; } break; } // the best-suited one too low: skip the target
                    if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref, [c], [], target) is not null)
                    {
                        continue;
                    }
                    // rules 7 and 4: a character spy takes a special-force decoy against a known detector; a retry needs decoys
                    List<GameObject>? decoys = kind == MissionKind.Espionage ? SpyDecoys(c, type.Common.Ref, target) : [];
                    if (decoys is null)
                    {
                        Spy("retry waits");
                        return false;
                    }
                    if (!ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(c, GroupMode.Object)], ArgRef = target, Fields = [0, 0, type.Common.Ref], Decoys = decoys }, used))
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

                    RecordEstimate(game, k, kind, target, [c], kind is MissionKind.Diplomacy or MissionKind.SubdueUprising ? Chance(game, k, kind, c, target) : -1, -1);
                    free.Remove(c);
                    targeted.Add(target);
                    return true;
                }
            }
            Spy("no valid agent");
            return false;
        }

        // covert missions: running count, one send
        int covert = running.Count(m => CovertKinds.Contains(m.Kind));
        bool training = running.Any(m => m.Kind == MissionKind.JediTraining);
        var sentKinds = new List<MissionKind>();
        void SendCovert(IEnumerable<Covert> candidates)
        {
            foreach (Covert x in candidates)
            {
                if (covert >= MaxCovert || !ai.Desk.Room)
                {
                    if (ai.Recorder?.Probe is { } pr)
                    {
                        foreach (Covert y in candidates.SkipWhile(y => !y.Equals(x)))
                        {
                            pr.Dropped.TryAdd((y.Kind, y.Target.Ref), ai.Desk.Room ? "MaxCovert" : "command budget"); // measurement only
                        }
                    }

                    return;
                }
                // rule 6: sabotage and incite running at most MaxSabotage / MaxIncite
                if (x.Kind == MissionKind.Sabotage && running.Count(m => m.Kind == MissionKind.Sabotage) + sentKinds.Count(k => k == MissionKind.Sabotage) >= MaxSabotage
                    || x.Kind == MissionKind.InciteUprising && running.Count(m => m.Kind == MissionKind.InciteUprising) + sentKinds.Count(k => k == MissionKind.InciteUprising) >= MaxIncite)
                {
                    ai.Recorder?.Probe?.Dropped.TryAdd((x.Kind, x.Target.Ref), x.Kind == MissionKind.Sabotage ? "MaxSabotage" : "MaxIncite");
                    continue;
                }
                if (x.Kind == MissionKind.JediTraining && training || targeted.Contains(x.Target) || x.Team.Any(a => a is Character c ? !free.Contains(c) : used.Contains(a))
                    || (x.Decoys ?? []).Any(used.Contains))
                {
                    continue;
                }

                var command = new Command(CommandType.CreateMission, ai.Side)
                {
                    Targets = [.. x.Team.Select(a => ((GameObject)a, GroupMode.Object))],
                    ArgRef = x.Target,
                    Fields = [0, 0, TypeOf(game, x.Kind)!.Common.Ref],
                    Decoys = [.. (x.Decoys ?? []).Cast<GameObject>()]
                };
                if (!ai.Desk.Issue(game, command, used))
                {
                    continue;
                }

                RecordEstimate(game, k, x.Kind, x.Target, x.Team, x.Success < 0 ? -1 : 100 * x.Success, x.Worth);
                if (x.Kind != MissionKind.JediTraining)
                {
                    ai.RecordAge(game, "covert", x.Target as StarSystem ?? Knowledge.Location(game, x.Target, ai.Side) as StarSystem);
                }

                if (_foiledTargets.Contains(x.Target.Ref))
                {
                    ai.Recorder?.RetryRecords?.Add(new(game.Day, x.Kind, x.Target.Ref, x.Decoys?.Count ?? 0));
                }

                CountFewer(x.Kind, x.Target, x.Team, x.Decoys?.Count ?? 0);
                if (ai.Recorder?.Probe is { } sentProbe)
                {
                    sentProbe.Sent[x.Kind] = sentProbe.Sent.GetValueOrDefault(x.Kind) + 1;
                }

                sentKinds.Add(x.Kind);
                foreach (Character a in x.Team.OfType<Character>())
                {
                    free.Remove(a);
                }

                foreach (Agent? a in (x.Decoys ?? []).Concat(x.Team))
                {
                    used.Claim(a);
                }

                targeted.Add(x.Target);
                covert++;
                if (x.Kind == MissionKind.JediTraining)
                {
                    training = true;
                }
            }
        }

        // the Empire: Mon Mothma's abduction comes before every other mission
        if (ai.IsEmpire)
        {
            HuntMothma(game, k, free, running, targeted, used, SendCovert);
        }

        if (ai.IsEmpire)
        {
            VaderAbduct(game, k, free, targeted, used, SendCovert);
        }

        // 1. hold home: subdue every own system with an Uprising, home sector first
        foreach (StarSystem? s in game.Systems.Where(s => views[s].Owner == ai.Side && views[s].Uprising && !views[s].Destroyed)
                     .OrderBy(s => map.RingOf(s)).ThenBy(s => s.Key))
        {
            if (free.Count == 0)
            {
                break;
            }

            Send(s, MissionKind.SubdueUprising);
        }

        // 1b. a major character's rescue, when worth it
        // 1a. recruitment first while characters are left to recruit, counted as the recruit count:
        // running recruitment missions never exceed what is left
        if (TypeOf(game, MissionKind.Recruitment) is { } recruit)
        {
            int waiting = RecruitLeft(game) - running.Count(m => m.Kind == MissionKind.Recruitment);
            var recruiters = free.OrderByDescending(c => c.Skills[SkillIndex.Leadership]).ThenBy(c => c.Key).ToList();
            foreach (Character? c in recruiters)
            {
                if (waiting <= 0 || !ai.Desk.Room)
                {
                    break;
                }

                if (Missions.Location(c) is not StarSystem at || MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, recruit.Common.Ref, [c], [], at) is not null)
                {
                    continue;
                }

                if (!ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(c, GroupMode.Object)], ArgRef = at, Fields = [0, 0, recruit.Common.Ref] }, used))
                {
                    continue;
                }

                RecordEstimate(game, k, MissionKind.Recruitment, at, [c], -1, -1);
                free.Remove(c);
                waiting--;
            }
        }

        SendCovert(CovertCandidates(game, k, map, free, targeted, rescueOnly: true, used));

        // 1c. espionage on the own high-value border systems (at most MaxWatches running; they count as scouting)
        int watches = running.Count(m => m.Kind == MissionKind.Espionage && m.TargetLocation is StarSystem { } w && w.Owner == ai.Side), sentWatches = 0;
        int scouting = running.Count(m => m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance && m.Team.Any(a => a is Character));
        foreach (StarSystem s in ai.Defences.WatchTargets(game, k))
        {
            if (watches >= MaxWatches || scouting + sentWatches >= MaxScouts || free.Count == 0 || !ai.Desk.Room)
            {
                break;
            }

            if (!Send(s, MissionKind.Espionage))
            {
                continue;
            }

            ai.Defences.MarkWatched(s, game.Day);
            watches++;
            sentWatches++;
        }

        // 2. scout: systems never seen or not seen for ScoutAgainDays, home sector first, then by ring, nearest system first. The
        // scouting special forces take the unexplored ones by reconnaissance, the characters (at most MaxScouts running)
        // the explored ones by espionage (espionage refuses an unexplored system, reconnaissance refuses characters)
        StarSystem? origin = map.Home is { } h ? game.Systems.Where(s => s.Sector == h).OrderBy(s => s.Key).First() : null;
        var unscouted = game.Systems.Where(s => views[s].Owner != ai.Side && !views[s].Destroyed && !Knowledge.IsLive(s, ai.Side)
                && (!ai.Memory.Seen.TryGetValue(s.Ref, out int day) || game.Day - day >= ScoutAgainDays))
            .OrderBy(s => map.RingOf(s)).ThenBy(s => origin is null ? 0 : Orders.Distance(origin, s)).ThenBy(s => s.Key).ToList();
        if (TypeOf(game, MissionKind.Reconnaissance) is { } recon)
        {
            foreach (StarSystem? s in unscouted.Where(s => !views[s].Explored))
            {
                if (scoutUnits.Count == 0 || !ai.Desk.Room)
                {
                    ai.Recorder?.Probe?.Recon.Add((s, ai.Desk.Room ? "no free scouting unit" : "room")); // measurement only (the first target the loop left)
                    break;
                }
                if (targeted.Contains(s))
                {
                    ai.Recorder?.Probe?.Recon.Add((s, "running"));
                    continue;
                }
                Agent? unit = scoutUnits.FirstOrDefault(a => MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, recon.Common.Ref, [a], [], s) is null);
                if (unit is null || !ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(unit, GroupMode.Object)], ArgRef = s, Fields = [0, 0, recon.Common.Ref] }, used))
                {
                    ai.Recorder?.Probe?.Recon.Add((s, unit is null ? "no valid unit" : "refused"));
                    continue;
                }
                ai.Recorder?.Probe?.Recon.Add((s, "sent"));
                scoutUnits.Remove(unit);
                targeted.Add(s);
            }
        }

        int scouts = running.Count(m => m.Kind is MissionKind.Espionage or MissionKind.Reconnaissance && m.Team.Any(a => a is Character)) + sentWatches;
        var explored = unscouted.Where(s => views[s].Explored).ToList();
        for (int i = 0; i < explored.Count; i++)
        {
            StarSystem s = explored[i];
            if (scouts >= MaxScouts || free.Count == 0 || !ai.Desk.Room)
            {
                // measurement only: the targets the loop gate left
                if (ai.Recorder?.Probe is { } pr)
                {
                    foreach (StarSystem? rest in explored.Skip(i).Where(x => views[x].Owner != ai.Side))
                    {
                        pr.Espionage.Add((rest, !ai.Desk.Room ? "room" : scouts >= MaxScouts ? "maxscouts" : "no free character"));
                    }
                }

                break;
            }
            if (Send(s, MissionKind.Espionage))
            {
                scouts++;
            }
        }

        // 3. strengthen: every own system below the safe share, highest value first, then the home sector's neutral
        // systems, lowest support for the side first
        var own = game.Systems.Where(s => views[s].Owner == ai.Side && views[s].Populated && Share(s) < SafeShare)
            .OrderByDescending(s => ai.SystemValues.Values.GetValueOrDefault(s.Ref)).ThenBy(Share).ThenBy(s => s.Key).ToList();
        var homeNeutrals = game.Systems.Where(s => Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated).OrderBy(Share).ThenBy(s => s.Key).ToList();
        foreach (StarSystem? s in own.Concat(homeNeutrals))
        {
            if (free.Count == 0)
            {
                break; // the later steps need free characters, or special forces
            }

            Send(s, MissionKind.Diplomacy);
        }

        // 4. expand: neutral populated systems in the power base, then the frontier; lowest ring, then highest support for the side
        // (also the safe rim systems anywhere, and those first; then every other known neutral, so free
        // characters do not sit idle while neutrals beyond the frontier are left to the enemy)
        List<StarSystem> rimPlaces = ai.EnemyPlaces(game, k);
        bool RimSafeAt(StarSystem s) => ai.RimSafe(game, s, rimPlaces);
        IEnumerable<StarSystem> expand = game.Systems.Where(s => !Home(s) && views[s].Owner == Owner.Neutral && views[s].Populated && !views[s].Destroyed);
        // the Empire, early on: a populated neutral near a known enemy system, where the enemy's share is at most RaceShare and an own
        // free character arrives no later than from the nearest enemy system, comes first (two enemy successes there lock it)
        List<StarSystem> enemySystems = ai.IsEmpire && game.Day < RaceDays ? game.Systems.Where(s => views[s].Owner == ai.Enemy && !views[s].Destroyed).ToList() : [];
        bool Race(StarSystem s)
        {
            if (enemySystems.Count == 0 || 100 - Share(s) > RaceShare || free.Count == 0)
            {
                return false;
            }

            int enemy = enemySystems.Min(e => Orders.TravelDays(game, e, s, 100));
            return enemy <= ReachDays && free.Min(c => Orders.TravelDays(game, (StarSystem)Missions.Location(c)!, s, Orders.Speed(game, c))) <= enemy;
        }
        var races = expand.Where(Race).ToHashSet();
        var ordered = expand.OrderBy(s => races.Contains(s) ? 0 : 1).ThenBy(s => RimSafeAt(s) ? 0 : 1)
            .ThenBy(s => map.PowerBase.Contains(s.Sector) ? 0 : map.Frontier.Contains(s.Sector) ? 1 : 2).ThenBy(s => map.RingOf(s)).ThenByDescending(Share).ThenBy(s => s.Key).ToList();
        void Expand(IEnumerable<StarSystem> list)
        {
            foreach (StarSystem s in list)
            {
                if (free.Count == 0)
                {
                    break; // the later steps need free characters, or special forces
                }

                _raceTarget = races.Contains(s) ? s : null;
                Send(s, MissionKind.Diplomacy);
                _raceTarget = null;
            }
        }
        Expand(ordered.Where(races.Contains));
        Expand(ordered.Where(s => !races.Contains(s)));

        // covert missions worth running, highest worth first
        if (covert < MaxCovert)
        {
            List<Covert> candidates = CovertCandidates(game, k, map, free, targeted, rescueOnly: false, used);
            if (JediTraining(game, free) is { } jedi)
            {
                candidates.Add(jedi);
            }

            List<Covert> ranked = Rank(candidates);
            SendCovert(ranked);
        }
        else if (ai.Recorder?.Probe is { } skipped)
        {
            skipped.CovertSkipped = $"MaxCovert ({MaxCovert} covert missions running)"; // measurement only
        }

        ai.Hunt.HuntScouts(game, running, targeted, used); // the enemy systems stay in view

        // the Empire: the idle Imperial Commandos left now run subdue missions, up to SubdueTeams one-commando missions on each own
        // system in uprising that still holds own troops, the nearest first. Their attempts rarely succeed, but every subdue mission
        // waiting at the system lowers the uprising incident roll, so the incidents mostly stop killing the last troops there
        if (ai.IsEmpire && TypeOf(game, MissionKind.SubdueUprising) is { } subdue)
        {
            var commandos = FreeSpecialForces(game, used).Where(a => a.Type == Refs.ImperialCommandos && Missions.Location(a) is StarSystem).ToList();
            foreach (StarSystem? s in game.Systems.Where(s => s.Owner == ai.Side && s.Uprising && !s.Destroyed && s.Contents.Any(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == ai.Side)).OrderBy(s => s.Key))
            {
                int teams = running.Count(m => m.Kind == MissionKind.SubdueUprising && m.Objective == s);
                while (teams < SubdueTeams && commandos.Count > 0 && ai.Desk.Room)
                {
                    Agent a = commandos.OrderBy(x => Orders.Distance((StarSystem)Missions.Location(x)!, s)).ThenBy(x => x.Key).First();
                    commandos.Remove(a);
                    if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, subdue.Common.Ref, [a], [], s) is not null)
                    {
                        continue;
                    }

                    if (ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(a, GroupMode.Object)], ArgRef = s, Fields = [0, 0, subdue.Common.Ref] }, used))
                    {
                        teams++;
                    }
                }
            }
        }

        // the Empire, late in the game (LateGame): idle Noghri run abductions of Mon Mothma
        // wherever the view last placed her in a system, at any age and without the hunt gate (the mission's legs follow her real
        // location), at most MothmaTeams at once: the nearest Noghri leads, Noghri in the same system go along as decoys
        if (ai.IsEmpire && ai.Queries.LateGame(game) && TypeOf(game, MissionKind.Abduction) is { } abduction
            && game.Characters.FirstOrDefault(c => c.Ref == MonMothma) is { } mothma && Knowledge.See(game, mothma, ai.Side) is { Captured: false, Destroyed: false, Location: StarSystem mothmaAt })
        {
            int teams = running.Count(m => m.Kind == MissionKind.Abduction && m.Objective == mothma);
            var noghri = FreeSpecialForces(game, used).Where(a => a.Type == Refs.NoghriCommandos && Missions.Location(a) is StarSystem).ToList();
            while (teams < MothmaTeams && noghri.Count > 0 && ai.Desk.Room)
            {
                Agent lead = noghri.OrderBy(a => Orders.Distance((StarSystem)Missions.Location(a)!, mothmaAt)).ThenBy(a => a.Key).First();
                var decoys = noghri.Where(a => a != lead && Missions.Location(a) == Missions.Location(lead)).OrderBy(a => a.Key).Take(MothmaDecoys).ToList();
                noghri.Remove(lead);
                if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, abduction.Common.Ref, [lead], [.. decoys], mothma) is not null)
                {
                    continue;
                }

                if (!ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(lead, GroupMode.Object)], ArgRef = mothma, Fields = [0, 0, abduction.Common.Ref], Decoys = [.. decoys.Cast<GameObject>()] }, used))
                {
                    continue;
                }

                foreach (Agent? d in decoys)
                {
                    noghri.Remove(d);
                }

                teams++;
            }
        }

        // 5. recruit: fewer than RecruitBelow free characters left and no recruitment running, then the one with the most leadership, at its own system
        // (not when nothing is left to recruit)
        if (free.Count is > 0 and < RecruitBelow && ai.Desk.Room && !running.Any(m => m.Kind == MissionKind.Recruitment) && RecruitLeft(game) > 0)
        {
            foreach (Character? c in free.OrderByDescending(c => c.Skills[SkillIndex.Leadership]).ThenBy(c => c.Key).ToList())
            {
                if (TypeOf(game, MissionKind.Recruitment) is not { } type || Missions.Location(c) is not StarSystem at)
                {
                    break;
                }

                if (MissionEligibility.Validate(game, CommandType.CreateMission, ai.Side, type.Common.Ref, [c], [], at) is not null)
                {
                    continue;
                }

                ai.Desk.Issue(game, new Command(CommandType.CreateMission, ai.Side) { Targets = [(c, GroupMode.Object)], ArgRef = at, Fields = [0, 0, type.Common.Ref] }, used);
                break;
            }
        }
    }

    /// <summary>Saves the low-chance days of the running diplomacy / subdue missions ("lowSince").</summary>
    internal void SaveLowSince(JsonObject j)
    {
        if (_lowSince.Count > 0)
        {
            j["lowSince"] = new JsonArray([.. _lowSince.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Loads the low-chance days of the running diplomacy / subdue missions.</summary>
    internal void LoadLowSince(JsonObject j)
    {
        if (j["lowSince"] is JsonArray low)
        {
            foreach (JsonNode? e in low)
            {
                _lowSince[(uint)e![0]!] = (int)e[1]!;
            }
        }
    }

    /// <summary>Saves the recruit counts ("recruitTotal", "recruited").</summary>
    internal void SaveRecruits(JsonObject j)
    {
        if (RecruitTotal is { } total)
        {
            j["recruitTotal"] = total;
        }

        if (Recruited > 0)
        {
            j["recruited"] = Recruited;
        }
    }

    /// <summary>Loads the recruit counts.</summary>
    internal void LoadRecruits(JsonObject j)
    {
        RecruitTotal = (int?)j["recruitTotal"];
        Recruited = (int?)j["recruited"] ?? 0;
    }

    /// <summary>The skill a mission type's success uses: diplomacy, espionage (espionage / reconnaissance), leadership (recruitment, subdue).</summary>
    static int SkillFor(MissionKind kind) => kind switch { MissionKind.Diplomacy => SkillIndex.Diplomacy, MissionKind.Espionage or MissionKind.Reconnaissance => SkillIndex.Espionage, _ => SkillIndex.Leadership };

    /// <summary>A special-force type's skill for a kind.</summary>
    static int SkillFor(SpecialForceRecord f, MissionKind kind) => kind switch
    {
        MissionKind.Espionage or MissionKind.Reconnaissance => (int)f.Skills.Espionage.Base,
        MissionKind.InciteUprising => (int)f.Skills.Leadership.Base,
        MissionKind.Sabotage => (int)(f.Skills.Espionage.Base + f.Skills.Combat.Base) / 2,
        _ => (int)f.Skills.Combat.Base,
    };
}
