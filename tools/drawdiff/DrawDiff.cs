using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenSWR.Data;

namespace OpenSWR.DrawDiff;

/// <summary>
/// One drawn thing, normalised from either log: kind bitmap / text / fill / line. X / Y = screen position (null: not
/// resolved); W / H = drawn size. Attribute strings are compared as they are; null means the log has no value.
/// </summary>
public sealed class Item
{
    /// <summary>The kind of draw: bitmap, text, fill, line or ellipse.</summary>
    public required string Kind { get; init; }
    /// <summary>The install resource a bitmap comes from, null if it does not come from one.</summary>
    public string? Res { get; init; }
    /// <summary>
    /// Text: "length:first 4 bytes of SHA-256 (UTF-8) as a decimal number" (<see cref="Strings.Hash"/>); the match key.
    /// </summary>
    public string? TextHash { get; init; }
    /// <summary>Text as logged, null when the log holds only the hash.</summary>
    public string? Text { get; init; }
    /// <summary>Screen x, null when not resolved.</summary>
    public int? X { get; set; }
    /// <summary>Screen y, null when not resolved.</summary>
    public int? Y { get; set; }
    /// <summary>Drawn width.</summary>
    public int W { get; init; }
    /// <summary>Drawn height.</summary>
    public int H { get; init; }
    /// <summary>Bitmap source rect "sx,sy wxh".</summary>
    public string? Src { get; init; }
    /// <summary>The colour key of a bitmap draw, null when there is none.</summary>
    public int? Key { get; init; }
    /// <summary>The format flags of a text draw.</summary>
    public int? Fmt { get; init; }
    /// <summary>"height/weight/face".</summary>
    public string? Font { get; init; }
    /// <summary>RGB hex (text colour, brush, pen of a line); "iN" = palette index; "none" = null brush / pen.</summary>
    public string? Colour { get; init; }
    /// <summary>Outline pen of a filled rectangle.</summary>
    public string? Pen { get; init; }
    /// <summary>
    /// Where it was drawn (original: target bitmap or DC; openswr: node class). Context only, not compared.
    /// </summary>
    public string Where { get; set; } = "";
    /// <summary>ms since the first record of the log.</summary>
    public long T { get; init; }

    /// <summary>The key under which draws of one thing are grouped.</summary>
    public string Group => Kind switch
    {
        "bitmap" => $"bitmap {Res ?? "(not from the install)"}",
        "text" => $"text {TextHash}",
        _ => $"{Kind} {W}x{H}",
    };

    /// <summary>The compared attributes of the draw, in order.</summary>
    public IEnumerable<(string Name, string? Value)> Attributes()
    {
        yield return ("size", $"{W}x{H}");
        if (Kind == "bitmap")
        {
            yield return ("src", Src);
            yield return ("key", Key?.ToString(CultureInfo.InvariantCulture));
        }
        if (Kind == "text")
        {
            yield return ("fmt", Fmt?.ToString(CultureInfo.InvariantCulture));
            yield return ("font", Font);
        }
        yield return ("colour", Colour);
        if (Kind is "fill" or "ellipse")
        {
            yield return ("pen", Pen);
        }
    }

    /// <summary>The group and all compared attributes, without the position.</summary>
    public string Signature => Group + "|" + string.Join("|", Attributes().Select(a => a.Value));
    /// <summary>The signature and the position.</summary>
    public string Full => Signature + "|" + Position;
    /// <summary>The screen position as text, (?) when not resolved.</summary>
    public string Position => X is { } x && Y is { } y ? $"({x},{y})" : "(?)";

    /// <summary>The draw as one line of report text.</summary>
    public string Describe()
    {
        var s = new StringBuilder();
        if (Kind == "text")
        {
            s.Append(Text is null ? TextHash : Strings.Quote(Text)).Append(' ');
        }

        s.Append("at ").Append(Position);
        foreach ((string n, string? v) in Attributes())
        {
            if (v is not null)
            {
                s.Append(' ').Append(n).Append(' ').Append(v);
            }
        }

        return s.ToString();
    }
}

/// <summary>Text and JSON helpers of the trace reader and the report.</summary>
public static class Strings
{
    /// <summary>
    /// Length plus the first 4 bytes of SHA-256 over UTF-8 as a decimal number: vectors keep no original strings.
    /// </summary>
    public static string Hash(string s) =>
        $"{s.Length}:{BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(s)))}";

    /// <summary>The text as a JSON string literal.</summary>
    public static string Quote(string s) => JsonSerializer.Serialize(s);

