using System.Globalization;
using System.Text;
using OpenSWR.Sim;
using static OpenSWR.AiMatch.ReportFormat;

namespace OpenSWR.AiMatch;

/// <summary>
/// Measurement only: bombardments of both sides from the sim's strike records (<see cref="GameState.StrikeTrace"/>, set
/// by aimatch when slices are on; UI only, no draw) and the accepted bombard orders (the four bombardment orders) from
/// the clock's executed-command hook. Per bombardment: attacker, target owner, order type, units destroyed by kind, the
/// target owner's troops before and after, and the attacker's next troop landing there within 30 days with its result.
/// Also troops lost in assault strikes, for the bombardment against assault comparison. An observer: draws nothing,
/// writes nothing.
/// </summary>
public sealed class BombardRecorder
{
    /// <summary>Days after a bombardment within which a troop landing counts as its follow-up.</summary>
    public const int Window = 30;

    /// <summary>One executed bombardment.</summary>
    public sealed class Strike
    {
        /// <summary>The game day of the bombardment.</summary>
        public int Day;
        /// <summary>The reference of the bombarded system.</summary>
        public uint System;
        /// <summary>The attacking side.</summary>
        public Owner Attacker;
        /// <summary>The defending side.</summary>
        public Owner Defender;
        /// <summary>The side's latest accepted bombard order there (null = none seen).</summary>
        public CommandType? Type;
        /// <summary>Defender troops destroyed.</summary>
        public int Troops;
        /// <summary>Defender defence facilities destroyed.</summary>
        public int Defence;
        /// <summary>Other defender units destroyed.</summary>
        public int Other;
        /// <summary>The attacker's units lost.</summary>
        public int AttackerLost;
        /// <summary>The defender's troops in the system before the strike.</summary>
        public int TroopsBefore;
        /// <summary>The defender's troops in the system after the strike.</summary>
        public int TroopsAfter;
        /// <summary>Facilities destroyed, by record reference.</summary>
        public Dictionary<uint, int> Facilities { get; } = [];
        /// <summary>Days to the attacker's next troop landing there (null = none within the window).</summary>
        public int? LandingDays;
        /// <summary>The follow-up troop landing won.</summary>
        public bool LandingWon;
        /// <summary>
        /// No defender defence facility (families from IonCannon up to, not including, Shipyard) or fighter directly in
        /// the system before the strike.
        /// </summary>
        public bool Undefended;
    }

    /// <summary>Troops of the defender destroyed in one assault strike.</summary>
    public sealed record AssaultStrike(int Day, uint System, Owner Attacker, Owner Defender, int Troops,
        int AttackerTroops = 0, int DefenderTroops = 0, bool Won = false);

    /// <summary>Every executed bombardment.</summary>
    public List<Strike> Strikes { get; } = [];
    /// <summary>The assaults' duel details (<see cref="GameState.AssaultTrace"/>).</summary>
    public List<AssaultDetail> Details { get; } = [];
    /// <summary>Every assault strike.</summary>
    public List<AssaultStrike> Assaults { get; } = [];
    /// <summary>Accepted bombard orders by side and order type.</summary>
    public Dictionary<(Owner Side, CommandType Type), int> Orders { get; } = [];
    readonly Dictionary<(Owner, uint), CommandType> _lastOrder = [];
    int _done;

    /// <summary>An accepted bombard order (clock hook, mid-tick).</summary>
    public void Order(Owner side, CommandType type, StarSystem s)
    {
        Orders[(side, type)] = Orders.GetValueOrDefault((side, type)) + 1;
        _lastOrder[(side, s.Ref)] = type;
    }

