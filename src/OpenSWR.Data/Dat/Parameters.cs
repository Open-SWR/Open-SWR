namespace OpenSWR.Data.Dat;

/// <summary>
/// GNPRTB row ids. Pairs named Add / Roll form a value add + roll(Roll); pairs named Days / Variance are timer Base and
/// Variance.
/// </summary>
public enum GeneralParam : uint
{
    /// <summary>Hyperdrive modifier (percent) of a travelling object without its own.</summary>
    HyperdriveModifier = 1,
    /// <summary>Divisor of a defence's attack strength in the assault fire chance.</summary>
    AssaultFireDivisor = 512,
    /// <summary>Divisor of a character's leadership in the duel value.</summary>
    DuelLeadershipDivisor = 513,
    /// <summary>Size of the roll in a duel.</summary>
    DuelRoll = 514,
    /// <summary>Duel values at or below this kill the attacking troop.</summary>
    DuelAttackerLoss = 515,
    /// <summary>Duel values at or above this kill the defending troop.</summary>
    DuelDefenderLoss = 516,
    /// <summary>Chance that a bombardment hit also damages something else (Inferred).</summary>
    CollateralDamageChance = 517,
    /// <summary>Divisor of the system general's leadership in the defending ships' fire.</summary>
    DefenseLeadershipDivisor = 1536,
    /// <summary>Divisor of the commander's leadership in the bombardment strength (Inferred).</summary>
    BombardLeadershipDivisor = 1537,
    /// <summary>Lowest damage of one bombardment hit (Inferred).</summary>
    BombardHitMin = 1538,
    /// <summary>Highest damage of one bombardment hit (Inferred).</summary>
    BombardHitMax = 1539,
    /// <summary>Defence of an energy facility against bombardment.</summary>
    EnergyBombardDefense = 1540,
    /// <summary>Defence of a raw material facility against bombardment.</summary>
    RawMaterialBombardDefense = 1541,
    /// <summary>Chance per minor character on a destroyed planet to be wounded.</summary>
    DestroyedPlanetWoundChance = 1542,
    /// <summary>Highest level of one critical damage kind.</summary>
    CriticalDamageLimit = 2048,
    /// <summary>Size of the roll that decides whether a hit is critical.</summary>
    CriticalHitRoll = 2049,
    /// <summary>Roll at or above which a hit is critical (Inferred).</summary>
    CriticalHitThreshold = 2050,
    /// <summary>Size of the roll that picks the kind of critical damage.</summary>
    CriticalKindRoll = 2051,
    /// <summary>Days of one capital ship repair step with fast repair (Inferred).</summary>
    CapitalShipFastRepairDays = 2052,
    /// <summary>Days of one capital ship repair step without fast repair (Inferred).</summary>
    CapitalShipRepairDays = 2053,
    /// <summary>Force at or above which a character heals fast.</summary>
    FastHealForce = 2560,
    /// <summary>Days between healing steps of a fast-healing character.</summary>
    FastHealDays = 2561,
    /// <summary>Days between healing steps of other characters.</summary>
    HealDays = 2562,
    /// <summary>Health restored per step of a fast-healing character.</summary>
    FastHealAmount = 2563,
    /// <summary>Health restored per step of other characters.</summary>
    HealAmount = 2564,
    /// <summary>Lowest injury chance of a foiled mission member.</summary>
    MissionInjuryMinChance = 2565,
    /// <summary>Fixed part of the mission injury (value = add + roll).</summary>
    MissionInjuryAdd = 2566,
    /// <summary>Size of the roll added to the mission injury.</summary>
    MissionInjuryRoll = 2567,
    /// <summary>Lowest injury chance of a character on a lost ship.</summary>
    ShipLossInjuryMinChance = 2568,
    /// <summary>Fixed part of the ship loss injury (value = add + roll).</summary>
    ShipLossInjuryAdd = 2569,
    /// <summary>Size of the roll added to the ship loss injury.</summary>
    ShipLossInjuryRoll = 2570,
    /// <summary>Lowest wound chance of a duel loser.</summary>
    DuelWoundMinChance = 2571,
    /// <summary>Fixed part of the duel wound (value = add + roll).</summary>
    DuelWoundAdd = 2572,
    /// <summary>Size of the roll added to the duel wound.</summary>
    DuelWoundRoll = 2573,
    /// <summary>Chance (and first roll) of the wound an assassination deals.</summary>
    AssassinationWoundChance = 2574,
    /// <summary>Fixed part of the assassination wound (value = add + roll).</summary>
    AssassinationWoundAdd = 2575,
    /// <summary>Size of the roll added to the assassination wound.</summary>
    AssassinationWoundRoll = 2576,
    /// <summary>Chance that a wounded minor character dies.</summary>
    MinorDeathChance = 2577,
    /// <summary>Combat skill gain of a duel winner (Inferred).</summary>
    DuelCombatGain = 2578,
    /// <summary>Force at or above which a Jedi trainer discovers Force users.</summary>
    ForceDiscoveryMinForce = 2580,
    /// <summary>Lowest Force of a character that can teach.</summary>
    JediTeacherMinForce = 2581,
    /// <summary>Base days of the force discovery timer.</summary>
    ForceDiscoveryDays = 2582,
    /// <summary>Variance in days of the force discovery timer.</summary>
    ForceDiscoveryVariance = 2583,
    /// <summary>Base days of the escape timer.</summary>
    EscapeDays = 2584,
    /// <summary>Variance in days of the escape timer.</summary>
    EscapeVariance = 2585,
    /// <summary>Percent of the Force gap Luke gains when meeting Vader.</summary>
    LukeVaderForcePercent = 3072,
    /// <summary>Percent of the Force gap Luke gains when meeting Palpatine.</summary>
    LukePalpatineForcePercent = 3073,
    /// <summary>Percent of the Force gap Leia gains when meeting Vader.</summary>
    LeiaVaderForcePercent = 3074,
    /// <summary>Percent of the Force gap Leia gains when meeting Palpatine.</summary>
    LeiaPalpatineForcePercent = 3075,
    /// <summary>Leadership bonus (percent) of Empire characters while the Emperor is at Coruscant.</summary>
    EmperorLeadershipBonus = 3076,
    /// <summary>Luke is wounded by learning his heritage while his Force is below this.</summary>
    HeritageWoundMaxForce = 3077,
    /// <summary>Force below which Luke cannot take part in the final battle (Inferred).</summary>
    FinalBattleMinForce = 3078,
    /// <summary>Fixed part of the heritage wound (value = add + roll).</summary>
    HeritageWoundAdd = 3079,
    /// <summary>Size of the roll added to the heritage wound.</summary>
    HeritageWoundRoll = 3080,
    /// <summary>Force Luke gains from evading capture (Inferred).</summary>
    LukeEvasionForceGain = 3081,
    /// <summary>Force Leia gains from evading capture (Inferred).</summary>
    LeiaEvasionForceGain = 3082,
    /// <summary>Hyperdrive modifier (percent) of a mission while Han Solo resolves.</summary>
    HanHyperdriveModifier = 3083,
    /// <summary>Lowest Force Luke gains when meeting Vader.</summary>
    LukeVaderForceMinGain = 3084,
    /// <summary>Lowest Force Luke gains when meeting Palpatine.</summary>
    LukePalpatineForceMinGain = 3085,
    /// <summary>Lowest Force Leia gains when meeting Vader.</summary>
    LeiaVaderForceMinGain = 3086,
    /// <summary>Lowest Force Leia gains when meeting Palpatine.</summary>
    LeiaPalpatineForceMinGain = 3087,
    /// <summary>Offset added to the foil table key of a mission (Inferred).</summary>
    FoilKeyOffset = 3584,
    /// <summary>Lowest Force of a character a mission team can meet.</summary>
    ForceEncounterMinForce = 3586,
    /// <summary>Offset added to the Force detection of an encounter (Inferred).</summary>
    ForceDetectionOffset = 3587,
    /// <summary>Percent weight of the decoy table key (Inferred).</summary>
    DecoyKeyPercent = 3588,
    /// <summary>Percent weight of the foil table key (Inferred).</summary>
    FoilKeyPercent = 3589,
    /// <summary>Percent of a mine or refinery's capacity per cycle step.</summary>
    CycleCapacityPercent = 4096,
    /// <summary>Days of one fighter repair step with fast repair (Inferred).</summary>
    FighterFastRepairDays = 4608,
    /// <summary>Days of one fighter repair step without fast repair (Inferred).</summary>
    FighterRepairDays = 4609,
    /// <summary>Distance unit of travel time.</summary>
    TravelDistanceDivisor = 5120,
    /// <summary>Amount of the destroyed planet rim change (Inferred).</summary>
    DestroyedPlanetRimDelta = 5121,
    /// <summary>Bound of the destroyed planet rim change (Inferred).</summary>
    DestroyedPlanetRimLimit = 5122,
    /// <summary>Amount of the destroyed planet core change (Inferred).</summary>
    DestroyedPlanetCoreDelta = 5123,
    /// <summary>Bound of the destroyed planet core change (Inferred).</summary>
    DestroyedPlanetCoreLimit = 5124,
    /// <summary>Amount of the headquarters loss change (Inferred).</summary>
    HqLossDelta = 5127,
    /// <summary>Bound of the headquarters loss change (Inferred).</summary>
    HqLossLimit = 5128,
    /// <summary>Chance that the Alliance fleet starts at Yavin in setup (Inferred).</summary>
    AllianceFleetAtYavinChance = 5129,
    /// <summary>First key of the yavin units placed in setup.</summary>
    YavinUnitsFirstKey = 5130,
    /// <summary>Last key of the yavin units placed in setup.</summary>
    YavinUnitsLastKey = 5131,
    /// <summary>First key of the headquarters units placed in setup.</summary>
    HqUnitsFirstKey = 5132,
    /// <summary>Last key of the headquarters units placed in setup.</summary>
    HqUnitsLastKey = 5133,
    /// <summary>First key of the coruscant units placed in setup.</summary>
    CoruscantUnitsFirstKey = 5134,
    /// <summary>Last key of the coruscant units placed in setup.</summary>
    CoruscantUnitsLastKey = 5135,
    /// <summary>First key of the alliance fleet units placed in setup.</summary>
    AllianceFleetUnitsFirstKey = 5136,
    /// <summary>Last key of the alliance fleet units placed in setup.</summary>
    AllianceFleetUnitsLastKey = 5137,
    /// <summary>First key of the empire fleet units placed in setup.</summary>
    EmpireFleetUnitsFirstKey = 5138,
    /// <summary>Last key of the empire fleet units placed in setup.</summary>
    EmpireFleetUnitsLastKey = 5139,
    /// <summary>First key of the headquarters facilities placed in setup.</summary>
    HqFacilitiesFirstKey = 5140,
    /// <summary>Last key of the headquarters facilities placed in setup.</summary>
    HqFacilitiesLastKey = 5141,
    /// <summary>First key of the coruscant facilities placed in setup.</summary>
    CoruscantFacilitiesFirstKey = 5142,
    /// <summary>Last key of the coruscant facilities placed in setup.</summary>
    CoruscantFacilitiesLastKey = 5143,
    /// <summary>Divisor of the battle result in its support effect (Inferred).</summary>
    BattleSupportDivisor = 5152,
    /// <summary>Divisor of a character's leadership in uprising effects (Inferred).</summary>
    UprisingLeadershipDivisor = 6144,
    /// <summary>Support change of an incite uprising mission (Inferred).</summary>
    InciteSupportDelta = 6145,
    /// <summary>Base days of the dagobah timer.</summary>
    DagobahDays = 6146,
    /// <summary>Variance in days of the dagobah timer.</summary>
    DagobahVariance = 6147,
    /// <summary>Base days of the bounty hunters timer.</summary>
    BountyHuntersDays = 6148,
    /// <summary>Variance in days of the bounty hunters timer.</summary>
    BountyHuntersVariance = 6149,
    /// <summary>Chance that bounty hunters are sent after Han.</summary>
    BountyHuntersChance = 6150,
    /// <summary>Luke wins the final battle at or above this Force.</summary>
    FinalBattleWinForce = 6151,
    /// <summary>Fixed part of the final battle wound (value = add + roll).</summary>
    FinalBattleWoundAdd = 6152,
    /// <summary>Size of the roll added to the final battle wound.</summary>
    FinalBattleWoundRoll = 6153,
    /// <summary>Divisor of the espionage skill in the palace rescue (Inferred).</summary>
    PalaceEspionageDivisor = 6154,
    /// <summary>Divisor of the combat skill in the palace rescue (Inferred).</summary>
    PalaceCombatDivisor = 6155,
    /// <summary>Skill gain after a successful diplomacy mission (Inferred).</summary>
    DiplomacySkillGain = 6156,
    /// <summary>Skill gain after a successful espionage mission (Inferred).</summary>
    EspionageSkillGain = 6157,
    /// <summary>Skill gain after a successful research mission (Inferred).</summary>
    ResearchSkillGain = 6158,
    /// <summary>Skill gain after a successful recruitment mission (Inferred).</summary>
    RecruitmentSkillGain = 6159,
    /// <summary>Skill gain after a successful incite mission (Inferred).</summary>
    InciteSkillGain = 6160,
    /// <summary>Skill gain after a successful subdue mission (Inferred).</summary>
    SubdueSkillGain = 6161,
    /// <summary>Skill gain after a successful rescue mission (Inferred).</summary>
    RescueSkillGain = 6162,
    /// <summary>Skill gain after a successful abduction mission (Inferred).</summary>
    AbductionSkillGain = 6163,
    /// <summary>Skill gain after a successful assassination mission (Inferred).</summary>
    AssassinationSkillGain = 6164,
    /// <summary>Espionage skill gain after a successful sabotage mission (Inferred).</summary>
    SabotageEspionageGain = 6165,
    /// <summary>Combat skill gain after a successful sabotage mission (Inferred).</summary>
    SabotageCombatGain = 6166,
    /// <summary>Espionage skill gain after a successful death star sabotage mission (Inferred).</summary>
    DeathStarSabotageEspionageGain = 6167,
    /// <summary>Combat skill gain after a successful death star sabotage mission (Inferred).</summary>
    DeathStarSabotageCombatGain = 6168,
    /// <summary>Espionage skill gain after a successful han rescue mission (Inferred).</summary>
    HanRescueEspionageGain = 6169,
    /// <summary>Combat skill gain after a successful han rescue mission (Inferred).</summary>
    HanRescueCombatGain = 6170,
    /// <summary>Fixed part of the research points (value = add + roll).</summary>
    ResearchPointsAdd = 6171,
    /// <summary>Size of the roll added to the research points.</summary>
    ResearchPointsRoll = 6172,
    /// <summary>Highest Force gain in Jedi training, percent of the gap to the teacher.</summary>
    JediTrainingForcePercent = 6173,
    /// <summary>Force gain (percent) of a completed Dagobah training.</summary>
    DagobahForcePercent = 6174,
    /// <summary>Days per percent of Force gain of an interrupted Dagobah training.</summary>
    DagobahDaysPerPercent = 6175,
    /// <summary>Fixed part of the espionage reveal (value = add + roll).</summary>
    EspionageRevealAdd = 6176,
    /// <summary>Size of the roll added to the espionage reveal.</summary>
    EspionageRevealRoll = 6177,
    /// <summary>Fixed part of the coruscant reveal (value = add + roll).</summary>
    CoruscantRevealAdd = 6178,
    /// <summary>Size of the roll added to the coruscant reveal.</summary>
    CoruscantRevealRoll = 6179,
    /// <summary>Fixed part of the headquarters reveal (value = add + roll).</summary>
    HqRevealAdd = 6180,
    /// <summary>Size of the roll added to the headquarters reveal.</summary>
    HqRevealRoll = 6181,
    /// <summary>Fixed part of the diplomacy own support (value = add + roll).</summary>
    DiplomacyOwnSupportAdd = 6183,
    /// <summary>Size of the roll added to the diplomacy own support.</summary>
    DiplomacyOwnSupportRoll = 6184,
    /// <summary>Fixed part of the diplomacy neutral support (value = add + roll).</summary>
    DiplomacyNeutralSupportAdd = 6185,
    /// <summary>Size of the roll added to the diplomacy neutral support.</summary>
    DiplomacyNeutralSupportRoll = 6186,
    /// <summary>Fixed part of the subdue own support (value = add + roll).</summary>
    SubdueOwnSupportAdd = 6187,
    /// <summary>Size of the roll added to the subdue own support.</summary>
    SubdueOwnSupportRoll = 6188,
    /// <summary>Fixed part of the subdue neutral support (value = add + roll).</summary>
    SubdueNeutralSupportAdd = 6189,
    /// <summary>Size of the roll added to the subdue neutral support.</summary>
    SubdueNeutralSupportRoll = 6190,
    /// <summary>Days between maintenance enforcement checks (Inferred).</summary>
    MaintenanceEnforcementDays = 7168,
    /// <summary>Base days of the research timer.</summary>
    ResearchDays = 7169,
    /// <summary>Variance in days of the research timer.</summary>
    ResearchVariance = 7170,
    /// <summary>Divisor (and troop factor) of support effects near the Death Star.</summary>
    DeathStarSupportDivisor = 7680,
    /// <summary>Divisor of the support change near the Death Star (Inferred).</summary>
    DeathStarSupportChangeDivisor = 7681,
    /// <summary>Factor of garrison strength against an uprising (Inferred).</summary>
    UprisingGarrisonFactor = 7682,
    /// <summary>Planetary shields that block a bombardment.</summary>
    BombardShieldCount = 7683,
    /// <summary>Penalty per blockading ship (Inferred).</summary>
    BlockadeShipPenalty = 7684,
    /// <summary>Penalty per blockading fighter squadron (Inferred).</summary>
    BlockadeFighterPenalty = 7685,
    /// <summary>Penalty per ship against smuggling (Inferred).</summary>
    SmugglingShipPenalty = 7686,
    /// <summary>Penalty per fighter squadron against smuggling (Inferred).</summary>
    SmugglingFighterPenalty = 7687,
    /// <summary>Penalty per troop against smuggling (Inferred).</summary>
    SmugglingTroopPenalty = 7688,
    /// <summary>Support change applied to a system at low support (Inferred).</summary>
    LowSupportDelta = 7689,
    /// <summary>Support below which a system counts as low support (Inferred).</summary>
    LowSupportThreshold = 7690,
    /// <summary>Support change per garrison step (Inferred).</summary>
    GarrisonSupportDelta = 7691,
    /// <summary>Days between garrison support steps (Inferred).</summary>
    GarrisonSupportDays = 7692,
    /// <summary>Support change of a blockaded popular owner (Inferred).</summary>
    BlockadePopularDelta = 7693,
    /// <summary>Days between support steps of a blockaded popular owner (Inferred).</summary>
    BlockadePopularDays = 7694,
    /// <summary>Support change of a blockaded unpopular owner (Inferred).</summary>
    BlockadeUnpopularDelta = 7695,
    /// <summary>Days between support steps of a blockaded unpopular owner (Inferred).</summary>
    BlockadeUnpopularDays = 7696,
    /// <summary>Support change per step of an uprising (Inferred).</summary>
    UprisingSupportDelta = 7697,
    /// <summary>Days between support steps of an uprising (Inferred).</summary>
    UprisingSupportDays = 7698,
    /// <summary>Base days of the suppress timer.</summary>
    SuppressDays = 7699,
    /// <summary>Variance in days of the suppress timer.</summary>
    SuppressVariance = 7700,
    /// <summary>Base days of the uprising incident timer.</summary>
    UprisingIncidentDays = 7701,
    /// <summary>Variance in days of the uprising incident timer.</summary>
    UprisingIncidentVariance = 7702,
    /// <summary>Base days of the informant timer.</summary>
    InformantDays = 7703,
    /// <summary>Variance in days of the informant timer.</summary>
    InformantVariance = 7704,
    /// <summary>Support change when civilians are bombarded (Inferred).</summary>
    CivilianBombardSupportDelta = 7705,
    /// <summary>Fixed part of the uprising roll (value = add + roll).</summary>
    UprisingRollAdd = 7707,
    /// <summary>Size of the roll added to the uprising roll.</summary>
    UprisingRollRoll = 7708,
    /// <summary>Fixed part of the informant (value = add + roll).</summary>
    InformantAdd = 7709,
    /// <summary>Size of the roll added to the informant.</summary>
    InformantRoll = 7710,
    /// <summary>Lowest raw materials of a generated system (Inferred).</summary>
    RawMaterialsMin = 7711,
    /// <summary>Highest raw materials of a generated system (Inferred).</summary>
    RawMaterialsMax = 7712,
    /// <summary>Lowest energy of a generated system (Inferred).</summary>
    EnergyMin = 7713,
    /// <summary>Highest energy of a generated system (Inferred).</summary>
    EnergyMax = 7714,
    /// <summary>Factor of the resources lost in a resource event (Inferred).</summary>
    ResourceLossFactor = 7715,
    /// <summary>Chance of a disaster in a resource event (Inferred).</summary>
    DisasterChance = 7716,
    /// <summary>Base days of the disaster timer.</summary>
    DisasterDays = 7717,
    /// <summary>Variance in days of the disaster timer.</summary>
    DisasterVariance = 7718,
    /// <summary>Base days of the resource event timer.</summary>
    ResourceEventDays = 7719,
    /// <summary>Variance in days of the resource event timer.</summary>
    ResourceEventVariance = 7720,
    /// <summary>Fixed part of the core energy (value = add + roll).</summary>
    CoreEnergyAdd = 7721,
    /// <summary>Size of the roll added to the core energy.</summary>
    CoreEnergyRoll = 7722,
    /// <summary>Fixed part of the core raw materials (value = add + roll).</summary>
    CoreRawMaterialsAdd = 7723,
    /// <summary>Size of the roll added to the core raw materials.</summary>
    CoreRawMaterialsRoll = 7724,
    /// <summary>Fixed part of the rim energy (value = add + roll).</summary>
    RimEnergyAdd = 7725,
    /// <summary>First roll of the rim energy (value = add + two rolls) (Inferred).</summary>
    RimEnergyFirstRoll = 7726,
    /// <summary>Second roll of the rim energy (Inferred).</summary>
    RimEnergySecondRoll = 7727,
    /// <summary>Fixed part of the rim raw materials (value = add + roll).</summary>
    RimRawMaterialsAdd = 7728,
    /// <summary>Size of the roll added to the rim raw materials.</summary>
    RimRawMaterialsRoll = 7729,
    /// <summary>Chance that a core system is populated.</summary>
    CorePopulatedChance = 7730,
    /// <summary>Chance that a rim system is populated.</summary>
    RimPopulatedChance = 7731,
    /// <summary>Highest owner support at which smuggling happens.</summary>
    SmugglingMaxSupport = 7732,
    /// <summary>Smuggling rate below the middle support (Inferred).</summary>
    SmugglingLowRate = 7733,
    /// <summary>Owner support where the middle smuggling rate starts (Inferred).</summary>
    SmugglingMidSupport = 7734,
    /// <summary>Smuggling rate between the middle and high support (Inferred).</summary>
    SmugglingMidRate = 7735,
    /// <summary>Owner support where the high smuggling rate starts (Inferred).</summary>
    SmugglingHighSupport = 7736,
    /// <summary>Smuggling rate at high support (Inferred).</summary>
    SmugglingHighRate = 7737,
    /// <summary>Support share that gives a side support control.</summary>
    SupportControlShare = 7760,
    /// <summary>Support share below which a system needs a garrison.</summary>
    GarrisonSupportThreshold = 7761,
    /// <summary>Support per garrison troop (negative).</summary>
    GarrisonSupportPerTroop = 7762,
    /// <summary>Base of the production modifier (Inferred).</summary>
    ProductionModifierBase = 7763,
    /// <summary>Size of the roll for the starting support of a neutral core system.</summary>
    NeutralCoreSupportRoll = 7764,
    /// <summary>Size of the roll for the starting support of a rim system.</summary>
    RimSupportRoll = 7765,
    /// <summary>Factor of mine output in core systems (Inferred).</summary>
    CoreMineFactor = 7766,
    /// <summary>Factor of mine output in rim systems (Inferred).</summary>
    RimMineFactor = 7767,
}

