namespace OpenSWR.Sim.Ai;

/// <summary>The mission step's tuning.</summary>
internal sealed partial class MissionStep
{
    /// <summary>The pool target, as a share of the maintenance capacity.</summary>
    public const double AgentPool = 0.03;
    /// <summary>The pool cap, as a share of the maintenance capacity.</summary>
    public const double AgentShare = 0.05;

    /// <summary>A pivot lasts at most this many days.</summary>
    public const int PivotDays = 60;

    /// <summary>Running sabotage missions at most.</summary>
    public const int MaxSabotage = 2;
    /// <summary>Running incite missions at most.</summary>
    public const int MaxIncite = 1;

    /// <summary>At most this many covert missions run at a time (at most one of them Jedi training).</summary>
    public const int MaxCovert = 3;

    /// <summary>
    /// A team member joins when its worth gain is at least this share of the target's value; its expected loss is
    /// inside worth already.
    /// </summary>
    public const double MinJoinGain = 0.01;

    /// <summary>
    /// Special-force espionage takes a decoy only while the idle special forces exceed this share of the pool.
    /// </summary>
    public const double IdleReserve = 0.25;

    /// <summary>Days after which a system the side has not seen counts as unscouted again.</summary>
    public const int ScoutAgainDays = 60;

    /// <summary>At most this many characters scout at a time.</summary>
    public const int MaxScouts = 2;

    /// <summary>Fewer free characters than this after steps 1-4: one goes recruiting.</summary>
    public const int RecruitBelow = 4;

    /// <summary>The early days of the race for the neutral systems.</summary>
    public const int RaceDays = 400;
    /// <summary>The highest enemy share of a race target.</summary>
    public const int RaceShare = 55;

    /// <summary>The own share at which an early diplomacy on an own system is recalled.</summary>
    public const int ReleaseShare = 70;

    /// <summary>The most commando subdue missions on one system in uprising.</summary>
    public const int SubdueTeams = 2;

    /// <summary>
    /// Scouting units kept while known unexplored systems remain in the power base, the frontier or the home sector's
    /// ring 1.
    /// </summary>
    public const int ScoutUnitsWanted = 2;

    /// <summary>Diplomacy and subdue start only at this attempt chance (%) or more.</summary>
    public const int MinChance = 25;

    /// <summary>
    /// A running diplomacy or subdue whose attempt chance stays below this (%) for <see cref="RecallDays"/> is recalled
    /// (MissionOrder command).
    /// </summary>
    public const int RecallChance = 15;
    /// <summary>The days a running mission's chance stays below <see cref="RecallChance"/> before the recall.</summary>
    public const int RecallDays = 10;

    /// <summary>
    /// The mission phase in which the team works at its objective (the phase timer runs); a recall order is issued only
    /// then.
    /// </summary>
    const int WorkPhase = 8;

    /// <summary>A character location older than this many days counts as lost.</summary>
    public const int HuntAgeDays = 30;

    /// <summary>
    /// Vader's abduction: the longest travel to the target's system (a target that sits still is still there when Vader
    /// arrives).
    /// </summary>
    public const int MaxVaderDays = 15;

    /// <summary>Vader's abduction: the least estimated success for an order.</summary>
    public const double MinVaderSuccess = 0.5;

    /// <summary>Watch missions running at once (they also count as scouting for <see cref="MaxScouts"/>).</summary>
    public const int MaxWatches = 2;

    /// <summary>The fewest known detectors at an enemy-held system before assumed ones stand in.</summary>
    public const int AssumedDetectors = 1;

    /// <summary>The view age that makes a system in reach an intel target.</summary>
    public const int CoverDays = 60;

    /// <summary>The most abductions of Mon Mothma at once.</summary>
    public const int MothmaTeams = 2;
    /// <summary>The most decoys with a lead.</summary>
    public const int MothmaDecoys = 3;

    /// <summary>The best members by covert skill tried as a covert team's first member.</summary>
    public const int FirstMemberTries = 3;
    /// <summary>Worth an abduction adds to the target character's value.</summary>
    public const int AbductionBonus = 10;
    /// <summary>Sabotage worth of a facility per point of its maintenance.</summary>
    public const int SabotageMaintenanceWorth = 5;
    /// <summary>Sabotage worth factor at an important enemy system.</summary>
    public const int SabotageImportantFactor = 2;
    /// <summary>Incite targets: enemy systems whose enemy support share is below this.</summary>
    public const int InciteSupportBelow = 50;
    /// <summary>Incite worth in the power base or frontier sectors.</summary>
    public const int InciteNearWorth = 30;
    /// <summary>Incite worth elsewhere.</summary>
    public const int InciteFarWorth = 10;
    /// <summary>Jedi training worth.</summary>
    public const int JediTrainingWorth = 40;
}
