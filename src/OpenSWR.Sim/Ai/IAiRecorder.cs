namespace OpenSWR.Sim.Ai;

/// <summary>
/// Measurement of the OpenSWR computer opponent: logs and counters the controller fills while it decides, read only by
/// the
/// benchmark tool and by tests. Recording never changes a decision: the controller plays the same with or without a
/// recorder.
/// A null list or dictionary is off (nothing recorded, and the measurement work behind it skipped).
/// </summary>
public interface IAiRecorder
{
    /// <summary>
    /// Ends the running part of the decision and starts the part <paramref name="name"/> (null: none), for part
    /// timings.
    /// </summary>
    void Part(string? name);

    /// <summary>
    /// The step whose orders are being issued, written to <see cref="TroopMoveLog"/> ("other" between steps).
    /// </summary>
    string Step { get; set; }

    /// <summary>
    /// The probe of the next decision (null = off); the controller fills it and sets it back to null.
    /// </summary>
    OpenSWRController.IdleProbe? Probe { get; set; }

    /// <summary>Special-force training orders placed while more than half of the pool was idle.</summary>
    int TrainedWhileIdle { get; set; }

    /// <summary>Every issued command (result Ok) and every refused validation.</summary>
    List<(Command Command, OrderResult Result)>? IssueTrace { get; }

    /// <summary>The own troop move orders, with the step that issued them.</summary>
    List<OpenSWRController.TroopMove>? TroopMoveLog { get; }

    /// <summary>
    /// For every own manager at the last production decision, why it placed no order (or "ordered" / "busy").
    /// </summary>
    Dictionary<ManufacturingManager, string>? IdleReasons { get; }

    /// <summary>
    /// Every production order turned down by the estimate (recorded only while <see cref="IdleReasons"/> is on too).
    /// </summary>
    List<OpenSWRController.RefusedEstimate>? RefusedEstimates { get; }

    /// <summary>The starts and ends of pivots.</summary>
    List<OpenSWRController.PivotEvent>? PivotEvents { get; }

    /// <summary>The covert missions sent at a target with an earlier foil, with their decoys and outcome.</summary>
    List<OpenSWRController.RetryRecord>? RetryRecords { get; }

    /// <summary>The mission orders of the side with their estimates.</summary>
    List<OpenSWRController.MissionEstimate>? MissionEstimates { get; }

    /// <summary>The view age at each covert, attack and assault decision.</summary>
    List<OpenSWRController.IntelDecision>? IntelAges { get; }

    /// <summary>The first reason a group or an idle fleet launched no assault, per decision.</summary>
    List<OpenSWRController.NoLaunch>? NoLaunchLog { get; }

    /// <summary>The swarm group decisions; also switches on the landing records.</summary>
    List<OpenSWRController.SwarmTroopDecision>? TroopRoomLog { get; }

    /// <summary>
    /// The own troop landings with their outcome (filled only while <see cref="TroopRoomLog"/> is on).
    /// </summary>
    List<OpenSWRController.AssaultLanding>? OwnLandings { get; }

    /// <summary>The own systems lost to a troop assault, with what the side saw coming.</summary>
    List<OpenSWRController.AssaultSeen>? AssaultLossesSeen { get; }

    /// <summary>Decisions with own fleets at the siege target, by what the group did there.</summary>
    SortedDictionary<string, int>? SiegeAtTarget { get; }

    /// <summary>Each siege launch: day, combined strength, known defence.</summary>
    List<(int Day, int Strength, int Defence)>? SiegeLaunches { get; }

    /// <summary>The siege groups formed, as (fleet ref, target ref) pairs.</summary>
    HashSet<(uint Fleet, uint Target)>? SiegeJoined { get; }

    /// <summary>The Empire side's bombardments issued, as (day, system ref).</summary>
    List<(int Day, uint System)>? TailBombardLog { get; }

    /// <summary>The systems a rim drop took, in drop order.</summary>
    List<uint>? RimDropped { get; }

    /// <summary>Attack launches of the side.</summary>
    int AttackLaunches { get; set; }

    /// <summary>Assault and carrier sends that went with one troop because of the lowered need.</summary>
    int BareSingleUses { get; set; }

    /// <summary>Bombardments issued by the bombard step.</summary>
    int Bombards { get; set; }

    /// <summary>Blockades sent.</summary>
    int BlockadesSent { get; set; }

    /// <summary>Fleet hunt strikes launched.</summary>
    int FleetHuntLaunches { get; set; }

    /// <summary>Character-led missions sent with fewer decoys than their target.</summary>
    int FewerDecoys { get; set; }

    /// <summary>Decisions with a siege target.</summary>
    int SiegeDays { get; set; }

    /// <summary>Siege bombardments tried.</summary>
    int SiegeBombardTries { get; set; }

