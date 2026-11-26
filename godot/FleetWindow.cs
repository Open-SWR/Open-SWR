using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using TextItemSize = OpenSWR.Data.TextItemSize;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// Fleet window (235 x 304, background 10770): fleet list at (4, 29) 91 x 266, cells 91 x 50, skin 10699 (every
/// fleet at the system, any owner; the first one is selected at open, as observed in the original; double click expands
/// a fleet's capital ships beneath it, Inferred); info area: the single
/// selected fleet's name and picture 10425 / 10475 with the Enroute / Damaged overlays; tab bar Ships / Fighter
/// Squadrons / Troop Regiments / Personnel (images of the shown fleets' side); contents list 200 at (101, 127) 133 x
/// 164, cells 125 x 50; the Ships tab lists the selected fleets' capital ships alphabetically by name (as observed in
/// the original).
/// </summary>
public partial class FleetWindow : SystemWindow
{
    readonly HashSet<GameObject> _expanded = [];
    List<(ViewObject Item, bool Ship)> _rows = [];
    List<ViewObject> _contents = [];
    // Presence masks of the rows and contents cells.
    Presence[] _masks = [];
    Presence[] _contentMasks = [];
    // Tabs of fighters, troops and characters.
    static readonly Presence[] TabPresence = [new(Fighters: true), new(Troops: true), new(Characters: true)];
    int _tab = ControlIds.FleetShipsTab;
    CellList _fleets = null!;
    CellList _list = null!;
    readonly List<FrontButton> _tabs = [];

    /// <summary>Creates the fleet window.</summary>
    public FleetWindow(MainScreen screen, WindowAddress id, StarSystem s)
        : base(screen, id, s, StrategyBitmaps.FleetWindowBackground, new Vector2(235, 304)) { }

    /// <summary>Bitmap id of the window's icon (Alliance form).</summary>
    public override ushort Icon => StrategyBitmaps.FleetsIconAlliance;

    /// <summary>Builds the controls of the fleet window when it enters the scene tree.</summary>
    public override void _Ready()
    {
        base._Ready();
        _fleets = List(new Rect2(4, 29, 91, 266), new Vector2(91, 50), StrategyRcData.FleetWindowScrollSkin,
            i => _rows.ElementAtOrDefault(i).Item.Object, DrawRow, draggable: true);
        _fleets.Activated =
            i =>
            {
                if (!_rows[i].Ship)
                {
                    if (!_expanded.Remove(_rows[i].Item.Object))
                    {
                        _expanded.Add(_rows[i].Item.Object);
                    }

                    Refresh();
                }
            };
        _fleets.SelectionChanged = () => { KeepPlayerSide(); _list.Selected.Clear(); _list.First = 0; Refresh(); };
        _list = List(new Rect2(101, 127, 133, 164), new Vector2(125, 50), StrategyRcData.FleetWindowScrollSkin,
            i => _contents.ElementAtOrDefault(i).Object, DrawContents, draggable: true);
        for (int t = 0; t < 4; t++)
        {
            int tab = ControlIds.FleetShipsTab + t;
            _tabs.Add(Tab(99 + 1 + 32 * t, 96, 31, 28, 0, 0,
                new[] { StrategyTexts.FleetShips, StrategyTexts.FleetFighterSquadrons,
                StrategyTexts.FleetTroopRegiments, StrategyTexts.FleetPersonnel }[t],
                () => { _tab = tab; _list.Selected.Clear(); _list.First = 0; Refresh(); }));
        }
        Active = _fleets;
        Refresh();
        // The first fleet is selected at open (observed in the original).
        if (_rows.Count > 0)
        {
            _fleets.Select(0);
        }
    }

    /// <summary>Object behind row i of the list, or null when the row has none.</summary>
    protected override GameObject? ItemOf(CellList list, int i) =>
        list == _fleets ? _rows.ElementAtOrDefault(i).Item.Object : _contents.ElementAtOrDefault(i).Object;