    /// <summary>
    /// A number of the Frida trace: the tracer writes Win32 values (COLORREF, DrawText flags) as the original passed
    /// them, in hex. This is the one place drawdiff reads that form; everything it reports is decimal.
    /// </summary>
    public static uint TraceNumber(string text) =>
        uint.Parse(text.StartsWith("0x") ? text[2..] : text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>A colour as "red,green,blue" in decimal, the form both logs are compared in.</summary>
    public static string Rgb(uint red, uint green, uint blue) => $"{red},{green},{blue}";

    /// <summary>
    /// A COLORREF of the trace: an RGB colour as <see cref="Rgb"/>, or a palette index (PALETTEINDEX) as "iN".
    /// </summary>
    public static string? ColorRef(string? traced)
    {
        if (traced is null)
        {
            return null;
        }

        uint v = TraceNumber(traced);
        if (v >> 24 == 1)
        {
            return $"i{v % 65536}";
        }

        return Rgb(v % 256, v / 256 % 256, v / 65536 % 256);
    }

    /// <summary>An int property of a trace record, def when absent.</summary>
    public static int Num(JsonElement e, string name, int def = 0) =>
        e.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.Number
            ? (int)Math.Round(p.GetDouble())
            : def;

    /// <summary>A number property of a trace record, null when absent.</summary>
    public static double? Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;

    /// <summary>A string property of a trace record, null when absent.</summary>
    public static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    /// <summary>An int array property of a trace record, null when absent.</summary>
    public static int[]? Ints(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(x => (int)Math.Round(x.GetDouble())).ToArray() : null;

    /// <summary>Records of a JSON-lines log; lines that do not parse (a cut-off last line) are skipped.</summary>
    public static IEnumerable<JsonElement> Records(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonElement e;
            try
            { using var d = JsonDocument.Parse(line); e = d.RootElement.Clone(); }
            catch (JsonException) { continue; }
            if (e.ValueKind == JsonValueKind.Object)
            {
                yield return e;
            }
        }
    }

    /// <summary>Text hash of a record: "sh" (already hashed) or the hash of "s".</summary>
    public static (string? Hash, string? Text) TextOf(JsonElement e) =>
        Str(e, "sh") is { } h ? (h, null) : Str(e, "s") is { } s ? (Hash(s), s) : (null, null);
}

/// <summary>
/// Reader for the Frida draw trace of the original (tools/frida/draw_agent.js). Bitmap objects get screen origins where
/// the chain resolves (<see cref="Resolve"/>); GDI drawing takes its font / colours / brush / pen from the DC state at
/// the time.
/// </summary>
public sealed class TraceReader
{
    static readonly string Black = Strings.Rgb(0, 0, 0);
    static readonly string White = Strings.Rgb(255, 255, 255);
    /// <summary>The DrawText flag DT_CALCRECT.</summary>
    const int DrawTextCalcRect = 1024;

    /// <summary>
    /// A drawing target: a bitmap object, the screen, or a DC whose bitmap and position are not in the trace.
    /// </summary>
    sealed class Surf(string name, string kind, int w, int h, string? res)
    {
        /// <summary>The name and kind of the surface.</summary>
        public readonly string Name = name;
        /// <summary>The name and kind of the surface.</summary>
        public readonly string Kind = kind;
        /// <summary>The size of the surface.</summary>
        public readonly int W = w;
        /// <summary>The size of the surface.</summary>
        public readonly int H = h;
        /// <summary>The install resource the surface was made from, null if none.</summary>
        public readonly string? Res = res;
        /// <summary>Where the surface sits on the screen, null when not placed.</summary>
        public (int X, int Y)? Origin;
        /// <summary>The surface this origin was derived from (null: a screen root or not placed).</summary>
        public Surf? From;
        /// <summary>The surface is a screen root.</summary>
        public bool Root;
        /// <summary>The surface is a canvas or section not made from a resource.</summary>
        public bool Composite => Res is null && Kind is "canvas" or "section";
        /// <summary>The surface as report text.</summary>
        public string Describe() => Root ? $"screen ({Name})"
            : $"{Name} {Kind} {W}x{H}" + (Origin is { } o ? $" @({o.X},{o.Y})" : "");
    }

    sealed class Dc(string id, string kind)
    {
        /// <summary>The id and kind of the device context.</summary>
        public readonly string Id = id;
        /// <summary>The id and kind of the device context.</summary>
        public readonly string Kind = kind;
        /// <summary>The size of the context.</summary>
        public int W;
        /// <summary>The size of the context.</summary>
        public int H;
        /// <summary>The surface selected into the context and the one it owns.</summary>
        public Surf? Selected;
        /// <summary>The surface selected into the context and the one it owns.</summary>
        public Surf? Own;
        /// <summary>The current font.</summary>
        public string Font = SystemFont;
        /// <summary>The current text colour.</summary>
        public string TextColour = Black;
        /// <summary>The current brush and pen colours.</summary>
        public string Brush = White;
        /// <summary>The current brush and pen colours.</summary>
        public string Pen = Black;
        /// <summary>The current pen position.</summary>
        public int CurX;
        /// <summary>The current pen position.</summary>
        public int CurY;
    }

