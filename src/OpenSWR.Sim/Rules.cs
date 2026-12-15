namespace OpenSWR.Sim;

/// <summary>Integer helpers used by the rules.</summary>
public static class GameMath
{
    /// <summary>trunc(n * p / 100).</summary>
    public static int Pct(int n, int p) => n * p / 100;

    /// <summary>Clamps a value to the range lo to hi.</summary>
    public static int Clamp(int v, int lo, int hi) => Math.Min(hi, Math.Max(lo, v));

    /// <summary>(a + b - 1) div b.</summary>
    public static int CeilDiv(int a, int b) => (a + b - 1) / b;

    /// <summary>Squared length of a map offset: the rank key of the distance lists.</summary>
    public static int Squared(int dx, int dy) => dx * dx + dy * dy;
}

/// <summary>GNPRTB / SDPRTB parameters read with the settings column.</summary>
public sealed class Params(GameDefinitions defs, int column)
{
    readonly Dictionary<uint, ParamTableEntry> _general = defs.GeneralParams.GroupBy(p => p.ParamId)
        .ToDictionary(g => g.Key, g => g.First());
    readonly Dictionary<uint, ParamTableEntry> _side = defs.SideParams.GroupBy(p => p.ParamId)
        .ToDictionary(g => g.Key, g => g.First());

    /// <summary>Settings column the table values are read from.</summary>
    public int Column => column;

    /// <summary>G id: Values[col], 0 when the id is missing or col is outside 0-7.</summary>
    internal int General(GeneralParam id) => column is >= 0
        and <= 7 && _general.TryGetValue((uint)id, out ParamTableEntry? p) ? p.Values[column] : 0;

    /// <summary>S id[side]: Values[2*col + side - 1], 0 when missing.</summary>
    internal int Side(SideParam id, Owner side) =>
        side is Owner.Alliance
        or Owner.Empire && _side.TryGetValue((uint)id, out ParamTableEntry? p)
        ? p.Values[2 * column + (int)side - 1]
        : 0;
}

/// <summary>GNPRTB values of one settings column, read once from a Params.</summary>
public sealed class RuleSettings
{
    readonly SideSettings _alliance;
    readonly SideSettings _empire;
    readonly SideSettings _none;

