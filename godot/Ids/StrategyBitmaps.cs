/// <summary>
/// STRATEGY.DLL bitmap ids: the strategy screen, its object windows and the 470 x 331 panel windows.
/// Pairs by side: Alliance / Empire = the player's side unless a comment says otherwise. Button images: Up, Down,
/// Disabled.
/// </summary>
public static partial class StrategyBitmaps
{
    // Strategy screen.
    public const ushort FrameAlliance = 900;
    public const ushort FrameEmpire = 901;
    public const ushort Galaxy = 902;
    /// <summary>Galaxy background while a map display filter is on.</summary>
    public const ushort MapFilterBackground = 903;

    // Frame buttons.
    public const ushort SystemFinderAllianceDown = 10001;
    public const ushort SystemFinderAllianceUp = 10002;
    public const ushort FleetFinderAllianceDown = 10003;
    public const ushort FleetFinderAllianceUp = 10004;
    public const ushort PersonnelFinderAllianceDown = 10005;
    public const ushort PersonnelFinderAllianceUp = 10006;
    public const ushort TroopFinderAllianceDown = 10007;
    public const ushort TroopFinderAllianceUp = 10008;
    public const ushort OpenEncyclopediaAllianceDown = 10009;
    public const ushort OpenEncyclopediaAllianceUp = 10010;
    public const ushort GalacticInformationDisplayAllianceDown = 10011;
    public const ushort GalacticInformationDisplayAllianceUp = 10012;
    public const ushort GameControlsAllianceDown = 10013;
    public const ushort GameControlsAllianceUp = 10014;
    public const ushort SystemFinderEmpireDown = 10015;
    public const ushort SystemFinderEmpireUp = 10016;
    public const ushort FleetFinderEmpireDown = 10017;
    public const ushort FleetFinderEmpireUp = 10018;
    public const ushort PersonnelFinderEmpireDown = 10019;
    public const ushort PersonnelFinderEmpireUp = 10020;
    public const ushort TroopFinderEmpireDown = 10021;
    public const ushort TroopFinderEmpireUp = 10022;
    public const ushort OpenEncyclopediaEmpireDown = 10023;
    public const ushort OpenEncyclopediaEmpireUp = 10024;
    public const ushort GalacticInformationDisplayEmpireDown = 10025;
    public const ushort GalacticInformationDisplayEmpireUp = 10026;
    public const ushort GameControlsEmpireDown = 10027;
    public const ushort GameControlsEmpireUp = 10028;

    // Message-category buttons of the frame (Lit = a new message, Dark = none).
    public const ushort SupportMessagesEmpireDark = 10030;
    public const ushort FleetMessagesEmpireDark = 10031;
    public const ushort MissionMessagesEmpireDark = 10032;
    public const ushort ResourceMessagesEmpireDark = 10033;
    public const ushort ManufacturingMessagesEmpireDark = 10034;
    public const ushort DefenseMessagesEmpireDark = 10035;
    public const ushort ConflictMessagesEmpireDark = 10036;
    public const ushort AdviceMessagesEmpireDark = 10037;
    public const ushort ChatMessagesEmpireDark = 10038;
    public const ushort SupportMessagesEmpireLit = 10040;
    public const ushort FleetMessagesEmpireLit = 10041;
    public const ushort MissionMessagesEmpireLit = 10042;
    public const ushort ResourceMessagesEmpireLit = 10043;
    public const ushort ManufacturingMessagesEmpireLit = 10044;
    public const ushort DefenseMessagesEmpireLit = 10045;
    public const ushort ConflictMessagesEmpireLit = 10046;
    public const ushort AdviceMessagesEmpireLit = 10047;
    public const ushort ChatMessagesEmpireLit = 10048;
    public const ushort SupportMessagesAllianceDark = 10050;
    public const ushort FleetMessagesAllianceDark = 10051;
    public const ushort MissionMessagesAllianceDark = 10052;
    public const ushort ResourceMessagesAllianceDark = 10053;
    public const ushort ManufacturingMessagesAllianceDark = 10054;
    public const ushort DefenseMessagesAllianceDark = 10055;
    public const ushort ConflictMessagesAllianceDark = 10056;
    public const ushort AdviceMessagesAllianceDark = 10057;
    public const ushort ChatMessagesAllianceDark = 10058;
    public const ushort SupportMessagesAllianceLit = 10060;
    public const ushort FleetMessagesAllianceLit = 10061;
    public const ushort MissionMessagesAllianceLit = 10062;
    public const ushort ResourceMessagesAllianceLit = 10063;
    public const ushort ManufacturingMessagesAllianceLit = 10064;
    public const ushort DefenseMessagesAllianceLit = 10065;
    public const ushort ConflictMessagesAllianceLit = 10066;
    public const ushort AdviceMessagesAllianceLit = 10067;
    public const ushort ChatMessagesAllianceLit = 10068;

