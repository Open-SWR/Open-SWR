using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;
using OpenSWR.Sim;

/// <summary>
/// Tactical battle screen ("take command"). The frame is TACTICAL 1000 with the 3-D view at (17, 30), 439 x 437. The
/// HUD is
/// <see cref="TacticalHud"/> and <see cref="TacticalPanel"/>. Units are drawn as their models. Fighters are decals.
/// Positions are interpolated between the sim's 50 ms frames. The UI controller of the sim (<see cref="TacticalUi"/>)
/// handles modes, order tables, pages, boxes and cameras. Mouse picks go to it: left uses 5 points, right uses 13
/// (Inferred: a ray against each shown unit's model box, a fighter's decal or a nav marker, nearest hit wins). Buttons
/// and keys go to it too. Esc and P do nothing. Selection boxes and nav markers are drawn here, with the orbit and
/// follow cameras. Presentation and sound are in TacticalScreen.Presentation.cs. The jump-in intro has no turns, the
/// local side observes, and Pause is disabled. While the Death Star targets, the cursor is the cross. The run's outcome
/// movie plays with the battle paused, after every sound has stopped.
/// <see cref="Finished"/> runs when the battle is done.
/// </summary>
public partial class TacticalScreen : Control
{
    internal static readonly Rect2 View = new(17, 30, 439, 437);
    internal const string Dll = "TACTICAL.DLL";
    /// <summary>Engine side index of the Alliance in a tactical battle.</summary>
    internal const int AllianceSide = 0;
    /// <summary>Engine side index of the Empire in a tactical battle.</summary>
    internal const int EmpireSide = 1;
    internal readonly TacticalBattle Battle;
    internal TacticalUi Ui => Battle.Ui;
    internal readonly OpenSWR.Data.Dat.GameDefinitions Definitions;
    readonly SubViewport _viewport = new()
    {
        Size = new Vector2I(878, 874),
        OwnWorld3D = true,
        Msaa3D = Viewport.Msaa.Msaa4X,
        TransparentBg = true
    };
    readonly Camera3D _camera = new() { KeepAspect = Camera3D.KeepAspectEnum.Width };
    readonly Dictionary<TacticalUnit, Node3D> _nodes = [];
    readonly Dictionary<TacticalNavPoint, MeshInstance3D> _navNodes = [];
    readonly ImmediateMesh _boxes = new();

