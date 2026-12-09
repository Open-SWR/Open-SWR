using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>
/// Checks a definition set against what the game code assumes: a set that passes keeps every mechanic the game code
/// uses defined. Mods change data, not rules: a mod that needs another rule is refused here, never patched in the sim.
/// The install's own definitions pass (tested).
/// </summary>
public static class ModValidator
{
    /// <summary>
    /// SdRefs in moddable SD files that the game code names directly: they must exist (stats may change).
    /// The HQ type 536870913 is the record behind the fixed HQ object 536870917 (setup FACLHQTB).
    /// </summary>
    public static readonly HashSet<uint> Protected =
    [
        Refs.AllianceFleetRegiment, Refs.AllianceArmy, Refs.SullustanRegiment, Refs.WookieeRegiment,
        Refs.MonCalamariRegiment, Refs.Stormtroopers, Refs.ImperialFleetRegiment, Refs.EmpireArmy,
        Refs.WarDroidRegiment, Refs.DarkTrooperRegiment,
        Refs.CC7700Frigate, Refs.ImmobilizerCruiser, Refs.HeadquartersType, Refs.DeathStarShieldType, Refs.Mine,
        Refs.Refinery,
        Refs.Mothma, Refs.Leia, Refs.Luke, Refs.Han, Refs.Palpatine, Refs.Vader,
        Refs.Wedge, Refs.Chewbacca, Refs.Dodonna, Refs.Jerjerrod, Refs.Ozzel, Refs.Piett, Refs.Veers, Refs.Needa,
        Refs.Guerrillas, Refs.Infiltrators, Refs.LongprobeRecon, Refs.BothanSpies, Refs.ProbeDroids,
        Refs.EspionageDroids, Refs.ImperialCommandos, Refs.NoghriCommandos, Refs.BountyHunter,
        Refs.Coruscant, Refs.Yavin,
    ];

    /// <summary>
    /// Characters placed by fixed setup rules and the side they must belong to (1 Alliance, 2 Empire).
    /// </summary>
    static readonly (uint Ref, int Side)[] FixedCharacters =
    [
        (Refs.Mothma, 1), (Refs.Leia, 1), (Refs.Luke, 1), (Refs.Han, 1), (Refs.Wedge, 1), (Refs.Chewbacca, 1),
        (Refs.Dodonna, 1),
        (Refs.Palpatine, 2), (Refs.Vader, 2), (Refs.Jerjerrod, 2), (Refs.Ozzel, 2), (Refs.Piett, 2), (Refs.Veers, 2),
        (Refs.Needa, 2),
    ];

    /// <summary>Families with an object class, per moddable SD file.</summary>
    static readonly Dictionary<string, uint[]> Registered = new()
    {
        ["TROOPSD"] = [Families.Troop],
        ["CAPSHPSD"] = [Families.CapitalShip, Families.DeathStar],
        ["FIGHTSD"] = [Families.Fighter],
        ["ALLFACSD"] = [Families.Headquarters],
        ["DEFFACSD"] = [Families.IonCannon, Families.Gun, Families.PlanetaryShield, Families.DeathStarShield],
        ["MANFACSD"] = [Families.Shipyard, Families.TrainingFacility, Families.ConstructionYard],
        ["PROFACSD"] = [Families.Mine, Families.Refinery],
        ["MJCHARSD"] = [Families.MajorCharacter, Families.Leia, Families.Luke, Families.Han, Families.Palpatine,
            Families.Vader],
        ["MNCHARSD"] = [Families.MinorCharacter],
        ["SPECFCSD"] = [Families.SpecialForce],
        ["SECTORSD"] = [Families.Sector],
        ["SYSTEMSD"] = [Families.CoreSystem, Families.RimSystem],
    };

    /// <summary>
    /// The producer pair a buildable record of the file may name; (0, 0) = not buildable is always allowed.
    /// </summary>
    static readonly Dictionary<string, (uint, uint)> Producer = new()
    {
        ["TROOPSD"] = (Families.TrainingFacility, Families.ConstructionYard),
        ["SPECFCSD"] = (Families.TrainingFacility, Families.ConstructionYard),
        ["CAPSHPSD"] = (Families.Shipyard, Families.TrainingFacility),
        ["FIGHTSD"] = (Families.Shipyard, Families.TrainingFacility),
        ["ALLFACSD"] = (Families.ConstructionYard, Families.ManufacturingEnd),
        ["DEFFACSD"] = (Families.ConstructionYard, Families.ManufacturingEnd),
        ["MANFACSD"] = (Families.ConstructionYard, Families.ManufacturingEnd),
        ["PROFACSD"] = (Families.ConstructionYard, Families.ManufacturingEnd),
    };

