using OpenSWR.Data.Dat;
using OpenSWR.Data;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Sim;

/// <summary>Save part: the advisor state that a saved game keeps.</summary>
public sealed partial class Advisor
{
    // ---- save / load ----

    /// <summary>
    /// Saved advisor state: flags, gate, the secondary display flag, post command, due[], counters (toggle, menu,
    /// music), mood, last tip tick, triggers used, remaining topics, record states, helper kind. Not saved: cooldown[]
    /// (zeroed), the last-play tick, the refusal memory, the display queues; the advisor model is not modelled.
    /// </summary>
    public sealed class State
    {
        /// <summary>The build helper order was accepted.</summary>
        public bool HelperDone { get; set; }
        /// <summary>Manage Garrisons was switched on.</summary>
        public bool ManageGarrisonsOn { get; set; }
        /// <summary>Manage Production was switched on.</summary>
        public bool ManageProductionOn { get; set; }
        /// <summary>Manage Garrisons was switched off.</summary>
        public bool ManageGarrisonsOff { get; set; }
        /// <summary>Manage Production was switched off.</summary>
        public bool ManageProductionOff { get; set; }
        /// <summary>Translate Counterpart is on.</summary>
        public bool Translate { get; set; }
        /// <summary>The briefing was skipped.</summary>
        public bool SkipBriefing { get; set; }
        /// <summary>The message window was open.</summary>
        public bool MessageWindowOpen { get; set; }
        /// <summary>Agent Advice is off.</summary>
        public bool TipsOff { get; set; }
        /// <summary>A delegation toggle was enabled with the toggle counter above 3.</summary>
        public bool ToggledOften { get; set; }
        /// <summary>The advisor window menu was opened.</summary>
        public bool MenuOpened { get; set; }
        /// <summary>The advisor was shown.</summary>
        public bool Shown { get; set; }
        /// <summary>The advisor was hidden.</summary>
        public bool Hidden { get; set; }
        /// <summary>The production window holds the build helper command.</summary>
        public bool Watching { get; set; }
        /// <summary>More than 50 ticks passed since the last action when the gate opened.</summary>
        public bool Idle { get; set; }
        /// <summary>The advisor may speak.</summary>
        public bool Gate { get; set; }
        /// <summary>Set by the secondary display idle completion.</summary>
        public int SecondaryIdle { get; set; }
        /// <summary>The pending post-action command, or null.</summary>
        public int[]? Post { get; set; }
        /// <summary>Due request per slot.</summary>
        public int[] Due { get; set; } = [];
        /// <summary>Delegation toggle counter.</summary>
        public int ToggleCounter { get; set; }
        /// <summary>Menu click counter.</summary>
        public int MenuClicks { get; set; }
        /// <summary>Strategy music counter.</summary>
        public int MusicCounter { get; set; }
        /// <summary>Mood used by the music pick.</summary>
        public AdvisorMood Mood { get; set; }
        /// <summary>Last tip given.</summary>
        public int LastTip { get; set; }
        /// <summary>The topic lists were built.</summary>
        public bool TopicsBuilt { get; set; }
        /// <summary>The Go To tip was used.</summary>
        public bool GoToTipUsed { get; set; }
        /// <summary>The production tip was used.</summary>
        public bool ManufacturingTipUsed { get; set; }
        /// <summary>The fleet tip was used.</summary>
        public bool FleetTipUsed { get; set; }
        /// <summary>The planet tip was used.</summary>
        public bool PlanetTipUsed { get; set; }
        /// <summary>The missions tip was used.</summary>
        public bool MissionsTipUsed { get; set; }
        /// <summary>Remaining topic numbers.</summary>
        public List<int> Topics { get; set; } = [];
        /// <summary>Record state of Production, Garrisons and Helper.</summary>
        public Dictionary<int, int> Records { get; set; } = [];
        /// <summary>Kind of the build helper in progress.</summary>
        public BuildHelperKind HelperKind { get; set; }
        /// <summary>
        /// Delegation: the day's count, the current record, the pick cursors (Inferred: part of the record tree), the
        /// planners.
        /// </summary>
        public int Issued { get; set; }
        /// <summary>The delegated planner currently running, or null.</summary>
        public int? Current { get; set; }
        /// <summary>Pick cursors of the delegation cycle, or null.</summary>
        public int[]? Cursors { get; set; }
        /// <summary>Saved planner states by record key, or null when all are idle.</summary>
        public Dictionary<int, PlannerState>? Planners { get; set; }
    }

    /// <summary>
    /// A delegated planner's saved fields: done, priority, machine, count, the keys (SdRefs; 0 = none) and the product.
    /// </summary>
    public sealed class PlannerState
    {
        /// <summary>The planner finished its work.</summary>
        public bool Done { get; set; }
        /// <summary>Priority of the planner.</summary>
        public int Priority { get; set; }
        /// <summary>Machine step of the planner.</summary>
        public int Machine { get; set; }
        /// <summary>Regiment count of Manage Garrisons.</summary>
        public int Count { get; set; }
        /// <summary>Saved key of the target object.</summary>
        public uint Target { get; set; }
        /// <summary>Saved key of the producer object.</summary>
        public uint Producer { get; set; }
        /// <summary>Product picked by the planner.</summary>
        public uint Product { get; set; }
    }