    /// <summary>Called once at the end of every game day.</summary>
    public void Day(GameState game, IReadOnlyList<OwnerChange> changes)
    {
        if (game.AssaultTrace is { } details)
        {
            Details.AddRange(details);
            details.Clear();
        }
        List<StrikeReport>? trace = game.StrikeTrace;
        if (trace is null)
        {
            return;
        }

        for (; _done < trace.Count; _done++)
        {
            StrikeReport r = trace[_done];
            // StrikeStaged may add a unit twice (frozen-view entry): one count per unit.
            var lost = r.Destroyed.Select(d => d.Unit).Distinct().ToList();
            int troopsAfter = r.Contents.Count(x => Family.IsTroop(x.Type) && x.Owner == r.Defender);
            int troops = lost.Count(x => Family.IsTroop(x.Type) && x.Owner == r.Defender);
            if (r.Assault)
            {
                // A landing closes the open bombardments of its attacker there.
                bool won = changes.Any(c => c.Day == r.Day && c.System == r.System.Ref && c.To == r.Attacker
                    && c.Cause == ChangeCause.Troops)
                    || r.System.Owner == r.Attacker;
                // The attacker's troops at the start: still aboard at the end, destroyed in the run, or landed in the
                // system.
                int attackers = r.Fleets.Sum(f => f.Aboard.Count(x => Family.IsTroop(x.Type) && x.Owner == r.Attacker))
                    + lost.Count(x => Family.IsTroop(x.Type) && x.Owner == r.Attacker)
                    + r.Contents.Count(x => Family.IsTroop(x.Type) && x.Owner == r.Attacker);
                Assaults.Add(new(r.Day, r.System.Ref, r.Attacker, r.Defender, troops, attackers, troopsAfter + troops,
                    won));
                foreach (Strike b in Strikes.Where(b => b.System == r.System.Ref && b.Attacker == r.Attacker
                    && b.LandingDays is null && r.Day - b.Day <= Window))
                {
                    (b.LandingDays, b.LandingWon) = (r.Day - b.Day, won);
                }

                continue;
            }
            var st = new Strike
            {
                Day = r.Day,
                System = r.System.Ref,
                Attacker = r.Attacker,
                Defender = r.Defender,
                Type = _lastOrder.TryGetValue((r.Attacker, r.System.Ref), out CommandType order) ? order : null,
                Troops = troops,
                TroopsAfter = troopsAfter,
                TroopsBefore = troopsAfter + troops,
                Undefended = !r.Contents.Concat(lost)
                    .Any(x => x.Owner == r.Defender
                    && ((Family.Of(x.Type) is >= Families.IonCannon and < Families.Shipyard)
                        || Family.IsFighter(x.Type))),
            };
            foreach (GameObject x in lost.Where(x => x.Owner == r.Defender && !Family.IsTroop(x.Type)))
            {
                uint f = Family.Of(x.Type);
                if (f is >= Families.IonCannon and < Families.Shipyard)
                {
                    st.Defence++;
                }
                else if (f is >= Families.Shipyard
                    and < Families.MajorCharacter)
                {
                    st.Facilities[f] = st.Facilities.GetValueOrDefault(f) + 1;
                }
                else
                {
                    st.Other++;
                }
            }
            st.AttackerLost = lost.Count(x => x.Owner == r.Attacker);
            Strikes.Add(st);
        }
        // The trace is matched by day only (Combat.StrikeStaged): earlier days are no longer read.
        trace.RemoveAll(r => r.Day < game.Day);
        _done = trace.Count;
    }

    static string FacilityName(uint f) => f switch
    {
        Families.Shipyard => "shipyard",
        Families.TrainingFacility => "training",
        Families.ConstructionYard => "construction yard",
        Families.Mine => "mine",
        Families.Refinery => "refinery",
        _ => $"family {f}",
    };

    static string Kind(CommandType? type) => type switch
    {
        CommandType.Bombard => "Bombard military",
        CommandType.BombardVariant1 => "BombardVariant1 production",
        CommandType.BombardVariant2 => "BombardVariant2 all + resources",
        CommandType.BombardDestroy => "BombardDestroy all + Death Star",
        _ => "no order seen",
    };

