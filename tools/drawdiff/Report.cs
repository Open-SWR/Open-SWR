using System.Text;

namespace OpenSWR.DrawDiff;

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
