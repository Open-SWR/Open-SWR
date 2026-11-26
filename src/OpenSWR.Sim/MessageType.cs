namespace OpenSWR.Sim;

/// <summary>Message types (the message handler that builds a message).</summary>
public enum MessageType
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>The battle windows; not listed.</summary>
    Battle,
    /// <summary>An uprising starts or ends.</summary>
    Uprising,
    /// <summary>A system changes sides or declares neutrality.</summary>
    SystemJoins,
    /// <summary>A research line advanced.</summary>
    ResearchComplete,
    /// <summary>Capital ship repaired or squadron at full strength.</summary>
    Repaired,
    /// <summary>A blockade starts or ends.</summary>
    Blockade,
    /// <summary>Smuggling.</summary>
    Smuggling,
    /// <summary>A system is close to an uprising.</summary>
    NearUprising,
    /// <summary>A unit was scrapped for lack of maintenance.</summary>
    MaintenanceScrap,
    /// <summary>Ships, fleets or units arrived.</summary>
    Arrived,
    /// <summary>Units were deployed.</summary>
    Deployed,
    /// <summary>Bombardment or assault result.</summary>
    Strike,
    /// <summary>A facility was lost.</summary>
    FacilityLost,
    /// <summary>Losses while evacuating.</summary>
    EvacuationLosses,
    /// <summary>Personnel arrived.</summary>
    PersonnelArrived,
    /// <summary>Full-screen event: a planet destroyed.</summary>
    PlanetDestroyed,
    /// <summary>A mission report.</summary>
    MissionReport,
    /// <summary>Mission foiled, failed or aborted.</summary>
    MissionEnded,
    /// <summary>Informants report.</summary>
    Informants,
    /// <summary>A character was captured or escaped.</summary>
    CapturedOrEscaped,
    /// <summary>Character injured, healed or killed.</summary>
    InjuredOrHealed,
    /// <summary>Bounty hunters.</summary>
    BountyHunters,
    /// <summary>A Force user discovered.</summary>
    ForceDiscovered,
    /// <summary>A character grew in the Force.</summary>
    ForceGrowth,
    /// <summary>Coruscant was captured.</summary>
    CoruscantCaptured,
    /// <summary>A headquarters was destroyed.</summary>
    HeadquartersDestroyed,
    /// <summary>Natural disaster, new resources or resources depleted.</summary>
    ResourceEvent,
    /// <summary>A manager queue ran empty.</summary>
    QueueEmpty,
    /// <summary>Sabotage.</summary>
    Sabotage,
    /// <summary>The Death Star was sabotaged.</summary>
    DeathStarSabotaged,
    /// <summary>Force encounter, heritage, final battle.</summary>
    ForceEncounter,
    /// <summary>Luke on Dagobah.</summary>
    Dagobah,
    /// <summary>The Emperor arrives at Coruscant.</summary>
    EmperorArrives,
    /// <summary>A traitor.</summary>
    Traitor,
    /// <summary>The rescue at the Palace.</summary>
    PalaceRescue,
    /// <summary>Jabba holds prisoners.</summary>
    JabbaPrisoners,
    /// <summary>An advisor tip.</summary>
    Tip,
    /// <summary>An assassination.</summary>
    Assassination,
    /// <summary>Research of a line has nothing left to find.</summary>
    ResearchExhausted,
    /// <summary>Recruitment is done.</summary>
    RecruitmentDone,
}
