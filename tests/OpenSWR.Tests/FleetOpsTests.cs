using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>
/// Fleet-op formulas: the need targets per task type, the troop need, and the attack, assault and bombard checks of the
/// strike walk.
/// </summary>
public class FleetOpsTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    static GameState? _game;
    static GameState Game => _game ??= NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);

    /// <summary>
    /// A theater with enemy fleet strengths 100 / 50 / 7 fighters, enemy system maxima 3 fighters / 20 fighter strength
    /// / 9 troops to take, an unguarded GenCore strength of 40 and one victory character.
    /// </summary>
    static AiSector Theater() => new(Game.Systems[0].Sector)
    {
        EnemyFirepower = 100,
        EnemyAntiFighterFirepower = 50,
        EnemyFleetFighters = 7,
        MaxEnemyFighters = 3,
        MaxEnemyFighterAntiFighterFirepower = 20,
        MaxEnemyTroopsToTake = 9,
        MinUnguardedGenCoreStrength = 40,
        VictoryCharacters = 1,
    };

    /// <summary>Runs the op's needs state once and returns its task (raised targets) and the op (counters).</summary>
    static (FleetTask Task, FleetOp Op) Needs(FleetTaskType type, Action<WorldModel>? model = null,
        Action<FleetTask>? preset = null, AiSector? theater = null)
    {
        var m = new WorldModel(Owner.Empire);
        model?.Invoke(m);
        var task = new FleetTask(type);
        preset?.Invoke(task);
        var op = new FleetOp(1) { Task = task, Theater = theater ?? Theater(), State = (int)FleetOpState.Needs };
        FleetOps.Produce(Game, m, op, Owner.Empire);
        return (task, op);
    }

    static (int Firepower, int AntiFighter, int Fighters, int Troops, int Bombardment) Targets(FleetTask t) =>
        (t.Firepower, t.AntiFighterFirepower, t.FighterCapacity, t.TroopCapacity, t.Bombardment);

    /// <summary>
    /// Type 1: enemy fleet strength x1.2, anti-fighter x1.2, fighters (system maximum + fleets) x1.2, GenCore
    /// strength x1.1 (integer: times 12 or 11, div 10); troop capacity, Death Stars and troops stored as 0.
    /// </summary>
    [GameFact]
    public void StrikeTargets()
    {
        (FleetTask t, FleetOp op) = Needs(FleetTaskType.Strike, preset: t => t.TroopCapacity = 5);
        Assert.Equal((120, 60, 12, 0, 44), Targets(t));
        Assert.Equal((0, 0, 0, 1), (t.DeathStars, t.Troops, t.Fighters, t.AntiFighters));
        // Each op counter loses its target.
        Assert.Equal((-120, -44), (op.Firepower, op.Bombardment));
    }

    /// <summary>The model's best buildable figures are floors where the formula has one.</summary>
    [GameFact]
    public void BestBuildableFloors()
    {
        static void Best(WorldModel m) => (m.BestArmedFirepower, m.BestAntiFighterFirepower, m.BestFighterCapacity,
            m.BestTroopCapacity, m.BestBombardment) = (1000, 1001, 1002, 1003, 1004);
        // Type 1 has no floor on fleet strength or fighters.
        Assert.Equal((120, 1001, 12, 0, 1004), Targets(Needs(FleetTaskType.Strike, Best).Task));
        Assert.Equal((1000, 1001, 1002, 0, 0), Targets(Needs(FleetTaskType.Scout, Best).Task));
        Assert.Equal((1000, 1001, 12, 0, 0), Targets(Needs(FleetTaskType.Reserve, Best).Task));
        // Type 4 without a site: troop capacity takes the fighter figure.
        Assert.Equal((1000, 1001, 1002, 1002, 0), Targets(Needs(FleetTaskType.Site, Best).Task));
        // Type 5: anti-fighter floor only with an enemy system without batteries.
        Assert.Equal((150, 75, 12, 1, 0), Targets(Needs(FleetTaskType.Defence, Best).Task));
        Assert.Equal((1000, 1001, 1002, 1003, 0), Targets(Needs(FleetTaskType.Assault, Best).Task));
    }

    /// <summary>
    /// Types 2 and 3: x1.5 and x1.2 figures; type 2's anti-fighter adds the enemy fighter strength maximum; neither
    /// writes bombardment.
    /// </summary>
    [GameFact]
    public void ScoutAndReserveTargets()
    {
        // 20 x 1.5 + 50 x 1.5 = 105, (3 + 7) x 1.5 = 15.
        Assert.Equal((150, 105, 15, 0, 7), Targets(Needs(FleetTaskType.Scout, preset: t => t.Bombardment = 7).Task));
        Assert.Equal((120, 60, 12, 0, 7), Targets(Needs(FleetTaskType.Reserve, preset: t => t.Bombardment = 7).Task));
    }

    /// <summary>
    /// Type 4: x1.5 fleet strengths, fighters x1.1; with an own Death Star and a victory character one Death Star;
    /// troops = the op's troop capacity.
    /// </summary>
    [GameFact]
    public void SiteTargets()
    {
        (FleetTask t, _) = Needs(FleetTaskType.Site, m => m.OwnDeathStar = true);
        Assert.Equal((150, 75, 11, 11, 0), Targets(t));
        Assert.Equal((1, 0), (t.DeathStars, t.Troops));
    }

    /// <summary>
    /// Type 5: x1.5 fleet strengths, fighters x1.2, troop capacity at least 1; with an enemy system without batteries
    /// the anti-fighter target is raised to the best buildable figure.
    /// </summary>
    [GameFact]
    public void DefenceTargets()
    {
        AiSector s = Theater();
        s.EnemyNoBatteries = true;
        (FleetTask t, _) = Needs(FleetTaskType.Defence, m => m.BestAntiFighterFirepower = 500, theater: s);
        Assert.Equal((150, 500, 12, 1, 0), Targets(t));
        Assert.Equal(0, t.DeathStars);
    }

    /// <summary>
    /// Type 6: x1.5 fleet strengths, anti-fighter plus the enemy fighter strength maximum, fighters x1.5, troop
    /// capacity the largest enemy troops to take.
    /// </summary>
    [GameFact]
    public void AssaultTargets() =>
        Assert.Equal((150, 105, 15, 9, 0), Targets(Needs(FleetTaskType.Assault).Task));

    /// <summary>
    /// Targets are raised, never lowered; the interdictor target is 1 when a Death Star shield is available.
    /// </summary>
    [GameFact]
    public void TargetsAreOnlyRaised()
    {
        (FleetTask t, _) = Needs(FleetTaskType.Assault, m => m.DeathStarShieldAvailable = true, t =>
            (t.Firepower, t.TroopCapacity) = (2000, 30));
        Assert.Equal((2000, 30, 1), (t.Firepower, t.TroopCapacity, t.Interdictors));
    }

    /// <summary>Without a theater no target is written.</summary>
    [GameFact]
    public void NoTheaterNoTargets()
    {
        var m = new WorldModel(Owner.Empire);
        var task = new FleetTask(FleetTaskType.Assault);
        var op = new FleetOp(1) { Task = task, State = (int)FleetOpState.Needs };
        FleetOps.Produce(Game, m, op, Owner.Empire);
        Assert.Equal((0, 0, 0, 0, 0), Targets(task));
    }

    /// <summary>
    /// Troop need: types 1-3 0; type 4 base unrest troops - base troops + the site's troops to take; type 5 base unrest
    /// troops - base troops - the theater's held systems + 10; type 6 the theater's enemy troops to take + base unrest
    /// troops - base troops; 0 when the base or the site / theater does not resolve.
    /// </summary>
    [GameFact]
    public void TroopNeed()
    {
        var m = new WorldModel(Owner.Empire);
        StarSystem baseSystem = Game.Systems[0], siteSystem = Game.Systems[1];
        m.Systems[baseSystem] = new AiSystem(baseSystem, m) { UnrestTroops = 8, Troops = 3 };
        m.Systems[siteSystem] = new AiSystem(siteSystem, m) { TroopsToTake = 2 };
        AiSector s = Theater();
        (s.Held, s.EnemyTroopsToTake) = (2, 6);
        int Need(FleetTaskType type, AiSector? theater, StarSystem? site = null, StarSystem? at = null) =>
            FleetOps.TroopNeed(m, new FleetOp(1)
            {
                Task = new FleetTask(type) { Site = site },
                Theater = theater,
                Base = at ?? baseSystem,
            });
        Assert.Equal(7, Need(FleetTaskType.Site, s, siteSystem));
        Assert.Equal(13, Need(FleetTaskType.Defence, s));
        Assert.Equal(11, Need(FleetTaskType.Assault, s));
        Assert.Equal(0, Need(FleetTaskType.Strike, s));
        Assert.Equal(0, Need(FleetTaskType.Scout, s));
        Assert.Equal(0, Need(FleetTaskType.Reserve, s));
        Assert.Equal(0, Need(FleetTaskType.Site, s));
        Assert.Equal(0, Need(FleetTaskType.Defence, null));
        Assert.Equal(0, Need(FleetTaskType.Assault, s, at: Game.Systems[2]));
    }

    /// <summary>One claimed fleet at its target system; runs the strike walk for it.</summary>
    static (Command? Command, AiFleet Fleet) Strike(Action<AiFleet> fleet, Action<AiSystem> system)
    {
        var m = new WorldModel(Owner.Empire);
        StarSystem at = Game.Systems[0];
        var s = new AiSystem(at, m);
        system(s);
        m.Systems[at] = s;
        var f = new AiFleet(Game.Systems.SelectMany(x => x.Contents.OfType<Fleet>()).First())
        {
            Location = at,
            Target = at
        };
        fleet(f);
        m.FleetsById[f.Fleet.Ref] = f;
        var op = new FleetOp(1);
        op.Fleets.Add(f);
        (Command? c, _) = FleetOps.Strike(m, op, new FleetTask(FleetTaskType.Strike), Owner.Empire);
        return (c, f);
    }

    /// <summary>The attack check at the target, seen as the attack claim kept (pass) or dropped (fail).</summary>
    static bool Attack(Action<AiFleet> fleet, Action<AiSystem> system) => Strike(f =>
    { f.AttackClaim = true; fleet(f); }, system).Fleet.AttackClaim;

    static void EnemyFleet(AiSystem s, int armed, int anti = 0, int fighters = 0) =>
        (s.EnemyFleet, s.EnemyFirepower, s.EnemyAntiFighterFirepower, s.EnemyFleetFighters) =
        (true, armed, anti, fighters);

    /// <summary>
    /// Attack check: enemy strength A (enemy fleets' figure only with an enemy fleet there, the system's fighter figure
    /// only at an enemy system) must be positive, and A x12 div 10 below the fleet's strength.
    /// </summary>
    [GameFact]
    public void AttackNeedsTheStrengthMargin()
    {
        Assert.False(Attack(f => f.Firepower = 1000, s => s.EnemyFirepower = 100));
        Assert.True(Attack(f => f.Firepower = 121, s => EnemyFleet(s, 100)));
        Assert.False(Attack(f => f.Firepower = 120, s => EnemyFleet(s, 100)));
        // 9 x 12 div 10 = 10.
        Assert.True(Attack(f => f.Firepower = 11, s => EnemyFleet(s, 9)));
        Assert.False(Attack(f => f.Firepower = 10, s => EnemyFleet(s, 9)));
        // The enemy system's own fighters add to A.
        Assert.False(Attack(f => f.Firepower = 121, s =>
        { EnemyFleet(s, 100); (s.Enemy, s.FighterFirepower) = (true, 1); }));
        Assert.True(Attack(f => f.Firepower = 13, s => (s.Enemy, s.FighterFirepower) = (true, 10)));
    }

    /// <summary>
    /// With enemy fighters there: the fleet's anti-fighter strength must be above the enemy's; then an anti-fighter
    /// ship passes, else the usable fighters must be at least the enemy fighters (more than, with a Death Star on
    /// either side).
    /// </summary>
    [GameFact]
    public void AttackAgainstFighters()
    {
        static void Enemy(AiSystem s) => EnemyFleet(s, 100, 50, 5);
        static Action<AiFleet> Fleet(int anti, int antiShips, int fighters, bool deathStar = false) => f =>
            (f.Firepower, f.AntiFighterFirepower, f.AntiFighter, f.UsableFighters, f.DeathStar) =
            (1000, anti, antiShips, fighters, deathStar);
        Assert.False(Attack(Fleet(50, 1, 10), Enemy));
        Assert.True(Attack(Fleet(51, 1, 0), Enemy));
        Assert.True(Attack(Fleet(51, 0, 5), Enemy));
        Assert.False(Attack(Fleet(51, 0, 4), Enemy));
        Assert.False(Attack(Fleet(51, 1, 5, deathStar: true), Enemy));
        Assert.True(Attack(Fleet(51, 0, 6, deathStar: true), Enemy));
        Assert.False(Attack(Fleet(51, 1, 5), s => { Enemy(s); s.EnemyDeathStar = true; }));
    }

    /// <summary>
    /// Assault check at the target: not own, not marked for its GenCores, owned or populated, and usable troops at
    /// least the troops to take.
    /// </summary>
    [GameFact]
    public void AssaultCheck()
    {
        static CommandType? Assault(int troops, Action<AiSystem> system) => Strike(f =>
            (f.AssaultClaim, f.UsableTroops) = (true, troops), s =>
            { (s.OwnedOrPopulated, s.TroopsToTake) = (true, 3); system(s); }).Command?.Type;
        Assert.Equal(CommandType.Assault, Assault(3, _ => { }));
        Assert.Null(Assault(2, _ => { }));
        Assert.Null(Assault(3, s => s.Own = true));
        Assert.Null(Assault(3, s => s.ManyGenCores = true));
        Assert.Null(Assault(3, s => s.OwnedOrPopulated = false));
    }

    /// <summary>
    /// Bombard check: an enemy system in a sector, bombardment strictly above its GenCore strength, no batteries. With
    /// h = (held - enemy systems + 1) div 2 and t = GenCores + usable troops: h below 1 gives the second bombard
    /// variant when the system has usable troops or producer maintenance; else t above h with usable troops gives
    /// Bombard.
    /// </summary>
    [GameFact]
    public void BombardCheck()
    {
        static CommandType? Bombard(int held, int enemies, Action<AiSystem> system, int bombardment = 11) =>
            Strike(f => (f.BombardClaim, f.Bombardment) = (true, bombardment), s =>
            {
                s.Sector = new AiSector(s.System.Sector) { Held = held, EnemySystems = enemies };
                (s.Enemy, s.GenCoreStrength) = (true, 10);
                system(s);
            }).Command?.Type;
        // h = (5 - 2 + 1) div 2 = 2.
        Assert.Equal(CommandType.Bombard, Bombard(5, 2, s => (s.GenCores, s.UsableTroops) = (1, 2)));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops) = (1, 1)));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops) = (5, 0)));
        // h = (1 - 1 + 1) div 2 = 0.
        Assert.Equal(CommandType.BombardVariant2, Bombard(1, 1, s => s.UsableTroops = 1));
        Assert.Equal(CommandType.BombardVariant2, Bombard(1, 1, s => s.ProducerMaintenance = 1));
        Assert.Null(Bombard(1, 1, _ => { }));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops) = (1, 2), bombardment: 10));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops, s.Batteries) = (1, 2, 1)));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops, s.Enemy) = (1, 2, false)));
        Assert.Null(Bombard(5, 2, s => (s.GenCores, s.UsableTroops, s.Sector) = (1, 2, null)));
    }
}
