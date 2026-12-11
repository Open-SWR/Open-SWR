namespace OpenSWR.Sim;

/// <summary>
/// One system's marker cell of a map display filter: the glyph bitmap (STRATEGY.DLL, 0 = none) and whether it is
/// hidden.
/// </summary>
public readonly record struct FilterCell(int Glyph, bool Hidden);

/// <summary>
/// Map display filters: per system of the player side's sectors a glyph chosen from a value, a colour side and
/// thresholds, read from the player side's views. UI only: no state change, no draw. OpenSWR readings (Inferred): view
/// contents = the real direct contents the side sees (own or live) plus the objects whose frozen view is parented to
/// the system (Usable / Existing / owner from the frozen view); views keep no energy or raw material, so the energy and
/// raw material modes read the real values; the personnel modes read the agents the side sees.
/// </summary>
/// <summary>Map display filter modes (the picker's command ids).</summary>
public static class FilterModes
{
    /// <summary>Filter mode showing the popular support of each system.</summary>
    public const int PopularSupport = 16;
    /// <summary>Same display as PopularSupport. Meaning of the second id in the original is unknown.</summary>
    public const int PopularSupportVariant = 17;
    /// <summary>Filter mode showing systems in uprising.</summary>
    public const int Uprisings = 18;
    /// <summary>Advisor only: the player's systems it controls.</summary>
    public const int AdvisorOwnControlled = 19;
    /// <summary>Advisor only: the player's systems it does not control.</summary>
    public const int AdvisorOwnUncontrolled = 20;
    /// <summary>Advisor only: the enemy's systems it controls.</summary>
    public const int AdvisorEnemyControlled = 21;
    /// <summary>Advisor only: the enemy's systems it does not control.</summary>
    public const int AdvisorEnemyUncontrolled = 22;
    /// <summary>Advisor only: unexplored systems.</summary>
    public const int AdvisorUnexplored = 23;
    /// <summary>Filter mode showing systems with idle fleets.</summary>
    public const int IdleFleets = 32;
    /// <summary>Same display as IdleFleets. Meaning of the second id in the original is unknown.</summary>
    public const int IdleFleetsVariant = 33;
    /// <summary>Filter mode showing systems with fleets en route.</summary>
    public const int FleetsEnroute = 34;
    /// <summary>Advisor only: draws nothing and has no title. Meaning in the original is unknown.</summary>
    public const int AdvisorUntitled = 48;
    /// <summary>Filter mode showing systems with idle personnel.</summary>
    public const int IdlePersonnel = 67;
    /// <summary>Filter mode showing systems with active personnel.</summary>
    public const int ActivePersonnel = 68;
    /// <summary>Filter mode showing the energy available at each system.</summary>
    public const int AvailableEnergy = 81;
    /// <summary>Filter mode showing the raw material available at each system.</summary>
    public const int AvailableRawMaterial = 82;
    /// <summary>Filter mode showing systems with mines.</summary>
    public const int Mines = 83;
    /// <summary>Filter mode showing systems with refineries.</summary>
    public const int Refineries = 84;
    /// <summary>Filter mode showing systems with manufacturing facilities.</summary>
    public const int Manufacturing = 97;
    /// <summary>Filter mode showing systems with shipyards.</summary>
    public const int Shipyards = 98;
    /// <summary>Filter mode showing systems with training facilities.</summary>
    public const int TrainingFacilities = 99;
    /// <summary>Filter mode showing systems with construction yards.</summary>
    public const int ConstructionYards = 100;
    /// <summary>Filter mode showing systems with idle shipyards.</summary>
    public const int IdleShipyards = 101;
    /// <summary>Filter mode showing systems with idle training facilities.</summary>
    public const int IdleTrainingFacilities = 102;
    /// <summary>Filter mode showing systems with idle construction yards.</summary>
    public const int IdleConstructionYards = 103;
    /// <summary>Filter mode showing systems with troop regiments.</summary>
    public const int Troopers = 113;
    /// <summary>Filter mode showing systems with fighter squadrons.</summary>
    public const int FighterSquadrons = 114;
    /// <summary>Filter mode showing systems with Death Star shields.</summary>
    public const int DeathStarShields = 115;
    /// <summary>Filter mode showing systems with planetary shields.</summary>
    public const int PlanetaryShields = 116;
    /// <summary>Filter mode showing systems with defense batteries.</summary>
    public const int DefenseBatteries = 117;
    /// <summary>Filter mode with no filter shown.</summary>
    public const int Off = 128;
    /// <summary>Advisor only: troops, defences and fighters.</summary>
    public const int AdvisorDefenses = 145;
    /// <summary>Advisor only: the listed systems, Empire colour.</summary>
    public const int AdvisorListEmpire = 146;
    /// <summary>Advisor only: the listed systems, Alliance colour.</summary>
    public const int AdvisorListAlliance = 147;
}

