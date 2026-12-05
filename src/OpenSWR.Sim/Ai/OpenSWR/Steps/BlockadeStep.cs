using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Idle fleets take station in the orbit of the enemy systems that hold the most known mines and refineries. A
/// foreign fleet in orbit blockades a system, and a blockade suspends every facility there, so the enemy's maintenance
/// capacity and its production in that system stop while the fleet stays. A blockade goes only where the fleet is
/// clearly stronger than the enemy fleets and fighters known there, and the fleet goes home when a stronger enemy fleet
/// is seen there or the system is no longer the enemy's.
/// Views and own data only; the existing Move order path; no draws.
/// Run by the attack, after the strikes of the hunt and before the swarm.
/// </summary>
internal sealed class BlockadeStep(OpenSWRController ai) : IAiPersisted
{
    /// <summary>A blockade is at most this many days from its base.</summary>
    public const int BlockadeTravelDays = 30;

    /// <summary>Number of days in which the blockades are wider and also aim at the enemy's yards.</summary>
    public const int EarlyBlockadeDays = 400;
    /// <summary>Early days: the blockade limit is the candidate count divided by this share.</summary>
    public const int EarlyBlockadeShare = 2;

    /// <summary>Of the side's fleets at most one in this many is on a blockade.</summary>
    public const int BlockadeShareWide = 3;

    /// <summary>The fleets on a blockade, each with its system (saved as "blockades").</summary>
    readonly SortedDictionary<uint, StarSystem> _blockades = [];

    /// <summary>The fleets on a blockade now.</summary>
    internal IReadOnlyCollection<uint> FleetRefs => _blockades.Keys;

    /// <summary>The known mines and refineries of the enemy in a system.</summary>
    int EnemyEconomy(Known known, StarSystem system) =>
        known.Contents(system).Count(v => v.Owner == ai.Enemy && v.In(Families.Mine, Families.RefineryEnd));

    /// <summary>
    /// True in the days in which the blockades are wider and also aim at the enemy's yards; the Empire only, the
    /// Alliance's blockades never depend on the game day.
    /// </summary>
    bool EarlyBlockading(GameState game) => ai.IsEmpire && game.Day < EarlyBlockadeDays;

    /// <summary>
    /// The blockade value of an enemy system: its known mines and refineries; early on also its shipyards, training
    /// facilities and construction yards, since a blockade stops the enemy's ship and troop production there.
    /// </summary>
    int BlockadeValue(GameState game, Known known, StarSystem system) => EnemyEconomy(known, system)
        + (EarlyBlockading(game)
            ? known.Contents(system).Count(v => v.Owner == ai.Enemy
                && v.In(Families.Shipyard, Families.ConstructionYard + 1))
            : 0);