    /// <summary>
    /// B's origin in T's coordinates; Capture = opaque blit of a region of B into T (T taken from B).
    /// </summary>
    readonly record struct Edge(Surf B, Surf T, int Ox, int Oy, bool Capture);

    // Stock SYSTEM_FONT, the default font of a DC (LOGFONT height 16, weight 700).
    const string SystemFont = "16/700/System";

    readonly Dictionary<string, Surf> _bms = [];
    readonly Dictionary<string, Surf> _gdiBitmaps = [];
    readonly Dictionary<string, Dc> _dcs = [];
    readonly Dictionary<string, string> _fonts = [];
    readonly Dictionary<string, string> _brushes = [];
    readonly Dictionary<string, string> _pens = [];
    readonly List<Edge> _edges = [];
    readonly List<(Item Item, Surf Surf, int Lx, int Ly)> _items = [];
    string? _lastSection;
    long? _t0;

    /// <summary>Reads the draws of a trace, optionally only those inside a time window.</summary>
    public static List<Item> Read(IEnumerable<string> lines, (long From, long To)? window = null)
    {
        var r = new TraceReader();
        foreach (JsonElement e in Strings.Records(lines))
        {
            r.Add(e);
        }

        r.Resolve();
        var items = new List<Item>();
        foreach ((Item item, Surf? surf, int lx, int ly) in r._items)
        {
            if (window is { } w && (item.T < w.From || item.T > w.To))
            {
                continue;
            }

            if (surf.Origin is { } o)
            { item.X = o.X + lx; item.Y = o.Y + ly; }
            item.Where = surf.Describe();
            items.Add(item);
        }
        return items;
    }

    Surf Bm(string? tag) => tag is not null && _bms.TryGetValue(tag, out Surf? s) ? s
        : new Surf(tag ?? "?", "unknown", 0, 0, null);

    Dc DcOf(string? id)
    {
        id ??= "?";
        return _dcs.TryGetValue(id, out Dc? d) ? d : _dcs[id] = new Dc(id, "unknown");
    }

    Surf SurfOf(Dc d) => d.Selected ?? (d.Own ??= new Surf(d.Id, d.Kind, d.W, d.H, null));

    /// <summary>
    /// A paint DC that receives the backbuffer (a 640 x 480 section) unshifted (x == sx, y == sy) is the top-level
    /// window, at screen (0, 0); partial repaints included (Inferred: child windows never get the whole backbuffer
    /// copied in place).
    /// </summary>
    void ScreenIf(Surf b, Dc d, int x, int y, int sx, int sy)
    {
        if (d.Kind != "paint" || !b.Composite || b.Kind != "section" || (b.W, b.H) != (640, 480) || x != sx
            || y != sy)
        {
            return;
        }

        Surf s = SurfOf(d);
        s.Root = true;
        s.Origin = (0, 0);
    }

