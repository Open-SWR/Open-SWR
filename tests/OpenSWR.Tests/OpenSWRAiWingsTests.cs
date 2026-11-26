using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>
/// Computer opponent Wings rule: fighters as system defence and battle weight. Covers system fighter targets and
/// orders.
/// </summary>
public class OpenSWRAiWingsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    static (GameState Game, OpenSWRController Ai) AllianceAiGame()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(Owner.Alliance) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Alliance] = ai;
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    /// <summary>Target ceil(enemy / 4), at least 2, at most <see cref="OpenSWRController.WingsMax"/>.</summary>
    [Fact]
    public void TargetBounds()
    {
        Assert.Equal(2, ProductionStep.WingTarget(1));
        Assert.Equal(2, ProductionStep.WingTarget(8));
        Assert.Equal(3, ProductionStep.WingTarget(9));
        Assert.Equal(8, ProductionStep.WingTarget(32));
        Assert.Equal(ProductionStep.WingsMax, ProductionStep.WingTarget(500));
    }

    /// <summary>
    /// An Empire fleet of 40 capital ships appears in an Alliance shipyard system (its own fighters there removed): the
    /// system's target is capped at 8, and the system's own shipyard orders fighters into it (none beyond the cap).
    /// </summary>
    [GameFact]
    public void ThreatenedSystemGetsFightersUpToTheCap()
    {
        (GameState game, OpenSWRController? ai) = AllianceAiGame();
        bool Fighter(GameObject x) => Family.Of(x.Type) is >= Families.Fighter and < Families.Headquarters;
        StarSystem s = game.Systems.Where(x => x.Owner == Owner.Alliance
            && ScreenViews.Managers(x, Owner.Alliance)
            .Any(m => m.Kind == ManufacturingKind.Ship && Economy.Members(m).Any()))
            .OrderBy(x => x.Key).First();
        foreach (GameObject f in s.Contents.Where(y => y.Owner == Owner.Alliance && Fighter(y)).ToList())
        {
            Objects.Destroy(game, f, DestroyedReason.Scrapped);
        }

        uint ship = game.Definitions.CapitalShips.Where(r => Family.Of(r.Common.Ref) < Families.DeathStar
            && r.Empire != 0).OrderBy(r => r.Common.Ref).First().Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, s, completed: true);
        for (int i = 0; i < 40; i++)
        {
            Objects.Create(game, ship, Owner.Empire, fleet, completed: true);
        }

        game.Clock.Flush(game);
        ai.SystemValues.RefreshValues(game);
        ai.Recorded().IdleReasons = [];
        var k = new OpenSWRController.Known(game, Owner.Alliance);
        List<(StarSystem System, int Want)> needs = ai.Productions.WingNeeds(game, k);
        output.WriteLine(string.Join(", ",
            needs.Select(x => $"{Family.Of(x.System.Ref)}:{SdRef.IndexOf(x.System.Ref)} {x.Want}")));
        Assert.Contains(needs, x => x.System == s && x.Want == ProductionStep.WingsMax);
        Assert.All(needs, x => Assert.InRange(x.Want, 1, ProductionStep.WingsMax));

        int from = ai.Recorded().IssueTrace!.Count;
        ai.DayDue();
        ai.Productions.Production(game, k, new Claims(), 0, ai.Queries.Sectors(game));
        foreach ((Command c, OrderResult _) in ai.Recorded().IssueTrace!.Skip(from))
        {
            output.WriteLine($"{(int)c.Type} {string.Join(" ", c.Fields.Select(f => f.ToString()))} {c.ArgRef?.Ref}");
        }
        // The yard at s (nearest: distance 0) orders the fighters into its own system, at most the cap.
        (Command Command, OrderResult Result) order = Assert.Single(ai.Recorded().IssueTrace!.Skip(from),
            t => t.Command.Type == CommandType.ProduceShip && Family.Of(t.Command.Fields[0]) is >= Families.Fighter
            and < Families.Headquarters
            && t.Command.Targets[0].Target is ManufacturingManager { TargetKey: var target } && target == s);
        Assert.InRange((int)order.Command.Fields[1], 1, ProductionStep.WingsMax);

        // Once executed, the queued fighters sit in s (placed at the order): its shortfall drops by them, so the cap
        // holds across decisions.
        game.Clock.Step(game);
        int queued = s.Contents.Count(y => y.Owner == Owner.Alliance && Fighter(y));
        output.WriteLine($"{queued} fighters in {Family.Of(s.Ref)}:{SdRef.IndexOf(s.Ref)} after the tick");
        Assert.Equal((int)order.Command.Fields[1], queued);
        Assert.DoesNotContain(ai.Productions.WingNeeds(game, new OpenSWRController.Known(game, Owner.Alliance)),
            x => x.System == s && x.Want > ProductionStep.WingsMax - queued);
    }
}
