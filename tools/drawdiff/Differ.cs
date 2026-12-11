namespace OpenSWR.DrawDiff;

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
            List<(Item Item, int Count)> right = bByGroup.Remove(ga.Key, out List<(Item Item, int Count)>? r) ? r : [];
            matched += MatchGroup(ga.Key, ga.ToList(), right, findings);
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
    /// Matches the draws of one group: exact records first, then the closest pairs; adds the findings and returns the
    /// draws matched.
    /// </summary>
    static int MatchGroup(string group, List<(Item Item, int Count)> left, List<(Item Item, int Count)> right,
        List<Finding> findings)
    {
        int matched = 0;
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
            {
                matched++;
                continue;
            }

            if (d.Count == 0)
            {
                findings.Add(new Finding("moved", group, x.Item, y.Item, x.Count, y.Count,
                    $"{x.Item.Position} -> {y.Item.Position}{delta}"));
            }
            else
            {
                findings.Add(new Finding("different", group, x.Item, y.Item, x.Count, y.Count,
                    string.Join(", ", d) + $" at {x.Item.Position} -> {y.Item.Position}{delta}"));
            }
        }
        foreach ((Item Item, int Count) x in left.Where(x => !usedA.Contains(x.Item)))
        {
            findings.Add(new Finding("missing", group, x.Item, null, x.Count, 0, x.Item.Describe()));
        }

        foreach ((Item Item, int Count) y in right.Where(y => !usedB.Contains(y.Item)))
        {
            findings.Add(new Finding("extra", group, null, y.Item, 0, y.Count,
                y.Item.Describe() + Scaled(y.Item)));
        }
        return matched;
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
