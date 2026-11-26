namespace OpenSWR.Sim;

/// <summary>
/// Tactical mission numbers of a task force or fighter group (the mission page's order): the UI mission and the
/// simulation mission use the same numbers. Recover is for fighter groups (mission 2); Withdraw is set by the world
/// withdraw.
/// </summary>
public enum TacticalMissionNumber
{
    /// <summary>No mission.</summary>
    None,
    /// <summary>Escort.</summary>
    Escort,
    /// <summary>Recover fighters.</summary>
    Recover,
    /// <summary>Withdraw.</summary>
    Withdraw,
    /// <summary>Attack fighters.</summary>
    AttackFighters,
    /// <summary>Attack capital ships.</summary>
    AttackCapitalShips,
    /// <summary>Attack the Death Star.</summary>
    AttackDeathStar,
    /// <summary>Left hook.</summary>
    LeftHook,
    /// <summary>Right hook.</summary>
    RightHook,
    /// <summary>Hammer.</summary>
    Hammer,
    /// <summary>Anvil.</summary>
    Anvil,
    /// <summary>Stop.</summary>
    Stop,
}
