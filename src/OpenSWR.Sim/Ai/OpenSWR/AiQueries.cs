using OpenSWR.Data.Dat;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SectorMap = OpenSWR.Sim.Ai.OpenSWRController.SectorMap;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The stateless queries of one OpenSWR controller over its own objects and its side's views: own systems and fleets, troops to
/// keep and to spare, free characters and units, the late game, the sector map. They hold nothing between calls.
/// </summary>
internal sealed class AiQueries(OpenSWRController ai)
{
    /// <summary>Own systems, not destroyed, in key order.</summary>
    internal List<StarSystem> Own(GameState game) => [.. game.Systems.Where(s => s.Owner == ai.Side && !s.Destroyed).OrderBy(s => s.Key)];

    /// <summary>Own Existing fleets in systems.</summary>
    internal IEnumerable<Fleet> Fleets(GameState game) => game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).Where(f => f.Owner == ai.Side && f.Existing);

    /// <summary>An own fleet free to move: Usable, not Enroute, in a system, with a ship and a speed.</summary>
    internal bool Idle(GameState game, Fleet f, Claims used) =>
        !used.Contains(f) && f.Usable && !f.Enroute && f.Container is StarSystem && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing) && Orders.Speed(game, f) > 0;

    /// <summary>An Existing troop of the side.</summary>
    internal static bool OwnTroop(GameObject x, Owner side) => Family.IsTroop(x.Type) && x.Owner == side && x.Existing;

    /// <summary>
    /// Troops an own system keeps: the garrison requirement when at risk (at least 1), else 1 in a populated system; a defended system
    /// at least its target garrison.
    /// </summary>
    internal int Keep(StarSystem s) => Math.Max(Garrison(s), ai.Need.Defend.GetValueOrDefault(s));

    /// <summary>Rule 1's garrison of an own system: the garrison requirement when at risk (at least 1), else 1 in a populated system (rim-first rule: 1 in an unpopulated rim system, the drop's troop).</summary>
    internal int Garrison(StarSystem s) => !s.Populated ? (!s.Sector.IsCore ? 1 : 0) : AtRisk(s) ? Math.Max(1, s.GarrisonRequirement) : 1;

    /// <summary>Known enemy troops at a system: the enemy's troops the side's view shows there.</summary>
    internal int EnemyTroops(Known k, StarSystem s) => k.Contents(s).Count(v => v.Owner == ai.Enemy && v.In(Families.Troop, Families.CapitalShip));

    /// <summary>Attack troops for a target: 1.5 x the known enemy troops there + 1, at least 2.</summary>
    internal int AttackTroopsFor(Known k, StarSystem target) => Math.Max(2, (int)Math.Ceiling(1.5 * EnemyTroops(k, target)) + 1);

    /// <summary>Own troops: Existing, anywhere (in systems, aboard ships, under construction).</summary>
    internal int OwnTroops(GameState game) => game.Created.Count(o => OwnTroop(o, ai.Side));

    /// <summary>An own populated system below the safe support share or in uprising.</summary>
    internal bool AtRisk(StarSystem s) => s.Populated && (s.SupportFor(ai.Side) < OpenSWRController.SafeShare || s.Uprising);

    /// <summary>The order troops leave in: key order; with an assault's game the highest attack strength first.</summary>
    internal List<GameObject> Leaving(GameState? assault, IEnumerable<GameObject> troops) => assault is not null
        ? [.. troops.OrderByDescending(x => TroopAttack(assault, x)).ThenBy(x => x.Key)]
        : [.. troops.OrderBy(x => x.Key)];

    /// <summary>A troop's attack strength from its definition (0 when unknown).</summary>
    internal static int TroopAttack(GameState game, GameObject troop) => game.Definitions.Resolve(troop.Type)?.GetOrZero(SdField.TroopAttackStrength) ?? 0;

    /// <summary>
    /// Own troops in the system beyond <see cref="Keep"/> that can leave now; for an assault's loading (<paramref name="assault"/>
    /// given) the highest attack strength leaves first.
    /// </summary>
    internal List<GameObject> Spare(StarSystem s, Claims used, GameState? assault = null)
    {
        List<GameObject> ready = Leaving(assault, s.Contents.Where(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)));
        int extra = Extra(s, used, Keep(s));
        return [.. ready.Take(Math.Clamp(extra, 0, ready.Count))];
    }

    /// <summary>
    /// Own troops in the system beyond <paramref name="keep"/>. Every own troop counts, also those still arriving; for the Empire side only
    /// the Usable troops sitting there count (only they give military control), and a system the side holds only by its troops (support
    /// control not its own) keeps at least 1, so the troop that holds it never leaves before its relief arrives.
    /// </summary>
    internal int Extra(StarSystem s, Claims used, int keep)
    {
        int all = s.Contents.Count(x => OwnTroop(x, ai.Side) && !used.Contains(x)) - keep;
        if (!ai.IsEmpire)
        {
            return all;
        }

        int sitting = s.Contents.Count(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x));
        int floor = s.Control.Support == ai.Side ? 0 : 1;
        return Math.Min(all, sitting - Math.Max(keep, floor));
    }

    /// <summary>Own troops aboard a fleet's ships that can leave now.</summary>
    internal List<GameObject> FleetTroops(Fleet f, Claims used) =>
        [.. f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing).SelectMany(x => x.Contents)
            .Where(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)).OrderBy(x => x.Key)];

    /// <summary>Own Usable troops aboard the group's Usable capital ships.</summary>
    internal int TroopsAboard(IEnumerable<Fleet> group) =>
        group.SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type) && x.Usable).Sum(x => x.Contents.Count(y => OwnTroop(y, ai.Side) && y.Usable));

    /// <summary>A fleet with own Usable troops aboard a Usable capital ship.</summary>
    internal bool Carrying(Fleet f) => f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Usable && x.Contents.Any(y => OwnTroop(y, ai.Side) && y.Usable));

    /// <summary>The late game: from LateDay (the Empire: LaterLateDay), or once the side owns LateSystems systems (the Empire: NinetySystems).</summary>
    internal bool LateGame(GameState game) => game.Day >= (ai.IsEmpire ? OpenSWRController.LaterLateDay : OpenSWRController.LateDay) || Own(game).Count >= (ai.IsEmpire ? OpenSWRController.NinetySystems : OpenSWRController.LateSystems);

    /// <summary>
    /// Home sector: the Empire's is Coruscant's sector, the Alliance's its HQ system's (else its first own system's). Rings: a
    /// breadth-first walk from the home sector where a sector's neighbours are the sectors within 1.5 x the distance to its nearest
    /// one (Inferred, openswr's own choice: the game has no sector adjacency); a sector the walk misses joins one ring above the
    /// reached sector nearest to it. Power base: the home sector and every sector where the side owns a majority of the populated
    /// systems its views know of. Frontier: the sectors outside the power base next to a power-base sector (the walk's neighbour
    /// relation, from the power-base sector).
    /// </summary>
    internal SectorMap Sectors(GameState game)
    {
        var all = game.Systems.Select(s => s.Sector).Distinct().OrderBy(x => x.Ref).ToList();
        Sector? home = ai.Side == Owner.Empire ? game.Known.Coruscant?.Sector
            : game.HeadquartersSystem is { Owner: var o } hq && o == ai.Side ? hq.Sector : Own(game).FirstOrDefault()?.Sector;
        var ring = new Dictionary<Sector, int>();
        static int D(Sector a, Sector b)
        {
            int dx = a.Definition.X - b.Definition.X, dy = a.Definition.Y - b.Definition.Y;
            return Orders.Isqrt(dx * dx + dy * dy);
        }
        var near = all.ToDictionary(a => a, a => all.Where(b => b != a).Select(b => D(a, b)).DefaultIfEmpty(0).Min());
        bool Next(Sector a, Sector b) => a != b && D(a, b) * 2 <= near[a] * 3;
        if (home is not null)
        {
            ring[home] = 0;
            var queue = new Queue<Sector>([home]);
            while (true)
            {
                while (queue.Count > 0)
                {
                    Sector a = queue.Dequeue();
                    foreach (Sector? b in all.Where(b => !ring.ContainsKey(b) && Next(a, b)))
                    {
                        ring[b] = ring[a] + 1;
                        queue.Enqueue(b);
                    }
                }
                var missed = all.Where(b => !ring.ContainsKey(b)).ToList();
                if (missed.Count == 0)
                {
                    break;
                }

                (Sector? from, Sector? to) = missed.SelectMany(b => ring.Keys.Select(a => (a, b))).OrderBy(p => D(p.a, p.b)).ThenBy(p => p.a.Ref).ThenBy(p => p.b.Ref).First();
                ring[to] = ring[from] + 1;
                queue.Enqueue(to);
            }
        }
        var power = new HashSet<Sector>();
        if (home is not null)
        {
            power.Add(home);
        }

        foreach (Sector? sector in all)
        {
            var known = game.Systems.Where(s => s.Sector == sector).Select(s => Knowledge.See(game, s, ai.Side)).Where(v => v.Populated && !v.Destroyed).ToList();
            if (known.Count > 0 && 2 * known.Count(v => v.Owner == ai.Side) > known.Count)
            {
                power.Add(sector);
            }
        }
        var frontier = all.Where(x => !power.Contains(x) && power.Any(p => Next(p, x))).ToHashSet();
        return new(home, ring, power, frontier);
    }

    /// <summary>An own character free for a mission: Existing, Completed, not Enroute, not on a mission, not captured or injured, no command post (an idle general excepted), at a system, not aboard something ordered this decision.</summary>
    internal bool Free(Character c, Claims used)
    {
        if (c.Owner != ai.Side || !c.Existing || !c.Completed || c.Enroute || c.OnMission || c.Captured || c.Injury != 0
            || c.CommandKind != 0 && !ai.IdleGenerals.IdleGeneral(c) || used.Contains(c) || Missions.Location(c) is not StarSystem)
        {
            return false;
        }

        for (GameObject? p = c.Container; p is not null and not StarSystem; p = p.Container)
        {
            if (used.Contains(p))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>An own unit free for a mission: Completed, not Enroute, not on a mission, at a system, not aboard something ordered this decision.</summary>
    internal bool FreeUnit(Agent a, Claims used)
    {
        if (!a.Completed || a.Enroute || a.OnMission || used.Contains(a) || Missions.Location(a) is not StarSystem)
        {
            return false;
        }

        for (GameObject? p = a.Container; p is not null and not StarSystem; p = p.Container)
        {
            if (used.Contains(p))
            {
                return false;
            }
        }

        return true;
    }
}
