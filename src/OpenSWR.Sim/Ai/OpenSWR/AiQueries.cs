using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SectorMap = OpenSWR.Sim.Ai.OpenSWRController.SectorMap;
using V7 = OpenSWR.Sim.Ai.OpenSWRController.V7;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The stateless queries of one OpenSWR controller over its own objects and its side's views: own systems and fleets,
/// troops to keep and to spare, free characters and units, the late game, the sector map. They hold nothing between
/// calls.
/// </summary>
internal sealed class AiQueries(OpenSWRController ai)
{
    /// <summary>
    /// Support share below which an own system counts as at risk: the map filter's support glyph threshold (the
    /// PopularSupport filter, level 2 starts at 60).
    /// </summary>
    public const int SafeShare = 60;

    /// <summary>The late game starts on this day (the Empire's: <see cref="LaterLateDay"/>).</summary>
    public const int LateDay = 800;
    /// <summary>The day the Empire's late game starts.</summary>
    public const int LaterLateDay = 1000;
    /// <summary>
    /// The late game also starts once the side owns this many systems (the Empire: <see cref="NinetySystems"/>).
    /// </summary>
    public const int LateSystems = 80;
    /// <summary>The own systems that start the Empire's late game.</summary>
    public const int NinetySystems = 90;

    /// <summary>The last-systems endgame: the most enemy systems the view shows.</summary>
    public const int LastSystemsEnemy = 10;
    /// <summary>The last-systems endgame: the fewest own systems.</summary>
    public const int LastSystemsOwn = 60;

    /// <summary>
    /// The Alliance's last-systems endgame: the view shows at most LastSystemsEnemy Empire systems, not destroyed (none
    /// counts too: the last ones may be hidden), and the side owns at least LastSystemsOwn systems. The own count, not
    /// a day, tells it from the opening, when the Empire also owns few systems. Never for the Empire side.
    /// </summary>
    internal bool LastSystems(GameState game) =>
        !ai.IsEmpire
        && LastSystemsHold(
            EnemySystems(game).Count,
            OwnCount(game));

    /// <summary>The last-systems endgame's thresholds on the enemy systems seen and the own systems.</summary>
    internal static bool LastSystemsHold(int enemySystems, int ownSystems) =>
        enemySystems <= LastSystemsEnemy && ownSystems >= LastSystemsOwn;

    /// <summary>The early sweep: the most enemy systems the view shows.</summary>
    public const int EarlySweepEnemy = 20;

    /// <summary>
    /// The Alliance's state just before the last-systems endgame: the view shows more than LastSystemsEnemy and at most
    /// EarlySweepEnemy Empire systems, not destroyed, and the side owns at least LastSystemsOwn systems. A state of the
    /// galaxy, not a day. Never for the Empire side.
    /// </summary>
    internal bool EarlySweep(GameState game) =>
        !ai.IsEmpire
        && EarlySweepHold(
            EnemySystems(game).Count,
            OwnCount(game));

    /// <summary>The early sweep's thresholds on the enemy systems seen and the own systems.</summary>
    internal static bool EarlySweepHold(int enemySystems, int ownSystems) =>
        enemySystems > LastSystemsEnemy && enemySystems <= EarlySweepEnemy && ownSystems >= LastSystemsOwn;

    /// <summary>Dominance: the fewest own systems per Empire system the view shows.</summary>
    public const double DominantRatio = 1.5;

    /// <summary>
    /// The Alliance dominates: the view shows at least one Empire system, not destroyed, and the side owns at least
    /// <see cref="DominantRatio"/> times as many. A state of the galaxy, not a day. Never for the Empire side.
    /// </summary>
    internal bool Dominant(GameState game) =>
        !ai.IsEmpire
        && DominantHold(
            EnemySystems(game).Count,
            OwnCount(game));

    /// <summary>The dominance thresholds on the enemy systems seen and the own systems.</summary>
    internal static bool DominantHold(int enemySystems, int ownSystems) =>
        enemySystems >= 1 && ownSystems >= DominantRatio * enemySystems;

    /// <summary>Own systems, not destroyed, in key order (a new list each call).</summary>
    internal List<StarSystem> Own(GameState game) =>
        ai.ListsFor(game) is { } lists ? [.. lists.Own ??= OwnSystems(game)] : OwnSystems(game);

