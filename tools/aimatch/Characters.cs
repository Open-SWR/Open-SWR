using System.Globalization;
using System.Text;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>One character capture or death (measurement): when, where, what the character was doing, why.</summary>
public sealed record CharacterLoss(int Day, Owner Side, uint Character, bool Death, uint? System,
    MissionKind? MissionKind,
    string Activity, string Cause, OpenSWRController.MissionEstimate? Estimate, bool VictoryCharacter = false);

/// <summary>
/// One mission of either side: kind, created day, outcome, and the openswr estimate it was ordered with.
/// </summary>
public sealed class MissionRecord(Mission m, int day)
{
    /// <summary>The mission.</summary>
    public Mission Mission { get; } = m;
    /// <summary>The mission kind.</summary>
    public MissionKind Kind { get; } = m.Kind;
    /// <summary>The side that owns the mission.</summary>
    public Owner Side { get; } = m.Owner;
    /// <summary>The game day the mission was first seen.</summary>
    public int Created { get; } = day;
    /// <summary>The mission succeeded.</summary>
    public bool Succeeded { get; set; }
    /// <summary>The mission ended.</summary>
    public bool Ended { get; set; }
    /// <summary>A character of the mission was lost.</summary>
    public bool Lost { get; set; }
    /// <summary>The estimate the openswr side ordered the mission with, if any.</summary>
    public OpenSWRController.MissionEstimate? Estimate { get; set; }
    /// <summary>
    /// Team at the first sight: agents, decoys, special forces among each; the objective a major character.
    /// </summary>
    public int Agents { get; } = m.Team.Count;
    /// <summary>The number of decoys.</summary>
    public int Decoys { get; } = m.Decoys.Count;
    /// <summary>Special forces among the team.</summary>
    public int ForceAgents { get; } = m.Team.Count(a => Family.IsSpecialForce(a.Type));
    /// <summary>Special forces among the decoys.</summary>
    public int ForceDecoys { get; } = m.Decoys.Count(a => Family.IsSpecialForce(a.Type));
    /// <summary>The objective is a major character.</summary>
    public bool Major { get; } = m.Objective is Character c
        && Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter;
    /// <summary>The objective system's owner at the first sight (none for other objectives).</summary>
    public Owner? ObjectiveOwner { get; } = (m.Objective as StarSystem)?.Owner;
}

/// <summary>
/// Records every character capture and death of both sides, the missions of both sides and their outcomes, and the
/// openswr side's mission estimates. An observer: reads the real state once per game day, draws nothing, writes
/// nothing.
/// </summary>
public sealed class CharacterRecorder
{
    /// <summary>Every character capture or death.</summary>
    public List<CharacterLoss> Losses { get; } = [];
    /// <summary>Every mission of both sides.</summary>
    public List<MissionRecord> Missions { get; } = [];
    /// <summary>
    /// Per day and side: alive (in play, free), captured, dead (in play once, now not Existing), not yet in play.
    /// </summary>
    public Dictionary<(int Day, Owner Side), (int Alive, int Captured, int Dead, int NotInPlay)> Counts { get; } = [];
    readonly HashSet<Character> _inPlay = [];
    /// <summary>Characters freed from capture, per side.</summary>
    public Dictionary<Owner, int> Freed { get; } = [];
    /// <summary>Characters recruited, per side.</summary>
    public Dictionary<Owner, int> Recruited { get; } = [];
    /// <summary>Special forces lost (Existing gives not) per side.</summary>
    public Dictionary<Owner, int> ForcesLost { get; } = [];
    readonly HashSet<GameObject> _forces = [];

    readonly Dictionary<Character, (bool Captured, bool Existing, Owner Owner, Mission? Mission, GameObject? Container,
        StarSystem? Location)> _prev = [];
    readonly Dictionary<Mission, MissionRecord> _missions = [];
    readonly HashSet<OpenSWRController.MissionEstimate> _usedEstimates = [];
    bool _started;

    static readonly Owner[] Sides = [Owner.Alliance, Owner.Empire];

    /// <summary>The system a character is in (through its containers), or null.</summary>
    static StarSystem? SystemOf(GameObject o)
    {
        for (GameObject? x = o.Container; x is not null; x = x.Container)
        {
            if (x is StarSystem s)
            {
                return s;
            }
        }

        return null;
    }

