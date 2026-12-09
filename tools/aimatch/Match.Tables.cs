using System.Globalization;
using System.Text;
using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>Match runner part: result tables per topic.</summary>
public static partial class Match
{
    /// <summary>One game's clock step times: 99th percentile and slowest step with its day.</summary>
    public static string TickLine(GameResult r)
    {
        if (r.Ticks is not { Count: > 0 } ticks)
        {
            return "  tick ms: none";
        }

        var sorted = ticks.Select(t => t.Ms).Order().ToList();
        (int Day, double Ms) worst = ticks.MaxBy(t => t.Ms);
        return string.Create(CultureInfo.InvariantCulture,
            $"  tick ms: p99 {Percentile(sorted, 0.99):F1}, max {worst.Ms:F1} (day {worst.Day})");
    }

    /// <summary>Clock step times over all games: percentiles, slowest step, steps over 50 / 100 / 250 ms.</summary>
    public static string TickTable(IReadOnlyList<GameResult> results)
    {
        var all = results.SelectMany(r => r.Ticks ?? []).Select(t => t.Ms).Order().ToList();
        if (all.Count == 0)
        {
            return "clock step ms: none\n";
        }

        int Over(double ms) => all.Count(x => x > ms);
        return string.Create(CultureInfo.InvariantCulture,
            $"clock step ms over {all.Count} steps: mean {all.Average():F2}, p50 {Percentile(all, 0.5):F2}, p99 {Percentile(all, 0.99):F1}, p99.9 {Percentile(all, 0.999):F1}, max {all[^1]:F1}; over 50 ms {Over(50)}, over 100 ms {Over(100)}, over 250 ms {Over(250)}\n") + PartTable(results);
    }

    /// <summary>
    /// The OpenSWR AI's decision times over all games: the whole decision and each part (mean, p99, max).
    /// </summary>
    static string PartTable(IReadOnlyList<GameResult> results)
    {
        var games = results.Where(r => r.Parts is { Count: > 0 }).Select(r => r.Parts!).ToList();
        if (games.Count == 0)
        {
            return "";
        }

        var text = new System.Text.StringBuilder();
        void Line(string name, IEnumerable<double> times)
        {
            var sorted = times.Order().ToList();
            text.Append(string.Create(CultureInfo.InvariantCulture,
                $"  {name,-12} mean {sorted.Average():F2}, p99 {Percentile(sorted, 0.99):F1}, max {sorted[^1]:F1}\n"));
        }
        text.Append($"openswr decision ms over {games.Sum(g => g.Values.Min(t => t.Count))} decisions\n");
        Line("whole",
            games.SelectMany(g => Enumerable.Range(0, g.Values.Min(t => t.Count))
            .Select(i => g.Values.Sum(t => t[i]))));
        foreach (string name in games.SelectMany(g => g.Keys).Distinct())
        {
            Line(name,
            games.SelectMany(g => g.GetValueOrDefault(name) ?? []));
        }

        return text.ToString();
    }

    static double Percentile(List<double> sorted,
        double p) => sorted[Math.Min(sorted.Count - 1, (int)(p * sorted.Count))];

    /// <summary>The production category of a unit or facility type, null for anything else.</summary>
    internal static ProductCategory? Category(uint type) => Family.Of(type) switch
    {
        >= Families.CapitalShip and < Families.Fighter => ProductCategory.CapitalShips,
        >= Families.Fighter and < Families.Headquarters => ProductCategory.Fighters,
        >= Families.Troop and < Families.CapitalShip => ProductCategory.Troops,
        >= Families.SpecialForce and < Families.Mission => ProductCategory.SpecialForces,
        >= Families.Shipyard and < Families.ManufacturingEnd => ProductCategory.ProductionFacilities,
        Families.Mine => ProductCategory.Mines,
        Families.Refinery => ProductCategory.Refineries,
        >= Families.IonCannon and < Families.Shipyard => ProductCategory.DefenceFacilities,
        _ => null,
    };