    /// <summary>Siege bombardments issued.</summary>
    int SiegeBombards { get; set; }

    /// <summary>Leader moves of the guarded rest (Mon Mothma and Luke to a guarded own system).</summary>
    int GuardedRestMoves { get; set; }

    /// <summary>The day of the first guarded rest move (null: none yet).</summary>
    int? GuardedRestFirstDay { get; set; }

    /// <summary>Jedi path missions sent with Luke (foil trials and heritage trials).</summary>
    int LukeTrials { get; set; }

    /// <summary>Jedi path decisions for Luke, counted by outcome (sent, no target, dropped, busy or claimed).</summary>
    Dictionary<string, int> LukeTrialReasons { get; }

    /// <summary>Support hold diplomacy missions sent to fragile own systems.</summary>
    int SupportHoldSent { get; set; }

    /// <summary>Race diplomacy missions sent: contested neutrals near a known enemy system.</summary>
    int RaceDiplomacySent { get; set; }

    /// <summary>
    /// Fragile own systems with a support hold diplomacy that reached the control share while still own.
    /// </summary>
    int SupportHoldLifted { get; set; }

    /// <summary>
    /// Every evacuate decision of the hold or evacuate step: day, system ref, the side, own usable troops there, and
    /// the troops moved out.
    /// </summary>
    List<(int Day, uint System, Owner Side, int Troops, int Moved)>? Evacuations { get; }

    /// <summary>HQ shift moves issued.</summary>
    int HqShiftMoves { get; set; }

    /// <summary>The day of the first HQ shift move (null: none yet).</summary>
    int? HqShiftFirstDay { get; set; }

    /// <summary>HQ shift moves by trigger (incoming, sector fleet, uprising).</summary>
    Dictionary<string, int> HqShiftTriggers { get; }

    /// <summary>Defence generals made general in a threatened own system.</summary>
    int DefenceGeneralPosts { get; set; }

    /// <summary>Defence general candidates moved to a threatened own system.</summary>
    int DefenceGeneralMoves { get; set; }

    /// <summary>Bombard admirals made admiral aboard an attack group fleet.</summary>
    int BombardAdmiralPosts { get; set; }

    /// <summary>Foil trial targets dropped by the Vader clear rule, summed over the decisions.</summary>
    int VaderClearDrops { get; set; }

    /// <summary>The ages of the side's view of Vader when a Jedi path trial is ordered, summed.</summary>
    int LukeTrialVaderAgeSum { get; set; }

    /// <summary>Jedi path trials ordered with a view of Vader (the count behind the age sum).</summary>
    int LukeTrialVaderAges { get; set; }

    /// <summary>Swarm decisions in the Alliance's last-systems endgame (with or without the last sweep).</summary>
    int SweepDecisions { get; set; }

    /// <summary>Swarm decisions under the Alliance's early sweep, before the last-systems endgame.</summary>
    int EarlySweepDecisions { get; set; }

    /// <summary>Attack launches in the Alliance's last-systems endgame.</summary>
    int SweepLaunches { get; set; }

    /// <summary>Troop landings ordered in the Alliance's last-systems endgame.</summary>
    int SweepLandings { get; set; }

    /// <summary>
    /// Reconnaissance missions sent in the Alliance's last-systems endgame (with or without the last scout).
    /// </summary>
    int LastScoutRecon { get; set; }

    /// <summary>
    /// Of <see cref="LastScoutRecon"/>: those sent to a system the Empire owned while the view did not show it
    /// Empire-held (truth at the send).
    /// </summary>
    int LastScoutHidden { get; set; }

    /// <summary>The risk reserve kept back from the shipyards, summed over the decisions that had one.</summary>
    int RiskReserveSum { get; set; }

    /// <summary>Production decisions with a risk reserve above 0 (the count behind the sum).</summary>
    int RiskReserveDecisions { get; set; }

    /// <summary>Diplomacy missions on own systems recalled by the neutral release.</summary>
    int NeutralReleases { get; set; }

    /// <summary>Enemy missions the side's view showed as hostile at own systems (counter-intelligence).</summary>
    int CounterIntelThreats { get; set; }

    /// <summary>Major characters moved away from a seen threat (counter-intelligence).</summary>
    int CounterIntelProtects { get; set; }

    /// <summary>Troops sent to a seen threat to foil it (counter-intelligence).</summary>
    int CounterIntelDetectors { get; set; }

    /// <summary>
    /// The Alliance's blockade turns, with the flag or without it: the sum over them of the fleets the step could take.
    /// </summary>
    int BlockadeCandidateSum { get; set; }

    /// <summary>The Alliance's blockade turns counted in <see cref="BlockadeCandidateSum"/>.</summary>
    int BlockadeDecisions { get; set; }
}
