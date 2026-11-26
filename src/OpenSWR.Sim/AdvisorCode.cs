namespace OpenSWR.Sim;

/// <summary>Advisor event codes: what a message or event tells the advisor.</summary>
public enum AdvisorCode
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>Enemy uprising begins, own uprising ends, or a system joins.</summary>
    GoodNews,
    /// <summary>Bad news: an uprising starts at an own system, or the enemy gains one.</summary>
    BadNews,
    /// <summary>Units deployed, or a facility lost because it could not deploy.</summary>
    Deployed,
    /// <summary>Research of a line or level finished.</summary>
    ResearchComplete,
    /// <summary>Fleet or capital ships arrived.</summary>
    ShipsArrived,
    /// <summary>Units (troops, characters, special forces) arrived.</summary>
    UnitsArrived,
    /// <summary>A damaged ship was repaired.</summary>
    ShipRepaired,
    /// <summary>A fighter squadron is back to full strength.</summary>
    SquadronFull,
    /// <summary>Maintenance exceeds capacity and units are at risk of scrapping.</summary>
    MaintenanceShortfall,
    /// <summary>Our fleet starts a blockade.</summary>
    BlockadeStarted,
    /// <summary>Our system is under blockade.</summary>
    SystemBlockaded,
    /// <summary>Units lost to a blockade.</summary>
    BlockadeLosses,
    /// <summary>The Alliance headquarters was destroyed.</summary>
    AllianceHeadquartersDestroyed,
    /// <summary>Default code of report-style messages.</summary>
    Report,
    /// <summary>Message about a character that has no voice of its own.</summary>
    MinorCharacterMessage,
    /// <summary>Message about Luke.</summary>
    LukeMessage,
    /// <summary>Message about Mothma.</summary>
    MothmaMessage,
    /// <summary>Message about Leia.</summary>
    LeiaMessage,
    /// <summary>Message about Han.</summary>
    HanMessage,
    /// <summary>Message about Palpatine.</summary>
    PalpatineMessage,
    /// <summary>Message about Vader.</summary>
    VaderMessage,
    /// <summary>Disaster, new resources, resources depleted, informants.</summary>
    ResourceEvent,
    /// <summary>Luke was captured.</summary>
    LukeCaptured,
    /// <summary>Mothma was captured.</summary>
    MothmaCaptured,
    /// <summary>Leia was captured.</summary>
    LeiaCaptured,
    /// <summary>Han was captured.</summary>
    HanCaptured,
    /// <summary>Palpatine was captured.</summary>
    PalpatineCaptured,
    /// <summary>Vader was captured.</summary>
    VaderCaptured,
    /// <summary>A minor character escaped from captivity.</summary>
    CharacterEscaped,
    /// <summary>Luke escaped from captivity.</summary>
    LukeEscaped,
    /// <summary>Mothma escaped from captivity.</summary>
    MothmaEscaped,
    /// <summary>Palpatine escaped from captivity.</summary>
    PalpatineEscaped,
    /// <summary>Vader escaped from captivity.</summary>
    VaderEscaped,
    /// <summary>Message sent to or received from the other side.</summary>
    SideMessage,
    /// <summary>Advisor tip message.</summary>
    Tip,
    /// <summary>Random tip code. No setter in this build. Meaning in the original is unknown.</summary>
    RandomTip,
    /// <summary>Unused tip code. No setter in this build. Meaning in the original is unknown.</summary>
    UnusedTip,
    /// <summary>Bounty hunters found Han.</summary>
    BountyHuntersFoundHan,
    /// <summary>Report of a bombardment.</summary>
    Bombardment,
    /// <summary>Report of an assault.</summary>
    Assault,
}