/// <summary>Map display filter cells per system, built from the side views.</summary>
public static class MapFilter
{
    /// <summary>The mode of no filter, as the map shows and saves it.</summary>
    public const int Off = FilterModes.Off;

    /// <summary>Map rect left edge on the Alliance frame.</summary>
    const int AllianceMapLeft = 55;
    /// <summary>Map rect left edge on the Empire frame.</summary>
    const int EmpireMapLeft = 120;
    /// <summary>Map rect top edge on both frames.</summary>
    const int MapTop = 40;
    /// <summary>Map rect width on the Alliance frame.</summary>
    const int AllianceMapWidth = 485;
    /// <summary>Map rect width on the Empire frame.</summary>
    const int EmpireMapWidth = 480;

    /// <summary>
    /// Filter title text item: at the map rect's top-left (A (AllianceMapLeft, MapTop), E (EmpireMapLeft, MapTop)),
    /// fixed width = map rect width (A AllianceMapWidth, E EmpireMapWidth), fixed width, centred, the stock System font
    /// (no font set): drawn centred, top-aligned, unclipped, prefixes processed; one line high.
    /// </summary>
    public static (float Left, float Top, float Width, float Height, Data.TextFormat Format) Title(bool sideOne,
        string text) =>
        Data.TextLayout.TextItem(sideOne ? AllianceMapLeft : EmpireMapLeft, MapTop,
            sideOne ? AllianceMapWidth : EmpireMapWidth, 0, text, Data.TextLayout.SystemFont, Data.TextFormat.Centred,
            new Data.TextItemSize(FixedWidth: true));

    /// <summary>
    /// A load: only the mode is saved. It is re-applied (the map filter command, no list, no custom title)
    /// only when it differs from the mode shown before the load. The draw then plays sound 601, unless the mode is Off.
    /// </summary>
    public static bool LoadSound(int shown, int saved) => saved != shown && saved != Off;

    static readonly int[][] Sets = [[10149, 10148, 10147, 10146], [10150, 10151, 10152, 10153],
        [10154, 10155, 10156, 10157]];
    /// <summary>Resource id next to the filter sound sets; nothing in the simulation reads it.</summary>
    public const int Conflict = 10160;

    /// <summary>
    /// Glyph level: 3 if c >= a; 2 if d &lt;= c &lt;= b; 1 if f &lt;= c &lt;= e; else 0. Set by colour side (1 A, 2 E,
    /// 3 N, else none).
    /// </summary>
    public static int Glyph(int c, Owner colour, int a, int b, int d, int e, int f = 1)
    {
        if (colour is not (Owner.Alliance or Owner.Empire or Owner.Neutral))
        {
            return 0;
        }

        int level = c >= a ? 3 : d <= c && c <= b ? 2 : f <= c && c <= e ? 1 : 0;
        return Sets[(int)colour - 1][level];
    }

    /// <summary>
    /// Glyph thresholds: level 3 from Full; level 2 from HighLow to HighTop; level 1 from LowLow to LowTop.
    /// </summary>
    readonly record struct Bands(int Full, int HighTop, int HighLow, int LowTop, int LowLow = 1);

    /// <summary>Unit and facility counts.</summary>
    static readonly Bands CountBands = new(6, 5, 3, 2);
    /// <summary>Per cent values: popular support and the advisor modes.</summary>
    static readonly Bands PercentBands = new(81, 80, 60, 59, 50);
    /// <summary>Fleet counts and raw material.</summary>
    static readonly Bands FleetBands = new(3, 2, 2, 1);
    /// <summary>Manufacturing facility counts and idle shipyards / training facilities.</summary>
    static readonly Bands FacilityBands = new(5, 4, 2, 1);
    /// <summary>Idle construction yards.</summary>
    static readonly Bands IdleYardBands = new(5, 4, 3, 1);
    /// <summary>Present or not: any value of 1 or more is level 3.</summary>
    static readonly Bands PresenceBands = new(1, 1, 1, 1);

