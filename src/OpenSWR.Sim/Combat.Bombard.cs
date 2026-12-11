namespace OpenSWR.Sim;

/// <summary>Combat part: bombardment, Blockade and WithdrawPercent.</summary>
public static partial class Combat
{
    // Bombardment.

    /// <summary>
    /// Capital ship bombardment: B - (B * HullDamage) div Hull, B = SD Bombardment, Hull = SD Hull; 0 while the
    /// ion accumulator is nonzero.
    /// </summary>
    internal static int ShipBombard(GameState game, GameObject ship)
    {
        int b = Sd(game, ship, SdField.Bombardment);
        return ship.IonAccumulator != 0 ? 0 : b - b * ship.HullDamage / Hull(game, ship);
    }

    /// <summary>
    /// Fighter bombardment: b - (b * SquadSizeDamage) div SquadSize, b = FIGHTSD 164, SquadSize = 160.
    /// </summary>
    internal static int FighterBombard(GameState game, GameObject fighter)
    {
        int b = Sd(game, fighter, SdField.FighterBombardment);
        return b - b * fighter.SquadSizeDamage / SquadSize(game, fighter);
    }

    /// <summary>
    /// fleetBombard: sum over its Usable capital ships (key order) of the ship's value plus its Usable fighters'
    /// values.
    /// </summary>
    internal static int FleetBombard(GameState game, Fleet f) =>
        f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
            .Sum(x => ShipBombard(game, x) + x.Contents.Where(y => Fighter(y) && y.Usable)
                .Sum(y => FighterBombard(game, y)));

    /// <summary>Shots: max(0, B - Sh).</summary>
    public static int Shots(int bombard, int shields) => Math.Max(0, bombard - shields);

    /// <summary>Hit test: hit iff defense &lt; between(G BombardHitMin, G BombardHitMax).</summary>
    public static bool Hits(GameState game, int defense) =>
        defense < game.Random.Between(game.Rules.BombardHitMin, game.Rules.BombardHitMax, DrawSite.BombardHit);

    /// <summary>Defence fire order: ion cannons first, then planetary batteries.</summary>
    static readonly uint[] DefenceFamilies = [Families.IonCannon, Families.Gun];

    /// <summary>ab(a, b): a &gt; b gives (a - b, 0), else (0, b - a).</summary>
    static (int, int) Absorb(int a, int b) => a > b ? (a - b, 0) : (0, b - a);

    /// <summary>
    /// A bombarding ship applies its accumulators: current shields sh = ((Shield * (G CriticalDamageLimit - c0)) div G
    /// CriticalDamageLimit * hl) div Hull (Shield = SD ShieldStrength, c0 = ShieldRechargeRateCH, hl = Hull -
    /// HullDamage; sh = Shield if G CriticalDamageLimit = 0 or Hull = 0); (ion, sh), (tl, sh), (tl, hl) absorbed in
    /// that order; the left-overs and the shields absorbed are stored; the hull loss is applied (DestroyedReason
    /// Bombardment), then the critical-hit roll.
    /// </summary>
    internal static void ApplyAccumulators(GameState game, GameObject ship)
    {
        int hull = Hull(game, ship);
        int hl = hull - ship.HullDamage;
        int shield = Sd(game, ship, SdField.ShieldStrength);
        int criticalLimit = game.Rules.CriticalDamageLimit;
        int sh = criticalLimit == 0 || hull == 0 ? shield
            : shield * (criticalLimit - ship.Critical(CriticalSlot.ShieldRecharge)) / criticalLimit * hl / hull;
        int ion = ship.IonAccumulator;
        int tl = ship.LaserAccumulator;
        int sh0 = sh;
        int hl0 = hl;
        (ion, sh) = Absorb(ion, sh);
        (tl, sh) = Absorb(tl, sh);
        (tl, hl) = Absorb(tl, hl);
        (ship.IonAccumulator, ship.LaserAccumulator, ship.ShieldsAbsorbed) = (ion, tl, sh0 - sh);
        DamageHull(game, ship, hl0 - hl, DestroyedReason.Bombardment);
        CriticalHit(game, ship, hl0 - hl);
    }

