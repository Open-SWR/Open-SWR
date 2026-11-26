/// <summary>
/// TACTICAL.DLL bitmap ids (HUD frame, right panel) and the type-303 image and palette ids the 3-D scene uses as
/// textures. Pairs by side: Alliance / Empire = the local player's side. Button images: Up, Down (also the checked
/// image).
/// </summary>
public static class TacticalBitmaps
{
    // ---- Frame and HUD ----
    /// <summary>TACTICAL.DLL bitmap id of the frame.</summary>
    public const int Frame = 1000;
    /// <summary>TACTICAL.DLL bitmap id of the task forces label alliance.</summary>
    public const int TaskForcesLabelAlliance = 1001;
    /// <summary>TACTICAL.DLL bitmap id of the task forces label empire.</summary>
    public const int TaskForcesLabelEmpire = 1004;
    /// <summary>TACTICAL.DLL bitmap id of the task force up.</summary>
    public const int TaskForceUp = 1005;
    /// <summary>TACTICAL.DLL bitmap id of the task force down.</summary>
    public const int TaskForceDown = 1006;
    /// <summary>Task-force button of an empty slot, up and down.</summary>
    public const int TaskForceEmpty = 1007;
    /// <summary>TACTICAL.DLL bitmap id of the fighter squadrons label alliance.</summary>
    public const int FighterSquadronsLabelAlliance = 1008;
    /// <summary>TACTICAL.DLL bitmap id of the fighter squadrons label empire.</summary>
    public const int FighterSquadronsLabelEmpire = 1010;
    /// <summary>Fighter group buttons: base + colour (Red, Blue, Green, Gold).</summary>
    public const int FighterGroupUpBase = 1012;
    /// <summary>TACTICAL.DLL bitmap id of the fighter group down base.</summary>
    public const int FighterGroupDownBase = 1016;
    /// <summary>TACTICAL.DLL bitmap id of the fighter group disabled.</summary>
    public const int FighterGroupDisabled = 1020;
    /// <summary>TACTICAL.DLL bitmap id of the superlaser up.</summary>
    public const int SuperlaserUp = 1021;
    /// <summary>TACTICAL.DLL bitmap id of the superlaser down.</summary>
    public const int SuperlaserDown = 1022;
    /// <summary>TACTICAL.DLL bitmap id of the superlaser disabled.</summary>
    public const int SuperlaserDisabled = 1023;
    /// <summary>TACTICAL.DLL bitmap id of the death star panel.</summary>
    public const int DeathStarPanel = 1024;
    /// <summary>Nav point set buttons: base + set (0-3).</summary>
    public const int NavPointSetUpBase = 1026;
    /// <summary>TACTICAL.DLL bitmap id of the nav point set down base.</summary>
    public const int NavPointSetDownBase = 1030;
    /// <summary>TACTICAL.DLL bitmap id of the highlight alliance up.</summary>
    public const int HighlightAllianceUp = 1034;
    /// <summary>TACTICAL.DLL bitmap id of the highlight alliance down.</summary>
    public const int HighlightAllianceDown = 1035;
    /// <summary>TACTICAL.DLL bitmap id of the highlight empire up.</summary>
    public const int HighlightEmpireUp = 1036;
    /// <summary>TACTICAL.DLL bitmap id of the highlight empire down.</summary>
    public const int HighlightEmpireDown = 1037;
    /// <summary>TACTICAL.DLL bitmap id of the game options up.</summary>
    public const int GameOptionsUp = 1038;
    /// <summary>TACTICAL.DLL bitmap id of the game options down.</summary>
    public const int GameOptionsDown = 1039;
    /// <summary>TACTICAL.DLL bitmap id of the remember camera up.</summary>
    public const int RememberCameraUp = 1040;
    /// <summary>TACTICAL.DLL bitmap id of the remember camera down.</summary>
    public const int RememberCameraDown = 1041;
    /// <summary>TACTICAL.DLL bitmap id of the reset camera view up.</summary>
    public const int ResetCameraViewUp = 1042;
    /// <summary>TACTICAL.DLL bitmap id of the reset camera view down.</summary>
    public const int ResetCameraViewDown = 1043;
    /// <summary>TACTICAL.DLL bitmap id of the zoom in up.</summary>
    public const int ZoomInUp = 1044;
    /// <summary>TACTICAL.DLL bitmap id of the zoom in down.</summary>
    public const int ZoomInDown = 1045;
    /// <summary>TACTICAL.DLL bitmap id of the zoom out up.</summary>
    public const int ZoomOutUp = 1046;
    /// <summary>TACTICAL.DLL bitmap id of the zoom out down.</summary>
    public const int ZoomOutDown = 1047;
    /// <summary>TACTICAL.DLL bitmap id of the rotate left up.</summary>
    public const int RotateLeftUp = 1048;
    /// <summary>TACTICAL.DLL bitmap id of the rotate left down.</summary>
    public const int RotateLeftDown = 1049;
    /// <summary>TACTICAL.DLL bitmap id of the rotate right up.</summary>
    public const int RotateRightUp = 1050;
    /// <summary>TACTICAL.DLL bitmap id of the rotate right down.</summary>
    public const int RotateRightDown = 1051;
    /// <summary>TACTICAL.DLL bitmap id of the tilt up up.</summary>
    public const int TiltUpUp = 1052;
    /// <summary>TACTICAL.DLL bitmap id of the tilt up down.</summary>
    public const int TiltUpDown = 1053;
    /// <summary>TACTICAL.DLL bitmap id of the tilt down up.</summary>
    public const int TiltDownUp = 1055;
    /// <summary>TACTICAL.DLL bitmap id of the tilt down down.</summary>
    public const int TiltDownDown = 1056;
    /// <summary>TACTICAL.DLL bitmap id of the reset camera subject up.</summary>
    public const int ResetCameraSubjectUp = 1058;
    /// <summary>TACTICAL.DLL bitmap id of the reset camera subject down.</summary>
    public const int ResetCameraSubjectDown = 1059;
    /// <summary>TACTICAL.DLL bitmap id of the pause up.</summary>
    public const int PauseUp = 1060;
    /// <summary>TACTICAL.DLL bitmap id of the pause down.</summary>
    public const int PauseDown = 1061;

