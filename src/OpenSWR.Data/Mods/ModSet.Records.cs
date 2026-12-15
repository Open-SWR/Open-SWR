using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>Mod set part: applying the records of a mod (add, override, remove, fields).</summary>
sealed partial class ModSet
{
    /// <summary>Keys only an add may carry.</summary>
    static readonly string[] AddOnlyKeys = ["from", "family"];

    /// <summary>Applies the definition JSON files of one mod, in file name order.</summary>
    public void Apply(ModManifest mod)
    {
        string[] paths;
        try
        {
            paths = Directory.GetFiles(mod.Dir, "*.json", SearchOption.AllDirectories);
        }
        catch (Exception e)
            when (e is IOException or UnauthorizedAccessException)
        {
            _errors.Add($"{mod.Id}: {e.Message}");
            return;
        }

        foreach (string path in paths.OrderBy(p => p, StringComparer.Ordinal))
        {
            string file = Path.GetRelativePath(mod.Dir, path).Replace('\\', '/');
            if (file == "mod.json")
            {
                continue;
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(File.ReadAllText(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            }
            catch (Exception e)
                when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                _errors.Add($"{mod.Id} {file}: {e.Message}");
                continue;
            }

            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object
                    || !doc.RootElement.TryGetProperty("records", out JsonElement records)
                    || records.ValueKind != JsonValueKind.Array)
                {
                    _errors.Add($"{mod.Id} {file}: expected an object {{\"records\": [ … ]}}.");
                    continue;
                }
                int i = 0;
                foreach (JsonElement e in records.EnumerateArray())
                {
                    // A value of the wrong JSON kind or a bad path inside a record: an error of this record, never a
                    // crash.
                    try
                    {
                        ApplyRecord(mod, file, e, i);
                    }
                    catch (Exception x)
                        when (x is InvalidOperationException or ArgumentException or IOException
                        or UnauthorizedAccessException)
                    {
                        _errors.Add($"{mod.Id} {file}: record {i}: {x.Message}");
                    }
                    i++;
                }
            }
        }
    }

    void ApplyRecord(ModManifest mod, string file, JsonElement e, int position)
    {
        string? Str(string key) =>
            (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out JsonElement v)
            && v.ValueKind == JsonValueKind.String) ? v.GetString() : null;
        string where = $"{mod.Id} {file}: record {position}";
        if (e.ValueKind != JsonValueKind.Object)
        {
            _errors.Add($"{where}: not a JSON object.");
            return;
        }

        string? op = Str("op");
        string? typeName = Str("type");
        string? rawId = Str("id");
        if (rawId is not null)
        {
            where = $"{mod.Id} {file}: {rawId}";
        }

        if (op is not ("add" or "override" or "remove" or "replace"))
        {
            _errors.Add($"{where}: op: must be add, override, remove or replace.");
            return;
        }

        if (typeName is "table" or "seedTable" or "generalParam" or "sideParam")
        {
            ApplyTable(mod, file, e, op, typeName, rawId, where);
            return;
        }

        RecordType? type = Types.FirstOrDefault(t => t.Name == typeName);
        if (type is null)
        {
            _errors.Add(
                $"{where}: type: unknown '{typeName}' (sector, system, capitalShip, fighter, troop, facility, specialForce, minorCharacter, majorCharacter, mission, table, seedTable, generalParam, sideParam).");
            return;
        }

        if (rawId is null)
        {
            _errors.Add($"{where}: id: required.");
            return;
        }

        if (op == "add")
        {
            AddNew(mod, file, e, type, rawId, where);
            return;
        }

        if (op == "replace")
        {
            _errors.Add($"{where}: op: replace is for tables; use add, override or remove.");
            return;
        }

        if (FullId(mod, rawId, where) is not { } full)
        {
            return;
        }

        if (!_ids.TryGetValue(full, out (string File, uint Index) key))
        {
            _errors.Add($"{where}: id: no record '{full}' (removed, misspelt, or from a mod loaded later).");
            return;
        }

        if (!type.Files.Contains(key.File))
        {
            _errors.Add($"{where}: type: '{full}' is not a {type.Name} record.");
            return;
        }

        where = $"{mod.Id} {file}: {full}";
        if (op == "remove")
        {
            Remove(type, full, key, where);
        }
        else
        {
            Override(mod, file, e, full, key, where);
        }
    }

    void AddNew(ModManifest mod, string file, JsonElement e, RecordType type, string rawId, string where)
    {
        if (!type.Add)
        {
            _errors.Add($"{where}: {type.Name} records cannot be added.");
            return;
        }

        string? id = NewId(mod, rawId, where);
        if (id is null)
        {
            return;
        }

        if (_ids.ContainsKey(id))
        {
            _errors.Add($"{where}: id: '{id}' already exists.");
            return;
        }

        Add(mod, file, e, type, id, $"{mod.Id} {file}: {id}");
    }

    void Remove(RecordType type, string full, (string File, uint Index) key, string where)
    {
        if (!type.Remove)
        {
            _errors.Add($"{where}: {type.Name} records cannot be removed.");
            return;
        }

        uint sdRef = RefOf(key);
        if (ModValidator.Protected.Contains(sdRef))
        {
            _errors.Add($"{where}: cannot be removed: the game code refers to {FamilyNames.BaseId(sdRef)} directly.");
            return;
        }

        _sd[key.File].Records.Remove(_sd[key.File].Find(key.Index)!);
        _ids.Remove(full);
        _names.Remove(key);
        _pictures.Remove(key);
        _descriptions.Remove(key);
        _models.Remove(key);
        _origin.Remove(key);
        _addedSystems.Remove(key);
        // A later add may reuse the Index.
        _refs.RemoveAll(r => (r.File, r.Index) == key);
    }

    void Override(ModManifest mod, string file, JsonElement e, string full, (string File, uint Index) key,
        string where)
    {
        foreach (string k in AddOnlyKeys)
        {
            if (e.TryGetProperty(k, out _))
            {
                _errors.Add($"{where}: {k}: only allowed on add (changing a record's family would change its SdRef).");
                return;
            }
        }

        SdEditRecord words = _sd[key.File].Find(key.Index)!;
        if (e.TryGetProperty("producer", out JsonElement producer))
        {
            SetProducer(words, producer, where);
        }

        SetFields(mod, e, key, words, where);
        _origin[key] = $"{mod.Id} {file}: {full}";
    }

    string? NewId(ModManifest mod, string raw, string where)
    {
        string local = raw.StartsWith(mod.Id + ":", StringComparison.Ordinal) ? raw[(mod.Id.Length + 1)..] : raw;
        if (local.Contains(':') || !Regex.IsMatch(local, "^[A-Za-z0-9_.-]+$"))
        {
            _errors.Add(
                $"{where}: id: a new record's id is a plain name (letters, digits, '_', '.', '-'), optionally prefixed '{mod.Id}:'.");
            return null;
        }
        return $"{mod.Id}:{local}";
    }

    /// <summary>
    /// "base:capitalShip:65" (normalised), "othermod:name", or a plain name of the current mod. A bad base id is an
    /// error and gives null.
    /// </summary>
    string? FullId(ModManifest mod, string raw, string where)
    {
        if (raw.StartsWith("base:", StringComparison.Ordinal))
        {
            if (FamilyNames.TryParseBaseId(raw, out uint v))
            {
                return FamilyNames.BaseId(v);
            }

            _errors.Add(
                $"{where}: '{raw}' is not a record id; write base:<family>:<index>, e.g. base:capitalShip:65 (family by name, index in decimal).");
            return null;
        }
        return raw.Contains(':') ? raw : $"{mod.Id}:{raw}";
    }

    void Add(ModManifest mod, string file, JsonElement e, RecordType type, string id, string where)
    {
        if (!TrySource(mod, e, type, where, out SdEditRecord? source, out string? sourceFile)
            || !TryTarget(e, type, source, where, out uint family, out string? target))
        {
            return;
        }

        if (sourceFile is not null && sourceFile != target)
        {
            _errors.Add($"{where}: from: '{sourceFile}' records have another layout than family {FamilyNames.Name(family)}.");
            return;
        }

        SdTable table = _sd[target];
        uint index = FreeIndex(target, table);
        if (index == 0)
        {
            _errors.Add($"{where}: no free system Index left in 100–299 (at most 200 systems).");
            return;
        }

        SdEditRecord words = source?.Clone() ?? table.NewRecord();
        if (source is null)
        {
            // Always 1.
            words.Unk04 = 1;
            words.Producer = type.Producer;
            if (target == "SYSTEMSD")
            {
                // Inferred default.
                words.Set(SdField.SystemPicture, 1);
                // Always 1.
                words.Set(SdField.SystemUnk20, 1);
            }
        }

        words.Index = index;
        words.Family = family;
        (words.StringId, words.StringModule) = (0, (ushort)ModModule);
        table.Records.Add(words);
        table.Peak = Math.Max(table.Peak, index);
        (string target, uint index) key = (target, index);
        _ids[id] = key;
        _origin[key] = where;
        if (target == "SYSTEMSD")
        {
            _addedSystems.Add(key);
        }

        if (e.TryGetProperty("producer", out JsonElement producer))
        {
            SetProducer(words, producer, where);
        }

        if (!e.TryGetProperty("name", out _))
        {
            _errors.Add($"{where}: name: required on add.");
        }

        if (target == "SYSTEMSD" && source is null && !e.TryGetProperty("sector", out _))
        {
            _errors.Add($"{where}: sector: required on add.");
        }

        SetFields(mod, e, key, words, where);
    }

    /// <summary>The record named by "from" and its file, or nulls without "from"; false after an error.</summary>
    bool TrySource(ModManifest mod, JsonElement e, RecordType type, string where, out SdEditRecord? source,
        out string? sourceFile)
    {
        source = null;
        sourceFile = null;
        if (!e.TryGetProperty("from", out JsonElement from))
        {
            return true;
        }

        string? fromId = from.ValueKind == JsonValueKind.String ? FullId(mod, from.GetString()!, where) : "";
        if (fromId is null)
        {
            return false;
        }

        if (!_ids.TryGetValue(fromId, out (string File, uint Index) fk))
        {
            _errors.Add($"{where}: from: no record '{fromId}' (it must be loaded before this record).");
            return false;
        }

        if (!type.Files.Contains(fk.File))
        {
            _errors.Add($"{where}: from: '{fromId}' is not a {type.Name} record.");
            return false;
        }

        source = _sd[fk.File].Find(fk.Index);
        sourceFile = fk.File;
        return true;
    }

    /// <summary>The family of a new record and the SD file it goes to; false after an error.</summary>
    bool TryTarget(JsonElement e, RecordType type, SdEditRecord? source, string where, out uint family,
        [NotNullWhen(true)] out string? target)
    {
        target = null;
        family = source?.Family ?? type.DefaultFamily;
        if (e.TryGetProperty("family", out JsonElement fam))
        {
            if (type.Name == "system")
            {
                _errors.Add(
                    $"{where}: family: a system's family follows its sector's group (1 → core coreSystem, 2 / 3 → rimSystem).");
                return false;
            }

            if (!TryFamily(fam, out family) || !type.AddFamilies.Contains(family))
            {
                _errors.Add(
                    $"{where}: family: {type.Name} family must be one of {string.Join(", ", type.AddFamilies.Select(FamilyNames.Name))}.");
                return false;
            }
        }

        uint wanted = family;
        target = type.Name == "system" ? "SYSTEMSD"
            : GameDefinitions.LoadedSd.FirstOrDefault(f => _sd[f].Header.FamilyMin <= wanted
                && wanted < _sd[f].Header.FamilyMax && type.Files.Contains(f));
        if (target is null || (type.Name != "system" && !type.AddFamilies.Contains(family)))
        {
            _errors.Add(
                $"{where}: family: required for a new {type.Name} (one of {string.Join(", ", type.AddFamilies.Select(FamilyNames.Name))}), or use from.");
            target = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// The Index of a new record: systems the lowest free system Index (0 when none is left), other files one past
    /// the highest Index the file ever had.
    /// </summary>
    static uint FreeIndex(string target, SdTable table) =>
        target == "SYSTEMSD"
            ? Enumerable.Range(ModValidator.FirstSystemIndex, ModValidator.MaxSystems).Select(i => (uint)i)
                .FirstOrDefault(i => table.Find(i) is null)
            : Math.Max(table.Peak, table.Records.Count == 0 ? 0 : table.Records.Max(r => r.Index)) + 1;

    void SetProducer(SdEditRecord words, JsonElement v, string where)
    {
        string? name = v.GetString();
        if (name is not null && Producers.TryGetValue(name, out (uint Min, uint Max) pair))
        {
            words.Producer = pair;
        }
        else
        {
            _errors.Add($"{where}: producer: one of none, shipyard, training, construction.");
        }
    }

    void SetFields(ModManifest mod, JsonElement e, (string File, uint Index) key, SdEditRecord words, string where)
    {
        Dictionary<string, Field> fields = Fields[key.File];
        var set = new HashSet<string>();
        foreach (JsonProperty p in e.EnumerateObject())
        {
            if (Reserved.Contains(p.Name))
            {
                SetReserved(mod, p, key, where);
                continue;
            }

            foreach ((string name, JsonElement value) in Flatten(p.Name, p.Value))
            {
                if (!fields.TryGetValue(name, out Field f))
                {
                    _errors.Add($"{where}: {name}: unknown field for {key.File} records.");
                    continue;
                }

                set.Add(name);
                SetField(mod, key, words, where, name, f, value);
            }
        }

        if (key.File is "CAPSHPSD" or "FIGHTSD"
            && set.Any(s => s.Split('.')[0] is "fore" or "aft" or "port" or "starboard"))
        {
            FillWeaponSums(words, set, where);
        }
    }

    /// <summary>
    /// The reserved keys that are not SD fields: name, picture, model, description (others are ignored).
    /// </summary>
    void SetReserved(ModManifest mod, JsonProperty p, (string File, uint Index) key, string where)
    {
        switch (p.Name)
        {
            case "name":
                if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString()!.Trim().Length > 0)
                {
                    _names[key] = p.Value.GetString()!.Trim();
                }
                else
                {
                    _errors.Add($"{where}: name: a non-empty string.");
                }

                break;
            case "picture":
                if (ModLoader.ModFile(mod.Dir, p.Value, [".png"], where, "picture", _errors) is { } picture)
                {
                    _pictures[key] = picture;
                }

                break;
            case "model":
                if (ModLoader.ModFile(mod.Dir, p.Value, [".glb", ".gltf"], where, "model", _errors) is { } model)
                {
                    _models[key] = model;
                }

                break;
            case "description":
                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    _descriptions[key] = p.Value.GetString()!;
                }
                else
                {
                    _errors.Add($"{where}: description: a string.");
                }

                break;
        }
    }

    void SetField(ModManifest mod, (string File, uint Index) key, SdEditRecord words, string where, string name,
        Field f, JsonElement value)
    {
        if (f.Ref)
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                _errors.Add($"{where}: {name}: a record id string.");
                return;
            }

            if (FullId(mod, value.GetString()!, where) is { } refId)
            {
                _refs.Add((key.File, key.Index, f.Name, refId, $"{where}: {name}"));
            }

            return;
        }

        if (!TryNumber(value, f.U16 ? 65535 : int.MaxValue, out uint n))
        {
            _errors.Add($"{where}: {name}: a decimal JSON integer 0–{(f.U16 ? 65535 : int.MaxValue)}.");
            return;
        }

        if (f.U16)
        {
            words.SetU16(f.Name, (ushort)n);
        }
        else
        {
            words.Set(f.Name, n);
        }
    }

    /// <summary>
    /// Weapon sums (shipped data: AttackStrength = sum of the four arcs, TotalAttackStrength = sum of AttackStrength)
    /// follow the arcs when a mod sets an arc but not the sums. Each arc may be up to the field limit, so the sums are
    /// taken wide and refused above it rather than wrapped.
    /// </summary>
    void FillWeaponSums(SdEditRecord words, HashSet<string> set, string where)
    {
        foreach ((string Name, SdField Fore, SdField Aft, SdField Port, SdField Starboard, SdField Range,
            SdField Attack) w in WeaponTypes)
        {
            if (!set.Contains($"attackStrength.{w.Name}"))
            {
                long sum = (long)words.Get(w.Fore) + words.Get(w.Aft) + words.Get(w.Port) + words.Get(w.Starboard);
                if (sum > int.MaxValue)
                {
                    _errors.Add($"{where}: attackStrength.{w.Name}: arcs sum above {int.MaxValue}.");
                    continue;
                }

                words.Set(w.Attack, (uint)sum);
            }
        }

        if (!set.Contains("totalAttackStrength"))
        {
            long total = WeaponTypes.Sum(w => (long)words.Get(w.Attack));
            if (total > int.MaxValue)
            {
                _errors.Add($"{where}: totalAttackStrength: attack strengths sum above {int.MaxValue}.");
                return;
            }

            words.Set(SdField.TotalAttackStrength, (uint)total);
        }
    }

    static IEnumerable<(string, JsonElement)> Flatten(string name, JsonElement v) =>
        v.ValueKind == JsonValueKind.Object ? v.EnumerateObject().SelectMany(p => Flatten($"{name}.{p.Name}", p.Value))
        : [(name, v)];

    /// <summary>A decimal JSON integer (or a boolean, as 0 / 1), 0 to max.</summary>
    static bool TryNumber(JsonElement v, long max, out uint n)
    {
        n = 0;
        long x;
        if (v.ValueKind == JsonValueKind.Number)
        {
            if (!v.TryGetInt64(out x))
            {
                return false;
            }
        }
        else if (v.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            x = v.GetBoolean() ? 1 : 0;
        }
        else
        {
            return false;
        }

        if (x < 0 || x > max)
        {
            return false;
        }

        n = (uint)x;
        return true;
    }

    /// <summary>A family of a record: its name (e.g. "capitalShip") or a decimal number 0 to 255.</summary>
    static bool TryFamily(JsonElement v, out uint family) =>
        v.ValueKind == JsonValueKind.String ? FamilyNames.TryFamilyName(v.GetString()!, out family)
        : TryNumber(v, 255, out family);
}
