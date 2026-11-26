namespace OpenSWR.Sim.Ai;

/// <summary>
/// The swarm's tuning and its no-launch measurement record (the swarm itself: <see cref="SwarmStep"/>).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The first day the merge acts before the late game.</summary>
    public const int EarlyMergeDay = 250;

    /// <summary>
    /// Days a fleet idles before it forms a group, the troops a group loads at least, the troops a taken system keeps,
    /// and the days enemy fleet strengths are remembered.
    /// </summary>
    public const int IdleDays = 10, SwarmTroops = 4, SwarmGarrison = 2, SwarmMemoryDays = 60;

    /// <summary>One decision's first reason a group or an idle fleet launched no assault (measurement).</summary>
    public sealed record NoLaunch(int Day, bool Group, string Reason);

    /// <summary>The most groups sharing one target.</summary>
    public const int MaxShareGroups = 2;

    /// <summary>The sweep: the most enemy systems left and the most groups on one of them.</summary>
    public const int SweepSystems = 6, SweepGroups = 3;

    /// <summary>The most enemy systems the view shows for the troop-room rules to act.</summary>
    public const int LastReloadSystems = 2;
}
