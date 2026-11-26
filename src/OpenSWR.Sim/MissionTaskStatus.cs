namespace OpenSWR.Sim;

/// <summary>Mission TaskStatus.</summary>
public enum MissionTaskStatus
{
    /// <summary>The task is not decided yet.</summary>
    Pending,
    /// <summary>The task failed.</summary>
    Failed,
    /// <summary>The task succeeded.</summary>
    Succeeded,
}