    // Shared 2-px window frame and window title buttons (14 x 14).
    public const ushort WindowFrameTopRight = 10100;
    public const ushort WindowFrameTopLeft = 10101;
    public const ushort WindowFrameBottomRight = 10102;
    public const ushort WindowFrameBottomLeft = 10103;
    public const ushort WindowFrameRight = 10104;
    public const ushort WindowFrameTop = 10105;
    public const ushort WindowFrameBottom = 10106;
    public const ushort WindowFrameLeft = 10107;
    public const ushort WindowCloseUp = 10108;
    public const ushort WindowCloseDown = 10109;
    public const ushort GoToSectorDown = 10208;
    public const ushort GoToSectorUp = 10209;
    /// <summary>Sector window: move the window to the other sector-window slot.</summary>
    public const ushort SwapSectorSlotUp = 10210;
    public const ushort SwapSectorSlotDown = 10211;
    public const ushort MinimiseUp = 10253;
    public const ushort MinimiseDown = 10254;

    // Map display filters: picker row icons, legend button.
    /// <summary>
    /// Several icons serve more than one row (e.g. Fleets is also Idle Fleets); the name is one of its rows.
    /// </summary>
    public const ushort LoyaltyFilterAlliance = 10110;
    public const ushort FleetsFilterAlliance = 10111;
    public const ushort PersonnelFilterAlliance = 10112;
    public const ushort ResourcesFilterAlliance = 10113;
    public const ushort ManufacturingFilterAlliance = 10114;
    public const ushort DefenseFilterAlliance = 10115;
    /// <summary>Submenu arrow of the group rows, normal and highlighted.</summary>
    public const ushort SubmenuArrowAlliance = 10117;
    public const ushort SubmenuArrowHighlightedAlliance = 10118;
    public const ushort LoyaltyFilterEmpire = 10119;
    public const ushort FleetsFilterEmpire = 10120;
    /// <summary>Also the Idle Personnel row.</summary>
    public const ushort PersonnelFilterEmpire = 10121;
    public const ushort ResourcesFilterEmpire = 10122;
    public const ushort ManufacturingFilterEmpire = 10123;
    /// <summary>Also the Planetary Shield Generators row.</summary>
    public const ushort DefenseFilterEmpire = 10124;
    public const ushort FighterSquadronsFilterEmpire = 10126;
    /// <summary>Also the Active Personnel row.</summary>
    public const ushort TroopersFilterEmpire = 10127;
    public const ushort SubmenuArrowEmpire = 10128;
    public const ushort SubmenuArrowHighlightedEmpire = 10129;
    /// <summary>Shipyards and Idle Shipyards.</summary>
    public const ushort ShipyardsFilter = 10131;
    public const ushort TrainingFacilitiesFilter = 10132;
    public const ushort ConstructionYardsFilter = 10133;
    public const ushort AvailableEnergyFilter = 10134;
    public const ushort AvailableRawMaterialFilter = 10135;
    public const ushort MinesFilter = 10136;
    public const ushort RefineriesFilter = 10137;
    public const ushort IdlePersonnelFilterAlliance = 10138;
    /// <summary>Also the Active Personnel row.</summary>
    public const ushort TroopersFilterAlliance = 10140;
    public const ushort FighterSquadronsFilterAlliance = 10141;
    public const ushort DeathStarShieldsFilter = 10142;
    public const ushort ShieldGeneratorsFilterAlliance = 10143;
    /// <summary>White dot of an unexplored or destroyed system while a filter is on.</summary>
    public const ushort HiddenSystemDot = 10158;
    public const ushort LegendButton = 10168;
    public const ushort UprisingsFilterAlliance = 11608;
    public const ushort UprisingsFilterEmpire = 11609;
    public const ushort DefenseBatteriesFilter = 11610;
    public const ushort FleetsEnrouteFilterAlliance = 11613;
    public const ushort FleetsEnrouteFilterEmpire = 11614;

    // Sector window.
    public const ushort HeadquartersOverlay = 904;
    public const ushort UprisingOverlayAlliance = 905;
    public const ushort UprisingOverlayEmpire = 906;
    /// <summary>System pictures of an unmodded install: p 1-23 = base + p, p 24-26 = high base + p.</summary>
    public const ushort PlainSystemPictureBase = 10211;
    public const ushort PlainSystemPictureHighBase = 10213;
    public const ushort DestroyedSystem = 10240;
    /// <summary>
    /// Sector-window icons by colour side, per mode facilities / planet units / fleets / missions: normal = base + 2 *
    /// mode index, selected = normal + 1. The first of each side is the base. Also the window-slot icons of the system
    /// windows.
    /// </summary>
    public const ushort FacilitiesIconAlliance = 10771;
    public const ushort PlanetUnitsIconAlliance = 10773;
    public const ushort FleetsIconAlliance = 10775;
    public const ushort MissionsIconAlliance = 10777;
    public const ushort FacilitiesIconEmpire = 10779;
    public const ushort FacilitiesIconNeutral = 10787;
    /// <summary>System picture of the 25th Anniversary install: base + p (p 1-200).</summary>
    public const ushort SystemPictureBase = 14000;

    // System windows: owner skins (by the system's view owner).
    public const ushort TitleStripAlliance = 10200;
    public const ushort TitleStripEmpireFocused = 10201;
    public const ushort TitleStripAllianceFocused = 10299;
    public const ushort TitleStripEmpire = 10302;
    public const ushort TitleStripNeutralFocused = 10303;
    public const ushort TitleStripNeutral = 10304;

