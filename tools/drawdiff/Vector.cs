using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenSWR.DrawDiff;

/// <summary>
/// Test vectors: the records the diff reads, with every string "s" replaced by its hash "sh" and return addresses
/// dropped; no palettes, no pixel data. Works on both logs.
/// </summary>
public static class Vector
{
    static readonly HashSet<string> Kept =
    [
        "bm_new", "bm_free", "bm_blit", "bm_kblit", "bm_fill", "bm_draw", "bitblt", "bitmap", "dc", "paint", "select",
        "font", "brush", "pen",
        "textcolor", "drawtext", "rectangle", "moveto", "lineto", "ellipse",
    ];

    /// <summary>
    /// With a window: the state alive at its start comes first, reduced (live bitmap objects, the DCs used and their
    /// last selections, text colours, and each distinct placement draw between live objects once, after that state),
    /// then every kept record of the window. Draws before the window that show something are dropped.
    /// </summary>
    public static IEnumerable<string> Make(IEnumerable<string> lines, (long From, long To)? window = null)
    {
        var recs = Strings.Records(lines).Where(e => Strings.Str(e, "ev") is { } ev && Kept.Contains(ev)).ToList();
        if (recs.Count == 0)
        {
            yield break;
        }

        long t0 = T(recs[0]);
        bool inside(JsonElement e) => window is not { } w || (T(e) - t0 >= w.From && T(e) - t0 <= w.To);
        int start = recs.FindIndex(inside);
        int end = recs.FindLastIndex(inside);
        if (start < 0)
        {
            yield break;
        }

        foreach (int i in Before(recs, start))
        {
            yield return Write(recs[i]);
        }

        for (int i = start; i <= end; i++)
        {
            yield return Write(recs[i]);
        }
    }

    static long T(JsonElement e) => e.TryGetProperty("t", out JsonElement tp) && tp.ValueKind == JsonValueKind.Number
        ? tp.GetInt64() : 0;

