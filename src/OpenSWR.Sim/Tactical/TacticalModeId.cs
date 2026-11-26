namespace OpenSWR.Sim;

/// <summary>Tactical UI mode ids (the mode the screen is in).</summary>
public enum TacticalModeId
{
    /// <summary>Nothing selected.</summary>
    Idle,
    /// <summary>A task force selected (the slot is the mode's own field).</summary>
    TaskForce,
    /// <summary>A fighter group selected (the colour is the mode's own field).</summary>
    FighterGroup,
    /// <summary>A nav point selected.</summary>
    NavPoint,
    /// <summary>An own ship selected.</summary>
    OwnShip,
    /// <summary>An enemy unit selected.</summary>
    Enemy,
    /// <summary>Several units selected.</summary>
    Multi,
    /// <summary>Superlaser targeting.</summary>
    Superlaser,
}
