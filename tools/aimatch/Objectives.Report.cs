using System.Globalization;
using System.Text;
using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>Objectives recorder part: score, event helpers and the result table.</summary>
public sealed partial class ObjectivesRecorder
{
    /// <summary>
    /// The objective counts and the Empire score of the current state; the match calls it again on a game-over day the
    /// day loop never closed.
    /// </summary>
    public void Score(GameState game, IReadOnlyList<OwnerChange> changes)
    {
        StarSystem? cor = game.Known.Coruscant;
        bool hqGone = game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
            .MinBy(o => o.Key) is not { Destroyed: false };
        bool C(uint r) => game.Characters.FirstOrDefault(c => c.Ref == r)?.Captured ?? false;
        foreach ((uint r, Person? p) in People)
        {
            p.CapturedAtEnd = C(r);
        }

        EmpireMet = (C(Refs.Luke) ? 1 : 0) + (C(Refs.Mothma) ? 1 : 0) + (hqGone ? 1 : 0);
        bool Held(uint r) => game.Characters.FirstOrDefault(c => c.Ref == r)?.Captured ?? false;
        bool Lost(uint r) => game.Characters.FirstOrDefault(c => c.Ref == r) is not
        {
            Captured: false,
            Destroyed: false
        };
        int systemsLost = changes.Count(c => c.From == Owner.Empire);
        int coruscantLost = cor is null ? 0 : changes.Count(c => c.From == Owner.Empire && c.System == cor.Ref);
        int lukeEscapes = People[Refs.Luke].Escaped,
            otherEscapes = AllianceMajors.Where(r => r != Refs.Luke).Sum(r => People[r].Escaped);
        EmpireScore = game.SystemsOf(Owner.Empire).Count() + (Held(Refs.Luke) ? 25 : 0) + (Held(Refs.Mothma) ? 10 : 0)
            + (Held(Refs.Han) ? 5 : 0) + (Held(Refs.Chewbacca) ? 5 : 0) + (hqGone ? 10 : 0)
            - systemsLost - (Lost(Refs.Vader) ? 10 : 0) - (Lost(Refs.Palpatine) ? 10 : 0) - 20 * coruscantLost - 25
            * lukeEscapes - 10 * otherEscapes;
        EmpireScoreParts =
            $"systems {game.SystemsOf(Owner.Empire).Count()}, held:{(Held(Refs.Luke) ? " Luke" : "")}{(Held(Refs.Mothma) ? " Mothma" : "")}{(Held(Refs.Han) ? " Han" : "")}{(Held(Refs.Chewbacca) ? " Chewbacca" : "")}, HQ {(hqGone ? "gone" : "stands")}, "
            + $"systems lost {systemsLost}, Coruscant lost {coruscantLost}, lost:{(Lost(Refs.Vader) ? " Vader" : "")}{(Lost(Refs.Palpatine) ? " Palpatine" : "")}, escapes Luke {lukeEscapes} other {otherEscapes}";
        AllianceMet = (C(Refs.Vader) ? 1 : 0) + (C(Refs.Palpatine) ? 1 : 0)
            + (cor is not null && (cor.Owner == Owner.Alliance || cor.Destroyed) ? 1 : 0);
        int allianceSystemsLost = changes.Count(c => c.From == Owner.Alliance);
        AllianceScoreParts = $"systems lost {allianceSystemsLost}, HQ {(hqGone ? "gone" : "stands")}, "
            + $"lost:{(Lost(Refs.Luke) ? " Luke" : "")}{(Lost(Refs.Mothma) ? " Mothma" : "")}, "
            + $"escapes Vader {People[Refs.Vader].Escaped} other {People[Refs.Palpatine].Escaped}";
    }

    static void Events(Target t, StarSystem s, Owner by, List<BattleReport> battles,
        List<BombardRecorder.Strike> strikes,
        List<BombardRecorder.AssaultStrike> assaults, IReadOnlyList<OwnerChange> changes, int day)
    {
        t.Battles += battles.Count(b => b.System == s);
        t.Bombardments += strikes.Count(b => b.System == s.Ref && b.Attacker == by);
        var landings = assaults.Where(a => a.System == s.Ref && a.Attacker == by).ToList();
        t.Landings += landings.Count;
        t.LandingsWon += landings.Count(a => changes.Any(c => c.Day == a.Day && c.System == s.Ref && c.To == by
            && c.Cause == ChangeCause.Troops));
    }

