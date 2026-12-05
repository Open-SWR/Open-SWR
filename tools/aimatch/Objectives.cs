using OpenSWR.Sim;

namespace OpenSWR.AiMatch;

/// <summary>
/// Measurement only: the standard-mode victory objectives per game. The four major characters (captures, releases,
/// where they sat), the Alliance HQ (the first object of the headquarters families by key, as Victory.Recompute) and
/// Coruscant (enemy fleets arriving, battles, bombardments, troop landings, owner changes, destroyed), missions against
/// the four characters, and the conditions met at the last day. An observer: reads the state once per day, draws
/// nothing, writes nothing.
/// </summary>
public sealed partial class ObjectivesRecorder
{
    static readonly uint[] Characters = [Refs.Luke, Refs.Mothma, Refs.Vader, Refs.Palpatine, Refs.Han, Refs.Chewbacca,
        Refs.Leia];
    /// <summary>Alliance major characters whose escape from the Empire costs score.</summary>
    static readonly uint[] AllianceMajors = [Refs.Luke, Refs.Mothma, Refs.Han, Refs.Chewbacca, Refs.Leia];
    static string Name(uint r) => r switch
    {
        Refs.Luke => "Luke",
        Refs.Mothma => "Mon Mothma",
        Refs.Vader => "Vader",
        Refs.Palpatine => "Palpatine",
        Refs.Han => "Han",
        Refs.Chewbacca => "Chewbacca",
        _ => "Leia"
    };

    /// <summary>Per character: capture history and days per place.</summary>
    public sealed class Person
    {
        /// <summary>The first day the character was captured, null if never.</summary>
        public int? FirstCaptured;
        /// <summary>Times captured.</summary>
        public int Captures;
        /// <summary>Times rescued.</summary>
        public int Rescued;
        /// <summary>Times escaped.</summary>
        public int Escaped;
        /// <summary>The character was captured at the last day seen.</summary>
        public bool CapturedAtEnd;
        /// <summary>Days spent per kind of place.</summary>
        public Dictionary<string, int> Days { get; } = [];
    }

    /// <summary>The HQ or Coruscant: events by the side that wants it.</summary>
    public sealed class Target
    {
        /// <summary>
        /// The first day the wanting side knew the target and the day it was destroyed, null if never.
        /// </summary>
        public int? KnownDay;
        /// <summary>
        /// The first day the wanting side knew the target and the day it was destroyed, null if never.
        /// </summary>
        public int? DestroyedDay;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int Arrivals;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int Battles;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int Bombardments;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int Landings;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int LandingsWon;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int OwnerChanges;
        /// <summary>
        /// Counts of enemy fleet arrivals, battles, bombardments, troop landings, landings won, owner changes and
        /// relocations.
        /// </summary>
        public int Relocations;
    }

    /// <summary>A mission of either side against one of the four characters.</summary>
    public sealed class Attempt(Owner side, uint target, uint kind, int day = 0)
    {
        /// <summary>The game day the mission was ordered.</summary>
        public int Day { get; } = day;
        /// <summary>The side that sent the mission.</summary>
        public Owner Side { get; } = side;
        /// <summary>The character the mission goes against.</summary>
        public uint Target { get; } = target;
        /// <summary>The mission kind.</summary>
        public uint Kind { get; } = kind;
        /// <summary>The mission succeeded.</summary>
        public bool Succeeded;
        /// <summary>How the mission ended; running until it does.</summary>
        public string Result = "running";
        /// <summary>
        /// Abduction ending: the ending (day, TaskStatus, CompletionStatus, target in the mission's target system) and
        /// the target's true EnhCombat at the order and the end.
        /// </summary>
        public int EndDay;
        /// <summary>
        /// Abduction ending: the ending (day, TaskStatus, CompletionStatus, target in the mission's target system) and
        /// the target's true EnhCombat at the order and the end.
        /// </summary>
        public int CombatAtOrder;
        /// <summary>
        /// Abduction ending: the ending (day, TaskStatus, CompletionStatus, target in the mission's target system) and
        /// the target's true EnhCombat at the order and the end.
        /// </summary>
        public int CombatAtEnd;
        /// <summary>The task status at the end.</summary>
        public MissionTaskStatus Task;
        /// <summary>The completion status at the end.</summary>
        public MissionCompletion Completion;
        /// <summary>The target was directly in the mission's target system at the end.</summary>
        public bool InSystemAtEnd;
        /// <summary>
        /// Abduction target: the target directly in a system at the order (truth), and the team's travel days from the
        /// mission origin to the target system (slowest member; -1 unknown).
        /// </summary>
        public bool InSystemAtOrder;
        /// <summary>Travel days of the slowest member; -1 means unknown.</summary>
        public int TravelDays = -1;
    }

