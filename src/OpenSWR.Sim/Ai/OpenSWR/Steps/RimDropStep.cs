using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rim drops, before the attack, so the attack groups leave the drop fleet alone: explored unpopulated rim systems
/// with energy (the Empire side: any safe drop target, and enemy systems the view shows bare) get one troop unit
/// dropped from the weakest idle fleet.
/// Views only for the enemy; no draws.
/// </summary>
internal sealed class RimDropStep(OpenSWRController ai) : IAiStep
{
    /// <summary>Drop trips at once (the Empire side: <see cref="WideDropMax"/>).</summary>
    public const int RimDropMax = 1;

    /// <summary>The most troops a drop fleet loads at once.</summary>
    public const int DropLoadMax = 3;

    /// <summary>Empire side: drop trips at once.</summary>
    public const int WideDropMax = 2;

    /// <summary>The extra late drop trips at once while the targets outnumber what the open trips can carry.</summary>
    public const int LateTripsMostExtra = 6;

    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        // The bombard step sets the same label when it runs; it is set here too for the decisions it does not.
        context.Used.Current = "attack";
        RimDrops(context.Game, context.Known, context.Used);
    }

    /// <summary>
    /// The drop targets: the safe rim system the view shows neutral, explored and unpopulated (a never-refreshed view
    /// is unpopulated too), with energy (known once explored).
    /// </summary>
    internal List<StarSystem> RimDropTargets(GameState game, Known known)
    {
        List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
        bool wide = ai.IsEmpire;
        List<StarSystem> enemySystems = wide
            ? [.. ai.Queries.EnemySystems(game)]
            : [];
        List<StarSystem> enemyFleets = wide
            ? game.Systems.Where(s => known.HasFleets(s, ai.Enemy)).ToList()
            : [];
        // Also the enemy systems the view shows bare (no troops, capital ships, guns, yards, shields or fleet), out of
        // reach of every known enemy fleet.
        bool Bare(StarSystem system) => ai.IsEmpire
            && Knowledge.See(game, system, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy
            && !ai.Queries.EnemyGarrisonSeen(known, system)
            && AttackStep.ViewShields(known, system) == 0
            && OutOfFleetReach(game, system, enemyFleets);
        return [.. game.Systems
            .Where(s => (Knowledge.See(game, s, ai.Side)
                    is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: false }
                && (wide
                    ? DropSafe(game, s, enemySystems, enemyFleets)
                    : (s.Energy > 0 && ai.Queries.RimSafe(game, s, places))))
                || Bare(s))
            .OrderBy(s => s.Key)];
    }

    /// <summary>
    /// Empire side: a drop target in any sector and at any energy, more than ReachDays from every known enemy fleet
    /// but only more than half of it from every known enemy system (an enemy system without a fleet carries no troops
    /// out). An unpopulated system has no garrison requirement, so it changes owner only when enemy troops land.
    /// </summary>
    bool DropSafe(GameState game, StarSystem system, List<StarSystem> enemySystems, List<StarSystem> enemyFleets) =>
        OutOfFleetReach(game, system, enemyFleets)
        // Late in the game, a quarter of it.
        && enemySystems.All(e => Orders.TravelDays(game, e, system, ReachSpeed)
            > (NearBorder(game) ? ReachDays / 4 : ReachDays / 2));

    /// <summary>More than ReachDays from every system with known enemy fleets.</summary>
    static bool OutOfFleetReach(GameState game, StarSystem system, List<StarSystem> enemyFleets) =>
        enemyFleets.All(e => Orders.TravelDays(game, e, system, ReachSpeed) > ReachDays);

    /// <summary>Empire side, late in the game: drops nearer the enemy systems, none into the HQ sector.</summary>
    bool NearBorder(GameState game) => ai.IsEmpire && ai.Queries.LateGame(game);

    /// <summary>Drop trips at once, before the late extra trips.</summary>
    internal int DropMax => ai.IsEmpire ? WideDropMax : RimDropMax;

    /// <summary>
    /// The drops of one decision: a fleet at a target lands one troop there; with fewer than
    /// <see cref="DropMax"/> fleets at or on the way to a target, the weakest idle fleet (not in a swarm group) at
    /// an own system with a troop aboard moves to the nearest target, else the weakest with troop room and a spare
    /// troop at its system loads one.
    /// </summary>
    internal void RimDrops(GameState game, Known known, Claims used)
    {
        List<StarSystem> targets = RimDropTargets(game, known);
        if (targets.Count == 0)
        {
            return;
        }

        var fleets = ai.Queries.Fleets(game).OrderBy(f => f.Key).ToList();
        LandAtTargets(game, known, used, targets, fleets);
        // The extra trips in the late game only.
        bool extraTrips = NearBorder(game);
        int Cap(int open) => DropMax
            + (extraTrips && targets.Count > open * DropLoadMax ? LateTripsMostExtra : 0);
        // A fleet at or on the way to a target is an open trip (a moving fleet's container is already its destination).
        int trips = fleets.Count(f => f.Container is StarSystem at && targets.Contains(at));
        int cap = Cap(trips);
        if (trips >= cap)
        {
            return;
        }
        // Late in the game no new trip into the sector the view places the enemy HQ in (a fleet in its sector moves the
        // HQ away).
        if (NearBorder(game) && ai.Queries.HqObject(game) is { } hq && !Knowledge.See(game, hq, ai.Side).Destroyed
            && Knowledge.Location(game, hq, ai.Side) is StarSystem hqAt)
        {
            targets = [.. targets.Where(t => t.Sector != hqAt.Sector)];
        }

        if (targets.Count == 0)
        {
            return;
        }

        var idle = fleets.Where(f => ai.Queries.Idle(game, f, used) && f.Container is StarSystem at
                && at.Owner == ai.Side && ai.Board.Groups.All(g => g.Fleet != f.Ref)
                // With the extra trips Coruscant keeps its fleets.
                && !(extraTrips && at == game.Known.Coruscant))
            .OrderBy(f => known.Strength(f, ai.Side)).ThenBy(f => f.Key).ToList();
        if (!SendCarrier(game, known, used, targets, idle))
        {
            LoadDropFleet(game, used, targets, idle);
        }
    }

    /// <summary>A system the side's view shows as the enemy's.</summary>
    bool EnemyAt(GameState game, StarSystem target) => Knowledge.See(game, target, ai.Side).Owner == ai.Enemy;

    /// <summary>The troops a drop needs: the landing need at a bare enemy system (Empire side), else one.</summary>
    int Needed(GameState game, Known known, StarSystem target) =>
        EnemyAt(game, target) ? ai.Attacks.LandingNeed(known, target) : 1;

    /// <summary>Measurement: a drop sent with a single troop at a bare enemy system.</summary>
    void NoteBareSingle(GameState game, Known known, StarSystem target, int aboard)
    {
        if (EnemyAt(game, target) && ai.Attacks.BareSingleSend(known, target, aboard) && ai.Recorder is not null)
        {
            ai.Recorder.BareSingleUses++;
        }
    }

    /// <summary>
    /// A fleet at a target with the troops it needs lands them (a bare enemy system by assault) and stays in orbit this
    /// decision.
    /// </summary>
    void LandAtTargets(GameState game, Known known, Claims used, List<StarSystem> targets, List<Fleet> fleets)
    {
        foreach (Fleet? fleet in fleets.Where(f => !f.Enroute && f.Usable && !used.Contains(f)
            && f.Container is StarSystem at && targets.Contains(at)))
        {
            var at = (StarSystem)fleet.Container!;
            List<GameObject> aboard = ai.Queries.FleetTroops(fleet, used);
            if (aboard.Count < Needed(game, known, at))
            {
                continue;
            }

            bool landed = false;
            // A bare enemy system is taken by an assault of the fleet's troops.
            if (EnemyAt(game, at))
            {
                landed = ai.Desk.Issue(
                    game,
                    new Command(CommandType.Assault, ai.Side) { Targets = [(fleet, GroupMode.Object)], ArgRef = at },
                    used);
            }
            else
            {
                foreach (GameObject? troop in aboard.Take(Needed(game, known, at)))
                {
                    landed |= ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, at), used);
                }
            }

            if (landed)
            {
                NoteBareSingle(game, known, at, aboard.Count);
                ai.Recorder?.RimDropped?.Add(at.Ref);
                // Stays in orbit this decision.
                used.Claim(fleet);
            }
        }
    }

    /// <summary>
    /// The weakest idle fleet with troops aboard moves to the nearest target its troops cover; true when it had one.
    /// </summary>
    bool SendCarrier(GameState game, Known known, Claims used, List<StarSystem> targets, List<Fleet> idle)
    {
        if (idle.FirstOrDefault(ai.Queries.Carrying) is not { } carrier)
        {
            return false;
        }

        var from = (StarSystem)carrier.Container!;
        int aboard = ai.Queries.FleetTroops(carrier, used).Count;
        if (targets.Where(t => Needed(game, known, t) <= aboard)
                .OrderBy(t => Orders.Distance(from, t))
                .ThenBy(t => t.Key)
                .FirstOrDefault() is not { } to)
        {
            return false;
        }

        if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, carrier, to), used))
        {
            NoteBareSingle(game, known, to, aboard);
        }

        return true;
    }

    /// <summary>
    /// The weakest idle fleet with troop room and a spare troop at its system loads one (Empire side, away from a
    /// staging system: up to <see cref="DropLoadMax"/>).
    /// </summary>
    void LoadDropFleet(GameState game, Claims used, List<StarSystem> targets, List<Fleet> idle)
    {
        foreach (Fleet? fleet in idle)
        {
            GameObject? ship = fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key)
                .FirstOrDefault(x => AiQueries.TroopRoom(game, x) > 0);
            if (ship is null || ai.Queries.Spare((StarSystem)fleet.Container!, used).FirstOrDefault() is not { } troop)
            {
                continue;
            }

            if (ai.IsEmpire && ai.Board.Groups.All(g => g.Staging != fleet.Container))
            {
                // Up to DropLoadMax troops at once, so the fleet drops on the next targets in turn without coming back
                // to load.
                int room = fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
                    .Sum(x => AiQueries.TroopRoom(game, x));
                bool loaded = false;
                foreach (GameObject? spareTroop in ai.Queries.Spare((StarSystem)fleet.Container!, used)
                    .Take(Math.Min(Math.Min(DropLoadMax, room), targets.Count)).ToList())
                {
                    loaded |= ai.Desk.Issue(game, OrderDesk.Move(ai.Side, spareTroop, fleet), used);
                }

                if (loaded)
                {
                    used.Claim(fleet);
                }

                return;
            }
            if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, fleet), used))
            {
                used.Claim(fleet);
            }

            return;
        }
    }
}
