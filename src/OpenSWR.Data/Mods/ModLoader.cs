using System.Text.Json;
using System.Text.RegularExpressions;
using OpenSWR.Data.Dat;

namespace OpenSWR.Data.Mods;

// Format (openswr's own design, not a reverse-engineered mechanic). Limits: checked by ModValidator.

/// <summary>A mod set that cannot be loaded: every error found (mod, file, record id, field, reason).</summary>
public sealed class ModLoadException(IReadOnlyList<string> errors) : Exception(string.Join(Environment.NewLine, errors))
{
    /// <summary>Every error found while loading, one text each.</summary>
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>mods/&lt;id&gt;/mod.json.</summary>
/// <param name="Id">Mod id, also the name of its folder.</param>
/// <param name="Name">Name shown in the mods screen.</param>
/// <param name="Version">Version text of the mod.</param>
/// <param name="Requires">Ids of the mods that must be enabled before this one.</param>
/// <param name="Conflicts">Ids of the mods that cannot be enabled together with this one.</param>
/// <param name="Dir">Absolute path of the mod's folder.</param>
/// <param name="GalaxyPicture">Absolute path of the mod's galaxy background PNG (mod.json "galaxyPicture"), or
/// null.</param>
public sealed record ModManifest(string Id, string Name, string Version, string[] Requires, string[] Conflicts,
    string Dir, string? GalaxyPicture = null);

/// <summary>
/// Layers mods over the install's definitions: SD records (add / override / remove, field-level merge), TB tables
/// (replace), GNPRTB / SDPRTB parameters (override). Records get string ids: install records
/// "base:&lt;family&gt;:&lt;index&gt;" (<see cref="FamilyNames.BaseId"/>), mod records "&lt;mod&gt;:&lt;name&gt;";
/// cross-references go by id. New records take the next free Index of their SD file (systems: the lowest free Index in
/// 100-299). The result is checked by <see cref="ModValidator"/>. With no mod enabled this is
/// <see cref="GameDefinitions.Load"/> unchanged.
/// </summary>
public static class ModLoader
{
    /// <param name="gameDir">The original game install folder.</param>
    /// <param name="modsDir">Folder holding one sub-folder per mod (named as the mod id).</param>
    /// <param name="enabled">Mod ids in load order.</param>
    /// <exception cref="ModLoadException">Any manifest, record or validation error.</exception>
    public static GameDefinitions Load(string gameDir, string modsDir, IReadOnlyList<string> enabled)
    {
        if (enabled.Count == 0)
        {
            return GameDefinitions.Load(gameDir);
        }

        var errors = new List<string>();
        List<ModManifest> mods = ReadManifests(modsDir, enabled, errors);
        if (errors.Count > 0)
        {
            throw new ModLoadException(errors);
        }

        var set = new ModSet(GameDefinitions.ReadSd(gameDir), GameDefinitions.ReadTb(gameDir), errors);
        foreach (ModManifest mod in mods)
        {
            set.Apply(mod);
        }

        if (errors.Count > 0)
        {
            throw new ModLoadException(errors);
        }

        (GameDefinitions defs, Dictionary<string, string>? origins) = set.Finish(mods);
        if (errors.Count > 0)
        {
            throw new ModLoadException(errors);
        }

        errors.AddRange(ModValidator.Validate(defs, origins));
        // The validator allows pictures 1-200; an unmodded install has fewer.
        var strategy = PeResources.Load(Path.Combine(gameDir, "STRATEGY.DLL"));
        foreach (SystemRecord s in defs.Systems.Where(s => s.Picture is >= 1 and <= SystemPictures.MaxPicture
            && SystemPictures.Bitmap(strategy, (int)s.Picture) is null))
        {
            string id = FamilyNames.BaseId(s.Common.Ref);
            errors.Add($"{origins.GetValueOrDefault(id) ?? id}: systemPicture: {s.Picture} has no system picture in this install.");
        }

        if (errors.Count > 0)
        {
            throw new ModLoadException(errors);
        }

        return defs;
    }