    /// <summary>A mission's target system by its owner relative to the character's side.</summary>
    static string Owned(StarSystem? s, Owner side) => s is null ? "no system" : s.Owner == side ? "own"
        : s.Owner is Owner.Alliance or Owner.Empire ? "enemy" : "neutral";

    /// <summary>The system of the Alliance HQ while it stands.</summary>
    static StarSystem? HqSystem(GameState game) =>
        game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
        .MinBy(o => o.Key) is { Destroyed: false } hq ? hq.System : null;

    /// <summary>
    /// Where a free character sits: on a mission, in a fleet, or in a system by its owner relative to the character's
    /// side.
    /// </summary>
    static string Place(Character c)
    {
        for (GameObject? x = c.Container; x is not null; x = x.Container)
        {
            if (x is Fleet)
            {
                return "fleet";
            }
        }

        if (c.System is { } s)
        {
            return s.Owner == c.Owner ? "own system" : s.Owner is Owner.Alliance or Owner.Empire
            ? "enemy system" : "neutral system";
        }
        // Outside every system: the abode that holds the character, and whether it still carries the mission flag with
        // no mission.
        GameObject? abode = null;
        for (GameObject? x = c.Container; x is not null && abode is null; x = x.Container)
        {
            if (Family.Of(x.Type) == Families.Abode)
            {
                abode = x;
            }
        }

        string where = abode is null ? "no system, no abode" : abode.Type == Story.Dagobah ? "Dagobah"
            : abode.Type == Story.JabbasPalace ? "Jabba's Palace" : $"abode {abode.Type}";
        return where + (c.OnMission ? ", mission flag set without a mission" : "");
    }

