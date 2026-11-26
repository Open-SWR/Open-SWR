using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 5 of the OpenSWR AI and the sector rings it shares with rule 4: home
/// sector, ring distance, power base, frontier. Missions are CreateMission commands built as the mission window builds them (Team = one
/// character, ArgRef = the target, Fields [0, 0, type]); a type is used at a target only when <see cref="MissionEligibility"/>
/// passes it there (the window's list).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Days after which a system the side has not seen counts as unscouted again.</summary>
    public const int ScoutAgainDays = 60;
    /// <summary>At most this many characters scout at a time.</summary>
    public const int MaxScouts = 2;
    /// <summary>Fewer free characters than this after steps 1-4: one goes recruiting.</summary>
    public const int RecruitBelow = 4;

    /// <summary>The last decision day each system's view was live for the side (the covert memory's map).</summary>
    SortedDictionary<uint, int> _seen => Memory.Seen;

    /// <summary>
    /// Espionage and reconnaissance refresh only the side's frozen view of their system, so a success (the
    /// mission's TaskStatus message with TaskStatus 3) stamps its system as seen, and an espionage's extra system (EspionageExtraSystem message)
    /// too. Then the base acknowledgement.
    /// </summary>
    internal override void Receive(GameState game, ViewMessageType type, GameObject o, GameObject? a, GameObject? b)
    {
        if (type == ViewMessageType.TaskStatus && o is Mission { Kind: MissionKind.Espionage or MissionKind.Reconnaissance, TaskStatus: MissionTaskStatus.Succeeded, Objective: StarSystem s } m && m.Owner == Side) _seen[s.Ref] = game.Day;
        if (type is ViewMessageType.TaskStatus or ViewMessageType.CompletionStatus && o is Mission seen && seen.Owner == Side) ObserveMission(seen); // the covert experience counts
        if (type is ViewMessageType.TaskStatus or ViewMessageType.CompletionStatus && o is Mission retried && retried.Owner == Side) CharacterMissions.ObserveRetry(retried); // measurement
        if (type == ViewMessageType.TaskStatus && o is Mission { Kind: MissionKind.Recruitment, TaskStatus: MissionTaskStatus.Succeeded } recruited && recruited.Owner == Side) CharacterMissions.Recruited++; // counts against the characters left to recruit
        if (type == ViewMessageType.EspionageExtraSystem && o is Mission x && x.Owner == Side && a is StarSystem extra) _seen[extra.Ref] = game.Day;
        // rule 4: every foiled own mission (espionage too) marks its objective
        if (type == ViewMessageType.CompletionStatus && o is Mission { CompletionStatus: MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled, Objective: { } foiledAt } any && any.Owner == Side) CharacterMissions.MarkFoiledTarget(foiledAt);
        // a covert mission foiled (CompletionStatus 3 / 4 in the CompletionStatus message): its kind and objective wait CovertRetryDays
        if (type == ViewMessageType.CompletionStatus && o is Mission { CompletionStatus: MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled, Objective: { } objective } f && f.Owner == Side && CovertKinds.Contains(f.Kind))
        {
            _foiled[(f.Kind, objective.Ref)] = game.Day;
            if ((f.TargetLocation ?? Knowledge.Location(game, objective, Side)) is StarSystem at) MarkFoil(at, game.Day);
            KindFoiled(f.Kind, game.Day);
        }
        base.Receive(game, type, o, a, b);
    }

    // ---- sectors ----

    /// <summary>The side's sector picture of one decision: home sector, ring per sector, power base, frontier.</summary>
    internal sealed record SectorMap(Sector? Home, Dictionary<Sector, int> Ring, HashSet<Sector> PowerBase, HashSet<Sector> Frontier)
    {
        public int RingOf(StarSystem s) => Ring.GetValueOrDefault(s.Sector, int.MaxValue);
    }

    /// <summary>Forwards to <see cref="AiQueries.Sectors"/>.</summary>
    internal SectorMap Sectors(GameState game) => Queries.Sectors(game);

    // ---- rule 5: missions ----

    static MissionKind KindOf(uint missionType) => (MissionKind)Family.Of(missionType);

    /// <summary>
    /// An own character free for a mission: Existing, Completed, not Enroute, not on a mission, not captured or injured, no command
    /// post, at a system, and not aboard a ship or fleet ordered this decision (it would be Enroute at the execution).
    /// </summary>
    /// <summary>The early days of the race for the neutral systems, and the highest enemy share of a race target.</summary>
    public const int RaceDays = 400, RaceShare = 55;

    /// <summary>The own share at which an early diplomacy on an own system is recalled.</summary>
    public const int ReleaseShare = 70;

    /// <summary>The most commando subdue missions on one system in uprising.</summary>
    public const int SubdueTeams = 2;

    /// <summary>The late game (day, or own systems), the most abductions of Mon Mothma at once, and the most decoys with a lead.</summary>
    public const int LateDay = 800, LaterLateDay = 1000, LateSystems = 80, NinetySystems = 90, MothmaTeams = 2, MothmaDecoys = 3;

    /// <summary>Forwards to <see cref="AiQueries.LateGame"/>.</summary>
    bool LateGame(GameState game) => Queries.LateGame(game);

    /// <summary>Forwards to <see cref="AiQueries.Free"/>.</summary>
    bool Free(Character c, Claims used) => Queries.Free(c, used);

    // ---- scouting special forces ----

    /// <summary>Scouting units kept while known unexplored systems remain in the power base, the frontier or the home sector's ring 1.</summary>
    public const int ScoutUnitsWanted = 2;

    /// <summary>
    /// The special-force types the reconnaissance mission accepts for the side: the eligibility list's mask and side check
    /// (MissionEligibility: MissionMask subset of the type's SpecialForceMask, the side's flag), i.e. what the mission window would offer.
    /// </summary>
    internal static HashSet<uint> ReconTypes(GameState game, Owner side)
    {
        if (TypeOf(game, MissionKind.Reconnaissance) is not { } recon) return [];
        return [.. game.Definitions.SpecialForces.Where(f => f.MissionMask != 0 && recon.AllowsSpecialForce(f.MissionMask)
            && (side == Owner.Alliance ? f.Alliance : f.Empire) != 0).Select(f => f.Common.Ref)];
    }

    // ---- minimum chance ----

    /// <summary>Diplomacy and subdue start only at this attempt chance (%) or more.</summary>
    public const int MinChance = 25;
    /// <summary>A running diplomacy or subdue whose attempt chance stays below this (%) for <see cref="RecallDays"/> is recalled (MissionOrder command).</summary>
    public const int RecallChance = 15, RecallDays = 10;

    /// <summary>
    /// Measurement (aimatch only): one mission order as the AI decided it: kind, target, team, the estimated
    /// chance (percent; -1 = no estimate for the kind) and worth (-1 = none), and the known enemy defences at the target's
    /// system (troops, special forces, characters, fleets) from the side's views.
    /// </summary>
    public sealed record MissionEstimate(int Day, MissionKind Kind, GameObject Target, IReadOnlyList<Agent> Team, double Chance, double Worth,
        int Troops, int SpecialForces, int Characters, int Fleets);

    /// <summary>The playable type of a mission kind.</summary>
    internal static MissionRecord? TypeOf(GameState game, MissionKind kind) =>
        game.Definitions.Missions.Where(r => !r.Unlisted && KindOf(r.Common.Ref) == kind).OrderBy(r => r.Common.Ref).FirstOrDefault();
}
