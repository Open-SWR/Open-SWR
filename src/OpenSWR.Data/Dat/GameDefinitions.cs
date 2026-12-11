namespace OpenSWR.Data.Dat;

/// <summary>
/// All parsed *SD.DAT and *TB.DAT content of one install (or mod set). The simulation reads definitions only through
/// this.
/// </summary>
public sealed class GameDefinitions
{
    /// <summary>Sector records.</summary>
    public required List<SectorRecord> Sectors { get; init; }
    /// <summary>System records, core and rim.</summary>
    public required List<SystemRecord> Systems { get; init; }
    /// <summary>Capital ship records, the Death Stars included.</summary>
    public required List<CapitalShipRecord> CapitalShips { get; init; }
    /// <summary>Fighter squadron records.</summary>
    public required List<FighterRecord> Fighters { get; init; }
    /// <summary>Troop regiment records.</summary>
    public required List<TroopRecord> Troops { get; init; }
    /// <summary>Facility records.</summary>
    public required List<FacilityRecord> Facilities { get; init; }
    /// <summary>Defence facility records.</summary>
    public required List<DefenseFacilityRecord> DefenseFacilities { get; init; }
    /// <summary>Major character records.</summary>
    public required List<CharacterRecord> MajorCharacters { get; init; }
    /// <summary>Minor character records.</summary>
    public required List<CharacterRecord> MinorCharacters { get; init; }
    /// <summary>Special force records.</summary>
    public required List<SpecialForceRecord> SpecialForces { get; init; }
    /// <summary>Mission type records.</summary>
    public required List<MissionRecord> Missions { get; init; }

    /// <summary>Every loaded SD file as generic records with its header, for SdRef resolution.</summary>
    public required List<(string File, SdHeader Header, List<SdRecord> Records)> SdFiles { get; init; }

    /// <summary>IntTableEntry / SeedTableEntry tables by file name without extension, e.g. "SYFCCRTB".</summary>
    public required Dictionary<string, List<TableEntry>> Tables { get; init; }
    /// <summary>Seed family tables by file name without extension.</summary>
    public required Dictionary<string, List<SeedFamilyTableEntry>> SeedFamilies { get; init; }
    /// <summary>Rows of the general parameter table.</summary>
    public required List<ParamTableEntry> GeneralParams { get; init; }
    /// <summary>Rows of the side parameter table.</summary>
    public required List<ParamTableEntry> SideParams { get; init; }

    /// <summary>Active mods in load order (id, version); empty for the plain install.</summary>
    public IReadOnlyList<(string Id, string Version)> Mods { get; init; } = [];

    /// <summary>Display names set by mods, by record SdRef; they win over the record's StringId.</summary>
    public IReadOnlyDictionary<uint, string> Names { get; init; } = new Dictionary<uint, string>();

    /// <summary>
    /// PNG pictures set by mods (absolute paths), by record SdRef: drawn in place of the record's install picture.
    /// </summary>
    public IReadOnlyDictionary<uint, string> Pictures { get; init; } = new Dictionary<uint, string>();

    /// <summary>Encyclopedia texts set by mods, by record SdRef.</summary>
    public IReadOnlyDictionary<uint, string> Descriptions { get; init; } = new Dictionary<uint, string>();

    /// <summary>
    /// glTF models set by mods (absolute paths), by record SdRef; stored for the tactical phase, not drawn.
    /// </summary>
    public IReadOnlyDictionary<uint, string> Models { get; init; } = new Dictionary<uint, string>();

    /// <summary>
    /// Galaxy background PNG of the last enabled mod that has one (absolute path), or null = the install's bitmap.
    /// </summary>
    public string? GalaxyPicture { get; init; }

    /// <summary>StringModule of records whose name is a TEXTSTRA.DLL string.</summary>
    public const ushort TextStraModule = 2;

    /// <summary>StringModule of records added by mods: no install string and no install picture.</summary>
    public const ushort ModStringModule = 240;