    /// <summary>Reads every value of the settings column once.</summary>
    public RuleSettings(Params p)
    {
        _alliance = new SideSettings(p, Owner.Alliance);
        _empire = new SideSettings(p, Owner.Empire);
        _none = new SideSettings(p, Owner.None);
        HyperdriveModifier = p.General(GeneralParam.HyperdriveModifier);
        AssaultFireDivisor = p.General(GeneralParam.AssaultFireDivisor);
        DuelLeadershipDivisor = p.General(GeneralParam.DuelLeadershipDivisor);
        DuelRoll = p.General(GeneralParam.DuelRoll);
        DuelAttackerLoss = p.General(GeneralParam.DuelAttackerLoss);
        DuelDefenderLoss = p.General(GeneralParam.DuelDefenderLoss);
        CollateralDamageChance = p.General(GeneralParam.CollateralDamageChance);
        DefenseLeadershipDivisor = p.General(GeneralParam.DefenseLeadershipDivisor);
        BombardLeadershipDivisor = p.General(GeneralParam.BombardLeadershipDivisor);
        BombardHitMin = p.General(GeneralParam.BombardHitMin);
        BombardHitMax = p.General(GeneralParam.BombardHitMax);
        EnergyBombardDefense = p.General(GeneralParam.EnergyBombardDefense);
        RawMaterialBombardDefense = p.General(GeneralParam.RawMaterialBombardDefense);
        DestroyedPlanetWoundChance = p.General(GeneralParam.DestroyedPlanetWoundChance);
        CriticalDamageLimit = p.General(GeneralParam.CriticalDamageLimit);
        CriticalHitRoll = p.General(GeneralParam.CriticalHitRoll);
        CriticalHitThreshold = p.General(GeneralParam.CriticalHitThreshold);
        CriticalKindRoll = p.General(GeneralParam.CriticalKindRoll);
        CapitalShipFastRepairDays = p.General(GeneralParam.CapitalShipFastRepairDays);
        CapitalShipRepairDays = p.General(GeneralParam.CapitalShipRepairDays);
        FastHealForce = p.General(GeneralParam.FastHealForce);
        FastHealDays = p.General(GeneralParam.FastHealDays);
        HealDays = p.General(GeneralParam.HealDays);
        FastHealAmount = p.General(GeneralParam.FastHealAmount);
        HealAmount = p.General(GeneralParam.HealAmount);
        MissionInjuryMinChance = p.General(GeneralParam.MissionInjuryMinChance);
        MissionInjuryAdd = p.General(GeneralParam.MissionInjuryAdd);
        MissionInjuryRoll = p.General(GeneralParam.MissionInjuryRoll);
        ShipLossInjuryMinChance = p.General(GeneralParam.ShipLossInjuryMinChance);
        ShipLossInjuryAdd = p.General(GeneralParam.ShipLossInjuryAdd);
        ShipLossInjuryRoll = p.General(GeneralParam.ShipLossInjuryRoll);
        DuelWoundMinChance = p.General(GeneralParam.DuelWoundMinChance);
        DuelWoundAdd = p.General(GeneralParam.DuelWoundAdd);
        DuelWoundRoll = p.General(GeneralParam.DuelWoundRoll);
        AssassinationWoundChance = p.General(GeneralParam.AssassinationWoundChance);
        AssassinationWoundAdd = p.General(GeneralParam.AssassinationWoundAdd);
        AssassinationWoundRoll = p.General(GeneralParam.AssassinationWoundRoll);
        MinorDeathChance = p.General(GeneralParam.MinorDeathChance);
        DuelCombatGain = p.General(GeneralParam.DuelCombatGain);
        ForceDiscoveryMinForce = p.General(GeneralParam.ForceDiscoveryMinForce);
        JediTeacherMinForce = p.General(GeneralParam.JediTeacherMinForce);
        ForceDiscoveryDays = p.General(GeneralParam.ForceDiscoveryDays);
        ForceDiscoveryVariance = p.General(GeneralParam.ForceDiscoveryVariance);
        EscapeDays = p.General(GeneralParam.EscapeDays);
        EscapeVariance = p.General(GeneralParam.EscapeVariance);
        LukeVaderForcePercent = p.General(GeneralParam.LukeVaderForcePercent);
        LukePalpatineForcePercent = p.General(GeneralParam.LukePalpatineForcePercent);
        LeiaVaderForcePercent = p.General(GeneralParam.LeiaVaderForcePercent);
        LeiaPalpatineForcePercent = p.General(GeneralParam.LeiaPalpatineForcePercent);
        EmperorLeadershipBonus = p.General(GeneralParam.EmperorLeadershipBonus);
        HeritageWoundMaxForce = p.General(GeneralParam.HeritageWoundMaxForce);
        FinalBattleMinForce = p.General(GeneralParam.FinalBattleMinForce);
        HeritageWoundAdd = p.General(GeneralParam.HeritageWoundAdd);
        HeritageWoundRoll = p.General(GeneralParam.HeritageWoundRoll);
        LukeEvasionForceGain = p.General(GeneralParam.LukeEvasionForceGain);
        LeiaEvasionForceGain = p.General(GeneralParam.LeiaEvasionForceGain);
        HanHyperdriveModifier = p.General(GeneralParam.HanHyperdriveModifier);
        LukeVaderForceMinGain = p.General(GeneralParam.LukeVaderForceMinGain);
        LukePalpatineForceMinGain = p.General(GeneralParam.LukePalpatineForceMinGain);
        LeiaVaderForceMinGain = p.General(GeneralParam.LeiaVaderForceMinGain);
        LeiaPalpatineForceMinGain = p.General(GeneralParam.LeiaPalpatineForceMinGain);
        FoilKeyOffset = p.General(GeneralParam.FoilKeyOffset);
        ForceEncounterMinForce = p.General(GeneralParam.ForceEncounterMinForce);
        ForceDetectionOffset = p.General(GeneralParam.ForceDetectionOffset);
        DecoyKeyPercent = p.General(GeneralParam.DecoyKeyPercent);
        FoilKeyPercent = p.General(GeneralParam.FoilKeyPercent);
        CycleCapacityPercent = p.General(GeneralParam.CycleCapacityPercent);
        FighterFastRepairDays = p.General(GeneralParam.FighterFastRepairDays);
        FighterRepairDays = p.General(GeneralParam.FighterRepairDays);
        TravelDistanceDivisor = p.General(GeneralParam.TravelDistanceDivisor);
        DestroyedPlanetRimDelta = p.General(GeneralParam.DestroyedPlanetRimDelta);
        DestroyedPlanetRimLimit = p.General(GeneralParam.DestroyedPlanetRimLimit);
        DestroyedPlanetCoreDelta = p.General(GeneralParam.DestroyedPlanetCoreDelta);
        DestroyedPlanetCoreLimit = p.General(GeneralParam.DestroyedPlanetCoreLimit);
        HqLossDelta = p.General(GeneralParam.HqLossDelta);
        HqLossLimit = p.General(GeneralParam.HqLossLimit);
        AllianceFleetAtYavinChance = p.General(GeneralParam.AllianceFleetAtYavinChance);
        YavinUnitsFirstKey = p.General(GeneralParam.YavinUnitsFirstKey);
        YavinUnitsLastKey = p.General(GeneralParam.YavinUnitsLastKey);
        HqUnitsFirstKey = p.General(GeneralParam.HqUnitsFirstKey);
        HqUnitsLastKey = p.General(GeneralParam.HqUnitsLastKey);
        CoruscantUnitsFirstKey = p.General(GeneralParam.CoruscantUnitsFirstKey);
        CoruscantUnitsLastKey = p.General(GeneralParam.CoruscantUnitsLastKey);
        AllianceFleetUnitsFirstKey = p.General(GeneralParam.AllianceFleetUnitsFirstKey);
        AllianceFleetUnitsLastKey = p.General(GeneralParam.AllianceFleetUnitsLastKey);
        EmpireFleetUnitsFirstKey = p.General(GeneralParam.EmpireFleetUnitsFirstKey);
        EmpireFleetUnitsLastKey = p.General(GeneralParam.EmpireFleetUnitsLastKey);
        HqFacilitiesFirstKey = p.General(GeneralParam.HqFacilitiesFirstKey);
        HqFacilitiesLastKey = p.General(GeneralParam.HqFacilitiesLastKey);
        CoruscantFacilitiesFirstKey = p.General(GeneralParam.CoruscantFacilitiesFirstKey);
        CoruscantFacilitiesLastKey = p.General(GeneralParam.CoruscantFacilitiesLastKey);
        BattleSupportDivisor = p.General(GeneralParam.BattleSupportDivisor);
        UprisingLeadershipDivisor = p.General(GeneralParam.UprisingLeadershipDivisor);
        InciteSupportDelta = p.General(GeneralParam.InciteSupportDelta);
        DagobahDays = p.General(GeneralParam.DagobahDays);
        DagobahVariance = p.General(GeneralParam.DagobahVariance);
        BountyHuntersDays = p.General(GeneralParam.BountyHuntersDays);
        BountyHuntersVariance = p.General(GeneralParam.BountyHuntersVariance);
        BountyHuntersChance = p.General(GeneralParam.BountyHuntersChance);
        FinalBattleWinForce = p.General(GeneralParam.FinalBattleWinForce);
        FinalBattleWoundAdd = p.General(GeneralParam.FinalBattleWoundAdd);
        FinalBattleWoundRoll = p.General(GeneralParam.FinalBattleWoundRoll);
        PalaceEspionageDivisor = p.General(GeneralParam.PalaceEspionageDivisor);
        PalaceCombatDivisor = p.General(GeneralParam.PalaceCombatDivisor);
        DiplomacySkillGain = p.General(GeneralParam.DiplomacySkillGain);
        EspionageSkillGain = p.General(GeneralParam.EspionageSkillGain);
        ResearchSkillGain = p.General(GeneralParam.ResearchSkillGain);
        RecruitmentSkillGain = p.General(GeneralParam.RecruitmentSkillGain);
        InciteSkillGain = p.General(GeneralParam.InciteSkillGain);
        SubdueSkillGain = p.General(GeneralParam.SubdueSkillGain);
        RescueSkillGain = p.General(GeneralParam.RescueSkillGain);
        AbductionSkillGain = p.General(GeneralParam.AbductionSkillGain);
        AssassinationSkillGain = p.General(GeneralParam.AssassinationSkillGain);
        SabotageEspionageGain = p.General(GeneralParam.SabotageEspionageGain);
        SabotageCombatGain = p.General(GeneralParam.SabotageCombatGain);
        DeathStarSabotageEspionageGain = p.General(GeneralParam.DeathStarSabotageEspionageGain);
        DeathStarSabotageCombatGain = p.General(GeneralParam.DeathStarSabotageCombatGain);
        HanRescueEspionageGain = p.General(GeneralParam.HanRescueEspionageGain);
        HanRescueCombatGain = p.General(GeneralParam.HanRescueCombatGain);
        ResearchPointsAdd = p.General(GeneralParam.ResearchPointsAdd);
        ResearchPointsRoll = p.General(GeneralParam.ResearchPointsRoll);
        JediTrainingForcePercent = p.General(GeneralParam.JediTrainingForcePercent);
        DagobahForcePercent = p.General(GeneralParam.DagobahForcePercent);
        DagobahDaysPerPercent = p.General(GeneralParam.DagobahDaysPerPercent);
        EspionageRevealAdd = p.General(GeneralParam.EspionageRevealAdd);
        EspionageRevealRoll = p.General(GeneralParam.EspionageRevealRoll);
        CoruscantRevealAdd = p.General(GeneralParam.CoruscantRevealAdd);
        CoruscantRevealRoll = p.General(GeneralParam.CoruscantRevealRoll);
        HqRevealAdd = p.General(GeneralParam.HqRevealAdd);
        HqRevealRoll = p.General(GeneralParam.HqRevealRoll);
        DiplomacyOwnSupportAdd = p.General(GeneralParam.DiplomacyOwnSupportAdd);
        DiplomacyOwnSupportRoll = p.General(GeneralParam.DiplomacyOwnSupportRoll);
        DiplomacyNeutralSupportAdd = p.General(GeneralParam.DiplomacyNeutralSupportAdd);
        DiplomacyNeutralSupportRoll = p.General(GeneralParam.DiplomacyNeutralSupportRoll);
        SubdueOwnSupportAdd = p.General(GeneralParam.SubdueOwnSupportAdd);
        SubdueOwnSupportRoll = p.General(GeneralParam.SubdueOwnSupportRoll);
        SubdueNeutralSupportAdd = p.General(GeneralParam.SubdueNeutralSupportAdd);
        SubdueNeutralSupportRoll = p.General(GeneralParam.SubdueNeutralSupportRoll);
        MaintenanceEnforcementDays = p.General(GeneralParam.MaintenanceEnforcementDays);
        ResearchDays = p.General(GeneralParam.ResearchDays);
        ResearchVariance = p.General(GeneralParam.ResearchVariance);
        DeathStarSupportDivisor = p.General(GeneralParam.DeathStarSupportDivisor);
        DeathStarSupportChangeDivisor = p.General(GeneralParam.DeathStarSupportChangeDivisor);
        UprisingGarrisonFactor = p.General(GeneralParam.UprisingGarrisonFactor);
        BombardShieldCount = p.General(GeneralParam.BombardShieldCount);
        BlockadeShipPenalty = p.General(GeneralParam.BlockadeShipPenalty);
        BlockadeFighterPenalty = p.General(GeneralParam.BlockadeFighterPenalty);
        SmugglingShipPenalty = p.General(GeneralParam.SmugglingShipPenalty);
        SmugglingFighterPenalty = p.General(GeneralParam.SmugglingFighterPenalty);
        SmugglingTroopPenalty = p.General(GeneralParam.SmugglingTroopPenalty);
        LowSupportDelta = p.General(GeneralParam.LowSupportDelta);
        LowSupportThreshold = p.General(GeneralParam.LowSupportThreshold);
        GarrisonSupportDelta = p.General(GeneralParam.GarrisonSupportDelta);
        GarrisonSupportDays = p.General(GeneralParam.GarrisonSupportDays);
        BlockadePopularDelta = p.General(GeneralParam.BlockadePopularDelta);
        BlockadePopularDays = p.General(GeneralParam.BlockadePopularDays);
        BlockadeUnpopularDelta = p.General(GeneralParam.BlockadeUnpopularDelta);
        BlockadeUnpopularDays = p.General(GeneralParam.BlockadeUnpopularDays);
        UprisingSupportDelta = p.General(GeneralParam.UprisingSupportDelta);
        UprisingSupportDays = p.General(GeneralParam.UprisingSupportDays);
        SuppressDays = p.General(GeneralParam.SuppressDays);
        SuppressVariance = p.General(GeneralParam.SuppressVariance);
        UprisingIncidentDays = p.General(GeneralParam.UprisingIncidentDays);
        UprisingIncidentVariance = p.General(GeneralParam.UprisingIncidentVariance);
        InformantDays = p.General(GeneralParam.InformantDays);
        InformantVariance = p.General(GeneralParam.InformantVariance);
        CivilianBombardSupportDelta = p.General(GeneralParam.CivilianBombardSupportDelta);
        UprisingRollAdd = p.General(GeneralParam.UprisingRollAdd);
        UprisingRollRoll = p.General(GeneralParam.UprisingRollRoll);
        InformantAdd = p.General(GeneralParam.InformantAdd);
        InformantRoll = p.General(GeneralParam.InformantRoll);
        RawMaterialsMin = p.General(GeneralParam.RawMaterialsMin);
        RawMaterialsMax = p.General(GeneralParam.RawMaterialsMax);
        EnergyMin = p.General(GeneralParam.EnergyMin);
        EnergyMax = p.General(GeneralParam.EnergyMax);
        ResourceLossFactor = p.General(GeneralParam.ResourceLossFactor);
        DisasterChance = p.General(GeneralParam.DisasterChance);
        DisasterDays = p.General(GeneralParam.DisasterDays);
        DisasterVariance = p.General(GeneralParam.DisasterVariance);
        ResourceEventDays = p.General(GeneralParam.ResourceEventDays);
        ResourceEventVariance = p.General(GeneralParam.ResourceEventVariance);
        CoreEnergyAdd = p.General(GeneralParam.CoreEnergyAdd);
        CoreEnergyRoll = p.General(GeneralParam.CoreEnergyRoll);
        CoreRawMaterialsAdd = p.General(GeneralParam.CoreRawMaterialsAdd);
        CoreRawMaterialsRoll = p.General(GeneralParam.CoreRawMaterialsRoll);
        RimEnergyAdd = p.General(GeneralParam.RimEnergyAdd);
        RimEnergyFirstRoll = p.General(GeneralParam.RimEnergyFirstRoll);
        RimEnergySecondRoll = p.General(GeneralParam.RimEnergySecondRoll);
        RimRawMaterialsAdd = p.General(GeneralParam.RimRawMaterialsAdd);
        RimRawMaterialsRoll = p.General(GeneralParam.RimRawMaterialsRoll);
        CorePopulatedChance = p.General(GeneralParam.CorePopulatedChance);
        RimPopulatedChance = p.General(GeneralParam.RimPopulatedChance);
        SmugglingMaxSupport = p.General(GeneralParam.SmugglingMaxSupport);
        SmugglingLowRate = p.General(GeneralParam.SmugglingLowRate);
        SmugglingMidSupport = p.General(GeneralParam.SmugglingMidSupport);
        SmugglingMidRate = p.General(GeneralParam.SmugglingMidRate);
        SmugglingHighSupport = p.General(GeneralParam.SmugglingHighSupport);
        SmugglingHighRate = p.General(GeneralParam.SmugglingHighRate);
        SupportControlShare = p.General(GeneralParam.SupportControlShare);
        GarrisonSupportThreshold = p.General(GeneralParam.GarrisonSupportThreshold);
        GarrisonSupportPerTroop = p.General(GeneralParam.GarrisonSupportPerTroop);
        ProductionModifierBase = p.General(GeneralParam.ProductionModifierBase);
        NeutralCoreSupportRoll = p.General(GeneralParam.NeutralCoreSupportRoll);
        RimSupportRoll = p.General(GeneralParam.RimSupportRoll);
        CoreMineFactor = p.General(GeneralParam.CoreMineFactor);
        RimMineFactor = p.General(GeneralParam.RimMineFactor);
    }

