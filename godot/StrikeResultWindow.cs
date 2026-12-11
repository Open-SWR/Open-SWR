using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// Filters of the strike result window: the six category buttons (filter group, family ranges), in button order.
/// </summary>
enum StrikeFilter { CapitalShips, Fighters, Manufacturing, DefenceFacilities, Troops, Personnel }

/// <summary>
/// Bombardment / assault result window (window type) on a strike message:
/// opened by the attacker's kind-7 add (observed in the original) and from the message window for any strike message,
/// the defender's too (observed in the original); modeless, the clock keeps running. Frame 10335 / 10336, side strip at
/// x 412 (A) / 415 (E), picture at (12, 13), title (font 11) and body (font 6, shadowed); tabs summary, attacker,
/// system, display (image 5) with the go-to buttons (29, 182) / (226, 182) 169 x 96; tab images by the attacker
/// side (a 0 after a load names side 2). Unit list (37, 136) 347 x 166: cells 165 x 70 in two columns (Operational 6450
/// / Destroyed 6451) or, for personnel, 110 x 50 in three (Survivors 6452 / Captured 6453 / Killed 6454), rows filled
/// in parallel, an empty column shows one text cell (34086 for lists 1 / 3, 6465 for list 2); filter group by family
/// range (capital ships, fighters, manufacturing, defences, troops, personnel; default capital ships for bombardment,
/// troops for assault). Cell = the player's view picture centred plus its name below (GOKRES p 122 x 50 with overlays,
/// personnel p in the large form 61 x 25; name font 9 Inferred; column heads above the list at y 117, Inferred);
/// summary page black inside the opening under the picture. OK (command 10) / Esc / Enter close; then
/// <see cref="Reopen"/> runs (the message window's list on its remembered tab); a go-to clears it. A loaded message has
/// no lists (empty tabs).
/// </summary>
public partial class StrikeResultWindow : BattleWindow
{
    readonly GameState _game;
    readonly Func<SdCommon, string> _name;
    readonly GameMessage _m;
    readonly SimOwner _viewer;
    readonly List<FrontButton> _filters = [];
    readonly FrontButton _system;
    readonly FrontButton _fleets;
    readonly CellList _list;
    /// <summary>The current cells: a unit, a text cell (string id) or blank.</summary>
    readonly List<(GameObject? Unit, int Text)> _cells = [];
    StrikeFilter _filter;
    /// <summary>Runs after OK / Esc (not after a go-to): the remembered message window.</summary>
    public Action? Reopen { get; set; }

    static readonly (uint Lo, uint Hi)[] Ranges = [(Families.CapitalShip, Families.Fighter),
        (Families.Fighter, Families.Headquarters), (Families.Shipyard, Families.MajorCharacter),
        (Families.IonCannon, Families.Shipyard), (Families.Troop, Families.CapitalShip),
        (Families.MajorCharacter, Families.Mission)];

    /// <summary>Creates the strike result window.</summary>
    public StrikeResultWindow(GameState game, Func<SdCommon, string> name, SimOwner viewer, GameMessage m,
        Action<StarSystem, bool> goTo) : base(viewer == SimOwner.Alliance)
    {
        (_game, _name, _m, _viewer) = (game, name, m, viewer);
        (int[][] images, int[] tips) = StrikeTabs(m);
        _list = AddUnitList(DrawCell);
        int[] ys = A ? [0, 53, 108, 162] : [0, 59, 118, 177];
        for (int i = 0; i < 4; i++)
        {
            AddTab(A ? 418 : 426, (A ? 88 : 89) + ys[i], A ? 41 : 44, 41, images[i][0], images[i][1], tips[i]);
        }
        // OK 10.
        AddCloseButton(21, Ok);
        var s = Messages.Find(game, m.Subject) as StarSystem;
        void Go(bool fleets)
        {
            // The memory cleared, the message window not reopened.
            Reopen = null;
            Close();
            if (s is not null)
            {
                goTo(s, fleets);
            }
        }
        _system = Button(29, 182, 169, 96, StrategyBitmaps.GoToSystemUp, A ? StrategyBitmaps.GoToAllianceDown
            : StrategyBitmaps.GoToEmpireDown, command: () => Go(false));
        _fleets = Button(226, 182, 169, 96, A ? StrategyBitmaps.GoToFleetAllianceUp
            : StrategyBitmaps.GoToFleetEmpireUp, A ? StrategyBitmaps.GoToAllianceDown : StrategyBitmaps.GoToEmpireDown,
            command: () => Go(true));
        // Labels, white, vertically centred: the system button shows the player's view name of the subject system (6469
        // without a view), the fleets button 6466.
        bool seen = s is not null && (Knowledge.IsLive(s, viewer) || game.Views.ContainsKey((s, viewer)));
        LabelButton(_system, seen ? Label(game, name, s!) : StrategyText.GoToSystem);
        LabelButton(_fleets, StrategyText.Fleet);
        AddStrikeFilters();
        // Troops for an assault, else capital ships.
        SelectFilter(m.Assault ? StrikeFilter.Troops : StrikeFilter.CapitalShips);
        Select(0);
    }