    // ---- Right panel buttons ----
    /// <summary>
    /// Right panel button, up frame; the name follows its tooltip (previous ship). Meaning in the original is unknown.
    /// </summary>
    public const int PreviousShipUp = 1101;
    /// <summary>
    /// Right panel button, down frame; the name follows its tooltip (previous ship). Meaning in the original is
    /// unknown.
    /// </summary>
    public const int PreviousShipDown = 1102;
    /// <summary>
    /// Right panel button, up frame; the name follows its tooltip (next ship). Meaning in the original is unknown.
    /// </summary>
    public const int NextShipUp = 1103;
    /// <summary>
    /// Right panel button, down frame; the name follows its tooltip (next ship). Meaning in the original is unknown.
    /// </summary>
    public const int NextShipDown = 1104;
    /// <summary>
    /// Right panel button, up frame; the name follows its tooltip (missions). Meaning in the original is unknown.
    /// </summary>
    public const int MissionsUp = 1105;
    /// <summary>
    /// Right panel button, down frame; the name follows its tooltip (missions). Meaning in the original is unknown.
    /// </summary>
    public const int MissionsDown = 1106;
    /// <summary>
    /// Right panel button, up frame; the name follows its tooltip (maneuvers and tactics). Meaning in the original is
    /// unknown.
    /// </summary>
    public const int ManeuversUp = 1107;
    /// <summary>
    /// Right panel button, down frame; the name follows its tooltip (maneuvers and tactics). Meaning in the original is
    /// unknown.
    /// </summary>
    public const int ManeuversDown = 1108;
    /// <summary>Assign Mission, Assign Maneuver / Tactics and Confirm Withdraw.</summary>
    public const int AssignUp = 1113;
    /// <summary>TACTICAL.DLL bitmap id of the assign down.</summary>
    public const int AssignDown = 1114;
    /// <summary>TACTICAL.DLL bitmap id of the cancel up.</summary>
    public const int CancelUp = 1115;
    /// <summary>TACTICAL.DLL bitmap id of the cancel down.</summary>
    public const int CancelDown = 1116;
    /// <summary>Tactic toggle: checked = Surround, unchecked = Stand Off.</summary>
    public const int TacticToggleUp = 1117;
    /// <summary>TACTICAL.DLL bitmap id of the tactic toggle down.</summary>
    public const int TacticToggleDown = 1118;
    /// <summary>TACTICAL.DLL bitmap id of the left hook up.</summary>
    public const int LeftHookUp = 1133;
    /// <summary>TACTICAL.DLL bitmap id of the left hook down.</summary>
    public const int LeftHookDown = 1134;
    /// <summary>TACTICAL.DLL bitmap id of the right hook up.</summary>
    public const int RightHookUp = 1135;
    /// <summary>TACTICAL.DLL bitmap id of the right hook down.</summary>
    public const int RightHookDown = 1136;
    /// <summary>TACTICAL.DLL bitmap id of the hammer up.</summary>
    public const int HammerUp = 1137;
    /// <summary>TACTICAL.DLL bitmap id of the hammer down.</summary>
    public const int HammerDown = 1138;
    /// <summary>TACTICAL.DLL bitmap id of the anvil up.</summary>
    public const int AnvilUp = 1139;
    /// <summary>TACTICAL.DLL bitmap id of the anvil down.</summary>
    public const int AnvilDown = 1140;
    /// <summary>TACTICAL.DLL bitmap id of the stop up.</summary>
    public const int StopUp = 1141;
    /// <summary>TACTICAL.DLL bitmap id of the stop down.</summary>
    public const int StopDown = 1142;
    /// <summary>TACTICAL.DLL bitmap id of the withdraw up.</summary>
    public const int WithdrawUp = 1149;
    /// <summary>TACTICAL.DLL bitmap id of the withdraw down.</summary>
    public const int WithdrawDown = 1150;
    /// <summary>TACTICAL.DLL bitmap id of the immediate result up.</summary>
    public const int ImmediateResultUp = 1151;
    /// <summary>TACTICAL.DLL bitmap id of the immediate result down.</summary>
    public const int ImmediateResultDown = 1152;
    /// <summary>TACTICAL.DLL bitmap id of the observe up.</summary>
    public const int ObserveUp = 1153;
    /// <summary>TACTICAL.DLL bitmap id of the observe down.</summary>
    public const int ObserveDown = 1154;
    /// <summary>Game Options button of the game options page (opens the options screen).</summary>
    public const int OptionsScreenUp = 1155;
    /// <summary>TACTICAL.DLL bitmap id of the options screen down.</summary>
    public const int OptionsScreenDown = 1156;
    /// <summary>TACTICAL.DLL bitmap id of the close up.</summary>
    public const int CloseUp = 1157;
    /// <summary>TACTICAL.DLL bitmap id of the close down.</summary>
    public const int CloseDown = 1158;
    /// <summary>TACTICAL.DLL bitmap id of the recover alliance up.</summary>
    public const int RecoverAllianceUp = 1170;
    /// <summary>TACTICAL.DLL bitmap id of the recover alliance down.</summary>
    public const int RecoverAllianceDown = 1171;
    /// <summary>TACTICAL.DLL bitmap id of the recover alliance disabled.</summary>
    public const int RecoverAllianceDisabled = 1172;
    /// <summary>TACTICAL.DLL bitmap id of the recover empire up.</summary>
    public const int RecoverEmpireUp = 1173;
    /// <summary>TACTICAL.DLL bitmap id of the recover empire down.</summary>
    public const int RecoverEmpireDown = 1174;
    /// <summary>TACTICAL.DLL bitmap id of the recover empire disabled.</summary>
    public const int RecoverEmpireDisabled = 1175;
    /// <summary>Attack Death Star radio, both sides.</summary>
    public const int AttackDeathStarUp = 1176;
    /// <summary>TACTICAL.DLL bitmap id of the attack death star down.</summary>
    public const int AttackDeathStarDown = 1177;
    /// <summary>TACTICAL.DLL bitmap id of the attack death star disabled.</summary>
    public const int AttackDeathStarDisabled = 1178;
    /// <summary>TACTICAL.DLL bitmap id of the attack capital ships alliance up.</summary>
    public const int AttackCapitalShipsAllianceUp = 1179;
    /// <summary>TACTICAL.DLL bitmap id of the attack capital ships alliance down.</summary>
    public const int AttackCapitalShipsAllianceDown = 1180;
    /// <summary>TACTICAL.DLL bitmap id of the attack capital ships empire up.</summary>
    public const int AttackCapitalShipsEmpireUp = 1182;
    /// <summary>TACTICAL.DLL bitmap id of the attack capital ships empire down.</summary>
    public const int AttackCapitalShipsEmpireDown = 1183;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters alliance up.</summary>
    public const int AttackFightersAllianceUp = 1191;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters alliance down.</summary>
    public const int AttackFightersAllianceDown = 1192;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters empire up.</summary>
    public const int AttackFightersEmpireUp = 1194;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters empire down.</summary>
    public const int AttackFightersEmpireDown = 1195;

