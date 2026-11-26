namespace OpenSWR.Sim;

/// <summary>Tactical right-panel pages.</summary>
public enum TacticalPage
{
    /// <summary>Nothing selected.</summary>
    Empty,
    /// <summary>A single ship.</summary>
    Ship,
    /// <summary>A fighter group.</summary>
    FighterGroup,
    /// <summary>A ship of a task force.</summary>
    TaskForceShip,
    /// <summary>Mission choices.</summary>
    Missions,
    /// <summary>Tactic choices.</summary>
    Tactics,
    /// <summary>Game options.</summary>
    Options,
    /// <summary>Withdraw confirmation.</summary>
    WithdrawConfirm
}
