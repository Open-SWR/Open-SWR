using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Live and frozen side views, ObservedBy, system knowledge updates, setup step 24, mission readers.</summary>
public class KnowledgeTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);

    /// <summary>
    /// Own objects are live. Core systems are known to both sides. An unrefreshed rim system of the other side shows
    /// no owner. Yavin is fully known to the Empire (mode 10, its characters included).
    /// </summary>
    [GameFact]
    public void SetupKnowledge()
    {
        GameState game = Game();
        StarSystem yavin = game.Known.Yavin!;
        StarSystem coruscant = game.Known.Coruscant!;
        Assert.True(Knowledge.IsLive(coruscant, Owner.Empire));
        Assert.False(Knowledge.IsLive(coruscant, Owner.Alliance));
        Assert.Equal(Owner.Empire, Knowledge.See(game, coruscant, Owner.Alliance).Owner);
        StarSystem rim = game.Systems.First(s => Family.Of(s.Type) == Families.RimSystem && s.Owner == Owner.Alliance
            && s != yavin);
        // Fresh view: owner 3.
        Assert.Equal(Owner.Neutral, Knowledge.See(game, rim, Owner.Empire).Owner);
        Assert.Equal(Owner.Alliance, Knowledge.See(game, yavin, Owner.Empire).Owner);
        Character luke = game.Known.Luke!;
        Assert.Same(yavin, luke.Container);
        Assert.Same(yavin, Knowledge.Location(game, luke, Owner.Empire));
        Character vader = game.Known.Vader!;
        Assert.Null(Knowledge.Location(game, vader, Owner.Alliance));
    }

    /// <summary>
    /// A Usable Empire fleet makes an Alliance system and its Completed, non-Enroute units and facilities live for the
    /// Empire. Characters never go live this way. Without the fleet they freeze and keep the values seen last.
    /// </summary>
    [GameFact]
    public void FleetObservesSystem()
    {
        GameState game = Game();
        StarSystem s = game.Systems.First(s => s.Owner == Owner.Alliance
            && s.Contents.Any(x => Family.IsFacility(x.Type)) && s.Contents.OfType<Character>().Any());
        GameObject facility = s.Contents.First(x => Family.IsFacility(x.Type));
        Character character = s.Contents.OfType<Character>().First();
        Fleet fleet = game.Fleets.First(f => f.Owner == Owner.Empire && f.Usable);
        GameObject home = fleet.Container!;
        s.Add(fleet);
        Knowledge.RecomputeSystem(game, s);
        Assert.Equal((true, true, false),
            (Knowledge.IsLive(s, Owner.Empire), Knowledge.IsLive(facility, Owner.Empire),
            Knowledge.IsLive(character, Owner.Empire)));

        int support = s.Support;
        home.Add(fleet);
        Knowledge.RecomputeSystem(game, s);
        Assert.False(Knowledge.IsLive(s, Owner.Empire));
        s.Support = support == 0 ? 50 : 0;
        Assert.Equal((support, Owner.Alliance),
            (Knowledge.See(game, s, Owner.Empire).Support, Knowledge.See(game, s, Owner.Empire).Owner));
    }

    /// <summary>
    /// An unseen character has no location for the other side, so mission creation is refused. A mode 9 update of its
    /// system shows it there if it sits directly in that system. A mode 10 update shows it there.
    /// </summary>
    [GameFact]
    public void UpdateRevealsCharacters()
    {
        GameState game = Game();
        Character vader = game.Known.Vader!;
        StarSystem at = vader.System!;
        Assert.Null(Knowledge.Location(game, vader, Owner.Alliance));
        Knowledge.Update(game, at, KnowledgeMode.Characters, Owner.Alliance);
        Assert.Equal(vader.Container is StarSystem ? at : null, Knowledge.Location(game, vader, Owner.Alliance));
        Knowledge.Update(game, at, KnowledgeMode.Everything, Owner.Alliance);
        Assert.Same(at, Knowledge.Location(game, vader, Owner.Alliance));
    }

    /// <summary>
    /// After setup step 24 every system view is a valid mission target, and its owner is still 3. A never refreshed
    /// non-system object, such as Vader for the Alliance, is refused with Refusal.NoTargetLocation.
    /// </summary>
    [GameFact]
    public void CommandTargetCheck()
    {
        GameState game = Game();
        StarSystem rim = game.Systems.First(s => Family.Of(s.Type) == Families.RimSystem && s.Owner != Owner.Empire
            && !Knowledge.IsLive(s, Owner.Empire) && s.Type != Refs.Yavin);
        Assert.Null(Knowledge.TargetCheck(game, rim, Owner.Empire));
        Assert.Equal((Owner.Neutral, false),
            (Knowledge.See(game, rim, Owner.Empire).Owner, Knowledge.See(game, rim, Owner.Empire).Populated));
        Character vader = game.Known.Vader!;
        Assert.Equal(Refusal.NoTargetLocation, Knowledge.TargetCheck(game, vader, Owner.Alliance));
    }

    /// <summary>
    /// Setup step 24 gives every frozen manager view the manager's own system as TargetKey, and the view keeps that
    /// value when the real one changes. A frozen system view gets the control only from a full refresh or an
    /// update that covers it. Step 24 fully refreshes core systems but only positions rim systems, so a rim view's
    /// control stays empty.
    /// </summary>
    [GameFact]
    public void FrozenViewsKeepTargetKeyAndControl()
    {
        GameState game = Game();
        ManufacturingManager m = game.Systems.Where(s => s.Owner == Owner.Empire).Select(s =>
            s.Managers[(int)ManufacturingKind.Ship]).OfType<ManufacturingManager>().First();
        Assert.False(Knowledge.IsLive(m, Owner.Alliance));
        Assert.Same(m.System, Knowledge.TargetKey(m, Owner.Alliance));
        StarSystem other = game.Systems.First(s => s != m.System);
        m.TargetKey = other;
        Assert.Same(m.System, Knowledge.TargetKey(m, Owner.Alliance));
        Assert.Same(other, Knowledge.TargetKey(m, Owner.Empire));
        StarSystem core = game.Systems.First(s => Family.Of(s.Type) == Families.CoreSystem && s.Owner == Owner.Empire
            && s.Control != default);
        Assert.Equal(core.Control, Knowledge.Control(game, core, Owner.Alliance));
        StarSystem rim = game.Systems.First(s => Family.Of(s.Type) == Families.RimSystem && s.Control != default
            && !Knowledge.IsLive(s, Owner.Alliance));
        Assert.Equal(default, Knowledge.Control(game, rim, Owner.Alliance));
        Knowledge.Update(game, rim, KnowledgeMode.Support, Owner.Alliance);
        Assert.Equal(rim.Control, Knowledge.Control(game, rim, Owner.Alliance));
    }

    static int Posts(GameState game, StarSystem s, bool rise) =>
        game.Messages.Count(m => m.Side == Owner.Alliance && m.Type == ViewMessageType.NeverBeenControlled
        && m.Object == s && (m.A is not null) == rise);

    static (GameState, Fleet) Watched()
    {
        GameState game = Game();
        game.Controllers[Owner.Alliance] = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance);
        return (game, game.Fleets.First(f => f.Owner == Owner.Alliance && f.Usable));
    }

    /// <summary>
    /// Rim systems keep the real NeverBeenControlled flag from setup, while the Alliance's view holds a fresh 0. The
    /// first Alliance fleet arriving posts NeverBeenControlled 0 gives 1 once. A second arrival posts nothing.
    /// </summary>
    [GameFact]
    public void FirstArrivalInNeutralRimPostsTheRise()
    {
        (GameState game, Fleet? fleet) = Watched();
        StarSystem s = game.Systems.First(s => Family.Of(s.Type) == Families.RimSystem && s.Owner == Owner.Neutral
            && s.NeverBeenControlled && !Knowledge.IsLive(s, Owner.Alliance));
        Assert.False(Knowledge.NeverControlled(game, s, Owner.Alliance));
        GameObject home = fleet.Container!;
        for (int i = 0; i < 2; i++)
        {
            s.Add(fleet);
            Knowledge.RecomputeSystem(game, s);
            Assert.True(Knowledge.IsLive(s, Owner.Alliance));
            home.Add(fleet);
            Knowledge.RecomputeSystem(game, s);
        }
        Assert.Equal((1, 0), (Posts(game, s, true), Posts(game, s, false)));
        Assert.True(Knowledge.NeverControlled(game, s, Owner.Alliance));
        OpenSWR.Sim.Ai.Controller.Deliver(game);
        Assert.Equal(1, ((OpenSWR.Sim.Ai.HumanController)game.Controllers[Owner.Alliance]).NeverControlledAlarms);
    }

    /// <summary>
    /// Core systems have the flag cleared before setup step 24's full refresh, so an arrival never posts a rise.
    /// </summary>
    [GameFact]
    public void CoreSystemNeverPostsTheRise()
    {
        (GameState game, Fleet? fleet) = Watched();
        StarSystem s = game.Systems.First(s => Family.Of(s.Type) == Families.CoreSystem && s.Owner != Owner.Alliance
            && !Knowledge.IsLive(s, Owner.Alliance));
        s.Add(fleet);
        Knowledge.RecomputeSystem(game, s);
        Assert.True(Knowledge.IsLive(s, Owner.Alliance));
        Assert.Equal(0, Posts(game, s, true));
    }

    /// <summary>
    /// Capturing a never-seen populated rim system: the owner hook's full refresh posts NeverBeenControlled 1, then the
    /// real flag's clear posts NeverBeenControlled 0 through the live copy.
    /// </summary>
    [GameFact]
    public void CaptureOfNeverSeenRimPostsRiseThenClear()
    {
        (GameState game, Fleet _) = Watched();
        StarSystem s = game.Systems.First(s => Family.Of(s.Type) == Families.RimSystem && s.Owner == Owner.Neutral
            && s.Populated && s.NeverBeenControlled && !Knowledge.IsLive(s, Owner.Alliance));
        Systems.StoreControl(game, s, s.Control with { Owner = Owner.Alliance });
        Assert.Equal(Owner.Alliance, s.Owner);
        Assert.False(s.NeverBeenControlled);
        var posts = game.Messages.Where(m => m.Side == Owner.Alliance && m.Type == ViewMessageType.NeverBeenControlled
            && m.Object == s).Select(m => m.A is not null).ToList();
        Assert.Equal([true, false], posts);
        Assert.False(Knowledge.NeverControlled(game, s, Owner.Alliance));
    }
}
