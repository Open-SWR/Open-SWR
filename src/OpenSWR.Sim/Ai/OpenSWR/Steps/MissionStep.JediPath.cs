using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The Jedi path (Alliance, after Dagobah): Luke raids Palpatine's system to gain Force from the duels he evades, then
/// seeks Vader for his heritage, so that a capture by the Empire leads to a final battle he wins. Below the winning
/// Force he keeps away from Vader and Empire fleets on every other mission.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>True while the Jedi path sends its own raid, which the guard on Luke's other missions lets pass.</summary>
    bool _lukeTrialSending;

    /// <summary>
    /// Luke's trial, from his return from Dagobah until he knows his heritage: stage A (Force below the final battle win Force, heritage unknown) raids the system where a view
    /// at most <see cref="HuntAgeDays"/> old shows Palpatine and the same views show Vader elsewhere; while no such
    /// system is known, one special force spies on Palpatine's last known system once its view is older than
    /// <see cref="FreshDays"/>. Stage B (win Force reached, heritage unknown) goes to the system where a fresh view shows
    /// Vader, while the view shows Palpatine idle in an Empire system. The worth and success gates are skipped: the
    /// encounter is the point of the mission.
    /// </summary>
    void LukeTrial(
        GameState game,
        Known known,
        List<Character> free,
        ISet<GameObject?> targeted,
        Claims used,
        Action<IEnumerable<Covert>> sendCovert)
    {
        if (game.Known.Luke is not { DagobahCompleted: true, KnowsHeritage: false, Captured: false } luke
            || game.Known.Vader is not { } vader
            || game.Known.Palpatine is not { } palpatine)
        {
            return;
        }

        bool winForce = luke.Force >= game.Rules.FinalBattleWinForce;
        StarSystem? palpatineAt = SeenSystem(game, palpatine, HuntAgeDays);
        // Below the win Force any view of Vader keeps Luke away: a capture by him would end in a lost final battle.
        StarSystem? target = winForce
            ? (PalpatineIdleAtHome(game, palpatine) ? SeenSystem(game, vader, FreshDays) : null)
            : (palpatineAt is not null && palpatineAt != SeenSystem(game, vader, int.MaxValue) ? palpatineAt : null);
        // The spy goes while Luke is busy too, so the view is fresh by the time he is free.
        if (target is null && !winForce)
        {
            SpyOnPalpatine(game, palpatine, targeted, used);
        }

        if (target is null || !free.Contains(luke) || used.Contains(luke))
        {
            return;
        }

        if (TrialMission(game, known, luke, target, free, used) is not { } raid || targeted.Contains(raid.Target))
        {
            return;
        }

        _lukeTrialSending = true;
        sendCovert([raid]);
        _lukeTrialSending = false;
        if (!free.Contains(luke) && ai.Recorder is not null)
        {
            // Measurement only.
            ai.Recorder.LukeTrialRaids++;
        }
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
    /// Luke's mission at the trial system: sabotage of a planetary shield the view shows there, else of another enemy
    /// defence facility, else espionage of the system; with decoys by the decoy rule when the free special forces
    /// allow it. Null when no kind passes the eligibility check.
    /// </summary>
    Covert? TrialMission(
        GameState game, Known known, Character luke, StarSystem target, List<Character> free, Claims used)
    {
        IReadOnlyList<ViewObject> here = known.Contents(target);
        bool EnemyFacility(ViewObject v) => v.Owner == ai.Enemy && v.Usable && v.Object is not Character;
        GameObject? shield = here.Where(v => EnemyFacility(v) && v.In(Families.PlanetaryShield, Families.DeathStarShield))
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
    /// While Luke waits for a trial target: one free special force spies on the system of Palpatine's last view when
    /// that view is older than <see cref="FreshDays"/>.
    /// </summary>
    void SpyOnPalpatine(GameState game, Character palpatine, ISet<GameObject?> targeted, Claims used)
    {
        if (Knowledge.See(game, palpatine, ai.Side) is not { Captured: false, Destroyed: false, Location: StarSystem at }
            || game.Day - Knowledge.UpdatedDay(game, palpatine, ai.Side) <= FreshDays
            || targeted.Contains(at)
            || !ai.Desk.Room
            || TypeOf(game, MissionKind.Espionage) is not { } type)
        {
            return;
        }

        foreach (Agent force in FreeSpecialForces(game, used)
                     .OrderByDescending(a => Missions.Enhanced(game, a, SkillIndex.Espionage))
                     .ThenBy(a => a.Key))
        {
            if (MissionEligibility.Validate(
                    game, CommandType.CreateMission, ai.Side, type.Common.Ref, [force], [], at) is not null)
            {
                continue;
            }

            var command = new Command(CommandType.CreateMission, ai.Side)
            {
                Targets = [(force, GroupMode.Object)],
                ArgRef = at,
                Fields = [0, 0, type.Common.Ref],
            };
            if (ai.Desk.Issue(game, command, used))
            {
                targeted.Add(at);
                if (ai.Recorder is not null)
                {
                    // Measurement only.
                    ai.Recorder.LukeTrialSpies++;
                }

                return;
            }
        }
    }

    /// <summary>
    /// The guard on Luke's other missions (Jedi path on, after Dagobah, Force below the final battle win Force): none
    /// at a system where the views show Vader or an enemy fleet, since a capture there wastes the path.
    /// </summary>
    bool LukeHeldBack(GameState game, Known known, Agent agent, StarSystem? at) =>
        ai.On(V7.JediPath)
        && !_lukeTrialSending
        && agent is Character { Ref: Refs.Luke, DagobahCompleted: true } luke
        && luke.Force < game.Rules.FinalBattleWinForce
        && at is not null
        && ((game.Known.Vader is { } vader && SeenSystem(game, vader, int.MaxValue) == at)
            || known.Fleets(at, ai.Enemy).Count > 0);
}
