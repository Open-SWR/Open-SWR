namespace OpenSWR.Sim;

/// <summary>
/// Knowledge update modes: what a system knowledge update refreshes for a side. The values are the INFORMTB table
/// values (install ids). Names say what each mode refreshes; their meaning in the original is unknown.
/// </summary>
public enum KnowledgeMode
{
    /// <summary>Owner, Populated, Explored and the support.</summary>
    Support = 1,
    /// <summary>Owner, Populated and Explored only.</summary>
    Base = 2,
    /// <summary>The base part, troops and the defences.</summary>
    Ground = 3,
    /// <summary>The base part, the managers and the production facilities.</summary>
    Production = 4,
    /// <summary>The base part, the fleets and their contents.</summary>
    Fleets = 5,
    /// <summary>Support, uprising, the commanders, the fleets and their contents.</summary>
    Commanders = 6,
    /// <summary>The fleets, their contents and their ships' contents.</summary>
    FleetsInDepth = 7,
    /// <summary>A full refresh of the system with its facilities, troops, managers and fleets.</summary>
    Military = 8,
    /// <summary>The base part and the characters.</summary>
    Characters = 9,
    /// <summary>A full refresh of the system and everything in it.</summary>
    Everything = 10,
    /// <summary>A full refresh of the system with its units, characters and managers.</summary>
    Units = 11,
    /// <summary>The base part and the facilities.</summary>
    Facilities = 12,
}
