namespace OpenSWR.Sim.Ai;

/// <summary>Computer world model, part: system records, derived flags and sums.</summary>
public sealed partial class WorldModel
{
    /// <summary>Catalogue value of a unit type (0 without a record).</summary>
    Product P(uint type) => Catalogue[type] ?? Product.None;

    void UpdateSystem(AiSystem r)
    {
        if (!r.Dirty)
        {
            return;
        }

        r.Dirty = false;
        StarSystem s = r.System;
        r.ClearForUpdate();
        r.ClearCounters();
        Seen v = See(s);
        // 1-2.
        r.Owner = (int)v.Owner;
        if (v.Destroyed)
        {
            r.Destroyed = true;
        }

        if (Family.Of(s.Type) is >= Families.RimSystem and < Families.RimSystemEnd)
        {
            r.Rim = true;
        }

        bool own = v.Owner == Side;
        bool enemy = v.Owner == Enemy;
        if (own)
        {
            r.Own = r.OwnedOrPopulated = true;
        }
        else if (enemy)
        {
            r.Enemy = r.OwnedOrPopulated = true;
        }
        else
        {
            r.Neutral = true;
        }
        // 3.
        if (!v.Explored)
        {
            r.NotOwn = true;
            return;
        }
        // 4. shortcut: views keep no Energy / RawMaterial / used counts; read from the real system. Free energy / raw
        // material use the live counts of the owner's Existing facilities / Mines at update time (Inferred mechanism),
        // not the stored the stored fields of the system, which keep serving the sim's energy rules.
        int e = s.Energy;
        int used = Math.Min(s.Contents.Count(x => Family.IsFacility(x.Type) && x.Existing && x.Owner == s.Owner), e);
        int mined = Math.Min(s.Contents.Count(x => Family.Of(x.Type) == Families.Mine && x.Existing
            && x.Owner == s.Owner), s.RawMaterials);
        r.Explored = true;
        r.Energy = e;
        r.FreeEnergy = e - used;
        r.FreeRawMaterial = s.RawMaterials - mined;
        // 5. the view's Blockade; the day is kept for neutral or enemy systems only.
        if (v.Blockade)
        {
            r.Blockade = true;
            if (!own)
            {
                r.LastSeenDay = _game.Day;
            }
        }
        // 6.
        List<GameObject> contents = Contents(s);
        bool hq = contents.Any(x => Family.Of(x.Type) is >= Families.Headquarters and < Families.IonCannon
            && See(x).Owner == v.Owner);
        if (s.Id == Refs.CoruscantIndex)
        {
            r.KeySystem = true;
            r.Coruscant = true;
        }

        if (s.Id == Refs.YavinIndex)
        {
            r.Yavin = true;
        }

        if (hq)
        {
            r.KeySystem = true;
            r.Headquarters = true;
            r.HeadquartersSeen = true;
        }
        // 7.
        if (own)
        {
            r.Support = 100;
        }

        bool role = r.HasRole;
        bool special = (r.HasRole || r.KeySystem);
        // 8. troops (against the catalogue summary: the best buildable troop DefenseStrength).
        CountTroops(r, contents, own, special);
        // 9. fleets (families 8 to 15) with a fleet record.
        AddFleets(r, contents);
        // 10. characters, through their agent records.
        AddCharacters(r, contents);
        // 11.
        if (own && r.FreeEnergy > 0)
        {
            r.HasFreeEnergy = true;
            if (r.FreeRawMaterial > 0)
            {
                r.HasFreeRawMaterial = true;
            }
        }
        // 12. the owner's Mines / Refineries.
        r.Mines = contents.Count(x => Family.Of(x.Type) == Families.Mine && See(x).Owner == v.Owner);
        r.Refineries = contents.Count(x => Family.Of(x.Type) == Families.Refinery && See(x).Owner == v.Owner);
        // 13. production facilities: shipyards (manager kind 0), training (2), construction yards (1).
        AddProducers(r, s, contents);
        // 14. defences.
        bool shieldUsable = AddDefences(r, contents);

        if (r.GenCores > 1)
        {
            r.ManyGenCores = true;
        }
        // 15.
        if (!v.Populated)
        {
            if (r.HasFreeEnergy)
            {
                r.RefinerySite = true;
                if (r.HasFreeRawMaterial)
                {
                    r.MineSite = true;
                }
            }
        }
        else
        {
            Populated(r, v, own, enemy, e, hq, role, special, contents, shieldUsable);
        }
        // 16.
        if (own)
        {
            r.OwnExplored = r.Claimed = true;
        }
        else
        {
            r.NotOwn = true;
            if (enemy)
            {
                r.Claimed = true;
            }
        }
    }

