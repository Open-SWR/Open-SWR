using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rim-first expansion: prefers rim systems (sector Group != 1) more than
/// <see cref="ReachDays"/> (speed 100) from every known enemy system and fleet. Populated ones go first in the diplomacy
/// expansion; explored unpopulated ones with energy get one troop unit dropped from the weakest idle fleet (one drop at a time),
/// keep it as their garrison, and then want a shield and a gun ahead of other facilities. Views only for the enemy; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    public const int RimDropMax = 1;

    bool RimFirsting => true;

    /// <summary>The systems a rim drop took, in drop order (measurement; not saved).</summary>
    public List<uint> RimDropped { get; } = [];

    /// <summary>A rim system more than ReachDays from every known enemy system and fleet (<paramref name="places"/> = <see cref="EnemyPlaces"/>).</summary>
    internal bool RimSafe(GameState game, StarSystem s, List<StarSystem> places) =>
        !s.Sector.IsCore && places.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays);

    /// <summary>
    /// The drop targets: the safe rim system the view shows neutral, explored and unpopulated (a never-refreshed view is unpopulated too),
    /// with energy (known once explored).
    /// </summary>
    internal List<StarSystem> RimDropTargets(GameState game, Known k)
    {
        var places = EnemyPlaces(game, k);
        bool wide = IsEmpire;
        var enemySystems = wide ? game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy).ToList() : [];
        var enemyFleets = wide ? game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0).ToList() : [];
        // also the enemy systems the view shows bare (no troops, capital ships, guns, yards, shields or fleet), out of reach of every known enemy fleet
        var fleetsAt = IsEmpire ? game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0).ToList() : [];
        bool Bare(StarSystem s) => IsEmpire && Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy && !EnemyGarrisonSeen(k, s)
            && ViewShields(k, s) == 0 && fleetsAt.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays);
        return [.. game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: false }
            && (wide ? DropSafe(game, s, enemySystems, enemyFleets) : s.Energy > 0 && RimSafe(game, s, places)) || Bare(s)).OrderBy(s => s.Key)];
    }

    /// <summary>
    /// Empire side: a drop target in any sector and at any energy, more than ReachDays from every known enemy fleet but only more than
    /// half of it from every known enemy system (an enemy system without a fleet carries no troops out). An unpopulated system has no
    /// garrison requirement, so it changes owner only when enemy troops land.
    /// </summary>
    internal bool DropSafe(GameState game, StarSystem s, List<StarSystem> enemySystems, List<StarSystem> enemyFleets) =>
        enemyFleets.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays) && enemySystems.All(e => Orders.TravelDays(game, e, s, 100) > (NearBorder(game) ? ReachDays / 4 : ReachDays / 2)); // late in the game, a quarter of it

    /// <summary>Reconnaissance missions to stale sightings per decision.</summary>
    public const int MaxDropScouts = 2;

    /// <summary>A sighting older than this many days may be gone.</summary>
    public const int DropScoutDays = 30;

    /// <summary>
    /// The systems not enemy-owned in the view, not live and seen more than <see cref="DropScoutDays"/> ago, whose known enemy
    /// fleets alone close a drop target (a neutral explored unpopulated system that passes the enemy-system half radius but not the fleet
    /// radius), the systems closing the most targets first.
    /// </summary>
    internal List<StarSystem> StaleDropBlockers(GameState game, Known k)
    {
        var enemySystems = game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy).ToList();
        var fleets = game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0).ToList();
        bool Stale(StarSystem s) => !enemySystems.Contains(s) && !Knowledge.IsLive(s, Side) && ViewAge(game, s) > DropScoutDays;
        var blocked = new Dictionary<StarSystem, int>();
        foreach (var t in game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: false }
                     && enemySystems.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays / 2)))
        {
            var near = fleets.Where(e => Orders.TravelDays(game, e, t, 100) <= ReachDays).ToList();
            if (near.Count == 0 || !near.All(Stale)) continue;
            foreach (var e in near) blocked[e] = blocked.GetValueOrDefault(e) + 1;
        }
        return [.. blocked.OrderByDescending(e => e.Value).ThenBy(e => e.Key.Key).Select(e => e.Key)];
    }

    /// <summary>The most troops a drop fleet loads at once.</summary>
    public const int DropLoadMax = 3;

    /// <summary>Empire side: drop trips at once.</summary>
    public const int WideDropMax = 2;

    /// <summary>Empire side, late in the game: drops nearer the enemy systems, none into the HQ sector.</summary>
    bool NearBorder(GameState game) => IsEmpire && LateGame(game);

    /// <summary>The extra late drop trips at once while the targets outnumber what the open trips can carry.</summary>
    public const int LateTripsMostExtra = 6;

    /// <summary>
    /// The drops of one decision: a fleet at a target lands one troop there; with fewer than <see cref="RimDropMax"/> fleets at or
    /// on the way to a target, the weakest idle fleet (not in a swarm group) at an own system with a troop aboard moves to the
    /// nearest target, else the weakest with troop room and a spare troop at its system loads one.
    /// </summary>
    internal void RimDrops(GameState game, Known k, HashSet<GameObject> used)
    {
        var targets = RimDropTargets(game, k);
        if (targets.Count == 0) return;
        bool EnemyAt(StarSystem s) => Knowledge.See(game, s, Side).Owner == Enemy;
        int Needed(StarSystem s) => EnemyAt(s) ? LandingNeed(k, s) : 1; // Empire side: one troop for a bare enemy system
        var fleets = Fleets(game).OrderBy(f => f.Key).ToList();
        foreach (var f in fleets.Where(f => !f.Enroute && f.Usable && !used.Contains(f) && f.Container is StarSystem at && targets.Contains(at)))
        {
            var at = (StarSystem)f.Container!;
            var aboard = FleetTroops(f, used);
            if (aboard.Count < Needed(at)) continue;
            bool landed = false;
            // a bare enemy system is taken by an assault of the fleet's troops
            if (EnemyAt(at)) landed = Issue(game, new Command(CommandType.Assault, Side) { Targets = [(f, GroupMode.Object)], ArgRef = at }, used);
            else foreach (var troop in aboard.Take(Needed(at))) landed |= Issue(game, Move(Side, troop, at), used);
            if (landed)
            {
                if (EnemyAt(at) && BareSingleSend(k, at, aboard.Count)) BareSingleUses++; // measurement
                RimDropped.Add(at.Ref);
                used.Add(f); // stays in orbit this decision
            }
        }
        bool extraTrips = IsEmpire && LateGame(game); // the extra trips in the late game only
        int Cap(int open) => (IsEmpire ? WideDropMax : RimDropMax) + (extraTrips && targets.Count > open * DropLoadMax ? LateTripsMostExtra : 0);
        // a fleet at or on the way to a target is an open trip (a moving fleet's container is already its destination)
        int trips = fleets.Count(f => f.Container is StarSystem at && targets.Contains(at));
        int cap = Cap(trips);
        if (trips >= cap) return;
        // late in the game no new trip into the sector the view places the enemy HQ in (a fleet in its sector moves the HQ away)
        if (NearBorder(game) && HqObject(game) is { } hq && !Knowledge.See(game, hq, Side).Destroyed && Knowledge.Location(game, hq, Side) is StarSystem hqAt)
            targets = [.. targets.Where(t => t.Sector != hqAt.Sector)];
        if (targets.Count == 0) return;
        var idle = fleets.Where(f => Idle(game, f, used) && f.Container is StarSystem at && at.Owner == Side && _groups.All(g => g.Fleet != f.Ref)
            && !(extraTrips && at == game.Known.Coruscant)) // with the extra trips Coruscant keeps its fleets
            .OrderBy(f => k.Strength(f, Side)).ThenBy(f => f.Key).ToList();
        if (idle.FirstOrDefault(Carrying) is { } carrier)
        {
            var from = (StarSystem)carrier.Container!;
            int aboard = FleetTroops(carrier, used).Count;
            if (targets.Where(t => Needed(t) <= aboard).OrderBy(t => Orders.Distance(from, t)).ThenBy(t => t.Key).FirstOrDefault() is { } to)
            {
                if (Issue(game, Move(Side, carrier, to), used) && EnemyAt(to) && BareSingleSend(k, to, aboard)) BareSingleUses++; // measurement
                return;
            }
        }
        foreach (var f in idle)
        {
            var ship = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault(x => TroopRoom(game, x) > 0);
            if (ship is null || Spare((StarSystem)f.Container!, used).FirstOrDefault() is not { } troop) continue;
            if (IsEmpire && _groups.All(g => g.Staging != f.Container))
            {
                // up to DropLoadMax troops at once, so the fleet drops on the next targets in turn without coming back to load
                int room = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).Sum(x => TroopRoom(game, x));
                bool loaded = false;
                foreach (var t in Spare((StarSystem)f.Container!, used).Take(Math.Min(Math.Min(DropLoadMax, room), targets.Count)).ToList())
                    loaded |= Issue(game, Move(Side, t, f), used);
                if (loaded) used.Add(f);
                return;
            }
            if (Issue(game, Move(Side, troop, f), used)) used.Add(f);
            return;
        }
    }

    /// <summary>
    /// The rim defence sites: each own unpopulated rim system wants a shield (family 36), then a gun (family 35), where its
    /// energy has room and the construction yards can build them. Appended after the threat-driven sites.
    /// </summary>
    internal List<(StarSystem? Site, Data.Dat.SdRecord? Product)> RimDefenceSites(GameState game)
    {
        var buildable = Research.Buildable(game, Side, Families.ConstructionYard);
        var result = new List<(StarSystem?, Data.Dat.SdRecord?)>();
        foreach (var s in Own(game).Where(s => !s.Populated && !s.Sector.IsCore))
        {
            int room = s.Energy - s.UsedEnergy;
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                if (room <= 0) break;
                if (s.Contents.Any(x => x.Owner == Side && x.Existing && Family.Of(x.Type) == family)) continue;
                if (buildable.FirstOrDefault(r => Family.Of(r.Common.Ref) == family) is not { } product) continue;
                result.Add((s, product));
                room--;
            }
        }
        return result;
    }
}