    /// <summary>
    /// Enabled ids from a comma / semicolon / whitespace separated list (env OPENSWR_MODS, settings [mods] enabled).
    /// </summary>
    public static List<string> ParseList(string? list) =>
        (list ?? "").Split([',', ';', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).ToList();

    static readonly Regex IdPattern = new("^[a-z0-9_-]+$");

    /// <summary>
    /// Every mod folder (with a mod.json) in <paramref name="modsDir"/>, by folder name; a manifest that cannot be read
    /// keeps the folder name as id and name (loading it then reports the error). For the mods screen.
    /// </summary>
    public static List<ModManifest> Available(string modsDir) =>
        !Directory.Exists(modsDir) ? [] : [.. Directory.GetDirectories(modsDir).Select(d => Path.GetFileName(d))
            .Where(id => File.Exists(Path.Combine(modsDir, id, "mod.json"))).OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => ReadManifests(modsDir, [id], []).FirstOrDefault()
            ?? new ModManifest(id, id, "", [], [], Path.Combine(modsDir, id)))];

    /// <summary>
    /// Largest width or height of a mod PNG: it is decoded to RGBA in memory, and a header can claim any size.
    /// </summary>
    const int MaxPictureSide = 4096;

    /// <summary>
    /// A file named by a mod (picture, model, galaxy picture): a path relative to the mod folder with one of
    /// <paramref name="extensions"/>, inside the folder, existing; PNGs must start with the PNG signature. Null + an
    /// error otherwise.
    /// </summary>
    internal static string? ModFile(string modDir, JsonElement value, string[] extensions, string where, string field,
        List<string> errors)
    {
        string? rel = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        string? full = rel is null ? null : Path.GetFullPath(Path.Combine(modDir, rel));
        string root = Path.GetFullPath(modDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (full is null || !extensions.Any(x => full.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add($"{where}: {field}: a {string.Join(" or ", extensions)} path relative to the mod folder.");
        }
        else if (!Inside(root, full))
        {
            errors.Add($"{where}: {field}: must lie inside the mod folder.");
        }
        else if (!File.Exists(full))
        {
            errors.Add($"{where}: {field}: file '{rel}' not found.");
        }
        else if (full.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && PngError(full, rel!) is { } badPng)
        {
            errors.Add($"{where}: {field}: {badPng}.");
        }
        else if ((full.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
            || full.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
            && new FileInfo(full).Length > MaxModelBytes)
        {
            errors.Add($"{where}: {field}: '{rel}' is larger than {MaxModelBytes / BytesPerMegabyte} MB.");
        }
        else if ((full.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
            || full.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)) && GltfFileError(full, root) is { } bad)
        {
            errors.Add($"{where}: {field}: '{rel}' {bad}.");
        }
        else
        {
            return full;
        }

        return null;
    }

    /// <summary>What is wrong with a mod PNG (read once), or null.</summary>
    static string? PngError(string full, string rel) => PngSize(full) switch
    {
        null => $"'{rel}' is not a PNG file",
        { } size when Math.Max(size.Width, size.Height) > MaxPictureSide =>
            $"'{rel}' is larger than {MaxPictureSide} pixels on a side (it is decoded to memory)",
        _ => null,
    };

    const long BytesPerMegabyte = 1048576;

    /// <summary>Largest mod model file: it is read whole into memory.</summary>
    const long MaxModelBytes = 64L * BytesPerMegabyte;

    /// <summary>Width of the install's galaxy bitmap; a mod's galaxy picture keeps its shape.</summary>
    const long GalaxyWidth = 607;

    /// <summary>Height of the install's galaxy bitmap.</summary>
    const long GalaxyHeight = 437;

    /// <summary>The lists of a .gltf file whose items may name a file by uri.</summary>
    static readonly string[] GltfUriLists = ["buffers", "images"];

    /// <summary>Whether the full path <paramref name="full"/> lies inside the folder <paramref name="root"/> (with its
    /// trailing separator).</summary>
    static bool Inside(string root, string full) => full.StartsWith(root,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// What is wrong with a .gltf or .glb model file, or null: its JSON is read (a .glb holds it in its first chunk)
    /// and its uris checked by <see cref="GltfUriError"/>.
    /// </summary>
    static string? GltfFileError(string model, string root)
    {
        byte[]? json = model.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
            ? GlbJson(model)
            : File.ReadAllBytes(model);
        if (json is null)
        {
            return "is not a binary glTF file";
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return "is not a glTF JSON file";
        }

        using (doc)
        {
            return doc.RootElement.ValueKind != JsonValueKind.Object
                ? "is not a glTF JSON file"
                : GltfUriError(doc.RootElement, model, root);
        }
    }

    /// <summary>
    /// The JSON chunk of a .glb file: a 12-byte header (magic "glTF", version, total length), then the first chunk's
    /// length at byte 12, its type "JSON" at byte 16 and its data from byte 20. Null when the file is not shaped so.
    /// </summary>
    static byte[]? GlbJson(string glb)
    {
        using FileStream f = File.OpenRead(glb);
        byte[] head = new byte[20];
        if (f.ReadAtLeast(head, head.Length, false) < head.Length || !head.AsSpan(0, 4).SequenceEqual("glTF"u8)
            || !head.AsSpan(16, 4).SequenceEqual("JSON"u8))
        {
            return null;
        }

        uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12));
        if (length > f.Length - head.Length)
        {
            return null;
        }

        byte[] json = new byte[length];
        f.ReadExactly(json);
        return json;
    }

    /// <summary>
    /// What is wrong with the buffer and image uris of a glTF JSON document, or null: each must be a data: URI or a
    /// relative path inside the mod folder <paramref name="root"/> (the engine opens them relative to the file,
    /// unchecked). The model and the files it names are read whole into memory, so together they must fit
    /// <see cref="MaxModelBytes"/>; named PNGs must fit <see cref="MaxPictureSide"/>.
    /// </summary>
    static string? GltfUriError(JsonElement gltf, string model, string root)
    {
        long total = new FileInfo(model).Length;
        foreach (string list in GltfUriLists)
        {
            if (!gltf.TryGetProperty(list, out JsonElement items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("uri", out JsonElement u))
                {
                    continue;
                }

                string uri = u.ValueKind == JsonValueKind.String ? u.GetString()! : u.ToString();
                if (u.ValueKind == JsonValueKind.String && uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string path = Uri.UnescapeDataString(uri);
                string full = path.Contains(':')
                    ? ""
                    : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(model)!, path));
                // A colon is a scheme or a drive: never a path relative to the mod folder.
                if (u.ValueKind != JsonValueKind.String || path.Contains(':') || !Inside(root, full))
                {
                    return $"names '{uri}' in {list}: only data: URIs and files inside the mod folder";
                }

                // A missing file is the engine's load error, not a risk.
                if (!File.Exists(full))
                {
                    continue;
                }

                total += new FileInfo(full).Length;
                if (full.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && PngSize(full) is { } size
                    && Math.Max(size.Width, size.Height) > MaxPictureSide)
                {
                    return $"names '{uri}', larger than {MaxPictureSide} pixels on a side (it is decoded to memory)";
                }
            }
        }

        return total > MaxModelBytes
            ? $"with the files it names is larger than {MaxModelBytes / BytesPerMegabyte} MB"
            : null;
    }