    /// <summary>
    /// Tab images and tooltips: summary, the attacker's forces, the defender's (system) forces, display.
    /// </summary>
    (int[][] Images, int[] Tips) StrikeTabs(GameMessage m)
    {
        // A 0 names side 2.
        bool one = m.Attacker == SimOwner.Alliance;
        int[] second = A
            ? (one ? [StrategyBitmaps.AllianceForcesTabAllianceUp, StrategyBitmaps.AllianceForcesTabAllianceDown]
            : [StrategyBitmaps.ImperialForcesTabAllianceUp, StrategyBitmaps.ImperialForcesTabAllianceDown])
            : (one ? [StrategyBitmaps.AllianceForcesTabEmpireUp, StrategyBitmaps.AllianceForcesTabEmpireDown]
            : [StrategyBitmaps.ImperialForcesTabEmpireUp, StrategyBitmaps.ImperialForcesTabEmpireDown]);
        int[] third = m.Defender switch
        {
            SimOwner.Alliance => A
                ? [StrategyBitmaps.AllianceForcesTabAllianceUp, StrategyBitmaps.AllianceForcesTabAllianceDown]
                : [StrategyBitmaps.AllianceForcesTabEmpireUp, StrategyBitmaps.AllianceForcesTabEmpireDown],
            SimOwner.Empire => A
                ? [StrategyBitmaps.ImperialForcesTabAllianceUp, StrategyBitmaps.ImperialForcesTabAllianceDown]
                : [StrategyBitmaps.ImperialForcesTabEmpireUp, StrategyBitmaps.ImperialForcesTabEmpireDown],
            _ => A ? [StrategyBitmaps.NeutralForcesTabAllianceUp, StrategyBitmaps.NeutralForcesTabAllianceDown]
                : [StrategyBitmaps.NeutralForcesTabEmpireUp, StrategyBitmaps.NeutralForcesTabEmpireDown],
        };
        int[][] images = [A ? [StrategyBitmaps.SummaryTabAllianceUp, StrategyBitmaps.SummaryTabAllianceDown]
            : [StrategyBitmaps.SummaryTabEmpireUp, StrategyBitmaps.SummaryTabEmpireDown], second, third, A
            ? [StrategyBitmaps.DisplayTabAllianceUp, StrategyBitmaps.DisplayTabAllianceDown]
            : [StrategyBitmaps.DisplayEmpireUp, StrategyBitmaps.DisplayEmpireDown]];
        int[] tips = [StrategyTexts.Summary, one ? StrategyTexts.AllianceForces : StrategyTexts.EmpireForces,
            StrategyTexts.SystemForces, StrategyTexts.BattleDisplay];
        return (images, tips);
    }

    /// <summary>A go-to button's label over its image: white, centred, unclipped.</summary>
    static void LabelButton(FrontButton b, string label)
    {
        var text = new Control { Size = b.Size, MouseFilter = MouseFilterEnum.Ignore };
        text.Draw += () => Assets.DrawText(text, new Rect2(Vector2.Zero, text.Size), label, 4, White,
            new TextFormat { Center = true, VCenter = true, SingleLine = true, NoClip = true });
        b.AddChild(text);
    }

