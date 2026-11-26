/// <summary>
/// TEXTTACT.DLL string ids (<see cref="TacticalScreen.Text"/>): tactical HUD and panel tooltips and labels.
/// </summary>
public static class TacticalTexts
{
    // ---- HUD: task forces and fighter groups ----
    /// <summary>Task-force button digits "1".."8": base + slot.</summary>
    public const int TaskForceDigitBase = 44417;
    /// <summary>Tactical text string id of the task forces label.</summary>
    public const int TaskForcesLabel = 44433;
    /// <summary>Tactical text string id of the unassigned task force.</summary>
    public const int UnassignedTaskForce = 44434;
    /// <summary>Used task-force button tooltips: base + slot.</summary>
    public const int TaskForceBase = 44435;
    /// <summary>Tactical text string id of the fighter squadrons label.</summary>
    public const int FighterSquadronsLabel = 44443;
    /// <summary>Tactical text string id of the inactive fighter group.</summary>
    public const int InactiveFighterGroup = 44444;
    /// <summary>Fighter group tooltips: base + colour (red, blue, green, gold).</summary>
    public const int FighterGroupBase = 44445;

    // ---- HUD: Death Star, nav points, highlight, camera ----
    /// <summary>Tactical text string id of the target superlaser.</summary>
    public const int TargetSuperlaser = 44449;
    /// <summary>Nav-point set buttons: base + set.</summary>
    public const int NavPointSetBase = 44450;
    /// <summary>Tactical text string id of the highlight alliance.</summary>
    public const int HighlightAlliance = 44454;
    /// <summary>Tactical text string id of the dim alliance.</summary>
    public const int DimAlliance = 44455;
    /// <summary>Tactical text string id of the highlight empire.</summary>
    public const int HighlightEmpire = 44456;
    /// <summary>Tactical text string id of the dim empire.</summary>
    public const int DimEmpire = 44457;
    /// <summary>Tactical text string id of the game options.</summary>
    public const int GameOptions = 44458;
    /// <summary>Tactical text string id of the remember camera.</summary>
    public const int RememberCamera = 44459;
    /// <summary>Tactical text string id of the reset camera view.</summary>
    public const int ResetCameraView = 44461;
    /// <summary>Tactical text string id of the reset camera subject.</summary>
    public const int ResetCameraSubject = 44464;
    /// <summary>Tactical text string id of the tilt down.</summary>
    public const int TiltDown = 44465;
    /// <summary>Tactical text string id of the tilt up.</summary>
    public const int TiltUp = 44466;
    /// <summary>Tactical text string id of the rotate right.</summary>
    public const int RotateRight = 44467;
    /// <summary>Tactical text string id of the rotate left.</summary>
    public const int RotateLeft = 44468;
    /// <summary>Tactical text string id of the zoom out.</summary>
    public const int ZoomOut = 44469;
    /// <summary>Tactical text string id of the zoom in.</summary>
    public const int ZoomIn = 44470;
    /// <summary>Tactical text string id of the pause battle.</summary>
    public const int PauseBattle = 44471;
    /// <summary>Tactical text string id of the resume battle.</summary>
    public const int ResumeBattle = 44472;