    /// <summary>Width and height from a PNG's IHDR chunk; null when the file is not a PNG.</summary>
    public static (int Width, int Height)? PngSize(string path)
    {
        byte[] head = new byte[24];
        using (FileStream f = File.OpenRead(path))
        {
            if (f.Read(head, 0, 24) < 24)
            {
                return null;
            }
        }

        ReadOnlySpan<byte> signature = [137, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];
        if (!head.AsSpan(0, 8).SequenceEqual(signature) || head[12] != 'I' || head[13] != 'H' || head[14] != 'D'
            || head[15] != 'R')
        {
            return null;
        }

        int w = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16));
        int h = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20));
        return w > 0 && h > 0 ? (w, h) : null;
    }

    /// <summary>
    /// Every install record a mod can name, one line each:
    /// "base:&lt;family&gt;:&lt;index&gt;&lt;tab&gt;type&lt;tab&gt;name" (name from TEXTSTRA.DLL), in SD file order.
    /// </summary>
    public static List<string> BaseIds(string gameDir)
    {
        var defs = GameDefinitions.Load(gameDir);
        return ModSet.BaseIds(defs, StringTable.All(PeResources.Load(Path.Combine(gameDir, "TEXTSTRA.DLL"))));
    }

    static List<ModManifest> ReadManifests(string modsDir, IReadOnlyList<string> enabled, List<string> errors)
    {
        var list = new List<ModManifest>();
        foreach (string id in enabled)
        {
            if (!IdPattern.IsMatch(id) || id == "base")
            {
                errors.Add($"{id}: mod id must be lower-case letters, digits, '_' or '-' and not 'base'.");
                continue;
            }

            if (list.Any(m => m.Id == id))
            {
                errors.Add($"{id}: enabled twice.");
                continue;
            }

            if (ReadManifest(modsDir, id, errors) is { } manifest)
            {
                list.Add(manifest);
            }
        }

        CheckRequiresConflicts(list, errors);
        return list;
    }

    /// <summary>The manifest of one mod, or null when mod.json is missing or cannot be parsed.</summary>
    static ModManifest? ReadManifest(string modsDir, string id, List<string> errors)
    {
        string dir = Path.Combine(modsDir, id);
        string path = Path.Combine(dir, "mod.json");
        if (!File.Exists(path))
        {
            errors.Add($"{id}: {path} not found.");
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonElement root = doc.RootElement;
            string? Str(string key) =>
                (root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String)
                    ? v.GetString()
                    : null;
            string[] Arr(string key) =>
                (root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
                    ? v.EnumerateArray().Select(x => x.GetString() ?? "").ToArray()
                    : [];
            if (Str("id") != id)
            {
                errors.Add($"{id} mod.json: id: must be \"{id}\" (the folder name).");
            }

            string? version = Str("version");
            if (string.IsNullOrWhiteSpace(version))
            {
                errors.Add($"{id} mod.json: version: required (a string, e.g. \"1.0\").");
            }

            string? galaxy = root.TryGetProperty("galaxyPicture", out JsonElement g)
                ? ModFile(dir, g, [".png"], $"{id} mod.json", "galaxyPicture", errors) : null;
            if (galaxy is not null && PngSize(galaxy) is var (w, h) && (w * GalaxyHeight != h * GalaxyWidth))
            {
                errors.Add(
                    $"{id} mod.json: galaxyPicture: {w}×{h} must have the galaxy's shape 607×437 (or a multiple, e.g. 1214×874).");
            }

            return new ModManifest(id, Str("name") ?? id, version ?? "", Arr("requires"), Arr("conflicts"), dir,
                galaxy);
        }
        catch (Exception e)
            when (e is JsonException or InvalidOperationException or ArgumentException or IOException
            or UnauthorizedAccessException)
        {
            errors.Add($"{id} mod.json: {e.Message}");
            return null;
        }
    }

    /// <summary>Every required mod must be enabled earlier; no conflicting mod may be enabled.</summary>
    static void CheckRequiresConflicts(List<ModManifest> list, List<string> errors)
    {
        for (int i = 0; i < list.Count; i++)
        {
            foreach (string r in list[i].Requires)
            {
                int at = list.FindIndex(m => m.Id == r);
                if (at < 0)
                {
                    errors.Add($"{list[i].Id} mod.json: requires: mod '{r}' is not enabled.");
                }
                else if (at > i)
                {
                    errors.Add(
                        $"{list[i].Id} mod.json: requires: mod '{r}' must come before '{list[i].Id}' in the load order.");
                }
            }

            foreach (string c in list[i].Conflicts)
            {
                if (list.Any(m => m.Id == c))
                {
                    errors.Add($"{list[i].Id} mod.json: conflicts: mod '{c}' is enabled too.");
                }
            }
        }
    }
}