    /// <summary>
    /// Bombardment resolver event, for the bombard command types: attacker = owner of the first Usable fleet
    /// with the Bombard flag (another owner's bombarding fleet gives abort); defence fire into the ships' accumulators
    /// and their application; shots; aftermath; BombardDestroy with a Death-Star class ship destroys the planet instead
    /// of the shots; the system Bombard flag (step 1, cleared by the aftermath) is not kept: of its two bombard flag
    /// notifications only the 0 gives 1 has an effect (Jedi-training abort 9) and only it is posted.
    /// </summary>
    public static void Bombard(GameState game, StarSystem s, CommandType type)
    {
        var bombarding = s.Contents.OfType<Fleet>().Where(f => f.Usable && f.Bombard).ToList();
        if (bombarding.Count == 0)
        {
            return;
        }

        Owner a = bombarding[0].Owner;
        if (bombarding.Any(f => f.Owner != a))
        {
            return;
        }

        Objects.Notify(game, gs => Jedi.Abort(gs, s, MissionCompletion.SystemBombarded));
        Func<StrikeReport>? record = StrikeStart(game, s, false, a,
            [.. s.Contents.OfType<Fleet>().Where(f => f.Owner == a && f.Bombard)]);
        RuleSettings g = game.Rules;
        bool hitsMilitary = type != CommandType.BombardVariant1;
        bool hitsProcessing = type != CommandType.Bombard;
        bool hitsMaterials = type is CommandType.BombardVariant2 or CommandType.BombardDestroy;
        Owner defender = s.Owner;
        IEnumerable<Fleet> Fleets() => s.Contents.OfType<Fleet>().Where(f => f.Usable && f.Owner == a && f.Bombard);
        // Ships walk.
        List<GameObject> Ships() => [.. Fleets()
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable && x.Owner == a))];
        List<GameObject> Own(uint lo,
            uint hi) => [.. s.Contents.Where(x => In(x, lo, hi) && x.Usable && x.Owner == defender)];
        // Target walk: null entries stand for the Energy / RawMaterial slots (in that order).
        List<GameObject?> Targets()
        {
            var list = new List<GameObject?>();
            if (hitsMilitary)
            {
                list.AddRange([.. Own(Families.Troop, Families.CapitalShip),
                    .. Own(Families.IonCannon, Families.Shipyard), .. Own(Families.Headquarters, Families.IonCannon)]);
            }

            if (hitsProcessing)
            {
                list.AddRange(Own(Families.Shipyard, Families.MajorCharacter));
            }

            if (hitsMaterials)
            {
                if (s.Energy != 0)
                {
                    list.Add(null);
                }

                if (s.RawMaterials != 0)
                {
                    list.Add(null);
                }
            }
            return list;
        }
        // 1. planet destruction (BombardDestroy with a Death-Star class ship), counts.
        bool destroyed = type == CommandType.BombardDestroy && DeathStar.DestroyPlanet(game, s, a, Ships());
        int ns = Ships().Count;
        int nt = Targets().Count;
        // 2. defence fire: ion cannons into the ion accumulator, then planetary batteries into the laser accumulator
        // (any owner); then every ship applies.
        int lead = Lead(game, Commander(null, s, 3)) / g.DefenseLeadershipDivisor + 1;
        foreach (uint family in DefenceFamilies)
        {
            foreach (GameObject? gun in s.Contents.Where(x => Family.Of(x.Type) == family && x.Usable).ToList())
            {
                int i = game.Random.Roll(ns - 1, DrawSite.BombardFire);
                List<GameObject> walk = Ships();
                if (i < 0 || i >= walk.Count)
                {
                    continue;
                }

                if (family == Families.IonCannon)
                {
                    walk[i].IonAccumulator += Sd(game, gun, SdField.DefenseAttackStrength) * lead;
                }
                else
                {
                    walk[i].LaserAccumulator += Sd(game, gun, SdField.DefenseAttackStrength) * lead;
                }
            }
        }

        foreach (GameObject ship in Ships())
        {
            ApplyAccumulators(game, ship);
        }

        bool stop = Ships().Count == 0 || destroyed;
        bool civilian = false;
        // 3. shots.
        if (!stop)
        {
            int b = Fleets()
                .Sum(f => FleetBombard(game, f) * (Lead(game, Commander(f, s, 2)) / g.BombardLeadershipDivisor + 1));
            int sh = s.Contents.Where(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable
                && x.Owner == defender).Sum(x => Sd(game, x, SdField.DefenseShieldStrength));
            int shots = Shots(b, sh);
            if (type == CommandType.Bombard && shots > 0 && game.Random.Roll(nt, DrawSite.BombardShot) < 1)
            {
                List<GameObject> processing = Own(Families.Shipyard, Families.MajorCharacter);
                int i = game.Random.Roll(processing.Count - 1, DrawSite.BombardFacility);
                if (i >= 0 && i < processing.Count)
                {
                    Hit(processing[i], energySlot: false);
                }
            }
            for (; shots > 0 && !stop; shots--)
            {
                int i = game.Random.Roll(nt - 1, DrawSite.BombardShot);
                List<GameObject?> targets = Targets();
                if (i < 0 || i >= targets.Count)
                {
                    continue;
                }

                Hit(targets[i], energySlot: targets[i] is null && i == targets.IndexOf(null) && s.Energy != 0);
            }
        }
        // 4. aftermath: accumulators cleared.
        foreach (GameObject ship in Ships())
        {
            (ship.IonAccumulator, ship.LaserAccumulator, ship.ShieldsAbsorbed) = (0, 0, 0);
        }

        if (destroyed || civilian)
        {
            // Side a loses support (gate Populated only, still set for a destroyed planet).
            Systems.ChangeSupport(game, s, a, g.CivilianBombardSupportDelta);
        }

        if (destroyed)
        {
            // The galaxy-wide waves.
            DeathStar.Waves(game, a);
        }
        else if (civilian)
        {
            // Records [a, limit, a, delta]: core [144, 146) S CoreBombardDelta / limit S CoreBombardLimit, then rim
            // [146, 148) S RimBombardDelta / S RimBombardLimit.
            Systems.Wave(game, s, a, a, g.For(a).CoreBombardLimit, g.For(a).CoreBombardDelta, Families.CoreSystem,
                Families.RimSystem);
            Systems.Wave(game, s, a, a, g.For(a).RimBombardLimit, g.For(a).RimBombardDelta, Families.RimSystem,
                Families.RimSystemEnd);
        }
        foreach (Fleet? f in s.Contents.OfType<Fleet>().Where(f => f.Owner == a))
        {
            f.Bombard = false;
        }

        if (record is not null)
        {
            game.StrikeTrace!.Add(record());
        }

        // Hit test and hit; after a hit the targets are recounted, 0 gives stop.
        void Hit(GameObject? target, bool energySlot)
        {
            int def = target is null ? (energySlot ? g.EnergyBombardDefense : g.RawMaterialBombardDefense)
                : Sd(game, target,
                    Family.IsTroop(target.Type) ? SdField.TroopBombardmentDefense : SdField.FacilityBombardmentDefense);
            if (!Hits(game, def))
            {
                return;
            }

            if (target is null)
            {
                if (energySlot)
                {
                    Systems.SetEnergy(game, s, s.Energy - 1);
                }
                else
                {
                    Systems.SetRawMaterials(game, s, s.RawMaterials - 1);
                }

                civilian = true;
            }
            else
            {
                if (In(target, Families.Shipyard, Families.MajorCharacter))
                {
                    civilian = true;
                }

                Objects.Destroy(game, target,
                    target.Owner == a ? DestroyedReason.OwnBombardment : DestroyedReason.Bombardment);
            }
            if (Targets().Count == 0)
            {
                stop = true;
            }
        }
    }

    // Blockade and WithdrawPercent.

    /// <summary>
    /// Blockade setter and hook (every change after the game-ready flag): fleet Blockade flags; facilities Suspended :=
    /// Uprising or Blockade; balancing of the shipyard, training and construction managers; WithdrawPercent; on set the
    /// assault / bombardment loss records := 0 and the blockading side stored (1 or 2 only); post blockade
    /// notification; timer BlockadeSupport Active := Blockade.
    /// </summary>
    internal static void SetBlockade(GameState game, StarSystem s, bool value)
    {
        if (s.Blockade == value)
        {
            return;
        }

        s.Blockade = value;
        // View copy (live views only) posts the Blockade view field on change.
        game.ViewMessage(ViewMessageType.Blockade, s);
        if (!game.Ready)
        {
            return;
        }

        SetFleetBlockade(s, value);
        Systems.Suspend(game, s);
        UpdateWithdrawPercent(game, s);
        if (value)
        {
            Array.Clear(s.AssaultLoss);
            Array.Clear(s.BombardLoss);
            if (BlockadingSide(s) is Owner.Alliance or Owner.Empire)
            {
                s.Blockader = BlockadingSide(s);
            }
        }
        Objects.Notify(game, g => OnBlockadeChanged(g, s, value));
        TimerSlot timer = TimerCatalogue.Slot(game, TimerType.BlockadeSupport, s.Ref, s);
        if (value)
        {
            timer.Start(game, game.Rules.BlockadePopularDays, 0);
        }
        else
        {
            timer.SetActive(game, false);
        }
    }

    /// <summary>
    /// Blockade notification, in order: 1. manager F8 hook (both values): phase check of every research mission (family
    /// 83, key order) whose TargetLocation is the system; 2. manager FA hook (clear only): loyalty change, not
    /// modelled (deferred like the battle end's); 3.-4. set only: TargetKey reset for the system, then deployment
    /// check per Existing object not Completed or Enroute; 5. side recompute 1 and 2; 6. clear only: Blockade-end
    /// support wave.
    /// </summary>
    static void OnBlockadeChanged(GameState game, StarSystem s, bool value)
    {
        foreach (Mission? m in game.Missions.Where(m => !m.Destroyed && m.Kind == MissionKind.Research
            && m.TargetLocation == s).OrderBy(m => m.Key).ToList())
        {
            Missions.PhaseCheck(game, m);
        }

        if (value)
        {
            Economy.ResetTargets(game, s);
            foreach (GameObject? o in s.Contents.Where(o => o.Existing && (!o.Completed || o.Enroute)).ToList())
            {
                Fleets.DeploymentCheck(game, o);
            }
        }
        Economy.RecomputeSideTotals(game);
        if (!value)
        {
            BlockadeEndWave(game, s);
        }
    }

    /// <summary>
    /// Blockade-end support wave (blockade notification step 6): u = stored blockading side; u != 3 and not (Destroyed
    /// or u = owner) gives u := 2 - (u != 1); P_s = 0 unless the stored side is 1 or 2, else the side's assault +
    /// bombardment records, plus side 3's when s != the stored side; then the post-battle wave (system, u, P1, P2).
    /// Verified as arithmetic, never traced with nonzero losses.
    /// </summary>
    internal static void BlockadeEndWave(GameState game, StarSystem s)
    {
        Owner stored = s.Blockader;
        Owner u = stored;
        if (u != Owner.Neutral && !(s.Destroyed || u == s.Owner))
        {
            u = u == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        }

        int P(Owner side) => stored is not (Owner.Alliance or Owner.Empire) ? 0
            : s.AssaultLoss[(int)side - 1] + s.BombardLoss[(int)side - 1]
                + (side != stored ? s.AssaultLoss[2] + s.BombardLoss[2] : 0);
        // Wave only for w in {1, 2}.
        if (u is Owner.Alliance or Owner.Empire)
        {
            PostBattleWave(game, s, u, P(Owner.Alliance), P(Owner.Empire));
        }
    }

    /// <summary>
    /// Blockading side: owner of the first Usable fleet in the system (any owner, key order) while Blockade, else 3.
    /// </summary>
    internal static Owner BlockadingSide(StarSystem s) =>
        s.Blockade && s.Contents.OfType<Fleet>().FirstOrDefault(f => f.Usable) is { } f ? f.Owner : Owner.Neutral;

    /// <summary>Popular side: 1 if share(1) &gt; share(2), 2 if share(2) &gt; share(1), else 3.</summary>
    internal static Owner PopularSide(StarSystem s) => s.Support > 100 - s.Support ? Owner.Alliance
        : s.Support < 100 - s.Support ? Owner.Empire : Owner.Neutral;

    /// <summary>
    /// Timer BlockadeSupport: with Blockade and a blockading side b: support change G BlockadePopularDelta for b if b
    /// is the popular side, else G BlockadeUnpopularDelta.
    /// </summary>
    internal static void BlockadeSupport(GameState game, StarSystem s)
    {
        Owner b = BlockadingSide(s);
        if (!s.Blockade || b is not (Owner.Alliance or Owner.Empire))
        {
            return;
        }

        Systems.ChangeSupport(game, s, b,
            (PopularSide(s) == b ? game.Rules.BlockadePopularDelta : game.Rules.BlockadeUnpopularDelta));
    }

    /// <summary>
    /// TroopRegWithdrawPercent (set on change): 100, except with Blockade and no Usable ion cannon (family
    /// 34, any owner): max(0, 100 - G BlockadeShipPenalty * S - G BlockadeFighterPenalty * F), S = Usable capital ships
    /// in the Usable fleets (any owner), F = Usable fighters aboard them plus those directly in the system. Hook:
    /// pushed to the Usable troops directly in the system.
    /// </summary>
    internal static void UpdateWithdrawPercent(GameState game, StarSystem s)
    {
        int v = s.Blockade
            && !s.Contents.Any(x => Family.Of(x.Type) == Families.IonCannon && x.Usable) ? Withdraw(game, s) : 100;
        if (v == s.WithdrawPercent)
        {
            return;
        }

        s.WithdrawPercent = v;
        foreach (GameObject? t in s.Contents.Where(x => Family.IsTroop(x.Type) && x.Usable))
        {
            t.WithdrawPercent = v;
        }
    }

    /// <summary>
    /// withdraw(S, F): max(0, 100 - G BlockadeShipPenalty * S - G BlockadeFighterPenalty * F) over the system's Usable
    /// fleets (any owner).
    /// </summary>
    internal static int Withdraw(GameState game, StarSystem s)
    {
        var ships = s.Contents.OfType<Fleet>().Where(f => f.Usable)
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable)).ToList();
        int fighters = ships.Sum(x => x.Contents.Count(y => Fighter(y) && y.Usable))
            + s.Contents.Count(y => Fighter(y) && y.Usable);
        return Math.Max(0,
            100 - game.Rules.BlockadeShipPenalty * ships.Count - game.Rules.BlockadeFighterPenalty * fighters);
    }
}
