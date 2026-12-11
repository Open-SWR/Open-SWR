namespace OpenSWR.Sim;

public sealed partial record StatusPage
{
    /// <summary>
    /// Builds the rows of one object page: the object as the side sees it, its view and the row helpers the pages
    /// share.
    /// </summary>
    sealed class PageBuilder(GameState game, Owner side, GameObject o, Func<GameObject, string> name,
        Func<SdCommon, string> definition)
    {
        readonly List<StatusRow> _rows = [];
        readonly ViewObject _view = ScreenViews.View(game, o, side);
        readonly bool _live = ScreenViews.Sees(o, side);

        /// <summary>Family of the side's view of the object.</summary>
        public uint ViewFamily => _view.Family;

        GameObject? Parent => _live
            ? o.Container
            : game.Views.TryGetValue((o, side), out View? view) ? view.Parent : null;

        /// <summary>The page with the rows built so far.</summary>
        public StatusPage Finish(int title) => new(title, _rows, []);

        string Name(GameObject? x) => x is null ? "" : name(x);

        static string Num(long n) => n.ToString();

        static string Pair(long cur, long max) => $"{cur}:{max}";

        void Row(int label, string value = "", int text = 0, bool colon = false) =>
            _rows.Add(new(label, value, text, colon));

        void YesNo(int label, bool yes) => Row(label, text: yes ? Text.Yes : Text.No);

        void EtaRow(GameObject x, ViewObject xv)
        {
            if (xv.Enroute && ScreenViews.Sees(x, side) && x.Eta != 0)
            {
                Row(Text.Eta, Num(x.Eta), Text.DayUnit);
            }
        }

        void MaintenanceRow() => Row(Text.Maintenance,
            Num(ViewFamily is >= Families.Troop and < Families.Mission ? game.MaintenanceCost(o.Type) : 0));

        void ActiveStatusRow() => Row(Text.Status,
            text: _view.Enroute ? Text.Enroute : !_view.Completed ? Text.UnderConstruction : Text.Active);

        List<ViewObject> Inside(GameObject c) => ScreenViews.Existing(game, c, side);

        IEnumerable<ViewObject> Deep(GameObject c) => Inside(c).SelectMany(x => Deep(x.Object).Prepend(x));

        string Commander(GameObject c, int kind) =>
            Deep(c).Select(x => x.Object).OfType<Character>()
            .FirstOrDefault(ch => ch.CommandKind == kind) is { } who ? name(who) : "";

        void CommanderRow(int label, GameObject c, int kind, bool colon)
        {
            string who = Commander(c, kind);
            if (who == "")
            {
                Row(label, text: Text.NotAssigned, colon: colon);
            }
            else
            {
                Row(label, who, colon: colon);
            }
        }

        /// <summary>Fleet page.</summary>
        public StatusPage FleetPage()
        {
            int status = _view.Enroute ? Text.Enroute
                : !_view.Completed ? Text.UnderConstruction
                : (o.EnrouteActive && _live) ? Text.Enroute
                : Text.Awaiting;
            Row(Text.Status, text: status);
            EtaRow(o, _view);
            CommanderRow(Text.FleetAdmiral, o, CommandKind.Admiral, true);
            CommanderRow(Text.FleetGeneral, o, CommandKind.General, true);
            CommanderRow(Text.FleetCommander, o, CommandKind.Commander, true);
            var ships = Inside(o).Where(x => x.In(Families.CapitalShip, Families.Fighter)).ToList();
            Row(Text.FleetShips, Num(ships.Count));
            Row(Text.CapacityHeader);
            var caps = ships.Select(x => game.Definitions.CapitalShips.FirstOrDefault(r
                => r.Common.Ref == x.Object.Type)).Where(r => r is not null).ToList();
            Row(Text.FighterSquadrons, Num(caps.Sum(r => r!.FighterCapacity)), colon: true);
            Row(Text.Troops, Num(caps.Sum(r => r!.TroopCapacity)));
            Row(Text.AboardHeader);
            var aboard = ships.SelectMany(x => Inside(x.Object)).ToList();
            Row(Text.FighterSquadrons, Num(aboard.Count(x => x.In(Families.Fighter, Families.Headquarters))),
                colon: true);
            Row(Text.Troops, Num(aboard.Count(x => x.In(Families.Troop, Families.CapitalShip))));
            Row(Text.Characters, Num(aboard.Count(x => x.In(Families.MajorCharacter, Families.Mission))));
            Row(Text.DamagedShips, Num(ships.Count(x => x.Damaged)));
            // Inferred: the fleet can jump.
            YesNo(Text.Hyperdrive, _live ? Orders.Speed(game, o) != 0 : caps.Any(r => r!.Hyperdrive != 0));
            return Finish(Titles.Fleet);
        }

        /// <summary>Capital ship page.</summary>
        public StatusPage CapitalShipPage(CapitalShipRecord ship)
        {
            int Ch(CriticalSlot k) => _live ? o.Critical(k) : 0;
            long Rate(uint b, CriticalSlot k) => b * (CriticalLevels - Ch(k)) / CriticalLevels;
            Row(Text.ShipClass, definition(ship.Common));
            Row(Text.Parent, Name(Parent));
            Row(Text.Status, text: _view.Enroute ? Text.Enroute : !_view.Completed ? Text.UnderConstruction
                : Text.Awaiting);
            EtaRow(o, _view);
            MaintenanceRow();
            Row(Text.CapacityHeader);
            Row(Text.Fighters, Num(ship.FighterCapacity));
            Row(Text.Troops, Num(ship.TroopCapacity));
            Row(Text.AboardHeader);
            List<ViewObject> aboard = Inside(o);
            Row(Text.Fighters, Num(aboard.Count(x => x.In(Families.Fighter, Families.Headquarters))));
            Row(Text.Troops, Num(aboard.Count(x => x.In(Families.Troop, Families.CapitalShip))));
            Row(Text.Characters, Num(aboard.Count(x => x.In(Families.MajorCharacter, Families.Mission))));
            YesNo(Text.Damaged, _view.Damaged);
            Row(Text.HyperdriveRating,
                Pair(ship.Hyperdrive * (1 - Math.Min(1, Ch(CriticalSlot.PrimaryHyperdrive))), ship.Hyperdrive));
            Row(Text.Hull, Pair(ship.Hull - (_live ? o.HullDamage : 0), ship.Hull));
            Row(Text.DamageControl, Num(ship.DamageControl));
            Row(Text.ShieldRecharge,
                Pair(Rate(ship.ShieldRechargeRate, CriticalSlot.ShieldRecharge), ship.ShieldRechargeRate));
            Row(Text.ShieldStrength, Num(ship.ShieldStrength));
            Row(Text.TractorBeam,
                Pair(Rate(ship.TractorBeamPower, CriticalSlot.TractorBeam), ship.TractorBeamPower));
            Row(Text.Speed, Pair(Rate(ship.Speed, CriticalSlot.Speed), ship.Speed));
            Row(Text.Maneuverability, Num(ship.Maneuverability));
            Row(Text.Detection, Num(ship.Detection));
            Row(Text.WeaponRecharge,
                Pair(Rate(ship.WeaponRechargeRate, CriticalSlot.WeaponRecharge), ship.WeaponRechargeRate));
            Row(Text.Bombardment, Num(ship.Bombardment));
            foreach ((int header, Weapons arc) in new[] { (Text.ArcFore, ship.Fore), (Text.ArcAft, ship.Aft),
                (Text.ArcStarboard, ship.Starboard), (Text.ArcPort, ship.Port) })
            {
                Row(header);
                Row(Text.Turbolaser, Num(arc.Turbolaser));
                Row(Text.IonCannon, Num(arc.IonCannon));
                Row(Text.LaserCannon, Num(arc.LaserCannon));
            }
            return Finish(Titles.CapitalShip);
        }

        /// <summary>Character page.</summary>
        public StatusPage CharacterPage(Character c)
        {
            GameObject? commanding = !_live || c.CommandKind == CommandKind.None ? null
                : c.Container is Fleet or StarSystem ? c.Container
                : c.Container?.Container as Fleet;
            if (commanding is null)
            {
                Row(Text.Commanding, text: Text.None);
            }
            else
            {
                Row(Text.Commanding, name(commanding));
            }

            Row(Text.Attached, Name(Parent));
            Seen see = Knowledge.See(game, c, side);
            int status = _view.Enroute ? Text.Enroute
                : see.Captured ? Text.Captured
                : (_live && c.Injury != 0) ? Text.Injured
                : _view.Mission is { Record.Unlisted: false } ? Text.OnMission
                : Text.Awaiting;
            Row(Text.Status, text: status);
            EtaRow(o, _view);
            int force = _live ? c.Force : (int)c.Definition.JediLevel.Base;
            Row(Text.ForceRank, text: Messages.RankTitle(force));
            int Skill(int i, Skill s) => _live ? c.Skills[i] : (int)s.Base;
            Skills k = c.Definition.Skills;
            Row(Text.Diplomacy, Num(Skill(SkillIndex.Diplomacy, k.Diplomacy)));
            Row(Text.Espionage, Num(Skill(SkillIndex.Espionage, k.Espionage)));
            Row(Text.Combat, Num(Skill(SkillIndex.Combat, k.Combat)));
            Row(Text.Leadership, Num(Skill(SkillIndex.Leadership, k.Leadership)));
            Row(Text.TechnicalSkillsHeader);
            YesNo(Text.ShipDesign, Skill(SkillIndex.ShipDesign, k.ShipDesign) != 0);
            YesNo(Text.TroopTraining, Skill(SkillIndex.TroopTraining, k.TroopTraining) != 0);
            YesNo(Text.FacilityDesign, Skill(SkillIndex.FacilityDesign, k.FacilityDesign) != 0);
            Row(Text.RankHeader);
            YesNo(Text.Admiral, c.Definition.CanBeAdmiral != 0);
            YesNo(Text.General, c.Definition.CanBeGeneral != 0);
            YesNo(Text.Commander, c.Definition.CanBeCommander != 0);
            return Finish(Titles.Character);
        }

        /// <summary>Defence facility and headquarters page.</summary>
        public StatusPage DefenceFacilityPage()
        {
            EtaRow(o, _view);
            Row(Text.Location, Name(Parent));
            ActiveStatusRow();
            MaintenanceRow();
            if (ViewFamily >= Families.IonCannon
                && game.Definitions.DefenseFacilities.FirstOrDefault(r => r.Common.Ref == o.Type) is { } d)
            {
                Row(Text.AttackStrength, Num(d.AttackStrength));
                Row(Text.DefenceShield, Num(d.ShieldStrength));
                Row(Text.BombardmentDefense, Num(d.BombardmentDefense));
            }
            return Finish(Titles.DefenceFacility);
        }

        /// <summary>Fighter page.</summary>
        public StatusPage FighterPage(FighterRecord fighter)
        {
            Row(Text.Attached, Name(Parent));
            EtaRow(o, _view);
            MaintenanceRow();
            Row(Text.SquadronSize,
                Pair(fighter.SquadronSize - (_live ? o.SquadSizeDamage : 0), fighter.SquadronSize));
            Row(Text.Hyperdrive, Num(fighter.Hyperdrive));
            Row(Text.ShieldStrength, Pair(fighter.ShieldStrength, fighter.ShieldStrength));
            Row(Text.FighterSpeed, Num(fighter.Speed));
            Row(Text.Maneuverability, Num(fighter.Maneuverability));
            Row(Text.Detection, Num(fighter.Detection));
            Row(Text.TorpedoRange, Pair(fighter.TorpedoRange, fighter.TorpedoRange));
            Row(Text.AttackStrength);
            Row(Text.FighterLaserCannon,
                Pair(fighter.AttackStrength.LaserCannon, fighter.AttackStrength.LaserCannon));
            Row(Text.IonCannon, Pair(fighter.AttackStrength.IonCannon, fighter.AttackStrength.IonCannon));
            Row(Text.Torpedoes, Pair(fighter.Torpedoes, fighter.Torpedoes));
            return Finish(Titles.Fighter);
        }

        /// <summary>Troop page.</summary>
        public StatusPage TroopPage(TroopRecord troop)
        {
            Row(Text.Attached, Name(Parent));
            Row(Text.Status, text: _view.Enroute ? Text.Enroute : !_view.Completed ? Text.InTraining : Text.Awaiting);
            EtaRow(o, _view);
            MaintenanceRow();
            Row(Text.TroopAttack, Num(troop.AttackStrength));
            Row(Text.TroopDefense, Num(troop.DefenseStrength));
            Row(Text.BombardmentDefense, Num(troop.BombardmentDefense));
            Row(Text.TroopDetection, Num(troop.Detection));
            return Finish(Titles.Troop);
        }

        /// <summary>Manufacturing facility, Mine and Refinery page.</summary>
        public StatusPage ManufacturingFacilityPage()
        {
            FacilityRecord? fac = game.Definitions.Facilities.FirstOrDefault(r => r.Common.Ref == o.Type);
            Row(Text.Location, Name(Parent));
            EtaRow(o, _view);
            ActiveStatusRow();
            MaintenanceRow();
            Row(Text.ProcessingRate, Num(fac?.ProcessingRate ?? 0));
            Row(Text.BombardmentDefense, Num(fac?.BombardmentDefense ?? 0));
            return Finish(Titles.ManufacturingFacility);
        }

        /// <summary>Star system page.</summary>
        public StatusPage StarSystemPage(StarSystem s)
        {
            Seen see = Knowledge.See(game, s, side);
            Row(Text.Status,
                text: see.Owner switch
                {
                    Owner.Alliance => Text.OwnedByAlliance,
                    Owner.Empire => Text.OwnedByEmpire,
                    _ => Text.NeutralSystem
                });
            CommanderRow(Text.General, s, CommandKind.General, false);
            CommanderRow(Text.Commander, s, CommandKind.Commander, false);
            Row(Text.PopularSupport, Num(see.Support));
            Row(Text.PopularDissent, Num(StarSystem.FullSupport - see.Support));
            Row(Text.Energy, Pair(s.UsedEnergy, s.Energy));
            Row(Text.RawMaterials, Pair(s.UsedRaw, s.RawMaterials));
            Row(Text.FacilitiesHeader);
            List<ViewObject> inside = Inside(s);
            int Count(uint lo, uint hi) => inside.Count(x => x.In(lo, hi));
            Row(Text.Mines, Num(Count(Families.Mine, Families.Refinery)));
            Row(Text.Refineries, Num(Count(Families.Refinery, Families.RefineryEnd)));
            Row(Text.Shipyards, Num(Count(Families.Shipyard, Families.TrainingFacility)));
            Row(Text.TrainingFacilities, Num(Count(Families.TrainingFacility, Families.ConstructionYard)));
            Row(Text.ConstructionYards, Num(Count(Families.ConstructionYard, Families.ManufacturingEnd)));
            Row(Text.PlanetaryShields, Num(Count(Families.PlanetaryShield, Families.DeathStarShield)));
            Row(Text.IonCannons, Num(Count(Families.IonCannon, Families.PlanetaryShield)));
            Row(Text.DeathStarShields, Num(Count(Families.DeathStarShield, Families.DeathStarShieldEnd)));
            Row(Text.ForcesHeader);
            Row(Text.TroopsInSystem, Num(Count(Families.Troop, Families.CapitalShip)));
            Row(Text.Fighters, Num(Count(Families.Fighter, Families.Headquarters)));
            return Finish(Titles.StarSystem);
        }

        /// <summary>Mission page.</summary>
        public StatusPage MissionPage(Mission m)
        {
            if (m.Record.Unlisted)
            {
                return Finish(Titles.Mission);
            }

            var members = game.Characters.Cast<GameObject>().Concat(game.Created)
                .Where(x => Family.Of(x.Type) is >= Families.MajorCharacter and < Families.Mission)
                .Select(x => ScreenViews.View(game, x, side)).Where(x => x.Mission == m).ToList();
            GameObject? target = null;
            if (members.FirstOrDefault() is { } first)
            {
                target = first.Owner == side ? m.Objective
                    : m.Kind is >= MissionKind.Diplomacy and <= MissionKind.JediTraining
                    ? Knowledge.Location(game, first.Object, side) : null;
            }

            if (target is null)
            {
                Row(Text.Target, text: Text.TargetNone);
            }
            else
            {
                Row(Text.Target, name(target));
            }

            if (members.FirstOrDefault() is { } lead)
            {
                EtaRow(lead.Object, lead);
            }

            Row(Text.Members, Num(members.Count));
            Row(Text.Decoys, Num(members.Count(x => m.Decoys.Contains(x.Object))));
            return Finish(Titles.Mission);
        }

        /// <summary>Special force page.</summary>
        public StatusPage SpecialForcePage(SpecialForceRecord force)
        {
            Row(Text.Attached, Name(Parent));
            Row(Text.Status, text: _view.Enroute ? Text.Enroute
                : _view.Mission is not null ? Text.OnMission
                : !_view.Completed ? Text.UnderConstruction
                : Text.Awaiting);
            EtaRow(o, _view);
            MaintenanceRow();
            int Skill(int i, Skill s) => _live && o is Agent a ? a.Skills[i] : (int)s.Base;
            Row(Text.AgentDiplomacy, Num(Skill(SkillIndex.Diplomacy, force.Skills.Diplomacy)));
            Row(Text.AgentEspionage, Num(Skill(SkillIndex.Espionage, force.Skills.Espionage)));
            Row(Text.AgentCombat, Num(Skill(SkillIndex.Combat, force.Skills.Combat)));
            Row(Text.AgentLeadership, Num(Skill(SkillIndex.Leadership, force.Skills.Leadership)));
            return Finish(Titles.SpecialForce);
        }

        /// <summary>Manufacturing manager page; its title by kind.</summary>
        public StatusPage ManagerPage(ManufacturingManager mm)
        {
            StarSystem sys = mm.System;
            Owner owner = Knowledge.See(game, sys, side).Owner;
            uint yard = mm.Kind switch
            {
                ManufacturingKind.Construction => Families.ConstructionYard,
                ManufacturingKind.Ship => Families.Shipyard,
                _ => Families.TrainingFacility
            };
            int n = Inside(sys).Count(x => x.Family == yard && x.Owner == owner);
            Row(Text.Location, name(sys));
            Row(Text.Status, text: n == 0 ? Text.NoFacility
                : mm.Orders.Count == 0 ? Text.ManagerIdle
                : mm.Kind == ManufacturingKind.Training ? Text.InTraining
                : Text.InProduction);
            if (mm.Orders.Count > 0)
            {
                Row(Text.Queue, Num(mm.Orders.Count));
                if (mm.Owner == sys.Owner
                    && Economy.EstimateDays(game, mm, mm.Orders[0].Type, 1, true) is { } days)
                {
                    Row(Text.CompletionDay, Num(game.Day + days));
                }
            }
            return Finish(mm.Kind switch
            {
                ManufacturingKind.Construction => Titles.ConstructionManager,
                ManufacturingKind.Ship => Titles.ShipManager,
                _ => Titles.TrainingManager
            });
        }
    }
}
