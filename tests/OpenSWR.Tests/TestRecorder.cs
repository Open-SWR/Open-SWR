using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The OpenSWR AI's measurement in tests: every log off (null) until a test switches it on.</summary>
sealed class TestRecorder : IAiRecorder
{
    /// <summary>A recorder with every log on.</summary>
    public static TestRecorder AllOn() => new()
    {
        Probe = new(),
        IssueTrace = [],
        TroopMoveLog = [],
        IdleReasons = [],
        RefusedEstimates = [],
        PivotEvents = [],
        RetryRecords = [],
        MissionEstimates = [],
        IntelAges = [],
        NoLaunchLog = [],
        TroopRoomLog = [],
        OwnLandings = [],
        AssaultLossesSeen = [],
        SiegeAtTarget = [],
        SiegeLaunches = [],
        SiegeJoined = [],
        TailBombardLog = [],
        RimDropped = [],
        Evacuations = [],
    };

    /// <inheritdoc/>
    public void Part(string? name) { }

    /// <inheritdoc/>
    public string Step { get; set; } = "other";

    /// <inheritdoc/>
    public OpenSWRController.IdleProbe? Probe { get; set; }

    /// <inheritdoc/>
    public int TrainedWhileIdle { get; set; }

    /// <inheritdoc/>
    public List<(Command Command, OrderResult Result)>? IssueTrace { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.TroopMove>? TroopMoveLog { get; set; }

    /// <inheritdoc/>
    public Dictionary<ManufacturingManager, string>? IdleReasons { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.RefusedEstimate>? RefusedEstimates { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.PivotEvent>? PivotEvents { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.RetryRecord>? RetryRecords { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.MissionEstimate>? MissionEstimates { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.IntelDecision>? IntelAges { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.NoLaunch>? NoLaunchLog { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.SwarmTroopDecision>? TroopRoomLog { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.AssaultLanding>? OwnLandings { get; set; }

    /// <inheritdoc/>
    public List<OpenSWRController.AssaultSeen>? AssaultLossesSeen { get; set; }

    /// <inheritdoc/>
    public SortedDictionary<string, int>? SiegeAtTarget { get; set; }

    /// <inheritdoc/>
    public List<(int Day, int Strength, int Defence)>? SiegeLaunches { get; set; }

    /// <inheritdoc/>
    public HashSet<(uint Fleet, uint Target)>? SiegeJoined { get; set; }

    /// <inheritdoc/>
    public List<(int Day, uint System)>? TailBombardLog { get; set; }

    /// <inheritdoc/>
    public List<uint>? RimDropped { get; set; }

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
    public List<(int Day, uint System, Owner Side, int Troops, int Moved)>? Evacuations { get; set; }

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

/// <summary>Reads the test recorder attached to an OpenSWR controller.</summary>
static class TestRecorders
{
    /// <summary>The controller's <see cref="TestRecorder"/>.</summary>
    public static TestRecorder Recorded(this OpenSWRController ai) => (TestRecorder)ai.Recorder!;
}
