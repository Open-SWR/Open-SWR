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

    /// <summary>The two sides of the game.</summary>
    enum Side
    {
        Alliance,
        Empire,
    }

    /// <summary>Most systems a galaxy can hold (the setup distance table).</summary>
    internal const int MaxSystems = 200;

    /// <summary>Lowest system Index (the setup distance table).</summary>
    internal const int FirstSystemIndex = 100;

    /// <summary>Highest system Index (the setup distance table).</summary>
    internal const int LastSystemIndex = FirstSystemIndex + MaxSystems - 1;

    /// <summary>Width and height of the galaxy map in SD coordinates.</summary>
    const int MapSize = 1024;

    /// <summary>The sector window shows a box of a thirteenth of the map's width from the sector's x.</summary>
    const int SectorColumns = 13;

    /// <summary>The sector window shows a box of a tenth of the map's height from the sector's y.</summary>
    const int SectorRows = 10;

    /// <summary>Most systems in one sector (the computer player's and the advisor's sector records).</summary>
    const int MaxSystemsPerSector = 10;

    /// <summary>Galaxy sizes 1 (small) to 3 (large).</summary>
    const int GalaxySizes = 3;

    /// <summary>Settings columns 1-7 of the parameter tables (side x difficulty, head to head).</summary>
    const int SettingsColumns = 7;

    /// <summary>Characters placed by fixed setup rules and the side they must belong to.</summary>
    static readonly (uint Ref, Side Side)[] FixedCharacters =
    [
        (Refs.Mothma, Side.Alliance), (Refs.Leia, Side.Alliance), (Refs.Luke, Side.Alliance),
        (Refs.Han, Side.Alliance), (Refs.Wedge, Side.Alliance), (Refs.Chewbacca, Side.Alliance),
        (Refs.Dodonna, Side.Alliance),
        (Refs.Palpatine, Side.Empire), (Refs.Vader, Side.Empire), (Refs.Jerjerrod, Side.Empire),
        (Refs.Ozzel, Side.Empire), (Refs.Piett, Side.Empire), (Refs.Veers, Side.Empire), (Refs.Needa, Side.Empire),
    ];

    /// <summary>Systems that exist in every galaxy size.</summary>
    static readonly uint[] EverySizeSystems = [Refs.Coruscant, Refs.Yavin];

    /// <summary>The producer families whose research orders must be unique per side.</summary>
    static readonly uint[] ResearchProducers =
        [Families.Shipyard, Families.TrainingFacility, Families.ConstructionYard];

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
    static readonly Dictionary<string, (uint Min, uint Max)> Producer = new()
    {
        ["TROOPSD"] = ModSet.Training,
        ["SPECFCSD"] = ModSet.Training,
        ["CAPSHPSD"] = ModSet.Shipyard,
        ["FIGHTSD"] = ModSet.Shipyard,
        ["ALLFACSD"] = ModSet.Construction,
        ["DEFFACSD"] = ModSet.Construction,
        ["MANFACSD"] = ModSet.Construction,
        ["PROFACSD"] = ModSet.Construction,
    };

    /// <summary>The side whose units a seed table places: its items must be available to that side.</summary>
    static readonly Dictionary<string, Side> SeedSide = new()
    {
        ["CMUNALTB"] = Side.Alliance,
        ["CMUNYVTB"] = Side.Alliance,
        ["CMUNHQTB"] = Side.Alliance,
        ["CMUNAFTB"] = Side.Alliance,
        ["FACLHQTB"] = Side.Alliance,
        ["CMUNEMTB"] = Side.Empire,
        ["CMUNCRTB"] = Side.Empire,
        ["CMUNEFTB"] = Side.Empire,
        ["FACLCRTB"] = Side.Empire,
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

        foreach ((uint p, Side side) in FixedCharacters)
        {
            if (d.MajorCharacters.Concat(d.MinorCharacters).FirstOrDefault(c => c.Common.Ref == p) is { } c
                && !OnlyOn(c, side))
            {
                bool alliance = side == Side.Alliance;
                Err(p, alliance ? "alliance" : "empire",
                    $"placed by a fixed setup rule for the {SideName(side)}: keep alliance = {(alliance ? 1 : 0)}, empire = {(alliance ? 0 : 1)}.");
            }
        }

        Galaxy(d, errors, Err);
        Units(d, errors, Err);
        Tables(d, errors, Tb);
        return errors;
    }

    static string SideName(Side side) => side == Side.Alliance ? "Alliance" : "Empire";

    /// <summary>The SD field that says whether a side has a unit.</summary>
    static SdField SideField(Side side) => side == Side.Alliance ? SdField.Alliance : SdField.Empire;

    /// <summary>Whether a character belongs to the side and not to the other.</summary>
    static bool OnlyOn(CharacterRecord c, Side side) =>
        side == Side.Alliance ? ((c.Alliance != 0) && (c.Empire == 0)) : ((c.Empire != 0) && (c.Alliance == 0));

    static void Galaxy(GameDefinitions d, List<string> errors, Action<uint, string, string> err)
    {
        Dictionary<uint, SectorRecord> sectors = Sectors(d, err);
        Systems(d, sectors, errors, err);
        ParameterLimits(d, errors);
        SetupQuotas(d, sectors, errors);
    }

    /// <summary>Checks every sector; gives the sectors by Index (the first record of an Index).</summary>
    static Dictionary<uint, SectorRecord> Sectors(GameDefinitions d, Action<uint, string, string> err)
    {
        var sectors = new Dictionary<uint, SectorRecord>();
        foreach (SectorRecord s in d.Sectors)
        {
            sectors.TryAdd(s.Common.Index, s);
            if (s.Group is < 1 or > 3)
            {
                err(s.Common.Ref, "group", "1 (core) or 2 / 3 (rim).");
            }

            if (s.GalaxySize is < 1 or > GalaxySizes)
            {
                err(s.Common.Ref, "galaxySize", "1, 2 or 3 (the smallest galaxy size that has the sector).");
            }

            if (s.X >= MapSize || s.Y >= MapSize)
            {
                err(s.Common.Ref, "x / y", "below 1024 (galaxy map).");
            }
        }

        return sectors;
    }

    static void Systems(GameDefinitions d, Dictionary<uint, SectorRecord> sectors, List<string> errors,
        Action<uint, string, string> err)
    {
        if (d.Systems.Count > MaxSystems)
        {
            errors.Add($"SYSTEMSD: {d.Systems.Count} systems, at most 200.");
        }

        foreach (SystemRecord s in d.Systems)
        {
            uint r = s.Common.Ref;
            if (s.Common.Index is < FirstSystemIndex or > LastSystemIndex)
            {
                err(r, "index", "system Index must be 100–299.");
            }

            if (!sectors.TryGetValue(s.SectorIndex, out SectorRecord? sector))
            {
                err(r, "sector", $"no sector with Index {s.SectorIndex}.");
                continue;
            }

            if ((sector.Group == SectorRecord.CoreGroup) != (s.Common.Family == Families.CoreSystem))
            {
                err(r, "sector",
                    $"family {FamilyNames.Name(s.Common.Family)} in a sector of group {sector.Group}: group 1 sectors hold core systems (coreSystem) only, groups 2 / 3 rim systems (rimSystem) only.");
            }

            if (s.X >= MapSize || s.Y >= MapSize)
            {
                err(r, "x / y", "below 1024 (galaxy map).");
            }

            if (s.X < sector.X || s.Y < sector.Y || ((s.X - sector.X) * SectorColumns >= MapSize)
                || ((s.Y - sector.Y) * SectorRows >= MapSize))
            {
                err(r, "x / y",
                    $"({s.X}, {s.Y}) must lie in its sector's box: x {sector.X}–{sector.X + (MapSize / SectorColumns)}, y {sector.Y}–{sector.Y + (MapSize / SectorRows)}.");
            }

            if (s.Picture is < 1 or > SystemPictures.MaxPicture)
            {
                err(r, "systemPicture", "1–200 (one of the install's system pictures).");
            }
        }

        // The AI's and the advisor's sector records hold 10 system records: an 11th system would never be seen.
        foreach (IGrouping<uint, SystemRecord> g in d.Systems.Where(s => sectors.ContainsKey(s.SectorIndex))
            .GroupBy(s => s.SectorIndex)
            .Where(g => g.Count() > MaxSystemsPerSector))
        {
            err(sectors[g.Key].Common.Ref, "systems",
                $"{g.Count()} systems in this sector, at most 10 (the computer player's sector records hold 10).");
        }

        foreach (uint must in EverySizeSystems)
        {
            if (d.Systems.FirstOrDefault(s => s.Common.Ref == must) is { } s
                && sectors.TryGetValue(s.SectorIndex, out SectorRecord? sec) && sec.GalaxySize != 1)
            {
                err(must, "sector", "its sector must have galaxySize 1 (the system exists in every galaxy size).");
            }
        }
    }

    /// <summary>
    /// Timer bases and divisors: a base below 1 puts a timer back in the queue already due (the day never ends) and a
    /// zero divisor throws on the first use; a negative variance is nonsense. The limits are this project's checks,
    /// not the game's.
    /// </summary>
    static void ParameterLimits(GameDefinitions d, List<string> errors)
    {
        foreach ((GeneralParam id, int min) in GeneralMinimums)
        {
            ParameterLimit(d, errors, id, value => value < min, $"must be at least {min}");
        }

        foreach ((GeneralParam id, int max) in GeneralMaximums)
        {
            ParameterLimit(d, errors, id, value => value > max, $"must be at most {max}");
        }
    }

    static void ParameterLimit(GameDefinitions d, List<string> errors, GeneralParam id, Func<int, bool> outside,
        string rule)
    {
        foreach (ParamTableEntry g in d.GeneralParams.Where(g => g.ParamId == (uint)id))
        {
            // Column 0 is not a settings column.
            for (int col = 1; col < g.Values.Length; col++)
            {
                if (outside(g.Values[col]))
                {
                    errors.Add(
                        $"general parameter {ParamIds.Name<GeneralParam>((uint)id)}, column {col}: {g.Values[col]} {rule}.");
                }
            }
        }
    }

    /// <summary>Setup steps 11 and 21 per galaxy size and settings column.</summary>
    static void SetupQuotas(GameDefinitions d, Dictionary<uint, SectorRecord> sectors, List<string> errors)
    {
        var sideParams = d.SideParams.GroupBy(p => p.ParamId).ToDictionary(g => g.Key, g => g.First().Values);
        int SideValue(SideParam id, int column, Side side) =>
            sideParams.TryGetValue((uint)id, out int[]? v) ? v[(2 * column) + (side == Side.Empire ? 1 : 0)] : 0;
        var minors = d.MinorCharacters.Where(c => c.Common.Family == Families.MinorCharacter).ToList();
        for (int size = 1; size <= GalaxySizes; size++)
        {
            var placed = d.Systems
                .Where(s => sectors.TryGetValue(s.SectorIndex, out SectorRecord? sec) && sec.GalaxySize <= size)
                .ToList();
            int coreCount = placed.Count(s => sectors[s.SectorIndex].Group == SectorRecord.CoreGroup);
            int rimCount = placed.Count - coreCount;
            if (rimCount < 2)
            {
                errors.Add(
                    $"galaxy size {size}: {rimCount} rim systems; setup needs the Alliance base (base:rimSystem:289) and at least one more (the headquarters draw).");
            }

            if (coreCount < 1)
            {
                continue;
            }

            for (int column = 1; column <= SettingsColumns; column++)
            {
                // Step 11 quotas = pct(core systems, loyal / disloyal share) per side; the capital takes one of the
                // Empire's loyal quota.
                int allianceLoyal = coreCount * SideValue(SideParam.SetupLoyalShare, column, Side.Alliance) / 100;
                int allianceDisloyal = coreCount * SideValue(SideParam.SetupDisloyalShare, column, Side.Alliance) / 100;
                int empireLoyal = coreCount * SideValue(SideParam.SetupLoyalShare, column, Side.Empire) / 100;
                int empireDisloyal = coreCount * SideValue(SideParam.SetupDisloyalShare, column, Side.Empire) / 100;
                if (empireLoyal < 1)
                {
                    errors.Add(
                        $"galaxy size {size}, settings column {column}: {coreCount} core systems give the Empire a quota of {empireLoyal}; the Empire capital (base:coreSystem:265) needs 1 (how setup handles a quota of 0 is not known).");
                }

                if (allianceLoyal + allianceDisloyal + empireLoyal + empireDisloyal > coreCount)
                {
                    errors.Add(
                        $"galaxy size {size}, settings column {column}: control quotas {allianceLoyal} + {allianceDisloyal} + {empireLoyal} + {empireDisloyal} exceed the {coreCount} core systems (step 11).");
                }

                foreach (Side side in Enum.GetValues<Side>())
                {
                    int want = SideValue(SideParam.MinorCharactersSmall + (uint)size - 1, column, side);
                    int free = minors.Count(m => OnlyOn(m, side) && !FixedCharacters.Any(f => f.Ref == m.Common.Ref));
                    if (free < want)
                    {
                        errors.Add(
                            $"galaxy size {size}, settings column {column}: {SideName(side)} places {want} random minor characters but has {free} (how setup handles none left is not known).");
                    }
                }
            }
        }
    }

    static void Units(GameDefinitions d, List<string> errors, Action<uint, string, string> err)
    {
        ProducersAndSides(d, err);
        ResearchOrders(d, err);
        UnitTypes(d, err);
    }

    static void ProducersAndSides(GameDefinitions d, Action<uint, string, string> err)
    {
        foreach ((string file, SdHeader _, List<SdRecord>? records) in d.SdFiles)
        {
            if (!Producer.TryGetValue(file, out (uint Min, uint Max) pair))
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
                        $"{file} records are built by family {FamilyNames.Name(pair.Min)} (\"{ModSet.ProducerName(pair)}\") or none.");
                }

                if (r.Get(SdField.Alliance) == 0 && r.Get(SdField.Empire) == 0)
                {
                    err(p, "alliance / empire", "at least one side must have the unit.");
                }

                if (r.Get(SdField.ResearchDifficulty) > 100)
                {
                    err(p, "researchDifficulty", "0–100.");
                }
            }
        }
    }

    /// <summary>
    /// Per side and producer family, each research order >= 1 is used at most once among buildable records.
    /// </summary>
    static void ResearchOrders(GameDefinitions d, Action<uint, string, string> err)
    {
        var buildable = d.SdFiles.SelectMany(f => f.Records)
            .Where(r => r.Has(SdField.ResearchDifficulty) && r.Get(SdField.RefinedMaterialCost) != 0)
            .ToList();
        foreach (Side side in Enum.GetValues<Side>())
        {
            foreach (uint f in ResearchProducers)
            {
                foreach (IGrouping<int, SdRecord> g
                    in buildable.Where(r => r.Common.ProducerFamilyMin <= f && f < r.Common.ProducerFamilyMax
                        && r.Get(SideField(side)) != 0 && r.Get(SdField.ResearchOrder) >= 1)
                    .GroupBy(r => r.Get(SdField.ResearchOrder)).Where(g => g.Count() > 1))
                {
                    err(g.Last().Common.Ref, "researchOrder",
                        $"order {g.Key} is used by {string.Join(", ", g.Select(r => FamilyNames.BaseId(r.Common.Ref)))} for the {SideName(side)} at producer {FamilyNames.Name(f)}; one record per order.");
                }
            }
        }
    }

    static void UnitTypes(GameDefinitions d, Action<uint, string, string> err)
    {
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
            err(f.Common.Ref, "processingRate", "must be > 0 (production cycle length).");
        }

        foreach (CharacterRecord c in d.MajorCharacters.Concat(d.MinorCharacters))
        {
            if ((c.Alliance != 0) == (c.Empire != 0))
            {
                err(c.Common.Ref, "alliance / empire", "a character belongs to exactly one side.");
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
            KeysAscend(errors, at, name, entries.Select(e => e.Key).ToList());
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

        Dictionary<uint, (uint Alliance, uint Empire, uint Maintenance)> units = UnitSidesAndCosts(d);
        foreach ((string name, List<SeedFamilyTableEntry>? entries) in d.SeedFamilies)
        {
            if (entries.Count == 0)
            {
                errors.Add($"{at(name)}: {name}: needs at least one entry.");
                continue;
            }

            KeysAscend(errors, at, name, entries.Select(e => e.Key).ToList());
            foreach (SeedFamilyTableEntry e in entries)
            {
                SeedEntry(d, errors, $"{at(name)}: {name} key {e.Key}", name, e, units);
            }
        }
    }

    /// <summary>Reports the first entry whose key does not ascend.</summary>
    static void KeysAscend(List<string> errors, Func<string, string> at, string name, List<int> keys)
    {
        for (int i = 1; i < keys.Count; i++)
        {
            if (keys[i] <= keys[i - 1])
            {
                errors.Add($"{at(name)}: {name} entries[{i}].key: keys must ascend.");
                break;
            }
        }
    }

    /// <summary>
    /// The side availability and maintenance cost of every unit type (the first record of a ref, as Resolve); a
    /// character's cost is its maintenance field.
    /// </summary>
    static Dictionary<uint, (uint Alliance, uint Empire, uint Maintenance)> UnitSidesAndCosts(GameDefinitions d)
    {
        IEnumerable<(uint Ref, uint Alliance, uint Empire, uint Maintenance)> all =
        [
            .. d.CapitalShips.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.Fighters.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.Troops.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.Facilities.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.DefenseFacilities.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.SpecialForces.Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
            .. d.MajorCharacters.Concat(d.MinorCharacters)
                .Select(u => (u.Common.Ref, u.Alliance, u.Empire, u.MaintenanceCost)),
        ];
        var units = new Dictionary<uint, (uint Alliance, uint Empire, uint Maintenance)>();
        foreach ((uint r, uint alliance, uint empire, uint maintenance) in all)
        {
            units.TryAdd(r, (alliance, empire, maintenance));
        }

        return units;
    }

    static void SeedEntry(GameDefinitions d, List<string> errors, string where, string name, SeedFamilyTableEntry e,
        Dictionary<uint, (uint Alliance, uint Empire, uint Maintenance)> units)
    {
        if (e.Items.Length == 0)
        {
            errors.Add($"{where}: items: at least the container slot.");
            return;
        }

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

            if (d.Resolve(r) is null || new SdRef(r).Family is < Families.Troop or >= Families.Mission)
            {
                errors.Add($"{where}: items[{i}]: {FamilyNames.BaseId(r)} is not a unit type.");
                continue;
            }

            if (SeedSide.TryGetValue(name, out Side side)
                && units.TryGetValue(r, out (uint Alliance, uint Empire, uint Maintenance) unit)
                && (side == Side.Alliance ? unit.Alliance : unit.Empire) == 0)
            {
                errors.Add($"{where}: items[{i}]: {FamilyNames.BaseId(r)} is not available to the {SideName(side)}.");
            }
        }

        // The starting-unit budget loop subtracts each entry's cost and stops below zero.
        if (name is "CMUNALTB" or "CMUNEMTB"
            && e.Copies * e.Items.Sum(it =>
                units.TryGetValue(it.Ref.Value, out (uint Alliance, uint Empire, uint Maintenance) unit)
                    ? unit.Maintenance
                    : 0) == 0)
        {
            errors.Add($"{where}: costs no maintenance; the starting-unit budget loop would not end.");
        }
    }
}
