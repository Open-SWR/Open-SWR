namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rule 4's tuning and the attack board as aimatch and the tests read it (the attack itself: <see cref="AttackStep"/>,
/// the swarm:
/// <see cref="SwarmStep"/>), with the landing measurement records.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>A system lost to the enemy is a counter-attack target for this many days.</summary>
    public const int CounterDays = 60;

    /// <summary>Forwards to <see cref="AttackBoard.Staging"/>.</summary>
    public StarSystem? Staging => Board.Staging;

    /// <summary>Forwards to <see cref="AttackBoard.StagingSystems"/>.</summary>
    public IEnumerable<StarSystem> StagingSystems => Board.StagingSystems;

    /// <summary>The defence targets the troops cover at the last decision (for the aimatch measurement).</summary>
    public IEnumerable<StarSystem> DefendedSystems => Need.Defend.Keys;

    /// <summary>Forwards to <see cref="AttackBoard.Target"/>.</summary>
    public StarSystem? Target => Board.Target;

    /// <summary>Forwards to <see cref="AttackBoard.AttackTargets"/>.</summary>
    public IEnumerable<StarSystem> AttackTargets => Board.AttackTargets;

    /// <summary>
    /// One swarm group decision: its fleet's capital ships and troop room, when it lacked troops the split (a / b / c),
    /// and whether it holds the siege target.
    /// </summary>
    public sealed record SwarmTroopDecision(
        int Day, uint Fleet, uint Target, int Ships, int Room, int Need, char? Short, bool Siege);

    /// <summary>
    /// One own troop landing: troops landed against the target's need, and the outcome (null while open).
    /// </summary>
    public sealed class AssaultLanding(int day, uint target, int landed, int need)
    {
        /// <summary>The landing day.</summary>
        public int Day { get; } = day;

        /// <summary>The target system's ref.</summary>
        public uint Target { get; } = target;

        /// <summary>The troops landed.</summary>
        public int Landed { get; } = landed;

        /// <summary>The troops the target needed.</summary>
        public int Need { get; } = need;

        /// <summary>The assault won; null while it is open.</summary>
        public bool? Won { get; set; }
    }

    /// <summary>Forwards to <see cref="AttackBoard.AddGroup"/>.</summary>
    internal void AddGroup(StarSystem target, StarSystem? staging) => Board.AddGroup(target, staging);

    /// <summary>The attack groups (first = the oldest).</summary>
    internal IReadOnlyList<AttackGroup> Groups => Board.Groups;
}
