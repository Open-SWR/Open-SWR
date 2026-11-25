using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    protected override void Start(GameState game) { }

    internal override void DayDue() => Issued = 0;

    internal override void Think(GameState game)
    {
        if (game.Day == Decided || game.GameOver) return;
        Decided = game.Day;
        Recorder?.Part("setup");
        Deciding(true);
        foreach (var key in _refused.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList()) _refused.Remove(key);
        foreach (var key in _foiled.Where(e => game.Day - e.Value >= CovertRetryDays).Select(e => e.Key).ToList()) _foiled.Remove(key);
        foreach (var key in _foilMarks.Where(e => game.Day - e.Value.Day >= FoilMarkDays).Select(e => e.Key).ToList()) _foilMarks.Remove(key);
        PruneGate(game.Day);
        var k = new Known(game, Side);
        var used = new Claims();
        RefreshValues(game);
        foreach (var key in _watched.Where(e => game.Day - e.Value >= WatchDays).Select(e => e.Key).ToList()) _watched.Remove(key);
        RefreshIncoming(game, k);
        Need = TroopNeed(game, k);
        Recorder?.Part("garrison");
        if (Recorder is not null) Recorder.Step = "garrison"; // measurement only (TroopMoveLog)
        used.Current = "garrison";
        int deficit = Garrisons(game, used);
        Recorder?.Part("defence");
        if (Recorder is not null) Recorder.Step = "defence";
        used.Current = "defence";
        HoldOrEvacuate(game, k, used);
        var threatened = Defence(game, k, used);
        WatchThreats(game, k); // measurement (aimatch only; no effect on play)
        if (Recorder is not null) Recorder.Step = "other";
        Recorder?.Part("production");
        used.Current = "production";
        var map = Sectors(game);
        Production(game, k, used, deficit, map);
        Recorder?.Part("attack");
        used.Current = "attack";
        if (IsEmpire && HqDown(game)) Bombard(game, k, used); // before the landings, once the view shows the HQ gone
        RimDrops(game, k, used); // before the attack, so the attack groups leave the drop fleet alone
        if (Recorder is not null) Recorder.Step = "attack loading";
        used.Current = "attack loading";
        Attack(game, k, used, threatened, map);
        if (Recorder is not null) Recorder.Step = "other";
        used.Current = "carriers";
        Carriers(game, used, threatened);
        Recorder?.Part("missions");
        used.Current = "missions";
        Assign(game, k, map, used);
        if (IsEmpire) PostIdleGenerals(game, used); // after the missions, so idle characters only
        if (Recorder?.Probe is not null) ClassifyIdle(game, used); // measurement only
        Recorder?.Part("after");
        OwnerChanges(game, k);
        Arrivals(game);
        Deciding(false);
        Recorder?.Part(null);
    }

    /// <summary>The lowest win chance at which a troop-free fleet fights a fighters-only defence.</summary>
    public const double FighterFightWin = 0.25;

    /// <summary>
    /// Fight (0.0 = never withdraw) when the own known strength is at least the enemy's, or (Empire side, before the late game) when a
    /// troop-free fleet against fighters only wins with at least <see cref="FighterFightWin"/>; else withdraw at once.
    /// </summary>
    internal override double BattleFloat(GameState game, StarSystem s)
    {
        var k = new Known(game, Side);
        int own = k.Strength(s, Side);
        if (own > 0 || s.Owner == Side) _battle = (game, s); // taking part: the result is read when the battle is done
        // the fighter rule: the Empire side only, before the late game
        bool fighterRule = IsEmpire && !LateGame(game);
        if (!fighterRule) return own >= k.Strength(s, Enemy) ? 0.0 : 10000.0;
        if (own >= k.Strength(s, Enemy)) return 0.0; // the strength test first, then the fighter rule below
        var p = PredictSpace(game, k, s, s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable), k.Fleets(s, Enemy));
        // a fleet with no troops aboard stays against fighters only (no capital ship known) from a win chance of 0.25, trading ships for squadrons
        bool fightFighters = fighterRule && p.Win >= FighterFightWin
            && TroopsAboard(s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable)) == 0
            && !k.Fleets(s, Enemy).Any(f => k.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type)));
        return fightFighters ? 0.0 : 10000.0;
    }

    /// <summary>A battle the side took part in has run: a chat line on a win or a loss.</summary>
    internal override void BattleDone()
    {
        if (_battle is not var (game, s)) return;
        _battle = null;
        // the real result, read only for a battle this side fought in: the participant learns it anyway (the battle report)
        if (s.BattleWon == Side) Taunt(game, OpenSWRTaunts.Occasion.BattleWon, s);
        else if (s.BattleWon == Enemy) Taunt(game, OpenSWRTaunts.Occasion.BattleLost, s);
    }

    // ---- chat lines (not a game rule: no command, no draw) ----
}