    /// <summary>
    /// Skin: no fleet gives the system's view owner; else the player side if a fleet's view owner is it, else the enemy
    /// side.
    /// </summary>
    protected override SimOwner SkinOwner =>
        !_rows.Any(r => !r.Ship) ? base.SkinOwner : _rows.Any(r => !r.Ship && r.Item.Owner == Side) ? Side
            : Side == SimOwner.Alliance ? SimOwner.Empire : SimOwner.Alliance;

    List<GameObject> SelectedFleets => [.. _fleets.Selected.Select(i => _rows.ElementAtOrDefault(i))
        .Where(r => r.Item.Object is Fleet).Select(r => r.Item.Object)];

    /// <summary>The selected rows' objects: fleets and capital ships (contents).</summary>
    List<GameObject> SelectedRows => [.. _fleets.Selected.Where(i => i < _rows.Count)
        .Select(i => _rows[i].Item.Object)];

    /// <summary>
    /// Selection rule: with a player-side row selected, the other sides' selected rows are deselected.
    /// </summary>
    void KeepPlayerSide()
    {
        if (_fleets.Selected.Any(i => i < _rows.Count && _rows[i].Item.Owner == Side))
        {
            _fleets.Selected.RemoveWhere(i => i >= _rows.Count || _rows[i].Item.Owner != Side);
        }
    }

    /// <summary>Re-reads the game state into the fleet window.</summary>
    public override void Refresh()
    {
        if (Screen.Game is null || _tabs.Count == 0)
        {
            return;
        }

        List<GameObject> selected = SelectedRows;
        _rows = [];
        foreach (ViewObject f in ScreenViews.Fleets(Game, Sys, Side))
        {
            _rows.Add((f, false));
            if (_expanded.Contains(f.Object))
            {
                _rows.AddRange(ScreenViews.Ships(Game, f.Object, Side).Select(x => (x, true)));
            }
        }
        _fleets.Count = _rows.Count;
        _masks = [.. _rows.Select(r => ScreenViews.PresenceMask(Game, r.Item.Object, Side))];
        _fleets.Selected.Clear();
        foreach (GameObject f in selected)
        {
            if (_rows.FindIndex(r => r.Item.Object == f) is var i && i >= 0)
            {
                _fleets.Selected.Add(i);
            }
        }
        // openswr: the selected fleets left while others remain: the first fleet, as at open.
        if (selected.Count > 0 && _fleets.Selected.Count == 0 && _rows.FindIndex(r => !r.Ship) is var first
            && first >= 0)
        {
            _fleets.Selected.Add(first);
            _list.Selected.Clear();
            _list.First = 0;
        }
        // Tab enabling: the OR of the selected rows' masks; a single selected ship row moves an active Ships tab to the
        // fighters tab.
        Presence mask = _fleets.Selected.Where(i => i < _masks.Length)
            .Aggregate(Presence.None, (m, i) => m.Or(_masks[i]));
        if (_tab == ControlIds.FleetShipsTab && _fleets.Selected.Count == 1 && _rows[_fleets.Selected.Min].Ship)
        {
            _tab = ControlIds.FleetFightersTab;
        }
        // Ships tab: the selected fleet's capital ships in alphabetical order of their names (observed; ties keep key
        // order).
        _contents = ScreenViews.FleetContents(Game, SelectedRows, _tab, Side);
        if (_tab == ControlIds.FleetShipsTab)
        {
            _contents = [.. _contents.OrderBy(v => Screen.ObjectName(v.Object), StringComparer.OrdinalIgnoreCase)];
        }

        _contentMasks = [.. _contents.Select(v => Family.IsCapitalShip(v.Object.Type)
            ? ScreenViews.PresenceMask(Game, v.Object, Side) : Presence.None)];
        _list.Count = _contents.Count;
        // The tab group of the panel side (Inferred).
        bool one = PanelSide == SimOwner.Alliance;
        // Tabs disabled (state 64) without the Fighters / Troops / Characters presence flag: the greyed up image (up +
        // 3: 10413-10415 / 10463-10465 by viewing; Inferred).
        for (int t = 0; t < 4; t++)
        {
            FrontButton b = _tabs[t];
            bool off = t > 0 && !mask.Includes(TabPresence[t - 1]);
            int up = (one ? StrategyBitmaps.FleetTabAllianceUpBase : StrategyBitmaps.FleetTabEmpireUpBase) + t
                + (off ? 3 : 0),
                down = (one ? StrategyBitmaps.FleetTabAllianceDownBase : StrategyBitmaps.FleetTabEmpireDownBase) + t;
            (b.Up, b.Down, b.CheckedImage) = (Bitmap(false, up), Bitmap(false, down), Bitmap(false, down));
            b.Disabled = off;
            b.Checked = ControlIds.FleetShipsTab + t == _tab;
            b.Visible = _fleets.Selected.Count > 0;
        }
        // openswr: no detail panel without a selection (every fleet gone).
        _list.Visible = _fleets.Selected.Count > 0;
        _fleets.QueueRedraw();
        _list.QueueRedraw();
        QueueRedraw();
    }

