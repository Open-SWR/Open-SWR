using System.Globalization;
using System.Text;
using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>Match runner part: checkpoint rows, CSV, mission names and the summary.</summary>
public static partial class Match
{
    static string Side(SideStats s) =>
        $"sys {s.Systems,3} fleets {s.Fleets,3} ships {s.CapitalShips,4} troops {s.Troops,4} battles {s.BattlesWon,3}/{s.BattlesLost,-3} cmds {s.Commands,5}";

    /// <summary>A checkpoint as a console row.</summary>
    public static string Row(Checkpoint c)
        => $"  day {c.Day,4} | Alliance {Side(c.Alliance)} | Empire {Side(c.Empire)}";

    /// <summary>Two CSV lines (Alliance, Empire) of a checkpoint.</summary>
    public static IEnumerable<string> Csv(Checkpoint c)
    {
        foreach ((Owner side, SideStats? s) in new[] { (Owner.Alliance, c.Alliance), (Owner.Empire, c.Empire) })
        {
            yield return string.Join(",", c.Game, c.Seed, c.OpenSWR, c.Day, side, s.Systems, s.Fleets, s.CapitalShips,
                s.Troops, s.BattlesWon, s.BattlesLost, s.Commands,
                s.Shipyards, s.ProductionFacilities, s.Capacity, s.Allocated,
                s.Split?.Defended, s.Split?.Staging, s.Split?.Garrisons, s.Split?.Fleets, s.Split?.Enroute,
                s.Economy?.Mines, s.Economy?.Refineries, s.Economy?.MineCapacity, s.Economy?.MineAllocated,
                s.Economy?.RefineryCapacity, s.Economy?.RefineryAllocated,
                s.Economy?.FreeRaw, s.Economy?.FreeEnergy, s.Fighters, s.FighterRoom, s.FighterCapacity);
        }
    }

    /// <summary>
    /// Mission kind names (family of the MISSNSD type). A star marks kinds the players do not order (movement, story).
    /// </summary>
    public static string MissionName(MissionKind kind) => kind switch
    {
        MissionKind.Diplomacy => "diplomacy",
        MissionKind.Espionage => "espionage",
        MissionKind.Research => "research",
        MissionKind.Reconnaissance => "reconnaissance",
        MissionKind.Recruitment => "recruitment",
        MissionKind.InciteUprising => "incite",
        MissionKind.SubdueUprising => "subdue",
        MissionKind.JediTraining => "jedi training",
        MissionKind.Rescue => "rescue",
        MissionKind.Abduction => "abduction",
        MissionKind.Assassination => "assassination",
        MissionKind.Sabotage => "sabotage",
        MissionKind.Move => "move*",
        MissionKind.Return => "return*",
        MissionKind.Autorouting => "autorouting*",
        MissionKind.Adrift => "adrift*",
        MissionKind.Palace => "palace*",
        MissionKind.Bounty => "bounty*",
        MissionKind.Dagobah => "dagobah*",
        MissionKind.Vacation => "vacation*",
        MissionKind.Pickup => "pickup*",
        _ => $"kind {(uint)kind}",
    };

    /// <summary>
    /// One line per mission kind: started, attempts succeeded / failed, success rate, missions foiled or ended early.
    /// </summary>
    public static string MissionTable(IEnumerable<KeyValuePair<MissionKind, MissionCount>> counts)
    {
        var text = new StringBuilder();
        text.AppendLine($"{"mission",-15} {"started",7} {"ok",5} {"failed",6} {"rate",6} {"foiled/early",12}");
        foreach ((MissionKind kind, MissionCount? c) in counts.OrderBy(x => x.Key))
        {
            int attempts = c.Succeeded + c.Failed;
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{MissionName(kind),-15} {c.Started,7} {c.Succeeded,5} {c.Failed,6} {(attempts == 0 ? "-" : $"{100.0 * c.Succeeded / attempts:F0}%"),6} {c.Ended,12}"));
        }
        return text.ToString();
    }

    /// <summary>
    /// Wins / losses / draws overall and per side played, the average end share of the owned systems, the wall time per
    /// game.
    /// </summary>
    public static string Summary(IReadOnlyList<GameResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("OpenSWR AI vs original AI");
        text.AppendLine(
            $"{"played as",-10} {"games",5} {"wins",5} {"losses",6} {"draws",5} {"avg share",9} {"avg wall",9}");
        void Line(string name, IReadOnlyList<GameResult> list)
        {
            if (list.Count == 0)
            {
                return;
            }

            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{name,-10} {list.Count,5} {list.Count(r => r.Won),5} {list.Count(r => r.Lost),6} {list.Count(r => r.Score == 0),5} {list.Average(r => r.OpenSWRShare),9:P1} {list.Average(r => r.Wall.TotalSeconds),8:F1}s"));
        }
        Line("Alliance", [.. results.Where(r => r.OpenSWR == Owner.Alliance)]);
        Line("Empire", [.. results.Where(r => r.OpenSWR == Owner.Empire)]);
        Line("all", results);
        var all = new SortedDictionary<MissionKind, MissionCount>();
        foreach (GameResult r in results)
        {
            foreach ((MissionKind kind, MissionCount? c) in r.Missions)
            {
                all[kind] = all.GetValueOrDefault(kind, new(0, 0, 0)) + c;
            }
        }

        text.AppendLine();
        text.AppendLine("openswr missions (all games; ok / failed = attempts by TaskStatus)");
        text.Append(MissionTable(all));
        text.AppendLine();
        text.Append(CauseTable(results));
        text.AppendLine();
        text.Append(AssaultTable(results));
        text.AppendLine();
        text.Append(ProductionTable(results));
        text.AppendLine();
        text.Append(FacilityTable(results));
        text.AppendLine();
        text.Append(TroopTable(results));
        text.AppendLine();
        text.Append(EconomyTable(results));
        text.AppendLine();
        text.Append(FighterTable(results));
        text.AppendLine();
        text.Append(RoleTable(results));
        return text.ToString();
    }
}
