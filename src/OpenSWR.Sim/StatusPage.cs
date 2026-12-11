namespace OpenSWR.Sim;

/// <summary>
/// One row of a status page: label = TEXTSTRA id (0 = none) with an optional ':' appended; value = the TEXTSTRA
/// text <see cref="Text"/> (0 = none) followed by <see cref="Value"/> (numbers, names, "a:b").
/// </summary>
public readonly record struct StatusRow(int Label, string Value = "", int Text = 0, bool Colon = false);

/// <summary>
/// A picture row of the Galaxy Overview / Objectives pages: item id (sort key), GOKRES or STRATEGY picture, text id or
/// text.
/// </summary>
public readonly record struct StatusItem(int Id, int Picture, bool Gokres, int Text, string Value = "");

/// <summary>
/// A built page: title TEXTSTRA id (0 = none), the object rows, the picture rows (Galaxy Overview / Objectives).
/// </summary>
public sealed partial record StatusPage(int Title, List<StatusRow> Rows, List<StatusItem> Items)
{
    /// <summary>The number of critical levels a rate loses (Inferred: 4 steps of damage).</summary>
    const int CriticalLevels = 4;

    /// <summary>Page title ids (TEXTSTRA) by object kind; managers by manufacturing kind.</summary>
    public static class Titles
    {
        /// <summary>Page title ids by object kind.</summary>
        public const int Fleet = 34616, CapitalShip = 34562, Character = 34595, DefenceFacility = 34403,
            Fighter = 34384, Troop = 34405,
            ManufacturingFacility = 34560, StarSystem = 34432, Mission = 34422, SpecialForce = 34416;
        /// <summary>Construction manager title (FacilitiesUnderConstruction in the strategy text).</summary>
        public const int ConstructionManager = 6195;
        /// <summary>Ship manager title (ShipConstruction in the strategy text).</summary>
        public const int ShipManager = 6185;
        /// <summary>Training manager title (TroopsInTraining in the strategy text).</summary>
        public const int TrainingManager = 6193;
    }

    /// <summary>
    /// Label, status and value ids (TEXTSTRA) of the object pages, named by the row they label (Inferred from the value
    /// shown).
    /// </summary>
    public static class Text
    {
        // Shared rows and statuses.
        /// <summary>Shared labels and statuses of the object pages.</summary>
        public const int Status = 34406, Location = 34404, Attached = 34736, Eta = 34662, DayUnit = 14356,
            Maintenance = 34385,
            Yes = 34646, No = 34645, None = 34644, Enroute = 34628, UnderConstruction = 34647, Active = 34659,
            Awaiting = 34632,
            NotAssigned = 34658, OnMission = 34629, Captured = 34630, Injured = 34631;
        /// <summary>Header row with no value (a label only): capacity.</summary>
        public const int CapacityHeader = 34564;
        /// <summary>Header row with no value (a label only): aboard.</summary>
        public const int AboardHeader = 34566;
        // Fleet.
        /// <summary>Fleet page labels.</summary>
        public const int FleetShips = 34624, FighterSquadrons = 14368, Troops = 34565, Characters = 34567,
            DamagedShips = 34625, Hyperdrive = 34387,
            FleetAdmiral = 12358, FleetGeneral = 12360, FleetCommander = 12356;
        // Capital ship.
        /// <summary>Capital ship page labels.</summary>
        public const int ShipClass = 34819, Parent = 34563, Fighters = 34457, Damaged = 34568, HyperdriveRating = 34569,
            Hull = 34576,
            DamageControl = 34577, ShieldRecharge = 34578, ShieldStrength = 34388, TractorBeam = 34579, Speed = 34580,
            Maneuverability = 34390,
            Detection = 34391, WeaponRecharge = 34581, Bombardment = 34582, ArcFore = 34583, ArcAft = 34592,
            ArcStarboard = 34593, ArcPort = 34594,
            Turbolaser = 34584, IonCannon = 34401, LaserCannon = 34585;
        // Character.
        /// <summary>Character page labels.</summary>
        public const int Commanding = 34596, ForceRankBand1 = 34633, ForceRankBand2 = 34640, ForceRankBand3 = 34641,
            ForceRankBand4 = 34642,
            ForceRankBand5 = 34643, ForceRank = 34597, Diplomacy = 34598, Espionage = 34599, Combat = 34600,
            Leadership = 34601,
            TechnicalSkillsHeader = 34608, ShipDesign = 34609, TroopTraining = 34610, FacilityDesign = 34611,
            RankHeader = 34615,
            Admiral = 34435, General = 34433, Commander = 34434;
        // Defence facility, fighter, troop, manufacturing facility.
        /// <summary>Labels of the defence facility, fighter, troop and manufacturing facility pages.</summary>
        public const int AttackStrength = 34393, DefenceShield = 34627, BombardmentDefense = 34409,
            SquadronSize = 34386, FighterSpeed = 34389,
            TorpedoRange = 34392, FighterLaserCannon = 34400, Torpedoes = 34402, TroopAttack = 34407,
            TroopDefense = 34408, TroopDetection = 34417,
            InTraining = 34673, ProcessingRate = 34561;
        // Star system.
        /// <summary>Star system page labels.</summary>
        public const int OwnedByAlliance = 34648, OwnedByEmpire = 34649, NeutralSystem = 34657, PopularSupport = 34436,
            PopularDissent = 34437,
            Energy = 34438, RawMaterials = 34439, FacilitiesHeader = 34440, Mines = 34441, Refineries = 34448,
            Shipyards = 34449,
            TrainingFacilities = 34450, ConstructionYards = 34451, PlanetaryShields = 34452, IonCannons = 34453,
            DeathStarShields = 34454,
            ForcesHeader = 34455, TroopsInSystem = 34456;
        // Mission.
        /// <summary>Mission page label: target.</summary>
        public const int Target = 34423;
        /// <summary>Mission page label: no target.</summary>
        public const int TargetNone = 34087;
        /// <summary>Mission page label: members.</summary>
        public const int Members = 34424;
        /// <summary>Mission page label: decoys.</summary>
        public const int Decoys = 34425;
        // Special force (agent skills).
        /// <summary>Special force page skill label: diplomacy.</summary>
        public const int AgentDiplomacy = 34418;
        /// <summary>Special force page skill label: espionage.</summary>
        public const int AgentEspionage = 34419;
        /// <summary>Special force page skill label: combat.</summary>
        public const int AgentCombat = 34420;
        /// <summary>Special force page skill label: leadership.</summary>
        public const int AgentLeadership = 34421;
        // Manufacturing manager.
        /// <summary>Manufacturing manager page labels.</summary>
        public const int ManagerIdle = 34665, NoFacility = 34674, InProduction = 34672, Queue = 34664,
            CompletionDay = 34661;
    }

