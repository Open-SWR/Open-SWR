namespace OpenSWR.Sim;

/// <summary>
/// Battle record per fighter squadron: F[6] squadrons left (absolute); the carrier when F[5] != 0 (SdRef of F[4]'s C
/// record), else null.
/// </summary>
public readonly record struct FighterResult(int Left, GameObject? Carrier);

/// <summary>
/// Battle record per capital ship [20, 24): trunc(C[4]) hull left, C[5] SpeedCH, C[6] ShieldRechargeRateCH, C[7]
/// hyperdrive hits, C[8] TractorBeamPowerCH, C[9] WeaponRechargeRateCH.
/// </summary>
public readonly record struct ShipResult(int Hull, int Speed, int Shield, int Hyperdrive, int Tractor, int Weapon);

/// <summary>Battle record per Death-Star class ship [24, 28): trunc(D[3]) hull left, D[2] != 0 alive.</summary>
public readonly record struct DeathStarResult(int Hull, bool Alive);

/// <summary>
/// Event-log report of one hosted battle: day, system, BattleWon, the sides that took part, units lost per side, the
/// units at the start (UI and measurement only).
/// </summary>
public sealed record BattleReport(int Day, StarSystem System, Owner Won, Owner[] Sides, int AllianceLost,
    int EmpireLost, IReadOnlyList<GameObject>? Units = null);

/// <summary>
/// One attacking fleet of a strike at the fleet-flag clear (fleet Bombard and fleet Assault notifications with 0): its
/// live sides (per side, 1 Alliance, 2 Empire), its capital ships and their contents (walk mode 1, Inferred: Existing).
/// </summary>
public sealed record StrikeFleet(Fleet Fleet, SideSet Live, List<GameObject> Ships, List<GameObject> Aboard);

/// <summary>
/// Per-strike record (UI only, not saved): stands in for the system's pulse view fields, fleet Bombard and fleet
/// Assault notifications and the Destroyed view fields of one event run. Defender = the system owner at the start; live
/// sides (Alliance, Empire) of the system at the start and at the end; Contents = the system's direct Usable contents
/// at the end (walk mode 1 = Usable); Destroyed = every object destroyed in the run with the live sides of its views at
/// the destroy (the view Destroyed goes to the views live then) and its Completed flag, plus one entry per side whose
/// once-Created frozen view posts its view Destroyed at the final move's staging pass (same group;
/// <see cref="Combat.StrikeStaged"/>, view's Completed).
/// </summary>
public sealed record StrikeReport(int Day, StarSystem System, bool Assault, Owner Attacker, Owner Defender,
SideSet StartLive, SideSet EndLive,
    List<StrikeFleet> Fleets, List<GameObject> Contents,
        List<(GameObject Unit, SideSet Live, bool Completed)> Destroyed);

/// <summary>
/// Per-assault measurement record (not saved, no draw): troops aboard at the start, defenders at the start, attackers
/// shot down by the defence fire, then per ground duel the sums of the attacker's attack, the defender's defence and
/// both commanders' leadership (each already divided as the duel rule divides it), the defenders killed and the
/// attackers killed, whether troops landed, and whether an attacking fleet carried a general at the start.
/// </summary>
public sealed record AssaultDetail(int Day, StarSystem System, Owner Attacker, int Troops, int Defenders, int ShotDown,
int Duels,
    int AttackSum, int DefenceSum, int LeadAttackerSum, int LeadDefenderSum, int Kills, int Deaths, bool Landed,
        bool AttackerGeneral);

/// <summary>
/// The engine's result of one space battle: the automatic flag, the side summary S (seven words, as the game log keeps
/// them; read through the named properties, two words unread) and the per-unit records keyed by unit; from the
/// automatic engine, the tactical battle or a replay. The loss records L1 / L2 are derived by the sim
/// (<see cref="Combat.RecordLoss"/>).
/// </summary>
public sealed record BattleResult(bool Auto, int[] S, IReadOnlyDictionary<GameObject, FighterResult> Fighters,
    IReadOnlyDictionary<GameObject, ShipResult> Ships, IReadOnlyDictionary<GameObject, DeathStarResult> DeathStars)
{
    /// <summary>The Alliance side withdrew.</summary>
    public bool AllianceWithdrew => S[0] != 0;
    /// <summary>The Alliance side won.</summary>
    public bool AllianceWon => S[1] != 0;
    /// <summary>The Empire side withdrew.</summary>
    public bool EmpireWithdrew => S[2] != 0;
    /// <summary>The Empire side won.</summary>
    public bool EmpireWon => S[3] != 0;
    /// <summary>The player asked for the immediate result of a commanded battle.</summary>
    public bool ImmediateResult => S[6] != 0;
}

