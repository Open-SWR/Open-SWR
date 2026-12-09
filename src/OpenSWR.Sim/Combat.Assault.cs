using OpenSWR.Sim.Ai;
using static OpenSWR.Sim.GameMath;

namespace OpenSWR.Sim;

/// <summary>Combat part: planetary assault and unit damage.</summary>
public static partial class Combat
{
    // Planetary assault.

    /// <summary>
    /// Assault resolver event: attacker = owner of the first Usable fleet (key order) with the Assault flag.
    /// Steps: count; defence fire; ground duels; collateral damage; landing of up to 6; clear the fleets' Assault
    /// flags. The system Assault flag is set and cleared within the run: only its assault flag notification (0 gives 1)
    /// is posted (Jedi-training abort 10).
    /// </summary>
    public static void Assault(GameState game, StarSystem s)
    {
        if (s.Contents.OfType<Fleet>().FirstOrDefault(f => f.Usable && f.Assault) is not { } first)
        {
            return;
        }

        Objects.Notify(game, g => Jedi.Abort(g, s, MissionCompletion.SystemAssaulted));
        Owner att = first.Owner;
        foreach (HumanController? human in game.Controllers.Values.OfType<Ai.HumanController>()
            .Where(c => c.Side == att || c.Side == s.Owner))
        {
            // openswr deviation: the invasion alert (Ai.HumanController.AssaultAlarms).
            human.AssaultAlarms++;
        }

        Func<StrikeReport>? record = StrikeStart(game, s, true, att,
            [.. s.Contents.OfType<Fleet>().Where(f => f.Owner == att && f.Assault)]);
        RuleSettings g = game.Rules;
        // Usable assaulting fleets of the attacker gives their Usable capital ships gives Usable troops aboard (all
        // side att).
        List<(GameObject Troop, Fleet Fleet)> Attackers() =>
            [.. from f in s.Contents.OfType<Fleet>() where f.Usable && f.Owner == att && f.Assault
                from ship in f.Contents where Family.IsCapitalShip(ship.Type) && ship.Usable && ship.Owner == att
                from t in ship.Contents where Family.IsTroop(t.Type) && t.Usable && t.Owner == att
                select (t, f)];
        // Usable troops directly in the system owned by the system's owner.
        List<GameObject> Defenders() => [.. s.Contents.Where(t => Family.IsTroop(t.Type) && t.Usable
            && t.Owner == s.Owner)];
        int a0 = Attackers().Count;
        int d0 = Defenders().Count;
        int a = a0;
        int d = d0;
        int e = 0;
        // Measurement only.
        int shotDown = 0;
        int attackSum = 0;
        int defenceSum = 0;
        int leadA = 0;
        int leadD = 0;
        int kills = 0;
        int deaths = 0;
        // Measurement only.
        bool attackerGeneral = game.AssaultTrace is not null
            && Attackers().Any(x => Commander(x.Fleet, s, 3) is not null);

        // 2. defence fire: every Usable defence facility [34, 40), any owner, key order.
        foreach (GameObject? f in s.Contents.Where(x => In(x, Families.IonCannon, Families.Shipyard) && x.Usable)
            .ToList())
        {
            if (!game.Random.Chance(Sd(game, f, SdField.DefenseAttackStrength) / g.AssaultFireDivisor,
                DrawSite.AssaultFire))
            {
                continue;
            }

            int i = game.Random.Roll(a0 - 1, DrawSite.AssaultPick);
            List<(GameObject Troop, Fleet Fleet)> walk = Attackers();
            if (i < 0 || i >= walk.Count)
            {
                continue;
            }

            Objects.Destroy(game, walk[i].Troop, DestroyedReason.Assault);
            shotDown++;
            if (--a == 0)
            {
                break;
            }
        }

        // 3. ground combat: one pass, each attacker troop duels at most once.
        if (a > 0 && d > 0)
        {
            foreach ((GameObject? t, Fleet? f) in Attackers())
            {
                int r = game.Random.Roll(d0 - 1, DrawSite.DuelPick);
                if (r >= d)
                {
                    continue;
                }

                GameObject opponent = Defenders()[r];
                e++;
                int attack = Sd(game, t, SdField.TroopAttackStrength),
                    defense = Sd(game, opponent, SdField.TroopDefenseStrength);
                int la = Lead(game, Commander(f, s, 3));
                int ld = Lead(game, Commander(null, s, 3));
                int v = Duel(game, game.Random.Roll(g.DuelRoll, DrawSite.Duel), attack, la, defense, ld);
                if (game.AssaultTrace is not null)
                {
                    (attackSum, defenceSum, leadA, leadD) = (attackSum + attack, defenceSum + defense,
                        leadA + la / g.DuelLeadershipDivisor, leadD + ld / g.DuelLeadershipDivisor);
                }

                if (v > 0)
                { Objects.Destroy(game, opponent, DestroyedReason.Assault); d--; kills++; }
                else if (v < 0)
                { Objects.Destroy(game, t, DestroyedReason.Assault); a--; deaths++; }
                if (a == 0 || d == 0)
                {
                    break;
                }
            }
        }

        // 4. collateral damage.
        int n = 0;
        for (int i = 0; i < e; i++)
        {
            if (game.Random.Chance(g.CollateralDamageChance, DrawSite.Collateral))
            {
                n++;
            }
        }

        for (; n > 0; n--)
        {
            if (!Collateral(game, s))
            {
                break;
            }
        }

        // 5. landing: the first L troops of the attacker walk, L = ceildiv(G GarrisonSupportThreshold - 0, -G
        // GarrisonSupportPerTroop).
        if (a > 0 && d == 0)
        {
            foreach ((GameObject? t, Fleet _) in Attackers()
                .Take(CeilDiv(g.GarrisonSupportThreshold, -g.GarrisonSupportPerTroop)))
            {
                Objects.SetParent(game, t, s);
            }
        }

        // 6. clear: every fleet of the attacker in the system (mode 4).
        foreach (Fleet? f in s.Contents.OfType<Fleet>().Where(f => f.Owner == att))
        {
            f.Assault = false;
        }

        if (record is not null)
        {
            game.StrikeTrace!.Add(record());
        }

        game.AssaultTrace?.Add(new(game.Day, s, att, a0, d0, shotDown, e, attackSum, defenceSum, leadA, leadD, kills,
            deaths, a > 0 && d == 0, attackerGeneral));
    }

