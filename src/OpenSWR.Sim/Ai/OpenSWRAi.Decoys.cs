namespace OpenSWR.Sim.Ai;

/// <summary>
/// Assumed detectors on enemy-held systems, special-force decoys for character-led missions and, from
/// the idle pool, for special-force espionage; pivot reservations. Views and definition data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The fewest known detectors at an enemy-held system before assumed ones stand in, and the decoys wanted with a
    /// character-led team (against a major character: <see cref="DecoysMajor"/>).
    /// </summary>
    public const int AssumedDetectors = 1, DecoysCharacter = 2, DecoysMajor = 3;
    /// <summary>
    /// Special-force espionage takes a decoy only while the idle special forces exceed this share of the pool.
    /// </summary>
    public const double IdleReserve = 0.25;

    /// <summary>
    /// Rule 2's decoy target for a character-led team: <see cref="DecoysMajor"/> against a major character's abduction,
    /// rescue or assassination, else <see cref="DecoysCharacter"/>.
    /// </summary>
    internal static int CharacterTarget(MissionKind kind, GameObject target) =>
        Major(target) && kind is MissionKind.Rescue or MissionKind.Abduction or MissionKind.Assassination
            ? DecoysMajor
            : DecoysCharacter;
}
