/// <summary>UI-only control, tab and page ids of the front end, the strategy frame and the object windows.</summary>
public static class ControlIds
{
    // ---- Main menu ----
    /// <summary>Control id of the main menu start alliance.</summary>
    public const int MainMenuStartAlliance = 101;
    /// <summary>Control id of the main menu start empire.</summary>
    public const int MainMenuStartEmpire = 102;
    /// <summary>Control id of the main menu head to head.</summary>
    public const int MainMenuHeadToHead = 103;
    /// <summary>Control id of the main menu load game.</summary>
    public const int MainMenuLoadGame = 104;
    /// <summary>Control id of the main menu exit.</summary>
    public const int MainMenuExit = 105;
    /// <summary>Control id of the main menu galaxy size lever.</summary>
    public const int MainMenuGalaxySizeLever = 106;
    /// <summary>Control id of the main menu standard galaxy.</summary>
    public const int MainMenuStandardGalaxy = 107;
    /// <summary>Control id of the main menu large galaxy.</summary>
    public const int MainMenuLargeGalaxy = 108;
    /// <summary>Control id of the main menu huge galaxy.</summary>
    public const int MainMenuHugeGalaxy = 109;
    /// <summary>Control id of the main menu novice.</summary>
    public const int MainMenuNovice = 110;
    /// <summary>Control id of the main menu intermediate.</summary>
    public const int MainMenuIntermediate = 111;
    /// <summary>Control id of the main menu expert.</summary>
    public const int MainMenuExpert = 112;
    /// <summary>Control id of the main menu victory conditions.</summary>
    public const int MainMenuVictoryConditions = 113;
    /// <summary>Control id of the main menu credits.</summary>
    public const int MainMenuCredits = 115;

    // ---- Options screen ----
    /// <summary>Save button of slot n (1-6) = this + n.</summary>
    public const int OptionsSaveSlotBase = 110;
    /// <summary>Load button of slot n (1-6) = this + n.</summary>
    public const int OptionsLoadSlotBase = 120;
    /// <summary>Control id of the options music volume.</summary>
    public const int OptionsMusicVolume = 141;
    /// <summary>Control id of the options sound volume.</summary>
    public const int OptionsSoundVolume = 142;
    /// <summary>Control id of the options exit.</summary>
    public const int OptionsExit = 143;
    /// <summary>Control id of the options return.</summary>
    public const int OptionsReturn = 144;
    /// <summary>Control id of the options restart.</summary>
    public const int OptionsRestart = 145;
    /// <summary>Control id of the options play music.</summary>
    public const int OptionsPlayMusic = 153;
    /// <summary>Control id of the options show starfield.</summary>
    public const int OptionsShowStarfield = 161;
    /// <summary>Control id of the options show planet.</summary>
    public const int OptionsShowPlanet = 162;
    /// <summary>Control id of the options show pyrotechnics.</summary>
    public const int OptionsShowPyrotechnics = 163;
    /// <summary>Control id of the options high detail models.</summary>
    public const int OptionsHighDetailModels = 164;
    /// <summary>Control id of the options display holocube.</summary>
    public const int OptionsDisplayHolocube = 166;

    // ---- Strategy frame buttons ----
    /// <summary>Control id of the system finder button.</summary>
    public const int SystemFinderButton = 301;
    /// <summary>Control id of the fleet finder button.</summary>
    public const int FleetFinderButton = 302;
    /// <summary>Control id of the personnel finder button.</summary>
    public const int PersonnelFinderButton = 303;
    /// <summary>Control id of the troop finder button.</summary>
    public const int TroopFinderButton = 304;
    /// <summary>Control id of the encyclopedia button.</summary>
    public const int EncyclopediaButton = 305;
    /// <summary>Opens the map display filter picker.</summary>
    public const int GalacticInformationDisplayButton = 306;
    /// <summary>Opens the options screen.</summary>
    public const int GameControlsButton = 307;

    // ---- Speed menu rows (row for speed s = first + s, s 0-4) ----
    /// <summary>Control id of the speed menu alliance first.</summary>
    public const int SpeedMenuAllianceFirst = 32;
    /// <summary>Control id of the speed menu empire first.</summary>
    public const int SpeedMenuEmpireFirst = 37;