    /// <summary>Selects the given object in the fleet window.</summary>
    public override void SelectObject(GameObject o)
    {
        GameObject? fleet = o is Fleet ? o : o.Container is Fleet f ? f : o.Container?.Container is Fleet g ? g : null;
        if (fleet is null)
        {
            return;
        }

        if (o != fleet)
        {
            _expanded.Add(fleet);
        }

        Refresh();
        _fleets.Select(_rows.FindIndex(r => r.Item.Object == fleet));
        Active = _fleets;
        if (o == fleet)
        {
            return;
        }

        int tab = Family.IsCapitalShip(o.Type) ? ControlIds.FleetShipsTab
            : Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters ? ControlIds.FleetFightersTab
            : Family.IsTroop(o.Type) ? ControlIds.FleetTroopsTab : ControlIds.FleetPersonnelTab;
        _tab = tab;
        Refresh();
        _list.Select(_contents.FindIndex(v => v.Object == o));
        Active = _list;
    }

    /// <summary>
    /// T_dest: the cell under the point in either list, else the system; T_move: a fleet-list cell, a contents cell
    /// only on the Ships tab, else the system.
    /// </summary>
    public override GameObject? DestAt(Vector2 local) => CellAt(local) ?? Sys;
    /// <summary>Move target at a point: the fleet or ship cell under it, else the selected fleet.</summary>
    public override GameObject? MoveAt(Vector2 local)
    {
        if (new Rect2(_fleets.Position, _fleets.Size).HasPoint(local) && _fleets.At(local - _fleets.Position) is var i
            && i >= 0)
        {
            return _rows[i].Item.Object;
        }

        if (_tab == ControlIds.FleetShipsTab && new Rect2(_list.Position, _list.Size).HasPoint(local)
            && _list.At(local - _list.Position) is var j && j >= 0)
        {
            return _contents[j].Object;
        }
        // openswr deviation: elsewhere in the contents list (the fighter / troop / personnel tabs) the single selected
        // fleet, not the system.
        if (new Rect2(_list.Position, _list.Size).HasPoint(local) && SelectedFleets is [var fleet])
        {
            return fleet;
        }

        return Sys;
    }