/// <summary>SDPRTB row ids (one value per side).</summary>
public enum SideParam : uint
{
    /// <summary>Minor characters placed in a small galaxy.</summary>
    MinorCharactersSmall = 5120,
    /// <summary>Minor characters placed in a medium galaxy.</summary>
    MinorCharactersMedium = 5121,
    /// <summary>Minor characters placed in a large galaxy.</summary>
    MinorCharactersLarge = 5122,
    /// <summary>Amount of the rim bombard change (Inferred).</summary>
    RimBombardDelta = 5128,
    /// <summary>Bound of the rim bombard change (Inferred).</summary>
    RimBombardLimit = 5129,
    /// <summary>Amount of the core bombard change (Inferred).</summary>
    CoreBombardDelta = 5130,
    /// <summary>Bound of the core bombard change (Inferred).</summary>
    CoreBombardLimit = 5131,
    /// <summary>Limit of the battle wave support change (Inferred).</summary>
    BattleWaveLimit = 5136,
    /// <summary>Largest single battle wave support change (Inferred).</summary>
    BattleWaveMaxDelta = 5137,
    /// <summary>Base of the support change for the battle winner (Inferred).</summary>
    BattleWinnerBase = 5138,
    /// <summary>Scale of the support change for the battle winner (Inferred).</summary>
    BattleWinnerScale = 5139,
    /// <summary>Base of the support change for the battle loser (Inferred).</summary>
    BattleLoserBase = 5140,
    /// <summary>Scale of the support change for the battle loser (Inferred).</summary>
    BattleLoserScale = 5141,
    /// <summary>Amount of the owner change change (Inferred).</summary>
    OwnerChangeDelta = 5152,
    /// <summary>Bound of the owner change change (Inferred).</summary>
    OwnerChangeLimit = 5153,
    /// <summary>Amount of the coruscant owner change change (Inferred).</summary>
    CoruscantOwnerChangeDelta = 5154,
    /// <summary>Bound of the coruscant owner change change (Inferred).</summary>
    CoruscantOwnerChangeLimit = 5155,
    /// <summary>Starting unit budget (percent of free maintenance) in a small galaxy.</summary>
    StartingUnitBudgetSmall = 5168,
    /// <summary>Starting unit budget (percent of free maintenance) in a medium galaxy.</summary>
    StartingUnitBudgetMedium = 5169,
    /// <summary>Starting unit budget (percent of free maintenance) in a large galaxy.</summary>
    StartingUnitBudgetLarge = 5170,
    /// <summary>Amount of the military gained change (Inferred).</summary>
    MilitaryGainedDelta = 5184,
    /// <summary>Bound of the military gained change (Inferred).</summary>
    MilitaryGainedLimit = 5185,
    /// <summary>Amount of the military lost change (Inferred).</summary>
    MilitaryLostDelta = 5186,
    /// <summary>Bound of the military lost change (Inferred).</summary>
    MilitaryLostLimit = 5187,
    /// <summary>Amount of the military kept change (Inferred).</summary>
    MilitaryKeptDelta = 5188,
    /// <summary>Bound of the military kept change (Inferred).</summary>
    MilitaryKeptLimit = 5189,
    /// <summary>
    /// Share (percent) of core systems a side controls loyally at setup. Meaning in the original is unknown.
    /// </summary>
    SetupLoyalShare = 7680,
    /// <summary>Setup share (percent) paired with SetupLoyalShare. Meaning in the original is unknown.</summary>
    SetupDisloyalShare = 7681,
    /// <summary>Fixed part of the loyal support (value = add + roll).</summary>
    LoyalSupportAdd = 7682,
    /// <summary>Size of the roll added to the loyal support.</summary>
    LoyalSupportRoll = 7683,
    /// <summary>Fixed part of the disloyal support (value = add + roll).</summary>
    DisloyalSupportAdd = 7684,
    /// <summary>Size of the roll added to the disloyal support.</summary>
    DisloyalSupportRoll = 7685,
}
