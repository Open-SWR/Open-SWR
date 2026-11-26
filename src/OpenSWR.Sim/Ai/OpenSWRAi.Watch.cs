using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Watch missions: espionage on the own high-value border
/// systems shows enemy fleets Enroute to them; each
/// system with an incoming force is held (reinforced) or evacuated. Here the tuning and the incoming forces; the hold
/// or
/// evacuate and the watch starts are in <see cref="DefenceStep"/>.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Days between two watches of one system.</summary>
    public const int WatchDays = 15;

    /// <summary>Systems watched: the top this many high-value border systems by priority.</summary>
    public const int WatchTop = 5;

    /// <summary>Watch missions running at once (they also count as scouting for <see cref="MaxScouts"/>).</summary>
    public const int MaxWatches = 2;

    /// <summary>Hold when the defence reaches this many times the incoming force.</summary>
    public const double HoldFactor = 1.2;

    /// <summary>
    /// An incoming force at an own system: the enemy fleets seen Enroute there, their force, the estimated days to
    /// arrival.
    /// </summary>
    internal sealed record Incoming(
        StarSystem System, List<GameObject> Fleets, int Force, int Troops, int Days, int Defence, bool Hold);

    /// <summary>The incoming forces of the current decision (<see cref="RefreshIncoming"/>); not saved.</summary>
    internal Dictionary<StarSystem, Incoming> Incomings { get; private set; } = [];

    /// <summary>
    /// The incoming forces: every own system whose view shows enemy fleets Enroute there. Force = Known.Strength of
    /// those fleets +
    /// their troop capacity (view contents). Days to arrival: the views keep no arrival day, so the travel days (speed
    /// 100) from the
    /// nearest system seen as the enemy's (Inferred: the fleet's origin is unknown; at least 1). Defence = the side's
    /// known strength
    /// there (garrison, fleets, defence facilities) + the idle own fleets elsewhere that arrive in fewer days
    /// (reported). Hold:
    /// high value and a defence of at least <see cref="HoldFactor"/> x the force; otherwise evacuate.
    /// </summary>
    internal void RefreshIncoming(GameState game, Known known)
    {
        var result = new Dictionary<StarSystem, Incoming>();
        List<StarSystem> enemies = game.Systems
            .Where(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy)
            .ToList();
        var used = new Claims();
        foreach (StarSystem system in Queries.Own(game))
        {
            List<GameObject> fleets = known.Contents(system)
                .Where(v => v.Object is Fleet && v.Owner == Enemy && v.Enroute)
                .Select(v => v.Object)
                .ToList();
            if (fleets.Count == 0)
            {
                continue;
            }

            int troops = fleets.Sum(f => known.Contents(f)
                .Where(v => Family.IsCapitalShip(v.Object.Type))
                .Sum(v => (int)(game.Definitions.CapitalShips
                    .FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0)));
            int force = fleets.Sum(f => known.Strength(f, Enemy)) + troops;
            int days = Math.Max(
                1, enemies.Select(e => Orders.TravelDays(game, e, system, 100)).DefaultIfEmpty(1).Min());
            int defence = known.Strength(system, Side) + Queries.Fleets(game)
                .Where(f => f.Container is StarSystem at
                    && at != system
                    && Queries.Idle(game, f, used)
                    && Orders.TravelDays(game, at, system, Orders.Speed(game, f)) < days)
                .Sum(f => known.Strength(f, Side));
            // The value sums.
            result[system] = new(
                system,
                fleets,
                force,
                troops,
                days,
                defence,
                SystemValues.HighValue(system) && defence >= HoldFactor * force);
        }
        Incomings = result;
    }
}