    /// <summary>Glyph of a value by named thresholds.</summary>
    static int Glyph(int c, Owner colour, Bands bands) =>
        Glyph(c, colour, bands.Full, bands.HighTop, bands.HighLow, bands.LowTop, bands.LowLow);

    readonly record struct Seen(GameObject Object, Owner Owner, bool Usable, bool Existing, bool Enroute);

    /// <summary>
    /// Cells of every system of the game for <paramref name="side"/> in filter <paramref name="mode"/>;
    /// <paramref name="list"/> = the SD indexes of the one-system list of the advisor list modes (the list the guided
    /// advisor step sets).
    /// </summary>
    public static Dictionary<StarSystem, FilterCell> Cells(GameState game, Owner side, int mode,
        IReadOnlyCollection<int>? list = null)
    {
        // Frozen views parented to a system: its view contents beyond the real objects the side sees.
        ILookup<StarSystem, Seen> frozen = game.Views.Where(kv => kv.Key.Item2 == side && kv.Value.Parent is StarSystem
            && !Sees(kv.Key.Item1, side))
            .ToLookup(kv => (StarSystem)kv.Value.Parent!,
            kv => new Seen(kv.Key.Item1, kv.Value.Owner, kv.Value.Usable, kv.Value.Created && !kv.Value.Destroyed,
            kv.Value.Enroute));
        return game.Systems.ToDictionary(s => s, s =>
        {
            var contents = s.Contents.Where(o => Sees(o, side))
                .Select(o => new Seen(o, o.Owner, o.Usable, o.Existing, o.Enroute)).Concat(frozen[s]).ToList();
            return Cell(game, side, s, mode, contents, list);
        });
    }

    static bool Sees(GameObject o, Owner side) => o.Owner == side || Knowledge.IsLive(o, side);

    /// <summary>Glyph value of a system in an advisor list mode.</summary>
    const int ListedValue = 7;
    /// <summary>Glyph value of a marked system in the advisor unexplored and control modes.</summary>
    const int MarkedValue = 82;
    /// <summary>Glyph value of an idle manufacturing manager.</summary>
    const int IdleManagerValue = 15;
    /// <summary>The support share of a side in per cent: the two sides' shares add up to this.</summary>
    const int FullSupport = 100;