    /// <summary>The side whose units a seed table places: its items must be available to that side.</summary>
    static readonly Dictionary<string, int> SeedSide = new()
    {
        ["CMUNALTB"] = 1,
        ["CMUNYVTB"] = 1,
        ["CMUNHQTB"] = 1,
        ["CMUNAFTB"] = 1,
        ["FACLHQTB"] = 1,
        ["CMUNEMTB"] = 2,
        ["CMUNCRTB"] = 2,
        ["CMUNEFTB"] = 2,
        ["FACLCRTB"] = 2,
    };

    /// <param name="d">The install definitions with the enabled mods applied.</param>
    /// <param name="origins">Where a record (its <see cref="FamilyNames.BaseId"/>) or table (name) was last changed;
    /// absent = the install.</param>
    public static List<string> Validate(GameDefinitions d, IReadOnlyDictionary<string, string>? origins = null)
    {
        var errors = new List<string>();
        string At(uint sdRef) => origins?.GetValueOrDefault(FamilyNames.BaseId(sdRef)) ?? FamilyNames.BaseId(sdRef);
        string Tb(string name) => origins?.GetValueOrDefault(name) ?? $"install {name}";
        void Err(uint sdRef, string field, string message) => errors.Add($"{At(sdRef)}: {field}: {message}");

        // Index unique per file, family registered and inside the file's range.
        foreach ((string file, SdHeader header, List<SdRecord>? records) in d.SdFiles)
        {
            if (!Registered.TryGetValue(file, out uint[]? families))
            {
                continue;
            }

            foreach (IGrouping<uint, SdRecord> g in records.GroupBy(r => r.Common.Index).Where(g => g.Count() > 1))
            {
                Err(g.First().Common.Ref, "index", $"Index {g.Key} used {g.Count()} times in {file}.");
            }

            foreach (SdRecord r in records)
            {
                if (!families.Contains(r.Common.Family))
                {
                    Err(r.Common.Ref, "family",
                        $"{FamilyNames.Name(r.Common.Family)} has no object class in {file} (allowed: {string.Join(", ", families.Select(FamilyNames.Name))}).");
                }
            }
        }

        // Fixed references: records the game code names directly.
        foreach (uint p in Protected)
        {
            if (d.Resolve(p) is not { } r || r.Common.Family != new SdRef(p).Family)
            {
                errors.Add($"{FamilyNames.BaseId(p)}: missing: the game code refers to this record directly.");
            }
        }

        foreach ((uint p, int side) in FixedCharacters)
        {
            if (d.MajorCharacters.Concat(d.MinorCharacters).FirstOrDefault(c => c.Common.Ref == p) is { } c
                && (side == 1 ? (c.Alliance == 0 || c.Empire != 0) : (c.Empire == 0 || c.Alliance != 0)))
            {
                Err(p, side == 1 ? "alliance" : "empire",
                    $"placed by a fixed setup rule for the {(side == 1 ? "Alliance" : "Empire")}: keep alliance = {(side == 1 ? 1 : 0)}, empire = {(side == 1 ? 0 : 1)}.");
            }
        }

        Galaxy(d, errors, Err);
        Units(d, errors, Err);
        Tables(d, errors, Tb);
        return errors;
    }

