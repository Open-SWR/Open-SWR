namespace OpenSWR.Sim.Ai;

/// <summary>
/// What an agent can do: the missions it may join alone, the command roles of a minor character, the special-force
/// type.
/// </summary>
public sealed class AgentCapabilities
{
    /// <summary>Can join a diplomacy mission alone.</summary>
    public bool Diplomacy { get; set; }
    /// <summary>Can join a rescue mission alone.</summary>
    public bool Rescue { get; set; }
    /// <summary>Can join a sabotage mission alone.</summary>
    public bool Sabotage { get; set; }
    /// <summary>Can join an espionage mission alone.</summary>
    public bool Espionage { get; set; }
    /// <summary>Can join an abduction mission alone.</summary>
    public bool Abduction { get; set; }
    /// <summary>Can join a subdue-uprising mission alone.</summary>
    public bool Subdue { get; set; }
    /// <summary>Can join an assassination mission alone.</summary>
    public bool Assassination { get; set; }
    /// <summary>Can join a Death Star sabotage mission alone.</summary>
    public bool DeathStarSabotage { get; set; }
    /// <summary>Can join an incite-uprising mission alone.</summary>
    public bool Incite { get; set; }
    /// <summary>Can join a reconnaissance mission alone.</summary>
    public bool Recon { get; set; }
    /// <summary>Can join a recruitment mission alone.</summary>
    public bool Recruitment { get; set; }
    /// <summary>Can join a ship-design research mission.</summary>
    public bool ShipDesign { get; set; }
    /// <summary>Can join a troop-training research mission.</summary>
    public bool TroopTraining { get; set; }
    /// <summary>Can join a facility-design research mission.</summary>
    public bool FacilityDesign { get; set; }
    /// <summary>
    /// No writer: always clear; kept because the original counts it (an unfinished feature). Meaning in the original
    /// is unknown.
    /// </summary>
    public bool Unused { get; set; }
    /// <summary>SD CanBeAdmiral (minor characters).</summary>
    public bool Admiral { get; set; }
    /// <summary>SD CanBeCommander.</summary>
    public bool Commander { get; set; }
    /// <summary>SD CanBeGeneral.</summary>
    public bool General { get; set; }
    /// <summary>Special forces: the type 1 to 4 (types 5 to 8 count as 1 to 4); 0 for characters.</summary>
    public int SpecialForceKind { get; set; }
    /// <summary>Can lead a fleet as admiral, commander or general.</summary>
    public bool Commanding => Admiral || Commander || General;
}
