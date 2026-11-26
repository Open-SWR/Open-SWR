using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 2: hold or evacuate the own systems with an incoming force, then the defence; hands the threatened systems to
/// the attack and the carriers. Also keeps the watch starts of the espionage on the own high-value border systems (the
/// mission step sends the watches).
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
        // Measurement (aimatch only; no effect on play).
        ai.WatchThreats(c.Game, c.K);
        if (ai.Recorder is not null)
        {
            ai.Recorder.Step = "other";
        }
    }

    /// <summary>Forgets the watch starts older than <see cref="WatchDays"/>.</summary>
    internal void PruneWatched(GameState game)
    {
        foreach (uint key in _watched.Where(e => game.Day - e.Value >= WatchDays).Select(e => e.Key).ToList())
        {
            _watched.Remove(key);
        }
    }

    /// <summary>
    /// Hold or evacuate (after rule 1, before rule 2). Hold: the idle own fleets that arrive in time go there, nearest
    /// first, until the own known strength there reaches <see cref="HoldFactor"/> x the force (rule 2 and the garrison
    /// targets take the system first). Evacuate: the idle own fleets there, the free characters there and the troops
    /// beyond 1 leave for the nearest own system without an incoming force or known enemy fleets.
    /// </summary>
    internal void HoldOrEvacuate(GameState game, Known known, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        foreach (Incoming? incoming in ai.Incomings.Values
            .OrderByDescending(x => ai.SystemValues.Values.GetValueOrDefault(x.System.Ref)).ThenBy(x => x.System.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            StarSystem system = incoming.System;
            if (incoming.Hold)
            {
                int mine = ai.Queries.Fleets(game).Where(f => f.Container == system)
                    .Sum(f => known.Strength(f, ai.Side));
                foreach (Fleet? fleet in ai.Queries.Fleets(game)
                    .Where(f => f.Container is StarSystem at && at != system && !ai.Incomings.ContainsKey(at)
                        && ai.Queries.Idle(game, f, used)
                        && Orders.TravelDays(game, at, system, Orders.Speed(game, f)) < incoming.Days)
                    .OrderBy(f => Orders.TravelDays(game, (StarSystem)f.Container!, system, Orders.Speed(game, f)))
                    .ThenBy(f => f.Key).ToList())
                {
                    if (known.Strength(system, ai.Side) + mine >= HoldFactor * incoming.Force || !ai.Desk.Room)
                    {
                        break;
                    }

                    if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, system), used))
                    {
                        mine += known.Strength(fleet, ai.Side);
                    }
                }
                foreach (Fleet? fleet in ai.Queries.Fleets(game).Where(f => f.Container == system))
                {
                    // The holders stay.
                    used.Claim(fleet);
                }

                continue;
            }
            StarSystem? safe = own
                .Where(o => o != system && !ai.Incomings.ContainsKey(o) && known.Fleets(o, ai.Enemy).Count == 0)
                .OrderBy(o => Orders.Distance(o, system)).ThenBy(o => o.Key).FirstOrDefault();
            if (safe is null)
            {
                continue;
            }

            foreach (Fleet? fleet in ai.Queries.Fleets(game)
                .Where(f => f.Container == system && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, safe), used))
                {
                    break;
                }
            }

            foreach (Character? character in system.Contents.OfType<Character>()
                .Where(c => ai.Queries.Free(c, used)).OrderBy(c => c.Key).ToList())
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, character, safe), used))
                {
                    break;
                }
            }

            List<GameObject> troops = system.Contents
                .Where(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable && !t.Enroute && !used.Contains(t))
                .OrderBy(t => t.Key).Skip(1).ToList();
            foreach (GameObject? troop in troops)
            {
                if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, safe), used))
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// The watch targets: own high-value border systems, top <see cref="WatchTop"/> by priority, not watched within
    /// <see cref="WatchDays"/>.
    /// </summary>
    internal List<StarSystem> WatchTargets(GameState game, Known known)
    {
        List<StarSystem> enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .ToList();
        List<StarSystem> places = ai.EnemyPlaces(game, known);
        return [.. ai.Queries.Own(game)
            .Where(s => ai.SystemValues.HighValue(s)
                && enemies.Any(e => Orders.TravelDays(game, s, e, 100) <= ReachDays))
            .Select(s => (s, p: ai.SystemValues.Values.GetValueOrDefault(s.Ref)
                * (1 + ai.SystemValues.Threat(game, known, s, places))))
            .OrderByDescending(x => x.p).ThenBy(x => x.s.Key).Take(WatchTop).Select(x => x.s)
            .Where(s => !_watched.TryGetValue(s.Ref, out int day) || game.Day - day >= WatchDays)];
    }

    /// <summary>Records the watch start of a system.</summary>
    internal void MarkWatched(StarSystem system, int day) => _watched[system.Ref] = day;

    /// <summary>
    /// Rule 2: an own system with known enemy fleets (seen there, or seen Enroute there: the FleetsEnroute map filter's
    /// reading) where the own fleets' known strength is below the enemy's gets the nearest idle own fleet that brings
    /// it level; if none would, the own idle fleets there leave for the nearest own system without known enemy fleets.
    /// Every own fleet at a threatened system is then committed for the day (rule 4 does not gather it); returns the
    /// threatened systems.
    /// </summary>
    internal List<StarSystem> Defence(GameState game, Known known, Claims used)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        List<StarSystem> threatened = own.Where(s => known.Fleets(s, ai.Enemy).Count > 0).ToList();
        return DefenceV6(game, known, used, own, threatened);
    }

    /// <summary>Rule 2 by the known strength sums.</summary>
    List<StarSystem> DefenceV6(
        GameState game, Known known, Claims used, List<StarSystem> own, List<StarSystem> threatened)
    {
        int Enemies(StarSystem at) => known.Fleets(at, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy));
        int Mine(StarSystem at) =>
            ai.Queries.Fleets(game).Where(f => f.Container == at).Sum(f => known.Strength(f, ai.Side));
        foreach (Fleet? fleet in ai.Queries.Fleets(game)
            .Where(f => f.Container is StarSystem x && threatened.Contains(x) && Mine(x) >= Enemies(x)).ToList())
        {
            used.Claim(fleet);
        }

        foreach (StarSystem system in threatened)
        {
            if (!ai.Desk.Room)
            {
                break;
            }

            int enemy = Enemies(system), mine = Mine(system);
            if (mine >= enemy)
            {
                continue;
            }

            Fleet? help = ai.Queries.Fleets(game)
                .Where(f => f.Container is StarSystem x && !threatened.Contains(x) && ai.Queries.Idle(game, f, used)
                    && mine + known.Strength(f, ai.Side) >= enemy)
                .OrderBy(f => Orders.Distance((StarSystem)f.Container!, system)).ThenBy(f => f.Key).FirstOrDefault();
            if (help is not null && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, help, system), used))
            {
                continue;
            }

            StarSystem? safe = own.Where(x => x != system && !threatened.Contains(x))
                .OrderBy(x => Orders.Distance(x, system)).ThenBy(x => x.Key).FirstOrDefault();
            if (safe is null)
            {
                continue;
            }

            foreach (Fleet? fleet in ai.Queries.Fleets(game)
                .Where(f => f.Container == system && ai.Queries.Idle(game, f, used)).OrderBy(f => f.Key).ToList())
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, safe), used);
            }
        }
        foreach (Fleet? fleet in ai.Queries.Fleets(game)
            .Where(f => f.Container is StarSystem x && threatened.Contains(x)))
        {
            used.Claim(fleet);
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
        if (j["watched"] is JsonArray watched)
        {
            foreach (JsonNode? entry in watched)
            {
                _watched[(uint)entry![0]!] = (int)entry[1]!;
            }
        }
    }
}
