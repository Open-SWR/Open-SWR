using OpenSWR.Data.Dat;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rim drops, before the attack, so the attack groups leave the drop fleet alone: explored unpopulated rim systems with energy (the
/// Empire side: any safe drop target, and enemy systems the view shows bare) get one troop unit dropped from the weakest idle fleet.
/// Views only for the enemy; no draws.
/// </summary>
internal sealed class RimDropStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        // the bombard step sets the same label when it runs; it is set here too for the decisions it does not
        c.Used.Current = "attack";
        RimDrops(c.Game, c.K, c.Used);
    }

    /// <summary>
    /// The drop targets: the safe rim system the view shows neutral, explored and unpopulated (a never-refreshed view is unpopulated too),
    /// with energy (known once explored).
    /// </summary>
    internal List<StarSystem> RimDropTargets(GameState game, Known k)
    {
        List<StarSystem> places = ai.EnemyPlaces(game, k);
        bool wide = ai.IsEmpire;
        List<StarSystem> enemySystems = wide ? game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy).ToList() : [];
        List<StarSystem> enemyFleets = wide ? game.Systems.Where(s => k.Fleets(s, ai.Enemy).Count > 0).ToList() : [];
        // also the enemy systems the view shows bare (no troops, capital ships, guns, yards, shields or fleet), out of reach of every known enemy fleet
        List<StarSystem> fleetsAt = ai.IsEmpire ? game.Systems.Where(s => k.Fleets(s, ai.Enemy).Count > 0).ToList() : [];
        bool Bare(StarSystem s) => ai.IsEmpire && Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy && !ai.EnemyGarrisonSeen(k, s)
            && AttackStep.ViewShields(k, s) == 0 && fleetsAt.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays);
        return [.. game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Owner: Owner.Neutral, Destroyed: false, Explored: true, Populated: false }
            && (wide ? DropSafe(game, s, enemySystems, enemyFleets) : s.Energy > 0 && ai.RimSafe(game, s, places)) || Bare(s)).OrderBy(s => s.Key)];
    }

    /// <summary>
    /// Empire side: a drop target in any sector and at any energy, more than ReachDays from every known enemy fleet but only more than
    /// half of it from every known enemy system (an enemy system without a fleet carries no troops out). An unpopulated system has no
    /// garrison requirement, so it changes owner only when enemy troops land.
    /// </summary>
    bool DropSafe(GameState game, StarSystem s, List<StarSystem> enemySystems, List<StarSystem> enemyFleets) =>
        enemyFleets.All(e => Orders.TravelDays(game, e, s, 100) > ReachDays) && enemySystems.All(e => Orders.TravelDays(game, e, s, 100) > (NearBorder(game) ? ReachDays / 4 : ReachDays / 2)); // late in the game, a quarter of it

    /// <summary>Empire side, late in the game: drops nearer the enemy systems, none into the HQ sector.</summary>
    bool NearBorder(GameState game) => ai.IsEmpire && ai.Queries.LateGame(game);

    /// <summary>
    /// The drops of one decision: a fleet at a target lands one troop there; with fewer than <see cref="RimDropMax"/> fleets at or
    /// on the way to a target, the weakest idle fleet (not in a swarm group) at an own system with a troop aboard moves to the
    /// nearest target, else the weakest with troop room and a spare troop at its system loads one.
    /// </summary>
    internal void RimDrops(GameState game, Known k, Claims used)
    {
        List<StarSystem> targets = RimDropTargets(game, k);
        if (targets.Count == 0)
        {
            return;
        }

        bool EnemyAt(StarSystem s) => Knowledge.See(game, s, ai.Side).Owner == ai.Enemy;
        int Needed(StarSystem s) => EnemyAt(s) ? ai.Attacks.LandingNeed(k, s) : 1; // Empire side: one troop for a bare enemy system
        var fleets = ai.Queries.Fleets(game).OrderBy(f => f.Key).ToList();
        foreach (Fleet? f in fleets.Where(f => !f.Enroute && f.Usable && !used.Contains(f) && f.Container is StarSystem at && targets.Contains(at)))
        {
            var at = (StarSystem)f.Container!;
            List<GameObject> aboard = ai.Queries.FleetTroops(f, used);
            if (aboard.Count < Needed(at))
            {
                continue;
            }

            bool landed = false;
            // a bare enemy system is taken by an assault of the fleet's troops
            if (EnemyAt(at))
            {
                landed = ai.Desk.Issue(game, new Command(CommandType.Assault, ai.Side) { Targets = [(f, GroupMode.Object)], ArgRef = at }, used);
            }
            else
            {
                foreach (GameObject? troop in aboard.Take(Needed(at)))
                {
                    landed |= ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, at), used);
                }
            }

            if (landed)
            {
                if (EnemyAt(at) && ai.Attacks.BareSingleSend(k, at, aboard.Count) && ai.Recorder is not null)
                {
                    ai.Recorder.BareSingleUses++; // measurement
                }

                ai.Recorder?.RimDropped?.Add(at.Ref);
                used.Claim(f); // stays in orbit this decision
            }
        }
        bool extraTrips = ai.IsEmpire && ai.Queries.LateGame(game); // the extra trips in the late game only
        int Cap(int open) => (ai.IsEmpire ? WideDropMax : RimDropMax) + (extraTrips && targets.Count > open * DropLoadMax ? LateTripsMostExtra : 0);
        // a fleet at or on the way to a target is an open trip (a moving fleet's container is already its destination)
        int trips = fleets.Count(f => f.Container is StarSystem at && targets.Contains(at));
        int cap = Cap(trips);
        if (trips >= cap)
        {
            return;
        }
        // late in the game no new trip into the sector the view places the enemy HQ in (a fleet in its sector moves the HQ away)
        if (NearBorder(game) && HqObject(game) is { } hq && !Knowledge.See(game, hq, ai.Side).Destroyed && Knowledge.Location(game, hq, ai.Side) is StarSystem hqAt)
        {
            targets = [.. targets.Where(t => t.Sector != hqAt.Sector)];
        }

        if (targets.Count == 0)
        {
            return;
        }

        var idle = fleets.Where(f => ai.Queries.Idle(game, f, used) && f.Container is StarSystem at && at.Owner == ai.Side && ai.Board.Groups.All(g => g.Fleet != f.Ref)
            && !(extraTrips && at == game.Known.Coruscant)) // with the extra trips Coruscant keeps its fleets
            .OrderBy(f => k.Strength(f, ai.Side)).ThenBy(f => f.Key).ToList();
        if (idle.FirstOrDefault(ai.Queries.Carrying) is { } carrier)
        {
            var from = (StarSystem)carrier.Container!;
            int aboard = ai.Queries.FleetTroops(carrier, used).Count;
            if (targets.Where(t => Needed(t) <= aboard).OrderBy(t => Orders.Distance(from, t)).ThenBy(t => t.Key).FirstOrDefault() is { } to)
            {
                if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, carrier, to), used) && EnemyAt(to) && ai.Attacks.BareSingleSend(k, to, aboard) && ai.Recorder is not null)
                {
                    ai.Recorder.BareSingleUses++; // measurement
                }

                return;
            }
        }
        foreach (Fleet? f in idle)
        {
            GameObject? ship = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).OrderBy(x => x.Key).FirstOrDefault(x => TroopRoom(game, x) > 0);
            if (ship is null || ai.Queries.Spare((StarSystem)f.Container!, used).FirstOrDefault() is not { } troop)
            {
                continue;
            }

            if (ai.IsEmpire && ai.Board.Groups.All(g => g.Staging != f.Container))
            {
                // up to DropLoadMax troops at once, so the fleet drops on the next targets in turn without coming back to load
                int room = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).Sum(x => TroopRoom(game, x));
                bool loaded = false;
                foreach (GameObject? t in ai.Queries.Spare((StarSystem)f.Container!, used).Take(Math.Min(Math.Min(DropLoadMax, room), targets.Count)).ToList())
                {
                    loaded |= ai.Desk.Issue(game, OrderDesk.Move(ai.Side, t, f), used);
                }

                if (loaded)
                {
                    used.Claim(f);
                }

                return;
            }
            if (ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, f), used))
            {
                used.Claim(f);
            }

            return;
        }
    }
}