    void Add(JsonElement e)
    {
        string ev = Strings.Str(e, "ev") ?? "";
        long t = e.TryGetProperty("t", out JsonElement tp) && tp.ValueKind == JsonValueKind.Number ? tp.GetInt64() : 0;
        if (ev is "meta" or "hook" or "module")
        {
            return;
        }

        _t0 ??= t;
        t -= _t0.Value;
        switch (ev)
        {
            case "bm_new":
                {
                    string tag = Strings.Str(e, "bm")!;
                    string kind = Strings.Str(e, "kind")!;
                    Surf s = _bms[tag] = new Surf(tag, kind, Math.Abs(Strings.Num(e, "w")),
                        Math.Abs(Strings.Num(e, "h")),
                        Strings.Str(e, "res"));
                    // The DIB section's GDI bitmap is created just before the object (CreateDIBSection inside the
                    // constructor).
                    if (kind == "section" && _lastSection is not null)
                    {
                        _gdiBitmaps[_lastSection] = s;
                        _lastSection = null;
                    }
                    break;
                }
            case "bm_free":
                _bms.Remove(Strings.Str(e, "bm")!);
                break;
            case "bitmap":
                {
                    string obj = Strings.Str(e, "obj")!;
                    if (Strings.Str(e, "kind") == "section")
                    {
                        _lastSection = obj;
                    }

                    _gdiBitmaps[obj] = new Surf(obj, Strings.Str(e, "kind") ?? "bitmap", Math.Abs(Strings.Num(e, "w")),
                        Math.Abs(Strings.Num(e, "h")), null);
                    break;
                }
            case "dc":
                _dcs[Strings.Str(e, "dc")!] = new Dc(Strings.Str(e, "dc")!,
                Strings.Str(e, "kind") + (Strings.Str(e, "from") is { } f ? "<" + DcOf(f).Kind : ""));
                break;
            case "paint":
                {
                    int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                    _dcs[Strings.Str(e, "dc")!] = new Dc(Strings.Str(e, "dc")!, "paint")
                    {
                        W = r[2] - r[0],
                        H = r[3] - r[1]
                    };
                    break;
                }
            case "font":
                _fonts[Strings.Str(e,
                "font")!] = $"{Strings.Num(e, "height")}/{Strings.Num(e, "weight")}/{Strings.Str(e, "face")}";
                break;
            case "brush":
                _brushes[Strings.Str(e, "obj")!] = Strings.ColorRef(Strings.Str(e, "color"))!;
                break;
            case "pen":
                _pens[Strings.Str(e, "obj")!] = Strings.Num(e, "style") == 5 ? "none"
                : Strings.ColorRef(Strings.Str(e, "color"))!;
                break;
            case "select":
                Select(DcOf(Strings.Str(e, "dc")), Strings.Str(e, "obj") ?? "");
                break;
            case "textcolor":
                DcOf(Strings.Str(e, "dc")).TextColour = Strings.ColorRef(Strings.Str(e, "color"))
                ?? Black;
                break;
            case "bm_blit":
            case "bm_kblit":
                {
                    Surf b = Bm(Strings.Str(e, "src"));
                    Surf d = Bm(Strings.Str(e, "dst"));
                    int dx = Strings.Num(e, "dx"), dy = Strings.Num(e, "dy"), sx = Strings.Num(e, "sx"),
                        sy = Strings.Num(e, "sy");
                    _edges.Add(new Edge(b, d, dx - sx, dy - sy, ev == "bm_blit"));
                    if (b.Res is not null)
                    {
                        AddBitmap(b, d, dx, dy, sx, sy, Strings.Num(e, "w"), Strings.Num(e, "h"),
                        ev == "bm_kblit" ? Strings.Num(e, "key") : null, t);
                    }

                    break;
                }
            // bm_kdraw is skipped: it runs bm_kblit with the source's own key, and that call is traced too.
            case "bm_draw":
                {
                    Dc dc = DcOf(Strings.Str(e, "dc"));
                    Surf b = Bm(Strings.Str(e, "bm"));
                    Surf d = SurfOf(dc);
                    int x = Strings.Num(e, "x"), y = Strings.Num(e, "y"), sx = Strings.Num(e, "sx"),
                        sy = Strings.Num(e, "sy");
                    ScreenIf(b, dc, x, y, sx, sy);
                    _edges.Add(new Edge(b, d, x - sx, y - sy, false));
                    if (b.Res is not null)
                    {
                        AddBitmap(b, d, x, y, sx, sy, Strings.Num(e, "w"), Strings.Num(e, "h"), null,
                        t);
                    }

                    break;
                }
            case "bitblt":
                {
                    // A bitmap object's own DC copied to a window: places that object (the bm_draw copy is recorded
                    // above as well).
                    if (Strings.Str(e, "src") is not { } src || DcOf(src).Selected is not { Composite: true } b)
                    {
                        break;
                    }

                    Dc dc = DcOf(Strings.Str(e, "dst"));
                    int x = Strings.Num(e, "x"), y = Strings.Num(e, "y"), sx = Strings.Num(e, "sx"),
                        sy = Strings.Num(e, "sy");
                    ScreenIf(b, dc, x, y, sx, sy);
                    _edges.Add(new Edge(b, SurfOf(dc), x - sx, y - sy, false));
                    break;
                }
            case "bm_fill":
                {
                    Surf d = Bm(Strings.Str(e, "dst"));
                    Place(new Item
                    {
                        Kind = "fill",
                        W = Strings.Num(e, "w"),
                        H = Strings.Num(e, "h"),
                        Colour = $"i{Strings.Num(e, "c")}",
                        T = t
                    },
                        d, Strings.Num(e, "x"), Strings.Num(e, "y"));
                    break;
                }
            case "drawtext":
                {
                    int fmt = (int)Strings.TraceNumber(Strings.Str(e, "fmt")!);
                    // Measures, draws nothing.
                    if ((fmt & DrawTextCalcRect) != 0)
                    {
                        break;
                    }

                    Dc dc = DcOf(Strings.Str(e, "dc"));
                    int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                    (string? hash, string? text) = Strings.TextOf(e);
                    Place(new Item
                    {
                        Kind = "text",
                        TextHash = hash,
                        Text = text,
                        W = r[2] - r[0],
                        H = r[3] - r[1],
                        Fmt = fmt,
                        Font = dc.Font,
                        Colour = dc.TextColour,
                        T = t
                    },
                        SurfOf(dc), r[0], r[1]);
                    break;
                }
            case "rectangle":
                {
                    Dc dc = DcOf(Strings.Str(e, "dc"));
                    int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                    Place(new Item
                    {
                        Kind = "fill",
                        W = r[2] - r[0],
                        H = r[3] - r[1],
                        Colour = dc.Brush,
                        Pen = dc.Pen,
                        T = t
                    }, SurfOf(dc), r[0], r[1]);
                    break;
                }
            case "moveto":
                {
                    Dc dc = DcOf(Strings.Str(e, "dc"));
                    dc.CurX = Strings.Num(e, "x");
                    dc.CurY = Strings.Num(e, "y");
                    break;
                }
            case "lineto":
                {
                    Dc dc = DcOf(Strings.Str(e, "dc"));
                    int x = Strings.Num(e, "x");
                    int y = Strings.Num(e, "y");
                    Place(new Item
                    {
                        Kind = "line",
                        W = Math.Abs(x - dc.CurX),
                        H = Math.Abs(y - dc.CurY),
                        Colour = dc.Pen,
                        T = t
                    },
                        SurfOf(dc), Math.Min(x, dc.CurX), Math.Min(y, dc.CurY));
                    dc.CurX = x;
                    dc.CurY = y;
                    break;
                }
        }
    }

