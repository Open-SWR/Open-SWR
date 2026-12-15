using System.Text.Json;
using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

/// <summary>Mod set part: applying the tables of a mod and building the final definitions.</summary>
sealed partial class ModSet
{
    void ApplyTable(ModManifest mod, string file, JsonElement e, string op, string type, string? id, string where)
    {
        if (id is null)
        {
            _errors.Add(
                $"{where}: id: required (table name, e.g. \"SYFCCRTB\", or parameter name, e.g. \"HyperdriveModifier\", or its decimal id).");
            return;
        }

        if (type is "generalParam" or "sideParam")
        {
            ApplyParam(mod, file, e, op, type, id, where);
        }
        else
        {
            ApplyIntOrSeedTable(mod, file, e, op, type, id, where);
        }
    }

    void ApplyParam(ModManifest mod, string file, JsonElement e, string op, string type, string id, string where)
    {
        if (op != "override")
        {
            _errors.Add($"{where}: op: parameters can only be overridden.");
            return;
        }

        bool general = type == "generalParam";
        List<ParamTableEntry> list = general ? _tb.General : _tb.Side;
        uint pid;
        bool known = general ? ParamIds.TryParse<GeneralParam>(id, out pid)
            : ParamIds.TryParse<SideParam>(id, out pid);
        int at = known ? list.FindIndex(p => p.ParamId == pid) : -1;
        if (at < 0)
        {
            _errors.Add(
                $"{where}: id: no {type} '{id}' in {(general ? "GNPRTB" : "SDPRTB")}; write the parameter name, e.g. {(general ? "CorePopulatedChance" : "MinorCharactersSmall")}, or its decimal id.");
            return;
        }

        int[] values = (int[])list[at].Values.Clone();
        if (e.TryGetProperty("value", out JsonElement one))
        {
            if (!TryNumber(one, int.MaxValue, out uint n))
            {
                _errors.Add($"{where}: value: an integer ≥ 0.");
                return;
            }

            Array.Fill(values, (int)n);
        }
        else if (e.TryGetProperty("values", out JsonElement many) && many.ValueKind == JsonValueKind.Array
            && many.GetArrayLength() == values.Length)
        {
            int i = 0;
            foreach (JsonElement v in many.EnumerateArray())
            {
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out values[i]))
                {
                    _errors.Add($"{where}: values[{i}]: an integer.");
                    return;
                }

                i++;
            }
        }
        else
        {
            _errors.Add($"{where}: value (every column) or values (array of {values.Length}) required.");
            return;
        }

        list[at] = list[at] with { Values = values };
        _tableOrigin[$"{(general ? "G" : "S")} {list[at].ParamId}"] = $"{mod.Id} {file}";
    }

    void ApplyIntOrSeedTable(ModManifest mod, string file, JsonElement e, string op, string type, string id,
        string where)
    {
        string name = id.ToUpperInvariant();
        bool seed = type == "seedTable";
        if (seed ? !_tb.SeedFamilies.ContainsKey(name) : !_tb.Tables.ContainsKey(name))
        {
            _errors.Add(
                $"{where}: id: no {type} '{id}' ({string.Join(", ", (seed ? _tb.SeedFamilies.Keys.AsEnumerable() : _tb.Tables.Keys).Order())}).");
            return;
        }

        if (op != "replace")
        {
            _errors.Add($"{where}: op: tables can only be replaced as a whole.");
            return;
        }

        if (!e.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array
            || entries.GetArrayLength() == 0)
        {
            _errors.Add($"{where}: entries: a non-empty array.");
            return;
        }

        var raw = new List<RawEntry>();
        int k = 0;
        foreach (JsonElement x in entries.EnumerateArray())
        {
            string at = $"{where}: entries[{k++}]";
            if (x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("key", out JsonElement keyEl)
                || keyEl.ValueKind != JsonValueKind.Number || !keyEl.TryGetInt32(out int key))
            {
                _errors.Add($"{at}: key: an integer.");
                continue;
            }

            // A bad base id is already reported: 0 keeps the resolver from reporting it again.
            object? Value(JsonElement v, string field)
            {
                switch (v.ValueKind)
                {
                    case JsonValueKind.String:
                        return (object?)FullId(mod, v.GetString()!, where) ?? 0;
                    case JsonValueKind.Null:
                        return null;
                    case JsonValueKind.Number when v.TryGetInt32(out int i):
                        return i;
                    default:
                        _errors.Add($"{at}: {field}: must be an integer, a record id or null.");
                        return 0;
                }
            }

            if (seed)
            {
                uint count = 1;
                if (x.TryGetProperty("count", out JsonElement c) && !TryNumber(c, 1000, out count))
                {
                    _errors.Add($"{at}: count: an integer 0–1000.");
                }

                if (!x.TryGetProperty("items", out JsonElement items) || items.ValueKind != JsonValueKind.Array
                    || items.GetArrayLength() == 0)
                {
                    _errors.Add($"{at}: items: a non-empty array (first item = container ship / fleet id, or null).");
                    continue;
                }

                raw.Add(new RawEntry(key, null, count,
                    items.EnumerateArray().Select((it, j) => Value(it, $"items[{j}]")).ToArray()));
            }
            else
            {
                raw.Add(new RawEntry(key, x.TryGetProperty("value", out JsonElement v) ? Value(v, "value") : 0, 0,
                    []));
            }
        }

        _tables[name] = (type, raw, where);
        _tableOrigin[name] = $"{mod.Id} {file}";
    }

    /// <summary>
    /// Resolves references, sets added systems' families, builds the definitions. Origins: record id
    /// (<see cref="FamilyNames.BaseId"/>) or table name gives where it was last changed.
    /// </summary>
    public (GameDefinitions, Dictionary<string, string>) Finish(IReadOnlyList<ModManifest> mods)
    {
        foreach ((string file, uint index, SdField field, string? id, string? where) in _refs)
        {
            SdEditRecord? words = _sd[file].Find(index);
            // The referring record was removed later.
            if (words is null)
            {
                continue;
            }

            if (!_ids.TryGetValue(id, out (string File, uint Index) target))
            {
                _errors.Add($"{where}: no record '{id}'.");
                continue;
            }

            if (target.File != "SECTORSD")
            {
                _errors.Add($"{where}: '{id}' is not a sector.");
                continue;
            }

            words.Set(field, target.Index);
        }
        var sectors = _sd["SECTORSD"].Records.ToDictionary(r => r.Index, r => r.Get(SdField.SectorGroup));
        foreach ((string File, uint Index) key in _addedSystems)
        {
            if (_sd["SYSTEMSD"].Find(key.Index) is { } words)
            {
                bool core = sectors.TryGetValue(words.Get(SdField.SystemSector), out uint group)
                    && group == SectorRecord.CoreGroup;
                words.Family = core ? Families.CoreSystem : Families.RimSystem;
            }
        }

        uint Resolve(object? v, string where)
        {
            switch (v)
            {
                case null:
                    return 0;
                case int i:
                    return (uint)i;
                case string id when _ids.TryGetValue(id, out (string File, uint Index) key):
                    return RefOf(key);
                default:
                    _errors.Add($"{where}: no record '{v}'.");
                    return 0;
            }
        }
        foreach ((string name, (string type, List<RawEntry>? entries, string? where)) in _tables)
        {
            if (type == "seedTable")
            {
                // The fields of unknown meaning take the values every entry and item of the install's seed tables
                // has.
                _tb.SeedFamilies[name] = entries.Select((x, i) => new SeedFamilyTableEntry((uint)i + 1, 1, x.Key,
                    x.Count, 1,
                    x.Items.Select((it, j) => new SeedItem(1, 0,
                    new SdRef(Resolve(it, $"{where}: entries[{i}].items[{j}]")))).ToArray())).ToList();
            }
            else
            {
                _tb.Tables[name] = entries.Select((x, i) => new TableEntry((uint)i + 1, 1, x.Key,
                    (int)Resolve(x.Value, $"{where}: entries[{i}].value"))).ToList();
            }
        }

        var defs = GameDefinitions.Build(_sd.ToDictionary(x => x.Key, x => x.Value.ToBytes()), _tb,
            mods.Select(m => (m.Id, m.Version)).ToList(),
            _names.ToDictionary(x => RefOf(x.Key), x => x.Value),
            _pictures.ToDictionary(x => RefOf(x.Key), x => x.Value),
            _descriptions.ToDictionary(x => RefOf(x.Key), x => x.Value),
            _models.ToDictionary(x => RefOf(x.Key), x => x.Value),
            mods.LastOrDefault(m => m.GalaxyPicture is not null)?.GalaxyPicture);
        var origins = new Dictionary<string, string>(_tableOrigin);
        foreach (((string File, uint Index) key, string? where) in _origin)
        {
            origins[FamilyNames.BaseId(RefOf(key))] = where;
        }

        return (defs, origins);
    }
}