    // ---- Right panel ship page: system icons, base + level (0-4) ----
    /// <summary>TACTICAL.DLL bitmap id of the shield recharge icon base.</summary>
    public const int ShieldRechargeIconBase = 1201;
    /// <summary>TACTICAL.DLL bitmap id of the weapon recharge icon base.</summary>
    public const int WeaponRechargeIconBase = 1206;
    /// <summary>TACTICAL.DLL bitmap id of the tractor beam icon base.</summary>
    public const int TractorBeamIconBase = 1211;
    /// <summary>TACTICAL.DLL bitmap id of the engine icon base.</summary>
    public const int EngineIconBase = 1216;
    /// <summary>TACTICAL.DLL bitmap id of the hyperdrive icon base.</summary>
    public const int HyperdriveIconBase = 1221;

    // ---- Right panel page backgrounds ----
    /// <summary>Ship and task-force ship pages.</summary>
    public const int ShipPage = 1302;
    /// <summary>TACTICAL.DLL bitmap id of the blank page alliance.</summary>
    public const int BlankPageAlliance = 1303;
    /// <summary>TACTICAL.DLL bitmap id of the blank page empire.</summary>
    public const int BlankPageEmpire = 1304;
    /// <summary>TACTICAL.DLL bitmap id of the game options page.</summary>
    public const int GameOptionsPage = 1306;
    /// <summary>TACTICAL.DLL bitmap id of the fighter group page.</summary>
    public const int FighterGroupPage = 1307;
    /// <summary>TACTICAL.DLL bitmap id of the missions page.</summary>
    public const int MissionsPage = 1308;
    /// <summary>TACTICAL.DLL bitmap id of the maneuvers page.</summary>
    public const int ManeuversPage = 1309;
    /// <summary>TACTICAL.DLL bitmap id of the withdraw page.</summary>
    public const int WithdrawPage = 1310;

