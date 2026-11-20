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

    bool RimFirsting => On(V7.RimFirst);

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
        bool wide = On(V7.WideDrops);
        var enemySystems = wide ? game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy).ToList() : [];
        // TroopReach: a known enemy fleet with no troops aboard in the view only reaches as far as an enemy system (it must load first)
        bool Laden(StarSystem s) => !On(V7.TroopReach) || k.Fleets(s, Enemy).Any(f => k.Contents(f).Where(v => Family.IsCapitalShip(v.Object.Type))
            .Any(v => k.Contents(v.Object).Any(x => x.In(Families.Troop, Families.CapitalShip))));
        var enemyFleets = wide ? game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0 && Laden(s)).ToList() : [];
        if (wide && On(V7.TroopReach)) enemySystems.AddRange(game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0 && !Laden(s) && !enemySystems.Contains(s)));
        return [.. game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: false }
            && (wide ? DropSafe(game, s, enemySystems, enemyFleets) : s.Energy > 0 && RimSafe(game, s, places))).OrderBy(s => s.Key)];
    }

    /// <summary>
    /// WideDrops: a drop target in any sector and at any energy, more than ReachDays from every known enemy fleet but only more than
    /// half of it from every known enemy system (an enemy system without a fleet carries no troops out). An unpopulated system has no
    /// garrison requirement, so it changes owner only when enemy troops land.
    /// </summary>
    internal bool DropSafe(GameState game, StarSystem s, List<StarSystem> enemySystems, List<StarSystem> enemyFleets) =>
        enemyFleets.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays) && enemySystems.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays / 2);

    /// <summary>LateAnnex: the highest Empire share (percent) of a populated neutral annexed by troops; from it diplomacy wins it.</summary>
    public const int MaxAnnexShare = 50;

    /// <summary>
    /// LateAnnex: once no drop target is left and no siege target is known, the drop trips go to populated neutral systems the view
    /// shows below <see cref="MaxAnnexShare"/> own share, explored, out of enemy reach as for WideDrops. Troops directly in a system give
    /// military control, which sets the owner over support control.
    /// </summary>
    internal List<StarSystem> AnnexTargets(GameState game, Known k)
    {
        var enemySystems = game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy).ToList();
        var enemyFleets = game.Systems.Where(s => k.Fleets(s, Enemy).Count > 0).ToList();
        return [.. game.Systems.Where(s => Knowledge.See(game, s, Side) is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: true } v
            && (Side == Owner.Alliance ? v.Support : 100 - v.Support) < MaxAnnexShare && DropSafe(game, s, enemySystems, enemyFleets)).OrderBy(s => s.Key)];
    }

    /// <summary>LateAnnex: the troops an annex lands: the garrison requirement at the side's share in its view, plus one, so no uprising starts.</summary>
    internal int AnnexTroops(GameState game, StarSystem s)
    {
        int support = Knowledge.See(game, s, Side).Support;
        return Systems.BaseRequirement(game, Side == Owner.Alliance ? support : 100 - support) + 1;
    }

    /// <summary>DropScout: reconnaissance missions to stale sightings per decision.</summary>
    public const int MaxDropScouts = 2;

    /// <summary>DropScout: a sighting older than this many days may be gone.</summary>
    public const int DropScoutDays = 30;

    /// <summary>
    /// DropScout: the systems not enemy-owned in the view, not live and seen more than <see cref="DropScoutDays"/> ago, whose known enemy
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

    /// <summary>DropLoad: the most troops a drop fleet loads at once.</summary>
    public const int DropLoadMax = 3;

    /// <summary>StuckDrops: drop trips by stuck swarm fleets beyond the drop cap.</summary>
    public const int StuckDropMax = 2;

    /// <summary>WideDrops: drop trips at once.</summary>
    public const int WideDropMax = 2;

    /// <summary>DropTrips: extra drop trips at once while the targets outnumber what the open trips can carry.</summary>
    public const int DropTripsExtra = 2;

    /// <summary>
    /// The drops of one decision: a fleet at a target lands one troop there; with fewer than <see cref="RimDropMax"/> fleets at or
    /// on the way to a target, the weakest idle fleet (not in a swarm group) at an own system with a troop aboard moves to the
    /// nearest target, else the weakest with troop room and a spare troop at its system loads one.
    /// </summary>
    internal void RimDrops(GameState game, Known k, HashSet<GameObject> used)
    {
        var targets = RimDropTargets(game, k);
        bool annex = false;
        if (targets.Count == 0 && On(V7.LateAnnex) && !(Sieging && SiegeTarget(game) is not null))
        {
            targets = AnnexTargets(game, k);
            annex = true;
        }
        if (targets.Count == 0) return;
        int Needed(StarSystem s) => annex ? AnnexTroops(game, s) : 1;
        var fleets = Fleets(game).OrderBy(f => f.Key).ToList();
        foreach (var f in fleets.Where(f => !f.Enroute && f.Usable && !used.Contains(f) && f.Container is StarSystem at && targets.Contains(at)))
        {
            var at = (StarSystem)f.Container!;
            var aboard = FleetTroops(f, used);
            if (aboard.Count < Needed(at)) continue;
            bool landed = false;
            foreach (var troop in aboard.Take(Needed(at))) landed |= Issue(game, Move(Side, troop, at), used);
            if (landed)
            {
                RimDropped.Add(at.Ref);
                used.Add(f); // stays in orbit this decision
            }
        }
        int trips = fleets.Count(f => f.Container is StarSystem at && targets.Contains(at)), cap = On(V7.WideDrops) ? WideDropMax : RimDropMax;
        if (On(V7.DropTrips) && targets.Count > trips * DropLoadMax) cap += DropTripsExtra;
        // StuckDrops: a swarm group whose fleet can never carry its target's attack troops (it has failed to launch, no own fleet at or bound
        // for the target) gives its fleet to a drop trip instead, up to StuckDropMax trips beyond the cap
        if (On(V7.StuckDrops) && trips < cap + StuckDropMax)
            foreach (var g in _groups.Where(g => g.Target is not null && g.HeldSince is not null).ToList())
            {
                if (fleets.FirstOrDefault(x => x.Ref == g.Fleet) is not { Enroute: false, Usable: true, Container: StarSystem from } f || from != g.Staging || used.Contains(f)
                    || !Carrying(f) || FitsRoom(game, k, f, g.Target) || fleets.Any(x => x.Container == g.Target)) continue;
                if (targets.Where(t => fleets.All(x => x.Container != t)).OrderBy(t => Orders.Distance(from, t)).ThenBy(t => t.Key).FirstOrDefault() is not { } drop) break;
                if (Issue(game, Move(Side, f, drop), used)) _groups.Remove(g);
                break; // one per decision
            }
        if (trips >= cap) return;
        // HqQuiet: no new trip into the sector the view places the enemy HQ in (a fleet in its sector moves the HQ away)
        if (On(V7.HqQuiet) && HqObject(game) is { } hq && !Knowledge.See(game, hq, Side).Destroyed && Knowledge.Location(game, hq, Side) is StarSystem hqAt)
            targets = [.. targets.Where(t => t.Sector != hqAt.Sector)];
        if (targets.Count == 0) return;
        var idle = fleets.Where(f => Idle(game, f, used) && f.Container is StarSystem at && at.Owner == Side && _groups.All(g => g.Fleet != f.Ref)
            && !(On(V7.DropTrips) && at == game.Known.Coruscant)) // DropTrips: Coruscant keeps its fleets
            .OrderBy(f => k.Strength(f, Side)).ThenBy(f => f.Key).ToList();
        if (annex)
        {
            // LateAnnex: a fleet carrying enough troops for its nearest target goes there
            foreach (var f in idle.Where(Carrying))
            {
                var from = (StarSystem)f.Container!;
                var nearest = targets.OrderBy(t => Orders.Distance(from, t)).ThenBy(t => t.Key).First();
                if (FleetTroops(f, used).Count < Needed(nearest)) continue;
                Issue(game, Move(Side, f, nearest), used);
                return;
            }
        }
        else if (idle.FirstOrDefault(Carrying) is { } carrier)
        {
            var from = (StarSystem)carrier.Container!;
            Issue(game, Move(Side, carrier, targets.OrderBy(t => Orders.Distance(from, t)).ThenBy(t => t.Key).First()), used);
            return;
        }
        foreach (var f in idle)
        {
            var ship = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault(x => TroopRoom(game, x) > 0);
            if (ship is null || Spare((StarSystem)f.Container!, used).FirstOrDefault() is not { } troop) continue;
            if (On(V7.DropLoad) && !annex && _groups.All(g => g.Staging != f.Container))
            {
                // DropLoad: up to DropLoadMax troops at once, so the fleet drops on the next targets in turn without coming back to load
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