    /// <summary>The 17 SD files the game loads (BASICSD.DAT is never loaded).</summary>
    public static readonly string[] LoadedSd =
        ["ABODESD", "ALLFACSD", "CAPSHPSD", "DEFFACSD", "FIGHTSD", "FLEETSD", "MJCHARSD", "MANFACSD", "MANMGRSD",
         "MNCHARSD", "MISSNSD", "PROFACSD", "SECTORSD", "SPECFCSD", "SYSTEMSD", "TROOPSD", "UNIQUESD"];

    /// <summary>The parsed *TB.DAT content of an install.</summary>
    public sealed record TbSet(Dictionary<string, List<TableEntry>> Tables,
        Dictionary<string, List<SeedFamilyTableEntry>> SeedFamilies,
        List<ParamTableEntry> General, List<ParamTableEntry> Side);

    /// <summary>Loads the definitions of the install in gameDir, without mods.</summary>
    public static GameDefinitions Load(string gameDir) => Build(ReadSd(gameDir), ReadTb(gameDir));

    /// <summary>Raw bytes of the loaded SD files by name (without extension).</summary>
    public static Dictionary<string, byte[]> ReadSd(string gameDir) =>
        LoadedSd.ToDictionary(f => f, f => File.ReadAllBytes(Path.Combine(gameDir, "GData", f + ".DAT")));

    /// <summary>Reads and parses all *TB.DAT files of the install in gameDir.</summary>
    public static TbSet ReadTb(string gameDir)
    {
        var tables = new Dictionary<string, List<TableEntry>>();
        var families = new Dictionary<string, List<SeedFamilyTableEntry>>();
        List<ParamTableEntry> general = [];
        List<ParamTableEntry> side = [];
        foreach (string path in Directory.GetFiles(Path.Combine(gameDir, "GData"), "*TB.DAT"))
        {
            byte[] bytes = File.ReadAllBytes(path);
            string name = Path.GetFileNameWithoutExtension(path).ToUpperInvariant();
            switch (TbFile.EntryType(bytes))
            {
                case "SeedFamilyTableEntry":
                    families[name] = TbFile.ReadSeedFamilies(bytes);
                    break;
                case "GeneralParamTableEntry":
                    general = TbFile.ReadParams(bytes);
                    break;
                case "SideParamTableEntry":
                    side = TbFile.ReadParams(bytes);
                    break;
                default:
                    tables[name] = TbFile.ReadTable(bytes);
                    break;
            }
        }
        return new TbSet(tables, families, general, side);
    }

    /// <summary>Definitions from SD file bytes (every name of <see cref="LoadedSd"/>) and parsed tables.</summary>
    public static GameDefinitions Build(IReadOnlyDictionary<string, byte[]> sd, TbSet tb,
        IReadOnlyList<(string Id, string Version)>? mods = null, IReadOnlyDictionary<uint, string>? names = null,
        IReadOnlyDictionary<uint, string>? pictures = null, IReadOnlyDictionary<uint, string>? descriptions = null,
        IReadOnlyDictionary<uint, string>? models = null, string? galaxyPicture = null)
    {
        return new GameDefinitions
        {
            Sectors = SectorRecord.Read(sd["SECTORSD"]),
            Systems = SystemRecord.Read(sd["SYSTEMSD"]),
            CapitalShips = CapitalShipRecord.Read(sd["CAPSHPSD"]),
            Fighters = FighterRecord.Read(sd["FIGHTSD"]),
            Troops = TroopRecord.Read(sd["TROOPSD"]),
            Facilities = [.. FacilityRecord.Read(sd["ALLFACSD"]), .. FacilityRecord.Read(sd["MANFACSD"]),
                .. FacilityRecord.Read(sd["PROFACSD"])],
            DefenseFacilities = DefenseFacilityRecord.Read(sd["DEFFACSD"]),
            MajorCharacters = CharacterRecord.Read(sd["MJCHARSD"]),
            MinorCharacters = CharacterRecord.Read(sd["MNCHARSD"]),
            SpecialForces = SpecialForceRecord.Read(sd["SPECFCSD"]),
            Missions = MissionRecord.Read(sd["MISSNSD"]),
            SdFiles = LoadedSd.Select(f =>
            {
                (SdHeader h, List<SdRecord>? r) = SdRecord.Read(sd[f]);
                return (f, h, r);
            }).ToList(),
            Tables = tb.Tables,
            SeedFamilies = tb.SeedFamilies,
            GeneralParams = tb.General,
            SideParams = tb.Side,
            Mods = mods ?? [],
            Names = names ?? new Dictionary<uint, string>(),
            Pictures = pictures ?? new Dictionary<uint, string>(),
            Descriptions = descriptions ?? new Dictionary<uint, string>(),
            Models = models ?? new Dictionary<uint, string>(),
            GalaxyPicture = galaxyPicture,
        };
    }