    // The eight corners of a unit cube as signs per axis, and its twelve edges as corner pairs.
    static readonly (int X, int Y, int Z)[] CubeCorners =
        [(-1, -1, -1), (1, -1, -1), (-1, 1, -1), (1, 1, -1), (-1, -1, 1), (1, -1, 1), (-1, 1, 1), (1, 1, 1)];
    static readonly (int, int)[] CubeEdges = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4),
        (1, 5), (2, 6), (3, 7)];
    /// <summary>
    /// Nav marker size (a tetrahedron per point). The original's shared mesh was not read, so this size is an openswr
    /// design.
    /// </summary>
    const float NavSize = 0.8f;
    Node3D _world = null!;
    int _shotsSeen;
    int _superSeen;
    MoviePlayer? _movie;
    TacticalHud _hud = null!;
    TacticalPanel _panel = null!;
    (TacticalCameraOperation Op, double Next)? _held;

    /// <summary>Runs when the battle screen is done.</summary>
    public Action? Finished { get; set; }
    /// <summary>Game Options page asks for the options screen (host state 11).</summary>
    public Action? OptionsRequested { get; set; }
    /// <summary>
    /// Runs once when the battle hit an unexpected error; the screen stops and no result is applied.
    /// </summary>
    public Action<Exception>? Faulted { get; set; }
    bool _faulted;

    /// <summary>Creates the tactical screen.</summary>
    public TacticalScreen(TacticalBattle battle, OpenSWR.Data.Dat.GameDefinitions definitions)
    {
        (Battle, Definitions) = (battle, definitions);
        (_starfield, _planet, _pyro, _high, _holocube) = (FrontSettings.Display(DisplayOption.Starfield),
            FrontSettings.Display(DisplayOption.Planet),
            FrontSettings.Display(DisplayOption.Pyrotechnics), FrontSettings.Display(DisplayOption.HighDetailModels),
                FrontSettings.Display(DisplayOption.Holocube));
        _sounds = new TacticalSounds(Battle.Local, new Sink(this), n => _present.Rand(n));
        // World state 2: the jump-in intro.
        Battle.StartIntro();
        Size = new Vector2(640, 480);
        MouseFilter = MouseFilterEnum.Stop;
        foreach (TacticalUnit u in Battle.Units)
        {
            Node3D node = u.Fighter ? Fighter(u) : TacticalModels.Ship(Definitions, u.Object.Type);
            _nodes[u] = node;
            // The sim reads the box before the first frame.
            if (!u.Fighter && Box(node) is { } box)
            {
                Battle.SetBox(u, box.X, box.Y, box.Z);
            }
        }
    }

    /// <summary>
    /// The model box the sim reads: the _MEDIUM mesh (child "1") of the .x LODs, else the extent over the node's meshes
    /// (glTF, placeholder; Inferred).
    /// </summary>
    static Vector3? Box(Node3D node)
    {
        if (node.GetChildCount() == 3 && node.GetChild(1) is MeshInstance3D { Mesh: { } medium })
        {
            return medium.GetAabb().Size;
        }

        var meshes = node.FindChildren("*", "MeshInstance3D", true,
            false).OfType<MeshInstance3D>().Where(m => m.Mesh is not null).ToList();
        if (node is MeshInstance3D { Mesh: not null } self)
        {
            meshes.Add(self);
        }

        return meshes.Count == 0 ? null : meshes.Select(m => m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b)).Size;
    }

    /// <summary>Builds the controls of the tactical screen when it enters the scene tree.</summary>
    public override void _Ready()
    {
        AddChild(_viewport);
        Node3D world = _world = new Node3D();
        _viewport.AddChild(world);
        Background(world);
        world.AddChild(_camera);
        foreach (Node3D node in _nodes.Values)
        {
            world.AddChild(node);
        }

        ArrayMesh tetra = Tetrahedron();
        foreach (TacticalNavPoint p in Battle.NavPoints)
        {
            var m = new MeshInstance3D { Mesh = tetra, Visible = false, MaterialOverride = Flat(Colors.White) };
            world.AddChild(m);
            m.Position = G(p.Position);
            _navNodes[p] = m;
        }
        world.AddChild(new MeshInstance3D
        {
            Mesh = _boxes,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true
            }
        });
        AddChild(Backdrop());
        var view = new TextureRect
        {
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(view);
        // Drawn at the window's resolution (the viewport has twice the logical size).
        (view.Position, view.Size) = (View.Position, View.Size);
        AddChild(_overlay);
        _overlay.Draw += DrawOverlay;
        AddChild(_hud = new TacticalHud(this));
        AddChild(_panel = new TacticalPanel(this));
        UpdateCamera();
        Place();
    }

    /// <summary>Draws the tactical screen.</summary>
    public override void _Draw()
    {
        Texture2D frame = Assets.Bitmap(TacticalBitmaps.Frame, Dll);
        DrawTextureRect(frame, new Rect2(0, 0, 640, 480), false);
        DrawLog.Bitmap(this, frame, new Rect2(0, 0, 640, 480));
    }

    static StandardMaterial3D Flat(Color c) => new()
    {
        AlbedoColor = c,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    /// <summary>
    /// A tetrahedron of edge about <see cref="NavSize"/>, one per nav point. The size is an openswr design.
    /// </summary>
    static ArrayMesh Tetrahedron()
    {
        float s = NavSize / 2;
        Vector3[] v = [new(s, s, s), new(-s, -s, s), new(-s, s, -s), new(s, -s, -s)];
        int[][] faces = [[0, 1, 2], [0, 3, 1], [0, 2, 3], [1, 3, 2]];
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (int[] f in faces)
        {
            foreach (int i in f)
            {
                st.AddVertex(v[i]);
            }
        }

        var mesh = new ArrayMesh();
        st.Commit(mesh);
        return mesh;
    }

    /// <summary>
    /// A fighter squadron: camera-facing decals of 0.3 x 0.3 world units. The near image is the 128 x 128 image (base),
    /// the mid image is the 32 x 32 image (base + 5), and the far image is a dot. The far image (4200 + base mod 10)
    /// cannot be decoded, so the dot is a quad in palette colour 249, which is their run value (Inferred). A class
    /// without an image gets the dot only.
    /// </summary>
    Node3D Fighter(TacticalUnit u)
    {
        var node = new Node3D();
        int? image = TacticalModels.FighterImage(Definitions, u.Object.Type, Battle.Local);
        foreach (int k in new[] { 0, 5 })
        {
            Texture2D? tex = image is { } i ? TacticalModels.Image(i + k) : null;
            var sprite = new Sprite3D
            {
                Name = k == 0 ? "near" : "mid",
                Texture = tex,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Shaded = false,
                Visible = false
            };
            if (tex is not null)
            {
                sprite.PixelSize = 0.3f / tex.GetWidth();
            }

            node.AddChild(sprite);
        }
        var dot = new StandardMaterial3D
        {
            AlbedoColor = TacticalModels.PaletteColour(249),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled
        };
        node.AddChild(new MeshInstance3D
        {
            Name = "dot",
            Mesh = new QuadMesh { Size = new Vector2(0.3f, 0.3f), Material = dot }
        });
        return node;
    }

    /// <summary>
    /// Fighter level: s = tan(f * 0.5) * depth; high detail: s &lt; 5: 128 x 128, &lt; 10: 32 x 32, else dot; off: s
    /// &lt; 10: 32 x 32, else dot.
    /// </summary>
    static void FighterLod(Node3D node, float depth, float f, bool high)
    {
        double size = Math.Tan(f * 0.5) * depth;
        int level = high && size < 5 ? 0 : size < 10 ? 1 : 2;
        (Sprite3D near, Sprite3D? mid) = (node.GetNode<Sprite3D>("near"), node.GetNode<Sprite3D>("mid"));
        near.Visible = level == 0 && near.Texture is not null;
        mid.Visible = level == 1 && mid.Texture is not null;
        node.GetNode<Node3D>("dot").Visible = !near.Visible && !mid.Visible;
    }

    static Vector3 G(V3 p) => TacticalModels.ToGodot(p.X, p.Y, p.Z);

    /// <summary>
    /// Unit frame axes in the world: +x = normalise(-f.z, 0, f.x), +y up, +z = -f. The model's nose points to -z.
    /// </summary>
    static (V3 X, V3 Y, V3 Z) Frame(TacticalUnit u)
    {
        V3 f = u.Facing.IsZero ? new V3(0, 0, 1) : u.Facing.Normalised();
        return (new V3(-f.Z, 0, f.X).Normalised(), new V3(0, 1, 0), -f);
    }

    /// <summary>
    /// Nodes from the units (hidden while docked, landed, jumped, withdrawn or dead: a dead capital ship stays until
    /// its death effect hides it), LODs, nav markers and boxes.
    /// </summary>
    void Place()
    {
        (V3 _, V3 _, double field) = Ui.Camera.Pose();
        // "Use High Detail Models", read at battle start.
        bool high = _high;
        foreach ((TacticalUnit u, Node3D? node) in _nodes)
        {
            // A run member is hidden (state 10).
            node.Visible =
                (u.State is not (TacticalUnitState.Docked or TacticalUnitState.Recovered
                or TacticalUnitState.InHyperspace or TacticalUnitState.Withdrawn or TacticalUnitState.Destroyed)
                || DeadShown(u)) && !u.Hidden;
            Vector3 p = Shown(u);
            node.Position = p;
            Vector3 h = G(u.Facing);
            // The nose is model -z in D3D, which is +Z here.
            if (h.LengthSquared() > 0)
            {
                node.LookAt(p - h, Math.Abs(h.Normalized().Y) > 0.999f ? Vector3.Right : Vector3.Up);
            }

            float depth = Math.Abs((p - _camera.GlobalPosition).Dot(-_camera.GlobalBasis.Z));
            if (u.Fighter)
            {
                FighterLod(node, depth, (float)field, high);
            }
            else
            {
                TacticalModels.Lod(node, depth, (float)field, high);
            }
        }
        // Removed at once: no explosion, no jump.
        if (_dsFrame is not null)
        {
            _dsFrame.Visible = Battle.SceneHull > 0 && !Battle.SceneWithdrawn;
        }

        foreach ((TacticalNavPoint p, MeshInstance3D? node) in _navNodes)
        {
            TacticalNavStyle style = Ui.NavStyle(p);
            node.Visible = style != TacticalNavStyle.Hidden;
            ((StandardMaterial3D)node.MaterialOverride).AlbedoColor = style switch
            {
                TacticalNavStyle.First => new Color(1, 1, 0),
                TacticalNavStyle.Other => new Color(1, 0, 1),
                _ => p.Layer switch { 0 => new Color(0, 0.54f, 1), 1 => new Color(1, 0, 0), _ => new Color(1, 1, 1) },
            };
        }
        Boxes();
    }

    /// <summary>
    /// Selection boxes: a wireframe cube scaled to the model's _MEDIUM box and centred on the unit, in its frame;
    /// yellow selected, white primary, green / red marked (own / enemy); rebuilt every frame.
    /// </summary>
    void Boxes()
    {
        _boxes.ClearSurfaces();
        bool any = false;
        foreach ((TacticalUnit u, Node3D? node) in _nodes)
        {
            if (!node.Visible)
            {
                continue;
            }

            TacticalBox style = Ui.Box(u);
            if (style is TacticalBox.Hidden or TacticalBox.Normal)
            {
                continue;
            }

            Color colour = style switch
            {
                TacticalBox.Selected => new Color(1, 1, 0),
                TacticalBox.Primary => new Color(1, 1, 1),
                _ => u.Side == Battle.Local ? new Color(0, 1, 0) : new Color(1, 0, 0),
            };
            if (!any)
            {
                _boxes.SurfaceBegin(Mesh.PrimitiveType.Lines);
            }

            any = true;
            (V3 ax, V3 ay, V3 az) = Frame(u);
            Vector3 c = node.Position;
            V3 b = u.Box * 0.5;
            Vector3 Corner(int i) => c
                + G(ax * (CubeCorners[i].X * b.X) + ay * (CubeCorners[i].Y * b.Y) + az * (CubeCorners[i].Z * b.Z));
            foreach ((int i, int j) in CubeEdges)
            {
                _boxes.SurfaceSetColor(colour);
                _boxes.SurfaceAddVertex(Corner(i));
                _boxes.SurfaceSetColor(colour);
                _boxes.SurfaceAddVertex(Corner(j));
            }
        }
        if (any)
        {
            _boxes.SurfaceEnd();
        }
    }

    /// <summary>
    /// The drawn position: interpolated from the last frame step's start to the current position by the time since.
    /// </summary>
    Vector3 Drawn(TacticalUnit u) => G(u.Previous).Lerp(G(u.Position), (float)Battle.FrameFraction);

    /// <summary>
    /// The camera pose of the Sim's orbit / follow camera; f = the D3D RM field: horizontal field of view 2*atan f
    /// (Inferred); clips 1.0 / 2.5*D.
    /// </summary>
    void UpdateCamera()
    {
        (V3 eye, V3 at, double field) = Ui.Camera.Pose();
        Vector3 e = G(eye);
        Vector3 a = G(at);
        if ((a - e).LengthSquared() < 1e-9f)
        {
            a = e + Vector3.Forward;
        }

        Vector3 dir = (a - e).Normalized();
        _camera.LookAtFromPosition(e, a, Math.Abs(dir.Y) > 0.999f ? Vector3.Forward : Vector3.Up);
        // Follow camera clips: Inferred.
        float near = Ui.Camera.Follow is null ? 1.0f : 0.05f;
        // A frustum of width 2*f at distance 1: Godot's perspective FOV stops at 1 deg (f ~ 0.0087), the zoom floor is
        // f = 0.005.
        _camera.SetFrustum((float)(2 * field * near), Vector2.Zero, near, (float)(2.5 * Ui.Camera.Distance));
    }

    internal string Label(OpenSWR.Sim.GameObject o) => Definitions.Resolve(o.Type) is { } r
        && Assets.Stra(r.Common.StringId) is { Length: > 0 } n ? n : $"{o.Type}";

    internal static string Text(int id) => Assets.Text("TEXTTACT.DLL", id);


    /// <summary>Advances the tactical screen each frame.</summary>
    public override void _Process(double delta)
    {
        if (_faulted)
        {
            return;
        }

        PlayMovie();
        try
        {
            // The UI queues are drained before the turn logic, so orders take the current stamp base.
            Ui.Frame();
            Battle.Advance(delta * 1000);
        }
        // A repeating error would otherwise freeze the battle for ever.
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _faulted = true;
            if (Faulted is null)
            {
                GD.PushError(ex.ToString());
            }

            Faulted?.Invoke(ex);
            return;
        }
        // Cross and arrow cursors (RT_CURSOR not decoded: Godot shapes).
        MouseDefaultCursorShape = Ui.TargetCursor ? CursorShape.Cross : CursorShape.Arrow;
        if (_held is { } h && Time.GetTicksMsec() >= h.Next)
        {
            Operate(h.Op);
            // Camera buttons repeat every 100 ms while held.
            _held = (h.Op, h.Next + 100);
        }
        UpdateCamera();
        Present(delta);
        Place();
        _hud.Refresh();
        _panel.Refresh();
        _overlay.QueueRedraw();
        if (Battle.Done)
        {
            Finish();
        }
    }

    /// <summary>A camera operation: 9 takes the current mode's subject.</summary>
    internal void Operate(TacticalCameraOperation op) => Ui.Camera.Operate(op, Ui.Current.Subject);

    /// <summary>
    /// A repeating camera button or key pressed (the operation at once, then every 100 ms) / released.
    /// </summary>
    internal void Hold(TacticalCameraOperation op)
    {
        Operate(op);
        _held = (op, Time.GetTicksMsec() + 100);
    }

    internal void Release() => _held = null;

    /// <summary>Pause button: paused: resume, else pause; both only after the intro (world state &gt; 2).</summary>
    internal void TogglePause()
    {
        if (!Battle.InIntro)
        {
            Battle.Paused = !Battle.Paused;
        }
    }

    /// <summary>
    /// The run's outcome movie (MDATA.201 success, MDATA.202 failure) over the whole screen with the world paused. Any
    /// key or a left click skips it (openswr; the original does not). A missing file ends at once. Afterwards the
    /// battle resumes (Inferred: the pause counter).
    /// </summary>
    void PlayMovie()
    {
        if (_movie is not null || Battle.Movie is not { } id)
        {
            return;
        }
        // Every sound stops before a movie.
        _sounds.StopAll();
        _movie = new MoviePlayer
        {
            File = $"MDATA.{id}",
            Finished = () => Callable.From(() =>
            {
                _movie?.QueueFree();
                _movie = null;
                Battle.Movie = null;
                Battle.Paused = false;
            }).CallDeferred(),
        };
        AddChild(_movie);
    }

    bool _finished;
    void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Finished?.Invoke();
    }

    readonly Control _overlay = new()
    {
        Position = View.Position,
        Size = View.Size,
        MouseFilter = MouseFilterEnum.Ignore
    };

    /// <summary>
    /// Text overlays in the 3-D view, each in a
    /// view-wide rect at (0, 0): " Battle Paused" (56816) while paused, font 6, red (local Alliance) / green (local
    /// Empire), top left; " Observe Battle " (56818) while observing (Inferred: H +0 = 0), font 6, cyan, DT_RIGHT; both
    /// can show on the same line. The rect is one font line high (format 0 / 2 draw at the top of the original's
    /// 30-high rect).
    /// </summary>
    void DrawOverlay()
    {
        var line = new Rect2(0, 0, View.Size.X, Assets.LineHeight(6));
        if (Battle.Paused)
        {
            Assets.DrawText(_overlay, line, Text(TacticalTexts.BattlePaused), 6,
                Battle.Local == AllianceSide ? new Color(1, 0, 0) : new Color(0, 1, 0), TextFormat.TopLeft);
        }

        if (!Ui.InCommand && !Battle.Done)
        {
            Assets.DrawText(_overlay, line, Text(TacticalTexts.ObservingBattle), 6, new Color(0, 1, 1),
            new TextFormat { Right = true });
        }
    }
}