    /// <summary>The number of own systems, not destroyed.</summary>
    internal int OwnCount(GameState game) =>
        ai.ListsFor(game) is { } lists
            ? (lists.Own ??= OwnSystems(game)).Count
            : game.Systems.Count(s => s.Owner == ai.Side && !s.Destroyed);

    List<StarSystem> OwnSystems(GameState game) =>
        [.. game.Systems.Where(s => s.Owner == ai.Side && !s.Destroyed).OrderBy(s => s.Key)];

    /// <summary>The systems the side's views show enemy-held and not destroyed, in system order.</summary>
    internal IReadOnlyList<StarSystem> EnemySystems(GameState game) =>
        ai.ListsFor(game) is { } lists ? lists.EnemySystems ??= SeenEnemySystems(game) : SeenEnemySystems(game);

    List<StarSystem> SeenEnemySystems(GameState game) =>
        [.. game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var owner, Destroyed: false }
            && owner == ai.Enemy)];

    /// <summary>Own Existing fleets in systems.</summary>
    internal IEnumerable<Fleet> Fleets(GameState game) =>
        ai.ListsFor(game) is { } lists ? lists.Fleets ??= OwnFleets(game) : OwnFleets(game);

    List<Fleet> OwnFleets(GameState game) =>
        [.. game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).Where(f => f.Owner == ai.Side && f.Existing)];

    /// <summary>An own fleet free to move: Usable, not Enroute, in a system, with a ship and a speed.</summary>
    internal bool Idle(GameState game, Fleet fleet, Claims used) =>
        !used.Contains(fleet) && fleet.Usable && !fleet.Enroute && fleet.Container is StarSystem
        && fleet.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing) && Orders.Speed(game, fleet) > 0;

    /// <summary>An Existing troop of the side.</summary>
    internal static bool OwnTroop(GameObject unit, Owner side) =>
        Family.IsTroop(unit.Type) && unit.Owner == side && unit.Existing;

    /// <summary>
    /// Troops an own system keeps: the garrison requirement when at risk (at least 1), else 1 in a populated system; a
    /// defended system at least its target garrison.
    /// </summary>
    internal int Keep(StarSystem system) => Math.Max(Garrison(system), ai.Need.Defend.GetValueOrDefault(system));

    /// <summary>
    /// Rule 1's garrison of an own system: the garrison requirement when at risk (at least 1), else 1 in a populated
    /// system (rim-first rule: 1 in an unpopulated rim system, the drop's troop). Under the support hold margin a
    /// system just above the safe share keeps MarginTroops.
    /// </summary>
    internal int Garrison(StarSystem system) => !system.Populated
        ? (!system.Sector.IsCore ? 1 : 0)
        : AtRisk(system) ? Math.Max(1, system.GarrisonRequirement)
        : HoldMargin(system) ? MarginTroops : 1;

    /// <summary>Troops an own system in the support hold margin keeps.</summary>
    public const int MarginTroops = 2;

    /// <summary>
    /// The support hold margin: a populated system at or above the safe share but below the share where a diplomacy
    /// is released, while the flag is on.
    /// </summary>
    internal bool HoldMargin(StarSystem system) =>
        ai.On(V7.SupportHoldMargin) && system.SupportFor(ai.Side) < MissionStep.ReleaseShare;

    /// <summary>Known enemy troops at a system: the enemy's troops the side's view shows there.</summary>
    internal int EnemyTroops(Known known, StarSystem system) =>
        known.Contents(system).Count(v => v.Owner == ai.Enemy && v.In(Families.Troop, Families.CapitalShip));

    /// <summary>Attack troops for a target: 1.5 x the known enemy troops there + 1, at least 2.</summary>
    internal int AttackTroopsFor(Known known, StarSystem target) =>
        Math.Max(2, (int)Math.Ceiling(1.5 * EnemyTroops(known, target)) + 1);

    /// <summary>Own troops: Existing, anywhere (in systems, aboard ships, under construction).</summary>
    internal int OwnTroops(GameState game) => game.Created.Count(o => OwnTroop(o, ai.Side));

    /// <summary>An own populated system below the safe support share or in uprising.</summary>
    internal bool AtRisk(StarSystem system) =>
        system.Populated && (system.SupportFor(ai.Side) < SafeShare || system.Uprising);

    /// <summary>
    /// The order troops leave in: key order; with an assault's game the highest attack strength first.
    /// </summary>
    internal List<GameObject> Leaving(GameState? assault, IEnumerable<GameObject> troops) => assault is not null
        ? [.. troops.OrderByDescending(x => TroopAttack(assault, x)).ThenBy(x => x.Key)]
        : [.. troops.OrderBy(x => x.Key)];

    /// <summary>A troop's attack strength from its definition (0 when unknown).</summary>
    internal static int TroopAttack(GameState game, GameObject troop) =>
        game.Definitions.Resolve(troop.Type)?.GetOrZero(SdField.TroopAttackStrength) ?? 0;

    /// <summary>
    /// Own troops in the system beyond <see cref="Keep"/> that can leave now; for an assault's loading
    /// (<paramref name="assault"/> given) the highest attack strength leaves first.
    /// </summary>
    internal List<GameObject> Spare(StarSystem system, Claims used, GameState? assault = null)
    {
        List<GameObject> ready = Leaving(
            assault,
            system.Contents.Where(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)));
        int extra = Extra(system, used, Keep(system));
        return [.. ready.Take(Math.Clamp(extra, 0, ready.Count))];
    }

    /// <summary>
    /// Own troops in the system beyond <paramref name="keep"/>. Every own troop counts, also those still arriving; for
    /// the Empire side only the Usable troops sitting there count (only they give military control), and a system the
    /// side holds only by its troops (support control not its own) keeps at least 1, so the troop that holds it never
    /// leaves before its relief arrives. Under the sitting keep the Alliance follows the Empire side's rule.
    /// </summary>
    internal int Extra(StarSystem system, Claims used, int keep)
    {
        int all = system.Contents.Count(x => OwnTroop(x, ai.Side) && !used.Contains(x)) - keep;
        if (!ai.IsEmpire && !ai.On(V7.SittingKeep))
        {
            return all;
        }

        int sitting = system.Contents.Count(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x));
        int floor = system.Control.Support == ai.Side ? 0 : 1;
        return Math.Min(all, sitting - Math.Max(keep, floor));
    }

    /// <summary>Own troops aboard a fleet's ships that can leave now.</summary>
    internal List<GameObject> FleetTroops(Fleet fleet, Claims used) =>
        [.. fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing).SelectMany(x => x.Contents)
            .Where(x => OwnTroop(x, ai.Side) && x.Usable && !x.Enroute && !used.Contains(x)).OrderBy(x => x.Key)];

    /// <summary>Own Usable troops aboard the group's Usable capital ships.</summary>
    internal int TroopsAboard(IEnumerable<Fleet> group) =>
        group.SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
            .Sum(x => x.Contents.Count(y => OwnTroop(y, ai.Side) && y.Usable));

    /// <summary>
    /// The troops aboard that count toward a landing's need at the target: every own troop aboard; with the assault
    /// corps at a target the view shows enemy troops at, only the assault-role troops, since a garrison troop dies there
    /// without a kill.
    /// </summary>
    internal int LandingTroops(GameState game, Known known, StarSystem target, IEnumerable<Fleet> group) =>
        ai.On(V7.AssaultCorps) && EnemyTroops(known, target) > 0
            ? group.SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
                .Sum(x => x.Contents.Count(y => OwnTroop(y, ai.Side) && y.Usable
                    && ai.Doctrine.RolesOf(game, y.Type)?.Main == UnitRole.Assault))
            : TroopsAboard(group);

    /// <summary>A fleet with own Usable troops aboard a Usable capital ship.</summary>
    internal bool Carrying(Fleet fleet) => fleet.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Usable
        && x.Contents.Any(y => OwnTroop(y, ai.Side) && y.Usable));

    /// <summary>
    /// The late game: from LateDay (the Empire: LaterLateDay), or once the side owns LateSystems systems (the Empire:
    /// NinetySystems).
    /// </summary>
    internal bool LateGame(GameState game) =>
        game.Day >= (ai.IsEmpire ? LaterLateDay : LateDay)
        || OwnCount(game) >= (ai.IsEmpire ? NinetySystems : LateSystems);

    /// <summary>
    /// Home sector: the Empire's is Coruscant's sector, the Alliance's its HQ system's (else its first own system's).
    /// Rings: a breadth-first walk from the home sector where a sector's neighbours are the sectors within 1.5 x the
    /// distance to its nearest one (Inferred, openswr's own choice: the game has no sector adjacency); a sector the
    /// walk misses joins one ring above the reached sector nearest to it. Power base: the home sector and every sector
    /// where the side owns a majority of the populated systems its views know of. Frontier: the sectors outside the
    /// power base next to a power-base sector (the walk's neighbour relation, from the power-base sector).
    /// </summary>
    internal SectorMap Sectors(GameState game)
    {
        var all = game.Systems.Select(s => s.Sector).Distinct().OrderBy(x => x.Ref).ToList();
        Sector? home = ai.Side == Owner.Empire ? game.Known.Coruscant?.Sector
            : game.HeadquartersSystem is { Owner: var o } hq && o == ai.Side ? hq.Sector
            : Own(game).FirstOrDefault()?.Sector;
        var ring = new Dictionary<Sector, int>();
        static int SectorDistance(Sector first, Sector second)
        {
            int dx = first.Definition.X - second.Definition.X;
            int dy = first.Definition.Y - second.Definition.Y;
            return Orders.Isqrt(dx * dx + dy * dy);
        }
        var near = all.ToDictionary(
            a => a,
            a => all.Where(b => b != a).Select(b => SectorDistance(a, b)).DefaultIfEmpty(0).Min());
        bool Next(Sector first, Sector second) =>
            first != second && SectorDistance(first, second) * 2 <= near[first] * 3;
        if (home is not null)
        {
            ring[home] = 0;
            var queue = new Queue<Sector>([home]);
            while (true)
            {
                while (queue.Count > 0)
                {
                    Sector current = queue.Dequeue();
                    foreach (Sector? neighbour in all.Where(b => !ring.ContainsKey(b) && Next(current, b)))
                    {
                        ring[neighbour] = ring[current] + 1;
                        queue.Enqueue(neighbour);
                    }
                }
                var missed = all.Where(b => !ring.ContainsKey(b)).ToList();
                if (missed.Count == 0)
                {
                    break;
                }

                (Sector? from, Sector? to) = missed.SelectMany(b => ring.Keys.Select(a => (a, b)))
                    .OrderBy(p => SectorDistance(p.a, p.b)).ThenBy(p => p.a.Ref).ThenBy(p => p.b.Ref).First();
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
            var known = game.Systems.Where(s => s.Sector == sector).Select(s => Knowledge.See(game, s, ai.Side))
                .Where(v => v.Populated && !v.Destroyed).ToList();
            if (known.Count > 0 && 2 * known.Count(v => v.Owner == ai.Side) > known.Count)
            {
                power.Add(sector);
            }
        }
        var frontier = all.Where(x => !power.Contains(x) && power.Any(p => Next(p, x))).ToHashSet();
        return new(home, ring, power, frontier);
    }

    /// <summary>
    /// An own character free for a mission: Existing, Completed, not Enroute, not on a mission, not captured or
    /// injured, no command post (an idle general excepted), at a system, not aboard something ordered this decision.
    /// </summary>
    internal bool Free(Character character, Claims used)
    {
        if (character.Owner != ai.Side || !character.Existing || !character.Completed || character.Enroute
            || character.OnMission || character.Captured || character.Injury != 0
            || (character.CommandKind != CommandKind.None && !ai.IdleGenerals.IdleGeneral(character))
            || used.Contains(character) || Missions.Location(character) is not StarSystem)
        {
            return false;
        }

        for (GameObject? holder = character.Container; holder is not null and not StarSystem; holder = holder.Container)
        {
            if (used.Contains(holder))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// An own unit free for a mission: Completed, not Enroute, not on a mission, at a system, not aboard something
    /// ordered this decision.
    /// </summary>
    internal bool FreeUnit(Agent agent, Claims used)
    {
        if (!agent.Completed || agent.Enroute || agent.OnMission || used.Contains(agent)
            || Missions.Location(agent) is not StarSystem)
        {
            return false;
        }

        for (GameObject? holder = agent.Container; holder is not null and not StarSystem; holder = holder.Container)
        {
            if (used.Contains(holder))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The places of known enemy troops and fleets: systems the views show an enemy system or an enemy fleet at.
    /// </summary>
    internal List<StarSystem> EnemyPlaces(GameState game, Known known) =>
        [.. game.Systems.Where(s =>
            (Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            || known.HasFleets(s, ai.Enemy))];

    /// <summary>
    /// A rim system more than <see cref="OpenSWRController.ReachDays"/> from every known enemy system and fleet
    /// (<paramref name="places"/> = <see cref="EnemyPlaces"/>).
    /// </summary>
    internal bool RimSafe(GameState game, StarSystem system, List<StarSystem> places) =>
        !system.Sector.IsCore
        && places.All(e =>
            Orders.TravelDays(game, e, system, OpenSWRController.ReachSpeed) > OpenSWRController.ReachDays);

    /// <summary>Days since the side's view of the system was last updated (never: the day itself).</summary>
    internal int ViewAge(GameState game, StarSystem system) => game.Day - Knowledge.UpdatedDay(game, system, ai.Side);

    /// <summary>
    /// The side's view of the system was never refreshed after game setup: not live, and its frozen view never written
    /// or written only on day 1 (the setup refresh). Its contents are unknown, so it is never fresh (GitHub issue 1:
    /// early attacks at unscouted systems counted as fresh for the first <see cref="OpenSWRController.FreshDays"/>).
    /// </summary>
    internal bool Unscouted(GameState game, StarSystem system) =>
        !Knowledge.IsLive(system, ai.Side) && Knowledge.UpdatedDay(game, system, ai.Side) <= 1;

    /// <summary>
    /// The side's view of the system is fresh: updated within <see cref="OpenSWRController.FreshDays"/> and not
    /// unscouted.
    /// </summary>
    internal bool Fresh(GameState game, StarSystem system) =>
        ViewAge(game, system) <= OpenSWRController.FreshDays && !Unscouted(game, system);

    /// <summary>
    /// Measurement (aimatch only): records a decision against a system with the side's view age there.
    /// </summary>
    internal void RecordAge(GameState game, string decision, StarSystem? system)
    {
        if (ai.Recorder?.IntelAges is { } ages && system is not null)
        {
            ages.Add(new(game.Day, decision, ViewAge(game, system)));
        }
    }

    /// <summary>The Empire view shows the Alliance HQ destroyed (or there is no HQ object).</summary>
    internal bool HqDown(GameState game) => HqObject(game) is not { } hq || Knowledge.See(game, hq, ai.Side).Destroyed;

    /// <summary>
    /// The view shows enemy troops or defence facilities in the system.
    /// </summary>
    internal bool EnemyGarrisonSeen(Known known, StarSystem system) =>
        known.Contents(system).Any(v => v.Owner == ai.Enemy
            && (v.In(Families.Troop, Families.CapitalShip) || v.In(Families.IonCannon, Families.Shipyard)));

    /// <summary>
    /// The Alliance HQ: the first object of the headquarters families by key (as Victory.Recompute; the real registry,
    /// its view is read through Knowledge).
    /// </summary>
    internal GameObject? HqObject(GameState game)
    {
        if (ai.ListsFor(game) is not { } lists)
        {
            return FindHq(game);
        }

        if (!lists.HqLookedUp)
        {
            (lists.Hq, lists.HqLookedUp) = (FindHq(game), true);
        }

        return lists.Hq;
    }

    static GameObject? FindHq(GameState game) =>
        game.Created
            .Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
            .MinBy(o => o.Key);

    /// <summary>
    /// Free fighter places over a fleet's Existing capital ships (own fleet: real contents). With
    /// <paramref name="usableOnly"/> only its Usable ships count: the game places new fighters on no other ship, so
    /// room on a ship still under construction or still travelling to the fleet takes no fighter order yet.
    /// </summary>
    internal static int FighterRoom(GameState game, Fleet fleet, bool usableOnly = false) =>
        fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && (usableOnly ? x.Usable : x.Existing)).Sum(ship =>
            (int)(game.Definitions.CapitalShip(ship.Type)?.FighterCapacity ?? 0)
            - ship.Contents.Count(y => Family.IsFighter(y.Type)));

    /// <summary>Free troop places on a capital ship (own ship: real contents).</summary>
    internal static int TroopRoom(GameState game, GameObject ship) =>
        (int)(game.Definitions.CapitalShip(ship.Type)?.TroopCapacity ?? 0)
        - ship.Contents.Count(y => Family.IsTroop(y.Type));
}