    static void Galaxy(GameDefinitions d, List<string> errors, Action<uint, string, string> err)
    {
        var sectors = new Dictionary<uint, SectorRecord>();
        foreach (SectorRecord s in d.Sectors)
        {
            sectors.TryAdd(s.Common.Index, s);
            if (s.Group is < 1 or > 3)
            {
                err(s.Common.Ref, "group", "1 (core) or 2 / 3 (rim).");
            }

            if (s.GalaxySize is < 1 or > 3)
            {
                err(s.Common.Ref, "galaxySize",
                "1, 2 or 3 (the smallest galaxy size that has the sector).");
            }

            if (s.X >= 1024 || s.Y >= 1024)
            {
                err(s.Common.Ref, "x / y", "below 1024 (galaxy map).");
            }
        }
        // At most 200 systems, Index 100-299 (the setup distance table).
        if (d.Systems.Count > 200)
        {
            errors.Add($"SYSTEMSD: {d.Systems.Count} systems, at most 200.");
        }

        foreach (SystemRecord s in d.Systems)
        {
            uint r = s.Common.Ref;
            if (s.Common.Index is < 100 or > 299)
            {
                err(r, "index", "system Index must be 100–299.");
            }

            if (!sectors.TryGetValue(s.SectorIndex, out SectorRecord? sector))
            {
                err(r, "sector",
                $"no sector with Index {s.SectorIndex}.");
                continue;
            }
            if ((sector.Group == 1) != (s.Common.Family == Families.CoreSystem))
            {
                err(r, "sector",
                    $"family {FamilyNames.Name(s.Common.Family)} in a sector of group {sector.Group}: group 1 sectors hold core systems (coreSystem) only, groups 2 / 3 rim systems (rimSystem) only.");
            }

            if (s.X >= 1024 || s.Y >= 1024)
            {
                err(r, "x / y", "below 1024 (galaxy map).");
            }
            // Sector window: a system lies in its sector's box of 1024/13 x 1024/10 units from the sector's x / y.
            if (s.X < sector.X || s.Y < sector.Y || (s.X - sector.X) * 13 >= 1024 || (s.Y - sector.Y) * 10 >= 1024)
            {
                err(r, "x / y",
                    $"({s.X}, {s.Y}) must lie in its sector's box: x {sector.X}–{sector.X + 78}, y {sector.Y}–{sector.Y + 102}.");
            }

            if (s.Picture is < 1 or > 200)
            {
                err(r, "systemPicture", "1–200 (one of the install's system pictures).");
            }
        }
        // The AI's and the advisor's sector records hold 10 system records: an 11th system would never be seen.
        foreach (IGrouping<uint, SystemRecord> g in d.Systems.Where(s => sectors.ContainsKey(s.SectorIndex))
            .GroupBy(s => s.SectorIndex)
            .Where(g => g.Count() > 10))
        {
            err(sectors[g.Key].Common.Ref, "systems",
                $"{g.Count()} systems in this sector, at most 10 (the computer player's sector records hold 10).");
        }

        foreach (uint must in new[] { Refs.Coruscant, Refs.Yavin })
        {
            if (d.Systems.FirstOrDefault(s => s.Common.Ref == must) is { } s
                && sectors.TryGetValue(s.SectorIndex, out SectorRecord? sec) && sec.GalaxySize != 1)
            {
                err(must, "sector", "its sector must have galaxySize 1 (the system exists in every galaxy size).");
            }
        }

        // Timer bases and divisors: a base below 1 puts a timer back in the queue already due (the day never ends) and
        // a zero divisor throws on the first use; a negative variance is nonsense. The limits are this project's
        // checks, not the game's.
        foreach ((GeneralParam id, int min) in GeneralMinimums)
        {
            foreach (ParamTableEntry g in d.GeneralParams.Where(g => g.ParamId == (uint)id))
            {
                // Column 0 is not a settings column.
                for (int col = 1; col < g.Values.Length; col++)
                {
                    if (g.Values[col] < min)
                    {
                        errors.Add(
                        $"general parameter {ParamIds.Name<GeneralParam>((uint)id)}, column {col}: {g.Values[col]} must be at least {min}.");
                    }
                }
            }
        }

        foreach ((GeneralParam id, int max) in GeneralMaximums)
        {
            foreach (ParamTableEntry g in d.GeneralParams.Where(g => g.ParamId == (uint)id))
            {
                for (int col = 1; col < g.Values.Length; col++)
                {
                    if (g.Values[col] > max)
                    {
                        errors.Add(
                        $"general parameter {ParamIds.Name<GeneralParam>((uint)id)}, column {col}: {g.Values[col]} must be at most {max}.");
                    }
                }
            }
        }
        // Setup steps 11 and 21 per galaxy size and settings column (columns 1-7 = side x difficulty, head to head).
        var side = d.SideParams.GroupBy(p => p.ParamId).ToDictionary(g => g.Key, g => g.First().Values);
        int S(SideParam id, int column, int s) => side.TryGetValue((uint)id, out int[]? v) ? v[2 * column + s - 1] : 0;
        var minors = d.MinorCharacters.Where(c => c.Common.Family == Families.MinorCharacter).ToList();
        for (int size = 1; size <= 3; size++)
        {
            var placed = d.Systems
                .Where(s => sectors.TryGetValue(s.SectorIndex, out SectorRecord? sec) && sec.GalaxySize <= size)
                .ToList();
            int n = placed.Count(s => sectors[s.SectorIndex].Group == 1), rim = placed.Count - n;
            if (rim < 2)
            {
                errors.Add(
                $"galaxy size {size}: {rim} rim systems; setup needs the Alliance base (base:rimSystem:289) and at least one more (the headquarters draw).");
            }

            if (n < 1)
            {
                continue;
            }

            for (int column = 1; column <= 7; column++)
            {
                // Step 11 quotas: a, b (Alliance), c, d (Empire) = pct(N, loyal / disloyal share); the capital takes
                // one of c.
                int a = n * S(SideParam.SetupLoyalShare, column, 1) / 100;
                int b = n * S(SideParam.SetupDisloyalShare, column, 1) / 100;
                int c = n * S(SideParam.SetupLoyalShare, column, 2) / 100;
                int e = n * S(SideParam.SetupDisloyalShare, column, 2) / 100;
                if (c < 1)
                {
                    errors.Add(
                    $"galaxy size {size}, settings column {column}: {n} core systems give the Empire a quota of {c}; the Empire capital (base:coreSystem:265) needs 1 (how setup handles a quota of 0 is not known).");
                }

                if (a + b + c
                    + e > n)
                {
                    errors.Add(
                    $"galaxy size {size}, settings column {column}: control quotas {a} + {b} + {c} + {e} exceed the {n} core systems (step 11).");
                }

                foreach (int s in new[] { 1, 2 })
                {
                    int want = S(SideParam.MinorCharactersSmall + (uint)size - 1, column, s);
                    int free = minors.Count(m => (s == 1 ? m.Alliance != 0 && m.Empire == 0
                        : m.Empire != 0 && m.Alliance == 0) && !FixedCharacters.Any(f => f.Ref == m.Common.Ref));
                    if (free < want)
                    {
                        errors.Add(
                        $"galaxy size {size}, settings column {column}: {(s == 1 ? "Alliance" : "Empire")} places {want} random minor characters but has {free} (how setup handles none left is not known).");
                    }
                }
            }
        }
    }

