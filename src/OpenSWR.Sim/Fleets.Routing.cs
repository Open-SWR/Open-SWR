namespace OpenSWR.Sim;

/// <summary>Fleet rules part: autorouting.</summary>
public static partial class Fleets
{
    // Autorouting.

    /// <summary>
    /// Handler for Autorouting := 1: nothing for a Destroyed object; Completed characters / special forces go
    /// to manager 248 (<see cref="Prisoners.Autoroute"/>) and stop there. Seed: in production, the BuilderKey's system
    /// if it differs from the object's; Completed and EnrouteActive, DepDest unless it is the parent. In a system:
    /// destination search (flag 0, stay 1), none to DestroyedReason.NoDestination; Completed, another system and speed
    /// 0 to DestroyedReason.CannotTravel; else move there.
    /// </summary>
    internal static void OnAutorouting(GameState game, GameObject o)
    {
        if (o.Destroyed)
        {
            return;
        }

        bool completed = o.Completed;
        if (Family.Of(o.Type) is >= Families.MajorCharacter and < Families.Mission && completed)
        {
            if (o is Agent a)
            {
                Prisoners.Autoroute(game, a);
            }
            // 248: after the grouping.
            Story.Notified(game, o);
            return;
        }
        GameObject? seed = null;
        if (!completed)
        {
            if (o.System is { } here && o.BuilderKey?.System is { } builder && here != builder)
            {
                seed = builder;
            }
        }
        else if (o.EnrouteActive && o.Destination != o.Container)
        {
            seed = o.Destination;
        }

        if (o.System is not { } from)
        {
            return;
        }

        if (Search(game, o, from, seed, flag: false, stay: true) is not { } d)
        { Objects.Destroy(game, o, DestroyedReason.NoDestination); return; }
        if (completed && d.System != o.System && Orders.Speed(game, o) == 0)
        {
            Objects.Destroy(game, o, DestroyedReason.CannotTravel);
        }

        if (!o.Destroyed)
        {
            Move(game, o, d);
        }
    }

    /// <summary>
    /// Destination search, no RNG. Candidate test: sandbox side = owner, type CreateMoveMission for characters /
    /// special forces, else MoveObject, mode 3; with flag 0 the object's current parent refuses every category
    /// Refusal.DestinationClosed; the solver's choice is the result. Stages while nothing is found: 1 stay (if
    /// <paramref name="stay"/>): the parent chain; 2 the seed's chain (unless it is the parent); over the distance list
    /// of <paramref name="from"/>: 3 own unblockaded systems, 4 own Existing fleets per system, 5 own blockaded
    /// systems, 6 neutral systems, 7 (owner != 3) enemy systems. Stages 2-7 test with flag 0. Abodes (stage 1 / 2 skip)
    /// are not modelled.
    /// </summary>
    internal static GameObject? Search(GameState game, GameObject o, StarSystem from, GameObject? seed, bool flag,
        bool stay)
    {
        CommandType type = Family.Of(o.Type) is >= Families.MajorCharacter and < Families.Mission
            ? CommandType.CreateMoveMission : CommandType.MoveObject;
        GameObject? Test(GameObject candidate, bool f)
        {
            var sandbox = new Sandbox();
            // Flag 0 closes o's current parent.
            if (!f && o.Container is { } parent)
            {
                sandbox.Close(parent);
            }

            return Place(game, candidate, o.Type, o.Owner, type, sandbox, o);
        }
        if (stay && o.Container is { } p)
        {
            foreach (GameObject c in Chain(p))
            {
                if (Test(c, flag) is { } r)
                {
                    return r;
                }
            }
        }

        if (seed is not null && seed != o.Container)
        {
            foreach (GameObject c in Chain(seed))
            {
                if (Test(c, false) is { } r)
                {
                    return r;
                }
            }
        }

        IReadOnlyList<StarSystem> list = Distances(game, from);
        Owner own = o.Owner;
        IEnumerable<GameObject> candidates = list.Where(x => x.Owner == own && !x.Blockade).Cast<GameObject>()
            .Concat(list.SelectMany(x => x.Contents.OfType<Fleet>().Where(f => f.Owner == own && f.Existing)))
            .Concat(list.Where(x => x.Owner == own && x.Blockade))
            .Concat(list.Where(x => x.Owner == Owner.Neutral))
            .Concat(own == Owner.Neutral ? [] : list.Where(x => x.Owner == Systems.Opp(own)));
        foreach (GameObject c in candidates)
        {
            if (Test(c, false) is { } r)
            {
                return r;
            }
        }

        return null;

        // P if a capital ship, fleet or system; P's parent if P is a ship or fleet; P's grandparent if P is a ship.
        static IEnumerable<GameObject> Chain(GameObject p)
        {
            bool ship = Family.IsCapitalShip(p.Type);
            bool fleet = p is Fleet;
            if (ship || fleet || p is StarSystem)
            {
                yield return p;
            }

            if (!(ship || fleet) || p.Container is not { } q)
            {
                yield break;
            }

            yield return q;
            if (ship && q.Container is { } r)
            {
                yield return r;
            }
        }
    }

