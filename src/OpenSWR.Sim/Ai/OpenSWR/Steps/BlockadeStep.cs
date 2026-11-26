using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Idle fleets take station in the orbit of the enemy systems that hold the most known mines and refineries. A
/// foreign fleet in orbit blockades a system, and a blockade suspends every facility there, so the enemy's maintenance
/// capacity and its production in that system stop while the fleet stays. A blockade goes only where the fleet is clearly
/// stronger than the enemy fleets and fighters known there, and the fleet goes home when a stronger enemy fleet is seen there
/// or the system is no longer the enemy's.
/// Views and own data only; the existing Move order path; no draws.
/// Run by the attack, after the strikes of the hunt and before the swarm.
/// </summary>
internal sealed class BlockadeStep(OpenSWRController ai) : IAiPersisted
{
    /// <summary>The fleets on a blockade, each with its system (saved as "blockades").</summary>
    readonly SortedDictionary<uint, StarSystem> _blockades = [];

    /// <summary>The fleets on a blockade now.</summary>
    internal IReadOnlyCollection<uint> FleetRefs => _blockades.Keys;

    /// <summary>The known mines and refineries of the enemy in a system.</summary>
    int EnemyEconomy(Known k, StarSystem s) => k.Contents(s).Count(v => v.Owner == ai.Enemy && v.In(Families.Mine, Families.RefineryEnd));

    /// <summary>True in the days in which the blockades are wider and also aim at the enemy's yards.</summary>
    bool EarlyBlockading(GameState game) => game.Day < EarlyBlockadeDays;

    /// <summary>The blockade value of an enemy system: its known mines and refineries; early on also its shipyards, training facilities and construction yards, since a blockade stops the enemy's ship and troop production there.</summary>
    int BlockadeValue(GameState game, Known k, StarSystem s) => EnemyEconomy(k, s)
        + (EarlyBlockading(game) ? k.Contents(s).Count(v => v.Owner == ai.Enemy && v.In(Families.Shipyard, Families.ConstructionYard + 1)) : 0);

    /// <summary>
    /// The blockades' turn, after the strikes and before the swarm (fleets on a blockade are put in <paramref name="used"/>, so
    /// the swarm leaves them alone). First the blockades whose system is no longer the enemy's, or where the view shows enemy
    /// fleets stronger than the blockade, go to the nearest base. Then the enemy systems with the most known mines and refineries
    /// get the weakest idle fleet near enough that is <see cref="HuntFactor"/> times the enemy's known strength in space there,
    /// the one with the fewest troops aboard first.
    /// </summary>
    internal void BlockadeFleets(GameState game, Known k, Claims used, List<StarSystem> bases)
    {
        if (!ai.IsEmpire)
        {
            return;
        }

        var all = ai.Queries.Fleets(game).Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        foreach (var r in _blockades.Keys.Where(r => all.All(f => f.Ref != r)).ToList())
        {
            _blockades.Remove(r);
        }

        foreach (Fleet? f in all.Where(f => _blockades.ContainsKey(f.Ref)).OrderBy(f => f.Key).ToList())
        {
            StarSystem at = _blockades[f.Ref];
            bool held = Knowledge.See(game, at, ai.Side).Owner == ai.Enemy && ai.Hunt.SpaceStrength(k, at) <= k.Strength(f, ai.Side);
            if (held)
            {
                // still at a base (the first order did not go through): ordered again
                if (f.Container is StarSystem { } home && home.Owner == ai.Side && ai.Queries.Idle(game, f, used))
                {
                    ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, at), used);
                }

                used.Claim(f);
                continue;
            }
            if (f.Container is StarSystem { } own && own.Owner == ai.Side && !f.Enroute)
            { _blockades.Remove(f.Ref); continue; }
            if (ai.Queries.Idle(game, f, used) && bases.OrderBy(b => Orders.Distance(b, (StarSystem)f.Container!)).ThenBy(b => b.Key).FirstOrDefault() is { } back
                && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, f, back), used))
            {
                _blockades.Remove(f.Ref);
            }

            used.Claim(f);
        }

        bool early = EarlyBlockading(game);
        int limit = all.Count / (early ? EarlyBlockadeShare : BlockadeShareWide);
        // early on, not the system the view places the enemy HQ in (fleets in its orbit make it relocate)
        GameObject? hqAt = EarlyBlockading(game) && HqObject(game) is { } hq && !Knowledge.See(game, hq, ai.Side).Destroyed ? Knowledge.Location(game, hq, ai.Side) : null;
        var targets = game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy && !_blockades.ContainsValue(s)
                && !ai.Unscouted(game, s) && BlockadeValue(game, k, s) > 0 && s != hqAt)
            .OrderByDescending(s => BlockadeValue(game, k, s)).ThenBy(s => s.Key).ToList();
        foreach (StarSystem? target in targets)
        {
            if (!ai.Desk.Room || _blockades.Count >= limit)
            {
                break;
            }

            double needed = HuntFactor * ai.Hunt.SpaceStrength(k, target);
            Fleet? fleet = all.Where(f => !_blockades.ContainsKey(f.Ref) && !ai.Hunt.FleetHunters.Contains(f.Ref) && !ai.Hunt.Rallied.ContainsKey(f.Ref) && ai.Queries.Idle(game, f, used)
                    && f.Container is StarSystem { } at && at.Owner == ai.Side && Orders.TravelDays(game, at, target, Orders.Speed(game, f)) <= BlockadeTravelDays
                    && k.Strength(f, ai.Side) >= Math.Max(1, needed))
                .OrderBy(f => f.Contents.Sum(x => x.Contents.Count(t => AiQueries.OwnTroop(t, ai.Side)))).ThenBy(f => k.Strength(f, ai.Side)).ThenBy(f => f.Key)
                .FirstOrDefault();
            if (fleet is null || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, target), used))
            {
                continue;
            }

            _blockades[fleet.Ref] = target;
            ai.Board.Groups.RemoveAll(g => g.Fleet == fleet.Ref); // it leaves its swarm group
            used.Claim(fleet);
            if (ai.Recorder is not null)
            {
                ai.Recorder.BlockadesSent++;
            }
        }
    }

    /// <inheritdoc/>
    public void Save(JsonObject j)
    {
        if (_blockades.Count > 0)
        {
            j["blockades"] = new JsonArray([.. _blockades.Select(e => (JsonNode)new JsonArray(e.Key, e.Value.Ref))]);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject j)
    {
        if (j["blockades"] is JsonArray a)
        {
            foreach (JsonNode? e in a)
            {
                _blockades[(uint)e![0]!] = game.Systems.First(s => s.Ref == (uint)e[1]!);
            }
        }
    }
}
