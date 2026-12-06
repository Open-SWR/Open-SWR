using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SectorMap = OpenSWR.Sim.Ai.OpenSWRController.SectorMap;
using ProductionPlan = OpenSWR.Sim.Ai.OpenSWRController.ProductionPlan;
using V7 = OpenSWR.Sim.Ai.OpenSWRController.V7;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Doctrine of one OpenSWR controller: production by role shortfall, fighters by the known enemy composition, troops by
/// garrison / assault role, planetary guns and shields by role, the production plan, dominated units never built. Roles
/// come from <see cref="Roles"/> (definition stats only). The buildable roles are cached while the buildable set stays
/// the same, and the roles and role shortfall once per decision.
/// </summary>
internal sealed class DoctrineService(OpenSWRController ai)
{
    /// <summary>
    /// Fighter squadrons one screening ship answers (Inferred: the template's "anti-fighter >= 1.2 x the known fighter
    /// attack" in ships).
    /// </summary>
    public const int SquadronsPerScreen = 5;

    /// <summary>Screens are wanted only below this share of the side's whole fleet maintenance.</summary>
    public const double MaxScreenShare = 0.25;

    /// <summary>
    /// The line fleet (Alliance): the attack groups whose fleets get screens, interdictors, transports and bombardment,
    /// and the most groups the swarm forms; the other idle fleets join them.
    /// </summary>
    public const int MainFleets = 2;

    Dictionary<uint, UnitRoles>? _roles;
    string _rolesKey = "";
    // The roles of unbuildable types among the side's types, for the definitions they came from.
    Dictionary<uint, UnitRoles?> _sideRoles = [];
    GameDefinitions? _sideRolesDefinitions;
    // While the side decides the state does not change (its orders run after the decision), so the buildable roles and
    // the role shortfall are worked out once per decision.
    bool _deciding;
    IReadOnlyDictionary<uint, UnitRoles>? _decisionRoles;
    (Dictionary<UnitRole, double> Shortfall, double BombardGap)? _decisionShortfall;

    /// <summary>The largest bombardment gap of the last <see cref="RoleShortfall"/> (raw bombardment points).</summary>
    double _bombardGap;

    /// <summary>
    /// The line fleet: interdictors the side may still order (one per main group, side-wide, under construction
    /// included), counted down by this decision's picks.
    /// </summary>
    int _interdictorRoom;

    /// <summary>The attack groups (the attack board's list).</summary>
    List<AttackGroup> _groups => ai.Board.Groups;

    /// <summary>Own system values of the current decision (the values service's map).</summary>
    Dictionary<uint, int> _values => ai.SystemValues.Values;

    /// <summary>Starts or ends a decision: the per-decision results are dropped either way.</summary>
    internal void Deciding(bool on) => (_deciding, _decisionRoles, _decisionShortfall) = (on, null, null);

    /// <summary>
    /// The roles of the side's buildable units, recomputed when the buildable set changes (research, captured yards).
    /// </summary>
    internal IReadOnlyDictionary<uint, UnitRoles> BuildableRoles(GameState game)
    {
        if (_deciding && _decisionRoles is not null)
        {
            return _decisionRoles;
        }

        var types = new[] { Families.Shipyard, Families.TrainingFacility, Families.ConstructionYard }
            .SelectMany(m => Research.Buildable(game, ai.Side, m)).Select(r => r.Common.Ref)
            .Where(t => Roles.KindOf(t) is not null).Distinct().Order().ToList();
        string key = string.Join(",", types);
        if (_roles is null || key != _rolesKey)
        {
            (_roles, _rolesKey) = (Roles.Compute(game, types), key);
        }

        if (_deciding)
        {
            _decisionRoles = _roles;
        }

        return _roles;
    }

