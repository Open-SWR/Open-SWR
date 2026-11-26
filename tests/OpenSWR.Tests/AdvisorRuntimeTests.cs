using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The advisor runtime with a scripted clock and random source (never the shared generator).</summary>
public class AdvisorRuntimeTests
{
    sealed class Rig
    {
        /// <summary>Scripted clock value the advisor reads as the current time.</summary>
        public int Now = 100;
        /// <summary>Values the scripted random source returns, in order; zero once empty.</summary>
        public readonly Queue<int> Draws = new();
        /// <summary>Upper bounds the advisor asked its random source for; also holds the voices it played.</summary>
        public readonly List<int> Rolls = [];
        /// <summary>Upper bounds the advisor asked its random source for; also holds the voices it played.</summary>
        public readonly List<int> Played = [];
        /// <summary>The advisor under test.</summary>
        public readonly Advisor A;
        /// <summary>Builds an advisor for the given side with the scripted clock and random source.</summary>
        public Rig(Owner side = Owner.Alliance, bool? briefing = null, bool tips = false)
        {
            A = new Advisor(side, () => Now, briefing, tips, n =>
                { Rolls.Add(n); return Draws.Count > 0 ? Draws.Dequeue() : 0; })
            {
                Play = Played.Add
            };
        }
        /// <summary>One tick with the gate open (as after an idle completion).</summary>
        public void Open() { A.GateOpen(); A.Tick(); }
    }

    /// <summary>
    /// Lowest id wins, one action per tick, and a second pending request plays on the next tick.
    /// </summary>
    [Fact]
    public void LowestIdWinsOnePerTick()
    {
        var r = new Rig();
        // 59
        r.A.MessageCode(AdvisorCode.ShipsArrived);
        // 52
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.Open();
        Assert.Equal([52], r.Played);
        // Gate still open after playing.
        r.A.Tick();
        Assert.Equal([52, 59], r.Played);
    }

    /// <summary>
    /// Expired requests are cleared, and a request on cooldown is lost.
    /// </summary>
    [Fact]
    public void ExpiryAndCooldown()
    {
        var r = new Rig();
        // Validity 10.
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.Now += 11;
        r.Open();
        Assert.Empty(r.Played);
        Assert.False(r.A.Pending(52));
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.Open();
        // Within 60 ticks: dropped.
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.A.MessageCode(AdvisorCode.BadNews);
        r.A.Tick();
        Assert.Equal([52, 53], r.Played);
        Assert.False(r.A.Pending(52));
        r.Now += 61;
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.Open();
        Assert.Equal([52, 53, 52], r.Played);
    }

    /// <summary>
    /// The bit step closes the gate; a closed gate plays nothing until the next idle completion.
    /// </summary>
    [Fact]
    public void GateClosesWhenNothingPending()
    {
        var r = new Rig
        {
            // Not > last play + 50: no idle bit.
            Now = 10
        };
        r.Open();
        Assert.False(r.A.Gate);
        r.A.MessageCode(AdvisorCode.GoodNews);
        r.A.Tick();
        Assert.Empty(r.Played);
        r.Open();
        Assert.Equal([52], r.Played);
    }

    /// <summary>
    /// Idle chatter: after more than 50 ticks since the last action, rand(12); r &lt; 6 requests 80 + r (IMP 78 + r).
    /// </summary>
    [Fact]
    public void IdleChatter()
    {
        var r = new Rig();
        r.Draws.Enqueue(3);
        // Last play 0, now 100: idle bit gives rule step draws.
        r.Open();
        Assert.Equal([12], r.Rolls);
        Assert.True(r.A.Gate);
        r.A.Tick();
        Assert.Equal([83], r.Played);
        r.Draws.Enqueue(7);
        r.Now += 51;
        r.Open();
        Assert.Empty(r.Played.Skip(1));
        var imp = new Rig(Owner.Empire);
        imp.Draws.Enqueue(5);
        imp.Open();
        imp.A.Tick();
        // 78 + 5
        Assert.Equal([83], imp.Played);
    }

    /// <summary>
    /// Refusal mapping and the repeat memory 15 / 16 (IMP 16 / 17).
    /// </summary>
    [Fact]
    public void Refusals()
    {
        var r = new Rig();
        void Expect(int category, int code, int id)
        {
            r.A.Refused(new(category, code), null);
            Assert.True(r.A.Pending(id), $"({category}, {code}) → {id}");
            // Let it expire.
            r.Now += 100;
        }
        Expect(144, 1, 11);
        Expect(144, 1, 15);
        Expect(144, 1, 16);
        // Forgotten: dispatched again.
        Expect(144, 1, 11);
        Expect(160, 3, 24);
        Expect(1, 17, 1);
        Expect(243, 1, 10);
        r.Draws.Enqueue(1);
        // Generic rand(2) = 1.
        Expect(1, 23, 18);
        int pending = Enumerable.Range(1, 87).Count(r.A.Pending);
        r.A.Refused(Refusal.Missing, null);
        Assert.Equal(pending, Enumerable.Range(1, 87).Count(r.A.Pending));

        var imp = new Rig(Owner.Empire);
        imp.A.Refused(Refusal.DeathStarLimit, null);
        imp.A.Refused(Refusal.DeathStarLimit, null);
        Assert.True(imp.A.Pending(11) && imp.A.Pending(16));

        // Exact categories (AdvisorDefenses with code 1, an unnamed category with code 3, Garrisons with code 1) take
        // the generic line.
        foreach ((int category, int code) in new[] { (145, 1), (161, 3), (21, 1) })
        {
            r.Draws.Enqueue(0);
            Expect(category, code, 17);
        }
        // Refusal.NoFreeAgent: a mission with decoys and no agents gives 20; without decoys gives generic.
        var at = new GameObject(Refs.Coruscant, Owner.Neutral, 0);
        var decoy = new GameObject(Refs.Mothma, Owner.Alliance, 0);
        // Queue empty: rand(2) = 0.
        Expect(64, 145, 17);
        // Reset the stored pair.
        r.A.Refused(Refusal.WrongClass, null);
        r.Now += 100;
        Expect(64, 145, 17);
        r.A.Refused(Refusal.WrongClass, null);
        r.A.Refused(Refusal.NoFreeAgent,
            new Command(CommandType.CreateMission, Owner.Alliance) { ArgRef = at, Decoys = [decoy] });
        Assert.True(r.A.Pending(20));
        var e = new Rig(Owner.Empire);
        e.A.Refused(Refusal.NoFreeAgent,
            new Command(CommandType.CreateMission, Owner.Empire) { ArgRef = at, Decoys = [decoy] });
        Assert.True(e.A.Pending(21));
        // Refusal.NoDestination without a destroyed system view: nothing, no draw.
        int rolls = e.Rolls.Count;
        e.A.Refused(Refusal.NoDestination, new Command(CommandType.Move, Owner.Empire) { ArgRef = at });
        Assert.Equal(rolls, e.Rolls.Count);
        Assert.Equal(1, Enumerable.Range(1, 85).Count(e.A.Pending));
        // Refusal.NotInSystem / Refusal.WrongDestinationKind: a fleet ArgRef gives 7, else C 23 / I 24.
        e.A.Refused(Refusal.NotInSystem,
            new Command(CommandType.Move, Owner.Empire) { ArgRef = new Fleet(Refs.Fleet, Owner.Empire, 0) });
        Assert.True(e.A.Pending(7));
        e.A.Refused(Refusal.WrongDestinationKind, null);
        Assert.True(e.A.Pending(24));
    }