    // ---- Right panel pictures ----
    /// <summary>Unit picture: base + type index.</summary>
    public const int UnitPictureBase = 2001;
    /// <summary>Maneuver diagram: base + (maneuver - 7): left hook, right hook, hammer, anvil, stop.</summary>
    public const int ManeuverDiagramBase = 2101;
    /// <summary>Mission diagrams (order of 2151-2157 Inferred).</summary>
    public const int AttackCapitalShipsDiagramAlliance = 2151;
    /// <summary>TACTICAL.DLL bitmap id of the recover diagram alliance.</summary>
    public const int RecoverDiagramAlliance = 2152;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters diagram alliance.</summary>
    public const int AttackFightersDiagramAlliance = 2153;
    /// <summary>TACTICAL.DLL bitmap id of the attack death star diagram.</summary>
    public const int AttackDeathStarDiagram = 2154;
    /// <summary>TACTICAL.DLL bitmap id of the attack capital ships diagram empire.</summary>
    public const int AttackCapitalShipsDiagramEmpire = 2155;
    /// <summary>TACTICAL.DLL bitmap id of the recover diagram empire.</summary>
    public const int RecoverDiagramEmpire = 2156;
    /// <summary>TACTICAL.DLL bitmap id of the attack fighters diagram empire.</summary>
    public const int AttackFightersDiagramEmpire = 2157;
    /// <summary>TACTICAL.DLL bitmap id of the no mission diagram.</summary>
    public const int NoMissionDiagram = 2158;