/// <summary>
/// Planetary assault, bombardment, the space battle flow (start, recorded result, end, post-battle wave), the Blockade
/// hook, timer BlockadeSupport and WithdrawPercent.
/// Not modelled: manager 250's battle hook and its notification (no sim effect).
/// </summary>
public static partial class Combat
{
    // Strike record (UI only, no draw).

    internal static SideSet LiveSides(GameObject o) => new(Knowledge.IsLive(o, Owner.Alliance),
        Knowledge.IsLive(o, Owner.Empire));

    /// <summary>
    /// Start of a strike: the pre-run state the record needs (null without <see cref="GameState.StrikeTrace"/>).
    /// </summary>
    static Func<StrikeReport>? StrikeStart(GameState game, StarSystem s, bool assault, Owner attacker,
        List<Fleet> fleets)
    {
        if (game.StrikeTrace is null)
        {
            return null;
        }

        (Owner defender, SideSet start) = (s.Owner, LiveSides(s));
        List<(GameObject Unit, SideSet Live, bool Completed)> destroyed = game.StrikeDestroys = [];
        return () =>
        {
            game.StrikeDestroys = null;
            // The end pulses: mode-1 walks (Usable content views) of the fleets' capital ships, their
            // contents and the system's direct contents.
            return new StrikeReport(game.Day, s, assault, attacker, defender, start, LiveSides(s),
                [.. fleets.Select(f =>
                {
                    var ships = f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).ToList();
                    return new StrikeFleet(f, LiveSides(f), ships,
                        [.. ships.SelectMany(x => x.Contents.Where(y => y.Usable))]);
                })],
                [.. s.Contents.Where(x => x.Usable)], destroyed);
        };
    }

    /// <summary>
    /// Staging-pass view Destroyed of side s's once-Created frozen view of x: kind 4 under the strike's context,
    /// so it joins the strike group and x goes to L80 / L88 by the view's Completed.
    /// shortcut: the strike is matched by day (the latest strike of the day that destroyed x), not by the run's
    /// context: a locked unit whose final move runs in a later run of that day (its lock notification unlocks it) still
    /// joins it, where the original opens a group of its own (and a report already built into messages misses the
    /// entry); upgrade with a carried run context when a recording shows such a unit in a strike group of its own (open
    /// question: not settled yet).
    /// </summary>
    internal static void StrikeStaged(GameState game, GameObject x, Owner side, bool completed)
    {
        if (side is not (Owner.Alliance or Owner.Empire)
            || game.StrikeTrace?.LastOrDefault(r => r.Day == game.Day
                && r.Destroyed.Any(d => d.Unit == x)) is not { } report
            || report.Destroyed.Any(d => d.Unit == x && d.Live[side]))
        {
            return;
        }

        report.Destroyed.Add((x, SideSet.Only(side), completed));
    }

    static bool In(GameObject o, uint lo, uint hi) => Family.Of(o.Type) >= lo && Family.Of(o.Type) < hi;
    static bool Fighter(GameObject o) => In(o, Families.Fighter, Families.Headquarters);
    static int Sd(GameState game, GameObject o, SdField field) => game.Definitions.Resolve(o.Type)!.Get(field);

    /// <summary>opp(x): 1 gives 2, 2 gives 1, 3 gives 3, 0 gives 1 (x = 3 ? 3 : 2 - (x != 1)).</summary>
    internal static Owner Opp(Owner x) => x == Owner.Neutral ? Owner.Neutral : x == Owner.Alliance ? Owner.Empire
        : Owner.Alliance;

    /// <summary>
    /// Commander of a unit kind (1 commander, 2 admiral, 3 general; CommandKind): through a fleet the first character
    /// aboard its capital ships (fleet owner, Existing, ships in key order); else the first character directly in the
    /// system owned by the system's owner (Existing, key order).
    /// </summary>
    internal static Character? Commander(Fleet? fleet, StarSystem x, int kind) => (fleet is not null
        ? fleet.Contents.Where(s => Family.IsCapitalShip(s.Type)).SelectMany(s => s.Contents.OfType<Character>())
            .Where(c => c.Owner == fleet.Owner)
        : x.Contents.OfType<Character>().Where(c => c.Owner == x.Owner))
            .FirstOrDefault(c => c.Existing && c.CommandKind == kind);

    /// <summary>EnhancedLeadership of a commander; 0 without one.</summary>
    static int Lead(GameState game, Character? c) => c is null ? 0 : Missions.Enhanced(game, c, SkillIndex.Leadership);

    // Fleet flags.

    /// <summary>
    /// Fleet Blockade recompute: every Existing fleet in the system gets the system's value if Usable, else false.
    /// </summary>
    internal static void SetFleetBlockade(StarSystem s, bool value)
    {
        foreach (Fleet? f in s.Contents.OfType<Fleet>().Where(f => f.Existing))
        {
            f.Blockade = value && f.Usable;
        }
    }

    /// <summary>Fleet Battle recompute, as <see cref="SetFleetBlockade"/>.</summary>
    internal static void SetFleetBattle(StarSystem s, bool value)
    {
        foreach (Fleet? f in s.Contents.OfType<Fleet>().Where(f => f.Existing))
        {
            f.Battle = value && f.Usable;
        }
    }

    // Validation of the Assault command and the bombard commands.

    /// <summary>
    /// Assault fleet check (called by the Assault command; its event code has no name), after the generic object check:
    /// the Existing capital ships (key order) are walked until one is Completed and not Enroute; otherwise the last one
    /// examined gives (NotCompleted) not Completed / (Enroute) Enroute, none at all (NoShips); then the fleet's
    /// Blockade flag clear gives (NoBlockade). A non-fleet target: the fleet resolver returns 0 gives (WrongClass) by
    /// the return-0 rule.
    /// </summary>
    internal static OrderResult AssaultFleetCheck(GameObject t)
    {
        if (t is not Fleet f)
        {
            return Refusal.WrongClass;
        }

        OrderResult result = ShipCheck(f);
        return !result.Success ? result : f.Blockade ? OrderResult.Ok : Refusal.NoBlockade;
    }

    /// <summary>
    /// Fleet ship check (part of the assault fleet check, bombard fleets without the Blockade test): the Existing
    /// capital ships (key order) until one is Completed and not Enroute; else the last one's (NotCompleted) /
    /// (Enroute), none (NoShips).
    /// </summary>
    internal static OrderResult ShipCheck(GameObject f)
    {
        OrderResult result = Refusal.NoShips;
        foreach (GameObject? ship in f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing))
        {
            if (ship.Completed && !ship.Enroute)
            {
                return OrderResult.Ok;
            }

            result = ship.Completed ? Refusal.Enroute : Refusal.NotCompleted;
        }
        return result;
    }

    /// <summary>
    /// Assault pre-check (after the base pre-check): among the targets the fleets that are not Destroyed, Usable and
    /// have the fleet Blockade flag; none gives (NoBlockade); no Usable troop (Inferred) aboard their Usable capital
    /// ships gives (NoTroops). The second list is not part of the command model.
    /// </summary>
    internal static OrderResult AssaultPreCheck(IEnumerable<GameObject> targets)
    {
        var fleets = targets.OfType<Fleet>().Where(f => !f.Destroyed && f.Usable && f.Blockade).ToList();
        if (fleets.Count == 0)
        {
            return Refusal.NoBlockade;
        }

        return fleets.SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
            .Any(ship => ship.Contents.Any(x => Family.IsTroop(x.Type) && x.Usable)) ? OrderResult.Ok
                : Refusal.NoTroops;
    }

    /// <summary>
    /// Bombardment command check, after the base validation: the targets in list order are scanned for a Usable fleet
    /// with fleetBombard &gt; 0 (BombardDestroy: also holding a Usable Death-Star class ship [24, 28)); the first one
    /// passes. None: (NoBombardStrength) if the last fleet examined had fleetBombard = 0 or none was examined, else
    /// (BombardDestroy) (NoDeathStar).
    /// </summary>
    internal static OrderResult BombardCheck(GameState game, Command c, IEnumerable<GameObject> targets)
    {
        OrderResult result = Refusal.NoBombardStrength;
        foreach (Fleet f in targets.OfType<Fleet>())
        {
            int b = FleetBombard(game, f);
            if (f.Usable && b > 0
                && (c.Type != CommandType.BombardDestroy
                    || f.Contents.Any(x => In(x, Families.DeathStar, Families.Fighter) && x.Usable)))
            {
                return OrderResult.Ok;
            }

            result = b == 0 || c.Type != CommandType.BombardDestroy ? Refusal.NoBombardStrength : Refusal.NoDeathStar;
        }
        return result;
    }

    /// <summary>
    /// System checks: the ArgRef resolves (Missing) and is not Destroyed (NoDestination); bombardment needs nothing
    /// else; assault also Blockade (SystemNotBlockaded) and fewer than G BombardShieldCount Usable planetary shields
    /// (family 36, any owner) (ShieldsBlockBombard).
    /// </summary>
    internal static OrderResult SystemCheck(GameState game, Command c)
    {
        if (c.ArgRef is not StarSystem s)
        {
            return Refusal.Missing;
        }

        if (s.Destroyed)
        {
            return Refusal.NoDestination;
        }

        if (c.Type != CommandType.Assault)
        {
            return OrderResult.Ok;
        }

        return !s.Blockade ? Refusal.SystemNotBlockaded
            : s.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable)
                >= game.Rules.BombardShieldCount ? Refusal.ShieldsBlockBombard : OrderResult.Ok;
    }
}

