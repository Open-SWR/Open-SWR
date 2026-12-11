namespace OpenSWR.Data.Dat;

/// <summary>
/// Named fields of the unit and facility records read through <see cref="SdRecord"/> (the value is the field's record
/// offset). One offset can hold different fields in different files; each name says which records it belongs to. Names
/// marked Inferred follow their use: meaning in the original is unknown.
/// </summary>
public enum SdField
{
    // Every unit, facility, character and special force.
    /// <summary>Nonzero when the Alliance can build or use the record.</summary>
    Alliance = 24,
    /// <summary>Nonzero when the Empire can build or use the record.</summary>
    Empire = 28,
    /// <summary>Refined material cost to build.</summary>
    RefinedMaterialCost = 32,
    /// <summary>Maintenance points the unit or facility uses.</summary>
    MaintenanceCost = 36,
    /// <summary>Research level that unlocks the record.</summary>
    ResearchOrder = 40,
    /// <summary>Research cost of the next level (exact use Inferred).</summary>
    ResearchDifficulty = 44,

    // Capital ships, fighters and troops.
    /// <summary>Combat value (Inferred): what a destroyed unit adds to its side's battle losses.</summary>
    CombatValue = 48,
    /// <summary>Detection (Inferred): the unit's strength in mission encounters.</summary>
    Detection = 52,

    // Capital ships and fighters.
    /// <summary>Shield strength.</summary>
    ShieldStrength = 56,
    /// <summary>Sublight speed (Inferred).</summary>
    Speed = 60,
    /// <summary>Maneuverability.</summary>
    Maneuverability = 64,
    /// <summary>Hyperdrive rating.</summary>
    Hyperdrive = 68,
    /// <summary>Backup hyperdrive rating.</summary>
    HyperdriveIfDamaged = 72,
    /// <summary>Fore turbolaser attack strength.</summary>
    ForeTurbolaser = 76,
    /// <summary>Fore ion cannon attack strength.</summary>
    ForeIonCannon = 80,
    /// <summary>Fore laser cannon attack strength.</summary>
    ForeLaserCannon = 84,
    /// <summary>Aft turbolaser attack strength.</summary>
    AftTurbolaser = 88,
    /// <summary>Aft ion cannon attack strength.</summary>
    AftIonCannon = 92,
    /// <summary>Aft laser cannon attack strength.</summary>
    AftLaserCannon = 96,
    /// <summary>Port turbolaser attack strength.</summary>
    PortTurbolaser = 100,
    /// <summary>Port ion cannon attack strength.</summary>
    PortIonCannon = 104,
    /// <summary>Port laser cannon attack strength.</summary>
    PortLaserCannon = 108,
    /// <summary>Starboard turbolaser attack strength.</summary>
    StarboardTurbolaser = 112,
    /// <summary>Starboard ion cannon attack strength.</summary>
    StarboardIonCannon = 116,
    /// <summary>Starboard laser cannon attack strength.</summary>
    StarboardLaserCannon = 120,
    /// <summary>Turbolaser range.</summary>
    TurbolaserRange = 124,
    /// <summary>Ion cannon range.</summary>
    IonCannonRange = 128,
    /// <summary>Laser cannon range.</summary>
    LaserCannonRange = 132,
    /// <summary>Turbolaser attack strength: the sum of its four arcs in the shipped data.</summary>
    TurbolaserAttackStrength = 136,
    /// <summary>Ion cannon attack strength: the sum of its four arcs in the shipped data.</summary>
    IonCannonAttackStrength = 140,
    /// <summary>Laser cannon attack strength: the sum of its four arcs in the shipped data.</summary>
    LaserCannonAttackStrength = 144,
    /// <summary>The sum of the three attack strengths in the shipped data.</summary>
    TotalAttackStrength = 148,

    // Capital ships.
    /// <summary>Hull strength.</summary>
    Hull = 152,
    /// <summary>Tractor beam power.</summary>
    TractorBeamPower = 156,
    /// <summary>Tractor beam range.</summary>
    TractorBeamRange = 160,
    /// <summary>Gravity well (Inferred): nonzero on interdictors.</summary>
    GravityWell = 164,
    /// <summary>Interdiction strength: nonzero on interdictors (Inferred).</summary>
    InterdictionStrength = 168,
    /// <summary>Bombardment strength against planets.</summary>
    Bombardment = 172,
    /// <summary>Damage control rating.</summary>
    DamageControl = 176,
    /// <summary>Weapon recharge rate.</summary>
    WeaponRechargeRate = 180,
    /// <summary>Shield recharge rate.</summary>
    ShieldRechargeRate = 184,
    /// <summary>Fighter squadrons carried.</summary>
    FighterCapacity = 188,
    /// <summary>Troop regiments carried.</summary>
    TroopCapacity = 192,
    /// <summary>Always 0 in the shipped data; meaning in the original is unknown.</summary>
    CapitalShipUnkC4 = 196,

    // Fighters.
    /// <summary>Torpedoes per fighter (Inferred).</summary>
    Torpedoes = 152,
    /// <summary>Torpedo range (Inferred).</summary>
    TorpedoRange = 156,
    /// <summary>Fighters in one squadron.</summary>
    SquadronSize = 160,
    /// <summary>Bombardment strength of a fighter squadron.</summary>
    FighterBombardment = 164,

