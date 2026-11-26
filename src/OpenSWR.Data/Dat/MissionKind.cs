namespace OpenSWR.Data.Dat;

/// <summary>Mission kinds: the family of the mission type.</summary>
public enum MissionKind : uint
{
    /// <summary>Move a fleet or character to another system.</summary>
    Move = 65,
    /// <summary>Return a character or fleet to where it came from.</summary>
    Return = 66,
    /// <summary>Automatic routing of a released or adrift character to a friendly system.</summary>
    Autorouting = 67,
    /// <summary>A character drifting in space after losing its ship.</summary>
    Adrift = 68,
    /// <summary>Raise the support of a system for the mission's side.</summary>
    Diplomacy = 81,
    /// <summary>Reveal what a system holds.</summary>
    Espionage = 82,
    /// <summary>Ship, facility or troop design research.</summary>
    Research = 83,
    /// <summary>Scout a system with a special force.</summary>
    Reconnaissance = 84,
    /// <summary>Recruit a new character.</summary>
    Recruitment = 85,
    /// <summary>Start an uprising on an enemy system.</summary>
    InciteUprising = 86,
    /// <summary>End an uprising on an own system.</summary>
    SubdueUprising = 87,
    /// <summary>Train a Force user under a teacher.</summary>
    JediTraining = 88,
    /// <summary>Free a captured character.</summary>
    Rescue = 97,
    /// <summary>Capture an enemy character.</summary>
    Abduction = 98,
    /// <summary>Wound or kill an enemy character.</summary>
    Assassination = 99,
    /// <summary>Story: Han's rescue at the palace.</summary>
    Palace = 100,
    /// <summary>Story: bounty hunters after Han.</summary>
    Bounty = 101,
    /// <summary>Destroy an enemy facility or ship.</summary>
    Sabotage = 105,
    /// <summary>Sabotage the Death Star under construction.</summary>
    DeathStarSabotage = 106,
    /// <summary>Story: Luke's training on Dagobah.</summary>
    Dagobah = 113,
    /// <summary>Story: vacation or sabbatical.</summary>
    Vacation = 114,
    /// <summary>Story: pickup.</summary>
    Pickup = 115,
}