    void Select(Dc dc, string obj)
    {
        if (_fonts.TryGetValue(obj, out string? f))
        {
            dc.Font = f;
        }
        else if (_brushes.TryGetValue(obj, out string? b))
        {
            dc.Brush = b;
        }
        else if (_pens.TryGetValue(obj, out string? p))
        {
            dc.Pen = p;
        }
        else if (_gdiBitmaps.TryGetValue(obj, out Surf? s))
        {
            dc.Selected = s;
            if (!s.Composite)
            {
                dc.W = s.W;
                dc.H = s.H;
                dc.Selected = null;
                dc.Own = new Surf($"{dc.Id}:{s.Name}", $"{dc.Kind} {s.Kind}", s.W, s.H, null);
            }
        }
        else if (obj.StartsWith("stock", StringComparison.Ordinal) && int.TryParse(obj[5..], out int n))
        {
            switch (n)
            {
                case 0:
                    dc.Brush = White;
                    break;
                case 1:
                    dc.Brush = Strings.Rgb(192, 192, 192);
                    break;
                case 2:
                    dc.Brush = Strings.Rgb(128, 128, 128);
                    break;
                case 3:
                    dc.Brush = Strings.Rgb(64, 64, 64);
                    break;
                case 4:
                    dc.Brush = Black;
                    break;
                case 5:
                    dc.Brush = "none";
                    break;
                case 6:
                    dc.Pen = White;
                    break;
                case 7:
                    dc.Pen = Black;
                    break;
                case 8:
                    dc.Pen = "none";
                    break;
                case 13:
                    dc.Font = SystemFont;
                    break;
                case >= 10 and <= 17:
                    dc.Font = obj;
                    break;
            }
        }
        // Anything else (a raw handle: the DC's original bitmap / font put back) changes nothing that is drawn later.
    }

    void AddBitmap(Surf b, Surf d, int dx, int dy, int sx, int sy, int w, int h, int? key, long t)
    {
        // 0 = the full source: from sx / sy to the bitmap edge (Inferred).
        if (w == 0)
        {
            w = b.W - sx;
        }

        if (h == 0)
        {
            h = b.H - sy;
        }

        Place(new Item { Kind = "bitmap", Res = b.Res, W = w, H = h, Src = $"{sx},{sy} {w}x{h}", Key = key, T = t }, d,
            dx, dy);
    }

    void Place(Item item, Surf surf, int lx, int ly) => _items.Add((item, surf, lx, ly));

    /// <summary>
    /// Screen origins of the bitmap objects, to a fixed point. Forward: a composite (canvas / section) drawn into
    /// placed targets at one position only is at that position (canvas gives backbuffer gives screen). Backward: a
    /// canvas filled by an opaque blit of a region of a placed composite is at that region (a button canvas taking its
    /// background from the backbuffer, Inferred from the blit shape).
    /// </summary>
    void Resolve()
    {
        while (Step(forward: true) || Step(forward: false))
        { }
        Unplace();
    }

    /// <summary>
    /// A composite whose draws into placed targets disagree on its position (it was placed by the targets resolved
    /// first) is not placed, nor is anything placed from it.
    /// </summary>
    void Unplace()
    {
        var bad = _edges.Where(e => e.B.Composite && !e.B.Root && e.B.Origin is not null && e.T.Origin is not null)
            .GroupBy(e => e.B, e => (e.T.Origin!.Value.X + e.Ox, e.T.Origin!.Value.Y + e.Oy))
            .Where(g => g.Distinct().Count() > 1).Select(g => g.Key).ToList();
        var placed = _edges.SelectMany(e => new[] { e.B, e.T }).Distinct().Where(s => s.Origin is not null && !s.Root)
            .ToList();
        foreach (Surf s in bad)
        { s.Origin = null; s.From = null; }
        for (bool changed = bad.Count > 0; changed;)
        {
            changed = false;
            foreach (Surf s in placed.Where(s => s.Origin is not null && s.From is { Origin: null }))
            {
                s.Origin = null;
                s.From = null;
                changed = true;
            }
        }
    }