    /// <summary>
    /// The buildable, non-dominated unit of a kind with the best score in a role (the maintenance within
    /// <paramref name="free"/>; ties: less maintenance, lower ref).
    /// </summary>
    internal SdRecord? BestFor(
        GameState game, UnitKind kind, UnitRole role, int free, Func<UnitRoles, bool>? filter = null)
    {
        IReadOnlyDictionary<uint, UnitRoles> roles = BuildableRoles(game);
        UnitRoles? pick = roles.Values
            .Where(r => r.Kind == kind && !r.Dominated && r[role] > 0 && r.Maintenance <= free
                && (filter?.Invoke(r) ?? true))
            .OrderByDescending(r => r[role]).ThenBy(r => r.Maintenance).ThenBy(r => r.Type).FirstOrDefault();
        return pick is null ? null : game.Definitions.Resolve(pick.Type);
    }

    /// <summary>The roles of a unit type: from the buildable roles, else computed among the side's types.</summary>
    internal UnitRoles? RolesOf(GameState game, uint type)
    {
        if (BuildableRoles(game).TryGetValue(type, out UnitRoles? roles))
        {
            return roles;
        }

        // The side's types come from the definitions only, so the answer holds while they stay the same.
        if (_sideRolesDefinitions != game.Definitions)
        {
            (_sideRoles, _sideRolesDefinitions) = ([], game.Definitions);
        }

        if (!_sideRoles.TryGetValue(type, out roles))
        {
            _sideRoles[type] = roles =
                Roles.Compute(game, Roles.SideTypes(game, ai.Side).Append(type)).GetValueOrDefault(type);
        }

        return roles;
    }