    /// <summary>
    /// Duel for the drawn r = roll(G DuelRoll): v = r + (Attack + leadA div G DuelLeadershipDivisor) - (Defense + leadD
    /// div G DuelLeadershipDivisor); returns 1 if v >= G DuelDefenderLoss (the defender dies), -1 if v &lt;= G
    /// DuelAttackerLoss (the attacker dies), else 0. Shipped G: 10 / 30 / 6 / 4.
    /// </summary>
    public static int Duel(GameState game, int r, int attack, int leadAttacker, int defense, int leadDefender)
    {
        RuleSettings g = game.Rules;
        int v = r + (attack + leadAttacker / g.DuelLeadershipDivisor)
            - (defense + leadDefender / g.DuelLeadershipDivisor);
        return v >= g.DuelDefenderLoss ? 1 : v <= g.DuelAttackerLoss ? -1 : 0;
    }

    /// <summary>
    /// One collateral pick: F = Usable facilities [32, 48), H = Usable headquarters [32, 34) (any owner);
    /// t = (F - H) + (Energy != 0) + (RawMaterial != 0); t = 0 gives false (stop); r = roll(t - 1): r &lt; F - H gives
    /// the r-th facility (key order, first headquarters skipped) gets DestroyedReason Assault; r = F - H gives Energy -
    /// 1 if != 0, else RawMaterial - 1; r &gt; F - H gives RawMaterial - 1 (setters with their hooks).
    /// </summary>
    public static bool Collateral(GameState game, StarSystem s)
    {
        var facilities = s.Contents.Where(x => Family.IsFacility(x.Type) && x.Usable).ToList();
        int fh = facilities.Count - facilities.Count(x => In(x, Families.Headquarters, Families.IonCannon));
        int t = fh + (s.Energy != 0 ? 1 : 0) + (s.RawMaterials != 0 ? 1 : 0);
        if (t == 0)
        {
            return false;
        }

        int r = game.Random.Roll(t - 1, DrawSite.CollateralPick);
        if (r < fh)
        {
            if (facilities.FirstOrDefault(x => In(x, Families.Headquarters, Families.IonCannon)) is { } hq)
            {
                facilities.Remove(hq);
            }

            Objects.Destroy(game, facilities[r], DestroyedReason.Assault);
        }
        else if (r == fh && s.Energy != 0)
        {
            Systems.SetEnergy(game, s, s.Energy - 1);
        }
        else
        {
            Systems.SetRawMaterials(game, s, s.RawMaterials - 1);
        }

        return true;
    }

    // Unit damage.

    static int Hull(GameState game, GameObject ship) => Sd(game, ship, SdField.Hull);
    static int SquadSize(GameState game, GameObject fighter) => Sd(game, fighter, SdField.SquadronSize);