    // ---- Right panel: ship and fighter pages ----
    /// <summary>
    /// Tooltip text id for the previous-ship button on a task force ship page. Meaning in the original is unknown.
    /// </summary>
    public const int PreviousShipInTaskForce = 56705;
    /// <summary>
    /// Tooltip text id for the next-ship button on a task force ship page. Meaning in the original is unknown.
    /// </summary>
    public const int NextShipInTaskForce = 56706;
    /// <summary>Tooltip text id for the previous-ship button. Meaning in the original is unknown.</summary>
    public const int PreviousShip = 56708;
    /// <summary>Tooltip text id for the next-ship button. Meaning in the original is unknown.</summary>
    public const int NextShip = 56709;
    /// <summary>Fighter group names: base + colour.</summary>
    public const int GroupNameBase = 56712;
    /// <summary>Tactical text string id of the missions.</summary>
    public const int Missions = 56716;
    /// <summary>Tactical text string id of the hull integrity.</summary>
    public const int HullIntegrity = 56730;
    /// <summary>Tactical text string id of the shield strength.</summary>
    public const int ShieldStrength = 56731;
    /// <summary>Followed by the slot number.</summary>
    public const int TaskForceNumber = 56732;
    /// <summary>Tactical text string id of the task force unassigned.</summary>
    public const int TaskForceUnassigned = 56735;
    /// <summary>Tactical text string id of the assign mission.</summary>
    public const int AssignMission = 56736;
    /// <summary>Tactical text string id of the cancel.</summary>
    public const int Cancel = 56737;

    // ---- Right panel: tactics, options, withdraw ----
    /// <summary>Tactical text string id of the assign maneuver.</summary>
    public const int AssignManeuver = 56761;
    /// <summary>Tactical text string id of the withdraw.</summary>
    public const int Withdraw = 56762;
    /// <summary>Tactical text string id of the immediate result.</summary>
    public const int ImmediateResult = 56763;
    /// <summary>Toggle tooltips name both states, the current one in capitals.</summary>
    public const int ObserveOrTakeCommand = 56764;
    /// <summary>Tactical text string id of the panel game options.</summary>
    public const int PanelGameOptions = 56765;
    /// <summary>Tactical text string id of the panel close.</summary>
    public const int PanelClose = 56766;
    /// <summary>Tactical text string id of the confirm withdraw.</summary>
    public const int ConfirmWithdraw = 56770;
    /// <summary>Tactical text string id of the withdraw question.</summary>
    public const int WithdrawQuestion = 56771;
    /// <summary>Tactical text string id of the withdraw confirmation.</summary>
    public const int WithdrawConfirmation = 56772;
    /// <summary>Fighter count labels: base + (type - 29); other types use GenericFighterCount.</summary>
    public const int FighterCountBase = 56773;
    /// <summary>Tactical text string id of the generic fighter count.</summary>
    public const int GenericFighterCount = 56777;
    /// <summary>Tactical text string id of the maneuvers and tactics.</summary>
    public const int ManeuversAndTactics = 56781;
    /// <summary>Tactical text string id of the stand off or surround.</summary>
    public const int StandOffOrSurround = 56782;
    /// <summary>Tactical text string id of the surround or stand off.</summary>
    public const int SurroundOrStandOff = 56783;
    /// <summary>Tactical text string id of the left hook.</summary>
    public const int LeftHook = 56784;
    /// <summary>Tactical text string id of the right hook.</summary>
    public const int RightHook = 56785;
    /// <summary>Tactical text string id of the hammer.</summary>
    public const int Hammer = 56786;
    /// <summary>Tactical text string id of the anvil.</summary>
    public const int Anvil = 56787;
    /// <summary>Tactical text string id of the stop.</summary>
    public const int Stop = 56788;
    /// <summary>
    /// System power tooltips: base + i (shields, weapons, tractor beam, engines, hyperspace engines).
    /// </summary>
    public const int SystemPowerBase = 56789;
    /// <summary>Tactical text string id of the tactics.</summary>
    public const int Tactics = 56794;
    /// <summary>Tactical text string id of the stand off.</summary>
    public const int StandOff = 56795;
    /// <summary>Tactical text string id of the surround.</summary>
    public const int Surround = 56796;
    /// <summary>Tactical text string id of the take command or observe.</summary>
    public const int TakeCommandOrObserve = 56813;

    // ---- View overlay ----
    /// <summary>Tactical text string id of the battle paused.</summary>
    public const int BattlePaused = 56816;
    /// <summary>Tactical text string id of the observing battle.</summary>
    public const int ObservingBattle = 56818;
}
