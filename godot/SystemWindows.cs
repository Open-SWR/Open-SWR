using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>
/// System sub-window base: full-size background bitmap, title = the system's name, minimise / go-to-sector buttons, and
/// cell lists filled from the player side's view of the system (<see cref="ScreenViews"/>). Object pictures go in the
/// cells. The title strip is drawn from the owner skin, and the fleet window also has its cover. Other per-owner
/// decoration bitmaps are left out. A list's selection is the window's selection (objects, object mode). Right click
/// opens the object menu. Dragging starts a drop on another window.
/// </summary>
public abstract partial class SystemWindow : GameWindow
{
    /// <summary>The system the window shows.</summary>
    protected readonly StarSystem Sys;
    readonly ushort _background;
    /// <summary>The list the current selection comes from.</summary>
    protected CellList? Active;

    /// <summary>Creates the window for a system with its background bitmap and size.</summary>
    protected SystemWindow(MainScreen screen, WindowAddress id, StarSystem s, ushort background, Vector2 size)
        : base(screen, id, size)
    {
        (Sys, _background) = (s, background);
    }

    /// <summary>True: this window is a sub-window of the system window group.</summary>
    protected override bool SubWindow => true;
    /// <summary>The system the window shows.</summary>
    public override StarSystem System => Sys;
    /// <summary>Title strip text: the system name.</summary>
    protected override string Title => Screen.DisplayName(Sys.Definition.Common);

    /// <summary>The skin's side: the view owner of the system (the fleet window overrides it).</summary>
    protected virtual SimOwner SkinOwner => Knowledge.See(Game, Sys, Side).Owner;

    /// <summary>
    /// Background, then the owner skin's title strip (231 x 16 at (2, 2): A 10299 / 10200, E 10201 / 10302, neutral
    /// 10303 / 10304; the first while focused, Inferred from the art), then the title.
    /// </summary>
    public override void _Draw()
    {
        Texture2D back = Assets.Strategy(_background);
        DrawTextureRect(back, new Rect2(Vector2.Zero, Size), false);
        DrawLog.Bitmap(this, back, new Rect2(Vector2.Zero, Size));
        bool focused = Screen.Windows.Focused == this;
        int strip = SkinOwner switch
        {
            SimOwner.Alliance => focused ? StrategyBitmaps.TitleStripAllianceFocused
            : StrategyBitmaps.TitleStripAlliance,
            SimOwner.Empire => focused ? StrategyBitmaps.TitleStripEmpireFocused
            : StrategyBitmaps.TitleStripEmpire,
            _ => focused ? StrategyBitmaps.TitleStripNeutralFocused
            : StrategyBitmaps.TitleStripNeutral
        };
        Texture2D stripImage = Assets.Strategy((ushort)strip);
        DrawTextureRect(stripImage, new Rect2(2, 2, 231, 16), false);
        DrawLog.Bitmap(this, stripImage, new Rect2(2, 2, 231, 16));
        DrawCover();
        DrawTitle();
    }

    /// <summary>
    /// Drawn over the background before the title (the fleet window's cover; the other sub-windows have none).
    /// </summary>
    protected virtual void DrawCover() { }

    /// <summary>
    /// A cell list wired to the window: focus on press, selection goes to the window's, right click opens the object
    /// menu, drag.
    /// </summary>
    protected CellList List(Rect2 r, Vector2 cell, ushort skin, Func<int, GameObject?> item, Action<CellList, int,
        Rect2> draw, bool draggable = false)
    {
        var list = new CellList(skin)
        {
            Cell = cell,
            Position = r.Position,
            Size = r.Size,
            Draggable = draggable,
            DrawCell = draw
        };
        list.Pressed = () => { Screen.Windows.Focus(this); Active = list; };
        list.ContextMenu = at => { if (Selection.Count > 0) { Screen.OpenObjectMenu(Selection, at); } };
        list.DragStarted = (start, i) =>
        {
            if (item(i) is { } o)
            {
                Screen.BeginDrag(this, start, PictureTexture(o)?.Texture,
            PictureTexture(o)?.Size);
            }
        };
        AddChild(list);
        return list;
    }

    /// <summary>Object behind row i of the list, or null when the row has none.</summary>
    protected virtual GameObject? ItemOf(CellList list, int i) => null;

    /// <summary>The selected items of the active list.</summary>
    public override List<(GameObject Object, GroupMode Mode)> Selection =>
        Active is null ? []
            : [.. Active.Selected.Select(i => ItemOf(Active, i)).Where(o => o is not null).Select(o => (o!,
            GroupMode.Object))];

