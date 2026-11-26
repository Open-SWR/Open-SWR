namespace OpenSWR.DrawDiff;

/// <summary>
/// One difference between the two logs, or a match: its class, the draws on each side and their counts.
/// </summary>
public sealed record Finding(string Class, string Group, Item? Original, Item? OpenSWR, int OriginalCount,
    int OpenSWRCount, string Detail);