    /// <summary>The tracked characters by record reference.</summary>
    public Dictionary<uint, Person> People { get; } = Characters.ToDictionary(r => r, _ => new Person());
    /// <summary>Events at the Alliance headquarters.</summary>
    public Target Hq { get; } = new();
    /// <summary>Events at Coruscant.</summary>
    public Target Coruscant { get; } = new();
    /// <summary>Every mission against the tracked characters.</summary>
    public List<Attempt> Attempts { get; } = [];
    /// <summary>The victory mode of the game; -1 until read.</summary>
    public int Mode = -1;
    /// <summary>The day the game was won, null if it was not.</summary>
    public int? VictoryDay;
    /// <summary>The winning side; none while the game runs.</summary>
    public Owner Winner = Owner.None;
    /// <summary>
    /// The Alliance's road to its victory: one entry per day one of its conditions, or Luke's captivity, changed.
    /// </summary>
    public List<string> AlliancePath { get; } = [];
    (bool Vader, bool Palpatine, bool Coruscant, bool Luke) _allianceState;
    /// <summary>How many of the 3 conditions the Empire meets, at the last day seen.</summary>
    public int EmpireMet;
    /// <summary>How many of the 3 conditions the Alliance meets, at the last day seen.</summary>
    public int AllianceMet;
    /// <summary>Empire score at the last day seen: 1 per Empire system, 25 for Luke held, 10 for Mon Mothma held, 5
    /// each for Han and Chewbacca held, 10 for the Alliance HQ gone; minus 1 per system the Empire lost during the
    /// game, minus 10 each for Vader and Palpatine held by the Alliance or dead, minus 20 per time the Empire lost
    /// Coruscant, minus 25 per Luke escape and 10 per escape of another Alliance major character.</summary>
    public int EmpireScore;
    /// <summary>The score's parts at the last day seen, for the report.</summary>
    public string EmpireScoreParts = "";
    /// <summary>
    /// The Alliance score's parts at the last day seen: systems the Alliance lost during the game, the Alliance HQ
    /// gone, Luke and Mon Mothma held by the Empire or dead, escapes of Vader and of Palpatine.
    /// </summary>
    public string AllianceScoreParts = "";
    /// <summary>The openswr side's hunt (Hunt): espionage missions sent.</summary>
    public int HuntSpies;
    /// <summary>The openswr side's HQ search (Empire side): candidate systems left at the end.</summary>
    public int HqLeft;
    /// <summary>The openswr side's HQ search (Empire side): relocations seen.</summary>
    public int HqRelocations;
    /// <summary>The openswr side's siege: decisions with a siege target.</summary>
    public int SiegeDays;
    /// <summary>The openswr side's siege: bombardments tried.</summary>
    public int SiegeTries;
    /// <summary>The openswr side's siege: bombardments issued.</summary>
    public int SiegeBombards;
    /// <summary>Count of bare single-system hunts.</summary>
    public int BareSingleUses;
    /// <summary>Count of headquarters searches.</summary>
    public int HqSearches;
    /// <summary>
    /// TailBombard: bombardments issued under the flag, and those followed by an own landing on the system within 10
    /// days.
    /// </summary>
    public int TailBombards;
    /// <summary>
    /// TailBombard: bombardments issued under the flag, and those followed by an own landing on the system within 10
    /// days.
    /// </summary>
    public int TailBombardLandings;
    readonly List<(int Day, uint System)> _empireLandings = [];
    /// <summary>The day the Empire first found the headquarters, null if never.</summary>
    public int? HqFound;
    /// <summary>Days a hunted character went untracked, per character.</summary>
    public List<(uint Character, int Days)> TrackGaps { get; } = [];
    /// <summary>
    /// Objective abduction estimates (Hunt gate), siege groups formed (Siege), siege launches (strength, known
    /// defence), days the Empire view knew the HQ system.
    /// </summary>
    public List<(int Day, uint Target, double Estimate, int AssumedCombat, bool Seen)> HuntEstimates { get; } = [];
    /// <summary>Siege groups formed.</summary>
    public int SiegeGroups;
    /// <summary>Days the Empire view knew the headquarters system.</summary>
    public int HqKnownDays;
    /// <summary>Siege launches: day, strength and known defence.</summary>
    public List<(int Day, int Strength, int Defence)> SiegeLaunches { get; } = [];
    /// <summary>Siege launches by the situation at the target.</summary>
    public SortedDictionary<string, int> SiegeAtTarget { get; } = [];
    /// <summary>
    /// The HQ system while Empire fleets sit in its orbit (truth, per day): days, days with the system blockaded, days
    /// with enough usable planetary shields to refuse a landing, the Alliance troops there (sum over the days), days
    /// with Mon Mothma there.
    /// </summary>
    public int HqOrbitDays;
    /// <summary>
    /// The HQ system while Empire fleets sit in its orbit (truth, per day): days, days with the system blockaded, days
    /// with enough usable planetary shields to refuse a landing, the Alliance troops there (sum over the days), days
    /// with Mon Mothma there.
    /// </summary>
    public int HqBlockadedDays;
    /// <summary>
    /// The HQ system while Empire fleets sit in its orbit (truth, per day): days, days with the system blockaded, days
    /// with enough usable planetary shields to refuse a landing, the Alliance troops there (sum over the days), days
    /// with Mon Mothma there.
    /// </summary>
    public int HqShieldedDays;
    /// <summary>
    /// The HQ system while Empire fleets sit in its orbit (truth, per day): days, days with the system blockaded, days
    /// with enough usable planetary shields to refuse a landing, the Alliance troops there (sum over the days), days
    /// with Mon Mothma there.
    /// </summary>
    public int HqOrbitTroops;
    /// <summary>
    /// The HQ system while Empire fleets sit in its orbit (truth, per day): days, days with the system blockaded, days
    /// with enough usable planetary shields to refuse a landing, the Alliance troops there (sum over the days), days
    /// with Mon Mothma there.
    /// </summary>
    public int HqOrbitMothmaDays;
    /// <summary>Leader moves of the openswr side's guarded rest (zero without the flag).</summary>
    public int GuardedRestMoves;
    /// <summary>The day of the openswr side's first guarded rest move (null: none).</summary>
    public int? GuardedRestFirstDay;
    /// <summary>HQ shift moves of the openswr side (zero without the flag).</summary>
    public int HqShiftMoves;
    /// <summary>The day of the openswr side's first HQ shift move (null: none).</summary>
    public int? HqShiftFirstDay;
    /// <summary>The openswr side's HQ shift moves by trigger.</summary>
    public Dictionary<string, int> HqShiftTriggers = [];
    /// <summary>The openswr side's defence generals made general in threatened systems.</summary>
    public int DefenceGeneralPosts;
    /// <summary>The openswr side's defence general moves to threatened systems.</summary>
    public int DefenceGeneralMoves;
    /// <summary>The openswr side's bombard admirals made admiral aboard group fleets.</summary>
    public int BombardAdmiralPosts;
    /// <summary>The openswr side's risk reserve kept back from the shipyards, summed over the decisions.</summary>
    public int RiskReserveSum;
    /// <summary>The openswr side's production decisions with a risk reserve.</summary>
    public int RiskReserveDecisions;
    /// <summary>The openswr side's diplomacy missions on own systems recalled by the neutral release.</summary>
    public int NeutralReleases;
    /// <summary>The openswr side's enemy missions seen as hostile at own systems (counter-intelligence).</summary>
    public int CounterIntelThreats;
    /// <summary>The openswr side's major characters moved away from a seen threat (counter-intelligence).</summary>
    public int CounterIntelProtects;
    /// <summary>The openswr side's troops sent to a seen threat (counter-intelligence).</summary>
    public int CounterIntelDetectors;
    /// <summary>The openswr side's blockades sent.</summary>
    public int BlockadesSent;
    /// <summary>The Alliance openswr side's blockade turns: the sum of the fleets the step could take.</summary>
    public int BlockadeCandidateSum;
    /// <summary>The Alliance openswr side's blockade turns.</summary>
    public int BlockadeDecisions;
    /// <summary>The openswr side's fleet hunt strikes launched.</summary>
    public int FleetHuntLaunches;
    /// <summary>The openswr side's support hold: diplomacy missions sent to fragile own systems.</summary>
    public int SupportHoldSent;
    /// <summary>The openswr side's support hold: held systems lifted to the control share while still own.</summary>
    public int SupportHoldLifted;
    /// <summary>The openswr side's race diplomacy missions sent to contested neutrals.</summary>
    public int RaceDiplomacySent;
    /// <summary>
    /// The openswr side's last-systems endgame (Alliance): swarm decisions in it, attack launches and troop landings
    /// ordered in it, reconnaissance sent in it and those of them sent to a hidden Empire system.
    /// </summary>
    public int SweepDecisions;
    /// <summary>The openswr side's early sweep (Alliance): swarm decisions under it.</summary>
    public int EarlySweepDecisions;
    /// <summary>See <see cref="SweepDecisions"/>.</summary>
    public int SweepLaunches;
    /// <summary>See <see cref="SweepDecisions"/>.</summary>
    public int SweepLandings;
    /// <summary>See <see cref="SweepDecisions"/>.</summary>
    public int LastScoutRecon;
    /// <summary>See <see cref="SweepDecisions"/>.</summary>
    public int LastScoutHidden;
    /// <summary>
    /// The openswr side's evacuate decisions at systems with at least 6 own usable troops (one per system and incoming
    /// episode): episodes, those with troops moved out, the troops moved, those lost to a troop landing within 10 days.
    /// </summary>
    public int GarrisonsSeen;
    /// <summary>Of <see cref="GarrisonsSeen"/>: episodes with troops moved out.</summary>
    public int GarrisonsEvacuated;
    /// <summary>Of <see cref="GarrisonsSeen"/>: troops moved out.</summary>
    public int GarrisonTroopsMoved;
    /// <summary>Of <see cref="GarrisonsSeen"/>: systems lost to a troop landing within 10 days.</summary>
    public int GarrisonsLost;
    /// <summary>Every won troop landing: day, system ref, the defending side.</summary>
    readonly List<(int Day, uint System, Owner Defender)> _wonLandings = [];
    /// <summary>
    /// The Alliance's last systems (truth, per day the Alliance owns 2 or fewer systems): system-days by the first
    /// reason a zero-defender Empire landing there would fail or not happen (shields, no Empire fleet in orbit, not
    /// blockaded, Empire fleets in orbit without troops, troops in orbit but no landing; "landing" when an Empire
    /// landing came that day).
    /// </summary>
    public SortedDictionary<string, int> LastSystems { get; } = [];
    /// <summary>
    /// Times the Alliance system Luke sat in directly (idle, not captured) the day before became the Empire's, and his
    /// Force at those times.
    /// </summary>
    public int LukeSystemTaken;
    /// <summary>
    /// Times the Alliance system Luke sat in directly (idle, not captured) the day before became the Empire's, and his
    /// Force at those times.
    /// </summary>
    public int LukeSystemTakenForce;
    StarSystem? _lukeIn;
    /// <summary>Empire minor characters with Force above 0 at day 600.</summary>
    public int ForceMinors600;
    /// <summary>Empire minor characters with Force above 0 at the last day seen.</summary>
    public int ForceMinorsEnd;
    /// <summary>
    /// Per take under Luke: the day before (Empire fleet in orbit, view placed him there and its age, Vader free and
    /// his travel days).
    /// </summary>
    (bool Fleet, string View, string Vader, bool VaderAboard) _lukeBefore;
    /// <summary>Takes under Luke by dimension value, and the end of each autorouting mission Luke was on.</summary>
    public SortedDictionary<string, int> LukeTakes { get; } = [];
    /// <summary>Ends of the autorouting missions Luke was on, by outcome.</summary>
    public SortedDictionary<string, int> LukeAutorouting { get; } = [];
    /// <summary>Luke's state on the first day the Alliance owns at most one system (once per game).</summary>
    public string? LukeAtFall;
    readonly HashSet<Mission> _lukeRoutes = [];
    /// <summary>
    /// HQ relocations by what the Empire had near the old site in the 10 days before: a fleet in its orbit, a fleet
    /// elsewhere in its sector, none.
    /// </summary>
    public int RelocationsFleetInOrbit;
    /// <summary>
    /// HQ relocations by what the Empire had near the old site in the 10 days before: a fleet in its orbit, a fleet
    /// elsewhere in its sector, none.
    /// </summary>
    public int RelocationsFleetInSector;
    /// <summary>
    /// HQ relocations by what the Empire had near the old site in the 10 days before: a fleet in its orbit, a fleet
    /// elsewhere in its sector, none.
    /// </summary>
    public int RelocationsNoFleet;
    int _sinceOrbit = 1000;
    int _sinceSector = 1000;
    /// <summary>
    /// Coruscant while the Empire owns it (sums over the days): usable planetary shields, other defence facilities,
    /// Empire troops; and the days.
    /// </summary>
    public long CoruscantShields;
    /// <summary>
    /// Coruscant while the Empire owns it (sums over the days): usable planetary shields, other defence facilities,
    /// Empire troops; and the days.
    /// </summary>
    public long CoruscantGuns;
    /// <summary>
    /// Coruscant while the Empire owns it (sums over the days): usable planetary shields, other defence facilities,
    /// Empire troops; and the days.
    /// </summary>
    public long CoruscantTroops;
    /// <summary>
    /// Coruscant while the Empire owns it (sums over the days): usable planetary shields, other defence facilities,
    /// Empire troops; and the days.
    /// </summary>
    public long CoruscantDays;
    /// <summary>
    /// The Alliance's troop landings on Coruscant: day, troops landing, defenders before, usable planetary shields that
    /// day, taken.
    /// </summary>
    public List<(int Day, int Attackers, int Defenders, int Shields, bool Won)> CoruscantLandings { get; } = [];
    /// <summary>
    /// One line per time the Alliance took Coruscant: the last changes of its state while the Empire held it.
    /// </summary>
    public List<string> CoruscantFalls { get; } = [];
    /// <summary>
    /// Coruscant's state on each day it changed while Empire-held: usable shields, shields in all, Empire troops, enemy
    /// capital ships in orbit, blockade.
    /// </summary>
    readonly List<(int Day, int UsableShields, int Shields, int Troops, int EnemyShips,
        bool Blockade)> _coruscantStates = [];