    /// <summary>
    /// The role shortfalls of the attack groups, each 0-1, the largest over the groups: line (1.5 x the target's known
    /// strength against the group's), screen (at least one ship with main role screen, one per
    /// <see cref="SquadronsPerScreen"/> known enemy squadrons), transport (the target's attack troops against the
    /// group's troop places), interdictor (one per group when one is buildable), bombard (the target holds known
    /// defence facilities or more than 4 known troops: the group's bombardment against the known planetary shields + 1,
    /// Inferred: shots = bombardment - shields). The screen share is capped at <see cref="MaxScreenShare"/> of the
    /// whole fleet's maintenance. With the line fleet only the <see cref="MainFleets"/> strongest groups want roles
    /// other than line, screens under construction count as present, and an interdictor is wanted only while the side
    /// holds fewer than the main groups.
    /// </summary>
    internal Dictionary<UnitRole, double> RoleShortfall(GameState game, Known known)
    {
        if (_deciding && _decisionShortfall is { } cached)
        {
            _bombardGap = cached.BombardGap;
            return new(cached.Shortfall);
        }
        var result = new Dictionary<UnitRole, double>();
        _bombardGap = 0;
        void Max(UnitRole role, double value) =>
            result[role] = Math.Max(result.GetValueOrDefault(role), Math.Clamp(value, 0, 1));
        bool interdictorBuildable = BuildableRoles(game).Values.Any(r => r.Interdictor && !r.Dominated);
        bool lineFleet = ai.On(V7.LineFleet);
        HashSet<AttackGroup>? main = lineFleet ? [.. MainGroups(game, known)] : null;
        List<GameObject> ownShips = lineFleet
            ? game.Created.Where(o => o.Owner == ai.Side && !o.Destroyed && Family.IsCapitalShip(o.Type)).ToList()
            : [];
        int screensBuilding = ownShips.Count(o => !o.Completed && RolesOf(game, o.Type)?.Main == UnitRole.Screen);
        int interdictors = ownShips.Count(o => game.Definitions.Resolve(o.Type)?.Get(SdField.InterdictionStrength) > 0);
        bool mainLacksInterdictor = false;
        // The screen cap over the whole fleet.
        var allShips = ai.Queries.Fleets(game).SelectMany(f => f.Contents)
            .Where(x => Family.IsCapitalShip(x.Type) && x.Existing).ToList();
        int fleetMaintenance = allShips.Sum(x => game.MaintenanceCost(x.Type));
        int screenMaintenance = allShips.Where(x => RolesOf(game, x.Type)?.Main == UnitRole.Screen)
            .Sum(x => game.MaintenanceCost(x.Type));
        bool screensFull = screenMaintenance > 0
            && screenMaintenance >= MaxScreenShare * fleetMaintenance;
        foreach (AttackGroup group in _groups)
        {
            List<Fleet> fleets = GroupFleets(game, group);
            var ships = fleets
                .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
            var roles = ships.Select(x => RolesOf(game, x.Type)).OfType<UnitRoles>().ToList();
            double need = 1.5 * known.Strength(group.Target, ai.Enemy),
                have = fleets.Sum(f => known.Strength(f, ai.Side));
            Max(UnitRole.Line, need <= 0 ? 0 : (need - have) / need);
            if (main is not null && !main.Contains(group))
            {
                continue;
            }

            IEnumerable<ViewObject> seen = known.Contents(group.Target).Where(v => v.Owner == ai.Enemy)
                .SelectMany(v => v.Object is Fleet f
                    ? known.Contents(f).SelectMany(c => known.Contents(c.Object).Prepend(c))
                    : [v]);
            int squadrons = seen.Count(v => Family.IsFighter(v.Object.Type));
            int screens = Math.Max(1, (int)Math.Ceiling(1.2 * squadrons / SquadronsPerScreen));
            if (!screensFull)
            {
                Max(UnitRole.Screen, (double)(screens - roles.Count(r => r.Main == UnitRole.Screen) - screensBuilding)
                    / screens);
            }

            int troops = ai.Queries.AttackTroopsFor(known, group.Target),
                places = ships.Sum(x => AiQueries.TroopRoom(game, x)
                    + x.Contents.Count(y => Family.IsTroop(y.Type)));
            Max(UnitRole.Transport, (double)(troops - places) / troops);
            if (interdictorBuildable && !roles.Any(r => r.Interdictor))
            {
                mainLacksInterdictor = true;
                if (!lineFleet)
                {
                    // Durability stands for the interdictor slot.
                    Max(UnitRole.Durability, 1);
                }
            }

            bool fortified = known.Contents(group.Target)
                    .Any(v => v.Owner == ai.Enemy && v.In(Families.IonCannon, Families.Shipyard))
                || ai.Queries.EnemyTroops(known, group.Target) > 4;
            if (fortified)
            {
                double bombardNeed = BombardNeed(game, known, group.Target),
                    bombard = ships.Sum(x => Bombardment(game, x.Type));
                Max(UnitRole.Bombard, (bombardNeed - bombard) / bombardNeed);
                _bombardGap = Math.Max(_bombardGap, bombardNeed - bombard);
            }
        }
        if (lineFleet)
        {
            _interdictorRoom = mainLacksInterdictor ? Math.Max(0, main!.Count - interdictors) : 0;
            if (_interdictorRoom > 0)
            {
                Max(UnitRole.Durability, 1);
            }
        }

        if (_deciding)
        {
            _decisionShortfall = (new(result), _bombardGap);
        }

        return result;
    }