    /// <summary>
    /// Assaults on sided systems by attacker (openswr / original) and the defender's openswr side: attacker troops,
    /// defender troops before, captures, and captures by defender troops.
    /// </summary>
    public static string AssaultTable(IReadOnlyList<(GameResult Result, BombardRecorder Recorder)> runs)
    {
        var text = new StringBuilder();
        text.AppendLine(
            "assaults (attacker troops aboard, defender troops before, captured), by attacker and the side the OpenSWR "
            + "AI played");
        var rows = runs.SelectMany(x => x.Recorder.Assaults.Where(a => a.Defender is Owner.Alliance or Owner.Empire)
            .Select(a => (Who: a.Attacker == x.Result.OpenSWR ? "openswr" : "original", Played: x.Result.OpenSWR, a)))
            .ToList();
        static string Bin(int d) => d == 0 ? "0" : d <= 2 ? "1-2" : d <= 5 ? "3-5" : d <= 9 ? "6-9" : "10+";
        foreach (IGrouping<(string Who, Owner Played), (string Who, Owner Played, AssaultStrike a)> g
            in rows.GroupBy(x => (x.Who, x.Played)).OrderBy(g => g.Key.Who).ThenBy(g => g.Key.Played))
        {
            var l = g.ToList();
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {g.Key.Who,-8} attacks (openswr {g.Key.Played,-8}): {l.Count / (double)runs.Count(r => r.Result.OpenSWR == g.Key.Played),6:F1} per game, attacker troops {l.Average(x => x.a.AttackerTroops),5:F1}, defender troops {l.Average(x => x.a.DefenderTroops),5:F1}, captured {100.0 * l.Count(x => x.a.Won) / l.Count,5:F1} %"));
            text.AppendLine("    by defender troops: "
                + string.Join("  ", l.GroupBy(x => Bin(x.a.DefenderTroops)).OrderBy(b => b.Min(x => x.a.DefenderTroops))
                .Select(b => string.Create(CultureInfo.InvariantCulture,
                $"{b.Key}: {b.Count()} ({100.0 * b.Count(x => x.a.Won) / b.Count():F0} % captured, attacker {b.Average(x => x.a.AttackerTroops):F1})"))));
        }
        return text.ToString();
    }

    /// <summary>
    /// Assaults against defended enemy systems by attacker (openswr / original) and the side the OpenSWR AI played:
    /// troops and defenders at the start, attackers shot down, duels; per duel the attack, defence, leadership terms
    /// and kill / death rate; landings. Splits the landings by attacker troops against defenders.
    /// </summary>
    public static string DetailTable(IReadOnlyList<(GameResult Result, BombardRecorder Recorder)> runs)
    {
        var text = new StringBuilder();
        text.AppendLine(
            "assault duels against defended systems (per assault: troops, defenders, shot down, duels; per duel: "
            + "attack, defence, leadership attacker / defender, kill %, death %; landed %; assaults with an attacker "
            + "general)");
        var rows = runs.SelectMany(x => x.Recorder.Details.Where(a => a.Defenders > 0)
            .Select(a => (Who: a.Attacker == x.Result.OpenSWR ? "openswr" : "original", Played: x.Result.OpenSWR, a)))
            .ToList();
        foreach (IGrouping<(string Who, Owner Played), (string Who, Owner Played, AssaultDetail a)> g
            in rows.GroupBy(x => (x.Who, x.Played)).OrderBy(g => g.Key.Who).ThenBy(g => g.Key.Played))
        {
            var l = g.Select(x => x.a).ToList();
            int duels = Math.Max(1, l.Sum(a => a.Duels));
            double D(Func<AssaultDetail, int> f) => (double)l.Sum(f) / duels;
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  {g.Key.Who,-8} (openswr {g.Key.Played,-8}) {l.Count,4} assaults: troops {l.Average(a => a.Troops),5:F1}, defenders {l.Average(a => a.Defenders),4:F1}, shot down {l.Average(a => a.ShotDown),4:F1}, duels {l.Average(a => a.Duels),4:F1}; attack {D(a => a.AttackSum),4:F1}, defence {D(a => a.DefenceSum),4:F1}, lead {D(a => a.LeadAttackerSum),4:F2} / {D(a => a.LeadDefenderSum),4:F2}, kill {100 * D(a => a.Kills),3:F0} %, death {100 * D(a => a.Deaths),3:F0} %; landed {100.0 * l.Count(a => a.Landed) / l.Count,3:F0} %; with general {l.Count(a => a.AttackerGeneral)}"));
            text.AppendLine("    by troops / defenders: "
                + string.Join("  ",
                l.GroupBy(a => a.Troops < a.Defenders ? "<1" : a.Troops < 2 * a.Defenders ? "1-2x"
                : a.Troops < 4 * a.Defenders ? "2-4x" : ">=4x")
                .OrderBy(b => b.Key)
                .Select(b => string.Create(CultureInfo.InvariantCulture,
                $"{b.Key}: {b.Count()} ({100.0 * b.Count(a => a.Landed) / b.Count():F0} % landed)"))));
            if (g.Key.Who == "original")
            {
                // A defending general shows as a leadership term above 0 (the term rounds down per duel).
                var met = l.Where(a => a.LeadDefenderSum > 0).ToList();
                var without = l.Where(a => a.LeadDefenderSum == 0).ToList();
                string Landed(List<AssaultDetail> x) => x.Count == 0 ? "-"
                    : string.Create(CultureInfo.InvariantCulture, $"{100.0 * x.Count(a => a.Landed) / x.Count:F0}");
                text.AppendLine(
                    $"    original assaults met by a defence general: {met.Count} (landed {Landed(met)} %) / without: {without.Count} (landed {Landed(without)} %)");
            }
        }
        return text.ToString();
    }

