using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Covert agents: special-force capabilities from the masks, a broad pool of every buildable type, the pivot to a
/// vulnerable major character, retries only with decoys, ranking by chance then worth, a mission budget, the agent by worth with
/// special-force decoys for character agents. Views only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The pool target and the cap, as shares of the maintenance capacity.</summary>
    public const double AgentPool = 0.03, AgentShare = 0.05;
    /// <summary>A pivot lasts at most this many days.</summary>
    public const int PivotDays = 60;
    /// <summary>Running sabotage / incite missions at most.</summary>
    public const int MaxSabotage = 2, MaxIncite = 1;

    /// <summary>The mission kinds a special force may serve in (espionage, reconnaissance and the covert kinds).</summary>
    static readonly MissionKind[] AgentKinds = [MissionKind.Espionage, MissionKind.Reconnaissance, MissionKind.InciteUprising, MissionKind.Rescue, MissionKind.Abduction, MissionKind.Assassination, MissionKind.Sabotage];

    /// <summary>
    /// Rule 1: the mission kinds whose playable type accepts the special-force type for the side (MissionMask within the mission's
    /// SpecialForceMask, the side's flag; as <see cref="MissionEligibility"/>). Never by name.
    /// </summary>
    internal static List<MissionKind> KindsFor(GameState game, Owner side, SpecialForceRecord f) =>
        (side == Owner.Alliance ? f.Alliance : f.Empire) == 0 || f.MissionMask == 0 ? []
        : [.. AgentKinds.Where(kind => TypeOf(game, kind) is { } m && m.AllowsSpecialForce(f.MissionMask))];

    /// <summary>One buildable own special-force type: its record, the kinds it serves, its pool weight (espionage or reconnaissance 2, else 1).</summary>
    internal sealed record AgentType(SpecialForceRecord Record, List<MissionKind> Kinds)
    {
        public int Weight => Kinds.Contains(MissionKind.Espionage) || Kinds.Contains(MissionKind.Reconnaissance) ? 2 : 1;
        public bool Espionage => Kinds.Contains(MissionKind.Espionage);
    }

    /// <summary>A running pivot (rule 3): kind, target, the target's system at the start, start day, team (with decoys).</summary>
    internal sealed record Pivot(MissionKind Kind, uint Target, uint System, int Start, int Team);

    /// <summary>Pivot measurement (aimatch): started / ended with the reason.</summary>
    public sealed record PivotEvent(int Day, MissionKind Kind, uint Target, bool Started, string Reason);

    /// <summary>Retry measurement (aimatch): a covert mission at a target with an earlier foil, its decoys, and its outcome (null while running).</summary>
    public sealed class RetryRecord(int day, MissionKind kind, uint target, int decoys)
    {
        public int Day { get; } = day;
        public MissionKind Kind { get; } = kind;
        public uint Target { get; } = target;
        public int Decoys { get; } = decoys;
        public bool Succeeded { get; set; }
        public string? Outcome { get; set; }
    }

    /// <summary>A major character (families 48 to 55).</summary>
    internal static bool Major(GameObject o) => o is Character && Family.Of(o.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;

    /// <summary>Rule 5's success band: 0 for at least 60 %, 1 for 40-60 %, 2 below.</summary>
    internal static int Band(double success) => success >= 0.6 ? 0 : success >= 0.4 ? 1 : 2;

    /// <summary>Rule 5: by success band, then worth (then kind and target key).</summary>
    internal static List<Covert> Rank(IEnumerable<Covert> candidates) =>
        [.. candidates.OrderBy(x => Band(x.Success)).ThenByDescending(x => x.Worth).ThenBy(x => x.Kind).ThenBy(x => x.Target.Key)];
}