    // Troops.
    /// <summary>Defence of a troop regiment against bombardment.</summary>
    TroopBombardmentDefense = 56,
    /// <summary>Attack strength of a troop regiment.</summary>
    TroopAttackStrength = 60,
    /// <summary>Defence strength of a troop regiment.</summary>
    TroopDefenseStrength = 64,

    // Facilities.
    /// <summary>Defence of a facility against bombardment.</summary>
    FacilityBombardmentDefense = 48,
    /// <summary>Manufacturing and processing facilities.</summary>
    ProcessingRate = 52,
    /// <summary>Defence facilities: the attack strength of a planetary battery or ion cannon.</summary>
    DefenseAttackStrength = 52,
    /// <summary>Defence facilities: the shield strength of a shield generator.</summary>
    DefenseShieldStrength = 56,

    // Sectors; X and Y are u16.
    /// <summary>Sector group: 1 for the core, the rim otherwise.</summary>
    SectorGroup = 24,
    /// <summary>Smallest galaxy size that includes the sector.</summary>
    SectorGalaxySize = 28,
    /// <summary>Map X of the sector.</summary>
    SectorX = 32,
    /// <summary>Map Y of the sector.</summary>
    SectorY = 34,

    // Systems; X and Y are u16.
    /// <summary>The Index of the system's sector.</summary>
    SystemSector = 24,
    /// <summary>Picture number of the system.</summary>
    SystemPicture = 28,
    /// <summary>Always 1; meaning in the original is unknown.</summary>
    SystemUnk20 = 32,
    /// <summary>Map X of the system.</summary>
    SystemX = 36,
    /// <summary>Map Y of the system.</summary>
    SystemY = 38,
    /// <summary>Always 0; meaning in the original is unknown.</summary>
    SystemUnk28 = 40,

    // Characters and special forces: skill base and variance.
    /// <summary>Diplomacy skill base.</summary>
    DiplomacyBase = 48,
    /// <summary>Diplomacy skill variance.</summary>
    DiplomacyVariance = 52,
    /// <summary>Espionage skill base.</summary>
    EspionageBase = 56,
    /// <summary>Espionage skill variance.</summary>
    EspionageVariance = 60,
    /// <summary>Ship design skill base.</summary>
    ShipDesignBase = 64,
    /// <summary>Ship design skill variance.</summary>
    ShipDesignVariance = 68,
    /// <summary>Troop training skill base.</summary>
    TroopTrainingBase = 72,
    /// <summary>Troop training skill variance.</summary>
    TroopTrainingVariance = 76,
    /// <summary>Facility design skill base.</summary>
    FacilityDesignBase = 80,
    /// <summary>Facility design skill variance.</summary>
    FacilityDesignVariance = 84,
    /// <summary>Combat skill base.</summary>
    CombatBase = 88,
    /// <summary>Combat skill variance.</summary>
    CombatVariance = 92,
    /// <summary>Leadership skill base.</summary>
    LeadershipBase = 96,
    /// <summary>Leadership skill variance.</summary>
    LeadershipVariance = 100,
    /// <summary>Loyalty skill base.</summary>
    LoyaltyBase = 104,
    /// <summary>Loyalty skill variance.</summary>
    LoyaltyVariance = 108,

    // Characters.
    /// <summary>Unknown character field: always 0; meaning in the original is unknown.</summary>
    CharacterUnk20 = 32,
    /// <summary>
    /// Maintenance cost, named by its place: the field where other units keep it. Meaning in the original is unknown.
    /// </summary>
    CharacterMaintenanceCost = 36,
    /// <summary>Unknown character field: always 0; meaning in the original is unknown.</summary>
    CharacterUnk28 = 40,
    /// <summary>Unknown character field: always 0; meaning in the original is unknown.</summary>
    CharacterUnk2C = 44,
    /// <summary>Percent chance of Force potential, rolled once at placement.</summary>
    JediProbability = 112,
    /// <summary>Nonzero when the character is a known Force user at placement.</summary>
    IsKnownJedi = 116,
    /// <summary>Force rank base.</summary>
    JediLevelBase = 120,
    /// <summary>Force rank variance.</summary>
    JediLevelVariance = 124,
    /// <summary>Nonzero when the character can be an admiral.</summary>
    CanBeAdmiral = 128,
    /// <summary>Nonzero when the character can be a commander.</summary>
    CanBeCommander = 132,
    /// <summary>Nonzero when the character can be a general.</summary>
    CanBeGeneral = 136,
    /// <summary>Nonzero when the character never betrays its side.</summary>
    IsUnableToBetray = 140,
    /// <summary>Nonzero when the character can train Force users.</summary>
    IsJediTrainer = 144,

    // Special forces.
    /// <summary>Identifies the special force type: one distinct number per force.</summary>
    SpecialForceMissionMask = 112,

    // Missions.
    /// <summary>The special force types that can do the mission, combined into one number.</summary>
    MissionSpecialForceMask = 32,
}

/// <summary>Access to SD record fields by their SdField name.</summary>
public static class SdFields
{
    /// <summary>The value of a field; the record must have it.</summary>
    public static int Get(this SdRecord r, SdField field) => (int)r.U32At((int)field);

    /// <summary>Whether the record is long enough to hold the field.</summary>
    public static bool Has(this SdRecord r, SdField field) => ((int)field - SdFile.CommonSize) / 4 < r.Body.Length;

    /// <summary>
    /// The value of a field, 0 when the record is shorter (fighter and Death Star records are shorter than ships').
    /// </summary>
    public static int GetOrZero(this SdRecord r, SdField field) => r.Has(field) ? r.Get(field) : 0;
}