    /// <summary>
    /// Objective texts of the Objectives page (TEXTSTRA): the "not yet" and "done" text per side and objective.
    /// </summary>
    public static class ObjectiveText
    {
        /// <summary>Alliance objective texts.</summary>
        public const int AllianceCoruscantNot = 34689, AllianceCoruscantDone = 34690, AlliancePalpatineNot = 34697,
            AlliancePalpatineDone = 34698,
            AllianceVaderNot = 34701, AllianceVaderDone = 34702, AllianceHqNot = 34692, AllianceHqDone = 34695,
            AllianceLukeNot = 34708,
            AllianceLukeDone = 34711, AllianceMothmaNot = 34704, AllianceMothmaDone = 34707;
        /// <summary>Empire objective texts.</summary>
        public const int EmpireHqNot = 34693, EmpireHqDone = 34694, EmpireLukeNot = 34709, EmpireLukeDone = 34710,
            EmpireMothmaNot = 34705,
            EmpireMothmaDone = 34706, EmpireCoruscantNot = 34688, EmpireCoruscantDone = 34691,
            EmpirePalpatineNot = 34696, EmpirePalpatineDone = 34699,
            EmpireVaderNot = 34700, EmpireVaderDone = 34703;
    }

    /// <summary>STRATEGY bitmaps of the Objectives page pictures.</summary>
    public static class ObjectivePicture
    {
        /// <summary>STRATEGY bitmap id of the Coruscant objective picture.</summary>
        public const int Coruscant = 1068;
        /// <summary>STRATEGY bitmap id of the HQ objective picture.</summary>
        public const int Hq = 904;
        /// <summary>STRATEGY bitmap id of the Palpatine objective picture.</summary>
        public const int Palpatine = 11013;
        /// <summary>STRATEGY bitmap id of the Vader objective picture.</summary>
        public const int Vader = 11055;
        /// <summary>STRATEGY bitmap id of the Luke objective picture.</summary>
        public const int Luke = 11028;
        /// <summary>STRATEGY bitmap id of the Mothma objective picture.</summary>
        public const int Mothma = 11032;
    }