    /// <summary>Hyperdrive modifier (percent) of a travelling object without its own.</summary>
    public int HyperdriveModifier { get; }
    /// <summary>Divisor of a defence's attack strength in the assault fire chance.</summary>
    public int AssaultFireDivisor { get; }
    /// <summary>Divisor used for duel leadership.</summary>
    public int DuelLeadershipDivisor { get; }
    /// <summary>Random range of the duel roll.</summary>
    public int DuelRoll { get; }
    /// <summary>Duel values at or below this kill the attacking troop.</summary>
    public int DuelAttackerLoss { get; }
    /// <summary>Duel values at or above this kill the defending troop.</summary>
    public int DuelDefenderLoss { get; }
    /// <summary>Percent chance of collateral damage.</summary>
    public int CollateralDamageChance { get; }
    /// <summary>Divisor of the system general's leadership in the defending ships' fire.</summary>
    public int DefenseLeadershipDivisor { get; }
    /// <summary>Divisor used for bombard leadership.</summary>
    public int BombardLeadershipDivisor { get; }
    /// <summary>Lowest value of bombard hit.</summary>
    public int BombardHitMin { get; }
    /// <summary>Highest value of bombard hit.</summary>
    public int BombardHitMax { get; }
    /// <summary>Defense value of energy bombard.</summary>
    public int EnergyBombardDefense { get; }
    /// <summary>Defense value of raw material bombard.</summary>
    public int RawMaterialBombardDefense { get; }
    /// <summary>Chance per minor character on a destroyed planet to be wounded.</summary>
    public int DestroyedPlanetWoundChance { get; }
    /// <summary>Highest level of one critical damage kind.</summary>
    public int CriticalDamageLimit { get; }
    /// <summary>Random range of the critical hit roll.</summary>
    public int CriticalHitRoll { get; }
    /// <summary>Rule value: critical hit threshold.</summary>
    public int CriticalHitThreshold { get; }
    /// <summary>Random range of the critical kind roll.</summary>
    public int CriticalKindRoll { get; }
    /// <summary>Base number of days of the capital ship fast repair timer.</summary>
    public int CapitalShipFastRepairDays { get; }
    /// <summary>Base number of days of the capital ship repair timer.</summary>
    public int CapitalShipRepairDays { get; }
    /// <summary>Force at or above which a character heals fast.</summary>
    public int FastHealForce { get; }
    /// <summary>Base number of days of the fast heal timer.</summary>
    public int FastHealDays { get; }
    /// <summary>Base number of days of the heal timer.</summary>
    public int HealDays { get; }
    /// <summary>Rule value: fast heal amount.</summary>
    public int FastHealAmount { get; }
    /// <summary>Rule value: heal amount.</summary>
    public int HealAmount { get; }
    /// <summary>Lowest injury chance of a foiled mission member.</summary>
    public int MissionInjuryMinChance { get; }
    /// <summary>Fixed amount added to the mission injury roll.</summary>
    public int MissionInjuryAdd { get; }
    /// <summary>Random range of the mission injury roll.</summary>
    public int MissionInjuryRoll { get; }
    /// <summary>Lowest injury chance of a character on a lost ship.</summary>
    public int ShipLossInjuryMinChance { get; }
    /// <summary>Fixed amount added to the ship loss injury roll.</summary>
    public int ShipLossInjuryAdd { get; }
    /// <summary>Random range of the ship loss injury roll.</summary>
    public int ShipLossInjuryRoll { get; }
    /// <summary>Lowest percent chance of duel wound.</summary>
    public int DuelWoundMinChance { get; }
    /// <summary>Fixed amount added to the duel wound roll.</summary>
    public int DuelWoundAdd { get; }
    /// <summary>Random range of the duel wound roll.</summary>
    public int DuelWoundRoll { get; }
    /// <summary>Chance (and first roll) of the wound an assassination deals.</summary>
    public int AssassinationWoundChance { get; }
    /// <summary>Fixed amount added to the assassination wound roll.</summary>
    public int AssassinationWoundAdd { get; }
    /// <summary>Random range of the assassination wound roll.</summary>
    public int AssassinationWoundRoll { get; }
    /// <summary>Chance that a wounded minor character dies.</summary>
    public int MinorDeathChance { get; }
    /// <summary>Skill gain of duel combat.</summary>
    public int DuelCombatGain { get; }
    /// <summary>Force at or above which a Jedi trainer discovers Force users.</summary>
    public int ForceDiscoveryMinForce { get; }
    /// <summary>Rule value: Jedi teacher minimum Force.</summary>
    public int JediTeacherMinForce { get; }
    /// <summary>Base number of days of the Force discovery timer.</summary>
    public int ForceDiscoveryDays { get; }
    /// <summary>Random variance in days of the Force discovery timer.</summary>
    public int ForceDiscoveryVariance { get; }
    /// <summary>Base number of days of the escape timer.</summary>
    public int EscapeDays { get; }
    /// <summary>Random variance in days of the escape timer.</summary>
    public int EscapeVariance { get; }
    /// <summary>Percent of the Force gap Luke gains when meeting Vader.</summary>
    public int LukeVaderForcePercent { get; }
    /// <summary>Percent used for Luke Palpatine Force.</summary>
    public int LukePalpatineForcePercent { get; }
    /// <summary>Percent used for Leia Vader Force.</summary>
    public int LeiaVaderForcePercent { get; }
    /// <summary>Percent used for Leia Palpatine Force.</summary>
    public int LeiaPalpatineForcePercent { get; }
    /// <summary>Leadership bonus (percent) of Empire characters while the Emperor is at Coruscant.</summary>
    public int EmperorLeadershipBonus { get; }
    /// <summary>Luke is wounded by learning his heritage while his Force is below this.</summary>
    public int HeritageWoundMaxForce { get; }
    /// <summary>Rule value: final battle minimum Force.</summary>
    public int FinalBattleMinForce { get; }
    /// <summary>Fixed amount added to the heritage wound roll.</summary>
    public int HeritageWoundAdd { get; }
    /// <summary>Random range of the heritage wound roll.</summary>
    public int HeritageWoundRoll { get; }
    /// <summary>Skill gain of Luke evasion Force.</summary>
    public int LukeEvasionForceGain { get; }
    /// <summary>Skill gain of Leia evasion Force.</summary>
    public int LeiaEvasionForceGain { get; }
    /// <summary>Hyperdrive modifier (percent) of a mission while Han Solo resolves.</summary>
    public int HanHyperdriveModifier { get; }
    /// <summary>Smallest gain of Luke Vader Force.</summary>
    public int LukeVaderForceMinGain { get; }
    /// <summary>Smallest gain of Luke Palpatine Force.</summary>
    public int LukePalpatineForceMinGain { get; }
    /// <summary>Smallest gain of Leia Vader Force.</summary>
    public int LeiaVaderForceMinGain { get; }
    /// <summary>Smallest gain of Leia Palpatine Force.</summary>
    public int LeiaPalpatineForceMinGain { get; }
    /// <summary>Offset of foil key.</summary>
    public int FoilKeyOffset { get; }
    /// <summary>Lowest Force of a character a mission team can meet.</summary>
    public int ForceEncounterMinForce { get; }
    /// <summary>Offset of Force detection.</summary>
    public int ForceDetectionOffset { get; }
    /// <summary>Percent used for decoy key.</summary>
    public int DecoyKeyPercent { get; }
    /// <summary>Percent used for foil key.</summary>
    public int FoilKeyPercent { get; }
    /// <summary>Percent of a mine or refinery's capacity per cycle step.</summary>
    public int CycleCapacityPercent { get; }
    /// <summary>Base number of days of the fighter fast repair timer.</summary>
    public int FighterFastRepairDays { get; }
    /// <summary>Base number of days of the fighter repair timer.</summary>
    public int FighterRepairDays { get; }
    /// <summary>Distance unit of travel time.</summary>
    public int TravelDistanceDivisor { get; }
    /// <summary>Per-step amount of destroyed planet rim.</summary>
    public int DestroyedPlanetRimDelta { get; }
    /// <summary>Limit that destroyed planet rim stops at.</summary>
    public int DestroyedPlanetRimLimit { get; }
    /// <summary>Per-step amount of destroyed planet core.</summary>
    public int DestroyedPlanetCoreDelta { get; }
    /// <summary>Limit that destroyed planet core stops at.</summary>
    public int DestroyedPlanetCoreLimit { get; }
    /// <summary>Per-step amount of headquarters loss.</summary>
    public int HqLossDelta { get; }
    /// <summary>Limit that headquarters loss stops at.</summary>
    public int HqLossLimit { get; }
    /// <summary>Percent chance of Alliance fleet at Yavin.</summary>
    public int AllianceFleetAtYavinChance { get; }
    /// <summary>First key of the seeded Yavin units range.</summary>
    public int YavinUnitsFirstKey { get; }
    /// <summary>Last key of the seeded Yavin units range.</summary>
    public int YavinUnitsLastKey { get; }
    /// <summary>First key of the seeded headquarters units range.</summary>
    public int HqUnitsFirstKey { get; }
    /// <summary>Last key of the seeded headquarters units range.</summary>
    public int HqUnitsLastKey { get; }
    /// <summary>First key of the seeded Coruscant units range.</summary>
    public int CoruscantUnitsFirstKey { get; }
    /// <summary>Last key of the seeded Coruscant units range.</summary>
    public int CoruscantUnitsLastKey { get; }
    /// <summary>First key of the seeded Alliance fleet units range.</summary>
    public int AllianceFleetUnitsFirstKey { get; }
    /// <summary>Last key of the seeded Alliance fleet units range.</summary>
    public int AllianceFleetUnitsLastKey { get; }
    /// <summary>First key of the seeded Empire fleet units range.</summary>
    public int EmpireFleetUnitsFirstKey { get; }
    /// <summary>Last key of the seeded Empire fleet units range.</summary>
    public int EmpireFleetUnitsLastKey { get; }
    /// <summary>First key of the seeded headquarters facilities range.</summary>
    public int HqFacilitiesFirstKey { get; }
    /// <summary>Last key of the seeded headquarters facilities range.</summary>
    public int HqFacilitiesLastKey { get; }
    /// <summary>First key of the seeded Coruscant facilities range.</summary>
    public int CoruscantFacilitiesFirstKey { get; }
    /// <summary>Last key of the seeded Coruscant facilities range.</summary>
    public int CoruscantFacilitiesLastKey { get; }
    /// <summary>Divisor used for battle support.</summary>
    public int BattleSupportDivisor { get; }
    /// <summary>Divisor used for uprising leadership.</summary>
    public int UprisingLeadershipDivisor { get; }
    /// <summary>Per-step amount of incite support.</summary>
    public int InciteSupportDelta { get; }
    /// <summary>Base number of days of the Dagobah timer.</summary>
    public int DagobahDays { get; }
    /// <summary>Random variance in days of the Dagobah timer.</summary>
    public int DagobahVariance { get; }
    /// <summary>Base number of days of the bounty hunters timer.</summary>
    public int BountyHuntersDays { get; }
    /// <summary>Random variance in days of the bounty hunters timer.</summary>
    public int BountyHuntersVariance { get; }
    /// <summary>Percent chance of bounty hunters.</summary>
    public int BountyHuntersChance { get; }
    /// <summary>Luke wins the final battle at or above this Force.</summary>
    public int FinalBattleWinForce { get; }
    /// <summary>Fixed amount added to the final battle wound roll.</summary>
    public int FinalBattleWoundAdd { get; }
    /// <summary>Random range of the final battle wound roll.</summary>
    public int FinalBattleWoundRoll { get; }
    /// <summary>Divisor used for palace espionage.</summary>
    public int PalaceEspionageDivisor { get; }
    /// <summary>Divisor used for palace combat.</summary>
    public int PalaceCombatDivisor { get; }
    /// <summary>Skill gain of diplomacy skill.</summary>
    public int DiplomacySkillGain { get; }
    /// <summary>Skill gain of espionage skill.</summary>
    public int EspionageSkillGain { get; }
    /// <summary>Skill gain of research skill.</summary>
    public int ResearchSkillGain { get; }
    /// <summary>Skill gain of recruitment skill.</summary>
    public int RecruitmentSkillGain { get; }
    /// <summary>Skill gain of incite skill.</summary>
    public int InciteSkillGain { get; }
    /// <summary>Skill gain of subdue skill.</summary>
    public int SubdueSkillGain { get; }
    /// <summary>Skill gain of rescue skill.</summary>
    public int RescueSkillGain { get; }
    /// <summary>Skill gain of abduction skill.</summary>
    public int AbductionSkillGain { get; }
    /// <summary>Skill gain of assassination skill.</summary>
    public int AssassinationSkillGain { get; }
    /// <summary>Skill gain of sabotage espionage.</summary>
    public int SabotageEspionageGain { get; }
    /// <summary>Skill gain of sabotage combat.</summary>
    public int SabotageCombatGain { get; }
    /// <summary>Skill gain of Death Star sabotage espionage.</summary>
    public int DeathStarSabotageEspionageGain { get; }
    /// <summary>Skill gain of Death Star sabotage combat.</summary>
    public int DeathStarSabotageCombatGain { get; }
    /// <summary>Skill gain of Han rescue espionage.</summary>
    public int HanRescueEspionageGain { get; }
    /// <summary>Skill gain of Han rescue combat.</summary>
    public int HanRescueCombatGain { get; }
    /// <summary>Fixed amount added to the research points roll.</summary>
    public int ResearchPointsAdd { get; }
    /// <summary>Random range of the research points roll.</summary>
    public int ResearchPointsRoll { get; }
    /// <summary>Highest Force gain in Jedi training, percent of the gap to the teacher.</summary>
    public int JediTrainingForcePercent { get; }
    /// <summary>Force gain (percent) of a completed Dagobah training.</summary>
    public int DagobahForcePercent { get; }
    /// <summary>Days per percent of Force gain of an interrupted Dagobah training.</summary>
    public int DagobahDaysPerPercent { get; }
    /// <summary>Fixed amount added to the espionage reveal roll.</summary>
    public int EspionageRevealAdd { get; }
    /// <summary>Random range of the espionage reveal roll.</summary>
    public int EspionageRevealRoll { get; }
    /// <summary>Fixed amount added to the Coruscant reveal roll.</summary>
    public int CoruscantRevealAdd { get; }
    /// <summary>Random range of the Coruscant reveal roll.</summary>
    public int CoruscantRevealRoll { get; }
    /// <summary>Fixed amount added to the headquarters reveal roll.</summary>
    public int HqRevealAdd { get; }
    /// <summary>Random range of the headquarters reveal roll.</summary>
    public int HqRevealRoll { get; }
    /// <summary>Fixed amount added to the diplomacy own support roll.</summary>
    public int DiplomacyOwnSupportAdd { get; }
    /// <summary>Random range of the diplomacy own support roll.</summary>
    public int DiplomacyOwnSupportRoll { get; }
    /// <summary>Fixed amount added to the diplomacy neutral support roll.</summary>
    public int DiplomacyNeutralSupportAdd { get; }
    /// <summary>Random range of the diplomacy neutral support roll.</summary>
    public int DiplomacyNeutralSupportRoll { get; }
    /// <summary>Fixed amount added to the subdue own support roll.</summary>
    public int SubdueOwnSupportAdd { get; }
    /// <summary>Random range of the subdue own support roll.</summary>
    public int SubdueOwnSupportRoll { get; }
    /// <summary>Fixed amount added to the subdue neutral support roll.</summary>
    public int SubdueNeutralSupportAdd { get; }
    /// <summary>Random range of the subdue neutral support roll.</summary>
    public int SubdueNeutralSupportRoll { get; }
    /// <summary>Base number of days of the maintenance enforcement timer.</summary>
    public int MaintenanceEnforcementDays { get; }
    /// <summary>Base number of days of the research timer.</summary>
    public int ResearchDays { get; }
    /// <summary>Random variance in days of the research timer.</summary>
    public int ResearchVariance { get; }
    /// <summary>Divisor (and troop factor) of support effects near the Death Star.</summary>
    public int DeathStarSupportDivisor { get; }
    /// <summary>Divisor used for Death Star support change.</summary>
    public int DeathStarSupportChangeDivisor { get; }
    /// <summary>Factor of uprising garrison.</summary>
    public int UprisingGarrisonFactor { get; }
    /// <summary>Planetary shields that block a bombardment.</summary>
    public int BombardShieldCount { get; }
    /// <summary>Penalty of blockade ship.</summary>
    public int BlockadeShipPenalty { get; }
    /// <summary>Penalty of blockade fighter.</summary>
    public int BlockadeFighterPenalty { get; }
    /// <summary>Penalty of smuggling ship.</summary>
    public int SmugglingShipPenalty { get; }
    /// <summary>Penalty of smuggling fighter.</summary>
    public int SmugglingFighterPenalty { get; }
    /// <summary>Penalty of smuggling troop.</summary>
    public int SmugglingTroopPenalty { get; }
    /// <summary>Per-step amount of low support.</summary>
    public int LowSupportDelta { get; }
    /// <summary>Rule value: low support threshold.</summary>
    public int LowSupportThreshold { get; }
    /// <summary>Per-step amount of garrison support.</summary>
    public int GarrisonSupportDelta { get; }
    /// <summary>Base number of days of the garrison support timer.</summary>
    public int GarrisonSupportDays { get; }
    /// <summary>Per-step amount of blockade popular.</summary>
    public int BlockadePopularDelta { get; }
    /// <summary>Base number of days of the blockade popular timer.</summary>
    public int BlockadePopularDays { get; }
    /// <summary>Per-step amount of blockade unpopular.</summary>
    public int BlockadeUnpopularDelta { get; }
    /// <summary>Base number of days of the blockade unpopular timer.</summary>
    public int BlockadeUnpopularDays { get; }
    /// <summary>Per-step amount of uprising support.</summary>
    public int UprisingSupportDelta { get; }
    /// <summary>Base number of days of the uprising support timer.</summary>
    public int UprisingSupportDays { get; }
    /// <summary>Base number of days of the suppress timer.</summary>
    public int SuppressDays { get; }
    /// <summary>Random variance in days of the suppress timer.</summary>
    public int SuppressVariance { get; }
    /// <summary>Base number of days of the uprising incident timer.</summary>
    public int UprisingIncidentDays { get; }
    /// <summary>Random variance in days of the uprising incident timer.</summary>
    public int UprisingIncidentVariance { get; }
    /// <summary>Base number of days of the informant timer.</summary>
    public int InformantDays { get; }
    /// <summary>Random variance in days of the informant timer.</summary>
    public int InformantVariance { get; }
    /// <summary>Per-step amount of civilian bombard support.</summary>
    public int CivilianBombardSupportDelta { get; }
    /// <summary>Fixed amount added to the uprising roll.</summary>
    public int UprisingRollAdd { get; }
    /// <summary>Random range of the uprising roll.</summary>
    public int UprisingRollRoll { get; }
    /// <summary>Fixed amount added to the informant roll.</summary>
    public int InformantAdd { get; }
    /// <summary>Random range of the informant roll.</summary>
    public int InformantRoll { get; }
    /// <summary>Lowest value of raw materials.</summary>
    public int RawMaterialsMin { get; }
    /// <summary>Highest value of raw materials.</summary>
    public int RawMaterialsMax { get; }
    /// <summary>Lowest value of energy.</summary>
    public int EnergyMin { get; }
    /// <summary>Highest value of energy.</summary>
    public int EnergyMax { get; }
    /// <summary>Factor of resource loss.</summary>
    public int ResourceLossFactor { get; }
    /// <summary>Percent chance of disaster.</summary>
    public int DisasterChance { get; }
    /// <summary>Base number of days of the disaster timer.</summary>
    public int DisasterDays { get; }
    /// <summary>Random variance in days of the disaster timer.</summary>
    public int DisasterVariance { get; }
    /// <summary>Base number of days of the resource event timer.</summary>
    public int ResourceEventDays { get; }
    /// <summary>Random variance in days of the resource event timer.</summary>
    public int ResourceEventVariance { get; }
    /// <summary>Fixed amount added to the core energy roll.</summary>
    public int CoreEnergyAdd { get; }
    /// <summary>Random range of the core energy roll.</summary>
    public int CoreEnergyRoll { get; }
    /// <summary>Fixed amount added to the core raw materials roll.</summary>
    public int CoreRawMaterialsAdd { get; }
    /// <summary>Random range of the core raw materials roll.</summary>
    public int CoreRawMaterialsRoll { get; }
    /// <summary>Fixed amount added to the rim energy roll.</summary>
    public int RimEnergyAdd { get; }
    /// <summary>Random range of the rim energy first roll.</summary>
    public int RimEnergyFirstRoll { get; }
    /// <summary>Random range of the rim energy second roll.</summary>
    public int RimEnergySecondRoll { get; }
    /// <summary>Fixed amount added to the rim raw materials roll.</summary>
    public int RimRawMaterialsAdd { get; }
    /// <summary>Random range of the rim raw materials roll.</summary>
    public int RimRawMaterialsRoll { get; }
    /// <summary>Percent chance of core populated.</summary>
    public int CorePopulatedChance { get; }
    /// <summary>Percent chance of rim populated.</summary>
    public int RimPopulatedChance { get; }
    /// <summary>Highest owner support at which smuggling happens.</summary>
    public int SmugglingMaxSupport { get; }
    /// <summary>Rate of smuggling low.</summary>
    public int SmugglingLowRate { get; }
    /// <summary>Support level of smuggling mid.</summary>
    public int SmugglingMidSupport { get; }
    /// <summary>Rate of smuggling mid.</summary>
    public int SmugglingMidRate { get; }
    /// <summary>Support level of smuggling high.</summary>
    public int SmugglingHighSupport { get; }
    /// <summary>Rate of smuggling high.</summary>
    public int SmugglingHighRate { get; }
    /// <summary>Support share that gives a side support control.</summary>
    public int SupportControlShare { get; }
    /// <summary>Support share below which a system needs a garrison.</summary>
    public int GarrisonSupportThreshold { get; }
    /// <summary>Support per garrison troop (negative).</summary>
    public int GarrisonSupportPerTroop { get; }
    /// <summary>Base value of production modifier.</summary>
    public int ProductionModifierBase { get; }
    /// <summary>Random range of the neutral core support roll.</summary>
    public int NeutralCoreSupportRoll { get; }
    /// <summary>Random range of the rim support roll.</summary>
    public int RimSupportRoll { get; }
    /// <summary>Factor of core mine.</summary>
    public int CoreMineFactor { get; }
    /// <summary>Factor of rim mine.</summary>
    public int RimMineFactor { get; }

