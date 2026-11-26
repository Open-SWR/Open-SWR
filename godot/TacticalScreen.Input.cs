using System;
using Godot;
using OpenSWR.Sim;

/// <summary>Tactical screen part: mouse picking, mouse input and keys.</summary>
public partial class TacticalScreen
{
    // Input.

    /// <summary>
    /// The first shown object hit at logical point <paramref name="p"/> (D3D RM viewport pick; Inferred: the nearest
    /// hit of a ray against each shown capital ship's model box in its frame, each shown fighter's decal (a sphere of
    /// 0.15) and each shown nav marker (a sphere of half the marker size)).
    /// </summary>
    object? PickAt(Vector2 p)
    {
        Vector2 at = (p - View.Position) * 2;
        Vector3 o = _camera.ProjectRayOrigin(at);
        Vector3 d = _camera.ProjectRayNormal(at);
        V3 ro = new(o.X, o.Y, -o.Z);
        V3 rd = new(d.X, d.Y, -d.Z);
        object? best = null;
        double near = double.MaxValue;
        void Sphere(object key, V3 c, double r)
        {
            V3 oc = ro - c;
            double b = oc.Dot(rd);
            double q = oc.Dot(oc) - r * r;
            double disc = b * b - q;
            if (disc < 0)
            {
                return;
            }

            double t = -b - Math.Sqrt(disc);
            if (t > 0 && t < near)
            {
                (best, near) = (key, t);
            }
        }
        foreach ((TacticalUnit u, Node3D? node) in _nodes)
        {
            if (!node.Visible)
            {
                continue;
            }

            if (u.Fighter)
            { Sphere(u, u.Position, 0.15); continue; }
            (V3 ax, V3 ay, V3 az) = Frame(u);
            V3 rel = ro - u.Position;
            double t0 = double.MinValue;
            double t1 = double.MaxValue;
            bool hit = true;
            foreach ((V3 axis, double half) in new[] { (ax, u.Box.X / 2), (ay, u.Box.Y / 2), (az, u.Box.Z / 2) })
            {
                double e = axis.Dot(rel);
                double f = axis.Dot(rd);
                if (Math.Abs(f) < 1e-12)
                { if (Math.Abs(e) > half) { hit = false; } continue; }
                double ta = (-half - e) / f;
                double tb = (half - e) / f;
                if (ta > tb)
                {
                    (ta, tb) = (tb, ta);
                }

                (t0, t1) = (Math.Max(t0, ta), Math.Min(t1, tb));
            }
            if (hit && t0 <= t1 && t1 > 0 && Math.Max(t0, 0) < near)
            {
                (best, near) = (u, Math.Max(t0, 0));
            }
        }
        foreach (TacticalNavPoint n in Battle.NavPoints)
        {
            if (!n.Hidden)
            {
                Sphere(n, n.Position, NavSize / 2);
            }
        }

        return best;
    }

    /// <summary>Left: (x, y) then the four diagonal neighbours; right: those five, then the ring at +/- 2.</summary>
    object? Pick(Vector2 p, bool right)
    {
        (int, int)[] points = right
            ? [(0, 0), (-1, -1), (1, -1), (1, 1), (-1, 1), (-2, -2), (0, -2), (2, -2), (2, 0), (2, 2), (0, 2), (-2, 2),
                (-2, 0)]
            : [(0, 0), (-1, -1), (1, -1), (1, 1), (-1, 1)];
        foreach ((int dx, int dy) in points)
        {
            if (PickAt(p + new Vector2(dx, dy)) is { } hit)
            {
                return hit;
            }
        }

        return null;
    }

    /// <summary>Handles mouse input on the tactical screen.</summary>
    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } m || !View.HasPoint(m.Position))
        {
            return;
        }

        if (m.ButtonIndex == MouseButton.Left)
        {
            Ui.LeftDown(Pick(m.Position, false), m.CtrlPressed);
        }
        else if (m.ButtonIndex == MouseButton.Right)
        {
            Ui.RightDown(Pick(m.Position, true), m.CtrlPressed);
        }

        AcceptEvent();
    }

    /// <summary>
    /// Keys (main window): key down presses the button, key up releases it; Esc, P and letters do nothing.
    /// </summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey k)
        {
            return;
        }

        TacticalCameraOperation? op = k.Keycode switch
        {
            Key.Pageup or Key.Kp9 or Key.KpAdd => TacticalCameraOperation.ZoomIn,
            Key.Pagedown or Key.Kp3 or Key.KpSubtract => TacticalCameraOperation.ZoomOut,
            Key.Left or Key.Kp4 => TacticalCameraOperation.RotateLeft,
            Key.Right or Key.Kp6 => TacticalCameraOperation.RotateRight,
            Key.Up or Key.Kp8 => TacticalCameraOperation.TiltUp,
            Key.Down or Key.Kp2 => TacticalCameraOperation.TiltDown,
            _ => null,
        };
        if (op is { } repeat)
        {
            if (!k.Pressed)
            {
                Release();
            }
            else if (!k.Echo)
            {
                Hold(repeat);
            }

            GetViewport().SetInputAsHandled();
            return;
        }
        if (!k.Pressed || k.Echo)
        {
            return;
        }

        switch (k.Keycode)
        {
            case >= Key.Key1 and <= Key.Key8:
                Ui.PressTaskForce((int)(k.Keycode - Key.Key1));
                break;
            case Key.Space:
                Ui.Command(TacticalCommand.Space);
                break;
            case Key.Enter or Key.KpEnter or Key.KpPeriod:
                Operate(TacticalCameraOperation.ResetSubject);
                break;
            case Key.Home or Key.Kp7:
                Operate(TacticalCameraOperation.Remember);
                break;
            case Key.End or Key.Kp1:
                Operate(TacticalCameraOperation.ResetView);
                break;
            case >= Key.F1 and <= Key.F12:
                Ui.Camera.FollowGroup((int)(k.Keycode - Key.F1), Ui);
                break;
            case Key.Tab when Ui.Page is TacticalPage.Ship or TacticalPage.TaskForceShip:
                Ui.Cycle(!k.ShiftPressed);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }
}