    /// <summary>
    /// Assault losses (version 6): per side, value band (under 20, 20-60, above 60), border / interior and orbit, the
    /// count, the average troops the loser had there the day before and the average troops landed.
    /// </summary>
    public static string AssaultTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("systems lost to troop assault (value for the loser; troops the day before; troops landed)");
        text.AppendLine(
            $"  {"loser",-8} {"value",-7} {"place",-9} {"orbit",-6} {"count",6} {"troops before",14} {"landed",7}");
        static string Band(int v) => v < 20 ? "<20" : v <= 60 ? "20-60" : ">60";
        var rows = results.SelectMany(r => r.AssaultLosses.Select(a => (Who: a.Loser == r.OpenSWR ? "openswr"
            : "original", a))).ToList();
        foreach (IGrouping<(string Who, string, bool Border, bool Orbit), (string Who, AssaultLoss a)> g
            in rows.GroupBy(x => (x.Who, Band(x.a.Value), x.a.Border, x.a.Orbit))
                     .OrderBy(g => g.Key.Who).ThenBy(g => g.Key.Item2).ThenBy(g => g.Key.Border)
                     .ThenBy(g => g.Key.Orbit))
        {
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {g.Key.Who,-8} {g.Key.Item2,-7} {(g.Key.Border ? "border" : "interior"),-9} {(g.Key.Orbit ? "yes" : "no"),-6} {g.Count(),6} {g.Average(x => x.a.TroopsBefore),14:F1} {g.Average(x => x.a.Landed),7:F1}"));
        }