    /// <summary>SDPRTB values of one side. Alliance and Empire have their own; other owners give zeros.</summary>
    public SideSettings For(Owner side) => side switch
    {
        Owner.Alliance => _alliance,
        Owner.Empire => _empire,
        _ => _none
    };
}

/// <summary>SDPRTB values of one side in the settings column, read once from a Params.</summary>
public sealed class SideSettings
{
    internal SideSettings(Params p, Owner side)
    {
        MinorCharactersSmall = p.Side(SideParam.MinorCharactersSmall, side);
        MinorCharactersMedium = p.Side(SideParam.MinorCharactersMedium, side);
        MinorCharactersLarge = p.Side(SideParam.MinorCharactersLarge, side);
        RimBombardDelta = p.Side(SideParam.RimBombardDelta, side);
        RimBombardLimit = p.Side(SideParam.RimBombardLimit, side);
        CoreBombardDelta = p.Side(SideParam.CoreBombardDelta, side);
        CoreBombardLimit = p.Side(SideParam.CoreBombardLimit, side);
        BattleWaveLimit = p.Side(SideParam.BattleWaveLimit, side);
        BattleWaveMaxDelta = p.Side(SideParam.BattleWaveMaxDelta, side);
        BattleWinnerBase = p.Side(SideParam.BattleWinnerBase, side);
        BattleWinnerScale = p.Side(SideParam.BattleWinnerScale, side);
        BattleLoserBase = p.Side(SideParam.BattleLoserBase, side);
        BattleLoserScale = p.Side(SideParam.BattleLoserScale, side);
        OwnerChangeDelta = p.Side(SideParam.OwnerChangeDelta, side);
        OwnerChangeLimit = p.Side(SideParam.OwnerChangeLimit, side);
        CoruscantOwnerChangeDelta = p.Side(SideParam.CoruscantOwnerChangeDelta, side);
        CoruscantOwnerChangeLimit = p.Side(SideParam.CoruscantOwnerChangeLimit, side);
        StartingUnitBudgetSmall = p.Side(SideParam.StartingUnitBudgetSmall, side);
        StartingUnitBudgetMedium = p.Side(SideParam.StartingUnitBudgetMedium, side);
        StartingUnitBudgetLarge = p.Side(SideParam.StartingUnitBudgetLarge, side);
        MilitaryGainedDelta = p.Side(SideParam.MilitaryGainedDelta, side);
        MilitaryGainedLimit = p.Side(SideParam.MilitaryGainedLimit, side);
        MilitaryLostDelta = p.Side(SideParam.MilitaryLostDelta, side);
        MilitaryLostLimit = p.Side(SideParam.MilitaryLostLimit, side);
        MilitaryKeptDelta = p.Side(SideParam.MilitaryKeptDelta, side);
        MilitaryKeptLimit = p.Side(SideParam.MilitaryKeptLimit, side);
        SetupLoyalShare = p.Side(SideParam.SetupLoyalShare, side);
        SetupDisloyalShare = p.Side(SideParam.SetupDisloyalShare, side);
        LoyalSupportAdd = p.Side(SideParam.LoyalSupportAdd, side);
        LoyalSupportRoll = p.Side(SideParam.LoyalSupportRoll, side);
        DisloyalSupportAdd = p.Side(SideParam.DisloyalSupportAdd, side);
        DisloyalSupportRoll = p.Side(SideParam.DisloyalSupportRoll, side);
    }

