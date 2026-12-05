using System.Diagnostics;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>
/// The OpenSWR AI's measurement in one game of a match: the part timings, logs and counters of every game, and the logs
/// the slices read only when the game records slices (null otherwise, so the controller skips their measurement work).
/// </summary>
public sealed class MatchRecorder : IAiRecorder
{
    string? _part;
    long _partStart;

    /// <summary>
    /// A recorder for one game; <paramref name="slices"/> switches on the logs the slice measurement reads.
    /// </summary>
    public MatchRecorder(bool slices)
    {
        if (!slices)
        {
            return;
        }

        (IdleReasons, RefusedEstimates, MissionEstimates, IntelAges, NoLaunchLog) = ([], [], [], [], []);
        (TroopRoomLog, TroopMoveLog, AssaultLossesSeen, PivotEvents, RetryRecords) = ([], [], [], [], []);
        SiegeAtTarget = [];
    }

    /// <summary>The wall time in ms of each part of every decision, by part name, one entry per decision.</summary>
    public Dictionary<string, List<double>> PartMs { get; } = [];

    /// <inheritdoc/>
    public void Part(string? name)
    {
        long now = Stopwatch.GetTimestamp();
        if (_part is not null)
        {
            if (!PartMs.TryGetValue(_part, out List<double>? times))
            {
                PartMs[_part] = times = [];
            }

            times.Add(Stopwatch.GetElapsedTime(_partStart, now).TotalMilliseconds);
        }
        (_part, _partStart) = (name, now);
    }

    /// <inheritdoc/>
    public string Step { get; set; } = "other";

    /// <inheritdoc/>
    public OpenSWRController.IdleProbe? Probe { get; set; }

    /// <inheritdoc/>
    public int TrainedWhileIdle { get; set; }

    /// <summary>Not recorded in a match (null).</summary>
    public List<(Command Command, OrderResult Result)>? IssueTrace { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.TroopMove>? TroopMoveLog { get; }

    /// <inheritdoc/>
    public Dictionary<ManufacturingManager, string>? IdleReasons { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.RefusedEstimate>? RefusedEstimates { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.PivotEvent>? PivotEvents { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.RetryRecord>? RetryRecords { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.MissionEstimate>? MissionEstimates { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.IntelDecision>? IntelAges { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.NoLaunch>? NoLaunchLog { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.SwarmTroopDecision>? TroopRoomLog { get; }

    /// <inheritdoc/>
    public List<OpenSWRController.AssaultLanding> OwnLandings { get; } = [];

    /// <inheritdoc/>
    public List<OpenSWRController.AssaultSeen>? AssaultLossesSeen { get; }

    /// <inheritdoc/>
    public SortedDictionary<string, int>? SiegeAtTarget { get; }

    /// <inheritdoc/>
    public List<(int Day, int Strength, int Defence)> SiegeLaunches { get; } = [];

    /// <inheritdoc/>
    public HashSet<(uint Fleet, uint Target)> SiegeJoined { get; } = [];

    /// <inheritdoc/>
    public List<(int Day, uint System)> TailBombardLog { get; } = [];

    /// <inheritdoc/>
    public List<uint> RimDropped { get; } = [];

    /// <inheritdoc/>
    public int AttackLaunches { get; set; }

    /// <inheritdoc/>
    public int BareSingleUses { get; set; }

    /// <inheritdoc/>
    public int Bombards { get; set; }

    /// <inheritdoc/>
    public int BlockadesSent { get; set; }

    /// <inheritdoc/>
    public int FleetHuntLaunches { get; set; }

    /// <inheritdoc/>
    public int FewerDecoys { get; set; }

    /// <inheritdoc/>
    public int SiegeDays { get; set; }

    /// <inheritdoc/>
    public int SiegeBombardTries { get; set; }

    /// <inheritdoc/>
    public int SiegeBombards { get; set; }

    /// <inheritdoc/>
    public int GuardedRestMoves { get; set; }

    /// <inheritdoc/>
    public int? GuardedRestFirstDay { get; set; }

    /// <inheritdoc/>
    public int LukeTrials { get; set; }

    /// <inheritdoc/>
    public Dictionary<string, int> LukeTrialReasons { get; } = [];

    /// <inheritdoc/>
    public int SupportHoldSent { get; set; }

    /// <inheritdoc/>
    public int SupportHoldLifted { get; set; }

    /// <inheritdoc/>
    public int RaceDiplomacySent { get; set; }

    /// <inheritdoc/>
    public List<(int Day, uint System, Owner Side, int Troops, int Moved)> Evacuations { get; } = [];

    /// <inheritdoc/>
    public int HqShiftMoves { get; set; }

    /// <inheritdoc/>
    public int? HqShiftFirstDay { get; set; }

    /// <inheritdoc/>
    public Dictionary<string, int> HqShiftTriggers { get; } = [];

    /// <inheritdoc/>
    public int DefenceGeneralPosts { get; set; }

    /// <inheritdoc/>
    public int DefenceGeneralMoves { get; set; }

    /// <inheritdoc/>
    public int BombardAdmiralPosts { get; set; }

    /// <inheritdoc/>
    public int VaderClearDrops { get; set; }

    /// <inheritdoc/>
    public int LukeTrialVaderAgeSum { get; set; }

    /// <inheritdoc/>
    public int LukeTrialVaderAges { get; set; }

    /// <inheritdoc/>
    public int SweepDecisions { get; set; }

    /// <inheritdoc/>
    public int EarlySweepDecisions { get; set; }

    /// <inheritdoc/>
    public int SweepLaunches { get; set; }

    /// <inheritdoc/>
    public int SweepLandings { get; set; }

    /// <inheritdoc/>
    public int LastScoutRecon { get; set; }

    /// <inheritdoc/>
    public int LastScoutHidden { get; set; }

    /// <inheritdoc/>
    public int RiskReserveSum { get; set; }

    /// <inheritdoc/>
    public int RiskReserveDecisions { get; set; }

    /// <inheritdoc/>
    public int NeutralReleases { get; set; }

    /// <inheritdoc/>
    public int CounterIntelThreats { get; set; }

    /// <inheritdoc/>
    public int CounterIntelProtects { get; set; }

    /// <inheritdoc/>
    public int CounterIntelDetectors { get; set; }

    /// <inheritdoc/>
    public int BlockadeCandidateSum { get; set; }

    /// <inheritdoc/>
    public int BlockadeDecisions { get; set; }
}