    // System manufacturing window.
    /// <summary>Empty deposit cell of the Mines tab.</summary>
    public const ushort EmptyDeposit = 9005;
    /// <summary>Selected facility cell frame, by owner.</summary>
    public const ushort FacilitySelectedAlliance = 10262;
    public const ushort FacilitySelectedEmpire = 10263;
    public const ushort FacilitySelectedNeutral = 10264;
    /// <summary>Manager row header bar by owner: selected; + 1 not selected.</summary>
    public const ushort ManagerHeaderAlliance = 10291;
    public const ushort ManagerHeaderEmpire = 10293;
    public const ushort ManagerHeaderNeutral = 10295;
    public const ushort ManufacturingWindowBackground = 10297;
    /// <summary>Left strip of the Manufacturing tab: facility pictures and count boxes.</summary>
    public const ushort FacilityCountStrip = 10298;
    /// <summary>Manager row drag image for 1 selected row; + 1 for 2, + 2 for 3 or more.</summary>
    public const ushort ManagerDragAlliance = 10305;
    public const ushort ManagerDragEmpire = 10308;
    /// <summary>Manufacturing tab up image by owner; down = up - 1.</summary>
    public const ushort ManufacturingTabAllianceUp = 10312;
    public const ushort ManufacturingTabEmpireUp = 10315;
    public const ushort ManufacturingTabNeutralUp = 10318;
    /// <summary>Facility tabs: Up = facilities there, None = no facilities.</summary>
    public const ushort MinesTabDown = 10320;
    public const ushort MinesTabUp = 10321;
    public const ushort MinesTabNone = 10322;
    public const ushort RefineriesTabDown = 10323;
    public const ushort RefineriesTabUp = 10324;
    public const ushort RefineriesTabNone = 10325;
    public const ushort ShipyardsTabDown = 10326;
    public const ushort ShipyardsTabUp = 10327;
    public const ushort ShipyardsTabNone = 10328;
    public const ushort TrainingFacilitiesTabDown = 10329;
    public const ushort TrainingFacilitiesTabUp = 10330;
    public const ushort TrainingFacilitiesTabNone = 10331;
    public const ushort ConstructionYardsTabDown = 10332;
    public const ushort ConstructionYardsTabUp = 10333;
    public const ushort ConstructionYardsTabNone = 10334;

    // Fleet window.
    /// <summary>Selected fleet / ship row, by the fleet's owner.</summary>
    public const ushort FleetRowSelectedAlliance = 10401;
    /// <summary>Starfield panel over the right side while a fleet is selected, by panel side.</summary>
    public const ushort FleetPanelAlliance = 10407;
    /// <summary>Tabs Ships, Fighter Squadrons, Troops, Characters: base + tab; disabled up = up + 3.</summary>
    public const ushort FleetTabAllianceUpBase = 10409;
    public const ushort FleetTabAllianceDownBase = 10416;
    public const ushort ContentsSelectedAlliance = 10420;
    public const ushort FleetPictureAlliance = 10425;
    public const ushort FleetEnrouteOverlayAlliance = 10426;
    public const ushort FleetDamagedOverlayAlliance = 10427;
    public const ushort FleetRowSelectedEmpire = 10451;
    public const ushort FleetPanelEmpire = 10457;
    public const ushort FleetTabEmpireUpBase = 10459;
    public const ushort FleetTabEmpireDownBase = 10466;
    public const ushort ContentsSelectedEmpire = 10470;
    public const ushort FleetPictureEmpire = 10475;
    public const ushort FleetEnrouteOverlayEmpire = 10476;
    public const ushort FleetDamagedOverlayEmpire = 10477;
    public const ushort FleetWindowBackground = 10770;

    // System planet window.
    public const ushort BatteriesTabUp = 10550;
    public const ushort BatteriesTabDown = 10551;
    public const ushort BatteriesTabNone = 10552;
    public const ushort ShieldsTabUp = 10553;
    public const ushort ShieldsTabDown = 10554;
    public const ushort ShieldsTabNone = 10555;
    /// <summary>
    /// Neutral (grey) tab images; by skin owner: Alliance up = id - 6, none = id - 4, down = id - 5; Empire up = id -
    /// 3, none = id - 1, down = id - 2.
    /// </summary>
    public const ushort FighterSquadronsTabNeutral = 10562;
    public const ushort TrooperRegimentsTabNeutral = 10569;
    public const ushort PersonnelTabNeutral = 10576;
    public const ushort PlanetWindowBackground = 10577;
    /// <summary>Selected cell frame: owner Alliance (red); Empire (green) also for neutral.</summary>
    public const ushort PlanetCellSelectedAlliance = 10578;
    public const ushort PlanetCellSelectedEmpire = 10579;

    // System missions window.
    public const ushort MissionsWindowBackground = 11165;
    public const ushort AgentsTabUp = 11560;
    public const ushort AgentsTabDown = 11561;
    public const ushort DecoysTabUp = 11562;
    public const ushort DecoysTabDown = 11563;
}
