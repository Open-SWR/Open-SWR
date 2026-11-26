using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// System missions window (235 x 304, background 11165): mission list 10 at (5, 24) 94 x 275, cells 90 x 50, skin
/// 10748, first entry selected at open (both owners' missions of the agents at the system); name (109, 25) and
/// description (109, 91) (Inferred: the mission's target and phase); tabs Agents / Decoys (11560 / 11561, 11562 /
/// 11563) at (105, 127); member list at (107, 145) 117 x 147, cells 115 x 43, not draggable. Right click on a mission
/// opens the Abort command.
/// </summary>
public partial class MissionsWindow : SystemWindow
{
    List<Mission> _missions = [];
    List<Agent> _members = [];
    bool _decoys;
    CellList _list = null!;
    CellList _team = null!;
    FrontButton _agents = null!;
    FrontButton _decoyTab = null!;

    /// <summary>Creates the missions window.</summary>
    public MissionsWindow(MainScreen screen, WindowAddress id, StarSystem s)
        : base(screen, id, s, StrategyBitmaps.MissionsWindowBackground, new Vector2(235, 304)) { }

    /// <summary>Bitmap id of the window's icon (Alliance form).</summary>
    public override ushort Icon => StrategyBitmaps.MissionsIconAlliance;

    /// <summary>Skin side: the side of the missions there, not the view owner.</summary>
    protected override SimOwner SkinOwner => ScreenViews.MissionSide(Game, Sys, Side);

    /// <summary>Builds the controls of the missions window when it enters the scene tree.</summary>
    public override void _Ready()
    {
        base._Ready();
        _list = List(new Rect2(5, 24, 94, 275), new Vector2(90, 50), StrategyRcData.MissionListScrollSkin,
            i => _missions.ElementAtOrDefault(i), (l, i, r) =>
        {
            // Cell = the mission picture only; the name is the text at (109, 25).
            DrawPicture(l, ScreenViews.View(Game, _missions[i], Side), r, small: false);
            if (l.Selected.Contains(i))
            {
                l.DrawRect(r.Grow(-1), Colors.White, filled: false);
                DrawLog.Frame(l,
                r.Grow(-1), Colors.White);
            }
        });
        _list.SelectionChanged = Refresh;
        _team = List(new Rect2(107, 145, 117, 147), new Vector2(115, 43), 0, i => _members.ElementAtOrDefault(i),
            (l, i, r) =>
            DrawObjectCell(l, i, r, ScreenViews.View(Game, _members[i], Side), small: false, 26));
        _agents = Tab(105, 127, 61, 16, StrategyBitmaps.AgentsTabUp, StrategyBitmaps.AgentsTabDown,
            StrategyTexts.AgentsTab, () => { _decoys = false; Refresh(); });
        _decoyTab = Tab(105 + 61, 127, 61, 16, StrategyBitmaps.DecoysTabUp, StrategyBitmaps.DecoysTabDown,
            StrategyTexts.DecoysTab, () => { _decoys = true; Refresh(); });
        Active = _list;
        Refresh();
        if (_missions.Count > 0)
        {
            _list.Select(0);
        }
    }

    /// <summary>Object behind row i of the list, or null when the row has none.</summary>
    protected override GameObject? ItemOf(CellList list, int i) => list == _list ? _missions.ElementAtOrDefault(i)
        : _members.ElementAtOrDefault(i);

    Mission? Current => _list.Selected.Count == 1 ? _missions.ElementAtOrDefault(_list.Selected.Min) : null;

    /// <summary>Re-reads the game state into the missions window.</summary>
    public override void Refresh()
    {
        if (Screen.Game is null || _agents is null)
        {
            return;
        }

        Mission? keep = Current;
        _missions = ScreenViews.Missions(Game, Sys, Side);
        _list.Count = _missions.Count;
        if (keep is not null && _missions.IndexOf(keep) is var k
            && k >= 0)
        { _list.Selected.Clear(); _list.Selected.Add(k); }
        _members = Current is { } m ? ScreenViews.MissionMembers(m, _decoys) : [];
        _team.Count = _members.Count;
        (_agents.Checked, _decoyTab.Checked) = (!_decoys, _decoys);
        _list.QueueRedraw();
        _team.QueueRedraw();
        QueueRedraw();
    }

    /// <summary>Selects the given object in the missions window.</summary>
    public override void SelectObject(GameObject o)
    {
        int i = o is Mission m ? _missions.IndexOf(m) : _missions.FindIndex(m => m.Members.Contains(o));
        if (i >= 0)
        {
            _list.Select(i);
        }
    }

    /// <summary>Draws the missions window.</summary>
    public override void _Draw()
    {
        base._Draw();
        if (Current is not { } m)
        {
            return;
        }

        Assets.DrawText(this, new Rect2(109, 25, 113, 16), Screen.ObjectName(m), 5, Colors.White,
            TextFormat.CentredRow);
        string target = m.Objective is { } o ? Screen.ObjectName(o) : "";
        Assets.DrawText(this, new Rect2(109, 91, 113, 32), target, 10, Colors.White, TextFormat.CentredRow);
    }
}