    /// <summary>
    /// The capital ship to build (doctrine): the role with the largest shortfall (<see cref="RoleShortfall"/>; ties in
    /// role order; the interdictor slot first among equals), then the best buildable non-dominated ship in it per
    /// maintenance that fits; with no shortfall, the best line ship (the most turbolaser and ion fire per maintenance).
    /// With the line fleet the interdictor slot is skipped once this decision's picks fill the side's interdictor room.
    /// Null: none fits.
    /// </summary>
    internal SdRecord? DoctrineShip(GameState game, Known known, int free)
    {
        // Bombardment is a capability: a line ship whose bombardment covers the gap, else the ship with the most
        // bombardment.
        var shortfall = RoleShortfall(game, known).Where(e => e.Value > 0).OrderByDescending(e => e.Value)
            .ThenBy(e => e.Key == UnitRole.Durability ? -1 : (int)e.Key).Select(e => e.Key).ToList();
        bool lineFleet = ai.On(V7.LineFleet);
        foreach (UnitRole role in shortfall.Append(UnitRole.Line))
        {
            if (lineFleet && role == UnitRole.Durability && _interdictorRoom <= 0)
            {
                continue;
            }

            SdRecord? pick = role == UnitRole.Durability
                ? BestFor(game, UnitKind.CapitalShip, UnitRole.Durability, free, r => r.Interdictor)
                : role == UnitRole.Bombard
                    ? BestFor(
                        game, UnitKind.CapitalShip, UnitRole.Line, free, r => Bombardment(game, r.Type) >= _bombardGap)
                        ?? BestFor(game, UnitKind.CapitalShip, UnitRole.Bombard, free)
                    : BestFor(game, UnitKind.CapitalShip, role, free, r => r.Main == role)
                        ?? BestFor(game, UnitKind.CapitalShip, role, free);
            if (pick is not null)
            {
                if (lineFleet && role == UnitRole.Durability)
                {
                    _interdictorRoom--;
                }

                return pick;
            }
        }
        return null;
    }

    /// <summary>
    /// The fighter role the known enemy calls for: bombers when its known units are mostly capital ships (by count,
    /// over 2 : 1), interceptors when mostly fighters, superiority otherwise; the best non-dominated fighter of that
    /// role (hyperdrive-less ones only go into a carrier: the caller's context).
    /// </summary>
    internal SdRecord? DoctrineFighter(GameState game, Known known, int free, bool jumping = false)
    {
        (int ships, int fighters) = known.FleetUnits(ai.Enemy);
        UnitRole role = ships > 2 * fighters ? UnitRole.Bomber
            : fighters > 2 * ships ? UnitRole.Interceptor
            : UnitRole.Superiority;
        return BestFor(game, UnitKind.Fighter, role, free, r => r.Main == role && (!jumping || !r.NeedsCarrier))
            ?? BestFor(game, UnitKind.Fighter, role, free, r => !jumping || !r.NeedsCarrier);
    }

    /// <summary>
    /// The assault-role troops the attack groups need beyond those the side holds (under construction included): the
    /// attack troops of every current target; 0 while a garrison at risk is short, and 0 when the best assault troop
    /// garrisons poorly, unless the assault troops step is on. With the assault corps, while the view shows enemy troops at a
    /// main group's target, the need is <see cref="CorpsShortfall"/>.
    /// </summary>
    internal int AssaultShortfall(GameState game, Known known, int deficit)
    {
        if (deficit > 0)
        {
            return 0;
        }

        bool corps = ai.On(V7.AssaultCorps);
        // Assault troops (Alliance): trained for the landings even when they garrison poorly.
        if (!AssaultTroopGarrisons(game) && !ai.On(V7.AssaultTroops) && !corps)
        {
            return 0;
        }

        if (corps && CorpsGroups(game, known).Count > 0)
        {
            return CorpsShortfall(game, known);
        }

        IReadOnlyDictionary<uint, UnitRoles> roles = BuildableRoles(game);
        int assaultTroops = game.Created.Count(o => AiQueries.OwnTroop(o, ai.Side)
            && (roles.TryGetValue(o.Type, out UnitRoles? r) ? r : RolesOf(game, o.Type))?.Main == UnitRole.Assault);
        return Math.Max(0, ai.Need.Attack.Values.Sum() - assaultTroops);
    }

    /// <summary>
    /// The assault corps' groups: the main groups (<see cref="MainGroups"/>) whose target the view shows enemy troops at.
    /// </summary>
    List<AttackGroup> CorpsGroups(GameState game, Known known) =>
        [.. MainGroups(game, known).Where(g => ai.Queries.EnemyTroops(known, g.Target) > 0)];

