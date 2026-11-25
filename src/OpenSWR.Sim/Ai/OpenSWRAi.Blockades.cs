using OpenSWR.Data.Dat;
using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Blockades: idle fleets take station in the orbit of the enemy systems that hold the most known mines and refineries. A
/// foreign fleet in orbit blockades a system, and a blockade suspends every facility there, so the enemy's maintenance
/// capacity and its production in that system stop while the fleet stays. A blockade goes only where the fleet is clearly
/// stronger than the enemy fleets and fighters known there, and the fleet goes home when a stronger enemy fleet is seen there
/// or the system is no longer the enemy's.
/// Views and own data only; the existing Move order path; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Blockades: of the side's fleets at most one in this many is on a blockade; a blockade is at most this many days from its base.</summary>
    public const int BlockadeShare = 4, BlockadeTravelDays = 30;

    /// <summary>The fleets on a blockade, each with its system (saved as "blockades").</summary>
    readonly SortedDictionary<uint, StarSystem> _blockades = [];

    /// <summary>BlockadePass (Empire side): an own blockade fleet does not make its system an attack in progress.</summary>
    bool BlockadePassing(Fleet f) => On(V7.BlockadePass) && Side == Owner.Empire && _blockades.ContainsKey(f.Ref);

    /// <summary>
    /// GunBlockades: late in the game the battle float weighs the enemy's whole system, guns and troops too, so a blockade goes and
    /// stays only where its fleet would not withdraw at once.
    /// </summary>
    bool Stays(GameState game, Known k, StarSystem s, Fleet f) => !On(V7.GunBlockades) || !LateGame(game) || k.Strength(f, Side) >= k.Strength(s, Enemy);

    /// <summary>Measurement: blockades sent, and the fleets on a blockade now.</summary>
    public int BlockadesSent { get; private set; }
    public IReadOnlyCollection<uint> BlockadeFleetRefs => _blockades.Keys;

    /// <summary>The known mines and refineries of the enemy in a system.</summary>
    int EnemyEconomy(Known k, StarSystem s) => k.Contents(s).Count(v => v.Owner == Enemy && v.In(Families.Mine, Families.RefineryEnd));

    /// <summary>EarlyBlockades: the days in which the blockades are wider and also aim at the enemy's yards.</summary>
    public const int EarlyBlockadeDays = 400, EarlyBlockadeShare = 2, LongEarlyBlockadeDays = 600;

    /// <summary>BlockadeThird: of the side's fleets at most one in this many is on a blockade.</summary>
    public const int BlockadeShareWide = 3;

    bool EarlyBlockading(GameState game) => On(V7.EarlyBlockades) && game.Day < EarlyBlockadeDays;

    /// <summary>The blockade value of an enemy system: its known mines and refineries; EarlyBlockades early on, and YardBlockades all game, also its shipyards, training facilities and construction yards, since a blockade stops the enemy's ship and troop production there.</summary>
    int BlockadeValue(GameState game, Known k, StarSystem s) => EnemyEconomy(k, s)
        + (EarlyBlockading(game) || On(V7.YardBlockades) ? k.Contents(s).Count(v => v.Owner == Enemy && v.In(Families.Shipyard, Families.ConstructionYard + 1)) : 0);

    /// <summary>
    /// The blockades' turn, after the strikes and before the swarm (fleets on a blockade are put in <paramref name="used"/>, so
    /// the swarm leaves them alone). First the blockades whose system is no longer the enemy's, or where the view shows enemy
    /// fleets stronger than the blockade, go to the nearest base. Then the enemy systems with the most known mines and refineries
    /// get the weakest idle fleet near enough that is <see cref="HuntFactor"/> times the enemy's known strength in space there,
    /// the one with the fewest troops aboard first.
    /// </summary>
    void BlockadeFleets(GameState game, Known k, HashSet<GameObject> used, List<StarSystem> bases)
    {
        if (!On(V7.Blockades)) return;
        var all = Fleets(game).Where(f => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        foreach (var r in _blockades.Keys.Where(r => all.All(f => f.Ref != r)).ToList()) _blockades.Remove(r);

        foreach (var f in all.Where(f => _blockades.ContainsKey(f.Ref)).OrderBy(f => f.Key).ToList())
        {
            var at = _blockades[f.Ref];
            bool held = Knowledge.See(game, at, Side).Owner == Enemy && SpaceStrength(k, at) <= k.Strength(f, Side) && !Pinned(game, at) && Stays(game, k, at, f);
            if (held)
            {
                // still at a base (the first order did not go through): ordered again
                if (f.Container is StarSystem { } home && home.Owner == Side && Idle(game, f, used)) Issue(game, Move(Side, f, at), used);
                used.Add(f);
                continue;
            }
            if (f.Container is StarSystem { } own && own.Owner == Side && !f.Enroute) { _blockades.Remove(f.Ref); continue; }
            if (Idle(game, f, used) && bases.OrderBy(b => Orders.Distance(b, (StarSystem)f.Container!)).ThenBy(b => b.Key).FirstOrDefault() is { } back
                && Issue(game, Move(Side, f, back), used)) _blockades.Remove(f.Ref);
            used.Add(f);
        }

        // LateBlockadeHalf: late in the game up to half of the fleets blockade; LongEarlyBlockade: the early share until LongEarlyBlockadeDays
        bool early = EarlyBlockading(game) || (On(V7.LongEarlyBlockade) && game.Day < LongEarlyBlockadeDays);
        int limit = all.Count / (early || (On(V7.LateBlockadeHalf) && LateGame(game)) ? EarlyBlockadeShare : On(V7.BlockadeThird) ? BlockadeShareWide : BlockadeShare);
        // EarlyBlockades: not the system the view places the enemy HQ in (fleets in its orbit make it relocate)
        var hqAt = EarlyBlockading(game) && HqObject(game) is { } hq && !Knowledge.See(game, hq, Side).Destroyed ? Knowledge.Location(game, hq, Side) : null;
        var targets = game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy && !_blockades.ContainsValue(s)
                && !Unscouted(game, s) && BlockadeValue(game, k, s) > 0 && !Pinned(game, s) && s != hqAt
                && !(On(V7.SiegeNoBlockade) && s == _siege)) // SiegeNoBlockade: the HQ siege target is left to the siege groups
            .OrderByDescending(s => BlockadeValue(game, k, s)).ThenBy(s => s.Key).ToList();
        // HqBlockade: the HQ siege target goes first, whatever its economy (a blockaded HQ does not relocate)
        if (On(V7.HqBlockade) && Sieging && SiegeTarget(game) is { } pin && Knowledge.See(game, pin, Side) is { Owner: var pinOwner, Destroyed: false } && pinOwner == Enemy
            && !_blockades.ContainsValue(pin) && !Pinned(game, pin))
        {
            targets.Remove(pin);
            targets.Insert(0, pin);
        }
        foreach (var target in targets)
        {
            if (!Room || _blockades.Count >= limit) break;
            double needed = HuntFactor * SpaceStrength(k, target);
            var fleet = all.Where(f => !_blockades.ContainsKey(f.Ref) && !_hunters.ContainsKey(f.Ref) && !_rallied.ContainsKey(f.Ref) && Idle(game, f, used)
                    && f.Container is StarSystem { } at && at.Owner == Side && Orders.TravelDays(game, at, target, Orders.Speed(game, f)) <= BlockadeTravelDays
                    && k.Strength(f, Side) >= Math.Max(1, needed) && Stays(game, k, target, f))
                .OrderBy(f => f.Contents.Sum(x => x.Contents.Count(t => OwnTroop(t, Side)))).ThenBy(f => k.Strength(f, Side)).ThenBy(f => f.Key)
                // BlockadeOdds: against known enemy fleets or fighters the fleet must also win the predicted battle (the launch bar)
                .FirstOrDefault(f => !On(V7.BlockadeOdds) || NoSpaceDefence(k, target) || PredictSpace(game, k, target, [f], k.Fleets(target, Enemy)).Win >= 0.7);
            if (fleet is null || !Issue(game, Move(Side, fleet, target), used)) continue;
            _blockades[fleet.Ref] = target;
            _groups.RemoveAll(g => g.Fleet == fleet.Ref); // it leaves its swarm group
            used.Add(fleet);
            BlockadesSent++;
        }
    }

    /// <summary>BlockadeOdds: the view shows no enemy fleet and no enemy fighters in the system.</summary>
    bool NoSpaceDefence(Known k, StarSystem s) =>
        k.Fleets(s, Enemy).Count == 0 && !k.Contents(s).Any(v => v.Owner == Enemy && Family.Of(v.Object.Type) is >= Families.Fighter and < Families.Headquarters);

    void SaveBlockades(JsonObject j)
    {
        if (_blockades.Count > 0) j["blockades"] = new JsonArray([.. _blockades.Select(e => (JsonNode)new JsonArray(e.Key, e.Value.Ref))]);
    }

    void LoadBlockades(GameState game, JsonObject j)
    {
        if (j["blockades"] is JsonArray a) foreach (var e in a) _blockades[(uint)e![0]!] = game.Systems.First(s => s.Ref == (uint)e[1]!);
    }
}