    // ---- Scene effect images (type 303): first frame of each sequence ----
    /// <summary>TACTICAL.DLL bitmap id of the spark effect.</summary>
    public const int SparkEffect = 3060;
    /// <summary>TACTICAL.DLL bitmap id of the hull explosion effect.</summary>
    public const int HullExplosionEffect = 3120;
    /// <summary>TACTICAL.DLL bitmap id of the ion spark effect.</summary>
    public const int IonSparkEffect = 3180;
    /// <summary>TACTICAL.DLL bitmap id of the ion overflow effect.</summary>
    public const int IonOverflowEffect = 3240;
    /// <summary>TACTICAL.DLL bitmap id of the torpedo hit effect.</summary>
    public const int TorpedoHitEffect = 3300;
    /// <summary>TACTICAL.DLL bitmap id of the death effect.</summary>
    public const int DeathEffect = 3360;
    /// <summary>Loops of 8 frames.</summary>
    public const int GravityWellLoop = 3520;
    /// <summary>TACTICAL.DLL bitmap id of the tractor loop.</summary>
    public const int TractorLoop = 3620;

    // ---- Fighter images (type 303): blocks by fighter class, chosen by the local player's side ----
    /// <summary>TACTICAL.DLL bitmap id of the x wing alliance view.</summary>
    public const int XWingAllianceView = 4000;
    /// <summary>TACTICAL.DLL bitmap id of the y wing alliance view.</summary>
    public const int YWingAllianceView = 4000;
    /// <summary>TACTICAL.DLL bitmap id of the x wing empire view.</summary>
    public const int XWingEmpireView = 4004;
    /// <summary>TACTICAL.DLL bitmap id of the y wing empire view.</summary>
    public const int YWingEmpireView = 4014;
    /// <summary>TACTICAL.DLL bitmap id of the a wing alliance view.</summary>
    public const int AWingAllianceView = 4020;
    /// <summary>TACTICAL.DLL bitmap id of the a wing empire view.</summary>
    public const int AWingEmpireView = 4024;
    /// <summary>TACTICAL.DLL bitmap id of the b wing alliance view.</summary>
    public const int BWingAllianceView = 4030;
    /// <summary>TACTICAL.DLL bitmap id of the b wing empire view.</summary>
    public const int BWingEmpireView = 4034;
    /// <summary>TACTICAL.DLL bitmap id of the empire fighter empire view.</summary>
    public const int EmpireFighterEmpireView = 4100;
    /// <summary>TACTICAL.DLL bitmap id of the empire fighter alliance view.</summary>
    public const int EmpireFighterAllianceView = 4104;
    /// <summary>TACTICAL.DLL bitmap id of the empire interceptor empire view.</summary>
    public const int EmpireInterceptorEmpireView = 4110;
    /// <summary>TACTICAL.DLL bitmap id of the empire interceptor alliance view.</summary>
    public const int EmpireInterceptorAllianceView = 4114;
    /// <summary>TACTICAL.DLL bitmap id of the empire bomber empire view.</summary>
    public const int EmpireBomberEmpireView = 4120;
    /// <summary>TACTICAL.DLL bitmap id of the empire bomber alliance view.</summary>
    public const int EmpireBomberAllianceView = 4124;
    /// <summary>TACTICAL.DLL bitmap id of the empire defender empire view.</summary>
    public const int EmpireDefenderEmpireView = 4130;
    /// <summary>TACTICAL.DLL bitmap id of the empire defender alliance view.</summary>
    public const int EmpireDefenderAllianceView = 4134;

    // ---- Scene background images (type 303) ----
    /// <summary>TACTICAL.DLL bitmap id of the death star image.</summary>
    public const int DeathStarImage = 5010;
    /// <summary>TACTICAL.DLL bitmap id of the death star unfinished image.</summary>
    public const int DeathStarUnfinishedImage = 5020;
    /// <summary>TACTICAL.DLL bitmap id of the starfield image.</summary>
    public const int StarfieldImage = 5030;

    // ---- Planets and palettes (type 303) ----
    /// <summary>Install without the 14000 range: planet image base + picture number (1-26).</summary>
    public const int PlainPlanetImageBase = 5500;
    /// <summary>Install without the 15000 range: planet palette base + picture number (1-26).</summary>
    public const int PlainPlanetPaletteBase = 5530;
    /// <summary>Install without the 15000 range: scene palette, byte-equal to <see cref="ScenePalette"/>.</summary>
    public const int PlainScenePalette = 5557;
    /// <summary>Planet image base + picture number (1-200).</summary>
    public const int PlanetImageBase = 14000;
    /// <summary>Planet palette base + picture number (1-200).</summary>
    public const int PlanetPaletteBase = 15000;
    /// <summary>Scene palette of every effect, fighter and background image.</summary>
    public const int ScenePalette = 15001;
}
