using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Advisor mood picks, status word at game over, and the end state and movie.</summary>
public partial class AdvisorRuntimeTests
{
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
