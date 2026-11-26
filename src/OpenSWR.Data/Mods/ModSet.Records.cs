using System.Text.Json;
using System.Text.RegularExpressions;
using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>Mod set part: applying the records of a mod (add, override, remove, fields).</summary>
sealed partial class ModSet
{
    /// <summary>Applies the definition JSON files of one mod, in file name order.</summary>
    public void Apply(ModManifest mod)
    {
        foreach (string path in Directory.GetFiles(mod.Dir, "*.json", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal))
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
                when (e is JsonException or IOException
                or UnauthorizedAccessException)
            { _errors.Add($"{mod.Id} {file}: {e.Message}"); continue; }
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
                    { ApplyRecord(mod, file, e, i); }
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
        string? Str(string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out JsonElement v)
            && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        string where = $"{mod.Id} {file}: record {position}";
        if (e.ValueKind != JsonValueKind.Object)
        { _errors.Add($"{where}: not a JSON object."); return; }
        string? op = Str("op");
        string? typeName = Str("type");
        string? rawId = Str("id");
        if (rawId is not null)
        {
            where = $"{mod.Id} {file}: {rawId}";
        }

        if (op is not ("add" or "override" or "remove"
            or "replace"))
        { _errors.Add($"{where}: op: must be add, override, remove or replace."); return; }
        if (typeName is "table" or "seedTable" or "generalParam"
            or "sideParam")
        { ApplyTable(mod, file, e, op, typeName, rawId, where); return; }
        RecordType? type = Types.FirstOrDefault(t => t.Name == typeName);
        if (type is null)
        {
            _errors.Add(
            $"{where}: type: unknown '{typeName}' (sector, system, capitalShip, fighter, troop, facility, specialForce, minorCharacter, majorCharacter, mission, table, seedTable, generalParam, sideParam).");
            return;
        }
        if (rawId is null)
        { _errors.Add($"{where}: id: required."); return; }

        if (op == "add")
        {
            if (!type.Add)
            { _errors.Add($"{where}: {type.Name} records cannot be added."); return; }
            string? id = NewId(mod, rawId, where);
            if (id is null)
            {
                return;
            }

            if (_ids.ContainsKey(id))
            { _errors.Add($"{where}: id: '{id}' already exists."); return; }
            Add(mod, file, e, type, id, $"{mod.Id} {file}: {id}");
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

        if (!_ids.TryGetValue(full,
            out (string File, uint Index) key))
        {
            _errors.Add(
            $"{where}: id: no record '{full}' (removed, misspelt, or from a mod loaded later).");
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
            if (!type.Remove)
            { _errors.Add($"{where}: {type.Name} records cannot be removed."); return; }
            uint sdRef = RefOf(key);
            if (ModValidator.Protected.Contains(sdRef))
            {
                _errors.Add(
                $"{where}: cannot be removed: the game code refers to {FamilyNames.BaseId(sdRef)} directly.");
                return;
            }
            _sd[key.File].Records.Remove(_sd[key.File].Find(key.Index)!);
            _ids.Remove(full);
            _names.Remove(key);
            _pictures.Remove(key);
            _descriptions.Remove(key);
            _models.Remove(key);
            _origin.Remove(
                key);
            _addedSystems.Remove(key);
            // A later add may reuse the Index.
            _refs.RemoveAll(r => (r.File, r.Index) == key);
            return;
        }
        foreach (string k in new[] { "from", "family" })
        {
            if (e.TryGetProperty(k,
                out _))
            {
                _errors.Add(
                $"{where}: {k}: only allowed on add (changing a record's family would change its SdRef).");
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
        string local = raw.StartsWith(mod.Id + ":") ? raw[(mod.Id.Length + 1)..] : raw;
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
        if (raw.StartsWith("base:"))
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
        SdEditRecord? source = null;
        string? sourceFile = null;
        if (e.TryGetProperty("from", out JsonElement from))
        {
            string? fromId = from.ValueKind == JsonValueKind.String ? FullId(mod, from.GetString()!, where) : "";
            if (fromId is null)
            {
                return;
            }

            if (!_ids.TryGetValue(fromId,
                out (string File, uint Index) fk))
            {
                _errors.Add(
                $"{where}: from: no record '{fromId}' (it must be loaded before this record).");
                return;
            }
            if (!type.Files.Contains(fk.File))
            {
                _errors.Add($"{where}: from: '{fromId}' is not a {type.Name} record.");
                return;
            }
            (source, sourceFile) = (_sd[fk.File].Find(fk.Index), fk.File);
        }

        uint family = source?.Family ?? type.DefaultFamily;
        if (e.TryGetProperty("family", out JsonElement fam))
        {
            if (type.Name == "system")
            {
                _errors.Add(
                $"{where}: family: a system's family follows its sector's group (1 → core coreSystem, 2 / 3 → rimSystem).");
                return;
            }
            if (!TryFamily(fam, out family) || !type.AddFamilies.Contains(family))
            {
                _errors.Add(
                    $"{where}: family: {type.Name} family must be one of {string.Join(", ", type.AddFamilies.Select(FamilyNames.Name))}.");
                return;
            }
        }
        string? target = type.Name == "system" ? "SYSTEMSD"
            : GameDefinitions.LoadedSd.FirstOrDefault(f => _sd[f].Header.FamilyMin <= family
            && family < _sd[f].Header.FamilyMax && type.Files.Contains(f));
        if (target is null || (type.Name != "system" && !type.AddFamilies.Contains(family)))
        {
            _errors.Add(
                $"{where}: family: required for a new {type.Name} (one of {string.Join(", ", type.AddFamilies.Select(FamilyNames.Name))}), or use from.");
            return;
        }
        if (sourceFile is not null
            && sourceFile != target)
        {
            _errors.Add(
            $"{where}: from: '{sourceFile}' records have another layout than family {FamilyNames.Name(family)}.");
            return;
        }

        SdTable table = _sd[target];
        uint index = target == "SYSTEMSD"
            ? Enumerable.Range(100, 200).Select(i => (uint)i).FirstOrDefault(i => table.Find(i) is null)
            : Math.Max(table.Peak, table.Records.Count == 0 ? 0 : table.Records.Max(r => r.Index)) + 1;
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

        if (target == "SYSTEMSD" && source is null
            && !e.TryGetProperty("sector", out _))
        {
            _errors.Add($"{where}: sector: required on add.");
        }

        SetFields(mod, e, key, words, where);
    }

    void SetProducer(SdEditRecord words, JsonElement v, string where)
    {
        (uint, uint)? pair = v.GetString() switch
        {
            "none" => None,
            "shipyard" => Shipyard,
            "training" => Training,
            "construction" => Construction,
            _ => null
        };
        if (pair is null)
        {
            _errors.Add($"{where}: producer: one of none, shipyard, training, construction.");
        }
        else
        {
            words.Producer = pair.Value;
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
                if (p.Name == "name")
                {
                    if (p.Value.ValueKind == JsonValueKind.String
                        && p.Value.GetString()!.Trim().Length > 0)
                    {
                        _names[key] = p.Value.GetString()!.Trim();
                    }
                    else
                    {
                        _errors.Add($"{where}: name: a non-empty string.");
                    }
                }
                else if (p.Name == "picture")
                {
                    if (ModLoader.ModFile(mod.Dir, p.Value, [".png"], where, "picture",
                        _errors) is { } full)
                    {
                        _pictures[key] = full;
                    }
                }
                else if (p.Name == "model")
                {
                    if (ModLoader.ModFile(mod.Dir, p.Value, [".glb", ".gltf"], where, "model",
                        _errors) is { } full)
                    {
                        _models[key] = full;
                    }
                }
                else if (p.Name == "description")
                {
                    if (p.Value.ValueKind == JsonValueKind.String)
                    {
                        _descriptions[key] = p.Value.GetString()!;
                    }
                    else
                    {
                        _errors.Add($"{where}: description: a string.");
                    }
                }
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
                if (f.Ref)
                {
                    if (value.ValueKind != JsonValueKind.String)
                    {
                        _errors.Add($"{where}: {name}: a record id string.");
                        continue;
                    }
                    if (FullId(mod, value.GetString()!, where) is { } refId)
                    {
                        _refs.Add((key.File, key.Index, f.Name,
                        refId, $"{where}: {name}"));
                    }

                    continue;
                }
                if (!TryNumber(value, f.U16 ? 65535 : int.MaxValue,
                    out uint n))
                {
                    _errors.Add(
                    $"{where}: {name}: a decimal JSON integer 0–{(f.U16 ? 65535 : int.MaxValue)}.");
                    continue;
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
        }
        // Weapon sums (shipped data: AttackStrength = sum of the four arcs, TotalAttackStrength = sum of
        // AttackStrength) follow the arcs when a mod sets an arc but not the sums.
        if (key.File is "CAPSHPSD" or "FIGHTSD"
            && set.Any(s => s.Split('.')[0] is "fore" or "aft" or "port" or "starboard"))
        {
            foreach ((string Name, SdField Fore, SdField Aft, SdField Port, SdField Starboard, SdField Range, SdField Attack) w in WeaponTypes)
            {
                if (!set.Contains($"attackStrength.{w.Name}"))
                {
                    words.Set(w.Attack,
                        words.Get(w.Fore) + words.Get(w.Aft) + words.Get(w.Port) + words.Get(w.Starboard));
                }
            }

            if (!set.Contains("totalAttackStrength"))
            {
                words.Set(SdField.TotalAttackStrength,
                    WeaponTypes.Aggregate(0u, (sum, w) => sum + words.Get(w.Attack)));
            }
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
