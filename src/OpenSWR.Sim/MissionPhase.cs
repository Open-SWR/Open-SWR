namespace OpenSWR.Sim;

/// <summary>
/// Mission phases, in order (<see cref="Mission.Phase"/>): each phase advances to the next, except that a repeating
/// type goes back from Execution to Waiting and Ended stays.
/// </summary>
public static class MissionPhase
{
    /// <summary>The mission was created.</summary>
    public const int Created = 0;
    /// <summary>Set inside the mission creation.</summary>
    public const int Started = 1;
    /// <summary>Leader selection and the speed rule, at the origin.</summary>
    public const int LeaderSelection = 2;
    /// <summary>Encounter at the origin.</summary>
    public const int DepartureEncounter = 3;
    /// <summary>Travel to the target; waits until every member has arrived.</summary>
    public const int Travel = 4;
    /// <summary>Arrival: the phase check when the target differs from the origin.</summary>
    public const int Arrival = 5;
    /// <summary>Arrived: the members' EnrouteActive is cleared, then the phase check.</summary>
    public const int Arrived = 6;
    /// <summary>Encounter at the target.</summary>
    public const int ArrivalEncounter = 7;
    /// <summary>Waits for the mission timer at the target.</summary>
    public const int Waiting = 8;
    /// <summary>Encounter before the attempt (with the loyalty check).</summary>
    public const int TargetEncounter = 9;
    /// <summary>The attempt.</summary>
    public const int Execution = 10;
    /// <summary>The mission has ended.</summary>
    public const int Ended = 11;
}
