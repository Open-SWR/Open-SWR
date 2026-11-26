namespace OpenSWR.Sim;

/// <summary>Build helper kinds (<see cref="Advisor.HelperKind"/>): none, then facilities, ships, troops.</summary>
public enum BuildHelperKind
{
    /// <summary>No helper.</summary>
    None,
    /// <summary>Facility build helper.</summary>
    Facilities,
    /// <summary>Ship build helper.</summary>
    Ships,
    /// <summary>Troop build helper.</summary>
    Troops
}
