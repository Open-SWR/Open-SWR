namespace OpenSWR.Sim;

/// <summary>Mission CompletionStatus: nonzero ends the mission.</summary>
public enum MissionCompletion
{
    /// <summary>Not finished.</summary>
    None,
    /// <summary>Finished normally.</summary>
    Done,
    /// <summary>Ended by a mission order or the story. Meaning in the original is unknown.</summary>
    Aborted,
    /// <summary>Foiled or resigned before the target phase.</summary>
    FoiledEnRoute,
    /// <summary>Foiled or resigned at the target.</summary>
    Foiled,
    /// <summary>No team is left on the mission.</summary>
    NoTeam,
    /// <summary>The objective is gone, moved, or in the wrong state.</summary>
    ObjectiveInvalid,
    /// <summary>The target was destroyed.</summary>
    TargetDestroyed,
    /// <summary>The objective's owner is not allowed for this mission.</summary>
    ObjectiveOwnerRefused,
    /// <summary>The target system was bombarded.</summary>
    SystemBombarded,
    /// <summary>The target system was assaulted.</summary>
    SystemAssaulted,
    /// <summary>The Jedi teacher left the training.</summary>
    TeacherLeft,
    /// <summary>The system has no research facility.</summary>
    NoResearchFacility,
    /// <summary>The target is not populated.</summary>
    TargetNotPopulated,
    /// <summary>No research is left to do.</summary>
    ResearchExhausted,
    /// <summary>Diplomacy at full support.</summary>
    FullSupport,
    /// <summary>Recruitment is done.</summary>
    RecruitmentDone,
}