    /// <summary>Hull damage: HullDamage := min(Hull, HullDamage + x); reaching Hull gives DestroyedReason.</summary>
    internal static void DamageHull(GameState game, GameObject ship, int x, DestroyedReason reason)
    {
        int hull = Hull(game, ship);
        int old = ship.HullDamage;
        Repair.SetHullDamage(game, ship, Math.Min(hull, old + x));
        if (ship.HullDamage != old && ship.HullDamage == hull)
        {
            Objects.Destroy(game, ship, reason);
        }
    }

    /// <summary>
    /// Squadron damage: SquadSizeDamage := min(SquadSize, damage + x); reaching SquadSize gives DestroyedReason.
    /// </summary>
    static void DamageSquadron(GameState game, GameObject fighter, int x, DestroyedReason reason)
    {
        int size = SquadSize(game, fighter);
        int old = fighter.SquadSizeDamage;
        Repair.SetSquadSizeDamage(game, fighter, Math.Min(size, old + x));
        if (fighter.SquadSizeDamage != old && fighter.SquadSizeDamage == size)
        {
            Objects.Destroy(game, fighter, reason);
        }
    }

    /// <summary>
    /// Maximum of a hyperdrive modifier (k = 4 primary, 5 backup): 1 if the ship has that hyperdrive (Hyperdrive for
    /// primary, HyperdriveIfDamaged for backup), else 0.
    /// </summary>
    internal static int HyperdriveMax(GameState game, GameObject ship, CriticalSlot k) => Sd(game, ship,
        k == CriticalSlot.PrimaryHyperdrive ? SdField.Hyperdrive : SdField.HyperdriveIfDamaged) != 0 ? 1 : 0;

    /// <summary>
    /// Critical-hit kinds, the CSCRHTTB table values: no hit, a hit on one of the four rate counters, a hyperdrive hit,
    /// and the ship destroyed.
    /// </summary>
    const int NoCriticalHit = 1, ShieldHit = 2, WeaponHit = 3, TractorHit = 4, SpeedHit = 5, HyperdriveHit = 6,
        DestroyingHit = 7;

    /// <summary>
    /// Critical-hit roll after a hull loss x: h = Hull - HullDamage; h &lt;= 0 gives kind 7; x = 0 gives kind 1 (no
    /// draw); else v = roll(G CriticalHitRoll) + (100*x) div (h + x), v >= G CriticalHitThreshold gives kind =
    /// T(CSCRHTTB, roll(G CriticalKindRoll)) (missing gives none), else kind 1. Kinds: 2-5 Shield / Weapon / Tractor /
    /// Speed CH + 1 below G CriticalDamageLimit; 6 primary hyperdrive modifier + 1 below its maximum, else backup; 7
    /// destroyed (DestroyedReason Bombardment).
    /// </summary>
    internal static void CriticalHit(GameState game, GameObject ship, int x)
    {
        RuleSettings g = game.Rules;
        int h = Hull(game, ship) - ship.HullDamage;
        int? kind = h <= 0 ? DestroyingHit : x == 0 ? NoCriticalHit
            : game.Random.Roll(g.CriticalHitRoll, DrawSite.CriticalHit) + 100 * x / (h + x) >= g.CriticalHitThreshold
                ? Missions.Table(game, "CSCRHTTB", game.Random.Roll(g.CriticalKindRoll, DrawSite.CriticalKind))
                : NoCriticalHit;
        switch (kind)
        {
            case ShieldHit or WeaponHit or TractorHit or SpeedHit:
                CriticalSlot slot = kind switch
                {
                    ShieldHit => CriticalSlot.ShieldRecharge,
                    WeaponHit => CriticalSlot.WeaponRecharge,
                    TractorHit => CriticalSlot.TractorBeam,
                    _ => CriticalSlot.Speed,
                };
                if (ship.Critical(slot) < g.CriticalDamageLimit)
                {
                    Repair.SetCritical(game, ship, slot, ship.Critical(slot) + 1);
                }

                break;
            case HyperdriveHit:
                if (ship.Critical(CriticalSlot.PrimaryHyperdrive)
                    < HyperdriveMax(game, ship, CriticalSlot.PrimaryHyperdrive))
                {
                    Repair.SetCritical(game, ship, CriticalSlot.PrimaryHyperdrive,
                        ship.Critical(CriticalSlot.PrimaryHyperdrive) + 1);
                }
                else if (ship.Critical(CriticalSlot.BackupHyperdrive)
                    < HyperdriveMax(game, ship, CriticalSlot.BackupHyperdrive))
                {
                    Repair.SetCritical(game, ship, CriticalSlot.BackupHyperdrive,
                        ship.Critical(CriticalSlot.BackupHyperdrive) + 1);
                }

                break;
            case DestroyingHit:
                if (!ship.Destroyed)
                {
                    Objects.Destroy(game, ship, DestroyedReason.Bombardment);
                }

                break;
        }
    }
}