    /// <summary>Minor characters placed in a small galaxy.</summary>
    public int MinorCharactersSmall { get; }
    /// <summary>Minor characters placed in a medium galaxy.</summary>
    public int MinorCharactersMedium { get; }
    /// <summary>Minor characters placed in a large galaxy.</summary>
    public int MinorCharactersLarge { get; }
    /// <summary>Minor characters placed for galaxy size 1 (small), 2 (medium) or 3 (large).</summary>
    public int MinorCharacters(int galaxySize) =>
        BySize(galaxySize, MinorCharactersSmall, MinorCharactersMedium, MinorCharactersLarge);
    /// <summary>Per-step amount of rim bombard.</summary>
    public int RimBombardDelta { get; }
    /// <summary>Limit that rim bombard stops at.</summary>
    public int RimBombardLimit { get; }
    /// <summary>Per-step amount of core bombard.</summary>
    public int CoreBombardDelta { get; }
    /// <summary>Limit that core bombard stops at.</summary>
    public int CoreBombardLimit { get; }
    /// <summary>Limit that battle wave stops at.</summary>
    public int BattleWaveLimit { get; }
    /// <summary>Per-step amount of battle wave maximum.</summary>
    public int BattleWaveMaxDelta { get; }
    /// <summary>Base value of battle winner.</summary>
    public int BattleWinnerBase { get; }
    /// <summary>Scale of battle winner.</summary>
    public int BattleWinnerScale { get; }
    /// <summary>Base value of battle loser.</summary>
    public int BattleLoserBase { get; }
    /// <summary>Scale of battle loser.</summary>
    public int BattleLoserScale { get; }
    /// <summary>Per-step amount of owner change.</summary>
    public int OwnerChangeDelta { get; }
    /// <summary>Limit that owner change stops at.</summary>
    public int OwnerChangeLimit { get; }
    /// <summary>Per-step amount of Coruscant owner change.</summary>
    public int CoruscantOwnerChangeDelta { get; }
    /// <summary>Limit that Coruscant owner change stops at.</summary>
    public int CoruscantOwnerChangeLimit { get; }
    /// <summary>Starting unit budget (percent of free maintenance) in a small galaxy.</summary>
    public int StartingUnitBudgetSmall { get; }
    /// <summary>Starting unit budget (percent of free maintenance) in a medium galaxy.</summary>
    public int StartingUnitBudgetMedium { get; }
    /// <summary>Starting unit budget (percent of free maintenance) in a large galaxy.</summary>
    public int StartingUnitBudgetLarge { get; }
    /// <summary>Starting unit budget for galaxy size 1 (small), 2 (medium) or 3 (large).</summary>
    public int StartingUnitBudget(int galaxySize) =>
        BySize(galaxySize, StartingUnitBudgetSmall, StartingUnitBudgetMedium, StartingUnitBudgetLarge);

