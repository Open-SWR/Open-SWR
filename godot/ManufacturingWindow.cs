using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// System manufacturing window (226 x 304, background 10297): tabs Manufacturing (three manager rows: title,
/// destination, queue count + product picture or "No ... being built", progress bar = points / cost of the current
/// unit) and the facility tabs (cells 69 x 40, facility pictures by kind and state, Mines tab with empty deposit cells
/// 9005 up to the raw-material count). A row click selects the manager (Ctrl toggles); a second click on the selected
/// shipyard row's product renames (rename command); rows drag to a destination (the destination command); right click
/// opens the manager menu.
/// </summary>
public partial class ManufacturingWindow : SystemWindow
{
    static readonly (int Id, int X, int Tip, uint Lo, uint Hi, int Has, int None, int Down)[] Tabs =
    [
        (ControlIds.ShipyardsTab, 39, StrategyTexts.ShipyardsTab, Families.Shipyard, Families.TrainingFacility,
            StrategyBitmaps.ShipyardsTabUp, StrategyBitmaps.ShipyardsTabNone, StrategyBitmaps.ShipyardsTabDown),
        (ControlIds.TrainingFacilitiesTab, 77, StrategyTexts.TrainingFacilitiesTab, Families.TrainingFacility,
            Families.ConstructionYard, StrategyBitmaps.TrainingFacilitiesTabUp,
            StrategyBitmaps.TrainingFacilitiesTabNone, StrategyBitmaps.TrainingFacilitiesTabDown),
        (ControlIds.ConstructionYardsTab, 115, StrategyTexts.ConstructionYardsTab, Families.ConstructionYard,
            Families.ManufacturingEnd, StrategyBitmaps.ConstructionYardsTabUp,
            StrategyBitmaps.ConstructionYardsTabNone, StrategyBitmaps.ConstructionYardsTabDown),
        (ControlIds.RefineriesTab, 152, StrategyTexts.RefineriesTab, Families.Refinery, Families.RefineryEnd,
            StrategyBitmaps.RefineriesTabUp, StrategyBitmaps.RefineriesTabNone, StrategyBitmaps.RefineriesTabDown),
        (ControlIds.MinesTab, 190, StrategyTexts.MinesTab, Families.Mine, Families.Refinery,
            StrategyBitmaps.MinesTabUp, StrategyBitmaps.MinesTabNone, StrategyBitmaps.MinesTabDown),
    ];
    int _tab = ControlIds.ManufacturingTab;
    List<ManufacturingManager> _managers = [];
    readonly List<ManufacturingManager> _selected = [];
    List<ViewObject> _items = [];
    int _deposits;
    CellList _list = null!;
    FrontButton _manufacturing = null!;
    readonly List<FrontButton> _tabs = [];
    Vector2? _press;
    bool _dragging;

    /// <summary>Creates the manufacturing window.</summary>
    public ManufacturingWindow(MainScreen screen, WindowAddress id, StarSystem s)
        : base(screen, id, s, StrategyBitmaps.ManufacturingWindowBackground, new Vector2(226, 304)) { }

    /// <summary>Bitmap id of the window's icon (Alliance form).</summary>
    public override ushort Icon => StrategyBitmaps.FacilitiesIconAlliance;

    /// <summary>Builds the controls of the manufacturing window when it enters the scene tree.</summary>
    public override void _Ready()
    {
        base._Ready();
        _list = List(new Rect2(8, 77, 222 - 4, 225), new Vector2(69, 40), 0, i => _items.ElementAtOrDefault(i).Object,
            (l, i, r) =>
        {
            if (i >= _items.Count)
            {
                CellList.Centred(l, Bitmap(false, StrategyBitmaps.EmptyDeposit), new Vector2(67, 35), r);
            }
            else
            {
                int pic = ScreenViews.FacilityPicture(_items[i]);
                CellList.Centred(l, Bitmap(false, pic), new Vector2(67, 35), r);
                // Selected image: the owner-coloured frame over the centred picture (selected state, Inferred).
                if (l.Selected.Contains(i))
                {
                    CellList.Centred(l,
                    Bitmap(false,
                    SkinOwner switch
                    {
                        SimOwner.Alliance => StrategyBitmaps.FacilitySelectedAlliance,
                        SimOwner.Empire => StrategyBitmaps.FacilitySelectedEmpire,
                        _ => StrategyBitmaps.FacilitySelectedNeutral
                    }), new Vector2(67, 35), r);
                }
            }
        });
        _manufacturing = Tab(0, 20, 36, 33, 0, 0, StrategyTexts.Manufacturing,
            () => SelectTab(ControlIds.ManufacturingTab));
        foreach ((int Id, int X, int Tip, uint Lo, uint Hi, int Has, int None, int Down) t in Tabs)
        {
            int id = t.Id;
            _tabs.Add(Tab(t.X, 20, 36, 33, t.Has, t.Down, t.Tip, () => SelectTab(id)));
        }
        SelectTab(ControlIds.ManufacturingTab);
    }