    static void Units(GameDefinitions d, List<string> errors, Action<uint, string, string> err)
    {
        foreach ((string file, SdHeader _, List<SdRecord>? records) in d.SdFiles)
        {
            if (!Producer.TryGetValue(file, out (uint, uint) pair))
            {
                continue;
            }

            foreach (SdRecord r in records)
            {
                uint p = r.Common.Ref;
                if ((r.Common.ProducerFamilyMin, r.Common.ProducerFamilyMax) is var got && got != (0u, 0u)
                    && got != pair)
                {
                    err(p, "producer",
                        $"{file} records are built by family {FamilyNames.Name(pair.Item1)} (\"{(pair.Item1 == Families.Shipyard ? "shipyard" : pair.Item1 == Families.TrainingFacility ? "training" : "construction")}\") or none.");
                }

                if (r.Get(SdField.Alliance) == 0 && r.Get(SdField.Empire) == 0)
                {
                    err(p, "alliance / empire",
                    "at least one side must have the unit.");
                }

                if (r.Get(SdField.ResearchDifficulty) > 100)
                {
                    err(p, "researchDifficulty", "0–100.");
                }
            }
        }
        // Per side and producer family, each research order >= 1 is used at most once among buildable records.
        var buildable = d.SdFiles.SelectMany(f => f.Records)
            .Where(r => r.Has(SdField.ResearchDifficulty) && r.Get(SdField.RefinedMaterialCost) != 0)
            .ToList();
        foreach (int side in new[] { 1, 2 })
        {
            foreach (uint f in new uint[] { Families.Shipyard, Families.TrainingFacility, Families.ConstructionYard })
            {
                foreach (IGrouping<int, SdRecord> g
                    in buildable.Where(r => r.Common.ProducerFamilyMin <= f && f < r.Common.ProducerFamilyMax
                    && r.Get(side == 1 ? SdField.Alliance : SdField.Empire) != 0 && r.Get(SdField.ResearchOrder) >= 1)
                             .GroupBy(r => r.Get(SdField.ResearchOrder)).Where(g => g.Count() > 1))
                {
                    err(g.Last().Common.Ref, "researchOrder",
                        $"order {g.Key} is used by {string.Join(", ", g.Select(r => FamilyNames.BaseId(r.Common.Ref)))} for the {(side == 1 ? "Alliance" : "Empire")} at producer {FamilyNames.Name(f)}; one record per order.");
                }
            }
        }

        foreach (CapitalShipRecord s in d.CapitalShips.Where(s => s.Hull == 0))
        {
            err(s.Common.Ref, "hull", "must be > 0.");
        }

        foreach (FighterRecord s in d.Fighters.Where(s => s.SquadronSize == 0))
        {
            err(s.Common.Ref, "squadronSize", "must be > 0.");
        }

        foreach (FacilityRecord f in d.Facilities.Where(f => f.ProcessingRate == 0))
        {
            err(f.Common.Ref, "processingRate",
            "must be > 0 (production cycle length).");
        }

        foreach (CharacterRecord c in d.MajorCharacters.Concat(d.MinorCharacters))
        {
            if ((c.Alliance != 0) == (c.Empire != 0))
            {
                err(c.Common.Ref, "alliance / empire",
                "a character belongs to exactly one side.");
            }

            if (c.JediProbability > 100)
            {
                err(c.Common.Ref, "jediProbability", "0–100.");
            }
        }
        List<SpecialForceRecord> forces = d.SpecialForces;
        foreach (SpecialForceRecord s in forces)
        {
            if (s.MissionMask == 0)
            {
                err(s.Common.Ref, "missionMask",
                "needs one bit of its own (missions open to it set that bit in their specialForceMask).");
            }

            foreach (SpecialForceRecord o
                in forces.Where(o => o != s && o.SharesMissions(s) && o.Common.Index < s.Common.Index))
            {
                err(s.Common.Ref, "missionMask",
                    $"{s.MissionMask} shares bits with {FamilyNames.BaseId(o.Common.Ref)} ({o.MissionMask}); each force needs its own bit.");
            }
        }
    }

