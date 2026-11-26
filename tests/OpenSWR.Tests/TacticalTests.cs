using OpenSWR.Data.Dat;
using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Host flow, placement and the simulation core.</summary>
public partial class TacticalTests
{
    static GameDefinitions? _definitions;
    internal static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A ready game with a battle at an empty neutral system: two Imperial ships (the first carrying TIE squadrons that
    /// cannot jump, docked), an Alliance fleet of two ships and an X-wing squadron directly in the system.
    /// </summary>
    static (GameState Game, StarSystem System) Battle()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 12345), Definitions);
        StarSystem x = game.Systems.First(s => !s.Contents.Any(o => o.Existing) && s.Owner == Owner.Neutral);
        CapitalShipRecord carrier = Definitions.CapitalShips.First(r => r.Empire != 0
            && Family.Of(r.Common.Ref) < Families.DeathStar && r.FighterCapacity >= 2 && r.WeaponRechargeRate > 0);
        CapitalShipRecord heavy = Definitions.CapitalShips.Where(r => r.Empire != 0
            && Family.Of(r.Common.Ref) < Families.DeathStar).MaxBy(r => r.TotalAttackStrength)!;
        var rebel = Definitions.CapitalShips.Where(r => r.Alliance != 0 && Family.Of(r.Common.Ref) < Families.DeathStar
            && r.TotalAttackStrength > 0).ToList();
        Fleet empire = x.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        GameObject ship = empire.Add(new GameObject(carrier.Common.Ref, Owner.Empire, game.NextId()));
        uint tie = Definitions.Fighters.First(r => r.Empire != 0 && r.Hyperdrive == 0).Common.Ref;
        ship.Add(new GameObject(tie, Owner.Empire, game.NextId()));
        ship.Add(new GameObject(tie, Owner.Empire, game.NextId()));
        empire.Add(new GameObject(heavy.Common.Ref, Owner.Empire, game.NextId()));
        Fleet alliance = x.Add(new Fleet(Refs.Fleet, Owner.Alliance, game.NextId()));
        alliance.Add(new GameObject(rebel[0].Common.Ref, Owner.Alliance, game.NextId()));
        alliance.Add(new GameObject(rebel[^1].Common.Ref, Owner.Alliance, game.NextId()));
        x.Add(new GameObject(Definitions.Fighters.First(r => r.Alliance != 0 && r.Hyperdrive != 0).Common.Ref,
            Owner.Alliance, game.NextId()));
        // The setup's queued events run first (the host runs after dispatch).
        game.Clock.Flush(game);
        (x.BattlePending, x.BattleToHost, game.BattleRequired, x.BattleReady) = (true, true, true, Owner.Empire);
        return (game, x);
    }

    static string State(GameState game, StarSystem x) =>
        string.Join("; ", Combat.Units(x).Concat(x.Contents.OfType<Fleet>())
        .Select(o => $"{Family.Of(o.Ref)}:{SdRef.IndexOf(o.Ref)} p{o.Container?.Ref} d{o.Destroyed} h{o.HullDamage} q{o.SquadSizeDamage} c{string.Join("", Enumerable.Range(0, 6).Select(o.Critical))}"))
        + $" won {x.BattleWon} battle {x.Battle}";

    /// <summary>
    /// "Take command" (answer 2) holds the host in the tactical state with the clock paused; Get Immediate Result at
    /// turn 0 (S[6] = 1, S[0..5] = 0, the setup records) makes the application return withdraw without writing
    /// BattleWon, and the automatic battle of host state 8 then gives exactly the plain automatic battle: the same
    /// engine draws, the same state events, the same game objects and the same game-generator draws after the battle
    /// (none during it).
    /// </summary>
    [GameFact]
    public void ImmediateResultEqualsTheAutomaticBattle()
    {
        List<(string, int, int)> Run(bool tactical, out string state, out List<Fact> facts,
            out List<(string, int, int)> gameDraws)
        {
            (GameState game, StarSystem? x) = Battle();
            var human = new OpenSWR.Sim.Ai.HumanController(Owner.Alliance) { AskBattles = tactical };
            game.Controllers[Owner.Alliance] = human;
            game.FactTrace = facts = [];
            game.Random.Trace = gameDraws = [];
            var trace = new List<(string, int, int)>();
            BattleEngine.Trace = trace;
            try
            {
                Combat.HostBattles(game);
                if (tactical)
                {
                    Assert.Same(x, game.HostedBattle);
                    Assert.Null(game.Tactical);
                    (human.BattleAnswer, human.TakeCommand) = (0.0, true);
                    Combat.HostBattles(game);
                    TacticalBattle t = Assert.IsType<TacticalBattle>(game.Tactical);
                    Assert.Same(x, game.HostedBattle);
                    Assert.True(x.Battle);
                    Assert.Empty(trace);
                    // The tactical battle never steps the game generator.
                    Assert.Empty(gameDraws);
                    int tick = game.Clock.Tick;
                    // Host state waiting: no clock advance while the battle is not done.
                    game.Clock.Step(game);
                    Assert.Equal(tick, game.Clock.Tick);
                    Assert.Throws<InvalidOperationException>(() => SaveGame.Save(game, new MemoryStream()));
                    t.Abort();
                    BattleResult r = t.Result();
                    Assert.Equal([0, 0, 0, 0, 0, 0, 1], r.S);
                    Assert.False(r.Auto);
                    game.Clock.Step(game);
                    Assert.Null(game.Tactical);
                    Assert.Null(game.HostedBattle);
                }
                Assert.False(x.Battle);
                Assert.NotEmpty(trace);
                state = State(game, x);
                return trace;
            }
            finally { BattleEngine.Trace = null; }
        }
        List<(string, int, int)> auto = Run(false, out string autoState, out List<Fact>? autoFacts,
            out List<(string, int, int)>? autoDraws);
        List<(string, int, int)> tac = Run(true, out string tacState, out List<Fact>? tacFacts,
            out List<(string, int, int)>? tacDraws);
        Assert.Equal(auto, tac);
        Assert.Equal(autoState, tacState);
        Assert.Equal(autoFacts, tacFacts);
        // The battle's strategic consequences (autorouting) draw alike.
        Assert.Equal(autoDraws, tacDraws);
    }

    // Simulation core.

    /// <summary>
    /// Scripted C-rand draws: fire chance (0, 2) answers from <paramref name="fire"/> (then 1), others from
    /// <paramref name="rest"/> (then hi); every request logged.
    /// </summary>
    internal sealed class Script(IEnumerable<int> fire, IEnumerable<int> rest)
    {
        readonly Queue<int> _fire = new(fire);
        readonly Queue<int> _rest = new(rest);
        /// <summary>Every non-fire draw as range and result.</summary>
        public List<(int Lo, int Hi, int Result)> Log { get; } = [];
        /// <summary>Next scripted random value for the range; fire draws (0 to 2) come from their own queue.</summary>
        public int Draw(int lo, int hi)
        {
            int r = lo == 0 && hi == 2 ? (_fire.Count > 0 ? _fire.Dequeue() : 1) : _rest.Count > 0 ? _rest.Dequeue()
                : hi;
            if (!(lo == 0 && hi == 2))
            {
                Log.Add((lo, hi, r));
            }

            return r;
        }
    }

    /// <summary>
    /// A bare system with an Alliance and an Empire fleet of the given classes (Alliance first in the world list); both
    /// sides human.
    /// </summary>
    internal static (GameState Game, TacticalBattle Battle, List<TacticalUnit> Alliance,
        List<TacticalUnit> Empire) Scene(Script script, uint[] alliance, uint[] empire,
        Action<GameObject>? setup = null)
    {
        var game = new GameState(new GameSettings(Owner.Empire, 1, 0, 0, 12345), Definitions);
        var sectors = Definitions.Sectors.ToDictionary(r => r.Common.Index, r => new Sector(r));
        SystemRecord r0 = Definitions.Systems[0];
        var x = new StarSystem(r0, sectors[r0.SectorIndex]) { Explored = true };
        game.Systems.Add(x);
        Fleet a = x.Add(new Fleet(Refs.Fleet, Owner.Alliance, game.NextId()));
        foreach (uint t in alliance)
        { GameObject o = a.Add(new GameObject(t, Owner.Alliance, game.NextId())); setup?.Invoke(o); }
        Fleet e = x.Add(new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        foreach (uint t in empire)
        { GameObject o = e.Add(new GameObject(t, Owner.Empire, game.NextId())); setup?.Invoke(o); }
        var battle = new TacticalBattle(game, x, Owner.Alliance, script.Draw);
        battle.Computer[1] = false;
        return (game, battle, [.. battle.Units.Where(u => u.Side == 0)], [.. battle.Units.Where(u => u.Side == 1)]);
    }

    internal static void Place(TacticalUnit u, double x, double z) => u.Position = (x, 0, z);

    /// <summary>A task force of the units, its messages run at once (no turn latency).</summary>
    internal static TacticalGroup Tf(TacticalBattle b, params TacticalUnit[] units)
    {
        TacticalGroup g = b.CreateTaskForce(units);
        b.RunQueued();
        return g;
    }

    const double Base = 0.26666668f;
}
