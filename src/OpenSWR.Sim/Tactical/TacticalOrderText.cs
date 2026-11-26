namespace OpenSWR.Sim;

/// <summary>TEXTTACT string ids of the orders line (the names are the strings' text).</summary>
public static class TacticalOrderText
{
    /// <summary>String ids of the mission names on the orders line.</summary>
    public const int Escort = 56801, Withdraw = 56803, AttackCapitalShips = 56805, AttackDeathStar = 56806,
        LeftHook = 56807,
        RightHook = 56808, Hammer = 56809, Anvil = 56810, AttackFighters = 56811;
    /// <summary>String ids of the order states on the orders line.</summary>
    public const int Disabled = 56721, Navigating = 56718, Attacking = 56717, NoOrders = 56719,
        OrdersUnavailable = 56767;
}
