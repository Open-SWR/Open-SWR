using System.Globalization;
using System.Text;
using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>
/// Objectives recorder part: the Jedi path measurement. Luke's Force over the game, his heritage, his Force duels with
/// Vader and Palpatine, final battles, the days the Alliance held both leaders, where Vader and Palpatine sat in their
/// own systems, and the openswr side's Jedi path orders. Reads the state and the story trace only.
/// </summary>
public sealed partial class ObjectivesRecorder
{
    /// <summary>The game days at which Luke's Force is sampled.</summary>
    static readonly int[] ForceDays = [500, 1000, 2000];

    /// <summary>Luke's Force at each sample day reached, and at the last day seen.</summary>
    public SortedDictionary<int, int> LukeForce { get; } = [];

    /// <summary>Luke's Force at the last day seen.</summary>
    public int LukeForceEnd;

    /// <summary>The first day Luke knew his heritage, null if never.</summary>
    public int? HeritageDay;

    /// <summary>Force duels of Luke with Vader: evaded (Luke free at the day end) and captured.</summary>
    public (int Evaded, int Captured) VaderDuels;

    /// <summary>Force duels of Luke with Palpatine: evaded (Luke free at the day end) and captured.</summary>
    public (int Evaded, int Captured) PalpatineDuels;

    /// <summary>Final battles: won by Luke, lost.</summary>
    public (int Won, int Lost) FinalBattles;

    /// <summary>Days the Alliance held both Vader and Palpatine.</summary>
    public int LeadersHeldDays;

    /// <summary>Days Vader sat free in an own system: at Coruscant and elsewhere.</summary>
    public (int Coruscant, int Elsewhere) VaderHome;

    /// <summary>Days Palpatine sat free in an own system: at Coruscant and elsewhere.</summary>
    public (int Coruscant, int Elsewhere) PalpatineHome;

    /// <summary>The openswr side's Jedi path missions sent with Luke.</summary>
    public int LukeTrials;

    /// <summary>The openswr side's Jedi path decisions for Luke, counted by outcome.</summary>
    public Dictionary<string, int> LukeTrialReasons = [];

    /// <summary>
    /// Luke's evasions of foiled missions: his Force gains of the evasion size on days with no Force duel of his.
    /// </summary>
    public int LukeFoilEvasions;

    /// <summary>
    /// Luke's captures while trialling: captured on a day after he was on an espionage mission alone, below the final
    /// battle win Force and without his heritage.
    /// </summary>
    public int LukeTrialCaptures;

    /// <summary>
    /// Luke's Force duels with Vader below the final battle win Force, by what Luke did the day before: alone on
    /// espionage (on trial), returning, idle, or on another mission.
    /// </summary>
    public (int Trial, int Returning, int Idle, int Other) LowVaderDuels;

    /// <summary>The openswr side's foil trial targets dropped by the Vader clear rule.</summary>
    public int VaderClearDrops;

    /// <summary>The openswr side's Vader view ages when a trial is ordered: summed, and how many.</summary>
    public (int Sum, int Count) TrialVaderAges;

    /// <summary>What Luke did at the end of the day before: trial, return, idle or other.</summary>
    string _lukeErrand = "idle";

    bool _lukeTrialling;

    /// <summary>The install's final battle and Force detection values, as read at the first day.</summary>
    public string JediRules = "";

    int _story;
    bool _finalBattle;