    /// <summary>
    /// The assault corps' training need: for each of <see cref="CorpsGroups"/> the troops its launch needs (the swarm
    /// group's troop-room fit, else the attack troops), less the assault troops aboard its fleets and those at its
    /// staging system; less the own assault troops still under construction.
    /// </summary>
    int CorpsShortfall(GameState game, Known known)
    {
        bool Assault(GameObject troop) => RolesOf(game, troop.Type)?.Main == UnitRole.Assault;
        int need = 0;
        foreach (AttackGroup group in CorpsGroups(game, known))
        {
            List<Fleet> fleets = GroupFleets(game, group);
            int want = fleets.FirstOrDefault(f => f.Ref == group.Fleet) is { } host
                ? ai.Swarm.SwarmTroopsFor(game, known, host, group.Target)
                : ai.Queries.AttackTroopsFor(known, group.Target);
            int waiting = group.Staging?.Contents
                .Count(x => AiQueries.OwnTroop(x, ai.Side) && x.Completed && Assault(x)) ?? 0;
            need += Math.Max(0, want - ai.Queries.LandingTroops(game, known, group.Target, fleets) - waiting);
        }

        int building = game.Created.Count(o => AiQueries.OwnTroop(o, ai.Side) && !o.Completed && Assault(o));
        return Math.Max(0, need - building);
    }

    /// <summary>The own fleets of an attack group: those at its staging system or at its target.</summary>
    List<Fleet> GroupFleets(GameState game, AttackGroup group) =>
        [.. ai.Queries.Fleets(game).Where(f => f.Container == group.Staging || f.Container == group.Target)];

    /// <summary>The <see cref="MainFleets"/> strongest attack groups by the known strength of their fleets.</summary>
    internal List<AttackGroup> MainGroups(GameState game, Known known) =>
        [.. _groups.OrderByDescending(g => GroupFleets(game, g).Sum(f => known.Strength(f, ai.Side))).Take(MainFleets)];

    /// <summary>
    /// The best assault troop also garrisons well, its defence per maintenance at least half the best garrison troop's;
    /// else training it trades good defenders for attack strength the side rarely uses, and the assault troop training
    /// rule stays off. From the unit stats of the side's buildable troops.
    /// </summary>
    internal bool AssaultTroopGarrisons(GameState game)
    {
        double DefencePerMaintenance(SdRecord? unit) => unit is null
            ? 0
            : (double)unit.GetOrZero(SdField.TroopDefenseStrength) / Math.Max(1, game.MaintenanceCost(unit.Common.Ref));
        double assault = DefencePerMaintenance(BestFor(game, UnitKind.Troop, UnitRole.Assault, int.MaxValue));
        double garrison = DefencePerMaintenance(BestFor(game, UnitKind.Troop, UnitRole.Garrison, int.MaxValue));
        return assault > 0 && 2 * assault >= garrison;
    }

