using System.Globalization;
using System.Text;
using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>
/// Measurement only, for the computer opponent's special-force economy: per side and slice the special forces by type
/// (count, on a mission, idle, lost), the missions created by kind and agent kind with decoys, and the retries (a
/// mission at an objective where the side had a foiled mission before) with their success and loss. An observer: reads
/// the real state once per day, draws nothing, writes nothing.
/// </summary>
public sealed class AgentRecorder
{
    static readonly Owner[] Sides = [Owner.Alliance, Owner.Empire];

    sealed class Run(Mission m, bool retry, int born)
    {
        /// <summary>The day the mission was first seen.</summary>
        public int Born { get; } = born;
        /// <summary>The mission.</summary>
        public Mission Mission { get; } = m;
        /// <summary>The mission kind.</summary>
        public MissionKind Kind { get; } = m.Kind;
        /// <summary>The side that owns the mission.</summary>
        public Owner Side { get; } = m.Owner;
        /// <summary>The team and the decoys.</summary>
        public List<GameObject> Members { get; } = [.. m.Team, .. m.Decoys];
        /// <summary>A special force is on the team.</summary>
        public bool ForceAgent { get; } = m.Team.Any(a => Family.IsSpecialForce(a.Type));
        /// <summary>The number of decoys.</summary>
        public int Decoys { get; } = m.Decoys.Count;
        /// <summary>The side had a foiled mission at this objective before.</summary>
        public bool Retry { get; } = retry;
        /// <summary>The mission succeeded.</summary>
        public bool Succeeded { get; set; }
        /// <summary>The mission ended.</summary>
        public bool Ended { get; set; }
        /// <summary>A member was destroyed or captured.</summary>
        public bool Lost { get; set; }
    }

    /// <summary>Per slice end day and side: type gives (count, on a mission, idle, lost within the slice).</summary>
    public Dictionary<(int Day,
        Owner Side), Dictionary<uint, (int Count, int OnMission, int Idle, int Lost)>> Forces
    { get; } = [];
    /// <summary>Per slice end day and side: (kind, special-force agent) gives (missions created, decoys).</summary>
    public Dictionary<(int Day,
        Owner Side), Dictionary<(MissionKind Kind, bool Force), (int Missions, int Decoys)>> Created
    { get; } = [];

    readonly Dictionary<Mission, Run> _runs = [];
    readonly List<Run> _all = [];
    readonly HashSet<(Owner, uint)> _foiled = [];
    readonly HashSet<GameObject> _alive = [];
    readonly Dictionary<(Owner Side, uint Type), int> _lost = [];