    // Timer base (first Start argument) >= 1, variance >= 0, divisors >= 1.
    static readonly (GeneralParam Id, int Min)[] GeneralMinimums =
    [
        (GeneralParam.DagobahDays, 1),
        (GeneralParam.DagobahVariance, 0),
        (GeneralParam.BountyHuntersDays, 1),
        (GeneralParam.BountyHuntersVariance, 0),
        (GeneralParam.MaintenanceEnforcementDays, 1),
        (GeneralParam.ResearchDays, 1),
        (GeneralParam.ResearchVariance, 0),
        (GeneralParam.GarrisonSupportDays, 1),
        (GeneralParam.BlockadePopularDays, 1),
        (GeneralParam.UprisingSupportDays, 1),
        (GeneralParam.SuppressDays, 1),
        (GeneralParam.SuppressVariance, 0),
        (GeneralParam.UprisingIncidentDays, 1),
        (GeneralParam.UprisingIncidentVariance, 0),
        (GeneralParam.InformantDays, 1),
        (GeneralParam.InformantVariance, 0),
        (GeneralParam.DisasterDays, 1),
        (GeneralParam.DisasterVariance, 0),
        (GeneralParam.ResourceEventDays, 1),
        (GeneralParam.ResourceEventVariance, 0),
        (GeneralParam.ForceDiscoveryDays, 1),
        (GeneralParam.ForceDiscoveryVariance, 0),
        (GeneralParam.EscapeDays, 1),
        (GeneralParam.EscapeVariance, 0),
        (GeneralParam.TravelDistanceDivisor, 1),
        (GeneralParam.BattleSupportDivisor, 1),
        (GeneralParam.PalaceEspionageDivisor, 1),
        (GeneralParam.PalaceCombatDivisor, 1),
        (GeneralParam.AssaultFireDivisor, 1),
        (GeneralParam.DuelLeadershipDivisor, 1),
        (GeneralParam.DefenseLeadershipDivisor, 1),
        (GeneralParam.BombardLeadershipDivisor, 1),
        (GeneralParam.UprisingLeadershipDivisor, 1),
        (GeneralParam.DagobahDaysPerPercent, 1),
        (GeneralParam.DeathStarSupportDivisor, 1),
        (GeneralParam.DeathStarSupportChangeDivisor, 1),
    ];

    // Garrison support per troop is negative: the garrison count divides by its negation.
    static readonly (GeneralParam Id, int Max)[] GeneralMaximums = [(GeneralParam.GarrisonSupportPerTroop, -1)];