    static FilterCell Cell(GameState game, Owner side, StarSystem s, int mode, List<Seen> contents,
        IReadOnlyCollection<int>? list)
    {
        Sim.Seen view = Knowledge.See(game, s, side);
        Owner enemy = side == Owner.Alliance ? Owner.Empire : Owner.Alliance;
        // Advisor list modes: listed gives c = ListedValue, colour 2 / 1; not listed gives hidden. Destroyed views are
        // not hidden, unexplored ones are.
        if (mode is FilterModes.AdvisorListEmpire or FilterModes.AdvisorListAlliance)
        {
            return view.Explored && list?.Contains((int)SdRef.IndexOf(s.Type)) == true
                ? new(Glyph(ListedValue, mode == FilterModes.AdvisorListEmpire ? Owner.Empire : Owner.Alliance,
                    CountBands), false) : new(0, true);
        }
        // Advisor unexplored mode: c = MarkedValue for a view that is not Explored, colour 3; the hidden rule inverted
        // (Explored views are hidden).
        if (mode == FilterModes.AdvisorUnexplored)
        {
            return view.Explored ? new(0, true) : new(Glyph(MarkedValue, Owner.Neutral, PercentBands), false);
        }
        // Other modes hide unexplored views (except fleets enroute and active personnel) and destroyed views (except
        // idle fleets, its variant, fleets enroute, idle and active personnel).
        bool hidden = !view.Explored && mode is not (FilterModes.FleetsEnroute or FilterModes.ActivePersonnel)
            || view.Destroyed
            && mode is not (FilterModes.IdleFleets or FilterModes.IdleFleetsVariant or FilterModes.FleetsEnroute
            or FilterModes.IdlePersonnel or FilterModes.ActivePersonnel);
        if (hidden)
        {
            return new(0, true);
        }

        Owner owner = view.Owner;
        // Count [lo, hi) of the owner's Usable objects directly in the system (iterator mode 1).
        int Count(uint lo, uint hi) => contents.Count(x => x.Owner == owner && x.Usable
            && Family.Of(x.Object.Type) >= lo && Family.Of(x.Object.Type) < hi);
        int Default(int c) => Glyph(c, owner, CountBands);
        switch (mode)
        {
            case FilterModes.PopularSupport or FilterModes.PopularSupportVariant:
                int share = side == Owner.Alliance ? view.Support : FullSupport - view.Support;
                return new(Glyph(share, owner, PercentBands), false);
            case FilterModes.Uprisings:
                return new(Glyph(view.Uprising ? 1 : 0, owner, PresenceBands), false);
            case FilterModes.AdvisorOwnControlled or FilterModes.AdvisorOwnUncontrolled
                or FilterModes.AdvisorEnemyControlled or FilterModes.AdvisorEnemyUncontrolled:
                return ControlCell(game, side, enemy, s, owner, mode);
            case FilterModes.IdleFleets or FilterModes.IdleFleetsVariant or FilterModes.FleetsEnroute:
                return FleetCell(side, enemy, owner, view, mode, contents);
            case FilterModes.IdlePersonnel or FilterModes.ActivePersonnel:
                {
                    (int own, int other) = Personnel(s, side, mode == FilterModes.IdlePersonnel);
                    Owner colour = own > 0 ? side : other > 0 ? enemy : owner;
                    return new(Glyph(own > 0 ? own : other, colour, PresenceBands), false);
                }
            case FilterModes.AvailableEnergy:
                return new(Default(s.Energy - s.UsedEnergy), false);
            case FilterModes.AvailableRawMaterial:
                return new(Glyph(s.RawMaterials - s.UsedRaw, owner, FleetBands), false);
            case FilterModes.Mines:
                return new(Default(Count(Families.Mine, Families.Refinery)), false);
            case FilterModes.Refineries:
                return new(Default(Count(Families.Refinery, Families.RefineryEnd)), false);
            case FilterModes.Manufacturing:
                return new(Glyph(Count(Families.Shipyard, Families.Mine) > 0 ? 1 : 0, owner, PresenceBands), false);
            case FilterModes.Shipyards:
                return new(Glyph(Count(Families.Shipyard, Families.TrainingFacility), owner, FacilityBands), false);
            case FilterModes.TrainingFacilities:
                return new(Glyph(Count(Families.TrainingFacility, Families.ConstructionYard), owner, FacilityBands),
                    false);
            case FilterModes.ConstructionYards:
                return new(Glyph(Count(Families.ConstructionYard, Families.ManufacturingEnd), owner, FacilityBands),
                    false);
            case FilterModes.IdleShipyards or FilterModes.IdleTrainingFacilities or FilterModes.IdleConstructionYards:
                return IdleManagerCell(side, s, owner, mode);
            case FilterModes.Troopers:
                return new(Default(Count(Families.Troop, Families.CapitalShip)), false);
            case FilterModes.FighterSquadrons:
                return new(Default(Count(Families.Fighter, Families.Headquarters)), false);
            case FilterModes.DeathStarShields:
                return new(Glyph(Count(Families.DeathStarShield, Families.DeathStarShieldEnd), owner, PresenceBands),
                    false);
            case FilterModes.PlanetaryShields:
                return new(Default(Count(Families.PlanetaryShield, Families.DeathStarShield)), false);
            case FilterModes.DefenseBatteries:
                return new(Default(Count(Families.IonCannon, Families.Gun)
                    + Count(Families.Gun, Families.PlanetaryShield)), false);
            // Troops + [34, 40) + fighters.
            case FilterModes.AdvisorDefenses:
                return new(Default(Count(Families.Troop, Families.CapitalShip)
                    + Count(Families.IonCannon, Families.Shipyard) + Count(Families.Fighter, Families.Headquarters)),
                    false);
        }
        return new(0, false);
    }