    /// <summary>Reads the state at the end of a game day and updates the counts.</summary>
    public void Day(GameState game, int length)
    {
        foreach (Mission m in game.Missions
            .Where(m => !_runs.ContainsKey(m) && m.Owner is Owner.Alliance or Owner.Empire
            && m.Kind >= MissionKind.Diplomacy && m.Team.Count + m.Decoys.Count > 0))
        {
            Run r = _runs[m] = new Run(m, m.Objective is { } o && _foiled.Contains((m.Owner, o.Ref)), game.Day);
            _all.Add(r);
        }
        foreach (Run r in _all.Where(r => !r.Ended))
        {
            Mission m = r.Mission;
            if (m.TaskStatus == MissionTaskStatus.Succeeded)
            {
                r.Succeeded = true;
            }

            if (r.Members.Any(x => !x.Existing || x is Character { Captured: true }))
            {
                r.Lost = true;
            }

            if (m.CompletionStatus == MissionCompletion.None && !m.Deleted)
            {
                continue;
            }

            r.Ended = true;
            if (m.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled
                && m.Objective is { } o)
            {
                _foiled.Add((r.Side, o.Ref));
            }
        }
        foreach (GameObject f in game.Created.Where(o => Family.IsSpecialForce(o.Type)
            && o.Owner is Owner.Alliance or Owner.Empire))
        {
            if (f.Existing)
            {
                _alive.Add(f);
            }
            else if (_alive.Remove(f))
            {
                _lost[(f.Owner, f.Type)] = _lost.GetValueOrDefault((f.Owner, f.Type)) + 1;
            }
        }
        if (game.Day % length != 0 || game.Day == 0)
        {
            return;
        }

        foreach (Owner side in Sides)
        {
            var onMission = game.Missions.Where(m => m.Owner == side && !m.Deleted
                && m.CompletionStatus == MissionCompletion.None).SelectMany(m => m.Team.Concat(m.Decoys)).ToHashSet();
            var mine = game.Created.Where(o => Family.IsSpecialForce(o.Type) && o.Owner == side && o.Existing).ToList();
            Dictionary<uint, (int Count, int OnMission, int Idle, int Lost)> table = Forces[(game.Day, side)] = [];
            foreach (uint type in mine.Select(o => o.Type)
                .Concat(_lost.Keys.Where(k => k.Side == side).Select(k => k.Type)).Distinct())
            {
                var of = mine.Where(o => o.Type == type).ToList();
                table[type] = (of.Count, of.Count(onMission.Contains), of.Count(o => !onMission.Contains(o)),
                    _lost.GetValueOrDefault((side, type)));
            }
            Dictionary<(MissionKind Kind, bool Force), (int Missions, int Decoys)> created =
                Created[(game.Day, side)] = [];
            foreach (IGrouping<(MissionKind Kind, bool ForceAgent), Run> g
                in _all.Where(r => r.Side == side && r.Born > game.Day - length && r.Born <= game.Day)
                .GroupBy(r => (r.Kind, r.ForceAgent)))
            {
                created[g.Key] = (g.Count(), g.Sum(r => r.Decoys));
            }
        }
        foreach ((Owner Side, uint Type) k in _lost.Keys.ToList())
        {
            _lost[k] = 0;
        }
    }

    /// <summary>
    /// The agent tables over the games (missions created, decoys, losses): per side played and figure, per slice the
    /// mean per game.
    /// </summary>
    public static string Tables(IReadOnlyList<(GameResult Result, AgentRecorder Recorder)> runs,
        Func<uint, string> typeName)
    {
        var text = new StringBuilder();
        int games = Math.Max(1, runs.Count);
        var days = runs.SelectMany(x => x.Recorder.Forces.Keys.Select(k => k.Day)).Distinct().Order().ToList();
        ForceTable(text, runs, typeName, days);
        CreatedTable(text, runs, days, games);
        RetryTable(text, runs, games);
        return text.ToString();
    }

    static string Who(GameResult r, Owner side) => side == r.OpenSWR ? "openswr" : "original";

    /// <summary>Special forces by type per side played and slice: count, on a mission, idle, lost.</summary>
    static void ForceTable(StringBuilder text, IReadOnlyList<(GameResult Result, AgentRecorder Recorder)> runs,
        Func<uint, string> typeName, List<int> days)
    {
        text.AppendLine(
            $"special forces by type (mean per game: count / on a mission / idle / lost in the slice), {runs.Count} games");
        foreach (string who in new[] { "openswr", "original" })
        {
            foreach (Owner played in Sides)
            {
                var mine = runs.Where(x => x.Result.OpenSWR == played).ToList();
                if (mine.Count == 0)
                {
                    continue;
                }

                Owner side = who == "openswr" ? played : Match.Other(played);
                text.AppendLine($"  {who} as {side} ({mine.Count} games)");
                var types = mine.SelectMany(x => x.Recorder.Forces.Where(e => e.Key.Side == side)
                    .SelectMany(e => e.Value.Keys)).Distinct().Order().ToList();
                foreach (uint type in types)
                {
                    var line = new StringBuilder($"    {typeName(type),-28}");
                    foreach (int day in days)
                    {
                        var v = mine.Select(x => x.Recorder.Forces.GetValueOrDefault((day,
                            side))?.GetValueOrDefault(type) ?? default).ToList();
                        line.Append(string.Create(CultureInfo.InvariantCulture,
                            $" d{day} {v.Average(x => x.Count):F1}/{v.Average(x => x.OnMission):F1}/{v.Average(x => x.Idle):F1}/{v.Average(x => x.Lost):F1}"));
                    }
                    text.AppendLine(line.ToString());
                }
            }
        }

    }

