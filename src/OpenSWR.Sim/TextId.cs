namespace OpenSWR.Sim;

/// <summary>
/// TEXTSTRA message template ids, named from their template text. Names ending in Line are the per-item lines of the
/// template before them; names ending in Title are a shared title text, named after the template that follows.
/// </summary>
public static class TextId
{
    /// <summary>TEXTSTRA base of the advice topics of side 1 (Alliance); topic n at base + 3n.</summary>
    public const int AdviceAllianceBase = OpenSWR.Data.AdviceTopic.AllianceTopicList;
    /// <summary>TEXTSTRA base of the advice topics of side 2 (Empire); topic n at base + 3n.</summary>
    public const int AdviceEmpireBase = OpenSWR.Data.AdviceTopic.EmpireTopicList;
    /// <summary>Message template text, in short: uprising begins.</summary>
    public const int UprisingBegins = 28720;
    /// <summary>Message template text, in short: uprising ends.</summary>
    public const int UprisingEnds = 28721;
    /// <summary>Message template text, in short: uprising ended.</summary>
    public const int UprisingEnded = 28722;
    /// <summary>Message template text, in short: uprising begun controlled system.</summary>
    public const int UprisingBegunControlledSystem = 28723;
    /// <summary>Message template text, in short: joins.</summary>
    public const int Joins = 28728;
    /// <summary>Message template text, in short: joins enemy.</summary>
    public const int JoinsEnemy = 28729;
    /// <summary>Message template text, in short: declares neutrality.</summary>
    public const int DeclaresNeutrality = 28730;
    /// <summary>Message template text, in short: popular support caused world.</summary>
    public const int PopularSupportCausedWorld = 28731;
    /// <summary>Message template text, in short: popular dissent caused world.</summary>
    public const int PopularDissentCausedWorld = 28732;
    /// <summary>Message template text, in short: divided loyalty caused world.</summary>
    public const int DividedLoyaltyCausedWorld = 28733;
    /// <summary>Message template text, in short: squadron full strength.</summary>
    public const int SquadronFullStrength = 28736;
    /// <summary>Message template text, in short: capital ship repaired.</summary>
    public const int CapitalShipRepaired = 28737;
    /// <summary>Message template text, in short: squadron attached replaced all.</summary>
    public const int SquadronAttachedReplacedAll = 28738;
    /// <summary>Message template text, in short: attached repaired all battle.</summary>
    public const int AttachedRepairedAllBattle = 28739;
    /// <summary>Message template text, in short: research complete.</summary>
    public const int ResearchComplete = 28744;
    /// <summary>Message template text, in short: RD reports now.</summary>
    public const int RDReportsNow = 28745;
    /// <summary>Message template text, in short: smuggling losses.</summary>
    public const int SmugglingLosses = 28768;
    /// <summary>Message template text, in short: smuggling benefits.</summary>
    public const int SmugglingBenefits = 28770;
    /// <summary>Message template text, in short: near uprising.</summary>
    public const int NearUprising = 28784;
    /// <summary>Message template text, in short: unrest pushed close uprising.</summary>
    public const int UnrestPushedCloseUprising = 28785;
    /// <summary>Message template text, in short: ships arrive.</summary>
    public const int ShipsArrive = 28790;
    /// <summary>Message template text, in short: following ships arrived.</summary>
    public const int FollowingShipsArrived = 28791;
    /// <summary>Message template text, in short: fleet arrives.</summary>
    public const int FleetArrives = 28792;
    /// <summary>Message template text, in short: arrived.</summary>
    public const int Arrived = 28793;
    /// <summary>Message template text, in short: units arrive.</summary>
    public const int UnitsArrive = 28794;
    /// <summary>Message template text, in short: following units arrived.</summary>
    public const int FollowingUnitsArrived = 28795;
    /// <summary>Message template text, in short: headquarters arrives.</summary>
    public const int HeadquartersArrives = 28796;
    /// <summary>Message template text, in short: Alliance headquarters arrived.</summary>
    public const int AllianceHeadquartersArrived = 28797;
    /// <summary>Per-item line text of the message about following units arrived.</summary>
    public const int FollowingUnitsArrivedLine = 28798;
    /// <summary>Per-item line text of the message about following units deployed.</summary>
    public const int FollowingUnitsDeployedLine = 28799;
    /// <summary>Message template text, in short: maintenance shortfall.</summary>
    public const int MaintenanceShortfall = 28800;
    /// <summary>Message template text, in short: following units destroyed due.</summary>
    public const int FollowingUnitsDestroyedDue = 28801;
    /// <summary>Per-item line text of the message about following units destroyed due.</summary>
    public const int FollowingUnitsDestroyedDueLine = 28802;
    /// <summary>Message template text, in short: saboteurs strike.</summary>
    public const int SaboteursStrike = 28803;
    /// <summary>Message template text, in short: following units were destroyed.</summary>
    public const int FollowingUnitsWereDestroyed = 28804;
    /// <summary>Per-item line text of the message about following units were destroyed.</summary>
    public const int FollowingUnitsWereDestroyedLine = 28805;
    /// <summary>Shared title text, named after the template about new named unit deployed that follows it.</summary>
    public const int NewNamedUnitDeployedTitle = 28806;
    /// <summary>Message template text, in short: new named unit deployed.</summary>
    public const int NewNamedUnitDeployed = 28807;
    /// <summary>Message template text, in short: deployed to.</summary>
    public const int DeployedTo = 28808;
    /// <summary>Message template text, in short: following units deployed.</summary>
    public const int FollowingUnitsDeployed = 28809;
    /// <summary>Message template text, in short: squadron deployed.</summary>
    public const int SquadronDeployed = 28810;
    /// <summary>Message template text, in short: new squadron deployed.</summary>
    public const int NewSquadronDeployed = 28811;
    /// <summary>Shared title text, named after the template about new unit deployed that follows it.</summary>
    public const int NewUnitDeployedTitle = 28812;
    /// <summary>Message template text, in short: new unit deployed.</summary>
    public const int NewUnitDeployed = 28813;
    /// <summary>Shared title text, named after the template about new Death Star deployed that follows it.</summary>
    public const int NewDeathStarDeployedTitle = 28814;
    /// <summary>Message template text, in short: new Death Star deployed.</summary>
    public const int NewDeathStarDeployed = 28815;
    /// <summary>Message template text, in short: assault.</summary>
    public const int Assault = 28816;
    /// <summary>Message template text, in short: troops taken control system.</summary>
    public const int TroopsTakenControlSystem = 28817;
    /// <summary>Message template text, in short: troops defended assault.</summary>
    public const int TroopsDefendedAssault = 28818;
    /// <summary>Message template text, in short: troops seized control neutral.</summary>
    public const int TroopsSeizedControlNeutral = 28819;
    /// <summary>Message template text, in short: neutral system repulsed attack.</summary>
    public const int NeutralSystemRepulsedAttack = 28820;
    /// <summary>Message template text, in short: orbital bombardment.</summary>
    public const int OrbitalBombardment = 28824;
    /// <summary>Message template text, in short: orbital strike system.</summary>
    public const int OrbitalStrikeSystem = 28825;
    /// <summary>Message template text, in short: orbital strike non aligned.</summary>
    public const int OrbitalStrikeNonAligned = 28826;
    /// <summary>Message template text, in short: fleet initiates blockade.</summary>
    public const int FleetInitiatesBlockade = 28832;
    /// <summary>Message template text, in short: initiated blockade.</summary>
    public const int InitiatedBlockade = 28833;
    /// <summary>Message template text, in short: under blockade.</summary>
    public const int UnderBlockade = 28834;
    /// <summary>Message template text, in short: ships detected world under.</summary>
    public const int ShipsDetectedWorldUnder = 28835;
    /// <summary>Message template text, in short: evacuation losses.</summary>
    public const int EvacuationLosses = 28840;
    /// <summary>Message template text, in short: following units were lost.</summary>
    public const int FollowingUnitsWereLost = 28841;
    /// <summary>Per-item line text of the message about following units were lost.</summary>
    public const int FollowingUnitsWereLostLine = 28842;
    /// <summary>Message template text, in short: facility lost.</summary>
    public const int FacilityLost = 28848;
    /// <summary>Message template text, in short: new could not deployed.</summary>
    public const int NewCouldNotDeployed = 28849;
    /// <summary>Message template text, in short: personnel arrive.</summary>
    public const int PersonnelArrive = 28864;
    /// <summary>Message template text, in short: arrives.</summary>
    public const int Arrives = 28865;
    /// <summary>Per-item line text of the message about following personnel arrived.</summary>
    public const int FollowingPersonnelArrivedLine = 28866;
    /// <summary>Message template text, in short: following personnel arrived.</summary>
    public const int FollowingPersonnelArrived = 28867;
    /// <summary>Message template text, in short: i have arrived.</summary>
    public const int IHaveArrived = 28869;
    /// <summary>Message template text, in short: destroyed.</summary>
    public const int Destroyed = 28872;
    /// <summary>Message template text, in short: Death Star destroyed system.</summary>
    public const int DeathStarDestroyedSystem = 28873;
    /// <summary>Message template text, in short: Death Star destroyed neutral.</summary>
    public const int DeathStarDestroyedNeutral = 28874;
    /// <summary>
    /// Shared title text, named after the template about my diplomacy mission increased that follows it.
    /// </summary>
    public const int MyDiplomacyMissionIncreasedTitle = 28880;
    /// <summary>Message template text, in short: my diplomacy mission increased.</summary>
    public const int MyDiplomacyMissionIncreased = 28881;
    /// <summary>Message template text, in short: my diplomacy mission had.</summary>
    public const int MyDiplomacyMissionHad = 28882;
    /// <summary>Message template text, in short: diplomacy mission report.</summary>
    public const int DiplomacyMissionReport = 28884;
    /// <summary>Message template text, in short: diplomacy mission increased popular.</summary>
    public const int DiplomacyMissionIncreasedPopular = 28885;
    /// <summary>Message template text, in short: diplomacy mission had no.</summary>
    public const int DiplomacyMissionHadNo = 28886;
    /// <summary>Message template text, in short: population supports Empire.</summary>
    public const int PopulationSupportsEmpire = 28888;
    /// <summary>Message template text, in short: population supports Alliance.</summary>
    public const int PopulationSupportsAlliance = 28889;
    /// <summary>Message template text, in short: population does not strongly.</summary>
    public const int PopulationDoesNotStrongly = 28890;
    /// <summary>Message template text, in short: do you wish mission.</summary>
    public const int DoYouWishMission = 28891;
    /// <summary>Shared title text, named after the template about sabotage mission report that follows it.</summary>
    public const int SabotageMissionReportTitle = 28896;
    /// <summary>Message template text, in short: sabotage mission report.</summary>
    public const int SabotageMissionReport = 28897;
    /// <summary>Message template text, in short: sabotage mission targeting complete.</summary>
    public const int SabotageMissionTargetingComplete = 28898;
    /// <summary>Message template text, in short: my sabotage mission targeting.</summary>
    public const int MySabotageMissionTargeting = 28899;
    /// <summary>Message template text, in short: target destroyed.</summary>
    public const int TargetDestroyed = 28900;
    /// <summary>Message template text, in short: target not destroyed.</summary>
    public const int TargetNotDestroyed = 28901;
    /// <summary>Message template text, in short: personnel returning.</summary>
    public const int PersonnelReturning = 28902;
    /// <summary>Message template text, in short: all personnel assigned mission.</summary>
    public const int AllPersonnelAssignedMission = 28903;
    /// <summary>Message template text, in short: recon mission report.</summary>
    public const int ReconMissionReport = 28904;
    /// <summary>Message template text, in short: reconnaissance mission successful.</summary>
    public const int ReconnaissanceMissionSuccessful = 28905;
    /// <summary>Message template text, in short: reconnaissance mission failed.</summary>
    public const int ReconnaissanceMissionFailed = 28906;
    /// <summary>Shared title text, named after the template about my mission abduct success that follows it.</summary>
    public const int MyMissionAbductSuccessTitle = 28912;
    /// <summary>Message template text, in short: my mission abduct success.</summary>
    public const int MyMissionAbductSuccess = 28913;
    /// <summary>Message template text, in short: my mission abduct failed.</summary>
    public const int MyMissionAbductFailed = 28914;
    /// <summary>Message template text, in short: abduction mission report.</summary>
    public const int AbductionMissionReport = 28915;
    /// <summary>Message template text, in short: mission abduct succeeded.</summary>
    public const int MissionAbductSucceeded = 28916;
    /// <summary>Message template text, in short: mission abduct failed.</summary>
    public const int MissionAbductFailed = 28917;
    /// <summary>Message template text, in short: killed during my abduction.</summary>
    public const int KilledDuringMyAbduction = 28918;
    /// <summary>Message template text, in short: killed during abduction attempt.</summary>
    public const int KilledDuringAbductionAttempt = 28919;
    /// <summary>
    /// Shared title text, named after the template about my assassination eliminated that follows it.
    /// </summary>
    public const int MyAssassinationEliminatedTitle = 28920;
    /// <summary>Message template text, in short: my assassination eliminated.</summary>
    public const int MyAssassinationEliminated = 28921;
    /// <summary>Message template text, in short: my assassination not eliminated.</summary>
    public const int MyAssassinationNotEliminated = 28922;
    /// <summary>Message template text, in short: assassination mission report.</summary>
    public const int AssassinationMissionReport = 28923;
    /// <summary>Message template text, in short: assassination eliminated.</summary>
    public const int AssassinationEliminated = 28924;
    /// <summary>Message template text, in short: assassination not eliminated.</summary>
    public const int AssassinationNotEliminated = 28925;
    /// <summary>Message template text, in short: assassination injured.</summary>
    public const int AssassinationInjured = 28926;
    /// <summary>Shared title text, named after the template about my incite success that follows it.</summary>
    public const int MyInciteSuccessTitle = 28928;
    /// <summary>Message template text, in short: my incite success.</summary>
    public const int MyInciteSuccess = 28929;
    /// <summary>Message template text, in short: my incite no results.</summary>
    public const int MyInciteNoResults = 28930;
    /// <summary>Message template text, in short: incite uprising mission report.</summary>
    public const int InciteUprisingMissionReport = 28931;
    /// <summary>Message template text, in short: incite success.</summary>
    public const int InciteSuccess = 28932;
    /// <summary>Message template text, in short: incite no results not mine.</summary>
    public const int InciteNoResultsNotMine = 28933;
    /// <summary>
    /// Shared title text, named after the template about my espionage mission successful that follows it.
    /// </summary>
    public const int MyEspionageMissionSuccessfulTitle = 28936;
    /// <summary>Message template text, in short: my espionage mission successful.</summary>
    public const int MyEspionageMissionSuccessful = 28937;
    /// <summary>Message template text, in short: my espionage mission not.</summary>
    public const int MyEspionageMissionNot = 28938;
    /// <summary>Message template text, in short: espionage mission report.</summary>
    public const int EspionageMissionReport = 28939;
    /// <summary>Message template text, in short: espionage mission successful.</summary>
    public const int EspionageMissionSuccessful = 28940;
    /// <summary>Message template text, in short: espionage mission not successful.</summary>
    public const int EspionageMissionNotSuccessful = 28941;
    /// <summary>Shared title text, named after the template about my mission subdue uprising that follows it.</summary>
    public const int MyMissionSubdueUprisingTitle = 28944;
    /// <summary>Message template text, in short: my mission subdue uprising.</summary>
    public const int MyMissionSubdueUprising = 28945;
    /// <summary>Message template text, in short: my subdue uprising mission.</summary>
    public const int MySubdueUprisingMission = 28946;
    /// <summary>Message template text, in short: subdue uprising mission report.</summary>
    public const int SubdueUprisingMissionReport = 28947;
    /// <summary>Message template text, in short: subdue uprising mission successful.</summary>
    public const int SubdueUprisingMissionSuccessful = 28948;
    /// <summary>Message template text, in short: subdue uprising mission failed.</summary>
    public const int SubdueUprisingMissionFailed = 28949;
    /// <summary>
    /// Shared title text, named after the template about my recruitment mission successful that follows it.
    /// </summary>
    public const int MyRecruitmentMissionSuccessfulTitle = 28952;
    /// <summary>Message template text, in short: my recruitment mission successful.</summary>
    public const int MyRecruitmentMissionSuccessful = 28953;
    /// <summary>Message template text, in short: my recruitment mission complete.</summary>
    public const int MyRecruitmentMissionComplete = 28954;
    /// <summary>Message template text, in short: recruits.</summary>
    public const int Recruits = 28955;
    /// <summary>Shared title text, named after the template about my research mission making that follows it.</summary>
    public const int MyResearchMissionMakingTitle = 28960;
    /// <summary>Message template text, in short: my research mission making.</summary>
    public const int MyResearchMissionMaking = 28961;
    /// <summary>Shared title text, named after the template about mission making progress that follows it.</summary>
    public const int MissionMakingProgressTitle = 28964;
    /// <summary>Message template text, in short: mission making progress.</summary>
    public const int MissionMakingProgress = 28965;
    /// <summary>Shared title text, named after the template about my mission rescue success that follows it.</summary>
    public const int MyMissionRescueSuccessTitle = 28976;
    /// <summary>Message template text, in short: my mission rescue success.</summary>
    public const int MyMissionRescueSuccess = 28977;
    /// <summary>Message template text, in short: my mission rescue failed.</summary>
    public const int MyMissionRescueFailed = 28978;
    /// <summary>Message template text, in short: rescue mission report.</summary>
    public const int RescueMissionReport = 28979;
    /// <summary>Message template text, in short: mission rescue succeeded.</summary>
    public const int MissionRescueSucceeded = 28980;
    /// <summary>Message template text, in short: mission rescue failed.</summary>
    public const int MissionRescueFailed = 28981;
    /// <summary>
    /// Shared title text, named after the template about my mission failed because target that follows it.
    /// </summary>
    public const int MyMissionFailedBecauseTargetTitle = 28984;
    /// <summary>Message template text, in short: my mission failed because target.</summary>
    public const int MyMissionFailedBecauseTarget = 28985;
    /// <summary>
    /// Shared title text, named after the template about mission failed because target that follows it.
    /// </summary>
    public const int MissionFailedBecauseTargetTitle = 28986;
    /// <summary>Message template text, in short: mission failed because target.</summary>
    public const int MissionFailedBecauseTarget = 28987;
    /// <summary>Message template text, in short: my mission failed because we.</summary>
    public const int MyMissionFailedBecauseWe = 28988;
    /// <summary>Message template text, in short: mission failed because we.</summary>
    public const int MissionFailedBecauseWe = 28989;
    /// <summary>Message template text, in short: enemy mission foiled.</summary>
    public const int EnemyMissionFoiled = 28990;
    /// <summary>Message template text, in short: enemy mission foiled forces.</summary>
    public const int EnemyMissionFoiledForces = 28991;
    /// <summary>Message template text, in short: major mission aborted.</summary>
    public const int MajorMissionAborted = 28992;
    /// <summary>Message template text, in short: my mission aborted because system joined.</summary>
    public const int MyMissionAbortedBecauseSystemJoined = 28993;
    /// <summary>Message template text, in short: minor mission aborted.</summary>
    public const int MinorMissionAborted = 28994;
    /// <summary>Message template text, in short: mission aborted because system joined.</summary>
    public const int MissionAbortedBecauseSystemJoined = 28995;
    /// <summary>Message template text, in short: my mission aborted because system declared.</summary>
    public const int MyMissionAbortedBecauseSystemDeclared = 28996;
    /// <summary>Message template text, in short: mission aborted because system declared.</summary>
    public const int MissionAbortedBecauseSystemDeclared = 28997;
    /// <summary>Shared title text, named after the template about my mission foiled opposing that follows it.</summary>
    public const int MyMissionFoiledOpposingTitle = 29000;
    /// <summary>Message template text, in short: my mission foiled opposing.</summary>
    public const int MyMissionFoiledOpposing = 29001;
    /// <summary>
    /// Shared title text, named after the template about mission foiled opposing forces that follows it.
    /// </summary>
    public const int MissionFoiledOpposingForcesTitle = 29002;
    /// <summary>Message template text, in short: mission foiled opposing forces.</summary>
    public const int MissionFoiledOpposingForces = 29003;
    /// <summary>Message template text, in short: informants provide information.</summary>
    public const int InformantsProvideInformation = 29008;
    /// <summary>Message template text, in short: informants provided us information.</summary>
    public const int InformantsProvidedUsInformation = 29009;
    /// <summary>Shared title text, named after the template about was captured by that follows it.</summary>
    public const int WasCapturedByTitle = 29016;
    /// <summary>Message template text, in short: was captured by.</summary>
    public const int WasCapturedBy = 29017;
    /// <summary>Shared title text, named after the template about was captured at that follows it.</summary>
    public const int WasCapturedAtTitle = 29018;
    /// <summary>Message template text, in short: was captured at.</summary>
    public const int WasCapturedAt = 29019;
    /// <summary>Message template text, in short: escaped.</summary>
    public const int Escaped = 29022;
    /// <summary>Message template text, in short: escaped imprisonment.</summary>
    public const int EscapedImprisonment = 29023;
    /// <summary>Message template text, in short: injured.</summary>
    public const int Injured = 29024;
    /// <summary>Message template text, in short: has been.</summary>
    public const int HasBeen = 29025;
    /// <summary>Message template text, in short: healed.</summary>
    public const int Healed = 29026;
    /// <summary>Message template text, in short: healed all injuries.</summary>
    public const int HealedAllInjuries = 29027;
    /// <summary>Message template text, in short: killed.</summary>
    public const int Killed = 29028;
    /// <summary>Shared title text, named after the template about Han attacked that follows it.</summary>
    public const int HanAttackedTitle = 29032;
    /// <summary>Message template text, in short: Han attacked body.</summary>
    public const int HanAttackedBody = 29033;
    /// <summary>Message template text, in short: bounty hunters locate solo.</summary>
    public const int BountyHuntersLocateSolo = 29034;
    /// <summary>Message template text, in short: bounty hunters reported Han.</summary>
    public const int BountyHuntersReportedHan = 29035;
    /// <summary>Shared title text, named after the template about Han captured that follows it.</summary>
    public const int HanCapturedTitle = 29036;
    /// <summary>Message template text, in short: Han captured taken to.</summary>
    public const int HanCapturedTakenTo = 29037;
    /// <summary>Message template text, in short: Coruscant captured.</summary>
    public const int CoruscantCaptured = 29040;
    /// <summary>Message template text, in short: Alliance seized imperial capital.</summary>
    public const int AllianceSeizedImperialCapital = 29041;
    /// <summary>Message template text, in short: future Jedi discovered.</summary>
    public const int FutureJediDiscovered = 29048;
    /// <summary>Message template text, in short: Force user detected we.</summary>
    public const int ForceUserDetectedWe = 29049;
    /// <summary>Message template text, in short: Force user detected once.</summary>
    public const int ForceUserDetectedOnce = 29050;
    /// <summary>Message template text, in short: Force growth.</summary>
    public const int ForceGrowth = 29056;
    /// <summary>Message template text, in short: my recent experience given.</summary>
    public const int MyRecentExperienceGiven = 29057;
    /// <summary>Message template text, in short: Alliance headquarters destroyed.</summary>
    public const int AllianceHeadquartersDestroyed = 29064;
    /// <summary>Message template text, in short: Empire destroyed Alliance headquarters.</summary>
    public const int EmpireDestroyedAllianceHeadquarters = 29065;
    /// <summary>Message template text, in short: natural disaster.</summary>
    public const int NaturalDisaster = 29072;
    /// <summary>Message template text, in short: natural disaster destroyed resources.</summary>
    public const int NaturalDisasterDestroyedResources = 29073;
    /// <summary>Message template text, in short: natural disaster destroyed units.</summary>
    public const int NaturalDisasterDestroyedUnits = 29074;
    /// <summary>Message template text, in short: natural disaster destroyed facilities.</summary>
    public const int NaturalDisasterDestroyedFacilities = 29075;
    /// <summary>Message template text, in short: new resources.</summary>
    public const int NewResources = 29076;
    /// <summary>Message template text, in short: resources depleted.</summary>
    public const int ResourcesDepleted = 29078;
    /// <summary>Message template text, in short: operations reduced system energy.</summary>
    public const int OperationsReducedSystemEnergy = 29079;
    /// <summary>Message template text, in short: operations reduced number raw.</summary>
    public const int OperationsReducedNumberRaw = 29080;
    /// <summary>Message template text, in short: new sources system energy.</summary>
    public const int NewSourcesSystemEnergy = 29081;
    /// <summary>Message template text, in short: new sources raw materials.</summary>
    public const int NewSourcesRawMaterials = 29082;
    /// <summary>Per-item line text of the message about natural disaster.</summary>
    public const int NaturalDisasterLine = 29083;
    /// <summary>Message template text, in short: Luke discovers his heritage.</summary>
    public const int LukeDiscoversHisHeritage = 29088;
    /// <summary>Message template text, in short: Luke learned Vader his.</summary>
    public const int LukeLearnedVaderHis = 29089;
    /// <summary>Message template text, in short: Luke taken to emperor.</summary>
    public const int LukeTakenToEmperor = 29090;
    /// <summary>Message template text, in short: Luke captured Vader.</summary>
    public const int LukeCapturedVader = 29091;
    /// <summary>Message template text, in short: Luke injured during battle.</summary>
    public const int LukeInjuredDuringBattle = 29092;
    /// <summary>Message template text, in short: Luke escaped capture after.</summary>
    public const int LukeEscapedCaptureAfter = 29093;
    /// <summary>Message template text, in short: darth Vader captured Luke.</summary>
    public const int DarthVaderCapturedLuke = 29094;
    /// <summary>Message template text, in short: Vader injured during battle.</summary>
    public const int VaderInjuredDuringBattle = 29095;
    /// <summary>Message template text, in short: confronts.</summary>
    public const int Confronts = 29096;
    /// <summary>Message template text, in short: fought.</summary>
    public const int Fought = 29097;
    /// <summary>Shared title text, named after the template about was injured that follows it.</summary>
    public const int WasInjuredTitle = 29098;
    /// <summary>Message template text, in short: was injured.</summary>
    public const int WasInjured = 29099;
    /// <summary>Message template text, in short: combatant captured.</summary>
    public const int CombatantCaptured = 29100;
    /// <summary>
    /// Shared title text, named after the template about both combatants escaped uninjured that follows it.
    /// </summary>
    public const int BothCombatantsEscapedUninjuredTitle = 29101;
    /// <summary>Message template text, in short: both combatants escaped uninjured.</summary>
    public const int BothCombatantsEscapedUninjured = 29102;
    /// <summary>Message template text, in short: detects enemy.</summary>
    public const int DetectsEnemy = 29104;
    /// <summary>Message template text, in short: detected because disturbance Force.</summary>
    public const int DetectedBecauseDisturbanceForce = 29105;
    /// <summary>Message template text, in short: Luke goes Dagobah.</summary>
    public const int LukeGoesDagobah = 29112;
    /// <summary>Message template text, in short: Luke sent Dagobah trained.</summary>
    public const int LukeSentDagobahTrained = 29113;
    /// <summary>Message template text, in short: Luke leaves Dagobah.</summary>
    public const int LukeLeavesDagobah = 29114;
    /// <summary>Message template text, in short: Dagobah training finished.</summary>
    public const int DagobahTrainingFinished = 29115;
    /// <summary>Message template text, in short: Death Star sabotaged.</summary>
    public const int DeathStarSabotaged = 29117;
    /// <summary>Message template text, in short: rebel Alliance sabotaged Death.</summary>
    public const int RebelAllianceSabotagedDeath = 29118;
    /// <summary>
    /// Shared title text, named after the template about my Jedi training mission success that follows it.
    /// </summary>
    public const int MyJediTrainingMissionSuccessTitle = 29120;
    /// <summary>Message template text, in short: my Jedi training mission success.</summary>
    public const int MyJediTrainingMissionSuccess = 29121;
    /// <summary>Message template text, in short: my Jedi training mission not.</summary>
    public const int MyJediTrainingMissionNot = 29122;
    /// <summary>Message template text, in short: Jedi training mission report.</summary>
    public const int JediTrainingMissionReport = 29123;
    /// <summary>Message template text, in short: Jedi training mission success.</summary>
    public const int JediTrainingMissionSuccess = 29124;
    /// <summary>Message template text, in short: Jedi training mission failed.</summary>
    public const int JediTrainingMissionFailed = 29125;
    /// <summary>Message template text, in short: emperor arrives Coruscant.</summary>
    public const int EmperorArrivesCoruscant = 29128;
    /// <summary>Message template text, in short: returned to seat of power.</summary>
    public const int ReturnedToSeatOfPower = 29129;
    /// <summary>Message template text, in short: Leia uses Force.</summary>
    public const int LeiaUsesForce = 29144;
    /// <summary>Message template text, in short: my heritage as member.</summary>
    public const int MyHeritageAsMember = 29145;
    /// <summary>Message template text, in short: final battle.</summary>
    public const int FinalBattle = 29152;
    /// <summary>Message template text, in short: Luke brought before emperor Vader Luke.</summary>
    public const int LukeBroughtBeforeEmperorVaderLuke = 29153;
    /// <summary>Message template text, in short: Luke brought before emperor Vader emperor.</summary>
    public const int LukeBroughtBeforeEmperorVaderEmperor = 29154;
    /// <summary>Message template text, in short: discovers traitor.</summary>
    public const int DiscoversTraitor = 29160;
    /// <summary>Message template text, in short: traitor through Force.</summary>
    public const int TraitorThroughForce = 29161;
    /// <summary>Message template text, in short: rescue attempt.</summary>
    public const int RescueAttempt = 29162;
    /// <summary>Message template text, in short: Han taken to jabbas palace.</summary>
    public const int HanTakenToJabbasPalace = 29163;
    /// <summary>Message template text, in short: construction yard idle.</summary>
    public const int ConstructionYardIdle = 29176;
    /// <summary>Message template text, in short: construction yards completed assigned.</summary>
    public const int ConstructionYardsCompletedAssigned = 29177;
    /// <summary>Message template text, in short: training facility idle.</summary>
    public const int TrainingFacilityIdle = 29178;
    /// <summary>Message template text, in short: training facilities no longer.</summary>
    public const int TrainingFacilitiesNoLonger = 29179;
    /// <summary>Message template text, in short: shipyard idle.</summary>
    public const int ShipyardIdle = 29180;
    /// <summary>Message template text, in short: shipyards available new construction.</summary>
    public const int ShipyardsAvailableNewConstruction = 29181;
    /// <summary>Message template text, in short: jabba delivers prisoners.</summary>
    public const int JabbaDeliversPrisoners = 29184;
    /// <summary>Message template text, in short: jabba delivered Luke Han.</summary>
    public const int JabbaDeliveredLukeHan = 29185;
    /// <summary>Shared title text, named after the template about killed imperial assassins that follows it.</summary>
    public const int KilledImperialAssassinsTitle = 29192;
    /// <summary>Message template text, in short: killed imperial assassins.</summary>
    public const int KilledImperialAssassins = 29193;
    /// <summary>Message template text, in short: recruitment done.</summary>
    public const int RecruitmentDone = 29200;
    /// <summary>Message template text, in short: no more recruit candidates.</summary>
    public const int NoMoreRecruitCandidates = 29201;
    /// <summary>Message template text, in short: research exhausted.</summary>
    public const int ResearchExhausted = 29208;
    /// <summary>Message template text, in short: no further ship advances.</summary>
    public const int NoFurtherShipAdvances = 29209;
    /// <summary>Message template text, in short: no further troop advances.</summary>
    public const int NoFurtherTroopAdvances = 29210;
    /// <summary>Message template text, in short: no further facility advances.</summary>
    public const int NoFurtherFacilityAdvances = 29211;
}
