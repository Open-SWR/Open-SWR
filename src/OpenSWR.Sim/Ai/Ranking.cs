namespace OpenSWR.Sim.Ai;

/// <summary>Sort direction of a ranked list. The values are the original's direction codes (1, 2).</summary>
public enum RankOrder
{
    /// <summary>Not ranked.</summary>
    None,
    /// <summary>Smallest value first.</summary>
    Ascending,
    /// <summary>Largest value first.</summary>
    Descending
}

/// <summary>
/// Ranked list: candidates inserted one at a time in candidate order in front of
/// the first entry X comes before; before(X, Y) is X.value &lt; Y.value with Ascending, X.value &gt; Y.value with
/// Descending, and on equal values one UI draw, rand(10) &lt; 5. Then ranks 1, 2, ... in list order. Ascending sorts
/// small values first (the pick prefers large values).
/// </summary>
public sealed class RankedList
{
    readonly List<(object Key, int Value)> _entries = [];
    readonly Dictionary<object, int> _ranks = [];

    /// <summary>Ranks the candidates by value in the given order; ties are broken by the game's random roll.</summary>
    public RankedList(IEnumerable<(object Key, int Value)> candidates, RankOrder order, Func<int, int> rand)
    {
        foreach ((object Key, int Value) x in candidates)
        {
            int i = 0;
            while (i < _entries.Count && !Before(x.Value, _entries[i].Value))
            {
                i++;
            }

            _entries.Insert(i, x);
        }
        for (int i = 0; i < _entries.Count; i++)
        {
            _ranks[_entries[i].Key] = i + 1;
        }

        bool Before(int x, int y) => x < y ? order == RankOrder.Ascending : x > y ? order != RankOrder.Ascending
            : rand(10) < 5;
    }

    /// <summary>The ranked candidates, best first.</summary>
    public IReadOnlyList<(object Key, int Value)> Entries => _entries;
    /// <summary>The number of ranked candidates.</summary>
    public int Count => _entries.Count;
    /// <summary>The rank of a key, or none when it is not listed.</summary>
    public int? Rank(object key) => _ranks.TryGetValue(key, out int r) ? r : null;
    internal void Remove(object key) => _entries.RemoveAll(e => e.Key.Equals(key));
}

/// <summary>
/// The planner's list stack: the pick walks the first list, sums each key's
/// ranks over all lists (a key missing from any list is removed from the first list and skipped) and returns the
/// largest sum (strictly larger wins), removing it from the first list.
/// </summary>
public sealed class ListStack
{
    readonly List<RankedList> _lists = [];
    /// <summary>Adds a list to the rank-sum pick.</summary>
    public void Push(RankedList list) => _lists.Add(list);
    /// <summary>The number of lists.</summary>
    public int Count => _lists.Count;

    /// <summary>One rank-sum pick over the given lists, on a fresh stack.</summary>
    public static object? PickFrom(params RankedList[] lists)
    {
        var stack = new ListStack();
        foreach (RankedList l in lists)
        {
            stack.Push(l);
        }

        return stack.Pick();
    }

    /// <summary>The key with the best rank sum over all lists, or none.</summary>
    public object? Pick()
    {
        if (_lists.Count == 0)
        {
            return null;
        }

        RankedList first = _lists[0];
        object? best = null;
        int bestSum = 0;
        foreach ((object key, int _) in first.Entries.ToList())
        {
            int sum = 0;
            bool missing = false;
            foreach (RankedList l in _lists)
            {
                if (l.Rank(key) is { } r)
                {
                    sum += r;
                }
                else
                {
                    missing = true;
                }
            }

            if (missing)
            {
                first.Remove(key);
                continue;
            }

            if (best is null || sum > bestSum)
            {
                (best, bestSum) = (key, sum);
            }
        }
        if (best is not null)
        {
            first.Remove(best);
        }

        return best;
    }
}