    /// <summary>Missions created per kind and agent kind, and espionage per slice.</summary>
    static void CreatedTable(StringBuilder text, IReadOnlyList<(GameResult Result, AgentRecorder Recorder)> runs,
        List<int> days, int games)
    {
        text.AppendLine("missions created per kind and agent kind (per game, all slices; decoys per mission)");
        foreach (string who in new[] { "openswr", "original" })
        {
            text.AppendLine($"  {who}");
            var all = runs.SelectMany(x => x.Recorder.Created.Where(e => Who(x.Result, e.Key.Side) == who)
                .SelectMany(e => e.Value)).GroupBy(e => e.Key)
                .Select(g => (g.Key.Kind, g.Key.Force, Missions: g.Sum(e => e.Value.Missions),
                Decoys: g.Sum(e => e.Value.Decoys))).OrderBy(x => x.Kind).ThenBy(x => x.Force).ToList();
            foreach ((MissionKind Kind, bool Force, int Missions, int Decoys) x in all)
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"    {Match.MissionName(x.Kind),-16} {(x.Force ? "special force" : "character"),-14} {(double)x.Missions / games,8:F1} per game, decoys {(double)x.Decoys / Math.Max(1, x.Missions),5:F2}"));
            }
            // Espionage per slice.
            var line = new StringBuilder("    espionage per slice (SF + char):");
            foreach (int day in days)
            {
                int Count(bool force) => runs.Sum(x => x.Recorder.Created.Where(e => e.Key.Day == day
                    && Who(x.Result, e.Key.Side) == who)
                    .Sum(e => e.Value.GetValueOrDefault((MissionKind.Espionage, force)).Missions));
                line.Append(string.Create(CultureInfo.InvariantCulture,
                    $" d{day} {(double)Count(true) / games:F1}+{(double)Count(false) / games:F1}"));
            }
            text.AppendLine(line.ToString());
        }
    }

    /// <summary>First tries against retries after a foiled mission at the same objective.</summary>
    static void RetryTable(StringBuilder text, IReadOnlyList<(GameResult Result, AgentRecorder Recorder)> runs,
        int games)
    {
        text.AppendLine(
            "retries (a mission at an objective where the side had a foiled mission before; ended missions): success / "
            + "any member lost");
        foreach (string who in new[] { "openswr", "original" })
        {
            var ended = runs.SelectMany(x => x.Recorder._all.Where(r => r.Ended && Who(x.Result, r.Side) == who))
                .ToList();
            foreach ((string name, IEnumerable<Run>? set) in new[] { ("first tries", ended.Where(r => !r.Retry)),
                ("retries, no decoys", ended.Where(r => r.Retry && r.Decoys == 0)),
                ("retries with decoys", ended.Where(r => r.Retry && r.Decoys > 0)) })
            {
                var l = set.ToList();
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {who,-9} {name,-20} {(double)l.Count / games,8:F1} per game  success {100.0 * l.Count(r => r.Succeeded) / Math.Max(1, l.Count),5:F1} %  lost {100.0 * l.Count(r => r.Lost) / Math.Max(1, l.Count),5:F1} %"));
                foreach (IGrouping<MissionKind, Run> g in l.GroupBy(r => r.Kind).OrderByDescending(g => g.Count())
                    .Take(name == "first tries" ? 0 : 4))
                {
                    text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"      {Match.MissionName(g.Key),-16} {(double)g.Count() / games,6:F1}  success {100.0 * g.Count(r => r.Succeeded) / g.Count(),5:F1} %  lost {100.0 * g.Count(r => r.Lost) / g.Count(),5:F1} %"));
                }
            }
        }
    }
}