    /// <summary>The value for galaxy size 1 (small), 2 (medium) or 3 (large); 0 for any other size.</summary>
    static int BySize(int galaxySize, int small, int medium, int large) => galaxySize switch
    {
        1 => small,
        2 => medium,
        3 => large,
        _ => 0
    };

    /// <summary>Per-step amount of military gained.</summary>
    public int MilitaryGainedDelta { get; }
    /// <summary>Limit that military gained stops at.</summary>
    public int MilitaryGainedLimit { get; }
    /// <summary>Per-step amount of military lost.</summary>
    public int MilitaryLostDelta { get; }
    /// <summary>Limit that military lost stops at.</summary>
    public int MilitaryLostLimit { get; }
    /// <summary>Per-step amount of military kept.</summary>
    public int MilitaryKeptDelta { get; }
    /// <summary>Limit that military kept stops at.</summary>
    public int MilitaryKeptLimit { get; }
    /// <summary>
    /// Share (percent) of core systems a side controls loyally at setup. Meaning in the original is unknown.
    /// </summary>
    public int SetupLoyalShare { get; }
    /// <summary>Setup share (percent) paired with SetupLoyalShare. Meaning in the original is unknown.</summary>
    public int SetupDisloyalShare { get; }
    /// <summary>Fixed amount added to the loyal support roll.</summary>
    public int LoyalSupportAdd { get; }
    /// <summary>Random range of the loyal support roll.</summary>
    public int LoyalSupportRoll { get; }
    /// <summary>Fixed amount added to the disloyal support roll.</summary>
    public int DisloyalSupportAdd { get; }
    /// <summary>Random range of the disloyal support roll.</summary>
    public int DisloyalSupportRoll { get; }
}

/// <summary>TB threshold lookup.</summary>
public static class TableLookup
{
    /// <summary>
    /// The entry before the first one with Key &gt; x (clamped to the first / last entry); null for an empty table.
    /// </summary>
    public static T? Threshold<T>(IReadOnlyList<T> entries, Func<T, int> key, int x) where T : class
    {
        int i = ThresholdIndex(entries, key, x);
        return i < 0 ? null : entries[i];
    }

    /// <summary>Threshold lookup over plain table entries.</summary>
    public static TableEntry? Threshold(IReadOnlyList<TableEntry> entries, int x)
    {
        int i = ThresholdIndex(entries, e => e.Key, x);
        return i < 0 ? null : entries[i];
    }

    /// <summary>Index of the threshold entry; -1 for an empty table.</summary>
    static int ThresholdIndex<T>(IReadOnlyList<T> entries, Func<T, int> key, int x)
    {
        if (entries.Count == 0)
        {
            return -1;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (key(entries[i]) > x)
            {
                return Math.Max(0, i - 1);
            }
        }

        return entries.Count - 1;
    }
}