    /// <summary>
    /// Capital-ship refusals read the advisor side's view of the ArgRef: capacity != 0 gives 8, 0 gives 7, fleet gives
    /// 9. (validity 5); Refusal.NoDestination gives 6 only on a Destroyed system view; Refusal.DestinationOtherOwner
    /// gives 2 for a system ArgRef.
    /// </summary>
    [GameFact]
    public void RefusalViews()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196),
            OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));
        List<CapitalShipRecord> ships = game.Definitions.CapitalShips;
        var carrier = new GameObject(ships.First(x => x.FighterCapacity != 0).Common.Ref, Owner.Alliance, 0);
        var empty = new GameObject(ships.First(x => x.FighterCapacity == 0).Common.Ref, Owner.Alliance, 0);
        var r = new Rig();
        void Expect(int category, int code, GameObject? arg, int id, int validity)
        {
            // Another pair first: no repeat.
            r.A.Refused(Refusal.WrongClass, null);
            r.A.Refused(new(category, code), new Command(CommandType.MoveObject, Owner.Alliance) { ArgRef = arg },
                game);
            Assert.Equal(r.Now + validity, r.A.Due(id));
            r.Now += 100;
        }
        Expect(20, 1, carrier, 8, 5);
        Expect(20, 1, empty, 7, 5);
        Expect(20, 1, new Fleet(Refs.Fleet, Owner.Alliance, 0), 9, 5);
        Expect(20, 2, ships.FirstOrDefault(x => x.TroopCapacity == 0) is { } t
            ? new GameObject(t.Common.Ref, Owner.Alliance, 0) : empty,
            ships.Any(x => x.TroopCapacity == 0) ? 7 : 8, 5);
        StarSystem system = game.Systems.First(s => s.Owner == Owner.Alliance);
        Expect(1, 36, system, 2, 10);
        // Own system: live view, real value.
        system.Destroyed = true;
        Expect(1, 34, system, 6, 10);
    }

    /// <summary>
    /// An accepted order clears the refusal memory and the menu counter.
    /// </summary>
    [Fact]
    public void AcceptClearsMemory()
    {
        var r = new Rig();
        r.A.Refused(Refusal.NoRawMaterials, null);
        r.A.Accepted(new Command(CommandType.Move, Owner.Alliance));
        r.A.Refused(Refusal.NoRawMaterials, null);
        Assert.False(r.A.Pending(15));
        Assert.True(r.A.Pending(12));
    }

    /// <summary>
    /// Menu counter: 76, 76, 77, 78, then 78 with the counter reset.
    /// </summary>
    [Fact]
    public void MenuClicks()
    {
        var r = new Rig
        {
            Now = 10
        };
        for (int i = 0; i < 20; i++)
        {
            // Idle chatter draws: no request.
            r.Draws.Enqueue(11);
        }

        var got = new List<int>();
        for (int i = 0; i < 6; i++)
        {
            r.A.MenuOpen();
            // Rule step with the gate closed: raises the request.
            r.A.Tick();
            got.Add(Enumerable.Range(76, 3).Single(r.A.Pending));
            r.Now += 100;
            r.A.GateOpen();
            // Expired: cleared.
            r.A.Tick();
        }
        Assert.Equal([76, 76, 77, 78, 78, 76], got);
        r.A.MenuOpen();
        r.A.Accepted(new Command(CommandType.Move, Owner.Alliance));
        r.A.Tick();
        Assert.True(r.A.Pending(76));
    }

    /// <summary>
    /// The tip reaction draws only when none of 69-72 is pending.
    /// </summary>
    [Fact]
    public void TipSlotGuard()
    {
        var r = new Rig();
        r.Draws.Enqueue(2);
        for (int i = 0; i < 9; i++)
        {
            r.A.MessageCode(AdvisorCode.Tip);
        }

        Assert.Equal([4], r.Rolls);
        Assert.True(r.A.Pending(71));
    }

    /// <summary>
    /// The ManageGarrisons / ManageProduction toggles: record state, counter, reaction bits; Translate / Tips option
    /// bits.
    /// </summary>
    [Fact]
    public void Toggles()
    {
        var r = new Rig();
        Assert.Equal((true, false), r.A.Row(277));
        r.A.Toggle(277);
        Assert.Equal((true, true), r.A.Row(277));
        r.A.Tick();
        Assert.True(r.A.Pending(36));
        r.A.Toggle(277);
        r.A.Toggle(278);
        // Priority 32 before priority 256.
        r.A.Tick();
        Assert.True(r.A.Pending(38));
        r.A.Tick();
        Assert.True(r.A.Pending(37));
        Assert.Equal(1, r.A.ToggleCounter);
        Assert.True(r.A.Row(283).Checked);
        r.A.Toggle(283);
        Assert.False(r.A.Plays(commentary: true));
        Assert.True(r.A.Plays(commentary: false));
        Assert.False(r.A.Row(286).Checked);
        r.A.Toggle(286);
        Assert.True(r.A.Row(286).Checked);
    }

    /// <summary>
    /// Comment steps are skipped while the message window is open.
    /// </summary>
    [Fact]
    public void MessageWindowMutesComments()
    {
        var r = new Rig();
        r.A.MessageWindow(true);
        Assert.False(r.A.Plays(commentary: true));
        r.A.MessageWindow(false);
        Assert.True(r.A.Plays(commentary: true));
    }

    /// <summary>
    /// Post commands run on the next tick and end it; the briefing request / fallback / skip.
    /// </summary>
    [Fact]
    public void PostCommandsAndBriefing()
    {
        var posts = new List<(int, int)>();
        var r = new Rig(briefing: true);
        r.A.Post = (a, b) => posts.Add((a, b));
        r.Open();
        Assert.Equal([41], r.Played);
        r.A.Posted(2, 12);
        r.A.Tick();
        Assert.Equal([(2, 12)], posts);
        bool flushed = false;
        r.A.Flush = () => flushed = true;
        r.A.Skip();
        // Nothing pending: rule step.
        r.A.Tick();
        Assert.True(flushed && r.A.Pending(40));

        var none = new Rig(briefing: false);
        none.A.Post = (a, b) => posts.Add((a, b));
        none.Open();
        none.A.Tick();
        Assert.Equal((2, 13), posts[^1]);
        Assert.DoesNotContain(41, none.Played);
        var loaded = new Rig();
        Assert.False(loaded.A.Pending(41));
    }

    /// <summary>
    /// Music: first pick rand(3) (mood 8), then three rand(6) div 2 + 1, then rand(3) again.
    /// </summary>
    [Fact]
    public void Music()
    {
        var r = new Rig();
        foreach (int d in new[] { 2, 5, 0, 3, 1 })
        {
            r.Draws.Enqueue(d);
        }

        var tracks = Enumerable.Range(0, 5).Select(_ => r.A.MusicTrack()).ToList();
        Assert.Equal([3, 6, 6, 6, 3], r.Rolls);
        Assert.Equal([303, 303, 301, 302, 302], tracks);
        // The out-of-range results rand(6) = 6 and rand(3) = 3 play track 4 (MDATA.304).
        r.Draws.Enqueue(6);
        Assert.Equal(304, r.A.MusicTrack());
        r.Draws.Enqueue(6);
        r.Draws.Enqueue(6);
        r.A.MusicTrack();
        r.A.MusicTrack();
        r.Draws.Enqueue(3);
        Assert.Equal(304, r.A.MusicTrack());
    }

    /// <summary>
    /// Voice lists: n = 0 none, n = 1 no draw, rand(n) = n silent (draw consumed); Dagobah by SD index.
    /// </summary>
    [GameFact]
    public void Voices()
    {
        var rolls = new List<int>();
        int draw = 0;
        int Rand(int n)
        { rolls.Add(n); return draw; }
        Assert.Equal(0, Advisor.Voice([0], Rand));
        Assert.Equal(11, Advisor.Voice([1, 11], Rand));
        Assert.Empty(rolls);
        draw = 1;
        Assert.Equal(22, Advisor.Voice([3, 11, 22, 33, 2], Rand));
        draw = 3;
        Assert.Equal(0, Advisor.Voice([3, 11, 22, 33, 2], Rand));
        Assert.Equal([3, 3], rolls);
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196),
            OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));
        Character luke = game.Known.Luke!;
        Command To(uint system) =>
            new(CommandType.Move, Owner.Alliance)
            {
                Targets = [(luke, GroupMode.Object)],
                ArgRef = new GameObject(system, Owner.Neutral, 0)
            };
        Assert.True(Messages.DagobahFirst(To(SdRef.Make(Families.RimSystem, 249))));
        Assert.True(Messages.DagobahFirst(To(SdRef.Make(Families.CoreSystem, 249))));
        Assert.False(Messages.DagobahFirst(To(SdRef.Make(Families.RimSystem, 248))));
    }

    /// <summary>
    /// Kind-7 burst at build (largest key first, so ids ascend in descending key order), each topic
    /// once, triggers unlock their kind and post its first topic, the 300-tick timer posts the first available topic.
    /// </summary>
    [GameFact]
    public void AdviceTopics()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196),
            OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));
        var r = new Rig(tips: true) { Now = 1 };
        r.A.TopicSource = () =>
            [new(1, 7, 20), new(2, 7, 10), new(3, 1, 140), new(4, 3, 120), new(5, 2, 110), new(6, 1, 150)];
        int Title(GameMessage m) => (m.Title!.Template - (TextId.AdviceAllianceBase + 1)) / 3;
        List<GameMessage> burst = r.A.BuildTopics(game);
        Assert.Equal([1, 2], burst.Select(Title));
        Assert.True(burst[0].Id < burst[1].Id
            && burst.All(m =>
            (m.Type, m.Kind, m.Category, m.AdvisorCode, m.Picture) == (MessageType.Tip, 8, MessageCategory.Advice,
            AdvisorCode.Tip, 1071)));
        Assert.Empty(r.A.BuildTopics(game));
        // 1 < 0 + 300
        Assert.Empty(r.A.TipTimer(game));
        r.Now = 300;
        // Kinds 2 / 3 locked.
        Assert.Equal([3], r.A.TipTimer(game).Select(Title));
        Assert.Equal([4], r.A.TipTrigger(game, AdvisorTip.Fleet).Select(Title));
        Assert.Empty(r.A.TipTrigger(game, AdvisorTip.Fleet));
        r.Now = 599;
        Assert.Empty(r.A.TipTimer(game));
        r.Now = 600;
        Assert.Equal([6], r.A.TipTimer(game).Select(Title));
        r.A.Toggle(286);
        r.Now = 2000;
        Assert.Empty(r.A.TipTimer(game));
        Assert.Equal([5], r.A.Topics.Select(t => t.N));
    }

    /// <summary>
    /// Build helper: kind by row, target rules, the producer search (nearest sector, then system, with an idle producer
    /// of the kind), the watched Build command gives HelperDone gives action 35 on its confirmation; the helper resets
    /// after every pick; no idle producer gives Refusal.AllSuspended gives 24.
    /// </summary>
    [GameFact]
    public void BuildHelper()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196),
            OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));
        var r = new Rig();
        ManufacturingManager manager = game.Systems.Where(s => s.Owner == Owner.Alliance && s.Populated
            && s.Explored).SelectMany(s => s.Managers)
            .First(m => m is not null && Economy.Members(m).Count > 0 && m.Orders.Count == 0);
        StarSystem own = manager.System;
        (int row, CommandType type) = manager.Kind switch
        {
            ManufacturingKind.Ship => (272, CommandType.ProduceShip),
            ManufacturingKind.Training => (273, CommandType.ProduceTroop),
            _ => (274, CommandType.ProduceFacility)
        };
        r.A.HelperStart(row);
        Assert.NotEqual(BuildHelperKind.None, r.A.HelperKind);
        (Command? destination, Command? build) = r.A.HelperPick(game, own)!.Value;
        Assert.Equal(BuildHelperKind.None, r.A.HelperKind);
        Assert.Equal((CommandType.SetProductionTarget, (GameObject)manager, (GameObject?)own),
            (destination.Type, destination.Targets[0].Target, destination.ArgRef));
        Assert.Equal(type, build.Type);
        Assert.True(Orders.Validate(game, destination).Success);
        r.A.Watch(build);
        r.A.Accepted(new Command(type, Owner.Alliance) { Targets = build.Targets, Fields = [1, 1] });
        r.A.Tick();
        Assert.True(r.A.Pending(35));

        r.A.HelperStart(272);
        Assert.Null(r.A.HelperPick(game, game.Characters.First(c => c.Owner == Owner.Alliance && c.Placed)));
        // Refusal.WrongDestinationKind without a fleet ArgRef gives C 23.
        Assert.True(r.A.Pending(23));
        StarSystem enemy = game.Systems.First(s => s.Owner == Owner.Empire);
        r.A.HelperStart(273);
        // Troops to a system the player does not own: Refusal.DestinationOtherOwner gives 2.
        Assert.Null(r.A.HelperPick(game, enemy));
        Assert.True(r.A.Pending(2));
        r.A.HelperStart(273);
        Assert.Null(r.A.HelperPick(game, null));
        Assert.Equal(BuildHelperKind.None, r.A.HelperKind);
        foreach (StarSystem? s in game.Systems.Where(s => s.Owner == Owner.Alliance))
        {
            // No idle producer anywhere.
            s.Uprising = true;
        }

        r.Now += 100;
        r.A.HelperStart(272);
        Assert.Null(r.A.HelperPick(game, own));
        Assert.True(r.A.Pending(24));
    }

    /// <summary>
    /// The advisor rides in the human controller's save entry: due[], flags, counters, topics, records; save gives load
    /// gives save byte-equal; a save without one loads with none (the screen then builds one without a briefing).
    /// </summary>
    [GameFact]
    public void SaveRoundTrip()
    {
        var definitions = OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path);
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), definitions);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Empire);
        game.Controllers[Owner.Empire] = human;
        game.Controllers[Owner.Alliance] = new OpenSWR.Sim.Ai.ComputerController(Owner.Alliance);
        static byte[] Save(GameState g)
        { using var m = new MemoryStream(); SaveGame.Save(g, m); return m.ToArray(); }
        GameState plain = SaveGame.Load(new MemoryStream(Save(game)), definitions);
        Assert.Null(((OpenSWR.Sim.Ai.HumanController)plain.Controllers[Owner.Empire]).Advisor);

        human.Advisor = new Advisor(Owner.Empire, () => game.Clock.Tick, briefing: true, tips: true, rand: _ => 0)
        {
            TopicSource = () => [new(1, 7, 10), new(2, 1, 140), new(3, 2, 110)],
        };
        human.Advisor.BuildTopics(game);
        human.Advisor.MessageCode(AdvisorCode.ResearchComplete);
        human.Advisor.Toggle(278);
        human.Advisor.MenuOpen();
        human.Advisor.MusicTrack();
        byte[] bytes = Save(game);
        GameState loaded = SaveGame.Load(new MemoryStream(bytes), definitions);
        Advisor a = ((OpenSWR.Sim.Ai.HumanController)loaded.Controllers[Owner.Empire]).Advisor!;
        // The shared UI generator's state is written with controllers and moves under parallel tests: compared without
        // it.
        static string Text(byte[] b) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        Assert.Equal(Text(bytes), Text(Save(loaded)));
        // The briefing had not played.
        Assert.Equal(40000, a.Due(74));
        Assert.Equal(human.Advisor.Due(54), a.Due(54));
        Assert.Equal((human.Advisor.MenuOpened, human.Advisor.ManageProductionOn, human.Advisor.TipsOff,
            human.Advisor.Translate, 3, 1, 1),
            (a.MenuOpened, a.ManageProductionOn, a.TipsOff, a.Translate, a.MusicCounter, a.MenuClicks,
            a.ToggleCounter));
        Assert.Equal(0, a.Records[Advisor.Production]);
        a.TopicSource = () => [new(1, 7, 10), new(2, 1, 140), new(3, 2, 110)];
        Assert.Empty(a.BuildTopics(loaded));
        Assert.Equal([3, 2], a.Topics.Select(t => t.N));
    }

    /// <summary>
    /// A shipyard manager with a non-empty queue is busy: with every own shipyard busy the build helper
    /// finds no producer and refuses Refusal.AllSuspended.
    /// </summary>
    [GameFact]
    public void BuildHelperRefusesBusyShipyards()
    {
        var definitions = OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path);
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), definitions);
        var a = new Advisor(Owner.Empire, () => 0, briefing: false, tips: false, rand: _ => 0);
        StarSystem target = game.Systems.First(x => x.Owner == Owner.Empire);
        Assert.NotNull(a.Producer(game, BuildHelperKind.Ships, target));
        foreach (ManufacturingManager m in game.Systems.Where(x => x.Owner == Owner.Empire).Select(x =>
            x.Managers[(int)ManufacturingKind.Ship]).OfType<ManufacturingManager>())
        {
            m.Orders.Add(new GameObject(SdRef.Make(Families.CapitalShip, 70), Owner.Empire, game.NextId()));
        }

        Assert.Null(a.Producer(game, BuildHelperKind.Ships, target));
        a.HelperStart(272);
        Assert.Null(a.HelperPick(game, target));
    }

    // ---- delegation ----

    static GameState Delegation(Owner side) =>
        NewGame.Create(new GameSettings(side, 1, 0, 0, 532947196), OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path));

    static AdvisorModel Model(GameState game, Owner side)
    {
        var m = new AdvisorModel(side) { Rand = _ => 0 };
        m.Update(game);
        return m;
    }

    /// <summary>The command slot asked frame by frame until the record is done (at most one command).</summary>
    static Command? Run(DelegatedPlanner p, GameState game, AdvisorModel m)
    {
        p.Done = false;
        for (int frame = 0; frame < 10; frame++)
        {
            Command? c = p.Step(game, m, 1);
            if (p.Done)
            {
                return c;
            }

            Assert.Null(c);
        }
        throw new InvalidOperationException("the record never finished");
    }

    static int Sq(Sector a, Sector b) => (a.Definition.X - b.Definition.X) * (a.Definition.X - b.Definition.X)
        + (a.Definition.Y - b.Definition.Y) * (a.Definition.Y - b.Definition.Y);

    /// <summary>
    /// System bits (idle producers, HQ), troop need (support 55 gives 2, Uprising x 2) and surplus
    /// (facility need f), sector sums, model totals, cap / dem.
    /// </summary>
    [GameFact]
    public void AdvisorModelRecords()
    {
        GameState game = Delegation(Owner.Alliance);
        AdvisorModel m = Model(game, Owner.Alliance);
        foreach (AdvisorSystem? r in m.Systems.Values.Where(r => r.Own && r.Populated))
        {
            StarSystem s = r.System;
            foreach ((ManufacturingKind kind, Func<AdvisorSystem, bool>? bit, uint family) in new (ManufacturingKind,
                Func<AdvisorSystem, bool>, uint)[] { (ManufacturingKind.Ship, x => x.IdleShipyard, Families.Shipyard),
                (ManufacturingKind.Training, x => x.IdleTraining, Families.TrainingFacility),
                (ManufacturingKind.Construction, x => x.IdleConstruction, Families.ConstructionYard) })
            {
                bool idle = !s.Uprising && !s.Blockade && s.Managers[(int)kind] is { Orders.Count: 0 }
                    && s.Contents.Any(x => Family.Of(x.Type) == family && x.Usable);
                Assert.Equal(idle, bit(r));
            }
            int f = (r[AdvisorValue.Mines] + r[AdvisorValue.Refineries]) / 2 + r[AdvisorValue.ConstructionYards]
                + r[AdvisorValue.Shipyards]
                + r[AdvisorValue.TrainingFacilities];
            Assert.Equal(r[AdvisorValue.Troops] - Math.Max(f, r[AdvisorValue.TroopNeed]), r[AdvisorValue.TroopSurplus]);
            Assert.Equal(r[AdvisorValue.TroopSurplus] < 0, r.TroopShortfall);
        }
        // An idle construction yard.
        Assert.Contains(m.Systems.Values, r => r.IdleConstruction);
        // The HQ.
        Assert.Contains(m.Systems.Values, r => r.Headquarters);
        // Support 55 gives need (69 - 55) div 10 + 1 = 2; Uprising doubles it.
        StarSystem own = m.Systems.Values.First(r => r.Own && r.Populated && r[AdvisorValue.Support] < 100).System;
        own.Support = 55;
        m.Update(game);
        Assert.Equal((55, 2), (m.Systems[own][AdvisorValue.Support], m.Systems[own][AdvisorValue.TroopNeed]));
        own.Uprising = true;
        m.Update(game);
        AdvisorSystem u = m.Systems[own];
        Assert.Equal(4, u[AdvisorValue.TroopNeed]);
        Assert.True(u.Uprising && u.TroopShortfall && u[AdvisorValue.TroopSurplus] < 0);
        // Uprising: no idle producer.
        Assert.False(u.IdleShipyard || u.IdleTraining || u.IdleConstruction);
        foreach (AdvisorSector sec in m.Sectors)
        {
            var mine = sec.Systems.Where(x => x.Own).ToList();
            Assert.Equal((mine.Sum(x => x[AdvisorValue.Mines]), mine.Sum(x => x[AdvisorValue.Refineries]),
                mine.Sum(x => x[AdvisorValue.ConstructionYards])),
                (sec[AdvisorSectorValue.Mines], sec[AdvisorSectorValue.Refineries],
                sec[AdvisorSectorValue.ConstructionYards]));
            Assert.Equal(-mine.Where(x => x.Uprising).Sum(x => x[AdvisorValue.TroopSurplus]),
                sec[AdvisorSectorValue.UprisingShortfall]);
            Assert.Equal(mine.Count > 0, sec.Own);
        }
        Assert.True(u.Sector!.Uprising && u.Sector[AdvisorSectorValue.UprisingShortfall] > 0);
        Assert.Equal((m.Sectors.Sum(x => x[AdvisorSectorValue.Mines]),
            m.Sectors.Sum(x => x[AdvisorSectorValue.Refineries])), (m.Mines, m.Refineries));
        Assert.Equal((game.Sides[Owner.Alliance].MaintenanceCapacity, game.Sides[Owner.Alliance].Demand),
            (m.MaintenanceCapacity, m.MaintenanceDemand));
    }

    /// <summary>
    /// Producer = an idle construction manager, product Mine only while Mines &lt; Refineries (equal gives Refinery),
    /// site = own unblockaded system with free energy (and raw material for a Mine) in the sector nearest the producer;
    /// SetProductionTarget then ProduceFacility count 1; no idle construction manager gives fail without a command.
    /// </summary>
    [GameFact]
    public void ManageProductionPicks()
    {
        GameState game = Delegation(Owner.Alliance);
        foreach (bool mine in new[] { true, false })
        {
            AdvisorModel m = Model(game, Owner.Alliance);
            m.Mines = mine ? m.Refineries - 1 : m.Refineries;
            var p = new ProductionDelegate();
            Command destination = Run(p, game, m)!;
            var manager = (ManufacturingManager)destination.Targets[0].Target;
            var site = (StarSystem)destination.ArgRef!;
            Assert.Equal((CommandType.SetProductionTarget, ManufacturingKind.Construction, 4, 1),
                (destination.Type, manager.Kind, p.Machine, p.Priority));
            Assert.True(m.Systems[manager.System] is { IdleConstruction: true, Own: true });
            AdvisorSystem sr = m.Systems[site];
            Assert.True(sr.Own && sr[AdvisorValue.FreeEnergy] > 0 && (!mine || sr[AdvisorValue.FreeRaw] > 0)
                && !sr.Blockade);
            Assert.True(Orders.Validate(game, destination).Success);
            int near = m.Sectors.Where(x => x.FreeEnergy && (!mine || x.FreeRaw))
                .Min(x => Sq(x.Sector, manager.System.Sector));
            Assert.Equal(near, Sq(site.Sector, manager.System.Sector));
            Command build = Run(p, game, m)!;
            Assert.Equal((CommandType.ProduceFacility, (GameObject)manager, mine ? Refs.Mine : Refs.Refinery, 1u, 0),
                (build.Type, build.Targets[0].Target, build.Fields[0], build.Fields[1], p.Machine));
            Assert.True(Orders.Validate(game, build).Success);
        }
        foreach (ManufacturingManager mm in game.Systems.Select(s =>
            s.Managers[(int)ManufacturingKind.Construction]).OfType<ManufacturingManager>())
        {
            mm.Orders.Add(new GameObject(Refs.Mine, Owner.Alliance, game.NextId()));
        }

        var busy = new ProductionDelegate();
        Assert.Null(Run(busy, game, Model(game, Owner.Alliance)));
        Assert.Equal(0, busy.Machine);
    }

    /// <summary>
    /// Uprising systems first; producer = an idle training manager; strongest defence troops (cheapest maintenance for
    /// an Uprising target); SetProductionTarget then ProduceTroop count 1; no free maintenance gives fail without a
    /// command.
    /// </summary>
    [GameFact]
    public void ManageGarrisonsPicks()
    {
        GameState game = Delegation(Owner.Alliance);
        var catalogue = new OpenSWR.Sim.Ai.Catalogue(game.Definitions);
        var classes = OpenSWR.Sim.Research.Buildable(game, Owner.Alliance, Families.TrainingFacility).Select(r =>
            catalogue[r.Common.Ref]).OfType<OpenSWR.Sim.Ai.Product>()
            .Where(x => x.DefenseTroop).ToList();
        Assert.NotEmpty(classes);
        foreach (bool uprising in new[] { false, true })
        {
            AdvisorModel m = Model(game, Owner.Alliance);
            var shortOf = m.Systems.Values.Where(r => r.TroopShortfall && r.Own && !r.Blockade).ToList();
            Assert.NotEmpty(shortOf);
            StarSystem? expected = null;
            if (uprising)
            {
                expected = shortOf.Last().System;
                expected.Uprising = true;
                m.Update(game);
            }
            var p = new GarrisonDelegate();
            Command destination = Run(p, game, m)!;
            var manager = (ManufacturingManager)destination.Targets[0].Target;
            var target = (StarSystem)destination.ArgRef!;
            Assert.Equal((CommandType.SetProductionTarget, ManufacturingKind.Training, 5, 1),
                (destination.Type, manager.Kind, p.Machine, p.Priority));
            Assert.True(m.Systems[manager.System] is { IdleTraining: true, Own: true });
            Assert.True(m.Systems[target] is { TroopShortfall: true, Own: true });
            if (expected is not null)
            {
                Assert.Same(expected, target);
            }

            Command build = Run(p, game, m)!;
            Assert.Equal((CommandType.ProduceTroop, (GameObject)manager, 1u, 0),
                (build.Type, build.Targets[0].Target, build.Fields[1], p.Machine));
            Product product = catalogue[build.Fields[0]]!;
            if (uprising)
            {
                // Cheapest.
                Assert.Equal(classes.Min(x => x.MaintenanceCost), product.MaintenanceCost);
            }
            else
            {
                // Strongest.
                Assert.Equal(classes.Max(x => x.DefenseStrength), product.DefenseStrength);
            }

            Assert.True(Orders.Validate(game, destination).Success);
            Assert.True(Orders.Validate(game, build).Success);
            // A loaded game keeps the target as the system itself (Advisor.LoadedKey): state 3 still reads its record
            // (audit 2026-10-26 #14) (the install has one class, so only the no-record branch's rand(1) tells them
            // apart).
            var loaded = new GarrisonDelegate { Machine = 3, Target = target, Producer = manager };
            int draws = 0;
            m.Rand = _ => { draws++; return 0; };
            Run(loaded, game, m);
            Assert.Equal(build.Fields[0], Run(loaded, game, m)!.Fields[0]);
            Assert.Equal(0, draws);
            m.Rand = _ => 0;
            if (expected is not null)
            {
                expected.Uprising = false;
            }
        }
        // No free maintenance.
        game.Sides[Owner.Alliance].Demand = game.Sides[Owner.Alliance].MaintenanceCapacity;
        var none = new GarrisonDelegate();
        Assert.Null(Run(none, game, Model(game, Owner.Alliance)));
        Assert.Equal((0, 0), (none.Machine, none.Count));
    }

    /// <summary>
    /// SetReserved toggles Reserved over the selection (any reserved gives clear all, else set all); a reserved
    /// construction manager is no delegated producer (model ReservedConstruction): with the only idle one reserved
    /// planner Production fails without a command; SetReserved again clears it. Validation: the production manager
    /// checks (foreign Refusal.NotOwner); the field survives save gives load.
    /// </summary>
    [GameFact]
    public void ReservedManagerIsSkipped()
    {
        GameState game = Delegation(Owner.Alliance);
        static OrderResult Exec(GameState g, Command c)
        {
            OrderResult r = Orders.Execute(g, c);
            while (g.Clock.DispatchOne(g))
            { }
            return r;
        }
        var yards = game.Systems.Select(s =>
            s.Managers[(int)ManufacturingKind.Construction]).OfType<ManufacturingManager>()
            .Where(m => m.Owner == Owner.Alliance && m.Existing).ToList();
        var producer = (ManufacturingManager)Run(new ProductionDelegate(), game,
            Model(game, Owner.Alliance))!.Targets[0].Target;
        foreach (ManufacturingManager? mm in yards.Where(m => m != producer))
        {
            mm.Orders.Add(new GameObject(Refs.Mine, Owner.Alliance, game.NextId()));
        }

        // The only idle one.
        Assert.Same(producer, Run(new ProductionDelegate(), game, Model(game, Owner.Alliance))!.Targets[0].Target);
        // A training or ship manager.
        ManufacturingManager other = game.Systems.SelectMany(s => s.Managers).OfType<ManufacturingManager>().First(m =>
            m != producer && m.Owner == Owner.Alliance && Economy.Members(m).Count > 0);
        Command Reserve(params ManufacturingManager[] ms) =>
            new(CommandType.SetReserved,
            Owner.Alliance)
            { Targets = [.. ms.Select(m => ((GameObject)m, GroupMode.Object))] };
        Assert.Equal(Refusal.NotOwner,
            Orders.Validate(game,
            new Command(CommandType.SetReserved, Owner.Empire) { Targets = [(producer, GroupMode.Object)] }));
        Assert.True(Exec(game, Reserve(producer)).Success);
        Assert.True(producer.Reserved);
        AdvisorModel m = Model(game, Owner.Alliance);
        Assert.True(m.Systems[producer.System].ReservedConstruction);
        var p = new ProductionDelegate();
        Assert.Null(Run(p, game, m));
        Assert.Equal(0, p.Machine);
        // Save gives load keeps it.
        using (var stream = new MemoryStream())
        {
            SaveGame.Save(game, stream);
            stream.Position = 0;
            GameState loaded = SaveGame.Load(stream, game.Definitions);
            Assert.True(loaded.Systems[game.Systems.IndexOf(producer.System)].Managers[
                (int)ManufacturingKind.Construction]!.Reserved);
        }
        // A selection with one reserved manager clears all; none reserved sets all.
        Assert.True(Exec(game, Reserve(other, producer)).Success);
        Assert.False(producer.Reserved || other.Reserved);
        Assert.True(Exec(game, Reserve(other, producer)).Success);
        Assert.True(producer.Reserved && other.Reserved);
        Assert.True(Exec(game, Reserve(producer)).Success);
        Assert.False(producer.Reserved);
        Assert.Same(producer, Run(new ProductionDelegate(), game, Model(game, Owner.Alliance))!.Targets[0].Target);
    }

    /// <summary>
    /// The cycle: the SetProductionTarget goes out through the human's outbox, runs in the next tick's stage 3, and
    /// that tick's cycle sends the Build (its record has the higher priority); a refused SetProductionTarget resets the
    /// machine and the priority; 5 delegated commands per day (the record stays current, DayDue resets); a record
    /// turned off issues nothing.
    /// </summary>
    [GameFact]
    public void DelegationCycle()
    {
        GameState game = Delegation(Owner.Alliance);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { Rand = _ => 0 };
        Advisor a = human.Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false,
            rand: _ => 0);
        game.Controllers[Owner.Alliance] = human;
        game.Sides[Owner.Alliance].Speed = Clock.TicksForSpeed(3);
        game.Clock.CommandTrace = [];
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        game.Clock.Step(game);
        // Nothing enabled.
        Assert.DoesNotContain(human.Outbox, c => c.Type != CommandType.TickToken);
        a.Toggle(278);
        game.Clock.Step(game);
        Command destination = Assert.Single(human.Outbox, c => c.Type != CommandType.TickToken);
        Assert.Equal((CommandType.SetProductionTarget, 1, 1),
            (destination.Type, a.Issued, a.Planners[Advisor.Production].Priority));
        game.Clock.Step(game);
        // Executed in stage 3.
        Assert.Contains(game.Clock.CommandTrace, c => c == destination && c.Serial != 0);
        Command build = Assert.Single(human.Outbox, c => c.Type != CommandType.TickToken);
        Assert.Equal((CommandType.ProduceFacility, destination.Targets[0].Target, 2),
            (build.Type, build.Targets[0].Target, a.Issued));
        Assert.True(destination.Sequence < build.Sequence);
        game.Clock.Step(game);
        Assert.Contains(game.Clock.CommandTrace, c => c == build && c.Serial != 0);
        var yard = (ManufacturingManager)build.Targets[0].Target;
        Assert.Single(yard.Orders);
        Assert.Same(destination.ArgRef, yard.TargetKey);

        // A refused SetProductionTarget: the site turns foreign before the command is asked for
        // (Refusal.DestinationOtherOwner) gives the failure slot.
        DelegatedPlanner p = a.Planners[Advisor.Production];
        yard.Orders.Clear();
        AdvisorModel m = Model(game, Owner.Alliance);
        p.Done = false;
        while (p.Machine != 3)
        {
            Assert.Null(p.Step(game, m, 1));
        }

        StarSystem site = ((AdvisorSystem)p.Target!).System;
        Owner owner = site.Owner;
        site.Owner = Owner.Empire;
        int issued = a.Issued;
        int queued = human.Outbox.Count;
        a.Delegate(game, human);
        Assert.Equal((0, 0, issued, queued), (p.Machine, p.Priority, a.Issued, human.Outbox.Count));
        site.Owner = owner;

        // The budget used up: no command, the record stays current; DayDue resets the count.
        a.Issued = Advisor.DailyBudget;
        a.Delegate(game, human);
        Assert.Equal((Advisor.Production, queued), (a.Current, human.Outbox.Count));
        a.DayDue();
        a.Delegate(game, human);
        Assert.Equal((CommandType.SetProductionTarget, 1, queued + 1),
            (human.Outbox[^1].Type, a.Issued, human.Outbox.Count));
        // Turned off between the SetProductionTarget and the Build: nothing is issued; not the current record, so its
        // machine, keys and priority wait; turned on again it is the urgent pick and sends the pending Build.
        a.Toggle(278);
        a.Delegate(game, human);
        Assert.Equal((queued + 1, 4, 1), (human.Outbox.Count, p.Machine, p.Priority));
        // Its SetProductionTarget executed meanwhile (stage 3).
        ((ManufacturingManager)p.Producer!).TargetKey = ((AdvisorSystem)p.Target!).System;
        a.Toggle(278);
        a.Delegate(game, human);
        Assert.Equal((CommandType.ProduceFacility, queued + 2, 0, 0),
            (human.Outbox[^1].Type, human.Outbox.Count, p.Machine, p.Priority));
    }

    /// <summary>
    /// Both toggles on: the issue phase zeroes the asked record's priority, so after each SetProductionTarget + Build
    /// pair the round-robin pick moves to the other planner (Production and Garrisons alternate).
    /// </summary>
    [GameFact]
    public void DelegationAlternatesWithBothToggles()
    {
        GameState game = Delegation(Owner.Alliance);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { Rand = _ => 0 };
        Advisor a = human.Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false,
            rand: _ => 0);
        game.Controllers[Owner.Alliance] = human;
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        a.Toggle(278);
        a.Toggle(277);
        var sent = new List<CommandType>();
        for (int i = 0; i < 8; i++)
        {
            // Keep the budget out of the way.
            a.DayDue();
            int before = human.Outbox.Count;
            a.Delegate(game, human);
            // One command per cycle.
            Assert.Equal(before + 1, human.Outbox.Count);
            sent.Add(human.Outbox[^1].Type);
        }
        CommandType first = sent[0] == CommandType.SetProductionTarget && sent[1] == CommandType.ProduceFacility
            ? CommandType.ProduceFacility : CommandType.ProduceTroop, second = first == CommandType.ProduceFacility
            ? CommandType.ProduceTroop : CommandType.ProduceFacility;
        Assert.Equal([CommandType.SetProductionTarget, first, CommandType.SetProductionTarget, second,
            CommandType.SetProductionTarget, first, CommandType.SetProductionTarget, second], sent);
    }

    /// <summary>
    /// The planners' fields ride in the advisor entry; save gives load gives save byte-equal; the Build follows after
    /// the load.
    /// </summary>
    [GameFact]
    public void DelegationSaveRoundTrip()
    {
        var definitions = OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path);
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), definitions);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance)
        {
            Rand = _ => 0,
            Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false, rand: _ => 0)
        };
        game.Controllers[Owner.Alliance] = human;
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        human.Advisor.Toggle(277);
        // The SetProductionTarget decided.
        game.Clock.Step(game);
        DelegatedPlanner p = human.Advisor.Planners[Advisor.Garrisons];
        Assert.Equal(5, p.Machine);
        static byte[] Save(GameState g)
        { using var s = new MemoryStream(); SaveGame.Save(g, s); return s.ToArray(); }
        static string Text(byte[] b) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(b),
            "\"uiRngState\":-?[0-9]+", "");
        byte[] bytes = Save(game);
        GameState loaded = SaveGame.Load(new MemoryStream(bytes), definitions);
        Assert.Equal(Text(bytes), Text(Save(loaded)));
        var lh = (OpenSWR.Sim.Ai.HumanController)loaded.Controllers[Owner.Alliance];
        Advisor a = lh.Advisor!;
        a.Rand = _ => 0;
        DelegatedPlanner q = a.Planners[Advisor.Garrisons];
        Assert.Equal((p.Machine, p.Priority, p.Count, p.Product, human.Advisor.Issued),
            (q.Machine, q.Priority, q.Count, q.Product, a.Issued));
        OpenSWR.Sim.Ai.Controller.StartGame(loaded);
        loaded.Clock.Step(loaded);
        Command build = lh.Outbox.Single(c => c.Type == CommandType.ProduceTroop);
        Assert.Equal(((GameObject)p.Producer!).Ref, build.Targets[0].Target.Ref);
    }

    /// <summary>
    /// Mood worked examples (d = 0): (12, 30) gives 16 gives MDATA.310, (25, 10) gives 4 gives .306, (18, 9) gives 4,
    /// (31, 0) gives 2 gives .305, (15, 10) gives 8 gives rand(3) + 1, (5, 0) gives 16; the d branches; the mood pick
    /// (counter 0) takes no draw except for 8.
    /// </summary>
    [Fact]
    public void MoodWorkedExamples()
    {
        Assert.Equal([AdvisorMood.Weak, AdvisorMood.Strong, AdvisorMood.Strong, AdvisorMood.SlightlyAhead,
            AdvisorMood.Neutral, AdvisorMood.Weak],
            new[] { (12, 30), (25, 10), (18, 9), (31, 0), (15, 10), (5, 0) }.Select(x =>
            Advisor.MoodByte(x.Item1, x.Item2)));
        Assert.Equal([AdvisorMood.Ahead, AdvisorMood.Ahead, AdvisorMood.SlightlyAhead, AdvisorMood.SlightlyBehind,
            AdvisorMood.Behind, AdvisorMood.Behind],
            new[] { 2, 5, 1, -1, -2, -9 }.Select(d => Advisor.MoodByte(31, 0, d)));
        foreach ((AdvisorMood mood, int track) in new[] { (AdvisorMood.Weak, 310), (AdvisorMood.Strong, 306),
            (AdvisorMood.SlightlyAhead, 305) })
        {
            var r = new Rig();
            r.A.Mood = mood;
            Assert.Equal(track, r.A.MusicTrack());
            Assert.Empty(r.Rolls);
        }
        var eight = new Rig();
        eight.Draws.Enqueue(1);
        Assert.Equal(302, eight.A.MusicTrack());
        Assert.Equal([3], eight.Rolls);
    }

    /// <summary>
    /// The cycle counts the systems whose player view is owned by the player / the other side; DayDue resets the
    /// budget and recomputes the mood from them; before the first day change the mood is the ctor's 8.
    /// </summary>
    [GameFact]
    public void MoodAtDayDue()
    {
        GameState game = Delegation(Owner.Alliance);
        var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { Rand = _ => 0 };
        Advisor a = human.Advisor = new Advisor(Owner.Alliance, () => game.Clock.Tick, briefing: null, tips: false,
            rand: _ => 0);
        game.Controllers[Owner.Alliance] = human;
        OpenSWR.Sim.Ai.Controller.StartGame(game);
        Assert.Equal(AdvisorMood.Neutral, a.Mood);
        int day = game.Day;
        while (game.Day == day)
        {
            game.Clock.Step(game);
        }

        int own = game.Systems.Count(s => Knowledge.See(game, s, Owner.Alliance).Owner == Owner.Alliance);
        int enemy = game.Systems.Count(s => Knowledge.See(game, s, Owner.Alliance).Owner == Owner.Empire);
        Assert.Equal((own, enemy), (a.StandingOwn, a.StandingEnemy));
        Assert.True(own > 0 && enemy > 0);
        Assert.Equal(Advisor.MoodByte(own, enemy), a.Mood);
    }

    /// <summary>
    /// The victory word with game over reaches the advisors once: Empire wins gives C3PO 87 / IMP 84, validity
    /// 40000, game-over UI flag; Alliance wins gives C3PO 86 / IMP 85; no game over gives nothing.
    /// </summary>
    [GameFact]
    public void StatusMaskAtGameOver()
    {
        var definitions = OpenSWR.Data.Dat.GameDefinitions.Load(GameDir.Path);
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 1, 532947196), definitions);
        Advisor Human(Owner side)
        {
            var h = new OpenSWR.Sim.Ai.HumanController(side);
            game.Controllers[side] = h;
            return h.Advisor = new Advisor(side, () => game.Clock.Tick, briefing: null, tips: false, rand: _ => 0);
        }
        (Advisor? c3po, Advisor? imp) = (Human(Owner.Alliance), Human(Owner.Empire));
        GameObject hq = game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters
            and < Families.IonCannon).MinBy(o => o.Key)!;
        Objects.Destroy(game, hq, DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        Assert.True(game.GameOver);
        Assert.Equal((game.Clock.Tick + 40000, game.Clock.Tick + 40000, true, true),
            (c3po.Due(87), imp.Due(84), c3po.GameOverUi, imp.GameOverUi));
        Assert.Equal((0, 0), (c3po.Due(86), imp.Due(85)));
        // Unchanged word: no second request.
        Victory.Recompute(game);
        // Gate closed: the request stays pending.
        c3po.Tick();
        Assert.True(c3po.Pending(87));

        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            var a = new Advisor(side, () => 0, briefing: null, tips: false);
            // No game over.
            a.StatusMask(new VictoryStatus { AllianceWins = true });
            Assert.False(a.GameOverUi);
            a.StatusMask(new VictoryStatus { AllianceWins = true, GameOver = true });
            Assert.Equal((40000, true), (a.Due(side == Owner.Alliance ? 86 : 85), a.GameOverUi));
        }
    }

    /// <summary>
    /// End state from the victory word and the player side, then the end movie.
    /// </summary>
    [Theory]
    [InlineData(true, false, Owner.Alliance, AdvisorEndState.EmpireWinsPlayerAlliance, "MDATA.106")]
    [InlineData(true, false, Owner.Empire, AdvisorEndState.EmpireWinsPlayerEmpire, "MDATA.107")]
    [InlineData(false, true, Owner.Alliance, AdvisorEndState.AllianceWinsPlayerAlliance, "MDATA.105")]
    [InlineData(false, true, Owner.Empire, AdvisorEndState.AllianceWinsPlayerEmpire, "MDATA.108")]
    [InlineData(false, false, Owner.Alliance, null, null)]
    public void EndStateAndMovie(bool empireWins, bool allianceWins, Owner player, AdvisorEndState? state,
        string? movie)
    {
        Assert.Equal(state,
            Advisor.EndState(new VictoryStatus
            {
                EmpireWins = empireWins,
                AllianceWins = allianceWins,
                GameOver = true
            }, player));
        Assert.Equal(movie, Advisor.EndMovie(state));
    }
}