    /// <summary>Distance list size: one entry per possible system id.</summary>
    const int SystemIdCount = 200;
    /// <summary>Id of the first system: system ids run from here.</summary>
    const uint FirstSystemId = 100;
    /// <summary>Range size at or below which the CRT qsort uses its shortsort.</summary>
    const int QsortCutoff = 8;

    /// <summary>
    /// Distance list of a system: SystemIdCount entries (system, isqrt' distance) by id - FirstSystemId, null for ids
    /// without a system, sorted by the CRT qsort with comparator (non-null first, ascending distance, ties 0); the
    /// non-null entries in that order.
    /// </summary>
    internal static IReadOnlyList<StarSystem> Distances(GameState game, StarSystem a)
    {
        if (game.DistanceLists.TryGetValue(a, out IReadOnlyList<StarSystem>? list))
        {
            return list;
        }

        var entries = new (StarSystem? S, int D)[SystemIdCount];
        foreach (StarSystem b in game.Systems)
        {
            entries[b.Id - FirstSystemId] = (b, Orders.Distance(a, b));
        }

        Qsort(entries, (x, y) => (x.S, y.S) switch
        { (null, null) => 0, (null, _) => 1, (_, null) => -1, _ => x.D.CompareTo(y.D) });
        return game.DistanceLists[a] = [.. entries.Where(e => e.S is not null).Select(e => e.S!)];
    }

    /// <summary>
    /// The MSVC CRT qsort: shortsort (max to the end) for ranges &lt;= QsortCutoff, else median swap to lo, partition,
    /// the smaller part pushed, LIFO stack. Not stable; ties keep exactly this order.
    /// </summary>
    public static void Qsort<T>(T[] a, Comparison<T> cmp)
    {
        if (a.Length < 2)
        {
            return;
        }

        var stack = new Stack<(int, int)>();
        int lo = 0;
        int hi = a.Length - 1;
        while (true)
        {
            bool more = false;
            if (hi - lo + 1 <= QsortCutoff)
            {
                for (int h = hi; h > lo; h--)
                {
                    int max = lo;
                    for (int p = lo + 1; p <= h; p++)
                    {
                        if (cmp(a[p], a[max]) > 0)
                        {
                            max = p;
                        }
                    }

                    (a[max], a[h]) = (a[h], a[max]);
                }
            }
            else
            {
                int mid = lo + (hi - lo + 1) / 2;
                (a[mid], a[lo]) = (a[lo], a[mid]);
                int i = lo;
                int j = hi + 1;
                while (true)
                {
                    do
                    {
                        i++;
                    }
                    while (i <= hi && cmp(a[i], a[lo]) <= 0);
                    do
                    {
                        j--;
                    }
                    while (j > lo && cmp(a[j], a[lo]) >= 0);
                    if (j < i)
                    {
                        break;
                    }

                    (a[i], a[j]) = (a[j], a[i]);
                }
                (a[lo], a[j]) = (a[j], a[lo]);
                if (j - 1 - lo >= hi - i)
                {
                    if (lo + 1 < j)
                    {
                        stack.Push((lo, j - 1));
                    }

                    if (i < hi)
                    { lo = i; more = true; }
                }
                else
                {
                    if (i < hi)
                    {
                        stack.Push((i, hi));
                    }

                    if (lo + 1 < j)
                    { hi = j - 1; more = true; }
                }
            }
            if (more)
            {
                continue;
            }

            if (stack.Count == 0)
            {
                return;
            }

            (lo, hi) = stack.Pop();
        }
    }
}