    /// <summary>The six category filters, in <see cref="StrikeFilter"/> order.</summary>
    void AddStrikeFilters()
    {
        (int X, int[] A, int[] E, int Tip)[] filters =
        [
            (0, [StrategyBitmaps.CapitalShipsCategoryAllianceUp, StrategyBitmaps.CapitalShipsCategoryAllianceDown],
                [StrategyBitmaps.CapitalShipsCategoryEmpireUp, StrategyBitmaps.CapitalShipsCategoryEmpireDown],
                StrategyTexts.CapitalShips),
                (62, [StrategyBitmaps.FightersCategoryAllianceUp, StrategyBitmaps.FightersCategoryAllianceDown],
                [StrategyBitmaps.FightersCategoryEmpireUp, StrategyBitmaps.FightersCategoryEmpireDown],
                StrategyTexts.FighterSquadrons),
                (124, [StrategyBitmaps.MissionsCategoryUp, StrategyBitmaps.MissionsCategoryDown],
                [StrategyBitmaps.ManufacturingCategoryEmpireUp, StrategyBitmaps.ManufacturingCategoryEmpireDown],
                StrategyTexts.Manufacturing),
            (186, [StrategyBitmaps.FacilitiesCategoryUp, StrategyBitmaps.FacilitiesCategoryDown],
                [StrategyBitmaps.FacilitiesCategoryUp, StrategyBitmaps.FacilitiesCategoryDown],
                StrategyTexts.DefenseFacilities),
                (248, [StrategyBitmaps.TroopsCategoryAllianceUp, StrategyBitmaps.TroopsCategoryAllianceDown],
                [StrategyBitmaps.TroopsCategoryEmpireUp, StrategyBitmaps.TroopsCategoryEmpireDown],
                StrategyTexts.TrooperRegiments),
                (312, [StrategyBitmaps.PersonnelCategoryAllianceUp, StrategyBitmaps.PersonnelCategoryAllianceDown],
                [StrategyBitmaps.PersonnelCategoryEmpireUp, StrategyBitmaps.PersonnelCategoryEmpireDown],
                StrategyTexts.Personnel),
        ];
        foreach ((int x, int[] a, int[]? e, int tip) in filters)
        {
            var filter = (StrikeFilter)_filters.Count;
            int[] images2 = A ? a : e;
            FrontButton b = Button(36 + x, 59, 49, 41, images2[0], images2[1], 0, tip, () => SelectFilter(filter));
            b.CheckedImage = b.Down;
            _filters.Add(b);
        }
    }

    /// <summary>OK (10) / Esc: close, then the remembered message window's list.</summary>
    void Ok()
    {
        Action? reopen = Reopen;
        Close();
        reopen?.Invoke();
    }

    void SelectFilter(StrikeFilter filter)
    {
        _filter = filter;
        CheckFilter(_filters, (int)filter);
        Fill();
    }

    /// <summary>Fill: the tab's three lists by fate, filtered by family; the columns in parallel rows.</summary>
    void Fill()
    {
        _cells.Clear();
        if (_m.Strike is { } l && Tab is 1 or 2)
        {
            (uint lo, uint hi) = Ranges[(int)_filter];
            List<GameObject> InFilter(List<GameObject> units) => [.. units.Where(o => Family.Of(o.Type) >= lo
                && Family.Of(o.Type) < hi)];
            (List<GameObject> survivors, List<GameObject> destroyed, List<GameObject>? captured) = Tab == 1
                ? (InFilter(l[1]), InFilter(l[3]), InFilter(l[4]))
                : (InFilter(l[0]), InFilter(l[2]), InFilter(l[5]));
            (List<GameObject> List, int Empty)[] columns = _filter == StrikeFilter.Personnel
                ? [(survivors, StrategyTexts.ReportNone), (captured, StrategyTexts.ReportNone),
                    (destroyed, StrategyTexts.NoCasualties)]
                : [(survivors, StrategyTexts.ReportNone), (destroyed, StrategyTexts.NoCasualties)];
            int rows = Math.Max(1, columns.Max(c => c.List.Count));
            for (int r = 0; r < rows; r++)
            {
                foreach ((List<GameObject> list, int empty) in columns)
                {
                    _cells.Add(r < list.Count ? (list[r], 0) : (null, r == 0 && list.Count == 0 ? empty : 0));
                }
            }
        }
        _list.Cell = _filter == StrikeFilter.Personnel ? new Vector2(110, 50) : new Vector2(165, 70);
        _list.Count = _cells.Count;
        _list.First = 0;
        QueueRedraw();
    }

