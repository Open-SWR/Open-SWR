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
        Part("setup");
        Deciding(true);
        foreach (var key in _refused.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList()) _refused.Remove(key);
        foreach (var key in _foiled.Where(e => game.Day - e.Value >= CovertRetryDays).Select(e => e.Key).ToList()) _foiled.Remove(key);
        foreach (var key in _foilMarks.Where(e => game.Day - e.Value.Day >= FoilMarkDays).Select(e => e.Key).ToList()) _foilMarks.Remove(key);
        PruneGate(game.Day);
        var k = new Known(game, Side);
        var used = new HashSet<GameObject>();
        RefreshValues(game);
        foreach (var key in _watched.Where(e => game.Day - e.Value >= WatchDays).Select(e => e.Key).ToList()) _watched.Remove(key);
        if (true) RefreshIncoming(game, k);
        Need = TroopNeed(game, k);
        Part("garrison");
        _step = "garrison"; // measurement only (TroopMoveLog)
        int deficit = Garrisons(game, used);
        Part("defence");
        _step = "defence";
        if (true) HoldOrEvacuate(game, k, used);
        var threatened = Defence(game, k, used);
        WatchThreats(game, k); // measurement (aimatch only; no effect on play)
        _step = "other";
        Part("production");
        var map = Sectors(game);
        Production(game, k, used, deficit, map);
        Part("attack");
        if (false || (IsEmpire && HqDown(game))) Bombard(game, k, used); // Bombard: before the landings; TailBombard: once the view shows the HQ gone
        if (false) Transfer(game, k, used); // Transfer: objective prisoners go to Coruscant, before every other order
        if (false) Warden(game, used); // Warden: guards stay with the objective prisoners, before every other order
        if (false) VaderPicket(game, used); // VaderPicket: before the drops and the attack, so they leave the picket fleet alone
        if (false || false) VaderRide(game, used, idle: false); // VaderRide: before the drops and the attack, so a boarding fleet waits for Vader
        if (false && LateGame(game)) VaderRide(game, used, idle: false); // LateEscort: the same boarding, only in the late game
        if (false || false) EndgameRide(game, k, used); // EndgameVader, LastLeg: before the drops and the attack, so a boarding fleet waits for Vader
        if (RimFirsting) RimDrops(game, k, used); // RimFirst: before the attack, so Swarm leaves the drop fleet alone
        _step = "attack loading";
        if (false) OrbitAdmirals(game, used);
        Attack(game, k, used, threatened, map);
        _step = "other";
        if (true) Carriers(game, used, threatened);
        if (Hunting) UpdateHqSearch(game, k); // Hunt: the HQ search set
        if (Hunting) TrackHunt(game, k); // Hunt: the track measurement
        Part("missions");
        Assign(game, k, map, used);
        if (false) OrbitPickets(game, k, used); // OrbitPickets: after the missions, so only fleets every other step left idle
        if (false) VaderRide(game, used, idle: true); // IdleRide: after the missions, so Vader rides only when they leave him free
        if (false || IsEmpire) PostIdleGenerals(game, used);
        if (false) PostRodGenerals(game, used); // RodGenerals: one bait general per sector, after the missions // IdleGenerals: after the missions, so idle characters only
        if (Probe is not null) ClassifyIdle(game, used); // measurement only
        Part("after");
        OwnerChanges(game, k);
        Arrivals(game);
        Deciding(false);
        Part(null);
    }

    /// <summary>FightFighters: the lowest win chance at which a troop-free fleet fights a fighters-only defence.</summary>
    public const double FighterFightWin = 0.25, SafeFighterFightWin = 0.4, BoldFighterFightWin = 0.15;

    /// <summary>Fight when the predicted win chance is at least 0.5 or the enemy's expected loss is at least 1.5 x the own (0.0 = never withdraw), else withdraw at once.</summary>
    internal override double BattleFloat(GameState game, StarSystem s)
    {
        var k = new Known(game, Side);
        int own = k.Strength(s, Side);
        if (own > 0 || s.Owner == Side) _battle = (game, s); // taking part: the result is read when the battle is done
        // the space predictor; fight at a win chance of 0.5 or more, or when the enemy is expected to lose at least 1.5
        // times the own value lost
        // OrbitFloat: late in the game, away from own systems, only what fights in orbit counts for the enemy (troops and facilities
        // never join a space battle), so a fleet stays against a few fighters and wins the blockade a landing needs
        if (false && LateGame(game) && s.Owner != Side && !false && !false)
            return s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable).Sum(f => k.Strength(f, Side)) >= SpaceStrength(k, s) ? 0.0 : 10000.0;
        // LateFightFighters / EarlyFightFighters: the FightFighters rule only in the late game / only before it; SafeFightFighters: the rule at a
        // win chance of SafeFighterFightWin
        bool fighterRule = false || false || (false && LateGame(game)) || (IsEmpire && !LateGame(game));
        if (!false && !false && !fighterRule) return own >= k.Strength(s, Enemy) ? 0.0 : 10000.0;
        if (!false && !false && own >= k.Strength(s, Enemy)) return 0.0; // FightFighters alone: the strength test, then its own rule below
        var p = PredictSpace(game, k, s, s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable), k.Fleets(s, Enemy));
        // FightFighters: a fleet with no troops aboard stays against fighters only (no capital ship known) from a win chance of 0.25, trading ships for squadrons
        bool fightFighters = fighterRule && p.Win >= (false ? SafeFighterFightWin : false ? BoldFighterFightWin : FighterFightWin) // BoldFightFighters: a lower bar
            && TroopsAboard(s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable)) == 0
            && !k.Fleets(s, Enemy).Any(f => k.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type)));
        if (!false && !false) return fightFighters ? 0.0 : 10000.0;
        return p.Win >= 0.5 || p.EnemyLost >= 1.5 * p.OwnLost || fightFighters ? 0.0 : 10000.0;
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