    /// <summary>The daily Jedi path observation, called from the daily objectives observation.</summary>
    void JediDay(GameState game)
    {
        if (JediRules.Length == 0)
        {
            RuleSettings g = game.Rules;
            JediRules = $"final battle min Force {g.FinalBattleMinForce}, win Force {g.FinalBattleWinForce}, "
                + $"Luke evasion gain {g.LukeEvasionForceGain}, Force detection offset {g.ForceDetectionOffset}, "
                + $"Palpatine Force {game.Known.Palpatine?.Force}, Vader Force {game.Known.Vader?.Force}";
        }

        if (game.Known.Luke is { } luke)
        {
            LukeForceEnd = luke.Force;
            if (ForceDays.Contains(game.Day))
            {
                LukeForce[game.Day] = luke.Force;
            }

            if (luke.KnowsHeritage)
            {
                HeritageDay ??= game.Day;
            }

            if (_lukeTrialling && luke.Captured)
            {
                LukeTrialCaptures++;
            }

            string errandBefore = _lukeErrand;
            _lukeErrand = luke.Mission switch
            {
                null => "idle",
                { Kind: MissionKind.Espionage, Team.Count: 1, Decoys.Count: 0 } => "trial",
                { Kind: MissionKind.Return } => "return",
                _ => "other",
            };
            _lukeTrialling = !luke.Captured
                && !luke.KnowsHeritage
                && luke.Mission is { Kind: MissionKind.Espionage } m
                && m.Team.Count == 1
                && m.Decoys.Count == 0
                && luke.Force < game.Rules.FinalBattleWinForce;
            int gains = 0;
            bool duel = false;
            foreach (StoryEvent e in (game.StoryTrace ?? []).Skip(_story))
            {
                if (e.Kind == StoryPostKind.ForceChanged
                    && e.Key == luke
                    && e.New - e.Old == game.Rules.LukeEvasionForceGain)
                {
                    gains++;
                }

                duel |= e.Kind == StoryPostKind.ForceEncounter && (e.Key == luke || e.Other == luke);

                // A pairing posts once per member; the one keyed on Luke names his opponent.
                if (e.Kind != StoryPostKind.ForceEncounter || e.Old != 0 || e.New != 1 || e.Key != luke)
                {
                    continue;
                }

                if (e.Other?.Ref == Refs.Vader)
                {
                    if (luke.Force < game.Rules.FinalBattleWinForce)
                    {
                        LowVaderDuels = errandBefore switch
                        {
                            "trial" => LowVaderDuels with { Trial = LowVaderDuels.Trial + 1 },
                            "return" => LowVaderDuels with { Returning = LowVaderDuels.Returning + 1 },
                            "idle" => LowVaderDuels with { Idle = LowVaderDuels.Idle + 1 },
                            _ => LowVaderDuels with { Other = LowVaderDuels.Other + 1 },
                        };
                    }

                    VaderDuels = luke.Captured
                        ? (VaderDuels.Evaded, VaderDuels.Captured + 1)
                        : (VaderDuels.Evaded + 1, VaderDuels.Captured);
                }
                else if (e.Other?.Ref == Refs.Palpatine)
                {
                    PalpatineDuels = luke.Captured
                        ? (PalpatineDuels.Evaded, PalpatineDuels.Captured + 1)
                        : (PalpatineDuels.Evaded + 1, PalpatineDuels.Captured);
                }
            }

            if (!duel)
            {
                LukeFoilEvasions += gains;
            }
        }

        _story = game.StoryTrace?.Count ?? 0;
        bool held = game.Known.Vader is { Captured: true, Owner: Owner.Alliance }
            && game.Known.Palpatine is { Captured: true, Owner: Owner.Alliance };
        if (Story.Has(game, StoryFlag.FinalBattle) && !_finalBattle)
        {
            FinalBattles = held ? (FinalBattles.Won + 1, FinalBattles.Lost) : (FinalBattles.Won, FinalBattles.Lost + 1);
        }

        _finalBattle = Story.Has(game, StoryFlag.FinalBattle);
        if (held)
        {
            LeadersHeldDays++;
        }

        (int, int) Home(Character? c, (int Coruscant, int Elsewhere) days) =>
            c is { Destroyed: false, Captured: false, OnMission: false } && Place(c) == "own system"
                ? c.System == game.Known.Coruscant ? (days.Coruscant + 1, days.Elsewhere) : (days.Coruscant, days.Elsewhere + 1)
                : days;
        VaderHome = Home(game.Known.Vader, VaderHome);
        PalpatineHome = Home(game.Known.Palpatine, PalpatineHome);
    }