    /// <summary>
    /// System update step 8: troops (against the catalogue summary: the best buildable troop DefenseStrength).
    /// </summary>
    void CountTroops(AiSystem r, List<GameObject> contents, bool own, bool special)
    {
        foreach (GameObject t in contents.Where(x => Family.IsTroop(x.Type)))
        {
            r.Troops++;
            r.TroopMaintenance += P(t.Type).MaintenanceCost;
            if (Usable(t))
            {
                r.UsableTroops++;
            }

            if (!own)
            {
                continue;
            }

            bool attack = P(t.Type).AttackTroop;
            bool defense = P(t.Type).DefenseTroop;
            if (!special)
            {
                // TroopDefense counts for C only together with TroopAttack.
                if (attack)
                {
                    r.AttackTroops = true;
                    if (defense)
                    {
                        r.DefenseTroops = true;
                    }
                }
                else
                {
                    r.GarrisonTroops++;
                    r.DefenseGarrison = true;
                }
            }
            else if (P(t.Type).AntiFighterFirepower < BestTroopDefense)
            {
                if (attack)
                {
                    r.AttackTroops = true;
                }

                if (defense)
                {
                    r.DefenseTroops = true;
                }
            }
            else
            {
                r.GarrisonTroops++;
                if (attack)
                {
                    r.AttackGarrison = true;
                }

                if (defense)
                {
                    r.DefenseGarrison = true;
                }
            }
        }
    }

    /// <summary>System update step 9: fleets (families 8 to 15) with a fleet record.</summary>
    void AddFleets(AiSystem r, List<GameObject> contents)
    {
        foreach (GameObject x in contents.Where(x => Family.Of(x.Type) is >= Families.Fleet and < Families.Troop))
        {
            if (!FleetsById.TryGetValue(x.Ref, out AiFleet? f))
            {
                continue;
            }

            AiFleet fb = f;
            if (!fb.Own && fb.ReadyShip)
            {
                r.EnemyFirepower += f.FirepowerAllFighters;
                r.EnemyAntiFighterFirepower += f.AntiFighterFirepowerAllFighters;
                r.EnemyFleetFighters += f.Fighters;
                r.EnemyUnits += f.Units;
                r.EnemyFleet = true;
                r.EnemyFleetSeen = true;
                if (fb.DeathStar)
                {
                    r.EnemyDeathStar = true;
                    if (Side == Owner.Alliance)
                    {
                        r.EnemyDeathStarSeen = true;
                    }
                }
            }
            if (fb.EnemyMajor)
            {
                r.EnemyMajorAboard = r.EnemyCharacterAboard = true;
            }

            if (fb.EnemyMinor)
            {
                r.EnemyCharacterAboard = true;
            }

            if (fb.EnemyCommander)
            {
                r.EnemyCommander = true;
            }

            if (fb.OwnCaptured)
            {
                r.OwnCapturedAboard = true;
            }
        }
    }

    /// <summary>System update step 10: characters, through their agent records.</summary>
    void AddCharacters(AiSystem r, List<GameObject> contents)
    {
        foreach (GameObject x in contents.Where(x => Family.Of(x.Type) is >= Families.MajorCharacter
            and < Families.Mission))
        {
            if (!Agents.TryGetValue(x.Ref, out AiAgent? a) || !a.Character)
            {
                continue;
            }

            bool captured = a.Captured;
            bool major = a.Major;
            if (!a.Enemy)
            {
                if (captured)
                {
                    r.OwnCaptured = true;
                    r.Captured++;
                }

                continue;
            }
            if (captured)
            {
                r.EnemyCaptured = true;
                r.Captured++;
                continue;
            }

            if (!a.Enroute)
            {
                r.EnemyCharacter = true;
            }

            if (a.HasCommandKind)
            {
                r.EnemyCommander = true;
            }

            if (a.CommandKind3)
            {
                r.CommandKind3 = true;
            }

            if (major)
            {
                r.EnemyMajor = true;
                r.EnemyMajors++;
                if (a.VictoryCharacter)
                {
                    r.VictoryCharacters++;
                }
            }
        }
    }

