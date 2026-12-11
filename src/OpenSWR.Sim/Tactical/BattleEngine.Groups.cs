namespace OpenSWR.Sim;

/// <summary>Automatic battle engine part: formation of the attacker groups.</summary>
public static partial class BattleEngine
{
    /// <summary>Fighter slots of a side: the fighter formations at deploy and the HUD's fighter-group slots.</summary>
    internal const int FighterSlots = 4;

    /// <summary>
    /// Large-group size: a fighter formation is split into an empty slot only above this many units, and a computer
    /// group standing off above it surrounds instead.
    /// </summary>
    internal const int SplitAbove = 7;

    /// <summary>
    /// Groups at deploy, in the order of the side's group list. 1. Fighter formations: one per fighter class of
    /// the side's units (docked included, setup order); class order = the engine type index (Alliance X-, Y-, A-,
    /// B-wing; Empire = SdRef order), the used classes in slots 0, 1, ... of four (Inferred). Balancing: per slot with
    /// bookkeeping count 0 (slots 0 ... 3 in order), b = the first slot with the strictly largest count; above 7, m =
    /// count / 2 moves in the counts only; units move from the front of b's formation (Alliance m, Empire one) into a
    /// new formation appended to the side's group list for the slot; a drained formation stays.
    /// 2. Capital-ship groups from the side's non-fighter list sorted into turbolaser /
    /// ion only, any laser, unarmed, each by -(speed + 10000 * max range) ascending, ties by key.
    /// </summary>
    static void Deploy(Side side)
    {
        // The used classes take slots 0, 1, ... (Inferred).
        var classes = side.Units.Where(u => u.Type == TacticalUnitType.Fighter).GroupBy(u => u.Object.Type)
            .OrderBy(g => g.First().TypeIndex).ToList();
        int[] count = new int[Math.Max(FighterSlots, classes.Count)];
        var formation = new Group?[count.Length];
        for (int c = 0; c < classes.Count; c++)
        {
            (count[c], formation[c]) = (classes[c].Count(), AddGroup(side, true, classes[c]));
        }

        for (int slot = 0; slot < FighterSlots; slot++)
        {
            if (count[slot] != 0)
            {
                continue;
            }

            int b = 0;
            for (int j = 1; j < FighterSlots; j++)
            {
                if (count[j] > count[b])
                {
                    // First strictly largest bookkeeping count.
                    b = j;
                }
            }

            if (count[b] <= SplitAbove)
            {
                continue;
            }

            int m = count[b] / 2;
            // Bookkeeping only, whatever number of units moves.
            (count[slot], count[b]) = (m, count[b] - m);
            if (formation[b] is not { } src)
            {
                continue;
            }

            // From the front; Empire exactly one.
            var moved = src.Members.Take(side.Index == 0 ? m : 1).ToList();
            // A drained formation stays in the side's group list.
            src.Members.RemoveRange(0, moved.Count);
            if (moved.Count > 0)
            {
                formation[slot] = AddGroup(side, true, moved);
            }
        }
        CapitalGroups(side);
    }

    /// <summary>
    /// Sort the non-fighter list into turbolaser / ion only, any laser and unarmed lists, each by -(speed + 10000 * max
    /// range) ascending, ties by key.
    /// </summary>
    internal static (List<Unit> Heavy, List<Unit> Laser, List<Unit> Unarmed) SortCapital(Side side)
    {
        List<Unit> Sorted(Func<Unit, bool> pick)
            => [.. side.Ships.Where(pick).OrderBy(u => -(Speed(u, side) + 10000 * MaxRange(u))).ThenBy(u => u.Key)];
        bool Unarmed(Unit u) => !Has(u, 0) && !Has(u, 1) && !Has(u, 2);
        return (Sorted(u => !Unarmed(u) && !Has(u, 0)), Sorted(u => Has(u, 0)), Sorted(Unarmed));
    }

