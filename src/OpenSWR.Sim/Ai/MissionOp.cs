namespace OpenSWR.Sim.Ai;

/// <summary>
/// Mission operation: the op record of one mission. It holds the key (the mission's UserID), the produce state, flags
/// (team complete, decoys done, staging found, member at staging, target found, score zero, gave up, recheck kept
/// somebody, retired, send the MissionOrder command, review, mission running), the mission, type, objective, target,
/// staging, team, decoys, failures and marked sector. Object-kind ops also hold the owning fleet op, theater sector,
/// assignment priority and the mission-type mask; the outside-theater flag marks staging outside the theater.
/// </summary>
public sealed class MissionOp(int key, OpClass @class, Owner side)
{
    /// <summary>The op's key, the mission's UserID.</summary>
    public int Key { get; } = key;
    /// <summary>The op's mission class.</summary>
    public OpClass Class { get; } = @class;
    /// <summary>The side running the op.</summary>
    public Owner Side { get; } = side;
    /// <summary>The op's produce state.</summary>
    public int State { get; set; }
    /// <summary>The team has its full size.</summary>
    public bool TeamComplete { get; set; }
    /// <summary>The decoy pick is done.</summary>
    public bool DecoysDone { get; set; }
    /// <summary>A staging system was found.</summary>
    public bool StagingFound { get; set; }
    /// <summary>Every member is at the staging system.</summary>
    public bool AtStaging { get; set; }
    /// <summary>A target was found.</summary>
    public bool TargetFound { get; set; }
    /// <summary>The score reads 0. No writer: always clear; kept because the original's score code tests it.</summary>
    public bool ScoreZero { get; set; }
    /// <summary>Object kind: the staging system lies outside the theater.</summary>
    public bool OutsideTheater { get; set; }
    /// <summary>Too many failures: at the mission's end the team leaves and the staging is dropped.</summary>
    public bool GaveUp { get; set; }
    /// <summary>The member recheck kept somebody.</summary>
    public bool KeptMember { get; set; }
    /// <summary>The op is marked for removal.</summary>
    public bool Retired { get; set; }
    /// <summary>Recall the running mission (MissionOrder command).</summary>
    public bool Recall { get; set; }
    /// <summary>Review the running mission: recall it when its target is no longer valid.</summary>
    public bool Review { get; set; }
    /// <summary>The mission is running.</summary>
    public bool Running { get; set; }
    /// <summary>The mission the op runs.</summary>
    public Mission? Mission { get; set; }
    /// <summary>The mission's objective object.</summary>
    public GameObject? Objective { get; set; }
    /// <summary>The target system.</summary>
    public StarSystem? Target { get; set; }
    /// <summary>The staging system.</summary>
    public StarSystem? Staging { get; set; }
    /// <summary>The agents on the team.</summary>
    public List<AiAgent> Team { get; } = [];
    /// <summary>The decoy agents.</summary>
    public List<AiAgent> Decoys { get; } = [];
    /// <summary>The missions this op has finished; a mission in this set never attaches again.</summary>
    public HashSet<GameObject> Finished { get; } = [];
    /// <summary>Failed attempts so far.</summary>
    public int Failures { get; set; }
    /// <summary>The sector marked for the op.</summary>
    public AiSector? Marked { get; set; }
    /// <summary>The fleet op that owns the op (object-kind ops).</summary>
    public FleetOp? FleetOp { get; set; }
    /// <summary>The theater sector (object-kind ops).</summary>
    public AiSector? Theater { get; set; }
    /// <summary>The assignment priority (object-kind ops).</summary>
    public int Priority { get; set; }
    /// <summary>The team capability of the abduction and assassination classes.</summary>
    public bool TeamCapability(AiAgent a) => Class.Family == MissionKind.Assassination ? a.Can.Assassination
        : a.Can.Abduction;
    /// <summary>Selectable by planner 4 when no mission is running.</summary>
    public bool Selectable => !Running;
}