    /// <summary>The Jedi path lines of the report for the games of one side and player.</summary>
    static void JediLines(StringBuilder text, List<(GameResult Result, ObjectivesRecorder Recorder)> games)
    {
        if (games.Count == 0)
        {
            return;
        }

        string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
        double Mean(Func<ObjectivesRecorder, int> f) => (double)games.Sum(x => f(x.Recorder)) / games.Count;
        string ForceAt(int day) => games.Where(x => x.Recorder.LukeForce.ContainsKey(day)).ToList() is { Count: > 0 } at
            ? F(at.Average(x => x.Recorder.LukeForce[day]))
            : "-";
        string VaderAge() => games.Sum(x => x.Recorder.TrialVaderAges.Count) is var n and > 0
            ? F((double)games.Sum(x => x.Recorder.TrialVaderAges.Sum) / n)
            : "-";
        var heritage = games.Where(x => x.Recorder.HeritageDay is not null).ToList();
        text.AppendLine($"    Jedi path rules: {games[0].Recorder.JediRules}");
        text.AppendLine(
            $"    Luke Force: day 500 {ForceAt(500)}, day 1000 {ForceAt(1000)}, day 2000 {ForceAt(2000)}, end {F(Mean(x => x.LukeForceEnd))}; "
            + $"heritage known in {heritage.Count} of {games.Count} games (first day {(heritage.Count == 0 ? "-" : F(heritage.Average(x => x.Recorder.HeritageDay!.Value)))})");
        text.AppendLine(
            $"    Luke duels per game: Vader evaded {F(Mean(x => x.VaderDuels.Evaded))} captured {F(Mean(x => x.VaderDuels.Captured))}, "
            + $"Palpatine evaded {F(Mean(x => x.PalpatineDuels.Evaded))} captured {F(Mean(x => x.PalpatineDuels.Captured))}; "
            + $"final battles per game won {F(Mean(x => x.FinalBattles.Won))} lost {F(Mean(x => x.FinalBattles.Lost))}; "
            + $"days both leaders held {F(Mean(x => x.LeadersHeldDays))} (in {games.Count(x => x.Recorder.LeadersHeldDays > 0)} games)");
        text.AppendLine(
            $"    JediPath per game: LukeTrials orders {F(Mean(x => x.LukeTrials))}, Luke foil evasions {F(Mean(x => x.LukeFoilEvasions))}, "
            + $"Luke captures while trialling {F(Mean(x => x.LukeTrialCaptures))}, "
            + $"VaderClear drops {F(Mean(x => x.VaderClearDrops))}, Vader view age at a trial order {VaderAge()}; "
            + $"days free in an own system: Vader at Coruscant {F(Mean(x => x.VaderHome.Coruscant))} elsewhere {F(Mean(x => x.VaderHome.Elsewhere))}, "
            + $"Palpatine at Coruscant {F(Mean(x => x.PalpatineHome.Coruscant))} elsewhere {F(Mean(x => x.PalpatineHome.Elsewhere))}");
        text.AppendLine(
            $"    Luke Vader duels below win Force per game: on trial {F(Mean(x => x.LowVaderDuels.Trial))}, "
            + $"returning {F(Mean(x => x.LowVaderDuels.Returning))}, idle {F(Mean(x => x.LowVaderDuels.Idle))}, "
            + $"other {F(Mean(x => x.LowVaderDuels.Other))}");
        IEnumerable<string> reasons = games.SelectMany(x => x.Recorder.LukeTrialReasons)
            .GroupBy(p => p.Key)
            .OrderByDescending(g => g.Sum(p => p.Value))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key} {F((double)g.Sum(p => p.Value) / games.Count)}");
        text.AppendLine($"    Luke trial decisions per game: {string.Join(", ", reasons)}");
    }
}