    /// <summary>The report table over the recorders of several games.</summary>
    public static string Table(IReadOnlyList<(GameResult Result, BombardRecorder Recorder)> runs)
    {
        var text = new StringBuilder();
        int games = Math.Max(1, runs.Count);
        var all = runs.SelectMany(x => x.Recorder.Strikes.Select(s => (x.Result, s))).ToList();
        text.AppendLine(
            $"bombardments (measurement; per game over {runs.Count} games; strikes from the sim's strike records, orders = accepted 544–547)");
        foreach (string who in new[] { "openswr", "original" })
        {
            SideTable(text, runs, all, who, games);
        }
        GarrisonTable(text, runs, games);
        return text.ToString();
    }

    /// <summary>One side's bombardments: orders, targets, destroyed units and the follow-up landings.</summary>
    static void SideTable(StringBuilder text, IReadOnlyList<(GameResult Result, BombardRecorder Recorder)> runs,
        List<(GameResult Result, Strike s)> all, string who, int games)
    {
        bool Mine(GameResult r, Owner o) => who == "openswr" ? o == r.OpenSWR : o != r.OpenSWR;
        var l = all.Where(x => Mine(x.Result, x.s.Attacker)).Select(x => (x.Result, x.s)).ToList();
        var orders = runs.SelectMany(x => x.Recorder.Orders.Where(o => Mine(x.Result, o.Key.Side)))
            .GroupBy(o => o.Key.Type).ToDictionary(g => g.Key, g => g.Sum(o => o.Value));
        text.AppendLine(
            $"  {who} bombards: orders {Fixed2((double)orders.Values.Sum() / games)} ({(orders.Count == 0 ? "none" : string.Join(", ", orders.OrderBy(o => o.Key).Select(o => $"{Kind(o.Key)} {Fixed2((double)o.Value / games)}")))}), executed {Fixed2((double)l.Count / games)}");
        if (l.Count == 0)
        {
            return;
        }

        var enemy = l.Where(x => x.s.Defender is Owner.Alliance or Owner.Empire).ToList();
        text.AppendLine(
            $"    target owner: enemy {Fixed2((double)enemy.Count / games)}, neutral {Fixed2((double)(l.Count - enemy.Count) / games)}");
        text.AppendLine("    by target kind: "
            + string.Join(", ",
            l.GroupBy(x => x.s.Type).OrderBy(g => g.Key)
            .Select(g => $"{Kind(g.Key)} {Fixed2((double)g.Count() / games)}")));
        var facilities = l.SelectMany(x => x.s.Facilities).GroupBy(x => x.Key).OrderBy(g => g.Key)
            .Select(g => $"{FacilityName(g.Key)} {Fixed2((double)g.Sum(x => x.Value) / l.Count)}").ToList();
        text.AppendLine(
            $"    destroyed per bombardment: troops {Fixed2(l.Average(x => x.s.Troops))}, facilities {Fixed2(l.Average(x => x.s.Facilities.Values.Sum()))} ({(facilities.Count == 0 ? "none" : string.Join(", ", facilities))}), defence {Fixed2(l.Average(x => x.s.Defence))}, other {Fixed2(l.Average(x => x.s.Other))}; own units lost {Fixed2(l.Average(x => x.s.AttackerLost))}");
        text.AppendLine(
            $"    target troops before {Fixed2(l.Average(x => x.s.TroopsBefore))}, after {Fixed2(l.Average(x => x.s.TroopsAfter))}; bombardments with a troop killed {Percent(l.Count(x => x.s.Troops > 0), l.Count)}");
        var parts = new List<string>();
        foreach ((string label, int lo, int hi) in new[] { ("0-3", 0, 3), ("4-10", 4, 10), ("11-30", 11, 30) })
        {
            var w = l.Where(x => x.s.LandingDays is { } d && d >= lo && d <= hi).ToList();
            parts.Add($"{label} days {Percent(w.Count, l.Count)} (won {w.Count(x => x.s.LandingWon)} / {w.Count})");
        }
        text.AppendLine(
            $"    own landing there after it: {string.Join(", ", parts)}, none {Percent(l.Count(x => x.s.LandingDays is null), l.Count)}");
        // Bombard, per game, troops / facilities killed, assaults within 10 days after a bombardment and their
        // outcome.
        var soon = l.Where(x => x.s.LandingDays is <= 10).ToList();
        text.AppendLine(
            $"    per game: troops killed {Fixed2((double)l.Sum(x => x.s.Troops) / games)}, facilities killed {Fixed2((double)l.Sum(x => x.s.Facilities.Values.Sum()) / games)}, defence killed {Fixed2((double)l.Sum(x => x.s.Defence) / games)}; "
            + $"bombardments with an own assault within 10 days {Fixed2((double)soon.Count / games)} (won {Fixed2((double)soon.Count(x => x.s.LandingWon) / games)})");
    }