        foreach (string who in new[] { "openswr", "original" })
        {
            var mine = rows.Where(x => x.Who == who).ToList();
            text.AppendLine(
                $"  {who} lost by value: <20 {mine.Count(x => x.a.Value < 20)}, 20-60 {mine.Count(x => x.a.Value is >= 20 and <= 60)}, >60 {mine.Count(x => x.a.Value > 60)}");
        }
        foreach (string who in new[] { "openswr", "original" })
        {
            if (rows.Where(x => x.Who == who).ToList() is { Count: > 0 } lost)
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {who} lost: owner fighters before {lost.Average(x => x.a.FightersBefore):F1} (none {100.0 * lost.Count(x => x.a.FightersBefore == 0) / lost.Count:F0} %), guns before {lost.Average(x => x.a.GunsBefore):F1} (none {100.0 * lost.Count(x => x.a.GunsBefore == 0) / lost.Count:F0} %), battle in the 3 days before {100.0 * lost.Count(x => x.a.BattleBefore) / lost.Count:F0} %"));
            }
        }
        // Version 7: openswr losses by whether the system was a covered defence target the day before.
        foreach (bool d in new[] { true, false })
        {
            var g = rows.Where(x => x.Who == "openswr" && x.a.Defended == d).ToList();
            if (g.Count > 0)
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  openswr {(d ? "defended" : "not defended")}: {g.Count} (>60 {g.Count(x => x.a.Value > 60)}), troops before {g.Average(x => x.a.TroopsBefore):F1}, landed {g.Average(x => x.a.Landed):F1}"));
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Facilities and unused maintenance (version 6): per checkpoint day that is a multiple of 100, per side, the
    /// average Usable shipyards and production facilities (shipyards, training facilities, construction yards) and the
    /// unused share of the maintenance capacity (1 - allocated / capacity).
    /// </summary>
    public static string FacilityTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("facilities and unused maintenance (averages per game)");
        text.AppendLine(
            $"  {"day",5} {"openswr yards",14} {"prod fac",9} {"unused",7}   {"original yards",15} {"prod fac",9} {"unused",7}");
        IOrderedEnumerable<int> days = results.SelectMany(r => r.Checkpoints.Select(c => c.Day))
            .Where(d => d % 100 == 0).Distinct()
            .Order();
        foreach (int day in days)
        {
            var at = results.Select(r => (r, c: r.Checkpoints.FirstOrDefault(c => c.Day == day)))
                .Where(x => x.c is not null).ToList();
            SideStats Mine((GameResult r, Checkpoint? c) x) => x.r.OpenSWR == Owner.Alliance ? x.c!.Alliance
                : x.c!.Empire;
            SideStats Theirs((GameResult r, Checkpoint? c) x) => x.r.OpenSWR == Owner.Alliance ? x.c!.Empire
                : x.c!.Alliance;
            static double Unused(SideStats s) => s.Capacity <= 0 ? 0 : 1 - (double)s.Allocated / s.Capacity;
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {day,5} {at.Average(x => Mine(x).Shipyards),14:F1} {at.Average(x => Mine(x).ProductionFacilities),9:F1} {at.Average(x => Unused(Mine(x))),7:P0}   "
                + $"{at.Average(x => Theirs(x).Shipyards),15:F1} {at.Average(x => Theirs(x).ProductionFacilities),9:F1} {at.Average(x => Unused(Theirs(x))),7:P0}"));
        }
        return text.ToString();
    }

    /// <summary>
    /// Per checkpoint day that is a multiple of 100: the rows of the given side's (openswr or original) average
    /// numbers.
    /// </summary>
    static IEnumerable<(int Day, List<SideStats> Mine,
        List<SideStats> Theirs)> Hundreds(IReadOnlyList<GameResult> results)
    {
        foreach (int day in results.SelectMany(r => r.Checkpoints.Select(c => c.Day)).Where(d => d % 100 == 0)
            .Distinct().Order())
        {
            var at = results.Select(r => (r, c: r.Checkpoints.FirstOrDefault(c => c.Day == day)))
                .Where(x => x.c is not null).ToList();
            yield return (day, [.. at.Select(x => x.r.OpenSWR == Owner.Alliance ? x.c!.Alliance : x.c!.Empire)],
                [.. at.Select(x => x.r.OpenSWR == Owner.Alliance ? x.c!.Empire : x.c!.Alliance)]);
        }
    }

    /// <summary>Where the troops are (version 7): averages per game every 100 days, per side.</summary>
    public static string TroopTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("where the troops are (averages per game; defended / staging: openswr only)");
        text.AppendLine(
            $"  {"day",5} | {"openswr defended",16} {"staging",8} {"other gar",9} {"fleets",7} {"enroute",8} | {"original garrisons",18} {"fleets",7} {"enroute",8}");
        foreach ((int day, List<SideStats> mine, List<SideStats>? theirs) in Hundreds(results))
        {
            double A(List<SideStats> l, Func<TroopSplit, int> f) => l.Average(x => x.Split is null ? 0 : f(x.Split));
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {day,5} | {A(mine, x => x.Defended),16:F1} {A(mine, x => x.Staging),8:F1} {A(mine, x => x.Garrisons),9:F1} {A(mine, x => x.Fleets),7:F1} {A(mine, x => x.Enroute),8:F1} | "
                + $"{A(theirs, x => x.Garrisons + x.Defended + x.Staging),18:F1} {A(theirs, x => x.Fleets),7:F1} {A(theirs, x => x.Enroute),8:F1}"));
        }
        return text.ToString();
    }

    /// <summary>
    /// Economy (version 7): mines, refineries, their allocation, free raw / energy slots, unused maintenance; averages
    /// per game.
    /// </summary>
    public static string EconomyTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine(
            "economy (averages per game; mine / refinery allocated of capacity; free raw / energy slots in own "
            + "systems)");
        foreach (string who in new[] { "openswr", "original" })
        {
            text.AppendLine($"  {who}");
            text.AppendLine(
                $"  {"day",5} {"mines",6} {"refin",6} {"mine alloc",11} {"ref alloc",11} {"free raw",9} {"free energy",12} {"unused maint",13}");
            foreach ((int day, List<SideStats> mine, List<SideStats>? theirs) in Hundreds(results))
            {
                List<SideStats> l = who == "openswr" ? mine : theirs;
                double A(Func<EconomyStats, int> f) => l.Average(x => x.Economy is null ? 0 : f(x.Economy));
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {day,5} {A(e => e.Mines),6:F1} {A(e => e.Refineries),6:F1} {$"{A(e => e.MineAllocated):F0}/{A(e => e.MineCapacity):F0}",11} {$"{A(e => e.RefineryAllocated):F0}/{A(e => e.RefineryCapacity):F0}",11} "
                    + $"{A(e => e.FreeRaw),9:F1} {A(e => e.FreeEnergy),12:F1} {l.Average(x => x.Capacity <= 0 ? 0 : 1 - (double)x.Allocated / x.Capacity),13:P0}"));
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Fighters and carrier room (version 7): existing fighters, the fighter capacity of the existing capital ships and
    /// its free room.
    /// </summary>
    public static string FighterTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("fighters and carrier room (averages per game)");
        text.AppendLine(
            $"  {"day",5} | {"openswr fighters",16} {"capacity",9} {"free room",10} | {"original fighters",17} {"capacity",9} {"free room",10}");
        foreach ((int day, List<SideStats> mine, List<SideStats>? theirs) in Hundreds(results))
        {
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {day,5} | {mine.Average(x => x.Fighters),16:F1} {mine.Average(x => x.FighterCapacity),9:F1} {mine.Average(x => x.FighterRoom),10:F1} | "
                + $"{theirs.Average(x => x.Fighters),17:F1} {theirs.Average(x => x.FighterCapacity),9:F1} {theirs.Average(x => x.FighterRoom),10:F1}"));
        }

        return text.ToString();
    }

    /// <summary>
    /// Role mixes (version 8): averages per game every 100 days, per side (see <see cref="RoleMix"/>).
    /// </summary>
    public static string RoleTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine(
            "role mix (averages per game; fleet maintenance by main role; fighters, troops by main role; guns, "
            + "shields; high-value border systems gunned)");
        foreach ((string who, Owner side) in new[] { "openswr",
            "original" }.SelectMany(w => new[] { Owner.Alliance, Owner.Empire }.Select(s => (w, s))))
        {
            text.AppendLine($"  {who} (openswr {side})");
            text.AppendLine(
                $"  {"day",5} {"line",6} {"screen",6} {"carr",6} {"trans",6} {"intd",6} {"bomb",6} | {"intc",5} {"bmbr",5} {"supr",5} | {"garr",5} {"asslt",5} | {"guns",5} {"shld",5} {"hv-gunned",10}");
            foreach ((int day, List<SideStats> mine, List<SideStats>? theirs)
                in Hundreds([.. results.Where(r => r.OpenSWR == side)]))
            {
                var l = (who == "openswr" ? mine : theirs).Where(x => x.Roles is not null).Select(x => x.Roles!)
                    .ToList();
                if (l.Count == 0)
                {
                    continue;
                }

                double A(Func<RoleMix, int> f) => l.Average(f);
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {day,5} {A(x => x.Line),6:F0} {A(x => x.Screen),6:F0} {A(x => x.Carrier),6:F0} {A(x => x.Transport),6:F0} {A(x => x.Interdictor),6:F0} {A(x => x.Bombard),6:F0} | "
                    + $"{A(x => x.Interceptor),5:F1} {A(x => x.Bomber),5:F1} {A(x => x.Superiority),5:F1} | {A(x => x.Garrison),5:F1} {A(x => x.Assault),5:F1} | "
                    + $"{A(x => x.Guns),5:F1} {A(x => x.Shields),5:F1} {$"{A(x => x.GunnedHighValueBorder):F1}/{A(x => x.HighValueBorder):F1}",10}"));
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Production mix (version 6): maintenance of the units and facilities each side ordered, per 100 days, average per
    /// game.
    /// </summary>
    public static string ProductionTable(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("production mix: maintenance ordered per 100 days, average per game (units in brackets)");
        ProductCategory[] cats = Enum.GetValues<ProductCategory>();
        string Short(ProductCategory c) => c switch
        {
            ProductCategory.CapitalShips => "capital",
            ProductCategory.Fighters => "fighters",
            ProductCategory.Troops => "troops",
            ProductCategory.SpecialForces => "special",
            ProductCategory.ProductionFacilities => "prodfac",
            ProductCategory.Mines => "mines",
            ProductCategory.Refineries => "refineries",
            _ => "deffac",
        };
        foreach (string who in new[] { "openswr", "original" })
        {
            text.AppendLine($"  {who}");
            text.AppendLine($"  {"days",-10}" + string.Concat(cats.Select(c => $" {Short(c),14}")));
            int periods = results.SelectMany(r => r.Production.Keys.Select(k => k.Period)).DefaultIfEmpty(-1).Max() + 1;
            for (int p = 0; p < periods; p++)
            {
                var line = new StringBuilder($"  {$"{p * 100 + 1}-{p * 100 + 100}",-10}");
                foreach (ProductCategory c in cats)
                {
                    double m = 0;
                    double n = 0;
                    foreach (GameResult r in results)
                    {
                        Owner side = who == "openswr" ? r.OpenSWR : r.OpenSWR == Owner.Alliance ? Owner.Empire
                            : Owner.Alliance;
                        (int units, int maint) = r.Production.GetValueOrDefault((side, p, c));
                        (m, n) = (m + maint, n + units);
                    }
                    line.Append(string.Create(CultureInfo.InvariantCulture,
                        $" {$"{m / results.Count:F0} ({n / results.Count:F1})",14}"));
                }
                text.AppendLine(line.ToString());
            }
        }
        return text.ToString();
    }

    static (Owner Owner, bool Uprising, int OwnerTroops) Snapshot(StarSystem s) =>
        (s.Owner, s.Uprising, s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == s.Owner));

    /// <summary>
    /// The cause of an owner change, from the system's state after it (the runner is an observer: real state) and
    /// before it. Inferred classification (the sim keeps no cause): the system Destroyed gives destruction; the new
    /// owner holds the military control (only its troops are there) gives troops (assault or landing); else, with no
    /// troops of either side: the system was in Uprising before gives uprising, the old owner had troops there before
    /// the tick gives abandonment (all units gone), the new owner holds the support control gives diplomacy (support
    /// moved over the threshold); anything else gives other.
    /// </summary>
    public static ChangeCause Cause(StarSystem s, bool uprisingBefore, int ownerTroopsBefore)
    {
        if (s.Destroyed)
        {
            return ChangeCause.Destruction;
        }

        Owner military = s.Control.Military;
        if (military != Owner.None && military == s.Owner)
        {
            return ChangeCause.Troops;
        }

        if (military == Owner.None)
        {
            // An uprising that took the garrison counts as the uprising.
            if (uprisingBefore)
            {
                return ChangeCause.Uprising;
            }

            if (ownerTroopsBefore > 0)
            {
                return ChangeCause.Abandonment;
            }

            if (s.Control.Support == s.Owner)
            {
                return ChangeCause.Diplomacy;
            }
        }
        return ChangeCause.Other;
    }

    /// <summary>
    /// Owner changes by cause: per cause the systems the openswr side and the original side gained and lost, overall
    /// and per <paramref name="period"/> days.
    /// </summary>
    public static string CauseTable(IReadOnlyList<GameResult> results, int period = 200)
    {
        var text = new StringBuilder();
        var all = results.SelectMany(r => r.Changes.Select(c => (r.OpenSWR, c))).ToList();
        void Table(string title, IEnumerable<(Owner OpenSWR, OwnerChange Change)> rows)
        {
            var list = rows.ToList();
            text.AppendLine(title);
            text.AppendLine($"  {"cause",-12} {"openswr +",9} {"openswr -",9} {"original +",10} {"original -",10}");
            foreach (ChangeCause cause in Enum.GetValues<ChangeCause>())
            {
                var c = list.Where(x => x.Change.Cause == cause).ToList();
                Owner Other(Owner o) => o == Owner.Alliance ? Owner.Empire : Owner.Alliance;
                text.AppendLine(
                    $"  {cause,-12} {c.Count(x => x.Change.To == x.OpenSWR),9} {c.Count(x => x.Change.From == x.OpenSWR),9} "
                    + $"{c.Count(x => x.Change.To == Other(x.OpenSWR)),10} {c.Count(x => x.Change.From == Other(x.OpenSWR)),10}");
            }
        }
        Table("owner changes by cause (all games, all days)", all);
        int last = all.Count == 0 ? 0 : all.Max(x => x.c.Day);
        for (int from = 0; from <= last; from += period)
        {
            int f = from;
            Table($"days {f + 1}–{f + period}", all.Where(x => x.c.Day > f && x.c.Day <= f + period));
        }
        return text.ToString();
    }
}
