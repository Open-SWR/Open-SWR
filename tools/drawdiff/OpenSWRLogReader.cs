using System.Globalization;
using System.Text.Json;
using OpenSWR.Data;

namespace OpenSWR.DrawDiff;

/// <summary>Reader for the openswr draw log (godot/DrawLog.cs): positions are screen coordinates already.</summary>
public static class OpenSWRLogReader
{
    /// <param name="lines">Lines of the draw log.</param>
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