    // A key as saved: systems and managers only (sector records and system records stand for their objects only inside
    // one cycle).
    static uint SavedKey(object? o) => o switch { AdvisorSystem r => r.System.Ref, GameObject g => g.Ref, _ => 0 };

    static object? LoadedKey(GameState game, uint key) =>
        key == 0 ? null : game.Systems.FirstOrDefault(s => s.Ref == key) as object
            ?? game.Systems.SelectMany(s => s.Managers).FirstOrDefault(m => m?.Ref == key);

    /// <summary>Snapshot of the advisor state for a save.</summary>
    public State Save() => new()
    {
        HelperDone = HelperDone,
        ManageGarrisonsOn = ManageGarrisonsOn,
        ManageProductionOn = ManageProductionOn,
        ManageGarrisonsOff = ManageGarrisonsOff,
        ManageProductionOff = ManageProductionOff,
        Translate = Translate,
        SkipBriefing = SkipBriefing,
        MessageWindowOpen = MessageWindowOpen,
        TipsOff = TipsOff,
        ToggledOften = ToggledOften,
        MenuOpened = MenuOpened,
        Shown = Shown,
        Hidden = Hidden,
        Watching = Watching,
        Idle = Idle,
        Gate = Gate,
        SecondaryIdle = SecondaryIdle,
        Post = PostCommand is { } p ? [p.P1, p.P2] : null,
        Due = [.. _due],
        ToggleCounter = ToggleCounter,
        MenuClicks = MenuClicks,
        MusicCounter = MusicCounter,
        Mood = Mood,
        LastTip = LastTip,
        TopicsBuilt = TopicsBuilt,
        GoToTipUsed = GoToTipUsed,
        ManufacturingTipUsed = ManufacturingTipUsed,
        FleetTipUsed = FleetTipUsed,
        PlanetTipUsed = PlanetTipUsed,
        MissionsTipUsed = MissionsTipUsed,
        Topics = _savedTopics is { } saved ? [.. saved] : [.. _topics.Select(t => t.N)],
        Records = new(Records),
        HelperKind = HelperKind,
        Issued = Issued,
        Current = Current,
        Cursors = _urgent < 0 && _roundRobin < 0 ? null : [_urgent, _roundRobin],
        Planners = Planners.Values.All(p => p is { Done: false, Priority: 0, Machine: 0, Count: 0, Product: 0 }
            && SavedKey(p.Target) == 0 && SavedKey(p.Producer) == 0) ? null
            : Planners.ToDictionary(e => e.Key, e => new PlannerState
            {
                Done = e.Value.Done,
                Priority = e.Value.Priority,
                Machine = e.Value.Machine,
                Count = e.Value.Count,
                Target = SavedKey(e.Value.Target),
                Producer = SavedKey(e.Value.Producer),
                Product = e.Value.Product,
            }),
    };

    /// <summary>
    /// Restores a saved advisor (no briefing request of its own: the saved due[] holds it if it had not played).
    /// </summary>
    public static Advisor Load(GameState game, Owner side, State s, Func<int> now)
    {
        var a = new Advisor(side, now, briefing: null, tips: true)
        {
            HelperDone = s.HelperDone,
            ManageGarrisonsOn = s.ManageGarrisonsOn,
            ManageProductionOn = s.ManageProductionOn,
            ManageGarrisonsOff = s.ManageGarrisonsOff,
            ManageProductionOff = s.ManageProductionOff,
            Translate = s.Translate,
            SkipBriefing = s.SkipBriefing,
            MessageWindowOpen = s.MessageWindowOpen,
            TipsOff = s.TipsOff,
            ToggledOften = s.ToggledOften,
            MenuOpened = s.MenuOpened,
            Shown = s.Shown,
            Hidden = s.Hidden,
            Watching = s.Watching,
            Idle = s.Idle,
            Gate = s.Gate,
            SecondaryIdle = s.SecondaryIdle,
            PostCommand = s.Post is [var p1, var p2] ? (p1, p2) : null,
            ToggleCounter = s.ToggleCounter,
            MenuClicks = s.MenuClicks,
            MusicCounter = s.MusicCounter,
            Mood = s.Mood,
            LastTip = s.LastTip,
            TopicsBuilt = s.TopicsBuilt,
            GoToTipUsed = s.GoToTipUsed,
            ManufacturingTipUsed = s.ManufacturingTipUsed,
            FleetTipUsed = s.FleetTipUsed,
            PlanetTipUsed = s.PlanetTipUsed,
            MissionsTipUsed = s.MissionsTipUsed,
            HelperKind = s.HelperKind,
            _savedTopics = s.Topics,
        };
        Array.Copy(s.Due, a._due, Math.Min(s.Due.Length, a._due.Length));
        foreach ((int k, int v) in s.Records)
        {
            a.Records[k] = v;
        }

        (a.Issued, a.Current) = (s.Issued, s.Current);
        if (s.Cursors is [var u, var rr])
        {
            (a._urgent, a._roundRobin) = (u, rr);
        }

        foreach ((int k, PlannerState? p) in s.Planners ?? [])
        {
            if (a.Planners.TryGetValue(k, out DelegatedPlanner? t))
            {
                (t.Done, t.Priority, t.Machine, t.Count, t.Target, t.Producer, t.Product) =
                    (p.Done, p.Priority, p.Machine, p.Count, LoadedKey(game, p.Target), LoadedKey(game, p.Producer),
                        p.Product);
            }
        }

        return a;
    }
}
