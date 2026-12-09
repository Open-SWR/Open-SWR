using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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
    /// <summary>
    /// Decimal "r,g,b" (text colour, brush, pen of a line); "iN" = palette index; "none" = null brush / pen.
    /// </summary>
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
