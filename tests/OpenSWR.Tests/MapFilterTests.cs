using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Map display filter glyphs, computed from the player side's views.</summary>
public class MapFilterTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// Glyph choice: level 3 if c &gt;= a, 2 if d &lt;= c &lt;= b, 1 if f &lt;= c &lt;= e, else 0. Sets A / E / N hold
    /// the glyphs by level.
    /// </summary>
    [Fact]
    public void GlyphLevels()
    {
        Assert.Equal(10146, MapFilter.Glyph(6, Owner.Alliance, 6, 5, 3, 2));
        Assert.Equal(10147, MapFilter.Glyph(4, Owner.Alliance, 6, 5, 3, 2));
        Assert.Equal(10148, MapFilter.Glyph(2, Owner.Alliance, 6, 5, 3, 2));
        Assert.Equal(10149, MapFilter.Glyph(0, Owner.Alliance, 6, 5, 3, 2));
        // Obedient.
        Assert.Equal(10152, MapFilter.Glyph(70, Owner.Empire, 81, 80, 60, 59, 50));
        // Disloyal.
        Assert.Equal(10151, MapFilter.Glyph(55, Owner.Empire, 81, 80, 60, 59, 50));
        // Hostile.
        Assert.Equal(10154, MapFilter.Glyph(40, Owner.Neutral, 81, 80, 60, 59, 50));
        Assert.Equal(0, MapFilter.Glyph(9, Owner.None, 1, 1, 1, 1));
    }

    /// <summary>
    /// Unexplored views are hidden, except in modes FleetsEnroute and ActivePersonnel. Counts are of the owner's Usable
    /// objects. Support share is of the player side.
    /// </summary>
    [GameFact]
    public void CellsFromViews()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        Dictionary<StarSystem, FilterCell> support = MapFilter.Cells(game, Owner.Alliance, 17);
        Dictionary<StarSystem, FilterCell> active = MapFilter.Cells(game, Owner.Alliance, 68);
        foreach (StarSystem s in game.Systems)
        {
            Seen view = Knowledge.See(game, s, Owner.Alliance);
            Assert.Equal(!view.Explored, support[s].Hidden);
            Assert.False(active[s].Hidden);
            if (view.Explored)
            {
                Assert.Equal(MapFilter.Glyph(view.Support, view.Owner, 81, 80, 60, 59, 50), support[s].Glyph);
            }
        }
        Assert.Contains(support.Values, c => c.Hidden);
        // Mines of an own system: the owner's Usable Mines directly in it, default thresholds.
        StarSystem own = game.Systems.Where(s => s.Owner == Owner.Alliance).MaxBy(s =>
            s.Contents.Count(o => Family.Of(o.Type) == Families.Mine))!;
        int mines = own.Contents.Count(o => Family.Of(o.Type) == Families.Mine && o.Usable
            && o.Owner == Owner.Alliance);
        Assert.True(mines > 0);
        Assert.Equal(MapFilter.Glyph(mines, Owner.Alliance, 6, 5, 3, 2),
            MapFilter.Cells(game, Owner.Alliance, 83)[own].Glyph);
    }

    /// <summary>
    /// Advisor-only modes. AdvisorListEmpire / AdvisorListAlliance show a one-system list by SD index (c = 7, colour 2
    /// / 1, others hidden). AdvisorUnexplored is inverted (unexplored c = 82 colour 3, explored hidden).
    /// AdvisorOwnControlled is the own loyal mode (c = 82 when owner and control are the player).
    /// </summary>
    [GameFact]
    public void AdvisorModes()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        StarSystem yavin = game.Known.Yavin!;
        Dictionary<StarSystem, FilterCell> list = MapFilter.Cells(game, Owner.Alliance, 147, [289]);
        Assert.Equal(new FilterCell(MapFilter.Glyph(7, Owner.Alliance, 6, 5, 3, 2), false), list[yavin]);
        Assert.All(list.Where(kv => kv.Key != yavin), kv => Assert.True(kv.Value.Hidden));
        Assert.Equal(MapFilter.Glyph(7, Owner.Empire, 6, 5, 3, 2),
            MapFilter.Cells(game, Owner.Alliance, 146, [289])[yavin].Glyph);
        Dictionary<StarSystem, FilterCell> unexplored = MapFilter.Cells(game, Owner.Alliance, 23);
        foreach (StarSystem s in game.Systems)
        {
            bool explored = Knowledge.See(game, s, Owner.Alliance).Explored;
            Assert.Equal(explored ? new FilterCell(0, true)
                : new FilterCell(MapFilter.Glyph(82, Owner.Neutral, 81, 80, 60, 59, 50), false), unexplored[s]);
        }
        Dictionary<StarSystem, FilterCell> loyal = MapFilter.Cells(game, Owner.Alliance, 19);
        foreach (StarSystem s in game.Systems.Where(s => Knowledge.See(game, s, Owner.Alliance).Explored))
        {
            bool holds = s.Owner == Owner.Alliance && s.Control.Support == Owner.Alliance;
            Assert.Equal(MapFilter.Glyph(holds ? 82 : 0, Knowledge.See(game, s, Owner.Alliance).Owner, 81, 80, 60, 59,
                50), loyal[s].Glyph);
        }
        Assert.Contains(game.Systems, s => s.Owner == Owner.Alliance && s.Control.Support == Owner.Alliance);
        // AdvisorListEmpire / AdvisorListAlliance still hide unexplored systems: a listed system the player has not
        // explored is hidden.
        StarSystem hidden = game.Systems.First(s => !Knowledge.See(game, s, Owner.Alliance).Explored);
        Assert.True(MapFilter.Cells(game, Owner.Alliance, 147, [(int)SdRef.IndexOf(hidden.Type)])[hidden].Hidden);
    }

    /// <summary>
    /// The map filter mode is saved with the game as an optional field. After a load the screen re-applies it:
    /// title and cells of IdleFleetsVariant. Off writes nothing, so a save without the field loads with off.
    /// </summary>
    [GameFact]
    public void FilterModeSaved()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        static byte[] Save(GameState g)
        { using var m = new MemoryStream(); SaveGame.Save(g, m); return m.ToArray(); }
        byte[] off = Save(game);
        Assert.DoesNotContain("filterMode", System.Text.Encoding.UTF8.GetString(off));
        Assert.Equal(MapFilter.Off, SaveGame.Load(new MemoryStream(off), Definitions).FilterMode);
        game.FilterMode = 33;
        GameState loaded = SaveGame.Load(new MemoryStream(Save(game)), Definitions);
        Assert.Equal(33, loaded.FilterMode);
        static List<(uint, FilterCell)> Cells(GameState g) =>
            [.. MapFilter.Cells(g, Owner.Alliance, 33).Select(c => (c.Key.Type, c.Value)).OrderBy(c => c.Item1)];
        Assert.Equal(Cells(game), Cells(loaded));
    }

    /// <summary>
    /// Open windows are saved with the game as an optional field: id, position and minimise slot, in order.
    /// No windows writes nothing, so an older save without the field loads with no window.
    /// </summary>
    [GameFact]
    public void WindowListSaved()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        static byte[] Save(GameState g)
        { using var m = new MemoryStream(); SaveGame.Save(g, m); return m.ToArray(); }
        byte[] none = Save(game);
        Assert.DoesNotContain("windows", System.Text.Encoding.UTF8.GetString(none));
        Assert.Empty(SaveGame.Load(new MemoryStream(none), Definitions).Windows);
        game.Windows.AddRange([new(WindowKind.Sector, 5, 60, 35, -1), new(WindowKind.Messages, 0, 0, 49, -1),
            new(WindowKind.SystemFleet, 7, 120, 80, 0), new(WindowKind.SystemManufacturing, 7, 200, 90, 3)]);
        byte[] bytes = Save(game);
        GameState loaded = SaveGame.Load(new MemoryStream(bytes), Definitions);
        Assert.Equal(game.Windows, loaded.Windows);
        Assert.Equal(bytes, Save(loaded));
    }

    static GameState SaveLoad(GameState game)
    {
        var stream = new MemoryStream();
        SaveGame.Save(game, stream);
        return SaveGame.Load(new MemoryStream(stream.ToArray()), Definitions);
    }

    /// <summary>
    /// Only the mode is saved. A load re-applies it when it differs from the mode shown and plays sound 601 once,
    /// unless the saved mode is Off. Modes AdvisorListEmpire / AdvisorListAlliance come back with an empty list (every
    /// system hidden) and no title.
    /// </summary>
    [GameFact]
    public void FilterModeAfterALoad()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        game.FilterMode = 33;
        GameState loaded = SaveLoad(game);
        Assert.Equal(33, loaded.FilterMode);
        // Fresh screen: one 601.
        Assert.True(MapFilter.LoadSound(MapFilter.Off, loaded.FilterMode));
        // Equal mode: nothing.
        Assert.False(MapFilter.LoadSound(33, loaded.FilterMode));
        // A saved Off removes the filter silently.
        Assert.False(MapFilter.LoadSound(33, MapFilter.Off));
        game.FilterMode = 146;
        loaded = SaveLoad(game);
        Assert.Equal(146, loaded.FilterMode);
        Dictionary<StarSystem, FilterCell> cells = MapFilter.Cells(loaded, Owner.Alliance, loaded.FilterMode, null);
        Assert.DoesNotContain(cells.Values, c => c.Glyph != 0);
        Assert.All(loaded.Systems.Where(s => Knowledge.See(loaded, s, Owner.Alliance).Explored), s =>
            Assert.True(cells[s].Hidden));
    }

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);

    /// <summary>
    /// An Alliance system (explored, not destroyed) with its contents taken out, so the test fills it; no frozen view
    /// is parented to it.
    /// </summary>
    static StarSystem EmptyExplored(GameState game, Func<StarSystem, bool>? pick = null)
    {
        StarSystem s = game.Systems.First(s => s.Owner == Owner.Alliance
            && Knowledge.See(game, s, Owner.Alliance) is { Explored: true, Destroyed: false, Owner: Owner.Alliance }
            && !game.Views.Any(kv => kv.Key.Item2 == Owner.Alliance && kv.Value.Parent == s && kv.Key.Item1.Owner
            != Owner.Alliance) && (pick is null || pick(s)));
        foreach (GameObject o in s.Contents.ToList())
        {
            o.Remove();
        }

        return s;
    }

    /// <summary>Adds an object that both sides see live.</summary>
    static T Seen<T>(GameState game, GameObject container, T o) where T : GameObject
    {
        o.LiveSides = SideSet.Both;
        return container.Add(o);
    }

    static FilterCell Cell(GameState game, int mode, StarSystem s) => MapFilter.Cells(game, Owner.Alliance, mode)[s];

    /// <summary>
    /// Fleet modes: p = the player side's Usable fleets, q = the enemy's. Both gives the Conflict glyph; only q the
    /// enemy colour with c = q; only p the player colour with c = p; neither the owner with the owner's count.
    /// Thresholds (3, 2, 2, 1). FleetsEnroute counts fleets en route instead, and shows nothing at an unexplored
    /// system without any.
    /// </summary>
    [GameFact]
    public void FleetModesCountEachSideAndFlagConflict()
    {
        GameState game = Game();
        StarSystem s = EmptyExplored(game);
        Owner owner = Knowledge.See(game, s, Owner.Alliance).Owner;
        Fleet Add(Owner side) => Seen(game, s, new Fleet(Refs.Fleet, side, game.NextId()));
        Assert.Equal(new FilterCell(MapFilter.Glyph(0, owner, 3, 2, 2, 1), false),
            Cell(game, FilterModes.IdleFleets, s));

        Fleet own = Add(Owner.Alliance);
        Assert.Equal(MapFilter.Glyph(1, Owner.Alliance, 3, 2, 2, 1), Cell(game, FilterModes.IdleFleets, s).Glyph);
        Add(Owner.Alliance);
        Add(Owner.Alliance);
        Assert.Equal(MapFilter.Glyph(3, Owner.Alliance, 3, 2, 2, 1),
            Cell(game, FilterModes.IdleFleetsVariant, s).Glyph);
        Add(Owner.Empire);
        Assert.Equal(MapFilter.Conflict, Cell(game, FilterModes.IdleFleets, s).Glyph);

        StarSystem t = EmptyExplored(game, x => x != s);
        Seen(game, t, new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        Seen(game, t, new Fleet(Refs.Fleet, Owner.Empire, game.NextId()));
        Assert.Equal(MapFilter.Glyph(2, Owner.Empire, 3, 2, 2, 1), Cell(game, FilterModes.IdleFleets, t).Glyph);

        // En route: only the fleet heading in counts.
        Assert.Equal(MapFilter.Glyph(0, owner, 3, 2, 2, 1), Cell(game, FilterModes.FleetsEnroute, t).Glyph);
        (own.Enroute, own.Usable) = (true, false);
        Seen(game, t, own);
        Assert.Equal(MapFilter.Glyph(1, Owner.Alliance, 3, 2, 2, 1), Cell(game, FilterModes.FleetsEnroute, t).Glyph);
        StarSystem unexplored = game.Systems.First(x => !Knowledge.See(game, x, Owner.Alliance).Explored
            && !x.Contents.Any(o => o is Fleet && o.Enroute));
        Assert.Equal(new FilterCell(0, false), Cell(game, FilterModes.FleetsEnroute, unexplored));
    }

    /// <summary>
    /// Manufacturing modes count the owner's Usable facilities: Manufacturing 1 if any of [40, 44); Shipyards [40, 41),
    /// Training Facilities [41, 42), Construction Yards [42, 43), thresholds (5, 4, 2, 1).
    /// </summary>
    [GameFact]
    public void ManufacturingModesCountTheOwnersFacilities()
    {
        GameState game = Game();
        StarSystem s = EmptyExplored(game);
        Owner owner = Knowledge.See(game, s, Owner.Alliance).Owner;
        uint Type(uint family) => Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == family).Common.Ref;
        Assert.Equal(MapFilter.Glyph(0, owner, 1, 1, 1, 1), Cell(game, FilterModes.Manufacturing, s).Glyph);
        Seen(game, s, new Facility(Type(Families.Shipyard), owner, game.NextId(), 1));
        Seen(game, s, new Facility(Type(Families.Shipyard), owner, game.NextId(), 1));
        Seen(game, s, new Facility(Type(Families.Shipyard), owner, game.NextId(), 1) { Usable = false });
        Seen(game, s, new Facility(Type(Families.TrainingFacility), owner, game.NextId(), 1));
        Assert.Equal(MapFilter.Glyph(1, owner, 1, 1, 1, 1), Cell(game, FilterModes.Manufacturing, s).Glyph);
        Assert.Equal(MapFilter.Glyph(2, owner, 5, 4, 2, 1), Cell(game, FilterModes.Shipyards, s).Glyph);
        Assert.Equal(MapFilter.Glyph(1, owner, 5, 4, 2, 1), Cell(game, FilterModes.TrainingFacilities, s).Glyph);
        Assert.Equal(MapFilter.Glyph(0, owner, 5, 4, 2, 1), Cell(game, FilterModes.ConstructionYards, s).Glyph);
    }

    /// <summary>
    /// Idle manager modes: c = 15 when the system is the player's and its manager of the kind has producing members and
    /// no queued order, else 0; shipyards and training facilities use (5, 4, 2, 1), construction yards (5, 4, 3, 1).
    /// </summary>
    [GameFact]
    public void IdleManagerModesShowOwnManagersWithoutOrders()
    {
        GameState game = Game();
        (int Mode, ManufacturingKind Kind, int D)[] modes =
        [
            (FilterModes.IdleShipyards, ManufacturingKind.Ship, 2),
            (FilterModes.IdleTrainingFacilities, ManufacturingKind.Training, 2),
            (FilterModes.IdleConstructionYards, ManufacturingKind.Construction, 3),
        ];
        foreach ((int mode, ManufacturingKind kind, int d) in modes)
        {
            Dictionary<StarSystem, FilterCell> cells = MapFilter.Cells(game, Owner.Alliance, mode);
            foreach (StarSystem s in game.Systems.Where(x => !cells[x].Hidden))
            {
                Owner owner = Knowledge.See(game, s, Owner.Alliance).Owner;
                bool idle = owner == Owner.Alliance && s.Managers[(int)kind] is { } m && Economy.Members(m).Count > 0
                    && m.Orders.Count == 0;
                Assert.Equal(MapFilter.Glyph(idle ? 15 : 0, owner, 5, 4, d, 1), cells[s].Glyph);
            }
        }

        // A player system whose ship manager has a shipyard and no order, then one order.
        StarSystem yard = game.Systems.First(x => x.Owner == Owner.Alliance && !Cell(game, FilterModes.IdleShipyards,
            x).Hidden && x.Managers[(int)ManufacturingKind.Ship] is { Owner: Owner.Alliance });
        ManufacturingManager manager = yard.Managers[(int)ManufacturingKind.Ship]!;
        manager.Orders.Clear();
        uint shipyard = Definitions.Facilities.First(r => Family.Of(r.Common.Ref) == Families.Shipyard).Common.Ref;
        yard.Add(new Facility(shipyard, Owner.Alliance, game.NextId(), 1));
        Assert.Equal(MapFilter.Glyph(15, Owner.Alliance, 5, 4, 2, 1),
            Cell(game, FilterModes.IdleShipyards, yard).Glyph);
        manager.Orders.Add(new GameObject(Definitions.Fighters.First(r => r.Alliance != 0).Common.Ref, Owner.Alliance,
            game.NextId()));
        Assert.Equal(MapFilter.Glyph(0, Owner.Alliance, 5, 4, 2, 1), Cell(game, FilterModes.IdleShipyards, yard).Glyph);
    }

    /// <summary>
    /// Defence modes count the owner's Usable units directly in the system, default thresholds unless noted: Troopers
    /// [16, 20), Fighter Squadrons [28, 32), Death Star Shields [37, 38) with (1, 1, 1, 1), Planetary Shields [36, 37),
    /// Defense Batteries [34, 35) plus [35, 36), and the advisor defences mode troops plus [34, 40) plus fighters.
    /// </summary>
    [GameFact]
    public void DefenceModesCountTheOwnersUnits()
    {
        GameState game = Game();
        StarSystem s = EmptyExplored(game);
        Owner owner = Knowledge.See(game, s, Owner.Alliance).Owner;
        uint Defence(uint family) => Definitions.DefenseFacilities.First(r => Family.Of(r.Common.Ref) == family)
            .Common.Ref;
        Seen(game, s, new GameObject(Refs.AllianceArmy, owner, game.NextId()));
        Seen(game, s, new GameObject(Refs.AllianceArmy, owner, game.NextId()));
        Seen(game, s, new GameObject(Refs.AllianceArmy, owner, game.NextId()) { Usable = false });
        Seen(game, s, new GameObject(Definitions.Fighters.First(r => r.Alliance != 0).Common.Ref, owner,
            game.NextId()));
        Seen(game, s, new GameObject(Defence(Families.IonCannon), owner, game.NextId()));
        Seen(game, s, new GameObject(Defence(Families.Gun), owner, game.NextId()));
        Seen(game, s, new GameObject(Defence(Families.PlanetaryShield), owner, game.NextId()));
        int Default(int c) => MapFilter.Glyph(c, owner, 6, 5, 3, 2);

        Assert.Equal(Default(2), Cell(game, FilterModes.Troopers, s).Glyph);
        Assert.Equal(Default(1), Cell(game, FilterModes.FighterSquadrons, s).Glyph);
        Assert.Equal(MapFilter.Glyph(0, owner, 1, 1, 1, 1), Cell(game, FilterModes.DeathStarShields, s).Glyph);
        Assert.Equal(Default(1), Cell(game, FilterModes.PlanetaryShields, s).Glyph);
        Assert.Equal(Default(2), Cell(game, FilterModes.DefenseBatteries, s).Glyph);
        Assert.Equal(Default(2 + 3 + 1), Cell(game, FilterModes.AdvisorDefenses, s).Glyph);
    }
}