    /// <summary>
    /// Fleet-list row (91 x 50): fleet cell = picture (overlays first) at (5, 5), dotted white
    /// connector (2, 6)-(5, 6), expanded (2, 6)-(6, 6) and (2, 6)-(2, 50); ship row = picture at (5, 15), connector (2,
    /// 0)-(2, 50) with a following ship row, else (2, 0)-(2, 6) and (2, 6)-(5, 6); then the name, the presence icons at
    /// y 33 and, selected, 10401 / 10451 (by owner) over it at (0, 0).
    /// </summary>
    void DrawRow(CellList l, int i, Rect2 r)
    {
        (ViewObject v, bool ship) = _rows[i];
        Vector2 p = r.Position;
        DrawLayers(l, v, p + (ship ? new Vector2(5, 15) : new Vector2(5, 5)));
        void Dots(int x0, int y0, int x1, int y1) => Dotted(l, p + new Vector2(x0, y0), p + new Vector2(x1, y1));
        if (!ship)
        {
            bool expanded = _expanded.Contains(v.Object);
            Dots(2, 6, expanded ? 6 : 5, 6);
            if (expanded)
            {
                Dots(2, 6, 2, 50);
            }
        }
        else if (i + 1 < _rows.Count && _rows[i + 1].Ship)
        {
            Dots(2, 0, 2, 50);
        }
        else
        { Dots(2, 0, 2, 6); Dots(2, 6, 5, 6); }
        // shortcut: the name's rect is not specced in the original. Ship rows put the name above the picture, fleets
        // put it under. Icons are drawn over.
        string name = Screen.ObjectName(v.Object);
        Rect2 text = ship ? new Rect2(p.X, p.Y, r.Size.X, 15) : new Rect2(p.X, p.Y + 30, r.Size.X, 20);
        Assets.DrawCellText(l, text, name, 10, Colors.White, Assets.TextWidth(10, name) > r.Size.X - 5 ? TextFormat.Row
            : TextFormat.CentredRow);
        DrawPresence(l, p, _masks.ElementAtOrDefault(i), v.Owner, 33);
        if (l.Selected.Contains(i))
        {
            DrawBitmap(l, v.Owner == SimOwner.Alliance ? StrategyBitmaps.FleetRowSelectedAlliance
            : StrategyBitmaps.FleetRowSelectedEmpire, p);
        }
    }

    /// <summary>
    /// Contents cell (125 x 50): picture at (28, 4), a capital ship's presence icons at y 23, the name under it;
    /// selected: 10420 / 10470 (panel side) at (1, 1).
    /// </summary>
    void DrawContents(CellList l, int i, Rect2 r)
    {
        ViewObject v = _contents[i];
        Vector2 p = r.Position;
        DrawLayers(l, v, p + new Vector2(28, 4));
        string name = Screen.ObjectName(v.Object);
        Assets.DrawCellText(l, new Rect2(p.X, p.Y + 34, r.Size.X, 16), name, 9, Colors.White,
            Assets.TextWidth(9, name) > r.Size.X - 5 ? TextFormat.Row : TextFormat.CentredRow);
        DrawPresence(l, p, _contentMasks.ElementAtOrDefault(i), v.Owner, 23);
        if (l.Selected.Contains(i))
        {
            DrawBitmap(l, PanelSide == SimOwner.Alliance ? StrategyBitmaps.ContentsSelectedAlliance
            : StrategyBitmaps.ContentsSelectedEmpire, p + new Vector2(1, 1));
        }
    }

    /// <summary>
    /// Panel side (for the cover): the player side when a player-side row is selected, else the other side.
    /// </summary>
    SimOwner PanelSide => _fleets.Selected.Any(i => i < _rows.Count && _rows[i].Item.Owner == Side) ? Side
        : Side == SimOwner.Alliance ? SimOwner.Empire : SimOwner.Alliance;

    void DrawLayers(CanvasItem c, ViewObject v, Vector2 at)
    {
        foreach ((Texture2D t, Vector2 size) in ModArt.Layers(Game, v.Object,
            ScreenViews.Picture(Game, v, Side, small: false, overlays: true)))
        {
            c.DrawTextureRect(t, new Rect2(at, size), false);
            DrawLog.Bitmap(c, t, new Rect2(at, size));
        }
    }

    static void DrawPresence(CanvasItem c, Vector2 cell, Presence mask, SimOwner owner, int y)
    {
        foreach ((int id, int x) in ScreenViews.PresenceIcons(mask, owner))
        {
            DrawBitmap(c, id, cell + new Vector2(x, y));
        }
    }

    static void DrawBitmap(CanvasItem c, int id, Vector2 at)
    {
        if (Bitmap(false, id) is not { } t)
        {
            return;
        }

        var r = new Rect2(at, Assets.BitmapSize((ushort)id, "STRATEGY.DLL"));
        c.DrawTextureRect(t, r, false);
        DrawLog.Bitmap(c, t, r);
    }