    // ---- Strategy frame message-category buttons ----
    /// <summary>Control id of the support messages button.</summary>
    public const int SupportMessagesButton = 310;
    /// <summary>Control id of the fleet messages button.</summary>
    public const int FleetMessagesButton = 311;
    /// <summary>Control id of the mission messages button.</summary>
    public const int MissionMessagesButton = 312;
    /// <summary>Control id of the resource messages button.</summary>
    public const int ResourceMessagesButton = 313;
    /// <summary>Control id of the manufacturing messages button.</summary>
    public const int ManufacturingMessagesButton = 314;
    /// <summary>Control id of the defense messages button.</summary>
    public const int DefenseMessagesButton = 315;
    /// <summary>Control id of the conflict messages button.</summary>
    public const int ConflictMessagesButton = 316;
    /// <summary>Control id of the advice messages button.</summary>
    public const int AdviceMessagesButton = 317;
    /// <summary>Control id of the chat messages button.</summary>
    public const int ChatMessagesButton = 318;

    // ---- System manufacturing window tabs ----
    /// <summary>The managers page.</summary>
    public const int ManufacturingTab = 103;
    /// <summary>Control id of the shipyards tab.</summary>
    public const int ShipyardsTab = 104;
    /// <summary>Control id of the training facilities tab.</summary>
    public const int TrainingFacilitiesTab = 105;
    /// <summary>Control id of the construction yards tab.</summary>
    public const int ConstructionYardsTab = 106;
    /// <summary>Control id of the refineries tab.</summary>
    public const int RefineriesTab = 107;
    /// <summary>Control id of the mines tab.</summary>
    public const int MinesTab = 108;

    // ---- System fleet window tabs (the contents shown of the selected fleets) ----
    /// <summary>Control id of the fleet ships tab.</summary>
    public const int FleetShipsTab = 102;
    /// <summary>Control id of the fleet fighters tab.</summary>
    public const int FleetFightersTab = 103;
    /// <summary>Control id of the fleet troops tab.</summary>
    public const int FleetTroopsTab = 104;
    /// <summary>Control id of the fleet personnel tab.</summary>
    public const int FleetPersonnelTab = 105;

    // ---- System planet window tabs (the unit lists of the system) ----
    /// <summary>Control id of the planet personnel tab.</summary>
    public const int PlanetPersonnelTab = 1;
    /// <summary>Control id of the planet troops tab.</summary>
    public const int PlanetTroopsTab = 2;
    /// <summary>Control id of the planet fighters tab.</summary>
    public const int PlanetFightersTab = 3;
    /// <summary>Control id of the planet shields tab.</summary>
    public const int PlanetShieldsTab = 4;
    /// <summary>Control id of the planet batteries tab.</summary>
    public const int PlanetBatteriesTab = 5;

    // ---- Encyclopedia topics ----
    /// <summary>Control id of the all databases topic.</summary>
    public const int AllDatabasesTopic = 111;
    /// <summary>Control id of the system database topic.</summary>
    public const int SystemDatabaseTopic = 112;
    /// <summary>Control id of the ship database topic.</summary>
    public const int ShipDatabaseTopic = 113;
    /// <summary>Control id of the facilities database topic.</summary>
    public const int FacilitiesDatabaseTopic = 114;
    /// <summary>Control id of the missions database topic.</summary>
    public const int MissionsDatabaseTopic = 115;
    /// <summary>Control id of the troop database topic.</summary>
    public const int TroopDatabaseTopic = 116;
    /// <summary>Control id of the personnel database topic.</summary>
    public const int PersonnelDatabaseTopic = 117;

    // ---- Map filter picker group rows (each opens its submenu of filter modes) ----
    /// <summary>Control id of the filter loyalty group.</summary>
    public const int FilterLoyaltyGroup = 16;
    /// <summary>Control id of the filter fleets group.</summary>
    public const int FilterFleetsGroup = 32;
    /// <summary>Control id of the filter personnel group.</summary>
    public const int FilterPersonnelGroup = 64;
    /// <summary>Control id of the filter resources group.</summary>
    public const int FilterResourcesGroup = 80;
    /// <summary>Control id of the filter manufacturing group.</summary>
    public const int FilterManufacturingGroup = 96;
    /// <summary>Control id of the filter defense group.</summary>
    public const int FilterDefenseGroup = 112;

    // ---- Mission window pages ----
    /// <summary>Control id of the mission page.</summary>
    public const int MissionPage = 151;
    /// <summary>Control id of the personnel page.</summary>
    public const int PersonnelPage = 152;
}