    /// <summary>GOKRES pictures of the manager pages: construction, ship, training.</summary>
    public static class ManagerPictures
    {
        /// <summary>GOKRES picture id of the construction manager page.</summary>
        public const int Construction = 263;
        /// <summary>GOKRES picture id of the ship manager page.</summary>
        public const int Ship = 262;
        /// <summary>GOKRES picture id of the training manager page.</summary>
        public const int Training = 264;
    }

    /// <summary>Added to a definition's string number to get its Galaxy Overview picture (GOKRES).</summary>
    const int OverviewPictureOffset = 16384;

    /// <summary>
    /// The page of an object as <paramref name="side"/> sees it (dispatch by family, first match). Values come from the
    /// side's view; enemy objects whose view is frozen show the definition (SD) values for capacities, hull, ratings
    /// and skills (our views keep none of them). <paramref name="name"/> = an object's display name,
    /// <paramref name="definition"/> = a definition's name. Inferred: the damage getters (rates: base * (4 - CH) div 4,
    /// and the shield recharge uses the shield CH counter; hyperdrive: base * (1 - modifier); weapons / bombardment /
    /// damage control: no damage), the commanders (characters inside with CommandKind 1 commander / 2 admiral / 3
    /// general), the ETA (the stored arrival day).
    /// </summary>
    public static StatusPage Build(GameState game, Owner side, GameObject o, Func<GameObject, string> name,
        Func<SdCommon, string> definition)
    {
        var page = new PageBuilder(game, side, o, name, definition);
        GameDefinitions defs = game.Definitions;
        switch (page.ViewFamily)
        {
            case >= Families.Fleet and < Families.Troop:
                return page.FleetPage();
            case >= Families.CapitalShip and < Families.Fighter
                when defs.CapitalShips.FirstOrDefault(r => r.Common.Ref == o.Type) is { } ship:
                return page.CapitalShipPage(ship);
            case >= Families.MajorCharacter and < Families.SpecialForce when o is Character c:
                return page.CharacterPage(c);
            case >= Families.Headquarters and < Families.Shipyard:
                return page.DefenceFacilityPage();
            case >= Families.Fighter and < Families.Headquarters
                when defs.Fighters.FirstOrDefault(r => r.Common.Ref == o.Type) is { } fighter:
                return page.FighterPage(fighter);
            case >= Families.Troop and < Families.CapitalShip
                when defs.Troops.FirstOrDefault(r => r.Common.Ref == o.Type) is { } troop:
                return page.TroopPage(troop);
            case >= Families.Shipyard and < Families.MajorCharacter:
                return page.ManufacturingFacilityPage();
            case >= Families.CoreSystem and < Families.Abode when o is StarSystem s:
                return page.StarSystemPage(s);
            case >= Families.AgentMission and < Families.Sector when o is Mission m:
                return page.MissionPage(m);
            case >= Families.SpecialForce and < Families.Mission
                when defs.SpecialForces.FirstOrDefault(r => r.Common.Ref == o.Type) is { } force:
                return page.SpecialForcePage(force);
            case >= Families.ConstructionManager and < Families.ManagerEnd when o is ManufacturingManager mm:
                return page.ManagerPage(mm);
        }
        return page.Finish(0);
    }

    /// <summary>The page picture of a manager: GOKRES 263 construction, 262 shipyard, 264 training.</summary>
    public static int ManagerPicture(ManufacturingManager m) => m.Kind switch
    {
        ManufacturingKind.Construction => ManagerPictures.Construction,
        ManufacturingKind.Ship => ManagerPictures.Ship,
        _ => ManagerPictures.Training,
    };

    // Galaxy Overview category lists (family ranges [lo, hi)), in call order.
    static readonly (uint Lo, uint Hi)[] Categories =
        [(Families.Headquarters, Families.IonCannon), (Families.ConstructionYard, Families.ManufacturingEnd),
        (Families.DeathStar, Families.Fighter),
         (Families.DeathStarShield, Families.DeathStarShieldEnd), (Families.Fighter, Families.Headquarters),
         (Families.IonCannon, Families.Gun),
         (Families.Mine, Families.Refinery), (Families.PlanetaryShield, Families.DeathStarShield),
         (Families.Refinery, Families.RefineryEnd),
         (Families.Shipyard, Families.TrainingFacility), (Families.SpecialForce, Families.Mission),
         (Families.CapitalShip, Families.DeathStar),
         (Families.TrainingFacility, Families.ConstructionYard), (Families.Troop, Families.CapitalShip),
         (Families.Gun, Families.PlanetaryShield)];