    /// <summary>1-px dotted white pen (PS_DOT), end point exclusive as GDI.</summary>
    static void Dotted(CanvasItem c, Vector2 a, Vector2 b)
    {
        var half = new Vector2(0.5f, 0.5f);
        c.DrawDashedLine(a + half, b + half - (b - a).Normalized(), Colors.White, 1, 1);
        DrawLog.Segment(c, a, b, Colors.White);
    }

    static readonly Dictionary<int, Texture2D?> Panels = [];

    /// <summary>
    /// Cover (WM_PAINT): with a selection, the panel side's 132 x 266 panel (A 10407 / E 10457) opaque at
    /// (97, 29); then the info picture at (100, 42): one selected ship row gives its 122 x 50 picture, else selected
    /// fleets give 10425 / 10475 by panel side, centred, y 0, with the last selected fleet's Enroute / Damaged overlays
    /// first. Without a selection the background 10770 stays whole.
    /// </summary>
    protected override void DrawCover()
    {
        if (_fleets is null || _fleets.Selected.Count == 0)
        {
            return;
        }

        bool a = PanelSide == SimOwner.Alliance;
        int id = a ? StrategyBitmaps.FleetPanelAlliance : StrategyBitmaps.FleetPanelEmpire;
        if (!Panels.TryGetValue(id, out Texture2D? panel))
        {
            Panels[id] = panel = Assets.Indexed((ushort)id, "STRATEGY.DLL") is { } b ? Assets.Texture(b, -1) : null;
        }

        if (panel is not null)
        {
            DrawTextureRect(panel, new Rect2(97, 29, 132, 266), false);
            DrawLog.Bitmap(this, panel, new Rect2(97, 29, 132, 266));
        }
        if (_fleets.Selected.Count == 1 && _fleets.Selected.Min < _rows.Count
            && _rows[_fleets.Selected.Min] is { Ship: true } row)
        {
            foreach ((Texture2D t, Vector2 size) in ModArt.Layers(Game, row.Item.Object,
                ScreenViews.Picture(Game, row.Item, Side, small: true, overlays: true)))
            {
                DrawTextureRect(t, new Rect2(100, 42, size), false);
                DrawLog.Bitmap(this, t, new Rect2(100, 42, size));
            }
            return;
        }
        List<GameObject> fleets = SelectedFleets;
        if (fleets.Count == 0)
        {
            return;
        }

        ViewObject v = ScreenViews.View(Game, fleets[^1], Side);
        foreach ((ushort pic,
            bool on) in new[] { (a ? StrategyBitmaps.FleetEnrouteOverlayAlliance
            : StrategyBitmaps.FleetEnrouteOverlayEmpire, v.Enroute),
            (a ? StrategyBitmaps.FleetDamagedOverlayAlliance : StrategyBitmaps.FleetDamagedOverlayEmpire, v.Damaged),
            (a ? StrategyBitmaps.FleetPictureAlliance : StrategyBitmaps.FleetPictureEmpire, true) })
        {
            if (on)
            {
                DrawBitmap(this, pic,
                new Vector2(100 + (125 - Assets.BitmapSize((ushort)pic, "STRATEGY.DLL").X) / 2, 42));
            }
        }
    }

    /// <summary>
    /// Info text: the name of the single selected fleet or ship, (100, 29) 128 x 25, font 5, left / top, clipped to its
    /// fixed size.
    /// </summary>
    public override void _Draw()
    {
        base._Draw();
        if (_fleets.Selected.Count != 1 || _fleets.Selected.Min >= _rows.Count)
        {
            return;
        }

        Assets.DrawTextItem(this, new Rect2(100, 29, 128, 25),
            Screen.ObjectName(_rows[_fleets.Selected.Min].Item.Object), 5, Colors.White, TextFormat.TopLeft,
            TextItemSize.FixedClipped);
    }
}