    static Mission? MissionOf(GameState game, Character c) =>
        game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None
        && m.Team.Contains(c));

    void Count(GameState game, int day)
    {
        foreach (Owner side in Sides)
        {
            var mine = game.Characters
                .Where(c => c.Owner == side
                || _prev.TryGetValue(c,
                out (bool Captured, bool Existing, Owner Owner, Mission? Mission, GameObject? Container,
                StarSystem? Location) p) && p.Owner == side)
                .ToList();
            Counts[(day, side)] = (mine.Count(c => c.Existing && !c.Captured),
                mine.Count(c => c.Existing && c.Captured),
                mine.Count(c => !c.Existing && _inPlay.Contains(c)),
                mine.Count(c => !c.Existing && !_inPlay.Contains(c)));
        }
    }

    /// <summary>Reads the state at the end of a game day and records the changes.</summary>
    public void Day(GameState game, IReadOnlyList<OwnerChange> changes)
    {
        if (!_started)
        {
            _started = true;
            foreach (Character c in game.Characters.Where(c => c.Existing))
            {
                _inPlay.Add(c);
            }
            // The state after the first day stands for day 0.
            Count(game, 0);
        }
        // Missions: new ones (with the openswr estimate they were ordered with), outcomes.
        foreach (Mission m in game.Missions.Where(m => !_missions.ContainsKey(m)
            && m.Owner is Owner.Alliance or Owner.Empire && m.Kind >= MissionKind.Diplomacy))
        {
            MissionRecord r = _missions[m] = new MissionRecord(m, game.Day);
            Missions.Add(r);
            if (game.Controllers.GetValueOrDefault(
                m.Owner) is OpenSWRController { Recorder.MissionEstimates: { } estimates })
            {
                r.Estimate = estimates.LastOrDefault(e => !_usedEstimates.Contains(e) && e.Kind == m.Kind
                    && game.Day - e.Day <= 2 && e.Team.Any(m.Team.Contains));
            }

            if (r.Estimate is not null)
            {
                _usedEstimates.Add(r.Estimate);
            }
        }
        foreach ((Mission m, MissionRecord? r) in _missions)
        {
            if (m.TaskStatus == MissionTaskStatus.Succeeded)
            {
                r.Succeeded = true;
            }

            if (m.CompletionStatus != MissionCompletion.None || m.Deleted)
            {
                r.Ended = true;
            }
        }
        // Special forces lost.
        foreach (GameObject f in game.Created.Where(o => Family.IsSpecialForce(o.Type)
            && o.Owner is Owner.Alliance or Owner.Empire))
        {
            if (f.Existing)
            {
                _forces.Add(f);
            }
            else if (_forces.Remove(f))
            {
                ForcesLost[f.Owner] = ForcesLost.GetValueOrDefault(f.Owner) + 1;
            }
        }
        // Characters.
        var battles = (game.BattleTrace ?? []).Where(b => b.Day == game.Day).ToList();
        var changedToday = changes.Where(c => c.Day == game.Day).ToList();
        foreach (Character c in game.Characters)
        {
            StarSystem? location = SystemOf(c);
            if (_prev.TryGetValue(c,
                out (bool Captured, bool Existing, Owner Owner, Mission? Mission, GameObject? Container,
                StarSystem? Location) p))
            {
                bool captured = !p.Captured && c.Captured;
                bool death = p.Existing && !c.Existing;
                if (p.Captured && !c.Captured && c.Existing)
                {
                    Freed[p.Owner] = Freed.GetValueOrDefault(p.Owner) + 1;
                }
                // Recruited: a character that was never in play comes into play (Existing), or changes from neutral to
                // a side.
                if ((!p.Existing && c.Existing && !_inPlay.Contains(c))
                    || ((p.Owner == Owner.Neutral) && (c.Owner is Owner.Alliance or Owner.Empire)))
                {
                    if (c.Owner is Owner.Alliance
                        or Owner.Empire)
                    {
                        Recruited[c.Owner] = Recruited.GetValueOrDefault(c.Owner) + 1;
                    }
                }

                if ((captured || death) && p.Owner is Owner.Alliance or Owner.Empire)
                {
                    StarSystem? at = location ?? p.Location;
                    string activity = Activity(p.Mission, p.Container, p.Owner, at, changedToday, battles);
                    string cause = Cause(game, c, p.Mission, p.Owner, at, changedToday, battles);
                    MissionRecord? rec = p.Mission is { } mm && _missions.TryGetValue(mm, out MissionRecord? mr)
                        ? mr
                        : null;
                    if (rec is not null)
                    {
                        rec.Lost = true;
                    }
                    // In the enemy's standard victory.
                    bool victory = c.Type is Refs.Vader or Refs.Palpatine or Refs.Luke or Refs.Mothma;
                    Losses.Add(new(game.Day, p.Owner, c.Ref, death, at?.Ref,
                        p.Mission?.Kind, activity, cause, rec?.Estimate, victory));
                }
            }
            if (c.Existing)
            {
                _inPlay.Add(c);
            }

            _prev[c] = (c.Captured, c.Existing, c.Owner, c.Existing ? MissionOf(game, c) : null, c.Container,
                location ?? (_prev.TryGetValue(c,
                out (bool Captured, bool Existing, Owner Owner, Mission? Mission, GameObject? Container,
                StarSystem? Location) q) ? q.Location : null));
        }
        if (game.Day is 100 or 500 or 1000)
        {
            Count(game, game.Day);
        }
    }

    /// <summary>Mission phases up to this one are the travel to the target.</summary>
    const int LastTravelPhase = 4;

    /// <summary>Mission phases after the travel up to this one are spent at the target; later ones execute.</summary>
    const int LastAtTargetPhase = 8;

    /// <summary>What a lost character was doing the day before the loss.</summary>
    static string Activity(Mission? mission, GameObject? container, Owner owner, StarSystem? at,
        List<OwnerChange> changedToday, List<BattleReport> battles)
    {
        if (mission is { } pm)
        {
            return pm.Phase <= LastTravelPhase ? "mission: travel"
                : pm.Phase <= LastAtTargetPhase ? "mission: at the target"
                : "mission: execution";
        }

        if (at is not null && changedToday.Any(x => x.System == at.Ref))
        {
            return "system changed owner";
        }

        if (container is not StarSystem && at is not null
            && battles.Any(b => b.System == at && b.Sides.Contains(owner) && b.Won != owner))
        {
            return "fleet lost a battle";
        }

        return at is not null && at.Owner == owner ? "at home" : "other";
    }

    /// <summary>Why a character was lost (Inferred classification from the state around the loss).</summary>
    static string Cause(GameState game, Character c, Mission? mission, Owner owner, StarSystem? at,
        List<OwnerChange> changedToday, List<BattleReport> battles)
    {
        Owner enemy = Match.Other(owner);
        if (mission is { CompletionStatus: MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled })
        {
            return "foiled mission";
        }

        if (game.Missions.Any(m => (m.Owner == enemy)
            && (m.Kind is MissionKind.Abduction or MissionKind.Assassination)
            && (m.Objective == c)))
        {
            return "enemy abduction / assassination";
        }

        if ((c.DestroyedReason is DestroyedReason.Battle or DestroyedReason.Assault)
            || ((at is not null)
                && (battles.Any(b => b.System == at)
                    || changedToday.Any(x => x.System == at.Ref && x.Cause == ChangeCause.Troops))))
        {
            return "battle or assault";
        }

        if (game.Missions.Any(m => (m.Kind is MissionKind.Palace or MissionKind.Bounty or MissionKind.Dagobah
            or MissionKind.Vacation or MissionKind.Pickup)
            && (m.Objective == c || m.Team.Contains(c))))
        {
            return "bounty hunter or story";
        }

        return mission is not null ? "mission (other end)" : "other";
    }

    static string Name(MissionKind kind) => Match.MissionName(kind);

    /// <summary>The character tables over the games of a run.</summary>
    public static string Tables(IReadOnlyList<(GameResult Result, CharacterRecorder Recorder)> runs)
    {
        var text = new StringBuilder();
        string Who(GameResult r, Owner side) => side == r.OpenSWR ? "openswr" : "original";
        var losses = runs.SelectMany(x => x.Recorder.Losses.Select(l => (Who: Who(x.Result, l.Side), l))).ToList();
        var missions = runs.SelectMany(x => x.Recorder.Missions.Select(m => (Who: Who(x.Result, m.Side), m))).ToList();
        int games = runs.Count;
        LossTables(text, losses, games);
        MissionTables(text, missions);
        EstimateTables(text, runs, losses, missions, games);
        TeamTable(text, runs, missions, games);
        CountTable(text, runs, missions, games);
        return text.ToString();
    }

    /// <summary>
    /// Character captures and deaths by cause, activity and mission kind; the victory characters' losses.
    /// </summary>
    static void LossTables(StringBuilder text, List<(string Who, CharacterLoss l)> losses, int games)
    {
        text.AppendLine($"character captures and deaths ({games} games; per game in brackets)");
        foreach (string who in new[] { "openswr", "original" })
        {
            var l = losses.Where(x => x.Who == who).Select(x => x.l).ToList();
            text.AppendLine(
                $"  {who}: {l.Count} ({(double)l.Count / games:F1}), captures {l.Count(x => !x.Death)}, deaths {l.Count(x => x.Death)}");
            text.AppendLine("    by cause:");
            foreach (IGrouping<string, CharacterLoss> g in l.GroupBy(x => x.Cause).OrderByDescending(g => g.Count()))
            {
                text.AppendLine($"      {g.Key,-34} {g.Count(),6} {100.0 * g.Count() / Math.Max(1, l.Count),6:F1} %");
            }

            text.AppendLine("    by activity:");
            foreach (IGrouping<string, CharacterLoss> g in l.GroupBy(x => x.Activity).OrderByDescending(g => g.Count()))
            {
                text.AppendLine($"      {g.Key,-34} {g.Count(),6} {100.0 * g.Count() / Math.Max(1, l.Count),6:F1} %");
            }

            text.AppendLine("    by mission type (on a mission):");
            foreach (IGrouping<MissionKind, CharacterLoss> g in l.Where(x => x.MissionKind is not null)
                .GroupBy(x => x.MissionKind!.Value)
                .OrderByDescending(g => g.Count()))
            {
                text.AppendLine($"      {Name(g.Key),-34} {g.Count(),6}");
            }
        }
        // Measurement: losses of the characters in the enemy's standard victory (Vader, Palpatine, Luke, Mon Mothma).
        text.AppendLine("victory character captures and deaths (per game): by activity / cause / mission kind");
        foreach (string who in new[] { "openswr", "original" })
        {
            var l = losses.Where(x => x.Who == who && x.l.VictoryCharacter).Select(x => x.l).ToList();
            text.AppendLine($"  {who}: {l.Count} ({(double)l.Count / games:F2})");
            foreach (IGrouping<string, CharacterLoss> g in l.GroupBy(x =>
                $"{x.Activity} / {x.Cause} / {(x.MissionKind is { } mk ? Name(mk) : "-")}")
                .OrderByDescending(g => g.Count()))
            {
                text.AppendLine($"      {g.Key,-70} {g.Count(),5}");
            }
        }
    }

    /// <summary>Missions per kind and side, and the openswr estimated chance against the actual success.</summary>
    static void MissionTables(StringBuilder text, List<(string Who, MissionRecord m)> missions)
    {
        text.AppendLine("missions per type (created; share succeeded / failed / ended in a capture or death)");
        foreach (string who in new[] { "openswr", "original" })
        {
            text.AppendLine($"  {who}");
            foreach (IGrouping<MissionKind, MissionRecord> g in missions.Where(x => x.Who == who).Select(x => x.m)
                .GroupBy(m => m.Kind)
                .OrderByDescending(g => g.Count()))
            {
                var ended = g.Where(m => m.Ended).ToList();
                int n = Math.Max(1, ended.Count);
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"    {Name(g.Key),-18} {g.Count(),7}   ended {ended.Count,7}: ok {100.0 * ended.Count(m => m.Succeeded) / n,5:F1} %  failed {100.0 * ended.Count(m => !m.Succeeded) / n,5:F1} %  lost {100.0 * ended.Count(m => m.Lost) / n,5:F1} %"));
            }
        }
        text.AppendLine("openswr estimated chance against the actual success (ended missions with an estimate)");
        foreach ((double lo, double hi) in new[] { (0.0, 40.0), (40.0, 60.0), (60.0, 80.0), (80.0, 101.0) })
        {
            var band = missions.Where(x => x.Who == "openswr" && x.m.Ended && x.m.Estimate is { Chance: >= 0 } e
                && e.Chance >= lo && e.Chance < hi).Select(x => x.m).ToList();
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {(hi > 100 ? $">= {lo:F0} %" : $"{lo:F0}–{hi:F0} %"),-10} missions {band.Count,6}, mean estimate {(band.Count == 0 ? 0 : band.Average(m => m.Estimate!.Chance)),5:F1} %, actual success {(band.Count == 0 ? 0 : 100.0 * band.Count(m => m.Succeeded) / band.Count),5:F1} %, lost {(band.Count == 0 ? 0 : 100.0 * band.Count(m => m.Lost) / band.Count),5:F1} %"));
            foreach (IGrouping<MissionKind, MissionRecord> g in band.GroupBy(m => m.Kind)
                .OrderByDescending(g => g.Count())
                .Take(4))
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"      {Name(g.Key),-16} {g.Count(),6}  success {100.0 * g.Count(m => m.Succeeded) / g.Count(),5:F1} %"));
            }
        }
    }

    /// <summary>
    /// Openswr diplomacy by objective, its estimates against reality per kind, and the kinds that lost the most
    /// characters.
    /// </summary>
    static void EstimateTables(StringBuilder text, IReadOnlyList<(GameResult Result, CharacterRecorder Recorder)> runs,
        List<(string Who, CharacterLoss l)> losses, List<(string Who, MissionRecord m)> missions, int games)
    {
        // Measurement: openswr diplomacy by the objective's owner at the order.
        text.AppendLine("openswr diplomacy missions by objective (per game; ended: succeeded)");
        foreach ((string name, Func<GameResult, MissionRecord, bool>? pick)
            in new (string, Func<GameResult, MissionRecord, bool>)[] {
            ("own systems", (r, m) => m.ObjectiveOwner == r.OpenSWR),
            ("neutral systems", (r, m) => m.ObjectiveOwner == Owner.Neutral),
            ("other", (r, m) => m.ObjectiveOwner != r.OpenSWR && m.ObjectiveOwner != Owner.Neutral) })
        {
            var d = runs.SelectMany(x => x.Recorder.Missions.Where(m => m.Side == x.Result.OpenSWR
                && m.Kind == MissionKind.Diplomacy
                && pick(x.Result, m))).ToList();
            var ended = d.Where(m => m.Ended).ToList();
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {name,-16} {(double)d.Count / games,7:F2}  ended {(double)ended.Count / games,7:F2}: succeeded {(ended.Count == 0 ? 0 : 100.0 * ended.Count(m => m.Succeeded) / ended.Count),5:F1} %"));
        }
        // Per kind, the openswr side's estimated success when it sent the mission against the realized success.
        text.AppendLine(
            "openswr estimate against reality per kind (ended missions with an estimate): missions, mean estimated "
            + "success, realized success");
        foreach (IGrouping<MissionKind, MissionRecord> g
            in missions.Where(x => x.Who == "openswr" && x.m.Ended && x.m.Estimate is { Chance: >= 0 })
            .Select(x => x.m).GroupBy(m => m.Kind).OrderBy(g => g.Key))
        {
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {Name(g.Key),-16} {g.Count(),7}  estimate {g.Average(m => m.Estimate!.Chance),5:F1} %  realized {100.0 * g.Count(m => m.Succeeded) / g.Count(),5:F1} %  lost {100.0 * g.Count(m => m.Lost) / g.Count(),5:F1} %"));
        }

        text.AppendLine(
            "top 5 openswr mission types by characters lost, with the known target defences at the order (mean troops "
            + "/ special forces / characters / fleets)");
        foreach (IGrouping<MissionKind, (string Who, CharacterLoss l)> g
            in losses.Where(x => x.Who == "openswr" && x.l.MissionKind is not null)
            .GroupBy(x => x.l.MissionKind!.Value).OrderByDescending(g => g.Count()).Take(5))
        {
            var e = g.Select(x => x.l.Estimate).OfType<OpenSWRController.MissionEstimate>().ToList();
            string d = e.Count == 0 ? "no estimate recorded" : string.Create(CultureInfo.InvariantCulture,
                $"{e.Average(x => x.Troops):F1} / {e.Average(x => x.SpecialForces):F1} / {e.Average(x => x.Characters):F1} / {e.Average(x => x.Fleets):F1} ({e.Count} with estimates; chance {(e.Any(x => x.Chance >= 0) ? e.Where(x => x.Chance >= 0).Average(x => x.Chance) : -1):F0} %, worth {(e.Any(x => x.Worth >= 0) ? e.Where(x => x.Worth >= 0).Average(x => x.Worth) : -1):F1})");
            text.AppendLine($"  {Name(g.Key),-18} {g.Count(),6} lost; defences {d}; causes "
                + string.Join(", ",
                g.GroupBy(x => x.l.Cause).OrderByDescending(c => c.Count()).Select(c => $"{c.Key} {c.Count()}")));
        }
    }

    /// <summary>Team sizes per mission kind and side.</summary>
    static void TeamTable(StringBuilder text, IReadOnlyList<(GameResult Result, CharacterRecorder Recorder)> runs,
        List<(string Who, MissionRecord m)> missions, int games)
    {
        text.AppendLine(
            "team sizes per mission type (average agents / decoys; special forces as agents / decoys, share of "
            + "missions); split minor / major character targets");
        foreach (string who in new[] { "openswr", "original" })
        {
            text.AppendLine(
                $"  {who}: special forces lost {(double)runs.Sum(x => x.Recorder.ForcesLost.GetValueOrDefault(who == "openswr" ? x.Result.OpenSWR : Match.Other(x.Result.OpenSWR))) / games:F1} per game");
            foreach (IGrouping<(MissionKind Kind, bool Major), MissionRecord> g in missions.Where(x => x.Who == who)
                .Select(x => x.m).GroupBy(m => (m.Kind, m.Major))
                .OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Major))
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"    {Name(g.Key.Kind) + (g.Key.Kind is MissionKind.Rescue or MissionKind.Abduction or MissionKind.Assassination ? g.Key.Major ? " (major)" : " (minor)" : ""),-26} {g.Count(),7}  agents {g.Average(m => m.Agents),4:F2} decoys {g.Average(m => m.Decoys),4:F2}  special-force agents {100.0 * g.Count(m => m.ForceAgents > 0) / g.Count(),5:F1} %, decoys {100.0 * g.Count(m => m.ForceDecoys > 0) / g.Count(),5:F1} %"));
            }
        }
    }

    /// <summary>Characters per side by state at the checkpoint days, freed and recruited.</summary>
    static void CountTable(StringBuilder text, IReadOnlyList<(GameResult Result, CharacterRecorder Recorder)> runs,
        List<(string Who, MissionRecord m)> missions, int games)
    {
        text.AppendLine(
            "characters per side (alive / captured / dead / not yet in play, average per game), freed later, "
            + "recruited");
        foreach (string who in new[] { "openswr", "original" })
        {
            var line = new StringBuilder($"  {who,-9}");
            foreach (int day in new[] { 0, 100, 500, 1000 })
            {
                var v = runs.Select(x => x.Recorder.Counts.TryGetValue((day,
                    who == "openswr" ? x.Result.OpenSWR : Match.Other(x.Result.OpenSWR)),
                    out (int Alive, int Captured, int Dead, int NotInPlay) c)
                    ? c : ((int Alive, int Captured, int Dead, int NotInPlay)?)null)
                    .OfType<(int Alive, int Captured, int Dead, int NotInPlay)>().ToList();
                if (v.Count > 0)
                {
                    line.Append(string.Create(CultureInfo.InvariantCulture,
                    $"  d{day} {v.Average(x => x.Alive):F1} / {v.Average(x => x.Captured):F1} / {v.Average(x => x.Dead):F1} / {v.Average(x => x.NotInPlay):F1}"));
                }
            }
            int freed = runs.Sum(x => x.Recorder.Freed.GetValueOrDefault(who == "openswr" ? x.Result.OpenSWR
                : Match.Other(x.Result.OpenSWR)));
            int recruited = runs.Sum(x => x.Recorder.Recruited.GetValueOrDefault(who == "openswr" ? x.Result.OpenSWR
                : Match.Other(x.Result.OpenSWR)));
            var rec = missions.Where(x => x.Who == who && x.m.Kind == MissionKind.Recruitment).Select(x => x.m)
                .ToList();
            line.Append(string.Create(CultureInfo.InvariantCulture,
                $"; freed {(double)freed / games:F1}; recruitment missions {(double)rec.Count / games:F1} (succeeded {(double)rec.Count(m => m.Succeeded) / games:F1}), characters recruited {(double)recruited / games:F1} per game"));
            text.AppendLine(line.ToString());
        }
    }
}
