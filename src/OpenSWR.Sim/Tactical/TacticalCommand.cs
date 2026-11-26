namespace OpenSWR.Sim;

/// <summary>Tactical screen command ids (buttons and keys).</summary>
public enum TacticalCommand
{
    /// <summary>Task-force buttons 1 to 8, in slot order.</summary>
    TaskForce1,
    /// <summary>Task-force button 2.</summary>
    TaskForce2,
    /// <summary>Task-force button 3.</summary>
    TaskForce3,
    /// <summary>Task-force button 4.</summary>
    TaskForce4,
    /// <summary>Task-force button 5.</summary>
    TaskForce5,
    /// <summary>Task-force button 6.</summary>
    TaskForce6,
    /// <summary>Task-force button 7.</summary>
    TaskForce7,
    /// <summary>Task-force button 8.</summary>
    TaskForce8,
    /// <summary>Fighter-group buttons by colour: Red, Blue, Green, Gold.</summary>
    FighterGroup1,
    /// <summary>Blue fighter-group button.</summary>
    FighterGroup2,
    /// <summary>Green fighter-group button.</summary>
    FighterGroup3,
    /// <summary>Gold fighter-group button.</summary>
    FighterGroup4,
    /// <summary>Fire the superlaser.</summary>
    Superlaser,
    /// <summary>Nav-point list toggles: NavList4 toggles list 3 ... NavList1 toggles list 0.</summary>
    NavList4,
    /// <summary>Toggle nav-point list 2.</summary>
    NavList3,
    /// <summary>Toggle nav-point list 1.</summary>
    NavList2,
    /// <summary>Toggle nav-point list 0.</summary>
    NavList1,
    /// <summary>Highlight the Alliance units.</summary>
    HighlightAlliance,
    /// <summary>Highlight the Empire units.</summary>
    HighlightEmpire,
    /// <summary>The Space key.</summary>
    Space,
    /// <summary>Withdraw from the battle.</summary>
    Withdraw,
    /// <summary>Let the computer play, or take command again.</summary>
    ComputerControl,
    /// <summary>Abort button of the options page.</summary>
    Abort,
    /// <summary>Close on the game options page: resets the panel's page snapshot; no sim effect.</summary>
    CloseOptions,
}