    /// <summary>
    /// System update step 13: production facilities: shipyards (manager kind 0), training (2), construction yards (1).
    /// </summary>
    void AddProducers(AiSystem r, StarSystem s, List<GameObject> contents)
    {
        (int count, int maintenance, bool usable) = Producers(contents, Families.Shipyard);
        r.Shipyards += count;
        r.ProducerMaintenance += maintenance;
        r.ShipyardMaintenance += maintenance;
        if (usable)
        {
            r.UsableProducer = true;
            if (r.Shipyards > 0 && !r.Unrest && IdleManager(s, ManufacturingKind.Ship))
            {
                r.IdleShipyard = true;
            }
        }

        (count, maintenance, usable) = Producers(contents, Families.TrainingFacility);
        r.TrainingFacilities += count;
        r.ProducerMaintenance += maintenance;
        r.TrainingMaintenance += maintenance;
        if (usable)
        {
            r.UsableProducer = true;
            if (r.TrainingFacilities > 0 && !r.Unrest && IdleManager(s, ManufacturingKind.Training))
            {
                r.IdleTraining = true;
            }
        }

        (count, maintenance, usable) = Producers(contents, Families.ConstructionYard);
        r.ConstructionYards += count;
        r.ProducerMaintenance += maintenance;
        r.ConstructionMaintenance += maintenance;
        if (usable)
        {
            r.UsableProducer = true;
            if (r.ConstructionYards > 0 && !r.Unrest && IdleManager(s, ManufacturingKind.Construction))
            {
                r.IdleConstruction = true;
            }
        }
    }

    /// <summary>Count, summed maintenance and whether any is usable, of one producer family's facilities.</summary>
    (int Count, int Maintenance, bool AnyUsable) Producers(List<GameObject> contents, uint family)
    {
        var producers = contents.Where(x => Family.Of(x.Type) == family).ToList();
        int maintenance = 0;
        foreach (GameObject x in producers)
        {
            maintenance += P(x.Type).MaintenanceCost;
        }

        return (producers.Count, maintenance, producers.Any(Usable));
    }

    /// <summary>System update step 14: defences. Returns whether a Death Star shield is usable.</summary>
    bool AddDefences(AiSystem r, List<GameObject> contents)
    {
        bool shieldUsable = false;
        foreach (GameObject x in contents)
        {
            switch (Family.Of(x.Type))
            {
                case Families.PlanetaryShield:
                    r.GenCores++;
                    r.DefenceMaintenance += P(x.Type).MaintenanceCost;
                    if (Usable(x))
                    {
                        r.GenCoreStrength += P(x.Type).AntiFighterFirepower;
                    }

                    break;
                case Families.DeathStarShield:
                    r.DeathStarShields++;
                    r.DefenceMaintenance += P(x.Type).MaintenanceCost;
                    if (Usable(x))
                    {
                        shieldUsable = true;
                    }

                    break;
                case Families.IonCannon or Families.Gun:
                    r.Batteries++;
                    r.DefenceMaintenance += P(x.Type).MaintenanceCost;
                    if (Usable(x))
                    {
                        r.BatteryStrength += P(x.Type).Firepower;
                    }

                    break;
            }
        }

        return shieldUsable;
    }

    /// <summary>
    /// The system's manager of the kind has an empty queue (Inferred: the manager's queue field is 0).
    /// </summary>
    static bool IdleManager(StarSystem s, ManufacturingKind kind) => s.Managers[(int)kind] is { } m
        && m.Orders.Count == 0;

    /// <summary>The AI side's support share below which a populated system is low-support.</summary>
    const int LowSupport = 70;
    /// <summary>Support share below which a neutral system needs troops against unrest.</summary>
    const int NeutralCalmSupport = 90;
    /// <summary>Support share below which an enemy system needs troops against unrest.</summary>
    const int EnemyCalmSupport = 80;
    /// <summary>Support share below which an own system needs troops against unrest.</summary>
    const int OwnCalmSupport = 70;
    /// <summary>Most troops a system's unrest asks for.</summary>
    const int MaxUnrestTroops = 6;

    /// <summary>
    /// Unrest troops plus one per started ten support points below the calm share, at most
    /// <see cref="MaxUnrestTroops"/>.
    /// </summary>
    static int WithUnrest(int unrestTroops, int support, int calmSupport)
        => Math.Min(MaxUnrestTroops, unrestTroops + (calmSupport + 9 - support) / 10);