    /// <summary>
    /// Planetary defence sites (doctrine): every high-value own system that is threatened or on the border, by priority
    /// (the yards and the free maintenance limit how many are built):
    /// the best gun per maintenance where the system has no own gun; else the best shield where it has none and the
    /// known enemy ships in reach have bombardment.
    /// </summary>
    internal List<(StarSystem? Site, SdRecord? Product)> DoctrineDefenceSites(GameState game, Known known)
    {
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .ToList();
        SdRecord? gun = BestFor(game, UnitKind.Defence, UnitRole.Gun, int.MaxValue, r => r.Main == UnitRole.Gun);
        SdRecord? shield =
            BestFor(game, UnitKind.Defence, UnitRole.Shield, int.MaxValue, r => r.Main == UnitRole.Shield);
        var result = new List<(StarSystem?, SdRecord?)>();
        bool Has(StarSystem system, UnitRole role) => system.Contents.Any(x => x.Owner == ai.Side && x.Existing
            && Roles.KindOf(x.Type) == UnitKind.Defence
            && Roles.RawScores(game, x.Type)![role] > 0);
        foreach ((StarSystem? site, double _) in ai.Queries.Own(game).Where(s => ai.SystemValues.HighValue(s))
            .Select(s => (s, threat: ai.SystemValues.Threat(game, known, s, places)))
            .Where(x => x.threat > 0
                || enemies.Any(e =>
                    Orders.TravelDays(game, x.s, e, OpenSWRController.ReachSpeed) <= OpenSWRController.ReachDays))
            .OrderByDescending(x => _values.GetValueOrDefault(x.s.Ref) * (1 + x.threat)).ThenBy(x => x.s.Key))
        {
            if (site.Energy <= site.UsedEnergy)
            {
                continue;
            }

            if (gun is not null && !Has(site, UnitRole.Gun))
            {
                result.Add((site, gun));
            }
            else if (shield is not null && !Has(site, UnitRole.Shield)
                && EnemyBombardInReach(game, known, site, places))
            {
                result.Add((site, shield));
            }
        }
        return result;
    }

    /// <summary>A capital ship type's bombardment.</summary>
    internal static int Bombardment(GameState game, uint type) =>
        (int)(game.Definitions.CapitalShip(type)?.Bombardment ?? 0);

    /// <summary>Bombardment a fortified target wants: its known planetary shields + 1.</summary>
    internal int BombardNeed(GameState game, Known known, StarSystem target) =>
        1 + known.Contents(target)
            .Where(v => v.Owner == ai.Enemy && v.In(Families.PlanetaryShield, Families.DeathStarShield))
            .Sum(v => (int)(game.Definitions.DefenseFacility(v.Object.Type)?.ShieldStrength ?? 0));

    /// <summary>
    /// The shipyard's fighter target away from its system: its current target fleet if it still has room, else the
    /// nearest own carrier fleet with room (Completed, not Enroute); <paramref name="room"/> = the fleet's room left
    /// this decision.
    /// </summary>
    internal Fleet? RemoteCarrier(
        GameState game, ManufacturingManager manager, StarSystem system, Func<Fleet, int> room) =>
        manager.TargetKey is Fleet { Enroute: false } current && current.Owner == ai.Side && room(current) > 0
            ? current
            : ai.Queries.Fleets(game)
                .Where(f => f.Container is StarSystem x && x != system && f.Completed && !f.Enroute && room(f) > 0)
                .OrderBy(f => Orders.Distance((StarSystem)f.Container!, system)).ThenBy(f => f.Key).FirstOrDefault();

    /// <summary>Known enemy capital ships with bombardment in reach of the system.</summary>
    internal bool EnemyBombardInReach(GameState game, Known known, StarSystem system, List<StarSystem> places) =>
        places.Where(e =>
                Orders.TravelDays(game, e, system, OpenSWRController.ReachSpeed) <= OpenSWRController.ReachDays)
            .SelectMany(e => known.Fleets(e, ai.Enemy)).SelectMany(f => known.Contents(f))
            .Any(v => Family.IsCapitalShip(v.Object.Type)
                && game.Definitions.CapitalShip(v.Object.Type)?.Bombardment > 0);