    static void Tables(GameDefinitions d, List<string> errors, Func<string, string> at)
    {
        foreach ((string name, List<TableEntry>? entries) in d.Tables)
        {
            for (int i = 1; i < entries.Count; i++)
            {
                if (entries[i].Key <= entries[i - 1]
                    .Key)
                { errors.Add($"{at(name)}: {name} entries[{i}].key: keys must ascend."); break; }
            }

            if (name is "SYFCCRTB" or "SYFCRMTB")
            {
                foreach (TableEntry e in entries.Where(e => e.Value != 0))
                {
                    if (d.Resolve((uint)e.Value) is null
                        || new SdRef((uint)e.Value).Family is < Families.Headquarters or >= Families.MajorCharacter)
                    {
                        errors.Add(
                            $"{at(name)}: {name} key {e.Key}: value {FamilyNames.BaseId((uint)e.Value)} is not a facility type.");
                    }
                }
            }
        }
        // The side availability and maintenance cost of every unit type (the first record of a ref, as Resolve); a
        // character's cost is its maintenance field.
        var units = new Dictionary<uint, (uint Alliance, uint Empire, uint Maintenance)>();
        foreach (CapitalShipRecord u in d.CapitalShips)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (FighterRecord u in d.Fighters)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (TroopRecord u in d.Troops)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (FacilityRecord u in d.Facilities)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (DefenseFacilityRecord u in d.DefenseFacilities)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (SpecialForceRecord u in d.SpecialForces)
        {
            units.TryAdd(u.Common.Ref, (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach (CharacterRecord u in d.MajorCharacters.Concat(d.MinorCharacters))
        {
            units.TryAdd(u.Common.Ref,
            (u.Alliance, u.Empire, u.MaintenanceCost));
        }

        foreach ((string name, List<SeedFamilyTableEntry>? entries) in d.SeedFamilies)
        {
            if (entries.Count == 0)
            { errors.Add($"{at(name)}: {name}: needs at least one entry."); continue; }
            for (int i = 1; i < entries.Count; i++)
            {
                if (entries[i].Key <= entries[i - 1]
                    .Key)
                { errors.Add($"{at(name)}: {name} entries[{i}].key: keys must ascend."); break; }
            }

            foreach (SeedFamilyTableEntry e in entries)
            {
                string where = $"{at(name)}: {name} key {e.Key}";
                if (e.Items.Length == 0)
                { errors.Add($"{where}: items: at least the container slot."); continue; }
                // items[0] is the container of the other items (or null: they go to the target itself).
                uint first = e.Items[0].Ref.Value;
                if (first != 0 && e.Items.Length > 1
                    && new SdRef(first).Family is < Families.CapitalShip or >= Families.Fighter)
                {
                    errors.Add(
                        $"{where}: items[0]: {FamilyNames.BaseId(first)} holds the other items, so it must be a capital ship type (or null).");
                }

                for (int i = 0; i < e.Items.Length; i++)
                {
                    uint r = e.Items[i].Ref.Value;
                    if (i == 0 && r == 0)
                    {
                        continue;
                    }

                    if (d.Resolve(r) is null
                        || new SdRef(r).Family is < Families.Troop
                        or >= Families.Mission)
                    {
                        errors.Add(
                        $"{where}: items[{i}]: {FamilyNames.BaseId(r)} is not a unit type.");
                        continue;
                    }
                    if (SeedSide.TryGetValue(name, out int side)
                        && units.TryGetValue(r, out (uint Alliance, uint Empire, uint Maintenance) unit)
                        && (side == 1 ? unit.Alliance : unit.Empire) == 0)
                    {
                        errors.Add(
                            $"{where}: items[{i}]: {FamilyNames.BaseId(r)} is not available to the {(side == 1 ? "Alliance" : "Empire")}.");
                    }
                }
                // The starting-unit budget loop subtracts each entry's cost and stops below zero.
                if (name is "CMUNALTB" or "CMUNEMTB"
                    && e.Copies
                    * e.Items.Sum(it =>
                    units.TryGetValue(it.Ref.Value, out (uint Alliance, uint Empire, uint Maintenance) unit)
                    ? unit.Maintenance
                    : 0) == 0)
                {
                    errors.Add($"{where}: costs no maintenance; the starting-unit budget loop would not end.");
                }
            }
        }
    }
}
