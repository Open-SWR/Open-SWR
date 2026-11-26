/// <summary>
/// TEXTSTRA.DLL message template ids (RCDATA with placeholder slots, <see cref="Assets.Message"/>) that only the UI
/// uses; the sim's are <see cref="OpenSWR.Sim.TextId"/>.
/// </summary>
public static class MessageTemplates
{
    // ---- Battle report window ----
    /// <summary>Message template id of the battle result title message.</summary>
    public const int BattleResultTitle = 28673;
    /// <summary>Message template id of the fleet victorious message.</summary>
    public const int FleetVictorious = 28674;
    /// <summary>Message template id of the fleet defeated message.</summary>
    public const int FleetDefeated = 28675;
    /// <summary>Message template id of the battle indecisive message.</summary>
    public const int BattleIndecisive = 28676;
    /// <summary>Message template id of the system defended message.</summary>
    public const int SystemDefended = 28677;
    /// <summary>Message template id of the system blockaded message.</summary>
    public const int SystemBlockaded = 28678;
    /// <summary>Message template id of the system cleared message.</summary>
    public const int SystemCleared = 28679;
    /// <summary>Same text as SystemBlockaded, used for the attacking side's result.</summary>
    public const int SystemBlockadedByAttack = 28680;
    /// <summary>Message template id of the attack failed message.</summary>
    public const int AttackFailed = 28681;
    /// <summary>Message template id of the neutral world victory message.</summary>
    public const int NeutralWorldVictory = 28682;
    /// <summary>Message template id of the fleet destroyed message.</summary>
    public const int FleetDestroyed = 28683;
    /// <summary>Message template id of the fleet withdrawn message.</summary>
    public const int FleetWithdrawn = 28684;
    /// <summary>Message template id of the fleet withdrawn to message.</summary>
    public const int FleetWithdrawnTo = 28685;
    /// <summary>Message template id of the no victor message.</summary>
    public const int NoVictor = 28686;
    /// <summary>Message template id of the all ships destroyed message.</summary>
    public const int AllShipsDestroyed = 28687;
    /// <summary>Message template id of the defeated fleet destroyed message.</summary>
    public const int DefeatedFleetDestroyed = 28688;
    /// <summary>Message template id of the defeated fleet withdrawn to message.</summary>
    public const int DefeatedFleetWithdrawnTo = 28689;
    /// <summary>Message template id of the victorious blockade message.</summary>
    public const int VictoriousBlockade = 28690;
    /// <summary>Footer above the go-to buttons: several buttons / one button.</summary>
    public const int GoToButtons = 28691;
    /// <summary>Message template id of the go to button message.</summary>
    public const int GoToButton = 28692;
    /// <summary>Message template id of the blockade maintained message.</summary>
    public const int BlockadeMaintained = 28693;
    /// <summary>Message template id of the blockade broken message.</summary>
    public const int BlockadeBroken = 28694;

    // ---- Battle start window ----
    /// <summary>Message template id of the battle start title message.</summary>
    public const int BattleStartTitle = 28704;
    /// <summary>Message template id of the fleet threatening message.</summary>
    public const int FleetThreatening = 28705;
    /// <summary>Message template id of the break blockade of message.</summary>
    public const int BreakBlockadeOf = 28706;
    /// <summary>Message template id of the fleet entered system message.</summary>
    public const int FleetEnteredSystem = 28707;
    /// <summary>Message template id of the break blockade at message.</summary>
    public const int BreakBlockadeAt = 28708;
    /// <summary>Message template id of the forces about to engage message.</summary>
    public const int ForcesAboutToEngage = 28709;

    // ---- Confirmations ----
    /// <summary>Message template id of the confirm scrap message.</summary>
    public const int ConfirmScrap = 28752;
    /// <summary>Message template id of the confirm retire message.</summary>
    public const int ConfirmRetire = 28753;
    /// <summary>Message template id of the confirm abort mission message.</summary>
    public const int ConfirmAbortMission = 28754;
    /// <summary>Message template id of the confirm stop construction message.</summary>
    public const int ConfirmStopConstruction = 28755;
    /// <summary>One line per target: line feed + name.</summary>
    public const int ConfirmTargetLine = 28756;
    /// <summary>One line per manager: line feed, queue count, product name.</summary>
    public const int ConfirmManagerLine = 28757;
    /// <summary>Message template id of the blockade move warning message.</summary>
    public const int BlockadeMoveWarning = 28758;
    /// <summary>Message template id of the transit days message.</summary>
    public const int TransitDays = 28759;
}
