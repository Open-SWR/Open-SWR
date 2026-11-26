namespace OpenSWR.Sim;

/// <summary>
/// Nav marker style: hidden, by layer (light blue below, red on the plane, white above), first (yellow), other
/// (magenta).
/// </summary>
public enum TacticalNavStyle
{
    /// <summary>Not drawn.</summary>
    Hidden,
    /// <summary>Coloured by layer.</summary>
    Layer,
    /// <summary>The first nav point, yellow.</summary>
    First,
    /// <summary>The other nav points, magenta.</summary>
    Other
}