    /// <summary>
    /// Garrison troops lost to bombardment and in assaults, the openswr systems lost to troop assault after a
    /// bombardment, and the openswr garrison size at an enemy bombardment.
    /// </summary>
    static void GarrisonTable(StringBuilder text, IReadOnlyList<(GameResult Result, BombardRecorder Recorder)> runs,
        int games)
    {
        // The target side's garrison troops: bombardment against assault.
        foreach (string who in new[] { "openswr", "original" })
        {
            bool Mine(GameResult r, Owner o) => who == "openswr" ? o == r.OpenSWR
                : o is (Owner.Alliance or Owner.Empire) && o != r.OpenSWR;
            int bomb = runs.Sum(x => x.Recorder.Strikes.Where(s => Mine(x.Result, s.Defender)).Sum(s => s.Troops));
            int assault = runs.Sum(x => x.Recorder.Assaults.Where(s => Mine(x.Result, s.Defender)).Sum(s => s.Troops));
            text.AppendLine(
                $"  {who} garrison troops lost per game: to bombardment {Fixed2((double)bomb / games)}, in assaults {Fixed2((double)assault / games)}");
        }
        // openswr systems lost to troop assault: bombarded by the original in the window before.
        int losses = 0;
        int bombarded = 0;
        int removed = 0;
        foreach ((GameResult r, BombardRecorder? rec) in runs)
        {
            foreach (OwnerChange c in r.Changes.Where(c => c.From == r.OpenSWR && c.Cause == ChangeCause.Troops))
            {
                losses++;
                var before = rec.Strikes.Where(s => s.System == c.System && s.Attacker != r.OpenSWR
                    && s.Defender == r.OpenSWR && s.Day >= c.Day - Window && s.Day <= c.Day).ToList();
                if (before.Count == 0)
                {
                    continue;
                }

                bombarded++;
                removed += before.Sum(s => s.Troops);
            }
        }

        text.AppendLine(
            $"  openswr systems lost to troop assault: {Fixed2((double)losses / games)} per game; bombarded by the original in the {Window} days before {Percent(bombarded, losses)}; troops removed by it {(bombarded == 0 ? "-" : Fixed2((double)removed / bombarded))} per bombarded loss");
        // openswr garrison size at an enemy bombardment.
        var against = runs.SelectMany(x => x.Recorder.Strikes.Where(s => s.Defender == x.Result.OpenSWR
            && s.Attacker != x.Result.OpenSWR)).ToList();
        text.AppendLine(
            $"  openswr garrison at an enemy bombardment ({Fixed2((double)against.Count / games)} per game): band, bombardments per game, troops killed per bombardment");
        foreach ((string label, int lo, int hi) in new[] { ("0", 0, 0), ("1-2", 1, 2), ("3-5", 3, 5), ("6-10", 6, 10),
            (">10", 11, int.MaxValue) })
        {
            var b = against.Where(s => s.TroopsBefore >= lo && s.TroopsBefore <= hi).ToList();
            text.AppendLine(
                $"    {label,-5} {Fixed2((double)b.Count / games),7} {(b.Count == 0 ? "-" : Fixed2(b.Average(s => s.Troops))),7}");
        }
    }
}
