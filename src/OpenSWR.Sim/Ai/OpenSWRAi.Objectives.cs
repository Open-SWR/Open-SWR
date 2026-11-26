namespace OpenSWR.Sim.Ai;

/// <summary>
/// Objective play's tuning and the HQ lookup: the abductions of the enemy objective characters (Mon Mothma's for the
/// Empire, and
/// Vader's targets, in <see cref="MissionStep"/>) and the siege (in <see cref="SwarmStep"/>). No draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>A character location older than this many days counts as lost.</summary>
    public const int HuntAgeDays = 30;

    /// <summary>
    /// The Alliance HQ: the first object of families 32 and 33 by key (as Victory.Recompute; the real registry, its
    /// view is read through Knowledge).
    /// </summary>
    internal static GameObject? HqObject(GameState game) =>
        game.Created
            .Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
            .MinBy(o => o.Key);

    /// <summary>
    /// An objective abduction goes only at this estimated success or more (benchmark variants 0.25 and 0.4:
    /// <see cref="HuntGate"/>).
    /// </summary>
    public const double MinHuntSuccess = 0.25;

    /// <summary>The gate in use (default <see cref="MinHuntSuccess"/>). Not saved (a run setting).</summary>
    public double HuntGate { get => Settings.HuntGate; set => Settings.HuntGate = value; }

    /// <summary>
    /// Vader's abduction: the longest travel to the target's system (a target that sits still is still there when Vader
    /// arrives).
    /// </summary>
    public const int MaxVaderDays = 15;

    /// <summary>Vader's abduction: the least estimated success for an order.</summary>
    public const double MinVaderSuccess = 0.5;

    /// <summary>The days the HQ's last system stays the siege target after the HQ is gone.</summary>
    public const int HqRuinsDays = 90;
}