    // Category filters use the GOKRES picture (122 x 50, "small" in our naming); only personnel uses the 61 x 25 form.
    void DrawCell(CellList c, int i, Rect2 r) => DrawUnitCell(c, r, _game, _name, _viewer, _cells[i].Unit,
        _cells[i].Text, small: _filter != StrikeFilter.Personnel);

    /// <summary>Handles a key press for the strike result window; true when the key was used.</summary>
    public override bool HandleKey(Key key)
    {
        if (key is Key.Escape or Key.Enter or Key.KpEnter)
        {
            Ok();
        }
        else
        {
            base.HandleKey(key);
        }

        return true;
    }

    /// <summary>Draws the strike result window.</summary>
    public override void _Draw()
    {
        foreach (FrontButton f in _filters)
        {
            f.Visible = Tab is 1 or 2;
        }

        (_system.Visible, _fleets.Visible) = (Tab == 3, Tab == 3);
        bool list = Tab is 1 or 2;
        if (_list.Visible != list || list && _shownTab != Tab)
        {
            (_list.Visible, _shownTab) = (list, Tab);
            // Switching to the attacker or system tab refills with the current filter.
            Fill();
        }
        if (Tab == 0)
        {
            Texture2D? t = Pic(_m.Picture);
            // The page DIB is zero-filled: index 0 = black under 11164's lower rows.
            DrawRect(new Rect2(12, 13, 400, 310), Black);
            DrawLog.Fill(this, new Rect2(12, 13, 400, 310), Black);
            // 11164 is 400 x 200.
            Blit(_m.Picture, 12, 13, 400, t is not null && t.GetHeight() == 200 ? 200 : 310);
        }
        // Inferred backgrounds.
        else
        {
            Blit(Tab == 3 ? StrategyBitmaps.DisplayPage : StrategyBitmaps.UnitsPage, 12, 13, 400, 310);
        }

        Blit(A ? StrategyBitmaps.PanelFrameAlliance : StrategyBitmaps.PanelFrameEmpire, 0, 0, 470, 331);
        Blit(A ? StrategyBitmaps.PanelStripAlliance : StrategyBitmaps.PanelStripEmpire, A ? 412 : 415, 0, 58, 330);
        if (Tab == 0)
        {
            Assets.DrawText(this, new Rect2(12, 13, 400, Assets.LineHeight(11)), MessageFormat.Title(_m), 11, Ink,
                TextFormat.Centred);
            Shadowed(new Rect2(25, 225, 350, 90), MessageFormat.Body(_m), 6, Ink, TextFormat.Wrap);
            return;
        }
        if (Tab == 3)
        {
            return;
        }

        float h4 = Assets.LineHeight(4);
        int[] heads = _filter == StrikeFilter.Personnel
            ? [StrategyTexts.Survivors, StrategyTexts.Captured, StrategyTexts.Killed]
            : [StrategyTexts.Operational, StrategyTexts.Destroyed];
        float width = _filter == StrikeFilter.Personnel ? 110 : 165;
        for (int i = 0; i < heads.Length; i++)
        {
            Assets.DrawText(this, new Rect2(37 + i * width, 117, width, h4), Assets.Stra(heads[i]), 4, White,
                TextFormat.CentredRow);
        }
    }

    int _shownTab = -1;
}