    bool Step(bool forward)
    {
        bool changed = false;
        IEnumerable<IGrouping<Surf, ((int, int) At, Surf From)>> groups = forward
            ? _edges.Where(e => e.B.Composite && e.B.Origin is null && e.T.Origin is not null)
                .GroupBy(e => e.B, e => (At: (e.T.Origin!.Value.X + e.Ox, e.T.Origin!.Value.Y + e.Oy), From: e.T))
            : _edges.Where(e => e.Capture && e.B.Composite && e.T.Composite && e.T.Origin is null
            && e.B.Origin is not null)
                .GroupBy(e => e.T, e => (At: (e.B.Origin!.Value.X - e.Ox, e.B.Origin!.Value.Y - e.Oy), From: e.B));
        foreach (IGrouping<Surf, ((int, int) At, Surf From)> g in groups.ToList())
        {
            var at = g.Select(x => x.At).Distinct().ToList();
            if (at.Count != 1)
            {
                continue;
            }

            g.Key.Origin = at[0];
            g.Key.From = g.First().From;
            changed = true;
        }
        return changed;
    }
}

/// <summary>Reader for the openswr draw log (godot/DrawLog.cs): positions are screen coordinates already.</summary>
public static class OpenSWRLogReader
{
    /// <param name="alias">openswr res id gives original res id (e.g. the other side's skin of the same frame).</param>
    public static List<Item> Read(IEnumerable<string> lines, IReadOnlyDictionary<string, string>? alias = null)
    {
        var items = new List<Item>();
        long? t0 = null;
        (int X, int Y) cur = (0, 0);
        foreach (JsonElement e in Strings.Records(lines))
        {
            long t = e.TryGetProperty("t", out JsonElement tp) && tp.ValueKind == JsonValueKind.Number
                ? tp.GetInt64()
                : 0;
            t0 ??= t;
            t -= t0.Value;
            string node = Strings.Str(e, "node") ?? "";
            switch (Strings.Str(e, "ev"))
            {
                case "bm_blit":
                case "bm_kblit":
                    {
                        // Art not from the install: its origin tag is the match key, never present in the original.
                        string? res = Strings.Str(e, "res") ?? (Strings.Str(e, "src") is { } tag ? "src:" + tag : null);
                        if (res is not null && alias is not null && alias.TryGetValue(res, out string? a))
                        {
                            res = a;
                        }

                        items.Add(new Item
                        {
                            Kind = "bitmap",
                            Res = res,
                            X = Strings.Num(e, "dx"),
                            Y = Strings.Num(e, "dy"),
                            W = Strings.Num(e, "dw"),
                            H = Strings.Num(e, "dh"),
                            Src = $"{Strings.Num(e, "sx")},{Strings.Num(e, "sy")} {Strings.Num(e, "w")}x{Strings.Num(e, "h")}",
                            Key = e.TryGetProperty("key", out _) ? Strings.Num(e, "key") : null,
                            Where = node,
                            T = t,
                        });
                        break;
                    }
                case "drawtext":
                    {
                        int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                        (string? hash, string? text) = Strings.TextOf(e);
                        int font = Strings.Num(e, "font");
                        items.Add(new Item
                        {
                            Kind = "text",
                            TextHash = hash,
                            Text = text,
                            X = r[0],
                            Y = r[1],
                            W = r[2] - r[0],
                            H = r[3] - r[1],
                            Fmt = Strings.Num(e, "fmt"),
                            Font = font switch
                            {
                                // Godot's own font (Label, Button, LineEdit, RichTextLabel, DrawString).
                                -1 => "?/?/godot",
                                TextLayout.SystemFont => "16/700/System",
                                >= 0 and < TextLayout.SystemFont
                                => $"{TextLayout.Height(font)}/{TextLayout.Weight(font)}/Arial",
                                _ => $"?/?/font{font}",
                            },
                            Colour = Strings.Str(e, "c"),
                            Where = node,
                            T = t,
                        });
                        break;
                    }
                case "rectangle":
                    {
                        int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                        string brush = Strings.Str(e, "brush") ?? "none";
                        if (Strings.Dbl(e, "a") is { } alpha)
                        {
                            brush += string.Create(CultureInfo.InvariantCulture,
                            $"@{alpha:0.##}");
                        }

                        items.Add(new Item
                        {
                            Kind = "fill",
                            X = r[0],
                            Y = r[1],
                            W = r[2] - r[0],
                            H = r[3] - r[1],
                            Colour = brush,
                            Pen = Strings.Str(e, "pen") ?? "none",
                            Where = node,
                            T = t,
                        });
                        break;
                    }
                // openswr only (galaxy map circles and arcs).
                case "ellipse":
                    {
                        int[] r = Strings.Ints(e, "r") ?? [0, 0, 0, 0];
                        items.Add(new Item
                        {
                            Kind = "ellipse",
                            X = r[0],
                            Y = r[1],
                            W = r[2] - r[0],
                            H = r[3] - r[1],
                            Colour = Strings.Str(e, "brush") ?? "none",
                            Pen = Strings.Str(e, "pen") ?? "none",
                            Where = node,
                            T = t,
                        });
                        break;
                    }
                case "moveto":
                    cur = (Strings.Num(e, "x"), Strings.Num(e, "y"));
                    break;
                case "lineto":
                    {
                        int x = Strings.Num(e, "x");
                        int y = Strings.Num(e, "y");
                        items.Add(new Item
                        {
                            Kind = "line",
                            X = Math.Min(x, cur.X),
                            Y = Math.Min(y, cur.Y),
                            W = Math.Abs(x - cur.X),
                            H = Math.Abs(y - cur.Y),
                            Colour = Strings.Str(e, "pen"),
                            Where = node,
                            T = t,
                        });
                        cur = (x, y);
                        break;
                    }
            }
        }
        return items;
    }
}

/// <summary>
/// One difference between the two logs, or a match: its class, the draws on each side and their counts.
/// </summary>
public sealed record Finding(string Class, string Group, Item? Original, Item? OpenSWR, int OriginalCount,
    int OpenSWRCount, string Detail);

/// <summary>The result of comparing two logs.</summary>
public sealed class Report
{
    /// <summary>Every finding.</summary>
    public required List<Finding> Findings { get; init; }
    /// <summary>Draws that match exactly.</summary>
    public int Matched { get; init; }
    /// <summary>Draws in the original log.</summary>
    public int OriginalDraws { get; init; }
    /// <summary>Distinct draws in the original log.</summary>
    public int OriginalUnique { get; init; }
    /// <summary>Original draws with a resolved screen position.</summary>
    public int OriginalPlaced { get; init; }
    /// <summary>Draws in the openswr log.</summary>
    public int OpenSWRDraws { get; init; }
    /// <summary>Distinct draws in the openswr log.</summary>
    public int OpenSWRUnique { get; init; }