    /// <summary>Object behind row i of the list, or null when the row has none.</summary>
    protected override GameObject? ItemOf(CellList list, int i) => _items.ElementAtOrDefault(i).Object;

    void SelectTab(int tab)
    {
        _tab = tab;
        _list.Visible = tab != ControlIds.ManufacturingTab;
        _list.Selected.Clear();
        _list.First = 0;
        Active = tab == ControlIds.ManufacturingTab ? null : _list;
        Refresh();
    }

    /// <summary>Re-reads the game state into the manufacturing window.</summary>
    public override void Refresh()
    {
        if (Screen.Game is null || _tabs.Count == 0)
        {
            return;
        }

        _managers = ScreenViews.ManagerRows(Sys);
        _selected.RemoveAll(m => !_managers.Contains(m));
        SimOwner owner = Knowledge.See(Game, Sys, Side).Owner;
        int up = owner switch
        {
            SimOwner.Alliance => StrategyBitmaps.ManufacturingTabAllianceUp,
            SimOwner.Empire => StrategyBitmaps.ManufacturingTabEmpireUp,
            _ => StrategyBitmaps.ManufacturingTabNeutralUp
        }, down = up - 1;
        (_manufacturing.Up, _manufacturing.Down, _manufacturing.CheckedImage) = (Bitmap(false, up),
            Bitmap(false, down), Bitmap(false, down));
        _manufacturing.Checked = _tab == ControlIds.ManufacturingTab;
        for (int i = 0; i < Tabs.Length; i++)
        {
            (int Id, int X, int Tip, uint Lo, uint Hi, int Has, int None, int Down) t = Tabs[i];
            bool has = ScreenViews.Facilities(Game, Sys, t.Lo, t.Hi, Side).Count > 0;
            _tabs[i].Up = Bitmap(false, has ? t.Has : t.None);
            _tabs[i].Checked = t.Id == _tab;
        }
        if (_tab != ControlIds.ManufacturingTab)
        {
            (int Id, int X, int Tip, uint Lo, uint Hi, int Has, int None, int Down) t = Tabs.First(x => x.Id == _tab);
            _items = ScreenViews.Facilities(Game, Sys, t.Lo, t.Hi, Side);
            // Raw material: the real value (views keep none, Inferred).
            _deposits = _tab == ControlIds.MinesTab ? Math.Max(0, Sys.RawMaterials - _items.Count) : 0;
            _list.Count = _items.Count + _deposits;
        }
        _list.QueueRedraw();
        QueueRedraw();
    }

    static Rect2 Row(int k) => new(8, 57 + 81 * k, 222, 81);

    // Panel origin of row k: header 10291... drawn at (55, 56 + 81k), its key column / row 0 = the white outline
    // (player screenshot; Inferred).
    static Vector2 Panel(int k) => new(55, 56 + 81 * k);

    // Product picture (61 x 25) right of the "Building" line (player screenshot; the (40, 15) spot overlaps the text;
    // Inferred).
    static Rect2 Product(int k) => new(Panel(k) + new Vector2(95, 28), new Vector2(61, 25));

    /// <summary>The selected items of the manufacturing lists.</summary>
    public override List<(GameObject Object, GroupMode Mode)> Selection =>
        _tab == ControlIds.ManufacturingTab ? [.. _selected.Select(m => ((GameObject)m, GroupMode.Object))]
            : base.Selection;

    /// <summary>Selects the given object in the manufacturing window.</summary>
    public override void SelectObject(GameObject o)
    {
        if (o is ManufacturingManager m)
        {
            SelectTab(ControlIds.ManufacturingTab);
            _selected.Clear();
            _selected.Add(m);
            QueueRedraw();
            return;
        }
        foreach ((int Id, int X, int Tip, uint Lo, uint Hi, int Has, int None, int Down) t in Tabs)
        {
            if (ScreenViews.Facilities(Game, Sys, t.Lo, t.Hi, Side).FindIndex(v => v.Object == o) is var i && i >= 0)
            {
                SelectTab(t.Id);
                _list.Select(i);
                return;
            }
        }
    }

    ManufacturingManager? RowAt(Vector2 p)
    {
        for (int k = 0; k < _managers.Count; k++)
        {
            if (Row(k).HasPoint(p))
            {
                return _managers[k];
            }
        }

        return null;
    }

