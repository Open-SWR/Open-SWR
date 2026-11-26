namespace OpenSWR.Sim;

/// <summary>
/// Box style of a unit: none, normal (model only), marked (green own / red enemy), primary (white), selected (yellow).
/// </summary>
public enum TacticalBox
{
    /// <summary>No box.</summary>
    Hidden,
    /// <summary>Model only.</summary>
    Normal,
    /// <summary>Green for own units, red for enemies.</summary>
    Marked,
    /// <summary>White box.</summary>
    Primary,
    /// <summary>Yellow box.</summary>
    Selected
}
