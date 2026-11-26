using OpenSWR.Data.Dat;
using System.Globalization;
using System.Text;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>
/// Measurement only: the standard-mode victory objectives per game. The four major characters (captures, releases,
/// where they sat), the Alliance HQ (the first object of the headquarters families by key, as Victory.Recompute) and
/// Coruscant (enemy fleets arriving, battles, bombardments, troop landings, owner changes, destroyed), missions against
/// the four characters, and the conditions met at the last day. An observer: reads the state once per day, draws
/// nothing, writes nothing.
/// </summary>
public sealed class ObjectivesRecorder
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
        /// <summary>Times captured, times rescued and times escaped.</summary>
        public int Captures;
        /// <summary>Times captured, times rescued and times escaped.</summary>
        public int Rescued;
        /// <summary>Times captured, times rescued and times escaped.</summary>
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
    /// <summary>Of the 3 conditions, at the last day seen.</summary>
    public int EmpireMet;
    /// <summary>Of the 3 conditions, at the last day seen.</summary>
    public int AllianceMet;
    /// <summary>Empire score at the last day seen: 1 per Empire system, 25 for Luke held, 10 for Mon Mothma held, 5
    /// each for Han and Chewbacca held, 10 for the Alliance HQ gone; minus 1 per system the Empire lost during the
    /// game, minus 10 each for Vader and Palpatine held by the Alliance or dead, minus 20 per time the Empire lost
    /// Coruscant, minus 25 per Luke escape and 10 per escape of another Alliance major character.</summary>
    public int EmpireScore;
    /// <summary>The score's parts at the last day seen, for the report.</summary>
    public string EmpireScoreParts = "";
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int HuntSpies;
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int HqLeft;
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int HqRelocations;
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int SiegeDays;
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int SiegeTries;
    /// <summary>The openswr side's hunt (Hunt): espionage sent, track gaps, HQ search (Empire side).</summary>
    public int SiegeBombards;
    /// <summary>Counts of bare single-system hunts and of headquarters searches.</summary>
    public int BareSingleUses;
    /// <summary>Counts of bare single-system hunts and of headquarters searches.</summary>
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
    /// <summary>Siege groups formed and days the Empire view knew the headquarters system.</summary>
    public int SiegeGroups;
    /// <summary>Siege groups formed and days the Empire view knew the headquarters system.</summary>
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
    /// <summary>Empire minor characters with Force above 0 at day 600 and at the last day seen.</summary>
    public int ForceMinors600;
    /// <summary>Empire minor characters with Force above 0 at day 600 and at the last day seen.</summary>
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

    /// <summary>Called once at the end of every game day, after <see cref="BombardRecorder.Day"/>.</summary>
    public void Day(GameState game, IReadOnlyList<OwnerChange> changes, BombardRecorder bombard)
    {
        Mode = game.Settings.VictoryFlag;
        foreach (Mission m in game.Missions.Where(m => !_missions.ContainsKey(m) && m.Objective is Character c
            && Characters.Contains(c.Ref)))
        {
            Attempts.Add(_missions[m] = new(m.Owner, m.Objective!.Ref, (uint)m.Kind, game.Day)
            {
                CombatAtOrder = Missions.Enhanced(game, (Character)m.Objective, SkillIndex.Combat),
                InSystemAtOrder = m.Objective.Container is StarSystem,
                TravelDays = m.TargetLocation?.System is { } to && m.Team.Count > 0
                    ? m.Team.Max(a => m.Origin == to ? 0 : m.Origin is StarSystem from
                    ? Orders.TravelDays(game, from, to, Orders.Speed(game, a)) : 1) : -1,
            });
        }

        foreach ((Mission m, Attempt? a) in _missions.Where(x => x.Value.Result == "running"))
        {
            if (m.TaskStatus == MissionTaskStatus.Succeeded)
            {
                a.Succeeded = true;
            }

            if (m.CompletionStatus != MissionCompletion.None || m.Deleted)
            {
                a.Result = a.Succeeded ? "succeeded"
                    : m.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled ? "foiled"
                    : "failed";
                (a.EndDay, a.Task, a.Completion) = (game.Day, m.TaskStatus, m.CompletionStatus);
                if (game.Characters.FirstOrDefault(x => x.Ref == a.Target) is { } c)
                {
                    a.CombatAtEnd = Missions.Enhanced(game, c, SkillIndex.Combat);
                    a.InSystemAtEnd = m.TargetLocation?.System is { } s && c.System == s;
                }
            }
        }
        Dictionary<uint, Character?> chars =
            Characters.ToDictionary(r => r, r => game.Characters.FirstOrDefault(c => c.Ref == r));
        if (LukeAtFall is null && game.SystemsOf(Owner.Alliance).Count() <= 1
            && chars.GetValueOrDefault(Refs.Luke) is { } fallLuke)
        {
            LukeAtFall = fallLuke.Captured ? "captured" : !fallLuke.Existing ? "gone"
                : fallLuke.OnMission
                ? $"on a mission ({game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None && m.Team.Contains(fallLuke))?.Kind.ToString() ?? "unknown"})"
                : fallLuke.Enroute ? "moving"
                : fallLuke.System is { } fallAt
                ? $"idle in {(fallAt.Owner == Owner.Alliance ? "the last Alliance system" : fallAt.Owner == Owner.Empire ? "an Empire system" : "a neutral system")}"
                : "elsewhere";
        }

        foreach ((uint r, Character? c) in chars)
        {
            if (c is null)
            {
                continue;
            }

            Person p = People[r];
            bool was = _captured.GetValueOrDefault(r);
            if (c.Captured && !was)
            { p.Captures++; p.FirstCaptured ??= game.Day; }
            if (!c.Captured && was)
            {
                if (_missions.Any(x => x.Key.Kind == MissionKind.Rescue && x.Value.Target == r
                    && x.Value.Side == c.Owner && x.Key.TaskStatus == MissionTaskStatus.Succeeded))
                {
                    p.Rescued++;
                }
                else
                {
                    p.Escaped++;
                }
            }
            _captured[r] = c.Captured;
            p.CapturedAtEnd = c.Captured;
            string where = c.Destroyed ? "dead" : c.Captured ? "captured"
                : game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None
                && (m.Team.Contains(c) || m.Decoys.Contains(c))) is { } on
                    ? on.Kind is (>= MissionKind.Move and <= MissionKind.Adrift) or MissionKind.Vacation
                    or MissionKind.Pickup ? "moving"
                    : $"mission {on.Kind} at {Owned(on.TargetLocation as StarSystem, c.Owner)}" : Place(c);
            // Luke in an own system: the HQ system or another, and whether an enemy fleet is in its orbit.
            if (r == Refs.Luke && where == "own system" && c.System is { } at)
            {
                where += (at == HqSystem(game) ? " (HQ)" : " (not HQ)")
                    + (at.Contents.OfType<Fleet>().Any(f => f.Usable && f.Owner != c.Owner) ? " enemy fleet" : "");
            }
            // Luke on a mission: whether an enemy fleet with a usable capital ship is in the orbit of the mission's
            // system.
            if (r == Refs.Luke && where.StartsWith("mission ")
                && game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None
                && m.Team.Contains(c))?.TargetLocation is StarSystem ms
                && ms.Contents.OfType<Fleet>()
                .Any(f => f.Usable && f.Owner != c.Owner
                && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Usable)))
            {
                where += " enemy fleet";
            }

            p.Days[where] = p.Days.GetValueOrDefault(where) + 1;
        }
        var newBattles = (game.BattleTrace ?? []).Skip(_battles).ToList();
        var newStrikes = bombard.Strikes.Skip(_strikes).ToList();
        var newAssaults = bombard.Assaults.Skip(_assaults).ToList();
        (_battles, _strikes, _assaults) = (game.BattleTrace?.Count ?? 0, bombard.Strikes.Count, bombard.Assaults.Count);
        foreach (BombardRecorder.AssaultStrike a in newAssaults.Where(a => a.Attacker == Owner.Empire))
        {
            _empireLandings.Add((a.Day, a.System));
        }

        var allianceSystems = game.SystemsOf(Owner.Alliance).ToList();
        IReadOnlyCollection<uint> blockading =
            (game.Controllers.GetValueOrDefault(Owner.Empire) as OpenSWRController)?.BlockadeFleetRefs
            ?? [];
        if (allianceSystems.Count <= 2)
        {
            foreach (StarSystem s in allianceSystems)
            {
                var fleets = s.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire && f.Existing && !f.Enroute)
                    .ToList();
                string why = s.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield
                    && x.Usable) >= game.Rules.BombardShieldCount ? "shields"
                    : fleets.Count == 0
                    ? "no Empire fleet in orbit, Empire view "
                    + Knowledge.See(game, s, Owner.Empire)
                    .Owner switch
                    { Owner.Alliance => "Alliance", Owner.Neutral => "neutral", _ => "other" }
                    : !s.Blockade ? "not blockaded"
                    : !fleets.Any(f => f.Contents.SelectMany(ship => ship.Contents)
                    .Any(x => Family.IsTroop(x.Type) && x.Usable)) ? fleets.Any(f => blockading.Contains(f.Ref))
                    ? "fleet in orbit without troops, a blockade fleet" : "fleet in orbit without troops, no blockade "
                    + "fleet"
                    : newAssaults.Any(x => x.System == s.Ref && x.Attacker == Owner.Empire) ? "landing"
                    : "troops in orbit, no landing";
                LastSystems[why] = LastSystems.GetValueOrDefault(why) + 1;
            }
        }
        // The Alliance HQ, wanted by the Empire.
        GameObject? hq = game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
            .MinBy(o => o.Key);
        bool hqGone = hq is not { Destroyed: false };
        if (hq is not null && hq.Destroyed)
        {
            Hq.DestroyedDay ??= game.Day;
        }

        StarSystem? hqAt = hq is { Destroyed: false } ? hq.System : null;
        // The Empire side's view knows the HQ system.
        if (hqAt is not null && Knowledge.Location(game, hq!, Owner.Empire) == hqAt)
        {
            HqKnownDays++;
        }

        if (hqAt is not null)
        {
            if (_hqAt is not null && hqAt != _hqAt)
            {
                Hq.Relocations++;
                if (_sinceOrbit <= 10)
                {
                    RelocationsFleetInOrbit++;
                }
                else if (_sinceSector <= 10)
                {
                    RelocationsFleetInSector++;
                }
                else
                {
                    RelocationsNoFleet++;
                }

                (_sinceOrbit, _sinceSector) = (1000, 1000);
            }
            bool Imperial(StarSystem x) => x.Contents.OfType<Fleet>()
                .Any(f => f.Owner == Owner.Empire && f.Existing && !f.Enroute);
            (_sinceOrbit, _sinceSector) = (Imperial(hqAt) ? 0 : _sinceOrbit + 1,
                game.Systems.Any(x => x.Sector == hqAt.Sector && x != hqAt && Imperial(x)) ? 0 : _sinceSector + 1);
            if (_sinceOrbit == 0)
            {
                HqOrbitDays++;
                if (hqAt.Blockade)
                {
                    HqBlockadedDays++;
                }

                if (hqAt.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield
                    && x.Usable) >= game.Rules.BombardShieldCount)
                {
                    HqShieldedDays++;
                }

                HqOrbitTroops += hqAt.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable
                    && x.Owner == Owner.Alliance);
                if (chars[Refs.Mothma] is { Captured: false } mothma && mothma.System == hqAt)
                {
                    HqOrbitMothmaDays++;
                }
            }
            _hqAt = hqAt;
            if (Hq.KnownDay is null && Knowledge.Location(game, hq!, Owner.Empire) == hqAt)
            {
                Hq.KnownDay = game.Day;
            }

            Events(Hq, hqAt, Owner.Empire, newBattles, newStrikes, newAssaults, changes, game.Day);
        }
        // The kill day: count the battle, bombard or landing that destroyed the HQ at its last system.
        else if (hq is not null && Hq.DestroyedDay == game.Day && _hqAt is not null)
        {
            Events(Hq, _hqAt, Owner.Empire, newBattles, newStrikes, newAssaults, changes, game.Day);
        }

        int forceMinors = game.Characters.Count(c => c.Owner == Owner.Empire && c.Existing && c.Force > 0
            && Family.Of(c.Type) is >= Families.MinorCharacter and < Families.SpecialForce);
        if (game.Day == 600)
        {
            ForceMinors600 = forceMinors;
        }

        ForceMinorsEnd = forceMinors;
        // Luke's system taken under him.
        void Take(string key) => LukeTakes[key] = LukeTakes.GetValueOrDefault(key) + 1;
        if (_lukeIn is { Owner: Owner.Empire } taken && chars[Refs.Luke] is { } lk)
        {
            LukeSystemTaken++;
            LukeSystemTakenForce += lk.Force;
            bool landing = newAssaults.Any(x => x.System == taken.Ref && x.Attacker == Owner.Empire && x.Won);
            string force = lk.Force < 60 ? "below 60" : lk.Force < 100 ? "60-99" : "100+";
            Take("cause " + (landing ? "landing" : "other"));
            Take("fleet in orbit " + (_lukeBefore.Fleet ? "yes" : "no"));
            Take("view " + _lukeBefore.View);
            Take("Force " + force);
            Take("Vader " + _lukeBefore.Vader);
            if (landing && _lukeBefore.View == "there, <= 30 days" && force == "60-99"
                && _lukeBefore.Vader == "free, <= 15 days")
            {
                Take("all: landing, fresh view, Force 60-99, Vader near");
            }

            if (landing && _lukeBefore.Fleet && force == "60-99"
                && _lukeBefore.Vader == "free, <= 15 days")
            {
                Take("landing, fleet, Force 60-99, Vader near (any view)");
            }

            if (_lukeBefore.VaderAboard)
            {
                Take("Vader aboard orbit fleet");
            }

            if (Hq.DestroyedDay is not null)
            {
                Take("after HQ gone");
            }
        }
        _lukeIn = chars[Refs.Luke] is
        {
            Captured: false, OnMission: false,
            Container: StarSystem { Owner: Owner.Alliance } li
        } ? li : null;
        if (_lukeIn is { } lin && chars[Refs.Luke] is { } luke)
        {
            bool fleet = lin.Contents.OfType<Fleet>().Any(f => f.Owner == Owner.Empire && f.Usable && !f.Enroute);
            string view = Knowledge.ViewParent(game, luke, Owner.Empire) != lin ? "not there"
                : game.Day - Knowledge.UpdatedDay(game, luke, Owner.Empire) <= 30 ? "there, <= 30 days"
                : "there, older";
            string vader = chars[Refs.Vader] is not { Captured: false, Destroyed: false, OnMission: false } v
                || v.System is not StarSystem vs ? "busy"
                : Orders.TravelDays(game, vs, lin, Orders.Speed(game, v)) <= 15 ? "free, <= 15 days" : "free, far";
            bool aboard = chars[Refs.Vader] is { Container: GameObject ship } && Family.IsCapitalShip(ship.Type)
                && ship.Container is Fleet { Owner: Owner.Empire } vf && vf.Container == lin;
            _lukeBefore = (fleet, view, vader, aboard);
        }
        if (chars[Refs.Luke] is { } routed)
        {
            foreach (Mission m in game.Missions.Where(m => !m.Deleted && m.Kind == MissionKind.Autorouting
                && m.Team.Contains(routed)))
            {
                _lukeRoutes.Add(m);
            }

            foreach (Mission m in _lukeRoutes.Where(m => m.CompletionStatus != MissionCompletion.None || m.Deleted)
                .ToList())
            {
                string end = m.CompletionStatus + (routed.Captured ? ", Luke captured" : "");
                LukeAutorouting[end] = LukeAutorouting.GetValueOrDefault(end) + 1;
                _lukeRoutes.Remove(m);
            }
        }
        // Coruscant, wanted by the Alliance.
        StarSystem? cor = game.Known.Coruscant;
        if (cor is not null)
        {
            if (cor.Destroyed)
            {
                Coruscant.DestroyedDay ??= game.Day;
            }

            if (cor.Owner == Owner.Empire && !cor.Destroyed)
            {
                CoruscantDays++;
                CoruscantShields += cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable);
                CoruscantGuns += cor.Contents.Count(x => Family.Of(x.Type) is >= Families.IonCannon
                    and < Families.Shipyard && Family.Of(x.Type) != Families.PlanetaryShield && x.Usable);
                CoruscantTroops += cor.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable
                    && x.Owner == Owner.Empire);
                (int, int, int, int, bool Blockade) state =
                    (cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable),
                    cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield),
                    cor.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == Owner.Empire),
                    cor.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Alliance && f.Existing && !f.Enroute)
                    .Sum(f => f.Contents.Count(x => Family.IsCapitalShip(x.Type))), cor.Blockade);
                if (_coruscantStates.Count == 0
                    || (_coruscantStates[^1].UsableShields, _coruscantStates[^1].Shields, _coruscantStates[^1].Troops,
                    _coruscantStates[^1].EnemyShips, _coruscantStates[^1].Blockade) != state)
                {
                    _coruscantStates.Add((game.Day, state.Item1, state.Item2, state.Item3, state.Item4, state.Item5));
                }
            }
            Events(Coruscant, cor, Owner.Alliance, newBattles, newStrikes, newAssaults, changes, game.Day);
            foreach (BombardRecorder.AssaultStrike landing
                in newAssaults.Where(x => x.System == cor.Ref && x.Attacker == Owner.Alliance))
            {
                CoruscantLandings.Add((landing.Day, landing.AttackerTroops, landing.DefenderTroops,
                    cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable),
                    landing.Won));
                if (landing.Won)
                {
                    CoruscantFalls.Add(
                        $"taken day {landing.Day}; before (day: usable shields of all shields, Empire troops, Alliance capital ships in orbit, blockade): "
                        + string.Join("; ",
                        _coruscantStates.TakeLast(14)
                        .Select(s => $"{s.Day}: {s.UsableShields} of {s.Shields}, {s.Troops}, {s.EnemyShips}, {(s.Blockade ? "yes" : "no")}"))
                        + $"; energy used {cor.UsedEnergy} of {cor.Energy}; facilities by family: "
                        + string.Join(", ",
                        cor.Contents.Where(x => Family.Of(x.Type) is >= Families.IonCannon and <= Families.Refinery)
                        .GroupBy(x => Family.Of(x.Type)).OrderBy(g => g.Key)
                        .Select(g => $"{FamilyNames.Name(g.Key)} {g.Count()}")));
                }
            }
            Coruscant.OwnerChanges += changes.Skip(_changes).Count(c => c.System == cor.Ref);
            _changes = changes.Count;
        }
        Score(game, changes);
        bool C(uint r) => chars[r]?.Captured ?? false;
        (bool, bool, bool, bool) road =
            (C(Refs.Vader), C(Refs.Palpatine), cor is not null && (cor.Owner == Owner.Alliance || cor.Destroyed),
            C(Refs.Luke));
        if (road != _allianceState)
        {
            _allianceState = road;
            AlliancePath.Add(
                $"{game.Day}: Vader {(road.Item1 ? "held" : "free")}, Palpatine {(road.Item2 ? "held" : "free")}, Coruscant {(road.Item3 ? "lost" : "ours")}, Luke {(road.Item4 ? "held by the Empire" : "free")} (Force {chars[Refs.Luke]?.Force})");
        }
        if (game.GameOver && VictoryDay is null)
        {
            (VictoryDay, Winner) = (game.Day, game.Winner);
        }
    }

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