    /// <summary>Handles raw input for the window.</summary>
    protected override void WindowInput(InputEvent e)
    {
        if (_tab != ControlIds.ManufacturingTab)
        {
            return;
        }

        switch (e)
        {
            case InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left or MouseButton.Right
            } b when RowAt(b.Position) is { } m:
                if (b.ButtonIndex == MouseButton.Left)
                {
                    (_press, _dragging) = (b.Position, false);
                }
                // Second click on the selected shipyard row's product name renames it (rename entry; own dialog).
                if (b.ButtonIndex == MouseButton.Left && !b.CtrlPressed && _selected is [var only] && only == m
                    && m.Kind == ManufacturingKind.Ship
                    && Knowledge.IsLive(m, Side) && m.Orders.Count > 0
                        && Product(_managers.IndexOf(m)).HasPoint(b.Position))
                {
                    Screen.Dispatch((int)CommandType.SetProductName, [(m, GroupMode.Object)]);
                    break;
                }
                if (!b.CtrlPressed && !_selected.Contains(m))
                { _selected.Clear(); _selected.Add(m); }
                QueueRedraw();
                break;
            case InputEventMouseMotion mm when _press is { } start && !_dragging
                && Input.IsMouseButtonPressed(MouseButton.Left)
                && new Rect2(8, 57, 222, 225).HasPoint(start) && RowAt(start) is { } pressed
                    && _selected.Contains(pressed):
                _dragging = true;
                // Drag image for 1 / 2 / 3 selected rows (A 10305-10307, E 10308-10310). Another side's rows drag too,
                // and their destination command fails the owner check.
                int image = SkinOwner switch
                {
                    SimOwner.Alliance => StrategyBitmaps.ManagerDragAlliance,
                    SimOwner.Empire => StrategyBitmaps.ManagerDragEmpire,
                    _ => 0
                };
                Screen.BeginDrag(this, start + GetGlobalRect().Position, image == 0 ? null
                    : Bitmap(false, image + Math.Min(_selected.Count, 3) - 1), new Vector2(36, 36));
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } up:
                if (!_dragging && _press is not null && up.CtrlPressed && RowAt(up.Position) is { } t)
                {
                    if (!_selected.Remove(t))
                    {
                        _selected.Add(t);
                    }

                    QueueRedraw();
                }
                (_press, _dragging) = (null, false);
                break;
            case InputEventMouseButton
            {
                Pressed: false,
                ButtonIndex: MouseButton.Right
            } r when RowAt(r.Position) is not null && _selected.Count > 0:
                Screen.OpenObjectMenu(Selection, GetGlobalMousePosition());
                break;
        }
    }

    /// <summary>Draws the manufacturing window.</summary>
    public override void _Draw()
    {
        base._Draw();
        if (_tab != ControlIds.ManufacturingTab)
        {
            return;
        }

        (int, int, int)[] kinds =
            [ (StrategyTexts.ShipConstruction, StrategyTexts.NoShipsBuilt, StrategyTexts.Building),
            (StrategyTexts.TroopsInTraining, StrategyTexts.NoTroopsTraining, StrategyTexts.Training),
            (StrategyTexts.FacilitiesUnderConstruction, StrategyTexts.NoFacilitiesBuilt, StrategyTexts.Building) ];
        // Left strip 10298 (46 x 226, colour-keyed: per kind facility picture 46 x 46 + count box 46 x 16 at y 48,
        // kinds at y 0 / 81 / 161) with "active:total" of each facility type; position from a player screenshot,
        // Inferred.
        var strip = new Vector2(6, 72);
        if (Bitmap(false, StrategyBitmaps.FacilityCountStrip) is { } stripImage)
        {
            DrawTextureRect(stripImage,
            new Rect2(strip, new Vector2(46, 226)), false);
            DrawLog.Bitmap(this, stripImage,
            new Rect2(strip, new Vector2(46, 226)));
        }
        for (int kind = 0; kind < 3; kind++)
        {
            var facilities = ScreenViews.Facilities(Game, Sys, Families.Shipyard + (uint)kind,
                Families.TrainingFacility + (uint)kind, Side).Where(f => !f.Destroyed).ToList();
            Assets.DrawText(this,
                new Rect2(strip + new Vector2(0, new[] { 0, 81, 161 }[kind] + 48), new Vector2(46, 16)),
                $"{facilities.Count(f => f.Usable)}:{facilities.Count}", 10, Colors.White, TextFormat.CentredRow);
        }
        for (int k = 0; k < _managers.Count; k++)
        {
            ManufacturingManager m = _managers[k];
            Vector2 p = Panel(k);
            int kind = m.Kind switch { ManufacturingKind.Ship => 0, ManufacturingKind.Training => 1, _ => 2 };
            (int title, int empty, int building) = kinds[kind];
            // openswr (player screenshot): black shadow 3 px right / below, white outline around header and box (cut
            // top-right corner like the header bitmap), box interior shows the background.
            DrawRect(new Rect2(p + new Vector2(163, 3), new Vector2(3, 76)), Colors.Black);
            DrawLog.Fill(this, new Rect2(p + new Vector2(163, 3), new Vector2(3, 76)), Colors.Black);
            DrawRect(new Rect2(p + new Vector2(3, 76), new Vector2(163, 3)), Colors.Black);
            DrawLog.Fill(this, new Rect2(p + new Vector2(3, 76), new Vector2(163, 3)), Colors.Black);
            Vector2[] outline = [p + new Vector2(0.5f, 0.5f), p + new Vector2(156.5f, 0.5f), p
                + new Vector2(161.5f, 5.5f), p + new Vector2(161.5f, 75.5f), p + new Vector2(0.5f, 75.5f), p
                + new Vector2(0.5f, 0.5f)];
            DrawPolyline(outline, Colors.White);
            DrawLog.Polyline(this, outline, Colors.White);
            DrawLine(p + new Vector2(0, 13.5f), p + new Vector2(162, 13.5f), Colors.White);
            DrawLog.Segment(this, p + new Vector2(0, 13.5f), p + new Vector2(162, 13.5f), Colors.White);
            // Header bar 162 x 13, the first image while the row is selected.
            int header = SkinOwner switch
            {
                SimOwner.Alliance => StrategyBitmaps.ManagerHeaderAlliance,
                SimOwner.Empire => StrategyBitmaps.ManagerHeaderEmpire,
                _ => StrategyBitmaps.ManagerHeaderNeutral
            }
                + (_selected.Contains(m) ? 0 : 1);
            if (Bitmap(false, header) is { } bar0)
            {
                DrawTextureRect(bar0, new Rect2(p, new Vector2(162, 13)),
                false);
                DrawLog.Bitmap(this, bar0, new Rect2(p, new Vector2(162, 13)));
            }
            Assets.DrawText(this, new Rect2(p + new Vector2(5, 1), new Vector2(155, 14)), Assets.Stra(title), 10,
                Colors.White, TextFormat.Row);
            // Lines (player screenshot): "No ... being built" or the product name, then "Building: n", then
            // "Destination: ..." above the bar another side's manager: its frozen view (queue count, TargetKey); the
            // view keeps no queue contents, so no product name, picture or progress (Inferred).
            bool live = Knowledge.IsLive(m, Side);
            int count = Knowledge.QueueCount(Game, m, Side);
            if (count == 0)
            {
                Assets.DrawText(this, new Rect2(p + new Vector2(5, 20), new Vector2(155, 14)), Assets.Stra(empty), 10,
                    Colors.White, TextFormat.Row);
            }
            else if (!live)
            {
                Assets.DrawText(this, new Rect2(p + new Vector2(5, 49), new Vector2(90, 14)), Assets.Stra(building)
                    + count, 10, Colors.White, TextFormat.Row);
            }
            else
            {
                ViewObject v = ScreenViews.View(Game, m.Orders[0], Side) with { Completed = true };
                Assets.DrawText(this, new Rect2(p + new Vector2(5, 20), new Vector2(155, 14)),
                    Screen.ObjectName(m.Orders[0]), 10, Colors.White, TextFormat.Row);
                Assets.DrawText(this, new Rect2(p + new Vector2(5, 49), new Vector2(90, 14)), Assets.Stra(building)
                    + m.Orders.Count, 10, Colors.White, TextFormat.Row);
                // Product picture (large form).
                DrawPicture(this, v, Product(k), small: false);
            }
            Assets.DrawText(this, new Rect2(p + new Vector2(5, 59), new Vector2(155, 14)), StrategyText.Destination
                + (Knowledge.TargetKey(m, Side) is { } target ? Screen.ObjectName(target) : ""), 10, Colors.White,
                TextFormat.Row);
            // Progress bar at (56, 127 / 208 / 289), 160 x 4: black track, fill = points of the current unit / its cost
            // (fill colour from the player screenshot).
            var bar = new Rect2(56, 127 + 81 * k, 160, 4);
            DrawRect(bar, Colors.Black);
            DrawLog.Fill(this, bar, Colors.Black);
            int max = !live || m.Orders.Count == 0 ? 0 : Economy.Required(Game, m);
            if (max <= 0)
            {
                continue;
            }

            var done = new Rect2(bar.Position,
                new Vector2(bar.Size.X * Math.Clamp(m.CompletedPoints, 0, max) / max, 4));
            DrawRect(done, Color.Color8(255, 255, 110));
            DrawLog.Fill(this, done, Color.Color8(255, 255, 110));
        }
    }
}