    /// <summary>
    /// Advisor control modes: c = MarkedValue when the view owner is the side (own modes: the player, enemy modes: the
    /// enemy) and the control (read from the view's control) is (controlled modes) or is not (uncontrolled modes) that
    /// side; thresholds as popular support, colour = the view owner.
    /// </summary>
    static FilterCell ControlCell(GameState game, Owner side, Owner enemy, StarSystem s, Owner owner, int mode)
    {
        Owner who = mode is FilterModes.AdvisorOwnControlled or FilterModes.AdvisorOwnUncontrolled ? side : enemy;
        bool control = Knowledge.Control(game, s, side).Support == who;
        bool holds = owner == who
            && (mode is FilterModes.AdvisorOwnControlled or FilterModes.AdvisorEnemyControlled ? control : !control);
        return new(Glyph(holds ? MarkedValue : 0, owner, PercentBands), false);
    }

    /// <summary>Fleet modes: idle fleets, its variant and fleets en route; both sides present gives Conflict.</summary>
    static FilterCell FleetCell(Owner side, Owner enemy, Owner owner, Sim.Seen view, int mode, List<Seen> contents)
    {
        // Inferred: iterator mode 2 = fleets en route to the system.
        bool enroute = mode == FilterModes.FleetsEnroute;
        int Fleets(Owner o) => contents.Count(x => x.Object is Fleet && x.Owner == o
            && (enroute ? x.Enroute && x.Existing : x.Usable));
        int own = Fleets(side);
        int other = Fleets(enemy);
        if (own > 0 && other > 0)
        {
            return new(Conflict, false);
        }

        if (other > 0)
        {
            return new(Glyph(other, enemy, FleetBands), false);
        }

        if (own > 0)
        {
            return new(Glyph(own, side, FleetBands), false);
        }

        if (enroute && !view.Explored)
        {
            return new(0, false);
        }

        return new(Glyph(Fleets(owner), owner, FleetBands), false);
    }

    /// <summary>Idle manufacturing modes: the side's manager of the mode's kind is idle.</summary>
    static FilterCell IdleManagerCell(Owner side, StarSystem s, Owner owner, int mode)
    {
        ManufacturingKind kind = mode switch
        {
            FilterModes.IdleShipyards => ManufacturingKind.Ship,
            FilterModes.IdleTrainingFacilities => ManufacturingKind.Training,
            _ => ManufacturingKind.Construction
        };
        // Inferred: the manager has producing members and no queued orders.
        int c = owner == side && s.Managers[(int)kind] is { } m && Economy.Members(m).Count > 0
            && m.Orders.Count == 0 ? IdleManagerValue : 0;
        return new(Glyph(c, owner, mode == FilterModes.IdleConstructionYards ? IdleYardBands : FacilityBands), false);
    }

    /// <summary>
    /// Personnel: (a) the side's characters and (b) special forces directly at the system, (c) characters aboard the
    /// capital ships of every fleet there and the side's special forces aboard; own / other by owner. Idle = Usable and
    /// not OnMission and  not Captured and no command kind (special forces: Usable and not OnMission); active = the
    /// rest. Existing agents only (mode 3).
    /// </summary>
    static (int Own, int Other) Personnel(StarSystem s, Owner side, bool idle)
    {
        static bool Idle(Agent a) => a.Usable && !a.OnMission && a is not Character { Captured: true }
            && a is not Character { CommandKind: not CommandKind.None };
        bool Agent(GameObject o) => Family.Of(o.Type) is >= Families.MajorCharacter
            and < Families.Mission && o.Existing;
        IEnumerable<Agent> direct = s.Contents.OfType<Agent>().Where(a => Agent(a) && a.Owner == side);
        var aboard = s.Contents.OfType<Fleet>().Where(f => Sees(f, side))
            .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type)))
            .SelectMany(ship => ship.Contents.OfType<Agent>()
            .Where(a => Agent(a) && (a is Character || a.Owner == side))).ToList();
        int own = direct.Concat(aboard.Where(a => a.Owner == side)).Count(a => Idle(a) == idle);
        int other = aboard.Count(a => a.Owner != side && Idle(a) == idle);
        return (own, other);
    }
}
