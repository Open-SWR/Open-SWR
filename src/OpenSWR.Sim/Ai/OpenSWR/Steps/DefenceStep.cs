using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 2: hold or evacuate the own systems with an incoming force, then the defence; hands the threatened systems to the attack and the
/// carriers. Also keeps the watch starts of the espionage on the own high-value border systems (the mission step sends the watches).
/// </summary>
internal sealed class DefenceStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>Per system ref, the decision day of its last watch start (saved as "watched").</summary>
    readonly SortedDictionary<uint, int> _watched = [];

    /// <inheritdoc/>
    public string Part => "defence";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "defence";
        }

        c.Used.Current = "defence";
        HoldOrEvacuate(c.Game, c.K, c.Used);
        c.Threatened = Defence(c.Game, c.K, c.Used);
        // measurement (aimatch only; no effect on play)
        ai.WatchThreats(c.Game, c.K);
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "other";
        }
    }

    /// <summary>Forgets the watch starts older than <see cref="WatchDays"/>.</summary>
    internal void PruneWatched(GameState game)
    {
        foreach (var key in _watched.Where(e => game.Day - e.Value >= WatchDays).Select(e => e.Key).ToList())
        {
            _watched.Remove(key);
        }
    }

    /// <summary>
    /// Hold or evacuate (after rule 1, before rule 2). Hold: the idle own fleets that arrive in time go there, nearest first, until
    /// the own known strength there reaches <see cref="HoldFactor"/> x the force (rule 2 and the garrison targets take the system
    /// first). Evacuate: the idle own fleets there, the free characters there and the troops beyond 1 leave for the nearest own
    /// system without an incoming force or known enemy fleets.
    /// </summary>
    internal void HoldOrEvacuate(GameState game, Known k, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        foreach (Incoming? x in ai.Incomings.Values.OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref)).ThenBy(x => x.System.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            StarSystem s = x.System;
            if (x.Hold)
            {
                int mine = ai.Queries.Fleets(game).Where(f => f.Container == s).Sum(f => k.Strength(f, ai.Side));
                foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container is StarSystem at && at != s && !ai.Incomings.ContainsKey(at) && ai.Queries.Idle(game, f, used)
                             && Orders.TravelDays(game, at, s, Orders.Speed(game, f)) < x.Days)
                             .OrderBy(f => Orders.TravelDays(game, (StarSystem)f.Container!, s, Orders.Speed(game, f))).ThenBy(f => f.Key).ToList())
                {
                    if (k.Strength(s, ai.Side) + mine >= HoldFactor * x.Force || !ai.Desk.Room)
                    {
                        break;
                    }

                    if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, s), used))
                    {
                        mine += k.Strength(f, ai.Side);
                    }
                }
                foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container == s))
                {
                    used.Claim(f); // the holders stay
                }

                continue;
            }
            StarSystem? safe = own.Where(o => o != s && !ai.Incomings.ContainsKey(o) && k.Fleets(o, ai.Enemy).Count == 0).OrderBy(o => Orders.Distance(o, s)).ThenBy(o => o.Key).FirstOrDefault();
            if (safe is null)
            {
                continue;
            }

            foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container == s && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, safe), used))
                {
                    break;
                }
            }

            foreach (Character? c in s.Contents.OfType<Character>().Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, c, safe), used))
                {
                    break;
                }
            }

            var troops = s.Contents.Where(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable && !t.Enroute && !used.Contains(t)).OrderBy(t => t.Key).Skip(1).ToList();
            foreach (GameObject? t in troops)
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, t, safe), used))
                {
                    break;
                }
            }
        }
    }

    /// <summary>The watch targets: own high-value border systems, top <see cref="WatchTop"/> by priority, not watched within <see cref="WatchDays"/>.</summary>
    internal List<StarSystem> WatchTargets(GameState game, Known k)
    {
        var enemies = game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy).ToList();
        List<StarSystem> places = ai.EnemyPlaces(game, k);
        return [.. ai.Queries.Own(game).Where(s => ai.SystemValues.HighValue(s) && enemies.Any(e => Orders.TravelDays(game, s, e, 100) <= ReachDays))
            .Select(s => (s, p: ai.SystemValues.Values.GetValueOrDefault(s.Ref) * (1 + ai.SystemValues.Threat(game, k, s, places))))
            .OrderByDescending(x => x.p).ThenBy(x => x.s.Key).Take(WatchTop).Select(x => x.s)
            .Where(s => !_watched.TryGetValue(s.Ref, out int day) || game.Day - day >= WatchDays)];
    }

    /// <summary>Records the watch start of a system.</summary>
    internal void MarkWatched(StarSystem s, int day) => _watched[s.Ref] = day;

    /// <summary>
    /// Rule 2: an own system with known enemy fleets (seen there, or seen Enroute there: the FleetsEnroute map filter's reading) where the own
    /// fleets' known strength is below the enemy's gets the nearest idle own fleet that brings it level; if none would, the own idle
    /// fleets there leave for the nearest own system without known enemy fleets. Every own fleet at a threatened system is then committed for the day
    /// (rule 4 does not gather it); returns the threatened systems.
    /// </summary>
    internal List<StarSystem> Defence(GameState game, Known k, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        var threatened = own.Where(s => k.Fleets(s, ai.Enemy).Count > 0).ToList();
        return DefenceV6(game, k, used, own, threatened);
    }

    /// <summary>Rule 2 by the known strength sums.</summary>
    List<StarSystem> DefenceV6(GameState game, Known k, Claims used, List<StarSystem> own, List<StarSystem> threatened)
    {
        int Enemies(StarSystem s) => k.Fleets(s, ai.Enemy).Sum(f => k.Strength(f, ai.Enemy));
        int Mine(StarSystem s) => ai.Queries.Fleets(game).Where(f => f.Container == s).Sum(f => k.Strength(f, ai.Side));
        foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container is StarSystem x && threatened.Contains(x) && Mine(x) >= Enemies(x)).ToList())
        {
            used.Claim(f);
        }

        foreach (StarSystem s in threatened)
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            int enemy = Enemies(s), mine = Mine(s);
            if (mine >= enemy)
            {
                continue;
            }

            Fleet? help = ai.Queries.Fleets(game).Where(f => f.Container is StarSystem x && !threatened.Contains(x) && ai.Queries.Idle(game, f, used) && mine + k.Strength(f, ai.Side) >= enemy)
                .OrderBy(f => Orders.Distance((StarSystem)f.Container!, s)).ThenBy(f => f.Key).FirstOrDefault();
            if (help is not null && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, help, s), used))
            {
                continue;
            }

            StarSystem? safe = own.Where(x => x != s && !threatened.Contains(x)).OrderBy(x => Orders.Distance(x, s)).ThenBy(x => x.Key).FirstOrDefault();
            if (safe is null)
            {
                continue;
            }

            foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container == s && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, safe), used);
            }
        }
        foreach (Fleet? f in ai.Queries.Fleets(game).Where(f => f.Container is StarSystem x && threatened.Contains(x)))
        {
            used.Claim(f);
        }

        return threatened;
    }

    /// <inheritdoc/>
    public void Save(JsonObject j)
    {
        if (_watched.Count > 0)
        {
            j["watched"] = new JsonArray([.. _watched.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject j)
    {
        if (j["watched"] is JsonArray a)
        {
            foreach (JsonNode? e in a)
            {
                _watched[(uint)e![0]!] = (int)e[1]!;
            }
        }
    }
}