    /// <summary>The number of findings of a class.</summary>
    public int Count(string cls) => Findings.Count(f => f.Class == cls);

    /// <summary>One line with the counts.</summary>
    public string Summary =>
        $"matched {Matched}, missing {Count("missing")}, extra {Count("extra")}, moved {Count("moved")}, different {Count("different")}";

    /// <summary>The full report as text.</summary>
    public string Text(string originalName = "original", string openSWRName = "openswr")
    {
        var s = new StringBuilder();
        s.AppendLine($"drawdiff: {originalName} vs {openSWRName}");
        s.AppendLine(
            $"original: {OriginalDraws} draws ({OriginalPlaced} placed), {OriginalUnique} unique; openswr: {OpenSWRDraws} draws, {OpenSWRUnique} unique");
        s.AppendLine(Summary);
        s.AppendLine(
            "unique records are compared; counts (xN) are how often each was drawn. Original positions (?) did not "
            + "resolve.");
        foreach (IGrouping<string, Finding> g in Findings.GroupBy(f => f.Group)
            .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            s.AppendLine().Append('[').Append(g.Key).Append(']');
            string? text = g.Select(f => f.Original?.Text ?? f.OpenSWR?.Text).FirstOrDefault(x => x is not null);
            if (text is not null)
            {
                s.Append(' ').Append(Strings.Quote(text));
            }

            s.AppendLine();
            foreach (Finding f in g.OrderBy(f => ClassOrder(f.Class)))
            {
                s.Append("  ").Append(f.Class.PadRight(10)).Append(f.Detail);
                if (f.Original is { } o)
                {
                    s.Append($"  [original x{f.OriginalCount} in {o.Where}]");
                }

                if (f.OpenSWR is { } r)
                {
                    s.Append($"  [openswr x{f.OpenSWRCount} in {r.Where}]");
                }

                s.AppendLine();
            }
        }
        return s.ToString();
    }

