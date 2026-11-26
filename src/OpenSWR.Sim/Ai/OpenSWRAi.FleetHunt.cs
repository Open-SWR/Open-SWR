namespace OpenSWR.Sim.Ai;

/// <summary>The fleet hunt's tuning (the hunt itself: <see cref="HuntStep"/>).</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// A strike is this many times the known strength of the enemy fleets and fighters in the target system.
    /// </summary>
    public const double HuntFactor = 1.5;
    /// <summary>
    /// The enemy fleet was seen within this many days; the strike is at most this many days away; of the side's fleets
    /// at most one in this many is on a strike.
    /// </summary>
    public const int HuntSeenDays = 60, HuntTravelDays = 30, HuntShare = 3;
    /// <summary>
    /// A strike stays this many days in the target's orbit (the battle is fought after the arrival, not on it) before
    /// it goes home.
    /// </summary>
    public const int HuntStayDays = 3;

    /// <summary>
    /// A fleet called to a rally base waits there this many days after its arrival for a strike before it swarms again.
    /// </summary>
    public const int HuntRallyDays = 15;
    /// <summary>Enemy systems not seen for this many days get a scout; scouts running at once at most.</summary>
    public const int HuntScoutDays = 30, HuntScoutsMax = 6;
}
