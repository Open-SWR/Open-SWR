namespace OpenSWR.Sim.Ai;

/// <summary>The blockades' tuning (the blockades themselves: <see cref="BlockadeStep"/>).</summary>
public sealed partial class OpenSWRController
{
    /// <summary>A blockade is at most this many days from its base.</summary>
    public const int BlockadeTravelDays = 30;

    /// <summary>The fleets on a blockade now (aimatch and tests).</summary>
    public IReadOnlyCollection<uint> BlockadeFleetRefs => Blockades.FleetRefs;

    /// <summary>The days in which the blockades are wider and also aim at the enemy's yards.</summary>
    public const int EarlyBlockadeDays = 400, EarlyBlockadeShare = 2;

    /// <summary>Of the side's fleets at most one in this many is on a blockade.</summary>
    public const int BlockadeShareWide = 3;
}