    /// <summary>
    /// Resolves an SdRef: the first loaded file whose half-open family range contains the family byte, then the record
    /// with that Index. The record's own Family is not compared.
    /// </summary>
    public SdRecord? Resolve(uint sdRef)
    {
        uint family = SdRef.FamilyOf(sdRef);
        uint index = SdRef.IndexOf(sdRef);
        // Per-file Index maps built on first use (hot path: maintenance sums); the first record of an Index wins, as a
        // scan would. shortcut: assumes the SD files no longer change after the first Resolve (true: mods build a new
        // GameDefinitions from their own tables), upgrade (reset _byIndex) if anything ever edits SdFiles in place.
        _byIndex ??= [.. SdFiles.Select(f =>
        {
            var map = new Dictionary<uint, SdRecord>();
            foreach (SdRecord r in f.Records)
            {
                map.TryAdd(r.Common.Index, r);
            }

            return map;
        })];
        for (int i = 0; i < SdFiles.Count; i++)
        {
            if (family >= SdFiles[i].Header.FamilyMin && family < SdFiles[i].Header.FamilyMax)
            {
                return _byIndex[i].GetValueOrDefault(index);
            }
        }

        return null;
    }

    Dictionary<uint, SdRecord>[]? _byIndex;

    /// <summary>The capital ship record with this SdRef (the first in list order), or null.</summary>
    public CapitalShipRecord? CapitalShip(uint sdRef) =>
        ByRef(ref _capitalShips, CapitalShips, r => r.Common.Ref).GetValueOrDefault(sdRef);

    /// <summary>The fighter record with this SdRef (the first in list order), or null.</summary>
    public FighterRecord? Fighter(uint sdRef) =>
        ByRef(ref _fighters, Fighters, r => r.Common.Ref).GetValueOrDefault(sdRef);

    /// <summary>The troop record with this SdRef (the first in list order), or null.</summary>
    public TroopRecord? Troop(uint sdRef) => ByRef(ref _troops, Troops, r => r.Common.Ref).GetValueOrDefault(sdRef);

    /// <summary>The defence facility record with this SdRef (the first in list order), or null.</summary>
    public DefenseFacilityRecord? DefenseFacility(uint sdRef) =>
        ByRef(ref _defenseFacilities, DefenseFacilities, r => r.Common.Ref).GetValueOrDefault(sdRef);

    /// <summary>The special force record with this SdRef (the first in list order), or null.</summary>
    public SpecialForceRecord? SpecialForce(uint sdRef) =>
        ByRef(ref _specialForces, SpecialForces, r => r.Common.Ref).GetValueOrDefault(sdRef);

    // Built on first use, the first record of a ref winning as a scan would. shortcut: assumes the record lists no
    // longer change after the first lookup (true: mods build a new GameDefinitions), as Resolve does.
    static Dictionary<uint, T> ByRef<T>(ref Dictionary<uint, T>? cache, List<T> records, Func<T, uint> key)
    {
        if (cache is null)
        {
            var map = new Dictionary<uint, T>();
            foreach (T record in records)
            {
                map.TryAdd(key(record), record);
            }
            cache = map;
        }

        return cache;
    }

    Dictionary<uint, CapitalShipRecord>? _capitalShips;
    Dictionary<uint, FighterRecord>? _fighters;
    Dictionary<uint, TroopRecord>? _troops;
    Dictionary<uint, DefenseFacilityRecord>? _defenseFacilities;
    Dictionary<uint, SpecialForceRecord>? _specialForces;
}
