using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// System planet window (235 x 304, background 10577): tabs 1 Personnel / 2 Trooper Regiments / 3 Fighter
/// Squadrons / 4 Planetary Shields / 5 Planetary Batteries; list at (7, 81) 222 x 210, cells 70 x 70, skin 10700, large
/// pictures + names; tabs 1-3 draggable. Tabs 4 and 5 use 10553 / 10550 when any exist, else 10555 / 10552. Tabs 1-3
/// use the triplet of the view owner: for A, id - 6 / - 5 / - 4, and for E, id - 3 / - 2 / - 1 (up has / down / up
/// none). A neutral system uses the grey id for all three. Selected cell: frame 10578 (owner 1) or 10579 (owner 2, 3)
/// over the picture (Inferred role), name in red / green / cyan.
/// </summary>
public partial class PlanetWindow : SystemWindow
{
    // Tab titles and tooltips, in tab order.
    static readonly int[] TabTitles = [StrategyTexts.PlanetPersonnel, StrategyTexts.PlanetTrooperRegiments,
        StrategyTexts.PlanetFighterSquadrons, StrategyTexts.PlanetShields, StrategyTexts.PlanetBatteries];

    int _tab = ControlIds.PlanetPersonnelTab;
    List<ViewObject> _items = [];
    readonly List<FrontButton> _tabs = [];
    CellList _list = null!;

    /// <summary>Creates the planet window.</summary>
    public PlanetWindow(MainScreen screen, WindowAddress id, StarSystem s)
        : base(screen, id, s, StrategyBitmaps.PlanetWindowBackground, new Vector2(235, 304)) { }

    /// <summary>Bitmap id of the window's icon (Alliance form).</summary>
    public override ushort Icon => StrategyBitmaps.PlanetUnitsIconAlliance;

    /// <summary>Builds the controls of the planet window when it enters the scene tree.</summary>
    public override void _Ready()
    {
        base._Ready();
        _list = List(new Rect2(7, 81, 222, 210), new Vector2(70, 70), StrategyRcData.PlanetWindowScrollSkin,
            i => _items.ElementAtOrDefault(i).Object,
            (l, i, r) => DrawObjectCell(l, i, r, _items[i], small: false, 40, SkinOwner == SimOwner.Alliance
                ? StrategyBitmaps.PlanetCellSelectedAlliance : StrategyBitmaps.PlanetCellSelectedEmpire,
                SkinOwner switch
                {
                    SimOwner.Alliance => new Color(1, 0, 0),
                    SimOwner.Empire => new Color(0, 1, 0),
                    _ => new Color(0, 1, 1)
                }, wrap: true), draggable: true);
        Active = _list;
        int[] xs = [28, 64, 100, 136, 172];
        for (int t = ControlIds.PlanetPersonnelTab; t <= ControlIds.PlanetBatteriesTab; t++)
        {
            int tab = t;
            _tabs.Add(Tab(xs[TabIndex(t)], 20, 36, 33, 0, 0, TabTitles[TabIndex(t)], () => SelectTab(tab)));
        }
        SelectTab(ControlIds.PlanetPersonnelTab);
    }

    // Position of a tab id in the tab order.
    static int TabIndex(int tab) => tab - ControlIds.PlanetPersonnelTab;

    /// <summary>Object behind row i of the list, or null when the row has none.</summary>
    protected override GameObject? ItemOf(CellList list, int i) => _items.ElementAtOrDefault(i).Object;

    void SelectTab(int tab)
    {
        _tab = tab;
        _list.Selected.Clear();
        _list.First = 0;
        Refresh();
    }

    /// <summary>Re-reads the game state into the planet window.</summary>
    public override void Refresh()
    {
        if (Screen.Game is null || _tabs.Count == 0)
        {
            return;
        }

        _items = ScreenViews.Planet(Game, Sys, _tab, Side);
        _list.Count = _items.Count;
        for (int t = ControlIds.PlanetPersonnelTab; t <= ControlIds.PlanetBatteriesTab; t++)
        {
            bool any = ScreenViews.Planet(Game, Sys, t, Side).Count > 0;
            (int up, int down) = t switch
            {
                ControlIds.PlanetShieldsTab => (any ? StrategyBitmaps.ShieldsTabUp : StrategyBitmaps.ShieldsTabNone,
                    StrategyBitmaps.ShieldsTabDown),
                ControlIds.PlanetBatteriesTab => (any ? StrategyBitmaps.BatteriesTabUp
                    : StrategyBitmaps.BatteriesTabNone, StrategyBitmaps.BatteriesTabDown),
                _ => TabImages(new[] { StrategyBitmaps.PersonnelTabNeutral, StrategyBitmaps.TrooperRegimentsTabNeutral,
                    StrategyBitmaps.FighterSquadronsTabNeutral }[TabIndex(t)], any),
            };
            FrontButton b = _tabs[TabIndex(t)];
            (b.Up, b.Down, b.CheckedImage) = (Bitmap(up), Bitmap(down), Bitmap(down));
            b.Checked = t == _tab;
        }
        _list.QueueRedraw();
        QueueRedraw();
    }

    (int, int) TabImages(int id, bool any) => SkinOwner switch
    {
        SimOwner.Alliance => (any ? id - 6 : id - 4, id - 5),
        SimOwner.Empire => (any ? id - 3 : id - 1, id - 2),
        _ => (id, id),
    };

    /// <summary>Selects the given object in the planet window.</summary>
    public override void SelectObject(GameObject o)
    {
        for (int t = ControlIds.PlanetPersonnelTab; t <= ControlIds.PlanetBatteriesTab; t++)
        {
            if (ScreenViews.Planet(Game, Sys, t, Side).FindIndex(v => v.Object == o) is var i && i >= 0)
            {
                SelectTab(t);
                _list.Select(i);
                return;
            }
        }
    }

    /// <summary>Text lines (2, 51) / (2, 63), white font 4: the tab's title and the count (Inferred).</summary>
    public override void _Draw()
    {
        base._Draw();
        Assets.DrawText(this, new Rect2(2, 51, 231, 12),
            Assets.Stra(TabTitles[TabIndex(_tab)]), 4, Colors.White, TextFormat.CentredRow);
        Assets.DrawText(this, new Rect2(2, 63, 228, 14), _items.Count.ToString(), 4, Colors.White,
            TextFormat.CentredRow);
    }
}
