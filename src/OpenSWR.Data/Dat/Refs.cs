namespace OpenSWR.Data.Dat;

/// <summary>Well-known SdRefs used by setup and the game code.</summary>
public static class Refs
{
    /// <summary>Family 144, index 265.</summary>
    public const uint Coruscant = 2415919369u;
    /// <summary>Family 146, index 289.</summary>
    public const uint Yavin = 2449473825u;
    /// <summary>The fleet record every new fleet is created from. Family 8, index 4.</summary>
    public const uint Fleet = 134217732;
    /// <summary>The mine facility record that setup places and the planners build. Family 44, index 1.</summary>
    public const uint Mine = 738197505;
    /// <summary>Family 16, index 2.</summary>
    public const uint AllianceArmy = 268435458;
    /// <summary>Family 16, index 8.</summary>
    public const uint EmpireArmy = 268435464;
    /// <summary>Family 53, index 641.</summary>
    public const uint Vader = 889193089;
    /// <summary>Family 50, index 578.</summary>
    public const uint Luke = 838861378;
    /// <summary>Family 51, index 579.</summary>
    public const uint Han = 855638595;
    /// <summary>Family 49, index 577.</summary>
    public const uint Leia = 822084161;
    /// <summary>Family 56, index 835.</summary>
    public const uint Chewbacca = 939524931;
    /// <summary>Family 52, index 640.</summary>
    public const uint Palpatine = 872415872;
    /// <summary>The SD index (object id) of Coruscant.</summary>
    public const uint CoruscantIndex = 265;
    /// <summary>The SD index (object id) of Yavin.</summary>
    public const uint YavinIndex = 289;
    /// <summary>Family 56, index 833.</summary>
    public const uint Wedge = 939524929;
    /// <summary>Family 56, index 836.</summary>
    public const uint Dodonna = 939524932;
    /// <summary>Family 56, index 896.</summary>
    public const uint Jerjerrod = 939524992;
    /// <summary>Family 56, index 897.</summary>
    public const uint Ozzel = 939524993;
    /// <summary>Family 56, index 898.</summary>
    public const uint Piett = 939524994;
    /// <summary>Family 56, index 899.</summary>
    public const uint Veers = 939524995;
    /// <summary>Family 56, index 908.</summary>
    public const uint Needa = 939525004;
    /// <summary>
    /// The Alliance fleet regiment, a troop regiment type (as AllianceArmy, EmpireArmy and Stormtroopers). Family 16,
    /// index 1.
    /// </summary>
    public const uint AllianceFleetRegiment = 268435457;
    /// <summary>Family 16, index 3.</summary>
    public const uint SullustanRegiment = 268435459;
    /// <summary>Family 16, index 4.</summary>
    public const uint WookieeRegiment = 268435460;
    /// <summary>Family 16, index 5.</summary>
    public const uint MonCalamariRegiment = 268435461;
    /// <summary>Family 16, index 7.</summary>
    public const uint ImperialFleetRegiment = 268435463;
    /// <summary>Family 16, index 9.</summary>
    public const uint WarDroidRegiment = 268435465;
    /// <summary>Family 16, index 10.</summary>
    public const uint DarkTrooperRegiment = 268435466;
    /// <summary>The guerrillas, a special force type. Family 60, index 1.</summary>
    public const uint Guerrillas = 1006632961;
    /// <summary>Family 60, index 2.</summary>
    public const uint Infiltrators = 1006632962;
    /// <summary>Family 60, index 3.</summary>
    public const uint LongprobeRecon = 1006632963;
    /// <summary>Family 60, index 4.</summary>
    public const uint BothanSpies = 1006632964;
    /// <summary>Family 60, index 5.</summary>
    public const uint ProbeDroids = 1006632965;
    /// <summary>Family 60, index 6.</summary>
    public const uint EspionageDroids = 1006632966;
    /// <summary>Family 60, index 7.</summary>
    public const uint ImperialCommandos = 1006632967;
    /// <summary>Family 60, index 8.</summary>
    public const uint NoghriCommandos = 1006632968;
    /// <summary>The bounty hunter special force type. Family 60, index 9.</summary>
    public const uint BountyHunter = 1006632969;
    /// <summary>Family 48, index 576.</summary>
    public const uint Mothma = 805306944;
    /// <summary>The refinery facility record the planners build. Family 45, index 2.</summary>
    public const uint Refinery = 754974722;
    /// <summary>Family 16, index 6.</summary>
    public const uint Stormtroopers = 268435462;
    /// <summary>The CC-7700 frigate, a capital ship type the mod validator protects. Family 20, index 74.</summary>
    public const uint CC7700Frigate = 335544394;
    /// <summary>
    /// The Immobilizer cruiser, a capital ship type the mod validator protects. Family 20, index 130.
    /// </summary>
    public const uint ImmobilizerCruiser = 335544450;
    /// <summary>The headquarters facility record, not the placed headquarters object. Family 32, index 1.</summary>
    public const uint HeadquartersType = 536870913;
    /// <summary>The fixed object ref of the placed headquarters facility. Family 32, index 5.</summary>
    public const uint Headquarters = 536870917;
    /// <summary>Family 34, index 1.</summary>
    public const uint IonCannonType = 570425345;
    /// <summary>Family 37, index 4.</summary>
    public const uint DeathStarShieldType = 620756996;
    /// <summary>The Death Star capital ship record. Family 24, index 136.</summary>
    public const uint DeathStarType = 402653320;
    /// <summary>
    /// The fighter squadron type the Death Star scene adds four of to the Alliance's first capital ship. Meaning in the
    /// original is unknown. Family 28, index 3.
    /// </summary>
    public const uint XWingSquadron = 469762051;
    /// <summary>The Dagobah story abode. Family 152, index 1089.</summary>
    public const uint DagobahAbode = 2550137921;
    /// <summary>The hermitage story abode. Family 152, index 1090.</summary>
    public const uint Hermitage = 2550137922;
    /// <summary>Jabba's palace story abode. Family 152, index 1153.</summary>
    public const uint JabbasPalace = 2550137985;
    /// <summary>The palace story mission type. Family 100, index 68.</summary>
    public const uint PalaceMission = 1677721668;
    /// <summary>The bounty story mission type. Family 101, index 131.</summary>
    public const uint BountyMission = 1694498947;
    /// <summary>The Dagobah story mission type. Family 113, index 67.</summary>
    public const uint DagobahMission = 1895825475;
    /// <summary>The pickup story mission type. Family 115, index 130.</summary>
    public const uint PickupMission = 1929379970;
    /// <summary>Family 65, index 1.</summary>
    public const uint MoveMission = 1090519041;
    /// <summary>Family 66, index 2.</summary>
    public const uint ReturnMission = 1107296258;
    /// <summary>Family 67, index 3.</summary>
    public const uint AutoroutingMission = 1124073475;
    /// <summary>Family 68, index 4.</summary>
    public const uint AdriftMission = 1140850692;
    /// <summary>Family 81, index 16.</summary>
    public const uint DiplomacyMission = 1358954512;
    /// <summary>Family 82, index 19.</summary>
    public const uint EspionageMission = 1375731731;
    /// <summary>Family 83, index 32.</summary>
    public const uint ShipResearchMission = 1392508960;
    /// <summary>Family 83, index 33.</summary>
    public const uint FacilityResearchMission = 1392508961;
    /// <summary>Family 83, index 34.</summary>
    public const uint TroopResearchMission = 1392508962;
    /// <summary>Family 84, index 21.</summary>
    public const uint ReconnaissanceMission = 1409286165;
    /// <summary>Family 85, index 22.</summary>
    public const uint RecruitmentMission = 1426063382;
    /// <summary>Family 86, index 64.</summary>
    public const uint InciteMission = 1442840640;
    /// <summary>Family 87, index 128.</summary>
    public const uint SubdueMission = 1459617920;
    /// <summary>Family 97, index 17.</summary>
    public const uint RescueMission = 1627389969;
    /// <summary>Family 98, index 23.</summary>
    public const uint AbductionMission = 1644167191;
    /// <summary>Family 99, index 129.</summary>
    public const uint AssassinationMission = 1660944513;
    /// <summary>Family 105, index 18.</summary>
    public const uint SabotageMission = 1761607698;
    /// <summary>Family 106, index 65.</summary>
    public const uint DeathStarSabotageMission = 1778384961;
    /// <summary>Family 160, index 5.</summary>
    public const uint ConstructionManager = 2684354565u;
    /// <summary>Family 162, index 6.</summary>
    public const uint ShipyardManager = 2717908998u;
    /// <summary>Family 164, index 7.</summary>
    public const uint TrainingManager = 2751463431u;
    /// <summary>The staging container object (its parent is unknown). Family 242, index 3.</summary>
    public const uint Staging = 4060086275u;
    /// <summary>Family 243, index 15.</summary>
    public const uint AllianceSide = 4076863503u;
    /// <summary>Family 243, index 16.</summary>
    public const uint EmpireSide = 4076863504u;
    /// <summary>Family 248, index 6.</summary>
    public const uint MissionManager = 4160749574u;
    /// <summary>Family 249, index 7.</summary>
    public const uint GameManager = 4177526791u;
}