    /// <summary>System update step 15, populated systems.</summary>
    void Populated(AiSystem r, Seen v, bool own, bool enemy, int e, bool hq, bool role, bool special,
        List<GameObject> contents, bool shieldUsable)
    {
        StarSystem s = r.System;
        bool coruscant = s.Id == Refs.CoruscantIndex;
        bool enemyFleet = r.EnemyFleet;
        // 15.1.
        if (v.Uprising)
        {
            r.Uprising = true;
        }

        r.OwnedOrPopulated = r.Populated = true;
        // The AI side's share.
        int support = Side == Owner.Alliance ? v.Support : 100 - v.Support;
        r.Support = support;
        if (support < LowSupport)
        {
            r.LowSupport = true;
        }
        // 15.2 fighters.
        foreach (GameObject x in contents.Where(x => Family.Of(x.Type) is >= Families.Fighter
            and < Families.Headquarters))
        {
            r.Fighters++;
            r.FighterMaintenance += P(x.Type).MaintenanceCost;
            if (own && (!special || BestFighterAntiFighterFirepower <= P(x.Type).AntiFighterFirepower))
            {
                r.StrongFighters++;
            }

            if (!Usable(x))
            {
                continue;
            }
            // Damaged strengths (each stat times x div a stat); Inferred:
            // x = squad size minus SquadSizeDamage.
            if (P(x.Type).SquadronSize is > 0 and var squad)
            {
                int left = squad - x.SquadSizeDamage;
                r.FighterFirepower += P(x.Type).Firepower * left / squad;
                r.FighterAntiFighterFirepower += P(x.Type).AntiFighterFirepower * left / squad;
                r.FighterShields += P(x.Type).Shields * left / squad;
            }
            r.UsableFighters++;
            if (own)
            {
                r.OwnFighters = true;
            }
        }
        // 15.3.
        if (own && !r.Unrest && !role)
        {
            r.CalmWithoutRole = true;
            int c = r.Batteries + r.DeathStarShields + r.Refineries + r.Mines + r.GenCores + (hq ? 1 : 0);
            if (c < e)
            {
                r.RefinerySite = true;
            }

            if (c < e && r.FreeRawMaterial > 0)
            {
                r.MineSite = true;
            }
        }
        bool neutral = !own && !enemy;
        if (neutral)
        {
            // 15.4.
            if (support < NeutralCalmSupport)
            {
                r.UnrestTroops = WithUnrest(r.UnrestTroops, support, NeutralCalmSupport);
            }

            r.TroopsToTake = r.Batteries + r.UnrestTroops;
            if (!enemyFleet)
            {
                r.DiplomacyTarget = true;
            }

            if (coruscant)
            {
                r.VictoryCharacters++;
            }

            return;
        }
        if (enemy)
        {
            // 15.5.
            if (support < EnemyCalmSupport)
            {
                r.UnrestTroops = WithUnrest(r.UnrestTroops, support, EnemyCalmSupport);
            }

            r.TroopsToTake = r.Troops + r.UnrestTroops + r.Batteries;
            if (support > 50)
            {
                r.EnemySupported = true;
            }

            r.EnemyUnits += r.UsableTroops + r.UsableFighters;
            if (coruscant)
            {
                r.VictoryCharacters++;
            }

            if (r.GenCoreStrength > 0)
            {
                r.EnemyGenCores = true;
            }

            if (shieldUsable)
            {
                r.EnemyDeathStarShield = true;
            }

            if (r.BatteryStrength > 0)
            {
                r.EnemyBatteries = true;
            }

            if (r.UsableTroops > 0)
            {
                r.EnemyTroops = true;
            }

            if (r.UsableFighters > 0)
            {
                r.EnemyFighters = true;
            }

            if ((r.Mines > 0 || r.Refineries > 0 || r.Shipyards > 0 || r.TrainingFacilities > 0
                || r.ConstructionYards > 0 || r.DeathStarShields > 0
                || r.GenCores > 0) && r.Batteries == 0)
            {
                r.NoBatteries = true;
            }

            if (r.Shipyards > 0 || r.TrainingFacilities > 0 || r.ConstructionYards > 0)
            {
                r.EnemyProducers = true;
            }

            if (r.Mines > 0 || r.Refineries > 0)
            {
                r.EnemyMines = true;
            }

            return;
        }
        // 15.6 own: garrison and defence targets with the model constants.
        int K(ModelConstant k) => Constant(k);
        if (support < OwnCalmSupport)
        {
            r.UnrestTroops = WithUnrest(r.UnrestTroops, support, OwnCalmSupport);
        }

        int rr = Side == Owner.Empire ? 1 : 0;
        int g;
        int b;
        if (coruscant)
        {
            if (e < rr + 2)
            {
                (g, b) = (e - rr, 0);
            }
            else
            {
                (g, b) = (K(ModelConstant.CoruscantGenCores), K(ModelConstant.CoruscantBatteries));
                if (e < rr + K(ModelConstant.CoruscantBatteries) + K(ModelConstant.CoruscantGenCores))
                {
                    b = e - K(ModelConstant.CoruscantGenCores) - rr;
                }
            }
            if (Side == Owner.Empire && DeathStarShieldAvailable && OwnDeathStar && r.DeathStarShields == 0)
            {
                r.DeathStarShieldWanted = true;
            }
        }
        else if (role)
        {
            (g, b) = K(ModelConstant.RoleBatteries) + K(ModelConstant.RoleGenCores) < e
                ? (K(ModelConstant.RoleGenCores), K(ModelConstant.RoleBatteries)) : K(ModelConstant.GenCores) < e
                ? (K(ModelConstant.GenCores), 0) : (0, 0);
        }
        else
        {
            (g, b) = r.UnrestTroops > 0 && K(ModelConstant.Batteries) + K(ModelConstant.GenCores) < e
                ? (K(ModelConstant.GenCores), K(ModelConstant.Batteries)) : (0, 0);
        }

        r.GenCoreTarget = g;
        r.BatteryTarget = b;
        int d1 = r.GenCores - g;
        int d2 = r.Batteries - b;
        if (d1 < 0)
        {
            r.GenCoreShort = true;
        }

        if (d1 <= 0 && d2 <= 0)
        {
            r.DefenceBalance = d1 + d2;
            if (r.DefenceBalance < 0)
            {
                r.DefenceShort = true;
            }
        }
        else
        {
            r.DefenceBalance = d1 <= 0 ? d2 : d2 <= 0 ? d1 : d1 + d2;
        }

        if (v.Uprising)
        {
            r.UnrestTroops *= 2;
        }

        bool key = r.KeySystem;
        int t = key ? K(ModelConstant.KeyGarrison) : role ? K(ModelConstant.RoleGarrison) : K(ModelConstant.Garrison);
        r.GarrisonTarget = t = Math.Max(t, r.UnrestTroops);
        if (!(r.Blockade && (r.AssaultBase || r.DefenseBase)))
        {
            if (r.UsableTroops < t)
            {
                r.GarrisonShort = true;
                r.TroopShortfall = t - r.UsableTroops;
            }
            else
            {
                if (r.UsableTroops > t)
                {
                    r.GarrisonSurplus = true;
                    r.TroopSurplus = r.UsableTroops - t;
                }

                if (r.GarrisonTroops < t)
                {
                    r.GarrisonTroopsShort = true;
                    r.TroopShortfall = t - r.GarrisonTroops;
                }
            }
        }
        int fk = key ? K(ModelConstant.KeyFighterMargin) : role ? K(ModelConstant.RoleFighterMargin)
            : K(ModelConstant.FighterMargin);
        if (!key && !role && r.GarrisonTroops < 1)
        {
            (r.FighterBalance, r.UsableFighterBalance) = (r.Fighters, r.Fighters);
        }
        else
        {
            (r.FighterBalance, r.UsableFighterBalance) = (r.StrongFighters - fk, r.UsableFighters - fk);
        }

        if (r.FighterBalance < 0)
        {
            r.FighterShort = true;
        }

        if (r.UsableFighterBalance < 0)
        {
            r.UsableFighterShort = true;
        }

        int p = (r.AnyConstructionRole ? r.ConstructionYards : 0) + (r.ShipyardRole ? r.Shipyards : 0)
            + (r.TrainingRole ? r.TrainingFacilities : 0);
        r.FreeSlots = e - (p + Math.Max(r.GenCores, r.GenCoreTarget) + Math.Max(r.Batteries, r.BatteryTarget)
            + (hq ? 1 : 0));
        if (!r.Unrest)
        {
            bool Yard(uint family) => contents.Any(x => Family.Of(x.Type) == family && Usable(x));
            if (MinorCharactersToCome > 0 && s.Id != Refs.YavinIndex)
            {
                r.CharacterSite = true;
            }

            if (r.ShipyardRole && !ShipLineDone && Yard(Families.Shipyard) && r.UsableTroops > 0)
            {
                r.ShipProduction = true;
            }

            if (r.TrainingRole && !TroopLineDone && Yard(Families.TrainingFacility) && r.UsableTroops > 0)
            {
                r.TrainingProduction = true;
            }

            if (r.AnyConstructionRole && !FacilityLineDone && Yard(Families.ConstructionYard) && r.UsableTroops > 0)
            {
                r.ConstructionProduction = true;
            }
        }
        if (r.Uprising && !enemyFleet)
        {
            r.UprisingNoFleet = true;
        }

        if (r.LowSupport && !enemyFleet && !r.Uprising)
        {
            r.DiplomacyTarget = true;
        }
    }
}
