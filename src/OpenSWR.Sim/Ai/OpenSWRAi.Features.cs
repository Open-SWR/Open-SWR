using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    /// <summary>
    /// The optional steps, for ablation runs. Predict: every use of the battle predictor; PredictBattle: only the engage-or-withdraw
    /// float (BattleFloat). Doctrine (<see cref="Doctrine"/>) is the five parts: DoctrineProduction (shipyards by role shortfall,
    /// fighters by enemy and hangar room), DoctrineGather (fleets join groups by role), DoctrineTroops (garrison / assault troops by
    /// role), DoctrineDefence (planetary guns and shields), DoctrineFighterYard (one shipyard per carrier group takes only fighter
    /// orders while hangars have room). EconomyFirst, Recruit, CovertExperience, Teams, Intel, Agents, Decoys, ExploreTrial,
    /// ExplorePrior, PoolUseful, EspionageIdle, Swarm, TroopFit, LandGate, Hold, Holdable, Pacify, Guard, Hunt, Siege, HuntStill,
    /// Bombard, Wings, Cascade, RimFirst, LeanCost, AssaultTroops, Generals, WideDiplomacy, EnergyClaims, AssaultPrice, ContestedGenerals, CapitalDefence, FleetHunt, Blockades, SiegeHq, HuntMothma, UsableKeep, VaderAbduct, WideDrops, VaderPicket, LateAnnex, HqQuiet, TroopReach, HqPin, LukeEarly, FitShare, Warden, FitSwap, SiegeLean, MilitaryBombard, StuckDrops, CapitalShields, DropLoad, FillGarrisons, CapitalTroops, TroopLedger, BlockadeOdds, Bolster, StockYards, MothmaSiege, DropScout, TrackSpies, JointLanding, SiegeClear, DropTrips, StationBombard, Transfer, IdleGenerals, MothmaChase, VaderRide, IdleRide, LukeRide, JailGenerals, RodGenerals, PalpatineCover, MothmaRefuge, YardTargets, EarlyBlockades, BlockadeThird, SiegeNoBlockade, RaceNeutrals, YardBlockades, HqRuins, OrbitAdmirals, BlockadeProof, JoinRelease, SquadAbduct, CapitalHunt, ShoreUp, LateRelease, CapitalRally, RecruitDiplomatsOut, EndgameVader, CommandoSubdue, MajorsLast, RaceFirst, TargetSabotage, NoghriMothma, LateSiegeLean, LateMerge, LateGather, LateTransport, MothmaSquads, LastStandHold, EarlyMerge, LastSweep, LastSweepKeep, TroopFeed, NoghriLuke, LateLandGate, SweepWide, LateEscort, OpeningMerge, NearTroops, LateFit, FightFighters, LateNoInterdictor, HqBlockade, GarrisonFirst, SweepTen and LightLoad are the newer parts; each is described where it is implemented.
    /// </summary>
    public enum V7
    {
        Experience, LateEconomy, Fighters, Watch, Predict, PredictBattle,
        DoctrineProduction, DoctrineGather, DoctrineTroops, DoctrineDefence, DoctrineFighterYard, EconomyFirst,
        Recruit, CovertExperience, Teams, Intel, Agents, Decoys,
        ExploreTrial, ExplorePrior, PoolUseful, EspionageIdle, TroopFit, Swarm, LandGate, Hold, Holdable, Pacify,
        Guard, Hunt, Siege, HuntStill, Bombard, Wings, Cascade, RimFirst, LeanCost, AssaultTroops, Generals, WideDiplomacy, EnergyClaims, AssaultPrice, ContestedGenerals, CapitalDefence, FleetHunt, Blockades, SiegeHq, HuntMothma, UsableKeep, VaderAbduct, WideDrops, VaderPicket, LateAnnex, HqQuiet, TroopReach, HqPin, LukeEarly, FitShare, Warden, FitSwap, SiegeLean, MilitaryBombard, StuckDrops, CapitalShields, DropLoad, FillGarrisons, CapitalTroops, TroopLedger, BlockadeOdds, Bolster, StockYards, MothmaSiege, DropScout, TrackSpies, JointLanding, SiegeClear, DropTrips, StationBombard, Transfer, IdleGenerals, MothmaChase, VaderRide, IdleRide, LukeRide, JailGenerals, RodGenerals, PalpatineCover, MothmaRefuge, YardTargets, EarlyBlockades, BlockadeThird, SiegeNoBlockade, RaceNeutrals, YardBlockades, HqRuins, OrbitAdmirals, BlockadeProof, JoinRelease, SquadAbduct, CapitalHunt, ShoreUp, LateRelease, CapitalRally, RecruitDiplomatsOut, EndgameVader, CommandoSubdue, MajorsLast, RaceFirst, TargetSabotage, NoghriMothma, LateSiegeLean, LateMerge, LateGather, LateTransport, MothmaSquads, LastStandHold, EarlyMerge, LastSweep, LastSweepKeep, TroopFeed, NoghriLuke, LateLandGate, SweepWide, LateEscort, OpeningMerge, NearTroops, LateFit, FightFighters, LateNoInterdictor, HqBlockade, GarrisonFirst, SweepTen, LightLoad,
    }

    /// <summary>
    /// The features of an aimatch command line: comma-separated step names, "all" (<see cref="AllFeatures"/>) and "doctrine"
    /// (<see cref="Doctrine"/>) among them; "none" for no step. Null for an unknown name.
    /// </summary>
    public static ImmutableHashSet<V7>? ParseFeatures(string list)
    {
        if (list.Equals("none", StringComparison.OrdinalIgnoreCase)) return [];
        var set = ImmutableHashSet<V7>.Empty;
        foreach (var name in list.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
            if (name.Equals("all", StringComparison.OrdinalIgnoreCase)) set = set.Union(AllFeatures);
            else if (name.Equals("doctrine", StringComparison.OrdinalIgnoreCase)) set = set.Union(Doctrine);
            else if (Enum.TryParse(name, ignoreCase: true, out V7 f) && Enum.IsDefined(f) && !int.TryParse(name, out _)) set = set.Add(f);
            else return null;
        return set;
    }

    /// <summary>The steps that act only when this AI plays the Empire; as the Alliance the AI plays without them.</summary>
    public static readonly ImmutableHashSet<V7> EmpireOnlyFeatures = [V7.CapitalDefence, V7.FleetHunt, V7.Blockades, V7.SiegeHq, V7.HuntMothma, V7.UsableKeep, V7.VaderAbduct, V7.WideDrops, V7.VaderPicket, V7.LateAnnex, V7.HqQuiet, V7.TroopReach, V7.HqPin, V7.LukeEarly, V7.FitShare, V7.Warden, V7.FitSwap, V7.SiegeLean, V7.MilitaryBombard, V7.StuckDrops, V7.CapitalShields, V7.DropLoad, V7.FillGarrisons, V7.CapitalTroops, V7.TroopLedger, V7.BlockadeOdds, V7.Bolster, V7.StockYards, V7.MothmaSiege, V7.DropScout, V7.TrackSpies, V7.JointLanding, V7.SiegeClear, V7.DropTrips, V7.StationBombard, V7.Transfer, V7.IdleGenerals, V7.MothmaChase, V7.VaderRide, V7.IdleRide, V7.LukeRide, V7.JailGenerals, V7.RodGenerals, V7.PalpatineCover, V7.MothmaRefuge, V7.YardTargets, V7.EarlyBlockades, V7.BlockadeThird, V7.SiegeNoBlockade, V7.RaceNeutrals, V7.YardBlockades, V7.HqRuins, V7.OrbitAdmirals, V7.BlockadeProof, V7.JoinRelease, V7.SquadAbduct, V7.CapitalHunt, V7.ShoreUp, V7.LateRelease, V7.CapitalRally, V7.RecruitDiplomatsOut, V7.EndgameVader, V7.CommandoSubdue, V7.MajorsLast, V7.RaceFirst, V7.TargetSabotage, V7.NoghriMothma, V7.LateSiegeLean, V7.LateMerge, V7.LateGather, V7.LateTransport, V7.MothmaSquads, V7.LastStandHold, V7.EarlyMerge, V7.LastSweep, V7.LastSweepKeep, V7.TroopFeed, V7.NoghriLuke, V7.LateLandGate, V7.SweepWide, V7.LateEscort, V7.OpeningMerge, V7.NearTroops, V7.LateFit, V7.FightFighters, V7.LateNoInterdictor, V7.HqBlockade, V7.GarrisonFirst, V7.SweepTen, V7.LightLoad];

    bool On(V7 f) => Features.Contains(f) && (Side == Owner.Empire || !EmpireOnlyFeatures.Contains(f));
}
