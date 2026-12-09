namespace OpenSWR.Sim;

/// <summary>
/// The encounter code of each encounter phase (2, 3, 7, 9), saved as numbers: NoEncounter, Agents, Garrison,
/// AgentsThenGarrison or SystemOrFleet. Class init <see cref="Standard"/>, Adrift
/// <see cref="Adrift"/>.
/// </summary>
public readonly record struct EncounterCodes(int Phase2, int Phase3, int Phase7, int Phase9)
{
    /// <summary>Encounter code: no encounter.</summary>
    public const int NoEncounter = 0;
    /// <summary>Encounter code: agents (enemy fleets).</summary>
    public const int Agents = 1;
    /// <summary>Encounter code: garrison (enemy troops).</summary>
    public const int Garrison = 2;
    /// <summary>Encounter code: agents on the first resolver, garrison on the second.</summary>
    public const int AgentsThenGarrison = 3;
    /// <summary>Encounter code: the system-or-fleet branch.</summary>
    public const int SystemOrFleet = 4;

    /// <summary>No encounter in any phase.</summary>
    public static readonly EncounterCodes None = default;
    /// <summary>Class-init encounter codes of the standard missions.</summary>
    public static readonly EncounterCodes Standard = new(Garrison, Agents, Agents, SystemOrFleet);
    /// <summary>Class-init encounter codes of the missions of adrift characters.</summary>
    public static readonly EncounterCodes Adrift = new(AgentsThenGarrison, NoEncounter, Agents, SystemOrFleet);
}
