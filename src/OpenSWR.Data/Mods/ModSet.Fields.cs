using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>Mod set part: base ids and the field tables of the record types.</summary>
sealed partial class ModSet
{
    /// <summary>
    /// See <see cref="ModLoader.BaseIds"/>: install records of the moddable SD files with their type and name.
    /// </summary>
    public static List<string> BaseIds(GameDefinitions d, IReadOnlyDictionary<int, string> text)
    {
        var lines = new List<string>();
        foreach ((string file, SdHeader _, List<SdRecord>? records) in d.SdFiles)
        {
            if (Types.FirstOrDefault(t => t.Files.Contains(file)) is { } type)
            {
                foreach (SdRecord r in records)
                {
                    string name = r.Common.StringModule == GameDefinitions.TextStraModule
                        ? text.GetValueOrDefault(r.Common.StringId, "")
                        : "";
                    lines.Add($"{FamilyNames.BaseId(r.Common.Ref)}\t{type.Name}\t{name}");
                }
            }
        }

        return lines;
    }

    static Dictionary<string, Dictionary<string, Field>> BuildFields()
    {
        static Dictionary<string, Field> Of(params (string Name,
            SdField Field)[] fields) => fields.ToDictionary(f => f.Name, f => new Field(f.Field));
        static IEnumerable<(string, SdField)> Unit() =>
            [("alliance", SdField.Alliance), ("empire", SdField.Empire),
            ("refinedMaterialCost", SdField.RefinedMaterialCost),
             ("maintenanceCost", SdField.MaintenanceCost), ("researchOrder", SdField.ResearchOrder),
             ("researchDifficulty", SdField.ResearchDifficulty)];
        static IEnumerable<(string, SdField)> Weapons() =>
        [
            .. WeaponTypes.Select(w => ($"fore.{w.Name}", w.Fore)),
            .. WeaponTypes.Select(w => ($"aft.{w.Name}", w.Aft)),
            .. WeaponTypes.Select(w => ($"port.{w.Name}", w.Port)),
            .. WeaponTypes.Select(w => ($"starboard.{w.Name}", w.Starboard)),
            .. WeaponTypes.Select(w => ($"range.{w.Name}", w.Range)),
            .. WeaponTypes.Select(w => ($"attackStrength.{w.Name}", w.Attack)),
        ];
        static IEnumerable<(string, SdField)> Craft() =>
            [.. Unit(), ("combatValue", SdField.CombatValue), ("detection", SdField.Detection),
            ("shieldStrength", SdField.ShieldStrength), ("speed", SdField.Speed),
             ("maneuverability", SdField.Maneuverability), ("hyperdrive", SdField.Hyperdrive),
             ("hyperdriveIfDamaged", SdField.HyperdriveIfDamaged),
             .. Weapons(), ("totalAttackStrength", SdField.TotalAttackStrength)];
        static IEnumerable<(string, SdField)> Skills() =>
        [
            ("diplomacy.base", SdField.DiplomacyBase), ("diplomacy.variance", SdField.DiplomacyVariance),
            ("espionage.base", SdField.EspionageBase), ("espionage.variance", SdField.EspionageVariance),
            ("shipDesign.base", SdField.ShipDesignBase), ("shipDesign.variance", SdField.ShipDesignVariance),
            ("troopTraining.base", SdField.TroopTrainingBase),
            ("troopTraining.variance", SdField.TroopTrainingVariance),
            ("facilityDesign.base", SdField.FacilityDesignBase),
            ("facilityDesign.variance", SdField.FacilityDesignVariance),
            ("combat.base", SdField.CombatBase), ("combat.variance", SdField.CombatVariance),
            ("leadership.base", SdField.LeadershipBase), ("leadership.variance", SdField.LeadershipVariance),
            ("loyalty.base", SdField.LoyaltyBase), ("loyalty.variance", SdField.LoyaltyVariance),
        ];
        Dictionary<string, Field> character = Of([("alliance", SdField.Alliance), ("empire", SdField.Empire),
            ("unknown1", SdField.CharacterUnk20), ("maintenanceCost", SdField.CharacterMaintenanceCost),
            ("unknown2", SdField.CharacterUnk28), ("unknown3", SdField.CharacterUnk2C), .. Skills(),
            ("jediProbability", SdField.JediProbability), ("isKnownJedi", SdField.IsKnownJedi),
            ("jediLevel.base", SdField.JediLevelBase),
            ("jediLevel.variance", SdField.JediLevelVariance), ("canBeAdmiral", SdField.CanBeAdmiral),
            ("canBeCommander", SdField.CanBeCommander),
            ("canBeGeneral", SdField.CanBeGeneral), ("isUnableToBetray", SdField.IsUnableToBetray),
            ("isJediTrainer", SdField.IsJediTrainer)]);
        Dictionary<string, Field> producer = Of([.. Unit(), ("bombardmentDefense", SdField.FacilityBombardmentDefense),
            ("processingRate", SdField.ProcessingRate)]);
        return new()
        {
            ["SECTORSD"] = new()
            {
                ["group"] = new(SdField.SectorGroup),
                ["galaxySize"] = new(SdField.SectorGalaxySize),
                ["x"] = new(SdField.SectorX, U16: true),
                ["y"] = new(SdField.SectorY, U16: true),
            },
            ["SYSTEMSD"] = new()
            {
                ["sector"] = new(SdField.SystemSector, Ref: true),
                ["systemPicture"] = new(SdField.SystemPicture),
                ["unknown1"] = new(SdField.SystemUnk20),
                ["x"] = new(SdField.SystemX, U16: true),
                ["y"] = new(SdField.SystemY, U16: true),
                ["unknown2"] = new(SdField.SystemUnk28),
            },
            ["CAPSHPSD"] = Of([.. Craft(), ("hull", SdField.Hull), ("tractorBeamPower", SdField.TractorBeamPower),
                ("tractorBeamRange", SdField.TractorBeamRange),
                ("gravityWell", SdField.GravityWell), ("interdictionStrength", SdField.InterdictionStrength),
                ("bombardment", SdField.Bombardment),
                ("damageControl", SdField.DamageControl), ("weaponRechargeRate", SdField.WeaponRechargeRate),
                ("shieldRechargeRate", SdField.ShieldRechargeRate),
                ("fighterCapacity", SdField.FighterCapacity), ("troopCapacity", SdField.TroopCapacity),
                ("unknown1", SdField.CapitalShipUnkC4)]),
            ["FIGHTSD"] = Of([.. Craft(), ("torpedoes", SdField.Torpedoes), ("torpedoRange", SdField.TorpedoRange),
                ("squadronSize", SdField.SquadronSize),
                ("bombardment", SdField.FighterBombardment)]),
            ["TROOPSD"] = Of([.. Unit(), ("combatValue", SdField.CombatValue), ("detection", SdField.Detection),
                ("bombardmentDefense", SdField.TroopBombardmentDefense),
                ("attackStrength", SdField.TroopAttackStrength), ("defenseStrength", SdField.TroopDefenseStrength)]),
            ["ALLFACSD"] = Of([.. Unit(), ("bombardmentDefense", SdField.FacilityBombardmentDefense)]),
            ["MANFACSD"] = producer,
            ["PROFACSD"] = producer,
            ["DEFFACSD"] = Of([.. Unit(), ("bombardmentDefense", SdField.FacilityBombardmentDefense),
                ("attackStrength", SdField.DefenseAttackStrength),
                ("shieldStrength", SdField.DefenseShieldStrength)]),
            ["MJCHARSD"] = character,
            ["MNCHARSD"] = character,
            ["SPECFCSD"] = Of([.. Unit(), .. Skills(), ("missionMask", SdField.SpecialForceMissionMask)]),
            ["MISSNSD"] = Of(("alliance", SdField.Alliance), ("empire", SdField.Empire),
                ("specialForceMask", SdField.MissionSpecialForceMask)),
        };
    }
}
