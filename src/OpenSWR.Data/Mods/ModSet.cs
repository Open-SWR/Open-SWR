using System.Text.Json;
using System.Text.RegularExpressions;
using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>A record field of a JSON definition: the SD field, u16 or u32, or a reference by id.</summary>
readonly record struct Field(SdField Name, bool U16 = false, bool Ref = false);

sealed record RecordType(string Name, string[] Files, uint[] AddFamilies, uint DefaultFamily,
    (uint Min, uint Max) Producer, bool Add, bool Remove);

/// <summary>Applies the definition JSON of mods over the install records; main part: tables and state.</summary>
sealed partial class ModSet
{
    const uint ModModule = GameDefinitions.ModStringModule;
    static readonly (uint, uint) None = (0, 0), Shipyard = (Families.Shipyard, Families.TrainingFacility),
        Training = (Families.TrainingFacility, Families.ConstructionYard),
        Construction = (Families.ConstructionYard, Families.ManufacturingEnd);

    static readonly RecordType[] Types =
    [
        new("sector", ["SECTORSD"], [Families.Sector], Families.Sector, None, true, true),
        // Family 144 / 146 follows its sector's Group.
        new("system", ["SYSTEMSD"], [], 0, None, true, true),
        new("capitalShip", ["CAPSHPSD"], [Families.CapitalShip, Families.DeathStar], Families.CapitalShip, Shipyard,
        true, true),
        new("fighter", ["FIGHTSD"], [Families.Fighter], Families.Fighter, Shipyard, true, true),
        new("troop", ["TROOPSD"], [Families.Troop], Families.Troop, Training, true, true),
        new("facility", ["DEFFACSD", "MANFACSD", "PROFACSD", "ALLFACSD"],
        [Families.IonCannon, Families.Gun, Families.PlanetaryShield, Families.DeathStarShield, Families.Shipyard,
        Families.TrainingFacility, Families.ConstructionYard, Families.Mine, Families.Refinery], 0, Construction, true,
        true),
        new("specialForce", ["SPECFCSD"], [Families.SpecialForce], Families.SpecialForce, Training, true, true),
        new("minorCharacter", ["MNCHARSD"], [Families.MinorCharacter], Families.MinorCharacter, None, true, true),
        new("majorCharacter", ["MJCHARSD"], [], 0, None, false, false),
        new("mission", ["MISSNSD"], [], 0, None, false, false),
    ];

    // The three weapon types: JSON name, then the fields of the four arcs, the range and the attack strength.
    static readonly (string Name, SdField Fore, SdField Aft, SdField Port, SdField Starboard, SdField Range,
        SdField Attack)[] WeaponTypes =
    [
        ("turbolaser", SdField.ForeTurbolaser, SdField.AftTurbolaser, SdField.PortTurbolaser,
        SdField.StarboardTurbolaser, SdField.TurbolaserRange, SdField.TurbolaserAttackStrength),
        ("ionCannon", SdField.ForeIonCannon, SdField.AftIonCannon, SdField.PortIonCannon, SdField.StarboardIonCannon,
        SdField.IonCannonRange, SdField.IonCannonAttackStrength),
        ("laserCannon", SdField.ForeLaserCannon, SdField.AftLaserCannon, SdField.PortLaserCannon,
        SdField.StarboardLaserCannon, SdField.LaserCannonRange, SdField.LaserCannonAttackStrength),
    ];
    // Initialised after WeaponTypes, which BuildFields reads.
    static readonly Dictionary<string, Dictionary<string, Field>> Fields = BuildFields();

    static readonly string[] Reserved = ["op", "type", "id", "from", "name", "picture", "description", "model",
        "family", "producer"];

    readonly Dictionary<string, SdTable> _sd;
    readonly GameDefinitions.TbSet _tb;
    readonly List<string> _errors;
    readonly Dictionary<string, (string File, uint Index)> _ids = [];
    readonly Dictionary<(string File, uint Index), string> _names = [], _pictures = [], _descriptions = [],
        _models = [], _origin = [];
    readonly HashSet<(string File, uint Index)> _addedSystems = [];
    readonly List<(string File, uint Index, SdField Field, string Id, string Where)> _refs = [];
    readonly Dictionary<string, (string Type, List<RawEntry> Entries, string Where)> _tables = [];
    readonly Dictionary<string, string> _tableOrigin = [];

    /// <summary>A table entry before id resolution: Value / Items hold ids (string) or literal numbers.</summary>
    sealed record RawEntry(int Key, object? Value, uint Count, object?[] Items);

    /// <summary>
    /// Starts from the install's SD files and tables; errors found while applying mods are added to errors.
    /// </summary>
    public ModSet(Dictionary<string, byte[]> sd, GameDefinitions.TbSet tb, List<string> errors)
    {
        _sd = sd.ToDictionary(x => x.Key, x => SdTable.Read(x.Value));
        _tb = new GameDefinitions.TbSet(tb.Tables.ToDictionary(x => x.Key, x => x.Value.ToList()),
            tb.SeedFamilies.ToDictionary(x => x.Key, x => x.Value.ToList()), [.. tb.General], [.. tb.Side]);
        _errors = errors;
        foreach (string file in Fields.Keys)
        {
            foreach (SdEditRecord r in _sd[file].Records)
            {
                _ids[FamilyNames.BaseId(r.Ref)] = (file, r.Index);
            }
        }
    }

    uint RefOf((string File, uint Index) key) => _sd[key.File].Find(key.Index) is { } r ? r.Ref : 0;
}