    /// <summary>
    /// Group count g of a list of n >= 1 units in slots lo ... hi: 1 for n &lt; 2, else the largest i &lt;= hi with i^2
    /// &lt;= n; hi - lo + 1 when that is &lt;= g.
    /// </summary>
    internal static int GroupCount(int n, int lo, int hi)
    {
        int g = 1;
        if (n >= 2)
        {
            for (int i = 1; i <= hi && i * i <= n; i++)
            {
                g = i;
            }
        }

        if (hi - lo + 1 <= g)
        {
            g = hi - lo + 1;
        }

        // A slot range exhausted (n1 + n2 > 7): one group (Inferred, unreachable with shipped fleets).
        return Math.Max(1, g);
    }

    /// <summary>
    /// Whether unit j of a list split into <paramref name="groups"/> groups of <paramref name="stride"/> starts the
    /// next group (the automatic and the tactical battle share it).
    /// </summary>
    internal static bool GroupStart(int j, int stride, int made, int groups) => j % stride == 0 && made < groups;

    /// <summary>
    /// The withdraw test: the enemy has strength and own / enemy is below the side's threshold or zero.
    /// </summary>
    internal static bool Outmatched(double own, double enemy, double threshold) => enemy > 0
        && (own / enemy < threshold || own / enemy == 0);

    static bool Has(Unit u, int w) => Enumerable.Range(0, 4).Any(a => u.Arcs[a, w] > 0);
    /// <summary>Max range: the largest range of a weapon type the unit has in some arc.</summary>
    internal static double MaxRange(Unit u)
        => Math.Max(Has(u, 1) ? u.IonRange : 0, Math.Max(Has(u, 0) ? u.LaserRange : 0, Has(u, 2) ? u.TlRange : 0));

    /// <summary>
    /// Capital-ship groups: the non-fighter list split into the turbolaser / ion, laser and unarmed lists, groups
    /// appended to the side's group list.
    /// </summary>
    internal static void CapitalGroups(Side side)
    {
        Group? current = null;
        foreach ((Unit unit, bool starts, int _) in CapitalSplit(SortCapital(side)))
        {
            if (starts)
            {
                current = AddGroup(side, false, []);
            }

            current!.Members.Add(unit);
            unit.Group = current;
        }
    }

    /// <summary>
    /// The capital-ship group split shared by the automatic battle, the tactical setup and the tactical rebuild: the
    /// turbolaser / ion list over slots 0 to 3, the laser list over n1 to n1 + 3 and the unarmed list over n1 + n2 to
    /// 7 (n1, n2 = the groups made from the lists before), each with <see cref="GroupCount"/> groups of stride n / g.
    /// Yields every unit in list order, whether it starts a new group, and the slot of the group it starts.
    /// </summary>
    internal static IEnumerable<(Unit Unit, bool Starts, int Slot)> CapitalSplit(
        (List<Unit> Heavy, List<Unit> Laser, List<Unit> Unarmed) lists)
    {
        List<Unit>[] order = [lists.Heavy, lists.Laser, lists.Unarmed];
        int lo = 0;
        for (int l = 0; l < order.Length; l++)
        {
            List<Unit> list = order[l];
            int n = list.Count;
            if (n == 0)
            {
                continue;
            }

            int hi = l < order.Length - 1 ? lo + 3 : 7;
            int g = GroupCount(n, lo, hi);
            int stride = n / g;
            int made = 0;
            for (int j = 0; j < n; j++)
            {
                bool starts = GroupStart(j, stride, made, g);
                yield return (list[j], starts, lo + made);
                if (starts)
                {
                    made++;
                }
            }

            lo += made;
        }
    }

    internal static Group AddGroup(Side side, bool formation, IEnumerable<Unit> members)
    {
        var g = new Group(formation);
        g.Members.AddRange(members);
        foreach (Unit u in g.Members)
        {
            u.Group = g;
        }

        side.Groups.Add(g);
        return g;
    }
}
