using System.Text.Json;

namespace OpenSWR.DrawDiff;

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
