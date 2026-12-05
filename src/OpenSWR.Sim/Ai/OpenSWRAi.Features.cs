using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that names the experimental steps under test.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The experimental steps under test, for benchmark runs: empty when none is being tested. A new step gets a member
    /// here and is gated in play code by <see cref="On"/>.
    /// </summary>
    public enum V7
    {
        /// <summary>
        /// Mon Mothma and Luke, when no step gave them an order, wait in the own system with the most detecting units
        /// in orbit, out of the enemy's reach (Alliance only).
        /// </summary>
        GuardedRest,

        /// <summary>
        /// Alliance: Luke goes alone on espionage to guarded Empire systems with no Empire character, to gain Force
        /// from the foiled missions he evades, keeps away from Vader below the final battle win Force, then meets Vader
        /// for his heritage, so a capture sets up a final battle he wins.
        /// </summary>
        JediPath,

        /// <summary>Alliance: while it holds both Vader and Palpatine, Coruscant becomes the siege target.</summary>
        CoruscantFinish,

        /// <summary>
        /// Alliance: own populated systems below the control share, with own troops and no known Empire fleet, get
        /// diplomacy first and at a lower chance gate (not from Luke or Mon Mothma), and keep it from recall.
        /// </summary>
        SupportHold,

        /// <summary>
        /// Alliance: the HQ moves to a guarded own system in another sector when an Empire force is coming to its
        /// system, a known Empire fleet is in its sector or its system rises up, at most once per cooldown.
        /// </summary>
        HqShift,

        /// <summary>
        /// Alliance: an own populated system between the safe share and the share where a diplomacy is released keeps
        /// a garrison of two, so a system diplomacy just lifted does not lose all but one troop at once.
        /// </summary>
        SupportHoldMargin,

        /// <summary>
        /// Alliance: an own system facing a known Empire troop fleet, with own troops and no general, gets a general
        /// with high leadership before the landing, so its defending troops win more duels; free for missions after.
        /// </summary>
        DefenceGeneral,

        /// <summary>
        /// Alliance, with the Jedi path: Luke's foil trial skips systems Vader, from where he was last seen, reaches
        /// about as soon as Luke or before he would leave, so Vader does not meet him there below the win Force.
        /// </summary>
        VaderClear,

        /// <summary>
        /// Alliance: only the two strongest attack groups want screens, interdictors (one each, side-wide), transports
        /// and bombardment, so the yards build line ships otherwise; with two groups formed, the other idle fleets join
        /// the nearest group fleet at its staging system instead of forming groups of their own.
        /// </summary>
        LineFleet,

        /// <summary>
        /// Alliance: diplomats other than Mon Mothma go to the populated neutral systems before recruitment and before
        /// own systems, the strongest to the neutral with their best chance; own systems get diplomacy only when at
        /// risk, and idle diplomats take frontier neutrals at a lower chance gate.
        /// </summary>
        NeutralFirst,

        /// <summary>
        /// Alliance: more rim drop trips at once, spread over different targets, those with a free raw-material slot
        /// first; with a quarter or more of the maintenance free and no production facility to order, construction
        /// yards order Mines and Refineries at the own unpopulated rim systems.
        /// </summary>
        RimFanOut,

        /// <summary>
        /// Alliance: the training facilities train the troop with the best attack strength for the attack groups' need
        /// also when it garrisons poorly; garrisons keep the cheapest troop, and landings load the strongest first.
        /// </summary>
        AssaultTroops,

        /// <summary>
        /// Alliance: the bombard step runs for the Alliance too, so its fleets in Empire-held systems where Alliance
        /// support is below one half bombard the garrison and defences before the landings.
        /// </summary>
        AllianceBombard,

        /// <summary>
        /// Alliance: sabotage and incite uprising start at a lower success gate, checked on the planned team with its
        /// decoys instead of the single first agent, so more covert missions go against Empire-held systems.
        /// </summary>
        CovertPush,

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
        /// Alliance, with the Alliance bombard step: once the side owns at least thirty systems and twice the systems
        /// its view shows Empire-held, an Empire-held Coruscant is the siege target. The siege groups launch with the
        /// attack troops their room carries and a bombardment above the known shields, bombard while the view shows
        /// Empire troops there, land only into an empty garrison, go home when they can do neither, and never pass the
        /// target over.
        /// </summary>
        CoruscantSiege,

        /// <summary>
        /// Alliance, with the assault troops step's training and loading: at a target the view shows defended, only
        /// assault-role troops aboard count toward the landing's troops, and the training facilities train assault
        /// troops while a current target is defended, limited only by the free maintenance.
        /// </summary>
        AssaultCorps,

        /// <summary>
        /// Alliance, with the line fleet, while the side dominates (it owns at least one and a half times the systems
        /// its view shows Empire-held, and the view shows one): idle fleets form groups beyond the main fleets. These
        /// extra groups take only targets with no known Empire fleet whose attack troops fit their fleet's troop room;
        /// the main groups keep every target.
        /// </summary>
        OpenSwarm,

        /// <summary>
        /// Alliance, while the side dominates (as the open swarm reads it): the threat garrison of a high-value system
        /// with no force coming is at most two troops above its garrison, so the troops beyond it are spare for the
        /// attack. The headquarters system keeps the full threat garrison; a held system with a force coming keeps
        /// its own rule.
        /// </summary>
        LeanGuard,

        /// <summary>
        /// Alliance, with the last sweep: the last sweep's rules also act just before the last-systems endgame, while
        /// the view shows eleven to twenty Empire systems and the side owns at least sixty.
        /// </summary>
        EarlySweep,

        /// <summary>
        /// Alliance: the troops spare at an own system follow the Empire side's rule. Troops still arriving free none
        /// of the troops sitting there: the Usable troops sitting in the system must cover what it keeps, and a system
        /// whose support control is not the side's keeps at least one, so no garrison leaves before its relief lands.
        /// </summary>
        SittingKeep,

        /// <summary>
        /// Alliance: the shipyards count a fleet's free fighter room only on its Usable capital ships, the only ships
        /// the game places new fighters on. A yard then no longer aims fighters at a fleet whose free room is on ships
        /// still under construction or still travelling to join it, an order the game refuses, and its turn reaches
        /// the capital-ship order instead.
        /// </summary>
        UsableHangar,

        /// <summary>
        /// Alliance: the Empire side's race for the neutral systems, with no day limit. A populated neutral near a
        /// known Empire system, where the Empire's share is at most the race share and a free own character arrives
        /// no later than from the nearest Empire system, comes first in the expansion, before the safe rim neutrals;
        /// it takes the nearest character whose chance passes, Luke and Mon Mothma kept out.
        /// </summary>
        ContestedNeutrals,

        /// <summary>
        /// Alliance, while the side dominates (as the open swarm reads it): an attack group fleet with bombardment
        /// whose target the view shows with an Empire planetary shield takes a free minor character that can be an
        /// admiral, the nearest and best leader, made admiral aboard, so its leadership multiplies the fleet's
        /// bombardment through the shields. One admiral per fleet, kept in the post.
        /// </summary>
        BombardAdmirals,

        /// <summary>
        /// Alliance: the shipyards' capital-ship and fighter orders keep back a reserve of maintenance, the most
        /// maintenance capacity one threatened own system carries (an own system at risk, or within reach of a known
        /// Empire fleet), so losing that system's mines or refineries does not put the side over its capacity and start
        /// the scrapping of units. Training and construction orders keep the full free maintenance.
        /// </summary>
        RiskReserve,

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
    /// The steps under test that act only when this AI plays the Empire; as the Alliance the AI plays without them.
    /// Empty when none is being tested.
    /// </summary>
    public static readonly ImmutableHashSet<V7> EmpireOnlyFeatures = [];

    /// <summary>
    /// The steps under test that act only when this AI plays the Alliance; as the Empire the AI plays without them.
    /// Empty when none is being tested.
    /// </summary>
    public static readonly ImmutableHashSet<V7> AllianceOnlyFeatures =
        [V7.GuardedRest, V7.JediPath, V7.CoruscantFinish, V7.SupportHold, V7.HqShift, V7.SupportHoldMargin,
        V7.DefenceGeneral, V7.VaderClear, V7.LineFleet, V7.NeutralFirst, V7.RimFanOut,
        V7.AssaultTroops, V7.AllianceBombard, V7.CovertPush, V7.LastSweep, V7.LastScout, V7.CoruscantSiege,
        V7.AssaultCorps, V7.OpenSwarm, V7.LeanGuard, V7.EarlySweep, V7.SittingKeep,
        V7.UsableHangar, V7.ContestedNeutrals, V7.BombardAdmirals, V7.RiskReserve,
        V7.NeutralRelease, V7.AllianceBlockade, V7.AllianceHunt];

    /// <summary>
    /// A step under test is on: in <see cref="Features"/>, for the Empire side only when it is Empire-only, and for the
    /// Alliance side only when it is Alliance-only. This is how new steps are gated.
    /// </summary>
    internal bool On(V7 feature) =>
        Features.Contains(feature)
        && (Side == Owner.Empire || !EmpireOnlyFeatures.Contains(feature))
        && (Side == Owner.Alliance || !AllianceOnlyFeatures.Contains(feature));
}