    /// <summary>
    /// The plan: per category the shortfall (need - have) / need (0 when nothing is needed) x the phase's weight.
    /// Needs: troops the troop need (<see cref="SetupStep.TroopNeed"/>); capital ships a fleet value of max(1.2 x the
    /// known enemy fleet value within reach of the power base, 1.5 x each attack group's target defence); fighters the
    /// fighter room of own capital ships; special forces their maintenance against <see cref="MissionStep.AgentPool"/>
    /// x the maintenance capacity; defence facilities the systems that want one (<see
    /// cref="DefenceStep.DefenceSites"/>). Phases: expansion (day &lt; 150, or under 30 % of the known populated
    /// systems own): special forces 1.5; build-up (own fleet value below the known enemy's): capital ships 1.5; else
    /// hold: troops 1.5, defence facilities 1.2.
    /// </summary>
    internal ProductionPlan Plan(GameState game, Known known, SectorMap map)
    {
        double Short(double need, double have) => need <= 0 ? 0 : Math.Clamp((need - have) / need, 0, 1);
        var fleets = ai.Queries.Fleets(game).ToList();
        int own = fleets.Sum(f => known.Strength(f, ai.Side));
        var powerBase = ai.Queries.Own(game).Where(s => map.PowerBase.Contains(s.Sector)).ToList();
        int enemyFleets = game.Systems
            .Where(s => powerBase.Any(b =>
                Orders.TravelDays(game, b, s, OpenSWRController.ReachSpeed) <= OpenSWRController.ReachDays))
            .Sum(s => known.Fleets(s, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy)));
        int allEnemy = game.Systems.Sum(s => known.Fleets(s, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy)));
        double fleetNeed = Math.Max(1.2 * enemyFleets, _groups.Sum(g => 1.5 * known.Strength(g.Target, ai.Enemy)));
        var ships = fleets
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        int fighterRoom = ships.Sum(x =>
            (int)(game.Definitions.CapitalShip(x.Type)?.FighterCapacity ?? 0));
        int fighters = ships.Sum(x =>
            x.Contents.Count(y => Family.IsFighter(y.Type)));
        var knownSystems = game.Systems.Select(s => Knowledge.See(game, s, ai.Side))
            .Where(v => v.Populated && !v.Destroyed).ToList();
        bool expansion = game.Day < 150
            || (knownSystems.Count > 0 && knownSystems.Count(v => v.Owner == ai.Side) < 0.3 * knownSystems.Count);
        bool buildUp = !expansion && own < allEnemy;
        bool hold = !expansion && !buildUp;
        string phase = expansion ? "expansion" : buildUp ? "build-up" : "hold";
        return new(
            phase,
            Short(ai.Need.Total, ai.Queries.OwnTroops(game)) * (hold ? 1.5 : 1),
            Short(fleetNeed, own) * (buildUp ? 1.5 : 1),
            Short(fighterRoom, fighters),
            Short(
                MissionStep.AgentPool * game.Sides[ai.Side].MaintenanceCapacity,
                ai.CharacterMissions.SpecialForces(game).Sum(a => game.MaintenanceCost(a.Type)))
                * (expansion ? 1.5 : 1),
            (ai.Defences.DefenceSites(game, known).Count > 0 ? 1 : 0) * (hold ? 1.2 : 1));
    }

    /// <summary>
    /// The production facility kind a construction yard orders: shipyard, then training facility, then construction
    /// yard; a kind with an idle manager (a non-suspended member, empty queue) is skipped; the facility must be
    /// buildable with its maintenance within <paramref name="free"/>. Null: none.
    /// </summary>
    internal SdRecord? ProductionFacility(GameState game, int free)
    {
        var managers = ai.Queries.Own(game).SelectMany(s => ScreenViews.Managers(s, ai.Side))
            .Where(m => Economy.Members(m).Any(f => !f.Suspended)).ToList();
        (ManufacturingKind Kind, uint Family)[] kinds =
        [
            (ManufacturingKind.Ship, Families.Shipyard),
            (ManufacturingKind.Training, Families.TrainingFacility),
            (ManufacturingKind.Construction, Families.ConstructionYard),
        ];
        foreach ((ManufacturingKind kind, uint family) in kinds)
        {
            if (managers.Any(m => m.Kind == kind && m.Orders.Count == 0))
            {
                continue;
            }

            if (ai.Productions.Pick(game, Families.ConstructionYard, family) is { } facility
                && game.MaintenanceCost(facility.Common.Ref) <= free)
            {
                return facility;
            }
        }
        return null;
    }
}