    /// <summary>
    /// Galaxy Overview (side key, AdvisorMenu.GalaxyOverview): the side's real Existing objects per category list,
    /// grouped by definition: one row per group, picture GOKRES (the string number) + 16384, text "count (3 digits)
    /// maintenance sum (4 digits) name"; rows in ascending family (stable within a family). Inferred: definition order
    /// inside a list (first seen).
    /// </summary>
    public static StatusPage Overview(GameState game, Owner side, Func<SdCommon, string> definition)
    {
        var all = game.Created.Cast<GameObject>().Concat(game.Characters).Where(o => o.Owner == side && o.Existing)
            .ToList();
        var items = new List<StatusItem>();
        foreach ((uint lo, uint hi) in Categories)
        {
            foreach (IGrouping<uint, GameObject> g in all.Where(o => Family.Of(o.Type) >= lo && Family.Of(o.Type) < hi)
                .GroupBy(o => o.Type))
            {
                if (game.Definitions.Resolve(g.Key) is not { } r)
                {
                    continue;
                }

                int maintenance = Family.Of(g.Key) is >= Families.Troop
                    and < Families.Mission ? g.Count() * game.MaintenanceCost(g.Key) : 0;
                items.Add(new((int)Family.Of(g.Key), r.Common.StringNumber + OverviewPictureOffset, true, 0,
                    $"{g.Count():D3}  {maintenance:D4} {definition(r.Common)}"));
            }
        }

        return new(0, [], [.. items.OrderBy(i => i.Id)]);
    }

    /// <summary>
    /// Objectives (null key, AdvisorMenu.Objectives): six rows (standard victory) or only the Coruscant and HQ rows
    /// (headquarters victory), each the "not yet" or "done" text by the victory state; pictures are STRATEGY bitmaps.
    /// </summary>
    public static StatusPage Objectives(GameState game, Owner side)
    {
        VictoryStatus w = game.VictoryState;
        bool std = game.Settings.VictoryFlag == Victory.StandardVictory;
        bool coruscant = w.CoruscantAlliance || w.CoruscantDestroyed;
        // Row order is the sort key (1 to 6); Standard = the objective exists only in the standard victory.
        (int Picture, int Not, int Done, bool Met, bool Standard)[] rows = side == Owner.Alliance
            ? [(ObjectivePicture.Coruscant, ObjectiveText.AllianceCoruscantNot, ObjectiveText.AllianceCoruscantDone,
            coruscant, false),
               (ObjectivePicture.Palpatine, ObjectiveText.AlliancePalpatineNot, ObjectiveText.AlliancePalpatineDone,
               w.PalpatineCaptured, true),
               (ObjectivePicture.Vader, ObjectiveText.AllianceVaderNot, ObjectiveText.AllianceVaderDone,
               w.VaderCaptured, true),
               (ObjectivePicture.Hq, ObjectiveText.AllianceHqNot, ObjectiveText.AllianceHqDone, w.HqGone, false),
               (ObjectivePicture.Luke, ObjectiveText.AllianceLukeNot, ObjectiveText.AllianceLukeDone, w.LukeCaptured,
               true),
               (ObjectivePicture.Mothma, ObjectiveText.AllianceMothmaNot, ObjectiveText.AllianceMothmaDone,
               w.MothmaCaptured, true)]
            : [(ObjectivePicture.Hq, ObjectiveText.EmpireHqNot, ObjectiveText.EmpireHqDone, w.HqGone, false),
               (ObjectivePicture.Luke, ObjectiveText.EmpireLukeNot, ObjectiveText.EmpireLukeDone, w.LukeCaptured, true),
               (ObjectivePicture.Mothma, ObjectiveText.EmpireMothmaNot, ObjectiveText.EmpireMothmaDone,
               w.MothmaCaptured, true),
               (ObjectivePicture.Coruscant, ObjectiveText.EmpireCoruscantNot, ObjectiveText.EmpireCoruscantDone,
               coruscant, false),
               (ObjectivePicture.Palpatine, ObjectiveText.EmpirePalpatineNot, ObjectiveText.EmpirePalpatineDone,
               w.PalpatineCaptured, true),
               (ObjectivePicture.Vader, ObjectiveText.EmpireVaderNot, ObjectiveText.EmpireVaderDone, w.VaderCaptured,
               true)];
        return new(0, [], [.. rows.Select((r, i) => (Row: r, Order: i + 1)).Where(x => std || !x.Row.Standard)
            .Select(x => new StatusItem(x.Order, x.Row.Picture, false, x.Row.Met ? x.Row.Done : x.Row.Not))]);
    }
}
