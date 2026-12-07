using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that names the experimental steps under test.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The steps a run can switch on or off: the kept steps (<see cref="DefaultFeatures"/>) and any step under test. A
    /// new step gets a member here and is gated in play code by <see cref="On"/>.
    /// </summary>
    public enum V7
    {
        /// <summary>
        /// Mon Mothma and Luke, when no step gave them an order, wait in the own system with the most detecting units
        /// in orbit, out of the enemy's reach (Alliance only).
        /// </summary>
        GuardedRest,

        /// <summary>
        /// Alliance: only the two strongest attack groups want screens, interdictors (one each, side-wide), transports
        /// and bombardment, so the yards build line ships otherwise; with two groups formed, the other idle fleets join
        /// the nearest group fleet at its staging system instead of forming groups of their own.
        /// </summary>
        LineFleet,

        /// <summary>
        /// Alliance: the bombard step runs for the Alliance too, so its fleets in Empire-held systems where Alliance
        /// support is below one half bombard the garrison and defences before the landings.
        /// </summary>
        AllianceBombard,

        /// <summary>
        /// Alliance, in the last-systems endgame: the swarm runs the Empire's last-systems rules (every known Empire
        /// system a sweep target taken by several groups and never passed over, targets within the troop room, reloads,
        /// the single last system as siege target, shared targets, retargets and the troop-room merge), and every idle
        /// fleet forms a group, with no cap of main fleets.
        /// </summary>
        LastSweep,

        /// <summary>
        /// Alliance, in the last-systems endgame: non-own systems are scouted again after FreshDays, free scouting
        /// units also take explored stale systems by reconnaissance, and systems last seen Empire-held go first, then
        /// those nearest a known Empire system.
        /// </summary>
        LastScout,

        /// <summary>
        /// Alliance, with the line fleet, while the side dominates (it owns at least one and a half times the systems
        /// its view shows Empire-held, and the view shows one): idle fleets form groups beyond the main fleets. These
        /// extra groups take only targets with no known Empire fleet whose attack troops fit their fleet's troop room;
        /// the main groups keep every target.
        /// </summary>
        OpenSwarm,

        /// <summary>
        /// Alliance: the shipyards count a fleet's free fighter room only on its Usable capital ships, the only ships
        /// the game places new fighters on. A yard then no longer aims fighters at a fleet whose free room is on ships
        /// still under construction or still travelling to join it, an order the game refuses, and its turn reaches
        /// the capital-ship order instead.
        /// </summary>
        UsableHangar,

        /// <summary>
        /// Alliance, while the side dominates (as the open swarm reads it): an attack group fleet with bombardment
        /// whose target the view shows with an Empire planetary shield takes a free minor character that can be an
        /// admiral, the nearest and best leader, made admiral aboard, so its leadership multiplies the fleet's
        /// bombardment through the shields. One admiral per fleet, kept in the post.
        /// </summary>
        BombardAdmirals,

        /// <summary>
        /// Alliance: a diplomacy on an own system is recalled once the side's own share there reaches the release
        /// share, as the Empire side does early on, but only while the view shows a populated core neutral with no own
        /// mission where the mission's diplomat can still win (chance at least the minimum). The freed diplomat goes
        /// through the normal expansion. Luke, Mon Mothma and the HQ system's mission are never released.
        /// </summary>
        NeutralRelease,

        /// <summary>
        /// Both sides: enemy agents the side's view shows at an own system on a hostile mission (seen by the own
        /// espionage there) make the free own major characters there leave for the nearest safe own system when the
        /// mission can take a character, and send the spare own troop with the best detection there as one more unit
        /// that can foil the mission. The systems with an own headquarters or the key characters are watched first.
        /// </summary>
        CounterIntel,

        /// <summary>
        /// Alliance: the blockade step runs for the Alliance too. Idle fleets at an own base take station over the
        /// Empire systems with the most known mines and refineries, so the facilities there stop. A fleet of an attack
        /// group or one carrying Luke or Mon Mothma never goes, and the blockades keep their later form from the start:
        /// mines and refineries only, at most one fleet in three, the enemy HQ system not skipped.
        /// </summary>
        AllianceBlockade,

        /// <summary>
        /// Alliance: the fleet hunt runs for the Alliance too. Idle fleets of one own base strike an Empire fleet the
        /// views show nearby when they are clearly stronger than the Empire's known strength in space there; the
        /// strikes go first at Empire fleets near the own HQ that could land more troops than it holds. A fleet of an
        /// attack group, on a blockade, or carrying Luke or Mon Mothma never goes.
        /// </summary>
        AllianceHunt,
    }

    /// <summary>
    /// The features of an aimatch command line: comma-separated step names; "none" for no step. Null for an unknown
    /// name.
    /// </summary>
    public static ImmutableHashSet<V7>? ParseFeatures(string list)
    {
        if (list.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        ImmutableHashSet<V7> set = [];
        foreach (string name in list.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            if (Enum.TryParse(name, ignoreCase: true, out V7 feature)
                && Enum.IsDefined(feature)
                && !int.TryParse(name, out _))
            {
                set = set.Add(feature);
            }
            else
            {
                return null;
            }
        }

        return set;
    }

    /// <summary>
    /// The steps that act only when this AI plays the Alliance; as the Empire the AI plays without them.
    /// </summary>
    public static readonly ImmutableHashSet<V7> AllianceOnlyFeatures =
        [V7.GuardedRest, V7.LineFleet, V7.AllianceBombard, V7.LastSweep, V7.LastScout, V7.OpenSwarm, V7.UsableHangar,
        V7.BombardAdmirals, V7.NeutralRelease, V7.AllianceBlockade, V7.AllianceHunt];

    /// <summary>
    /// A step under test is on: in <see cref="Features"/>, and for the Empire side only when it is not Alliance-only.
    /// This is how new steps are gated.
    /// </summary>
    internal bool On(V7 feature) =>
        Features.Contains(feature) && (Side == Owner.Alliance || !AllianceOnlyFeatures.Contains(feature));
}