    /// <summary>
    /// Indices of the records before <paramref name="start"/> the window needs: state first, then placement draws.
    /// </summary>
    static List<int> Before(List<JsonElement> recs, int start)
    {
        // Live object tag gives its bm_new.
        var bmNew = new Dictionary<string, int>();
        // Live tags that are canvases / sections not from a resource.
        var composite = new HashSet<string>();
        // bm_new of a section gives its CreateDIBSection bitmap record.
        var sectionOf = new Dictionary<int, int>();
        // That bitmap record gives the bm_new.
        var ownerOf = new Dictionary<int, int>();
        // GDI object gives the record defining it now.
        var def = new Dictionary<string, int>();
        var dcDef = new Dictionary<string, int>();
        var selects = new Dictionary<(string Dc, string Cat), (int Select, int? Def)>();
        var textColour = new Dictionary<string, int>();
        // Placement draws: B placed by / placing T (TraceReader edges), with the objects and DCs they need.
        var edges = new Dictionary<string, (int Index, string B, string T, bool Capture, string[] Bms, string[] Dcs)>();
        // DC gives the bitmap record selected in it.
        var selected = new Dictionary<string, int>();
        int? lastSection = null;
        // A DC target: the bitmap selected in it, else its kind (paint DCs of the many repaints collapse).
        string Target(string? dc) => dc is null ? "?" : selected.TryGetValue(dc, out int b) ? $"b{b}"
            : dcDef.TryGetValue(dc, out int d) ? Strings.Str(recs[d], "ev") + "/" + Strings.Str(recs[d], "kind") : "?";
        // The graph node of a DC target: the section object selected in it, else the DC itself.
        string Node(string? dc) => dc is not null && selected.TryGetValue(dc, out int b)
            && ownerOf.TryGetValue(b, out int o)
            ? Strings.Str(recs[o], "bm")! : "dc:" + dc;
        for (int i = 0; i < start; i++)
        {
            JsonElement e = recs[i];
            string ev = Strings.Str(e, "ev")!;
            string? S(string n) => Strings.Str(e, n);
            switch (ev)
            {
                case "bm_new":
                    bmNew[S("bm")!] = i;
                    if (S("res") is null
                        && S("kind") is "canvas" or "section")
                    {
                        composite.Add(S("bm")!);
                    }
                    else
                    {
                        composite.Remove(S("bm")!);
                    }

                    if (S("kind") == "section" && lastSection is { } ls)
                    {
                        sectionOf[i] = ls;
                        ownerOf[ls] = i;
                        lastSection = null;
                    }
                    break;
                case "bm_free":
                    bmNew.Remove(S("bm")!);
                    composite.Remove(S("bm")!);
                    break;
                case "bitmap":
                    def[S("obj")!] = i;
                    if (S("kind") == "section")
                    {
                        lastSection = i;
                    }

                    break;
                case "font":
                    def[S("font")!] = i;
                    break;
                case "brush" or "pen":
                    def[S("obj")!] = i;
                    break;
                case "dc" or "paint":
                    dcDef[S("dc")!] = i;
                    break;
                case "select":
                    if (Category(S("obj") ?? "") is { } cat)
                    {
                        selects[(S("dc")!, cat)] = (i,
                    def.TryGetValue(S("obj")!, out int d) ? d : null);
                    }

                    if (Category(S("obj") ?? "") == "bmp")
                    {
                        selected[S("dc")!] = def.TryGetValue(S("obj")!, out int b)
                        ? b : -1;
                    }

                    break;
                case "textcolor":
                    textColour[S("dc")!] = i;
                    break;
                case "bm_blit" or "bm_kblit" when composite.Contains(S("src") ?? ""):
                    {
                        int ox = Strings.Num(e, "dx") - Strings.Num(e, "sx"),
                            oy = Strings.Num(e, "dy") - Strings.Num(e, "sy");
                        edges[$"{ev}|{S("src")}|{bmNew[S("src")!]}|{S("dst")}|{(S("dst") is { } dt && bmNew.TryGetValue(dt, out int n) ? n : -1)}|{ox}|{oy}"] =
                            (i, S("src")!, S("dst") ?? "", ev == "bm_blit", [S("src")!, S("dst") ?? ""], []);
                        break;
                    }
                case "bm_draw" when composite.Contains(S("bm") ?? ""):
                    {
                        int ox = Strings.Num(e, "x") - Strings.Num(e, "sx"),
                            oy = Strings.Num(e, "y") - Strings.Num(e, "sy");
                        edges[$"{ev}|{S("bm")}|{bmNew[S("bm")!]}|{Target(S("dc"))}|{ox}|{oy}"] = (i, S("bm")!,
                            Node(S("dc")), false, [S("bm")!], [S("dc") ?? ""]);
                        break;
                    }
                // Only a section object's own DC places anything (TraceReader); one draw per distinct source, target
                // kind and offset.
                case "bitblt" when S("src") is { } src && selected.TryGetValue(src, out int sb)
                    && ownerOf.ContainsKey(sb):
                    {
                        int ox = Strings.Num(e, "x") - Strings.Num(e, "sx"),
                            oy = Strings.Num(e, "y") - Strings.Num(e, "sy");
                        bool inPlace = Strings.Num(e, "x") == Strings.Num(e, "sx")
                            && Strings.Num(e, "y") == Strings.Num(e, "sy");
                        edges[$"{ev}|{sb}|{Target(S("dst"))}|{ox}|{oy}|{inPlace}"] = (i,
                            Strings.Str(recs[ownerOf[sb]], "bm")!, Node(S("dst")), false, [],
                            [S("src")!, S("dst") ?? ""]);
                        break;
                    }
            }
        }

        // What the window refers to.
        var bms = new HashSet<string>();
        var dcs = new HashSet<string>();
        for (int i = start; i < recs.Count; i++)
        {
            foreach (string n in new[] { "bm", "src", "dst", "dc" })
            {
                if (Strings.Str(recs[i], n) is { } v)
                {
                    if (v.StartsWith("dc", StringComparison.Ordinal))
                    {
                        dcs.Add(v);
                    }
                    else
                    {
                        bms.Add(v);
                    }
                }
            }
        }
        // The placement draws those objects depend on: their draws into targets (and the targets' draws, onwards), and
        // the captures filling them from placed objects (and those objects' placement); the objects must still be the
        // same ones at the window start.
        var valid = edges.Values.Where(x => !x.Bms.Any(b => b != ""
            && !(bmNew.TryGetValue(b, out int n) && n < x.Index)) && x.Dcs.All(dcDef.ContainsKey)).ToList();
        var queue = new Queue<string>(bms.Concat(dcs.Select(Node)));
        var seen = new HashSet<string>(queue);
        var placement = new List<int>();
        while (queue.Count > 0)
        {
            string x = queue.Dequeue();
            foreach ((int Index, string B, string T, bool Capture, string[] Bms, string[] Dcs) e in valid)
            {
                string? next = e.B == x ? e.T : e.Capture && e.T == x ? e.B : null;
                if (next is null)
                {
                    continue;
                }

                placement.Add(e.Index);
                bms.UnionWith(e.Bms.Where(b => b != ""));
                dcs.UnionWith(e.Dcs);
                if (seen.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }
        placement = placement.Distinct().ToList();
        var keep = new HashSet<int>();
        foreach (string d in dcs)
        {
            if (dcDef.TryGetValue(d, out int i))
            {
                keep.Add(i);
            }

            if (textColour.TryGetValue(d, out int c))
            {
                keep.Add(c);
            }

            foreach (((string dc, string _), (int sel, int? defIndex)) in selects)
            {
                if (dc != d)
                {
                    continue;
                }

                keep.Add(sel);
                if (defIndex is not { } di)
                {
                    continue;
                }

                keep.Add(di);
                if (ownerOf.TryGetValue(di, out int owner))
                {
                    bms.Add(Strings.Str(recs[owner], "bm")!);
                }
            }
        }
        foreach (string b in bms)
        {
            if (!bmNew.TryGetValue(b, out int i))
            {
                continue;
            }

            keep.Add(i);
            if (sectionOf.TryGetValue(i, out int sec))
            {
                keep.Add(sec);
            }
        }
        // State in trace order, then the placement draws (they see the DC state of the window start).
        var result = keep.Order().ToList();
        result.AddRange(placement.Order());
        return result;
    }

    /// <summary>Kind of a selected GDI object: font, brush, pen, bmp; null for raw handles.</summary>
    static string? Category(string obj) =>
        obj.StartsWith("font", StringComparison.Ordinal) ? "font" :
        obj.StartsWith("brush", StringComparison.Ordinal) ? "brush" :
        obj.StartsWith("pen", StringComparison.Ordinal) ? "pen" :
        obj.StartsWith("bmp", StringComparison.Ordinal) ? "bmp" :
        obj.StartsWith("stock", StringComparison.Ordinal) && int.TryParse(obj[5..], out int n)
            ? n switch { <= 5 => "brush", <= 8 => "pen", >= 10 and <= 17 => "font", _ => null } : null;

    static string Write(JsonElement e)
    {
        using var ms = new MemoryStream();
        using (var j = new Utf8JsonWriter(ms))
        {
            j.WriteStartObject();
            foreach (JsonProperty p in e.EnumerateObject())
            {
                // Not read by the diff.
                if (p.Name is "ra" or "seq" or "rop" or "mode")
                {
                    continue;
                }

                if (p.Name == "s"
                    && p.Value.ValueKind == JsonValueKind.String)
                {
                    j.WriteString("sh",
                    Strings.Hash(p.Value.GetString()!));
                    continue;
                }
                p.WriteTo(j);
            }
            j.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
    /// <summary>"a..b" (ms from the first record).</summary>
    public static (long, long) ParseWindow(string s)
    {
        string[] parts = s.Split("..");
        if (parts.Length != 2)
        {
            throw new FormatException($"window '{s}': expected t0..t1 (ms)");
        }

        return (long.Parse(parts[0], CultureInfo.InvariantCulture), long.Parse(parts[1], CultureInfo.InvariantCulture));
    }
}