    /// <summary>Bitmap with this id from GOKRES (true) or STRATEGY (false), or null when missing.</summary>
    protected static Texture2D? Bitmap(bool gokres, int id)
    {
        return Assets.TryBitmap((ushort)id, gokres ? "GOKRES.DLL" : "STRATEGY.DLL");
    }


    (Texture2D Texture, Vector2 Size)? PictureTexture(GameObject o)
    {
        List<(Texture2D Texture, Vector2 Size)> layers = ModArt.Layers(Game, o,
            ScreenViews.Picture(Game, ScreenViews.View(Game, o, Side), Side, small: false, overlays: false));
        return layers.Count > 0 ? layers[0] : null;
    }

    /// <summary>Object picture centred in <paramref name="r"/>: every layer at its logical size.</summary>
    protected void DrawPicture(CanvasItem c, ViewObject v, Rect2 r, bool small)
    {
        foreach ((Texture2D t, Vector2 size) in ModArt.Layers(Game, v.Object,
            ScreenViews.Picture(Game, v, Side, small, overlays: true)))
        {
            CellList.Centred(c, t, size, r);
        }
    }

    /// <summary>
    /// Cell: picture in the upper part, the name under it (font 9, white; Inferred), selection:
    /// <paramref name="frame"/> (61 x 25) centred over the picture and the name in <paramref name="selectedText"/>
    /// (planet window), else a white rectangle (Inferred).
    /// </summary>
    protected void DrawObjectCell(CellList list, int i, Rect2 r, ViewObject v, bool small, float pictureHeight,
        int frame = 0, Color? selectedText = null, bool wrap = false)
    {
        bool selected = list.Selected.Contains(i);
        var picture = new Rect2(r.Position, new Vector2(r.Size.X, pictureHeight));
        DrawPicture(list, v, picture, small);
        if (selected && frame != 0)
        {
            CellList.Centred(list, Bitmap(false, frame), new Vector2(61, 25), picture);
        }

        Color text = selected ? selectedText ?? Colors.White : Colors.White;
        string name = Screen.ObjectName(v.Object);
        if (wrap)
        {
            // openswr (player request): the name right under the picture (25 high, centred in pictureHeight; -2 eats
            // the font's top leading), centred, wrapped at spaces.
            float top = (pictureHeight + 25) / 2 - 2;
            Assets.DrawCellText(list, new Rect2(r.Position.X, r.Position.Y + top, r.Size.X, r.Size.Y - top), name, 9,
                text, TextFormat.CentredWrap);
        }
        else
        {
            // (centred text rect = cell - 5 px) too long: left-aligned, so only its end is cut (openswr).
            TextFormat format = Assets.TextWidth(9, name) > r.Size.X - 5 ? TextFormat.Row : TextFormat.CentredRow;
            Assets.DrawCellText(list,
                new Rect2(r.Position.X, r.Position.Y + pictureHeight, r.Size.X, r.Size.Y - pictureHeight), name, 9,
                text, format);
        }
        if (selected
            && frame == 0)
        {
            list.DrawRect(r.Grow(-1), Colors.White, filled: false);
            DrawLog.Frame(list, r.Grow(-1),
            Colors.White);
        }
    }

    /// <summary>A radio tab button: the down image while selected.</summary>
    protected FrontButton Tab(int x, int y, int w, int h, int up, int down, int tooltip, Action select)
    {
        var b = new FrontButton
        {
            Up = Bitmap(false, up),
            Down = Bitmap(false, down),
            Command = select,
            TooltipText = tooltip == 0 ? "" : Assets.Tip(Assets.Stra(tooltip))
        };
        b.CheckedImage = b.Down;
        b.Place(x, y, w, h);
        AddChild(b);
        return b;
    }

    /// <summary>
    /// T_dest of the planet / manufacturing / missions windows: the cell object under the point, else the system
    /// (Inferred for 9 / 11).
    /// </summary>
    public override GameObject? DestAt(Vector2 local) => CellAt(local) ?? Sys;
    /// <summary>The system is the move target anywhere in the window.</summary>
    public override GameObject? MoveAt(Vector2 local) => Sys;

    /// <summary>Object at a point inside the window, or null when no cell is there.</summary>
    protected GameObject? CellAt(Vector2 local)
    {
        foreach (CellList list in GetChildren().OfType<CellList>().Where(l => l.Visible))
        {
            if (new Rect2(list.Position, list.Size).HasPoint(local) && list.At(local - list.Position) is var i
                && i >= 0)
            {
                return ItemOf(list, i);
            }
        }

        return null;
    }
}