    /// <summary>Copies the openswr controller's hunt figures at the game end.</summary>
    public void Hunted(MatchRecorder ai)
    {
        (SiegeDays, SiegeTries, SiegeBombards) = (ai.SiegeDays, ai.SiegeBombardTries, ai.SiegeBombards);
        BareSingleUses = ai.BareSingleUses;
        GuardedRestMoves = ai.GuardedRestMoves;
        GuardedRestFirstDay = ai.GuardedRestFirstDay;
        LukeTrials = ai.LukeTrials;
        LukeTrialReasons = ai.LukeTrialReasons;
        (VaderClearDrops, TrialVaderAges) = (ai.VaderClearDrops, (ai.LukeTrialVaderAgeSum, ai.LukeTrialVaderAges));
        (SupportHoldSent, SupportHoldLifted) = (ai.SupportHoldSent, ai.SupportHoldLifted);
        RaceDiplomacySent = ai.RaceDiplomacySent;
        (SweepDecisions, SweepLaunches, SweepLandings) = (ai.SweepDecisions, ai.SweepLaunches, ai.SweepLandings);
        (LastScoutRecon, LastScoutHidden) = (ai.LastScoutRecon, ai.LastScoutHidden);
        EarlySweepDecisions = ai.EarlySweepDecisions;
        (HqShiftMoves, HqShiftFirstDay, HqShiftTriggers) = (ai.HqShiftMoves, ai.HqShiftFirstDay, ai.HqShiftTriggers);
        (DefenceGeneralPosts, DefenceGeneralMoves) = (ai.DefenceGeneralPosts, ai.DefenceGeneralMoves);
        BombardAdmiralPosts = ai.BombardAdmiralPosts;
        (RiskReserveSum, RiskReserveDecisions) = (ai.RiskReserveSum, ai.RiskReserveDecisions);
        NeutralReleases = ai.NeutralReleases;
        (CounterIntelThreats, CounterIntelProtects, CounterIntelDetectors) =
            (ai.CounterIntelThreats, ai.CounterIntelProtects, ai.CounterIntelDetectors);
        (BlockadesSent, BlockadeCandidateSum, BlockadeDecisions) =
            (ai.BlockadesSent, ai.BlockadeCandidateSum, ai.BlockadeDecisions);
        FleetHuntLaunches = ai.FleetHuntLaunches;
        Garrisons(ai.Evacuations);
        TailBombards = ai.TailBombardLog.Count;
        TailBombardLandings = ai.TailBombardLog.Count(b => _empireLandings.Any(l => l.System == b.System
            && l.Day >= b.Day && l.Day <= b.Day + 10));
        SiegeLaunches.AddRange(ai.SiegeLaunches);
        SiegeGroups = ai.SiegeJoined.Count;
        foreach ((string why, int n) in ai.SiegeAtTarget ?? [])
        {
            SiegeAtTarget[why] = n;
        }
    }
    /// <summary>
    /// Folds the evacuate decisions into episodes: a system's decisions belong to one episode while each comes within
    /// 10 days of the one before. An episode counts when its first decision saw at least 6 own usable troops.
    /// </summary>
    void Garrisons(List<(int Day, uint System, Owner Side, int Troops, int Moved)> evacuations)
    {
        const int Window = 10;
        foreach (IGrouping<uint, (int Day, uint System, Owner Side, int Troops, int Moved)> bySystem
            in evacuations.GroupBy(e => e.System))
        {
            var episodes = new List<List<(int Day, uint System, Owner Side, int Troops, int Moved)>>();
            foreach ((int Day, uint System, Owner Side, int Troops, int Moved) e in bySystem.OrderBy(e => e.Day))
            {
                if (episodes.Count == 0 || e.Day - episodes[^1][^1].Day > Window)
                {
                    episodes.Add([]);
                }

                episodes[^1].Add(e);
            }
            foreach (List<(int Day, uint System, Owner Side, int Troops, int Moved)> episode
                in episodes.Where(x => x[0].Troops >= 6))
            {
                int moved = episode.Sum(e => e.Moved);
                GarrisonsSeen++;
                GarrisonsEvacuated += moved > 0 ? 1 : 0;
                GarrisonTroopsMoved += moved;
                (int day, uint system, Owner side, _, _) = episode[0];
                GarrisonsLost += _wonLandings.Any(l => l.System == system && l.Defender == side
                    && l.Day >= day && l.Day <= day + Window) ? 1 : 0;
            }
        }
    }

    readonly Dictionary<Mission, Attempt> _missions = [];
    readonly Dictionary<uint, bool> _captured = [];
    HashSet<Fleet> _atHq = [];
    HashSet<Fleet> _atCoruscant = [];
    StarSystem? _hqAt;
    int _battles;
    int _strikes;
    int _assaults;
    int _changes;

    /// <summary>
    /// Called after every clock step: fleets of the wanting side at the HQ system and Coruscant (a fleet that arrives,
    /// fights and leaves or dies within one day still counts).
    /// </summary>
    public void Tick(GameState game)
    {
        if (_hqAt is not null)
        {
            _atHq = Arrivals(Hq, _hqAt, Owner.Empire, _atHq);
        }

        _cor ??= game.Known.Coruscant;
        if (_cor is not null)
        {
            _atCoruscant = Arrivals(Coruscant, _cor, Owner.Alliance, _atCoruscant);
        }
    }

    StarSystem? _cor;

    static HashSet<Fleet> Arrivals(Target t, StarSystem s, Owner by, HashSet<Fleet> before)
    {
        var now = s.Contents.OfType<Fleet>().Where(f => f.Owner == by && f.Existing).ToHashSet();
        t.Arrivals += now.Count(f => !before.Contains(f));
        return now;
    }
}