    static int ClassOrder(string c) => c switch { "different" => 0, "moved" => 1, "missing" => 2, _ => 3 };
}

/// <summary>Compares the draws of the original with those of openswr.</summary>
public static class Differ
{
    /// <summary>Matches the draws of the two logs and reports what is missing, extra, moved or different.</summary>
    public static Report Compare(IReadOnlyList<Item> original, IReadOnlyList<Item> openSWR)
    {
        List<(Item Item, int Count)> a = Unique(original);
        List<(Item Item, int Count)> b = Unique(openSWR);
        var findings = new List<Finding>();
        int matched = 0;
        var bByGroup = b.GroupBy(x => x.Item.Group).ToDictionary(g => g.Key, g => g.ToList());
        foreach (IGrouping<string, (Item Item, int Count)> ga in a.GroupBy(x => x.Item.Group))
        {
            var left = ga.ToList();
            List<(Item Item, int Count)> right = bByGroup.Remove(ga.Key, out List<(Item Item, int Count)>? r) ? r : [];
            // Exact records first.
            foreach ((Item Item, int Count) x in left.ToList())
            {
                int i = right.FindIndex(y => y.Item.Full == x.Item.Full);
                if (i < 0)
                {
                    continue;
                }

                matched++;
                left.Remove(x);
                right.RemoveAt(i);
            }
            // Then the closest pairs: same size first, then fewest differing attributes, then the shortest distance.
            var pairs = (from x in left
                         from y in right
                         let d = Differences(x.Item, y.Item)
                         orderby d.Any(n => n.StartsWith("size", StringComparison.Ordinal)) ? 1 : 0, d.Count,
                         Distance(x.Item, y.Item)
                         select (x, y, d)).ToList();
            var usedA = new HashSet<Item>();
            var usedB = new HashSet<Item>();
            foreach (((Item Item, int Count) x, (Item Item, int Count) y, List<string>? d) in pairs)
            {
                if (usedA.Contains(x.Item) || usedB.Contains(y.Item))
                {
                    continue;
                }

                usedA.Add(x.Item);
                usedB.Add(y.Item);
                bool placed = x.Item.X is not null && y.Item.X is not null;
                string delta = placed ? $" delta ({y.Item.X - x.Item.X},{y.Item.Y - x.Item.Y})" : "";
                // Position unknown on the original side, all else equal.
                if (d.Count == 0 && !placed)
                { matched++; continue; }
                if (d.Count == 0)
                {
                    findings.Add(new Finding("moved", ga.Key, x.Item, y.Item, x.Count, y.Count,
                        $"{x.Item.Position} -> {y.Item.Position}{delta}"));
                }
                else
                {
                    findings.Add(new Finding("different", ga.Key, x.Item, y.Item, x.Count, y.Count,
                        string.Join(", ", d) + $" at {x.Item.Position} -> {y.Item.Position}{delta}"));
                }
            }
            foreach ((Item Item, int Count) x in left.Where(x => !usedA.Contains(x.Item)))
            {
                findings.Add(new Finding("missing", ga.Key, x.Item, null, x.Count, 0, x.Item.Describe()));
            }

            foreach ((Item Item, int Count) y in right.Where(y => !usedB.Contains(y.Item)))
            {
                findings.Add(new Finding("extra", ga.Key, null, y.Item, 0, y.Count,
                    y.Item.Describe() + Scaled(y.Item)));
            }
        }
        foreach ((Item Item, int Count) y in bByGroup.Values.SelectMany(v => v))
        {
            findings.Add(new Finding("extra", y.Item.Group, null, y.Item, 0, y.Count,
                y.Item.Describe() + Scaled(y.Item)));
        }

        return new Report
        {
            Findings = findings,
            Matched = matched,
            OriginalDraws = original.Count,
            OriginalPlaced = original.Count(i => i.X is not null),
            OriginalUnique = a.Count,
            OpenSWRDraws = openSWR.Count,
            OpenSWRUnique = b.Count,
        };
    }

    /// <summary>
    /// The original never scales a bitmap: an openswr draw whose size is not its source size is flagged even without a
    /// match.
    /// </summary>
    static string Scaled(Item y) =>
        y.Kind == "bitmap" && y.Src is { } src && !src.EndsWith($" {y.W}x{y.H}", StringComparison.Ordinal)
        ? $" (scaled: drawn {y.W}x{y.H} from {src})" : "";

    static List<(Item Item, int Count)> Unique(IReadOnlyList<Item> items) =>
        items.GroupBy(i => i.Full).Select(g => (g.First(), g.Count())).ToList();

    static List<string> Differences(Item a, Item b) =>
        a.Attributes().Zip(b.Attributes()).Where(p => p.First.Value != p.Second.Value)
            .Select(p => $"{p.First.Name} {p.First.Value ?? "-"} -> {p.Second.Value ?? "-"}").ToList();

    static int Distance(Item a, Item b) =>
        a.X is { } ax && b.X is { } bx ? Math.Abs(ax - bx) + Math.Abs(a.Y!.Value - b.Y!.Value) : 0;
}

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
