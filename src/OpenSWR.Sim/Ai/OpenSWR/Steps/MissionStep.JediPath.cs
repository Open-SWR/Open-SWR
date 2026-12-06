using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The Jedi path (Alliance): Luke gains Force from the foiled missions he evades, alone on espionage at guarded Empire
/// systems, then seeks Vader for his heritage, so that a capture by the Empire leads to a final battle he wins. Below
/// the winning Force he keeps away from Vader and Empire fleets on every other mission.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>
    /// True while the Jedi path sends its own trial, which the guard on Luke's other missions and the covert cap let
    /// pass.
    /// </summary>
    bool _lukeTrialSending;

    /// <summary>
    /// Luke's trial while he does not know his heritage, from the start of the game. Stage A (Force below the final
    /// battle win Force): Luke alone on espionage at the nearest system of <see cref="FoilTrialTargets"/>; the foil is
    /// the point, since every evasion of a foiled member gains him Force, so no decoys and no worth gate. Stage B (win
    /// Force reached, after Dagobah): the system where a fresh view shows Vader, while the view shows Palpatine idle in
    /// an Empire system and the view of Vader's system shows no Empire fleet there, or Vader aboard one; the worth and
    /// success gates are skipped, the encounter is the point of the mission.
    /// </summary>
    void LukeTrial(
        GameState game,
        Known known,
        List<Character> free,
        ISet<GameObject?> targeted,
        Claims used,
        Action<IEnumerable<Covert>> sendCovert)
    {
        if (game.Known.Luke is not { KnowsHeritage: false, Captured: false } luke)
        {
            return;
        }

        bool winForce = luke.Force >= game.Rules.FinalBattleWinForce;
        string stage = winForce ? "B" : "A";
        if (!free.Contains(luke) || used.Contains(luke) || Missions.Location(luke) is not StarSystem at)
        {
            TrialReason(
                used.ClaimedBy(luke) is { } step
                    ? $"{stage} claimed by {step}"
                    : luke.Mission is { } mission
                        ? $"{stage} on {mission.Kind}"
                        : $"{stage} not free otherwise");
            return;
        }

        Covert? trial = winForce
            ? HeritageTrial(game, known, luke, free, used)
            : FoilTrial(game, known, luke, at, targeted);
        if (trial is { } covert && !targeted.Contains(covert.Target))
        {
            _lukeTrialSending = true;
            sendCovert([covert]);
            _lukeTrialSending = false;
            TrialReason(free.Contains(luke) ? $"{stage} dropped by a cap" : $"{stage} sent");
            if (!free.Contains(luke) && ai.Recorder is not null)
            {
                // Measurement only.
                ai.Recorder.LukeTrials++;
                VaderViewAge(game);
            }
        }
        else if (ai.Recorder is not null)
        {
            // Measurement only.
            TrialReason($"{stage} no target{(winForce ? "" : NoTargetReason(game, known, at))}");
        }

        // Below the win Force Luke waits for the next trial rather than taking a long mission elsewhere.
        if (!winForce && free.Remove(luke))
        {
            used.Claim(luke);
        }
    }

    /// <summary>
    /// Measurement only: why no foil trial target was found. Systems that qualify but are targeted or fail the
    /// eligibility check, else enemy systems with enough detecting units but an enemy character in a view at most
    /// twice <see cref="FreshDays"/> old, else systems only the Vader clear rule removed, else such systems without a
    /// character but only older views, else too few detecting units everywhere.
    /// </summary>
    string NoTargetReason(GameState game, Known known, StarSystem at)
    {
        if (FoilTrialTargets(game, known, at, 2 * FreshDays, ai.On(V7.VaderClear)).Any())
        {
            return ": targeted or not eligible";
        }

        if (ai.On(V7.VaderClear) && FoilTrialTargets(game, known, at, 2 * FreshDays, false).Any())
        {
            return ": Vader near";
        }

        bool withCharacter = false;
        bool stale = false;
        foreach (StarSystem system in game.Systems.Where(s => s != game.Known.Coruscant
            && Knowledge.See(game, s, ai.Side) is { Destroyed: false, Owner: var owner } && owner == ai.Enemy))
        {
            (int detectors, bool character) = Detectors(known, system);
            if (detectors < TrialDetectors)
            {
                continue;
            }

            bool fresh = game.Day - Knowledge.UpdatedDay(game, system, ai.Side) <= 2 * FreshDays;
            withCharacter |= fresh && character;
            stale |= !fresh && !character;
        }

        return withCharacter ? ": characters there" : stale ? ": views stale" : ": too few detectors";
    }

    /// <summary>Measurement only: the age of the side's view of Vader when a trial is ordered.</summary>
    void VaderViewAge(GameState game)
    {
        if (ai.Recorder is { } recorder && game.Known.Vader is { } vader
            && SeenSystem(game, vader, int.MaxValue) is not null)
        {
            recorder.LukeTrialVaderAgeSum += game.Day - Knowledge.UpdatedDay(game, vader, ai.Side);
            recorder.LukeTrialVaderAges++;
        }
    }

    /// <summary>Measurement only: counts one decision's Jedi path outcome for Luke under its reason.</summary>
    void TrialReason(string reason)
    {
        if (ai.Recorder is { } recorder)
        {
            recorder.LukeTrialReasons[reason] = recorder.LukeTrialReasons.GetValueOrDefault(reason) + 1;
        }
    }

    /// <summary>
    /// Stage A: Luke alone on espionage at the nearest system of <see cref="FoilTrialTargets"/> (ties: key) that
    /// passes the eligibility check and is not targeted yet, with views at most <see cref="FreshDays"/> old first,
    /// then up to twice that; null when none does.
    /// </summary>
    Covert? FoilTrial(GameState game, Known known, Character luke, StarSystem at, ISet<GameObject?> targeted)
    {
        if (TypeOf(game, MissionKind.Espionage) is not { } type)
        {
            return null;
        }

        bool vaderClear = ai.On(V7.VaderClear);
        if (vaderClear && ai.Recorder is { } recorder)
        {
            // Measurement only.
            recorder.VaderClearDrops += FoilTrialTargets(game, known, at, 2 * FreshDays, false).Count()
                - FoilTrialTargets(game, known, at, 2 * FreshDays, true).Count();
        }

        foreach (int maxAge in new[] { FreshDays, 2 * FreshDays })
        {
            foreach (StarSystem system in FoilTrialTargets(game, known, at, maxAge, vaderClear)
                         .OrderBy(s => Orders.TravelDays(game, at, s, ReachSpeed))
                         .ThenBy(s => s.Key))
            {
                if (!targeted.Contains(system)
                    && MissionEligibility.Validate(
                        game, CommandType.CreateMission, ai.Side, type.Common.Ref, [luke], [], system) is null)
                {
                    return new(MissionKind.Espionage, system, [luke], 0, -1, []);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The systems for a foil trial: enemy systems a view at most <paramref name="maxAge"/> days old shows with at
    /// least <see cref="TrialDetectors"/> detecting units and no enemy character, not Coruscant and not the system of
    /// any view of Vader. With no character there the evasion roll meets no defender's combat skill, so Luke nearly
    /// always evades, and a capture by Vader would end in a lost final battle. With <paramref name="vaderClear"/> also
    /// not a system Vader, from his last seen system, reaches at most <see cref="VaderClearStayDays"/> days after Luke
    /// does from <paramref name="at"/>, since Vader can come while Luke is still there.
    /// </summary>
    internal IEnumerable<StarSystem> FoilTrialTargets(GameState game, Known known, StarSystem at, int maxAge, bool vaderClear)
    {
        StarSystem? vaderAt = game.Known.Vader is { } vader ? SeenSystem(game, vader, int.MaxValue) : null;
        foreach (StarSystem system in game.Systems)
        {
            if (system == game.Known.Coruscant
                || system == vaderAt
                || Knowledge.See(game, system, ai.Side) is not { Destroyed: false } view
                || view.Owner != ai.Enemy
                || game.Day - Knowledge.UpdatedDay(game, system, ai.Side) > maxAge)
            {
                continue;
            }

            (int detectors, bool character) = Detectors(known, system);
            if (!character && detectors >= TrialDetectors
                && !(vaderClear && vaderAt is not null
                    && Orders.TravelDays(game, vaderAt, system, ReachSpeed)
                        <= Orders.TravelDays(game, at, system, ReachSpeed) + VaderClearStayDays))
            {
                yield return system;
            }
        }
    }

    /// <summary>
    /// The enemy detecting units the side's view shows at a system, as the foil check walks them (fighters and troops
    /// in the system; capital ships of its fleets with their fighters and troops), and whether the view shows an enemy
    /// character there or aboard those fleets and ships.
    /// </summary>
    (int Detectors, bool Character) Detectors(Known known, StarSystem system)
    {
        int detectors = 0;
        bool character = false;
        bool Detector(ViewObject v) =>
            v.Usable && (Family.IsFighter(v.Object.Type) || Family.IsTroop(v.Object.Type));
        void Count(IEnumerable<ViewObject> views)
        {
            foreach (ViewObject v in views.Where(v => v.Owner == ai.Enemy))
            {
                character |= v.Object is Character;
                detectors += Detector(v) ? 1 : 0;
            }
        }

        IReadOnlyList<ViewObject> here = known.Contents(system);
        Count(here);
        foreach (ViewObject fleet in here.Where(v => v.Object is Fleet && v.Owner == ai.Enemy && v.Usable))
        {
            IReadOnlyList<ViewObject> ships = known.Contents(fleet.Object);
            Count(ships);
            foreach (ViewObject ship in ships.Where(v => Family.IsCapitalShip(v.Object.Type) && v.Owner == ai.Enemy))
            {
                detectors += ship.Usable ? 1 : 0;
                Count(known.Contents(ship.Object));
            }
        }

        return (detectors, character);
    }

    /// <summary>
    /// Stage B: Luke's mission at the system where a fresh view shows Vader, while the view shows Palpatine idle in an
    /// Empire system, and Vader's system shows no enemy fleet or Vader aboard one, so that Vader meets Luke before any
    /// fleet unit foils him. Null when no such system or mission.
    /// </summary>
    Covert? HeritageTrial(GameState game, Known known, Character luke, List<Character> free, Claims used)
    {
        if (!luke.DagobahCompleted
            || game.Known.Vader is not { } vader
            || game.Known.Palpatine is not { } palpatine
            || !PalpatineIdleAtHome(game, palpatine)
            || SeenSystem(game, vader, FreshDays) is not { } target
            || (known.Fleets(target, ai.Enemy).Count > 0 && Knowledge.ViewParent(game, vader, ai.Side) == target))
        {
            return null;
        }

        return TrialMission(game, known, luke, target, free, used);
    }

    /// <summary>
    /// The system a character's view places it in (directly or aboard a fleet there), not captured and seen at most
    /// <paramref name="maxAge"/> days ago; null otherwise.
    /// </summary>
    StarSystem? SeenSystem(GameState game, Character character, int maxAge) =>
        Knowledge.See(game, character, ai.Side) is { Captured: false, Destroyed: false, Location: StarSystem at }
            && game.Day - Knowledge.UpdatedDay(game, character, ai.Side) <= maxAge
            ? at
            : null;

    /// <summary>
    /// The view shows Palpatine directly in an Empire system (not aboard a fleet, so not travelling), seen within
    /// <see cref="FreshDays"/>.
    /// </summary>
    bool PalpatineIdleAtHome(GameState game, Character palpatine) =>
        SeenSystem(game, palpatine, FreshDays) is { } at
        && Knowledge.ViewParent(game, palpatine, ai.Side) == at
        && Knowledge.See(game, at, ai.Side).Owner == ai.Enemy;

    /// <summary>
    /// Luke's stage B mission at Vader's system: sabotage of a planetary shield the view shows there, else of another
    /// enemy defence facility, else espionage of the system; with decoys by the decoy rule when the free special forces
    /// allow it. Null when no kind passes the eligibility check.
    /// </summary>
    Covert? TrialMission(
        GameState game, Known known, Character luke, StarSystem target, List<Character> free, Claims used)
    {
        IReadOnlyList<ViewObject> here = known.Contents(target);
        bool EnemyFacility(ViewObject v) => v.Owner == ai.Enemy && v.Usable && v.Object is not Character;
        GameObject? shield = here
            .Where(v => EnemyFacility(v) && v.In(Families.PlanetaryShield, Families.DeathStarShield))
            .Select(v => v.Object)
            .OrderBy(o => o.Key)
            .FirstOrDefault();
        GameObject? defence = here.Where(v => EnemyFacility(v) && v.In(Families.IonCannon, Families.Shipyard))
            .Select(v => v.Object)
            .OrderBy(o => o.Key)
            .FirstOrDefault();
        StarSystem? median = MedianSystem(game, known);
        CovertKnown covertKnown = Assume(game, known, target, KnownAt(game, known, target, true, median), median);
        IEnumerable<Agent> pool = free.Cast<Agent>()
            .Concat(FreeSpecialForces(game, used))
            .Where(a => a != luke && !used.Contains(a));
        foreach ((MissionKind kind, GameObject? objective) in new[]
                 {
                     (MissionKind.Sabotage, shield ?? defence),
                     (MissionKind.Espionage, (GameObject?)target),
                 })
        {
            if (objective is null || TypeOf(game, kind) is not { } type)
            {
                continue;
            }

            bool Valid(List<Agent> team, List<Agent> decoys) =>
                MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, type.Common.Ref, team, [.. decoys], objective) is null;
            if (!Valid([luke], []))
            {
                continue;
            }

            (List<Agent> team, List<Agent> decoys) =
                AgentDecoys(game, kind, objective, covertKnown, [luke], [], pool, Valid, out _, known) is { } planned
                    ? planned
                    : ([luke], []);
            return new(kind, objective, team, 0, -1, decoys);
        }

        return null;
    }

    /// <summary>
    /// A running Jedi path trial (Jedi path on): Luke alone on espionage. It does not count against
    /// <see cref="MaxCovert"/>, so the other covert missions do not hold Luke's trials back.
    /// </summary>
    bool LukeTrialRunning(Mission mission) =>
        ai.On(V7.JediPath)
        && mission.Kind == MissionKind.Espionage
        && mission.Team is [Character { Ref: Refs.Luke }];

    /// <summary>
    /// The guard on Luke's other missions (Jedi path on, Force below the final battle win Force): none
    /// at a system where the views show Vader or an enemy fleet, since a capture there wastes the path.
    /// </summary>
    bool LukeHeldBack(GameState game, Known known, Agent agent, StarSystem? at) =>
        ai.On(V7.JediPath)
        && !_lukeTrialSending
        && agent is Character { Ref: Refs.Luke } luke
        && luke.Force < game.Rules.FinalBattleWinForce
        && at is not null
        && ((game.Known.Vader is { } vader && SeenSystem(game, vader, int.MaxValue) == at)
            || known.Fleets(at, ai.Enemy).Count > 0);
}