    /// <summary>
    /// The blockades' turn, after the strikes and before the swarm (fleets on a blockade are put in <paramref
    /// name="used"/>, so the swarm leaves them alone). First the blockades whose system is no longer the enemy's, or
    /// where the view shows enemy fleets stronger than the blockade, go to the nearest base. Then the enemy systems
    /// with the most known mines and refineries get the weakest idle fleet near enough that is <see
    /// cref="HuntStep.HuntFactor"/> times the enemy's known strength in space there, the one with the fewest troops
    /// aboard first.
    /// </summary>
    internal void BlockadeFleets(GameState game, Known known, Claims used, List<StarSystem> bases)
    {
        bool allianceBlockade = ai.On(V7.AllianceBlockade);
        // Without the flag the Alliance only counts its free fleets, and only when measured.
        if (!ai.IsEmpire && !allianceBlockade && ai.Recorder is null)
        {
            return;
        }

        var all = ai.Queries.Fleets(game)
            .Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        foreach (uint gone in _blockades.Keys.Where(r => all.All(f => f.Ref != r)).ToList())
        {
            _blockades.Remove(gone);
        }

        foreach (Fleet? fleet in all.Where(f => _blockades.ContainsKey(f.Ref)).OrderBy(f => f.Key).ToList())
        {
            StarSystem at = _blockades[fleet.Ref];
            bool held = Knowledge.See(game, at, ai.Side).Owner == ai.Enemy
                && ai.Hunt.SpaceStrength(known, at) <= known.Strength(fleet, ai.Side);
            if (held)
            {
                // Still at a base (the first order did not go through): ordered again.
                if (fleet.Container is StarSystem { } home && home.Owner == ai.Side
                    && ai.Queries.Idle(game, fleet, used))
                {
                    ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, at), used);
                }

                used.Claim(fleet);
                continue;
            }
            if (fleet.Container is StarSystem { } own && own.Owner == ai.Side && !fleet.Enroute)
            {
                _blockades.Remove(fleet.Ref);
                continue;
            }
            if (ai.Queries.Idle(game, fleet, used)
                && bases.OrderBy(b => Orders.Distance(b, (StarSystem)fleet.Container!)).ThenBy(b => b.Key)
                    .FirstOrDefault() is { } back
                && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, back), used))
            {
                _blockades.Remove(fleet.Ref);
            }

            used.Claim(fleet);
        }

        bool early = EarlyBlockading(game);
        int limit = all.Count / (early ? EarlyBlockadeShare : BlockadeShareWide);
        // Early on, not the system the view places the enemy HQ in (fleets in its orbit make it relocate).
        GameObject? hqAt = EarlyBlockading(game) && AiQueries.HqObject(game) is { } hq
            && !Knowledge.See(game, hq, ai.Side).Destroyed
            ? Knowledge.Location(game, hq, ai.Side)
            : null;
        var targets = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy
                && !_blockades.ContainsValue(s)
                && !ai.Queries.Unscouted(game, s) && BlockadeValue(game, known, s) > 0 && s != hqAt)
            .OrderByDescending(s => BlockadeValue(game, known, s)).ThenBy(s => s.Key).ToList();
        if (!ai.IsEmpire && ai.Recorder is not null)
        {
            // Measurement only.
            ai.Recorder.BlockadeCandidateSum += all.Count(f => targets.Any(t => CanTake(game, known, used, f, t)));
            ai.Recorder.BlockadeDecisions++;
        }

        if (!ai.IsEmpire && !allianceBlockade)
        {
            return;
        }

        foreach (StarSystem? target in targets)
        {
            if (!ai.Desk.Room || _blockades.Count >= limit)
            {
                break;
            }

            Fleet? fleet = all.Where(f => CanTake(game, known, used, f, target))
                .OrderBy(f => f.Contents.Sum(x => x.Contents.Count(t => AiQueries.OwnTroop(t, ai.Side))))
                .ThenBy(f => known.Strength(f, ai.Side)).ThenBy(f => f.Key)
                .FirstOrDefault();
            if (fleet is null || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, target), used))
            {
                continue;
            }

            _blockades[fleet.Ref] = target;
            // It leaves its swarm group.
            ai.Board.Groups.RemoveAll(g => g.Fleet == fleet.Ref);
            used.Claim(fleet);
            if (ai.Recorder is not null)
            {
                ai.Recorder.BlockadesSent++;
            }
        }
    }

    /// <summary>
    /// The fleet may blockade the target: idle at an own base, not on a blockade, a strike or a rally, near enough and
    /// <see cref="HuntStep.HuntFactor"/> times the enemy's known strength in space there. The Alliance also keeps the
    /// fleets of its attack groups and the fleets carrying Luke or Mon Mothma.
    /// </summary>
    bool CanTake(GameState game, Known known, Claims used, Fleet f, StarSystem target) =>
        !_blockades.ContainsKey(f.Ref) && !ai.Hunt.FleetHunters.Contains(f.Ref)
        && !ai.Hunt.Rallied.ContainsKey(f.Ref) && ai.Queries.Idle(game, f, used)
        && f.Container is StarSystem { } at && at.Owner == ai.Side
        && Orders.TravelDays(game, at, target, Orders.Speed(game, f)) <= BlockadeTravelDays
        && known.Strength(f, ai.Side) >= Math.Max(1, HuntStep.HuntFactor * ai.Hunt.SpaceStrength(known, target))
        && (ai.IsEmpire || (ai.Board.Groups.All(g => g.Fleet != f.Ref) && !CarriesLeader(f)));

    /// <summary>Luke or Mon Mothma is in the fleet or aboard one of its ships.</summary>
    internal static bool CarriesLeader(Fleet fleet) =>
        fleet.Contents.Concat(fleet.Contents.SelectMany(x => x.Contents)).Any(x => x.Ref is Refs.Luke or Refs.Mothma);

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (_blockades.Count > 0)
        {
            json["blockades"] = new JsonArray([.. _blockades.Select(e => (JsonNode)new JsonArray(e.Key, e.Value.Ref))]);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        if (json["blockades"] is JsonArray blockades)
        {
            foreach (JsonNode? entry in blockades)
            {
                _blockades[(uint)entry![0]!] = game.Systems.First(s => s.Ref == (uint)entry[1]!);
            }
        }
    }
}