    /// <summary>The report table over the recorders of several games.</summary>
    public static string Table(IReadOnlyList<(GameResult Result, ObjectivesRecorder Recorder)> runs)
    {
        var text = new StringBuilder();
        string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
        string P(int n, int of) => of == 0 ? "-" : (100.0 * n / of).ToString("F0", CultureInfo.InvariantCulture) + "%";
        string Who(GameResult r, Owner side) => side == r.OpenSWR ? "openswr" : "original";
        IEnumerable<string> modes = runs.GroupBy(x => x.Recorder.Mode).OrderBy(g => g.Key)
            .Select(g =>
            $"{(g.Key == 0 ? "standard (0)" : g.Key == 1 ? "headquarters (1)" : $"{g.Key}")} {g.Count()} games");
        text.AppendLine($"victory objectives (measurement; aimatch victory mode: {string.Join(", ", modes)})");
        foreach ((Owner wanting, string? who) in new[] { (Owner.Empire, "openswr"), (Owner.Empire, "original"),
            (Owner.Alliance, "openswr"), (Owner.Alliance, "original") })
        {
            var g = runs.Where(x => Who(x.Result, wanting) == who).ToList();
            int n = Math.Max(1, g.Count);
            text.AppendLine(
                $"  {who} as {wanting} ({g.Count} games): {(wanting == Owner.Empire ? "Luke, Mon Mothma captured and the Alliance HQ gone" : "Vader, Palpatine captured and Coruscant Alliance or destroyed")}");
            foreach (uint r in wanting == Owner.Empire ? new[] { Refs.Luke, Refs.Mothma }
                : [Refs.Vader, Refs.Palpatine])
            {
                var ps = g.Select(x => x.Recorder.People[r]).ToList();
                var cap = ps.Where(p => p.FirstCaptured is not null).ToList();
                text.AppendLine(
                    $"    {Name(r),-10} captured in {P(cap.Count, g.Count)} of games (first day {(cap.Count == 0 ? "-" : F(cap.Average(p => p.FirstCaptured!.Value)))}), captures {F((double)ps.Sum(p => p.Captures) / n)} per game, held at the end {P(ps.Count(p => p.CapturedAtEnd), g.Count)}, rescued {F((double)ps.Sum(p => p.Rescued) / n)}, escaped or freed otherwise {F((double)ps.Sum(p => p.Escaped) / n)}");
            }
            var ts = g.Select(x => wanting == Owner.Empire ? x.Recorder.Hq : x.Recorder.Coruscant).ToList();
            string label = wanting == Owner.Empire ? "Alliance HQ" : "Coruscant";
            var known = ts.Where(t => t.KnownDay is not null).ToList();
            var gone = ts.Where(t => t.DestroyedDay is not null).ToList();
            text.AppendLine($"    {label,-10} "
                + (wanting == Owner.Empire
                ? $"system known to the Empire view in {P(known.Count, g.Count)} of games (first day {(known.Count == 0 ? "-" : F(known.Average(t => t.KnownDay!.Value)))}), relocations {F((double)ts.Sum(t => t.Relocations) / n)}; " : $"owner changes {F((double)ts.Sum(t => t.OwnerChanges) / n)}; ")
                + $"{wanting} fleets arriving {F((double)ts.Sum(t => t.Arrivals) / n)}, battles {F((double)ts.Sum(t => t.Battles) / n)}, bombardments {F((double)ts.Sum(t => t.Bombardments) / n)}, troop landings {F((double)ts.Sum(t => t.Landings) / n)} (won {ts.Sum(t => t.LandingsWon)}), destroyed in {P(gone.Count, g.Count)} of games");
            var met = g.Select(x => wanting == Owner.Empire ? x.Recorder.EmpireMet : x.Recorder.AllianceMet).ToList();
            text.AppendLine($"    conditions met at the last day: "
                + string.Join(", ",
                Enumerable.Range(0, 4).Select(k => $"{k} of 3 {P(met.Count(m => m == k), g.Count)}")));
            var won = g.Where(x => x.Recorder.Winner == wanting).ToList();
            text.AppendLine($"    victories {won.Count}"
                + (won.Count == 0 ? ""
                : $" (days {string.Join(" ", won.Select(x => x.Recorder.VictoryDay).OrderBy(d => d))})"));
            if (wanting == Owner.Empire)
            {
                foreach (string why in g.SelectMany(x => x.Recorder.LastSystems.Keys).Distinct().Order())
                {
                    text.AppendLine(
                        $"    last systems held: {why} {string.Join(" ", g.Select(x => x.Recorder.LastSystems.GetValueOrDefault(why)))}");
                }
            }

            if (wanting == Owner.Alliance)
            {
                JediLines(text, g);
                foreach ((GameResult Result, ObjectivesRecorder Recorder) x in won)
                {
                    text.AppendLine(
                    $"      road to the victory of day {x.Recorder.VictoryDay}: {string.Join("; ", x.Recorder.AlliancePath)}");
                }
            }
        }
        // The openswr side's hunt (Hunt; zero without the flag).
        var gaps = runs.SelectMany(x => x.Recorder.TrackGaps).ToList();
        text.AppendLine(
            $"  openswr hunt: espionage sent {F((double)runs.Sum(x => x.Recorder.HuntSpies) / Math.Max(1, runs.Count))} per game; track regained {gaps.Count} times, days from losing track to finding again {(gaps.Count == 0 ? "-" : F(gaps.Average(g => g.Days)))}"
            + (gaps.Count == 0 ? ""
            : " (" + string.Join(", ",
            gaps.GroupBy(g => g.Character).OrderBy(g => Array.IndexOf(Characters, g.Key))
            .Select(g => $"{Name(g.Key)} {g.Count()} × {F(g.Average(x => x.Days))}")) + ")"));
        // The openswr side's guarded rest (GuardedRest; zero without the flag).
        text.AppendLine(
            $"  openswr guarded rest: leader moves {F((double)runs.Sum(x => x.Recorder.GuardedRestMoves) / Math.Max(1, runs.Count))} per game, in {runs.Count(x => x.Recorder.GuardedRestMoves > 0)} of {runs.Count} games, first move day {(runs.Any(x => x.Recorder.GuardedRestFirstDay is not null) ? F(runs.Where(x => x.Recorder.GuardedRestFirstDay is not null).Average(x => x.Recorder.GuardedRestFirstDay!.Value)) : "-")}");
        // The openswr side's HQ shift (HqShift; zero without the flag).
        var shifted = runs.Where(x => x.Recorder.HqShiftFirstDay is not null).ToList();
        double T(string trigger) => G(x => x.HqShiftTriggers.GetValueOrDefault(trigger));
        text.AppendLine(
            $"  HqShift: moves per game {F(G(x => x.HqShiftMoves))}, games with a move {shifted.Count}, first day {(shifted.Count == 0 ? "-" : F(shifted.Average(x => x.Recorder.HqShiftFirstDay!.Value)))}, by trigger incoming / sector fleet / uprising {F(T("incoming"))} / {F(T("sector fleet"))} / {F(T("uprising"))}");
        // The openswr side's defence generals (DefenceGeneral; zero without the flag).
        text.AppendLine(
            $"  defence generals per game: moves {F(G(x => x.DefenceGeneralMoves))}, posts {F(G(x => x.DefenceGeneralPosts))}");
        // The openswr side's bombard admirals (BombardAdmirals; zero without the flag).
        text.AppendLine($"  bombard admirals per game: posts {F(G(x => x.BombardAdmiralPosts))}");
        // The openswr side's risk reserve (RiskReserve; zero without the flag): mean per decision that had one.
        int reserveDecisions = runs.Sum(x => x.Recorder.RiskReserveDecisions);
        text.AppendLine(
            $"  risk reserve: decisions with a reserve {F(G(x => x.RiskReserveDecisions))} per game, mean reserve {(reserveDecisions == 0 ? "-" : F((double)runs.Sum(x => x.Recorder.RiskReserveSum) / reserveDecisions))}");
        // The openswr side's neutral release (NeutralRelease; zero without the flag).
        text.AppendLine($"  openswr neutral release: recalled {F(G(x => x.NeutralReleases))} per game");
        // The openswr side's counter-intelligence (CounterIntel; zero without the flag).
        text.AppendLine(
            $"  openswr counter intel: threats seen {F(G(x => x.CounterIntelThreats))} per game, protect moves {F(G(x => x.CounterIntelProtects))} per game, detectors sent {F(G(x => x.CounterIntelDetectors))} per game");
        // The openswr side's blockades (the Empire always, the Alliance with AllianceBlockade), and for the Alliance with
        // or without the flag the fleets the blockade step could take per turn.
        int blockadeDecisions = runs.Sum(x => x.Recorder.BlockadeDecisions);
        text.AppendLine(
            $"  openswr blockades: sent {F(G(x => x.BlockadesSent))} per game, Alliance fleets free for one per turn {(blockadeDecisions == 0 ? "-" : F((double)runs.Sum(x => x.Recorder.BlockadeCandidateSum) / blockadeDecisions))}");
        // The openswr side's fleet hunt strikes (the Empire always, the Alliance with AllianceHunt).
        text.AppendLine($"  openswr fleet hunt: strikes {F(G(x => x.FleetHuntLaunches))} per game");
        // The openswr side's support hold (SupportHold; zero without the flag).
        text.AppendLine(
            $"  openswr support hold: sent {F(G(x => x.SupportHoldSent))} per game, lifted {F(G(x => x.SupportHoldLifted))} per game");
        // The openswr side's race diplomacy (the Empire early on, the Alliance with ContestedNeutrals).
        text.AppendLine($"  openswr race diplomacy: sent {F(G(x => x.RaceDiplomacySent))} per game");
        // The openswr side's last-systems endgame (Alliance; with or without LastSweep and LastScout) and early sweep.
        text.AppendLine(
            $"  openswr last systems: sweep decisions {F(G(x => x.SweepDecisions))} per game (in {runs.Count(x => x.Recorder.SweepDecisions > 0)} of {runs.Count} games), launches {F(G(x => x.SweepLaunches))}, landings {F(G(x => x.SweepLandings))}; reconnaissance sent {F(G(x => x.LastScoutRecon))} per game, to a hidden Empire system {F(G(x => x.LastScoutHidden))}; early sweep decisions {F(G(x => x.EarlySweepDecisions))} per game (in {runs.Count(x => x.Recorder.EarlySweepDecisions > 0)} of {runs.Count} games)");
        // The openswr side's evacuations of large garrisons; lost: of the garrisons seen.
        int seen = runs.Sum(x => x.Recorder.GarrisonsSeen);
        text.AppendLine(
            $"  openswr garrisons facing a seen assault (6+ troops): {F(G(x => x.GarrisonsSeen))} per game, evacuated {F(G(x => x.GarrisonsEvacuated))}, troops moved {F(G(x => x.GarrisonTroopsMoved))}; lost within 10 days {(seen == 0 ? "-" : F(100.0 * runs.Sum(x => x.Recorder.GarrisonsLost) / seen))} %");
        var empire = runs.Where(x => x.Result.OpenSWR == Owner.Empire).ToList();
        var found = empire.Where(x => x.Recorder.HqFound is not null).ToList();
        text.AppendLine(
            $"  openswr HQ search (as Empire, {empire.Count} games): HQ system found in {P(found.Count, empire.Count)} of games (first day {(found.Count == 0 ? "-" : F(found.Average(x => x.Recorder.HqFound!.Value)))}), candidates left at the end {(empire.Count == 0 ? "-" : F(empire.Average(x => x.Recorder.HqLeft)))}, relocations seen {(empire.Count == 0 ? "-" : F(empire.Average(x => x.Recorder.HqRelocations)))} per game, searches sent {(empire.Count == 0 ? "-" : F(empire.Average(x => x.Recorder.HqSearches)))} per game");
        double G(Func<ObjectivesRecorder, int> f) => (double)runs.Sum(x => f(x.Recorder)) / Math.Max(1, runs.Count);
        text.AppendLine(
            $"  openswr siege: decisions with a siege target {F(G(x => x.SiegeDays))} per game, bombardments tried {F(G(x => x.SiegeTries))}, issued {F(G(x => x.SiegeBombards))}, siege groups formed {F(G(x => x.SiegeGroups))}");
        // Siege: the HQ siege (openswr as Empire): days known, launches with strength against the known defence.
        var asEmpire = runs.Where(x => x.Result.OpenSWR == Owner.Empire).ToList();
        var launches = asEmpire.SelectMany(x => x.Recorder.SiegeLaunches).ToList();
        int en = Math.Max(1, asEmpire.Count);
        text.AppendLine(
            $"  openswr HQ siege (as Empire, {asEmpire.Count} games): days the HQ system was known {F((double)asEmpire.Sum(x => x.Recorder.HqKnownDays) / en)} per game, siege groups formed {F((double)asEmpire.Sum(x => x.Recorder.SiegeGroups) / en)}, launches {F((double)launches.Count / en)}"
            + (launches.Count == 0 ? ""
            : $" (combined strength {F(launches.Average(l => l.Strength))} against known defence {F(launches.Average(l => l.Defence))})")
            + $", bombardments {F((double)asEmpire.Sum(x => x.Recorder.Hq.Bombardments) / en)}, landings {F((double)asEmpire.Sum(x => x.Recorder.Hq.Landings) / en)} (won {asEmpire.Sum(x => x.Recorder.Hq.LandingsWon)}), HQ destroyed in {P(asEmpire.Count(x => x.Recorder.Hq.DestroyedDay is not null), asEmpire.Count)} of games"
            + (asEmpire.Any(x => x.Recorder.Hq.DestroyedDay is not null)
            ? $" (days {string.Join(" ", asEmpire.Where(x => x.Recorder.Hq.DestroyedDay is not null).Select(x => x.Recorder.Hq.DestroyedDay).OrderBy(d => d))})" : ""));
        foreach (string why in asEmpire.SelectMany(x => x.Recorder.SiegeAtTarget.Keys).Distinct().Order())
        {
            text.AppendLine(
                $"    siege decisions with own fleets at or bound for the HQ system: {why,-40} {F((double)asEmpire.Sum(x => x.Recorder.SiegeAtTarget.GetValueOrDefault(why)) / en)} per game");
        }

        double E(Func<ObjectivesRecorder, int> f) => (double)asEmpire.Sum(x => f(x.Recorder)) / en;
        int orbit = Math.Max(1, asEmpire.Sum(x => x.Recorder.HqOrbitDays));
        text.AppendLine(
            $"    Empire fleets in the HQ system's orbit: {F(E(x => x.HqOrbitDays))} days per game; of those days blockaded {P(asEmpire.Sum(x => x.Recorder.HqBlockadedDays), orbit)}, "
            + $"shields refuse a landing {P(asEmpire.Sum(x => x.Recorder.HqShieldedDays), orbit)}, Mon Mothma there {P(asEmpire.Sum(x => x.Recorder.HqOrbitMothmaDays), orbit)}, Alliance troops there {F((double)asEmpire.Sum(x => x.Recorder.HqOrbitTroops) / orbit)}");
        text.AppendLine(
            $"    Luke's own system taken while he sat in it idle: {F(E(x => x.LukeSystemTaken))} per game, in {asEmpire.Count(x => x.Recorder.LukeSystemTaken > 0)} games, mean Force then {F((double)asEmpire.Sum(x => x.Recorder.LukeSystemTakenForce) / Math.Max(1, asEmpire.Sum(x => x.Recorder.LukeSystemTaken)))}");
        text.AppendLine(
            $"    Empire minor characters with Force above 0: day 600 {F(E(x => x.ForceMinors600))}, at the end {F(E(x => x.ForceMinorsEnd))} per game");
        text.AppendLine($"    BareSingle: one-troop landings {F(E(x => x.BareSingleUses))} per game");
        text.AppendLine(
            $"    TailBombard: bombardments {F(E(x => x.TailBombards))}, followed by an own landing there within 10 days {F(E(x => x.TailBombardLandings))} per game");
        foreach (string key in asEmpire.SelectMany(x => x.Recorder.LukeTakes.Keys).Distinct().Order())
        {
            text.AppendLine(
                $"      takes under Luke: {key,-50} {F(E(x => x.LukeTakes.GetValueOrDefault(key)))} per game");
        }

        foreach (IGrouping<string, (GameResult Result, ObjectivesRecorder Recorder)> key
            in asEmpire.Where(x => x.Recorder.LukeAtFall is not null).GroupBy(x => x.Recorder.LukeAtFall!)
            .OrderBy(g => g.Key))
        {
            text.AppendLine(
                $"      Luke when the Alliance first falls to one system or none: {key.Key,-40} {key.Count()} games");
        }

        foreach (string key in asEmpire.SelectMany(x => x.Recorder.LukeAutorouting.Keys).Distinct().Order())
        {
            text.AppendLine(
                $"      Luke autorouting missions ended: {key,-50} {F(E(x => x.LukeAutorouting.GetValueOrDefault(key)))} per game");
        }

        text.AppendLine(
            $"    HQ relocations per game by the Empire fleets near the old site in the 10 days before: in its orbit {F(E(x => x.RelocationsFleetInOrbit))}, elsewhere in its sector {F(E(x => x.RelocationsFleetInSector))}, none {F(E(x => x.RelocationsNoFleet))}");
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            var held = runs.Where(x => x.Result.OpenSWR == side && x.Recorder.CoruscantDays > 0).ToList();
            if (held.Count == 0)
            {
                continue;
            }

            double days = held.Sum(x => x.Recorder.CoruscantDays);
            text.AppendLine(
                $"    Coruscant while Empire-held (openswr {side}, {held.Count} games, average over the days): usable planetary shields {F(held.Sum(x => x.Recorder.CoruscantShields) / days)}, "
                + $"other defence facilities {F(held.Sum(x => x.Recorder.CoruscantGuns) / days)}, Empire troops {F(held.Sum(x => x.Recorder.CoruscantTroops) / days)}");
        }
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            if (runs.Where(x => x.Result.OpenSWR == side).SelectMany(x => x.Recorder.CoruscantLandings)
                .ToList() is { Count: > 0 } landed)
            {
                text.AppendLine(
                    $"    Alliance landings on Coruscant (openswr {side}; day: troops against defenders, shields, result): "
                    + string.Join("; ",
                    landed.Select(l
                    => $"{l.Day}: {l.Attackers} against {l.Defenders}, {l.Shields} shields, {(l.Won ? "taken" : "held")}")));
            }
        }

        foreach (string fall in runs.SelectMany(x
            => x.Recorder.CoruscantFalls.Select(f
            => $"    Coruscant (openswr {x.Result.OpenSWR}) {f}")))
        {
            text.AppendLine(fall);
        }

        var asAlliance = runs.Where(x => x.Result.OpenSWR == Owner.Alliance).ToList();
        foreach (string why in asAlliance.SelectMany(x => x.Recorder.SiegeAtTarget.Keys).Distinct().Order())
        {
            text.AppendLine(
                $"    siege decisions with own fleets at or bound for Coruscant: {why,-40} {F((double)asAlliance.Sum(x => x.Recorder.SiegeAtTarget.GetValueOrDefault(why)) / Math.Max(1, asAlliance.Count))} per game");
        }
        // Objective abductions, estimate at the order against the outcome.
        var hunted = new List<(double Estimate, string Result)>();
        foreach ((GameResult r, ObjectivesRecorder? rec) in runs)
        {
            foreach ((int Day, uint Target, double Estimate, int AssumedCombat, bool Seen) e in rec.HuntEstimates)
            {
                if (rec.Attempts.FirstOrDefault(a => a.Side == r.OpenSWR && a.Kind == 98 && a.Target == e.Target
                    && a.Day >= e.Day && a.Day <= e.Day + 1) is { } a)
                {
                    hunted.Add((e.Estimate, a.Result));
                }
            }
        }

        text.AppendLine(
            $"  openswr objective abductions, estimate at the order against the outcome ({hunted.Count} matched of {runs.Sum(x => x.Recorder.HuntEstimates.Count)} sent):");
        foreach ((string label, double lo, double hi) in new[] { ("0.25-0.40", 0.25, 0.40), ("0.40-0.60", 0.40, 0.60),
            ("0.60-0.80", 0.60, 0.80), (">=0.80", 0.80, 9.0), ("<0.25", -1.0, 0.25) })
        {
            var b = hunted.Where(h => h.Estimate >= lo && h.Estimate < hi).ToList();
            if (b.Count == 0)
            {
                continue;
            }

            int ended = b.Count(h => h.Result != "running");
            text.AppendLine(
                $"    {label,-10} {b.Count,5}  mean estimate {F(b.Average(h => h.Estimate))}, succeeded {P(b.Count(h => h.Result == "succeeded"), ended)}, foiled {P(b.Count(h => h.Result == "foiled"), ended)}, failed {P(b.Count(h => h.Result == "failed"), ended)} (ended {ended})");
        }
        text.AppendLine("  missions against the four characters (per game; ended: succeeded / foiled / failed)");
        var attempts = runs.SelectMany(x => x.Recorder.Attempts.Select(a => (Who: Who(x.Result, a.Side), a))).ToList();
        foreach (IGrouping<(string Who, uint Target, string Kind), (string Who, Attempt a)> grp
            in attempts.GroupBy(x => (x.Who, x.a.Target,
            Kind: x.a.Kind is 98 or 99 ? Match.MissionName(x.a.Kind)
            : "other")).OrderBy(x => x.Key.Who).ThenBy(x => Array.IndexOf(Characters, x.Key.Target))
            .ThenBy(x => x.Key.Kind))
        {
            var l = grp.Select(x => x.a).ToList();
            text.AppendLine(
                $"    {grp.Key.Who,-8} {Name(grp.Key.Target),-10} {grp.Key.Kind,-13} {F((double)l.Count / Math.Max(1, runs.Count)),6}  {l.Count(a => a.Result == "succeeded")} / {l.Count(a => a.Result == "foiled")} / {l.Count(a => a.Result == "failed")}");
        }
        if (attempts.Count == 0)
        {
            text.AppendLine("    none");
        }
        // Abductions against the four characters by ending; Hunt orders matched as in the estimate table above.
        var hunt = new Dictionary<Attempt, (int AssumedCombat, bool Seen)>();
        foreach ((GameResult r, ObjectivesRecorder? rec) in runs)
        {
            foreach ((int Day, uint Target, double Estimate, int AssumedCombat, bool Seen) e in rec.HuntEstimates)
            {
                if (rec.Attempts.FirstOrDefault(a => a.Side == r.OpenSWR && a.Kind == 98 && a.Target == e.Target
                    && a.Day >= e.Day && a.Day <= e.Day + 1) is { } a)
                {
                    hunt.TryAdd(a, (e.AssumedCombat, e.Seen));
                }
            }
        }

        text.AppendLine(
            "  abductions against the four characters by ending (step 23b; ended: success / attempt lost (TaskStatus "
            + "2) / foiled (CompletionStatus 3, 4) / target gone (6) / other (TaskStatus/CompletionStatus × count); "
            + "step 24: split by the target directly in a system at the order (truth), travel days order to target "
            + "system)");
        var abd = attempts.Where(x => x.a.Kind == 98).ToList();
        foreach (IGrouping<(string Who, uint Target, bool Still), (string Who, Attempt a)> grp
            in abd.GroupBy(x => (x.Who, x.a.Target, Still: x.a.InSystemAtOrder)).OrderBy(x => x.Key.Who)
            .ThenBy(x => Array.IndexOf(Characters, x.Key.Target)).ThenByDescending(x => x.Key.Still))
        {
            var ended = grp.Select(x => x.a).Where(a => a.Result != "running").ToList();
            string End(Attempt a) => a.Succeeded ? "success"
                : a.Completion is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled ? "foiled"
                : a.Task == MissionTaskStatus.Failed ? "lost" : a.Completion == MissionCompletion.ObjectiveInvalid
                ? "gone" : "other";
            int N(string k) => ended.Count(a => End(a) == k);
            IEnumerable<string> other = ended.Where(a => End(a) == "other").GroupBy(a => $"{a.Task}/{a.Completion}")
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} × {g.Count()}");
            var h = ended.Where(hunt.ContainsKey).ToList();
            string M(IEnumerable<Attempt> l, Func<Attempt, double> f) => l.Any() ? F(l.Average(f)) : "-";
            text.AppendLine(
                $"    {grp.Key.Who,-8} {Name(grp.Key.Target),-10} {(grp.Key.Still ? "in system" : "elsewhere"),-9} {grp.Count(),4} sent, {ended.Count,4} ended: {N("success")} / {N("lost")} / {N("foiled")} / {N("gone")} / {N("other")}"
                + (N("other") == 0 ? "" : $" ({string.Join(", ", other)})")
                + $"; in the target system at the end {ended.Count(a => a.InSystemAtEnd)}; days order to end {M(ended, a => a.EndDay - a.Day)}; travel days {M(grp.Select(x => x.a).Where(a => a.TravelDays >= 0), a => a.TravelDays)}; EnhCombat true at the order {M(ended, a => a.CombatAtOrder)}, at the end {M(ended, a => a.CombatAtEnd)}"
                + (h.Count == 0 ? ""
                : $"; Hunt {h.Count}: assumed {M(h, a => hunt[a].AssumedCombat)} (true at the order {M(h, a => a.CombatAtOrder)}), seen live at the order {h.Count(a => hunt[a].Seen)}"));
        }
        if (abd.Count == 0)
        {
            text.AppendLine("    none");
        }

        text.AppendLine("  where the four characters sat (share of days, by the side that owns them)");
        foreach (uint r in Characters)
        {
            foreach (string who in new[] { "openswr", "original" })
            {
                // The character's side: Luke and Mon Mothma Alliance, Vader and Palpatine Empire.
                Owner side = r is Refs.Luke or Refs.Mothma ? Owner.Alliance : Owner.Empire;
                var days = runs.Where(x => Who(x.Result, side) == who).SelectMany(x => x.Recorder.People[r].Days)
                    .GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.Sum(y => y.Value));
                int total = days.Values.Sum();
                text.AppendLine($"    {Name(r),-10} ({who}) "
                    + (total == 0 ? "none"
                    : string.Join(", ",
                    days.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {P(x.Value, total)}"))));
            }
        }

        return text.ToString();
    }
}
