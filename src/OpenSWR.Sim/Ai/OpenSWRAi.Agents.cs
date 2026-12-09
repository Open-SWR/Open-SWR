using System.Runtime.CompilerServices;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Mission kinds and types, and covert agents: special-force capabilities from the masks, a broad pool of every
/// buildable type, the pivot to a vulnerable major character, retries only with decoys, ranking by chance then worth, a
/// mission budget, the agent by worth with special-force decoys for character agents. Views only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{

    /// <summary>
    /// The mission kinds a special force may serve in (espionage, reconnaissance and the covert kinds).
    /// </summary>
    static readonly MissionKind[] AgentKinds =
    [
        MissionKind.Espionage, MissionKind.Reconnaissance, MissionKind.InciteUprising, MissionKind.Rescue,
        MissionKind.Abduction, MissionKind.Assassination, MissionKind.Sabotage,
    ];

    /// <summary>
    /// Rule 1: the mission kinds whose playable type accepts the special-force type for the side (MissionMask within
    /// the mission's
    /// SpecialForceMask, the side's flag; as <see cref="MissionEligibility"/>). Never by name.
    /// </summary>
    internal static List<MissionKind> KindsFor(GameState game, Owner side, SpecialForceRecord specialForce) =>
        (side == Owner.Alliance ? specialForce.Alliance : specialForce.Empire) == 0
            || specialForce.MissionMask == 0
            ? []
            : [.. AgentKinds.Where(kind => TypeOf(game, kind) is { } missionType
                && missionType.AllowsSpecialForce(specialForce.MissionMask))];

    /// <summary>
    /// One buildable own special-force type: its record, the kinds it serves, its pool weight (espionage or
    /// reconnaissance 2, else 1).
    /// </summary>
    internal sealed record AgentType(SpecialForceRecord Record, List<MissionKind> Kinds)
    {
        /// <summary>The pool weight: 2 for a type that serves espionage or reconnaissance, else 1.</summary>
        public int Weight =>
            Kinds.Contains(MissionKind.Espionage) || Kinds.Contains(MissionKind.Reconnaissance) ? 2 : 1;

        /// <summary>The type serves espionage.</summary>
        public bool Espionage => Kinds.Contains(MissionKind.Espionage);
    }

    /// <summary>
    /// A running pivot (rule 3): kind, target, the target's system at the start, start day, team (with decoys), and the
    /// first object id given out after the start (missions with a lower id are older than the pivot; 0 in older saves:
    /// every mission counts).
    /// </summary>
    internal sealed record Pivot(MissionKind Kind, uint Target, uint System, int Start, int Team, uint FirstMission = 0);

    /// <summary>Pivot measurement (aimatch): started / ended with the reason.</summary>
    public sealed record PivotEvent(int Day, MissionKind Kind, uint Target, bool Started, string Reason);

    /// <summary>
    /// Retry measurement (aimatch): a covert mission at a target with an earlier foil, its decoys, and its outcome
    /// (null while running).
    /// </summary>
    public sealed class RetryRecord(int day, MissionKind kind, uint target, int decoys)
    {
        /// <summary>The day the mission was ordered.</summary>
        public int Day { get; } = day;

        /// <summary>The mission kind.</summary>
        public MissionKind Kind { get; } = kind;

        /// <summary>The target's ref.</summary>
        public uint Target { get; } = target;

        /// <summary>The decoys sent with the mission.</summary>
        public int Decoys { get; } = decoys;

        /// <summary>The mission succeeded.</summary>
        public bool Succeeded { get; set; }

        /// <summary>The outcome; null while the mission runs.</summary>
        public string? Outcome { get; set; }
    }

    /// <summary>A major character (the major character families).</summary>
    internal static bool Major(GameObject candidate) =>
        candidate is Character
        && Family.Of(candidate.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;

    /// <summary>The covert ranking's success band: 0 for at least 60 %, 1 for 40-60 %, 2 below.</summary>
    internal static int Band(double success) => success >= 0.6 ? 0 : success >= 0.4 ? 1 : 2;

    /// <summary>Covert ranking: by success band, then worth (then kind and target key).</summary>
    internal static List<Covert> Rank(IEnumerable<Covert> candidates) =>
        [.. candidates
            .OrderBy(x => Band(x.Success))
            .ThenByDescending(x => x.Worth)
            .ThenBy(x => x.Kind)
            .ThenBy(x => x.Target.Key)];

    /// <summary>The decoys wanted with a character-led team.</summary>
    public const int DecoysCharacter = 2;
    /// <summary>The decoys wanted with a character-led team against a major character.</summary>
    public const int DecoysMajor = 3;

    /// <summary>
    /// Rule 2's decoy target for a character-led team: <see cref="DecoysMajor"/> against a major character's abduction,
    /// rescue or assassination, else <see cref="DecoysCharacter"/>.
    /// </summary>
    internal static int CharacterTarget(MissionKind kind, GameObject target) =>
        Major(target) && kind is MissionKind.Rescue or MissionKind.Abduction or MissionKind.Assassination
            ? DecoysMajor
            : DecoysCharacter;

    /// <summary>The mission kind of a mission type.</summary>
    static MissionKind KindOf(uint missionType) => (MissionKind)Family.Of(missionType);

    /// <summary>The playable type of a mission kind.</summary>
    internal static MissionRecord? TypeOf(GameState game, MissionKind kind) =>
        PlayableTypes.GetValue(game.Definitions, ListPlayableTypes).GetValueOrDefault(kind);

    /// <summary>The playable mission types by kind, per definitions (they never change once loaded).</summary>
    static readonly ConditionalWeakTable<GameDefinitions, Dictionary<MissionKind, MissionRecord>> PlayableTypes = [];

    /// <summary>
    /// The listed mission type of each kind with the lowest ref; on equal refs the first in list order.
    /// </summary>
    static Dictionary<MissionKind, MissionRecord> ListPlayableTypes(GameDefinitions definitions)
    {
        var types = new Dictionary<MissionKind, MissionRecord>();
        foreach (MissionRecord record in definitions.Missions)
        {
            MissionKind kind = KindOf(record.Common.Ref);
            if (!record.Unlisted
                && (!types.TryGetValue(kind, out MissionRecord? lowest) || record.Common.Ref < lowest.Common.Ref))
            {
                types[kind] = record;
            }
        }

        return types;
    }

    /// <summary>
    /// The special-force types the reconnaissance mission accepts for the side: the eligibility list's mask and side
    /// check
    /// (MissionEligibility: MissionMask subset of the type's SpecialForceMask, the side's flag), i.e. what the mission
    /// window would offer.
    /// </summary>
    internal static HashSet<uint> ReconTypes(GameState game, Owner side)
    {
        if (TypeOf(game, MissionKind.Reconnaissance) is not { } recon)
        {
            return [];
        }

        return [.. game.Definitions.SpecialForces
            .Where(f => f.MissionMask != 0
                && recon.AllowsSpecialForce(f.MissionMask)
                && (side == Owner.Alliance ? f.Alliance : f.Empire) != 0)
            .Select(f => f.Common.Ref)];
    }
}
