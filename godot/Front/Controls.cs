using System;
using Godot;

/// <summary>
/// Bitmap button: up / down / disabled / checked images, optional toggle. Press inside plays the sound; release inside
/// flips a toggle, then runs <see cref="Command"/>. No hover image. Without images it is a plain hit rectangle.
/// </summary>
public partial class FrontButton : Control
{
    /// <summary>Image shown while the button is up.</summary>
    public Texture2D? Up { get; set; }
    /// <summary>Image shown while the button is pressed.</summary>
    public Texture2D? Down { get; set; }
    /// <summary>Image shown while the button is disabled.</summary>
    public Texture2D? DisabledImage { get; set; }
    /// <summary>Image shown while a toggle button is checked.</summary>
    public Texture2D? CheckedImage { get; set; }
    /// <summary>Sound played when the button is pressed.</summary>
    public AudioStream? Sound { get; set; }
    /// <summary>True when a press switches the button between checked and unchecked.</summary>
    public bool Toggle { get; set; }
    /// <summary>Runs when the button is clicked.</summary>
    public Action? Command { get; set; }

    bool _checked;
    bool _disabled;
    /// <summary>True while a toggle button is checked.</summary>
    public bool Checked { get => _checked; set { _checked = value; QueueRedraw(); } }
    /// <summary>True while the button ignores input and shows its disabled image.</summary>
    public bool Disabled { get => _disabled; set { _disabled = value; QueueRedraw(); } }

    /// <summary>True while the pointer button is held down on the button.</summary>
    protected bool Held;
    /// <summary>True while the pointer is inside the button.</summary>
    protected bool Inside;

    /// <summary>Sets the position and size in logical pixels.</summary>
    public void Place(int x, int y, int w, int h)
    {
        Position = new Vector2(x, y);
        Size = new Vector2(w, h);
    }

    /// <summary>Handles mouse input on the front button.</summary>
    public override void _GuiInput(InputEvent e)
    {
        // Disabled buttons never hit.
        if (Disabled)
        {
            return;
        }

        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                Held = Inside = true;
                Assets.PlaySound(Sound);
                OnPress();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } b when Held:
                Held = false;
                OnRelease(new Rect2(Vector2.Zero, Size).HasPoint(b.Position));
                break;
            case InputEventMouseMotion m when Held:
                Inside = new Rect2(Vector2.Zero, Size).HasPoint(m.Position);
                break;
            default:
                return;
        }
        QueueRedraw();
    }

    /// <summary>A full click (press + release inside), for keyboard / demo use.</summary>
    public void Click()
    {
        if (Disabled)
        {
            return;
        }

        Assets.PlaySound(Sound);
        OnPress();
        OnRelease(true);
        QueueRedraw();
    }

    /// <summary>Called when the button is pressed; does nothing by default.</summary>
    protected virtual void OnPress() { }

    /// <summary>Called when the pointer button is released; inside says whether it was over the button.</summary>
    protected virtual void OnRelease(bool inside)
    {
        if (!inside)
        {
            return;
        }

        if (Toggle)
        {
            Checked = !Checked;
        }

        Command?.Invoke();
    }

    /// <summary>Image shown while the button is idle.</summary>
    protected virtual Texture2D? UpImage => Up;

    /// <summary>Image for the current state of the button.</summary>
    protected virtual Texture2D? Current() =>
        Disabled ? DisabledImage ?? UpImage : Held && Inside ? Down ?? UpImage : Checked ? CheckedImage ?? UpImage
            : UpImage;

    /// <summary>Draws the front button.</summary>
    public override void _Draw()
    {
        if (Current() is { } t)
        {
            DrawTextureRect(t, new Rect2(Vector2.Zero, Size), false);
            DrawLog.Bitmap(this, t,
            new Rect2(Vector2.Zero, Size));
        }
    }
}

/// <summary>Animated button: the up image is a looping frame list, advanced by the screen's 66 ms timer.</summary>
public partial class AnimatedButton : FrontButton
{
    /// <summary>Animation frames, in order.</summary>
    public Texture2D[] Frames { get; set; } = [];
    int _frame;

    /// <summary>Advances the animation by one frame.</summary>
    public void Step()
    {
        if (Frames.Length == 0)
        {
            return;
        }

        _frame = (_frame + 1) % Frames.Length;
        QueueRedraw();
    }

    /// <summary>Current animation frame as the idle image.</summary>
    protected override Texture2D? UpImage => Frames.Length > 0 ? Frames[_frame] : Up;
}

/// <summary>
/// Three-position lever: each press steps one place in the current direction, bouncing at the ends; while held it shows
/// the in-between image of the step. Starts at position 2, decreasing.
/// </summary>
public partial class Lever : FrontButton
{
    /// <summary>Lever pictures for the positions it rests at.</summary>
    public Texture2D[] Rest { get; set; } = [];
    /// <summary>Lever pictures for the movement between positions.</summary>
    public Texture2D[] Between { get; set; } = [];
    /// <summary>The current lever position.</summary>
    public int Notch { get; private set; } = 2;
    int _direction = -1;
    int _from = 2;

    /// <summary>Sets the position directly (bay clicks; the original animates there with simulated clicks).</summary>
    public void SetPosition(int position)
    {
        Notch = _from = position;
        if (position == 0)
        {
            _direction = 1;
        }

        if (position == 2)
        {
            _direction = -1;
        }

        QueueRedraw();
    }

    /// <summary>Moves the lever one notch, turning around at either end, and runs the command.</summary>
    protected override void OnPress()
    {
        if (Notch + _direction is < 0 or > 2)
        {
            _direction = -_direction;
        }

        _from = Notch;
        Notch += _direction;
        Command?.Invoke();
    }

    /// <summary>Remembers the notch the lever rests at.</summary>
    protected override void OnRelease(bool inside) => _from = Notch;

    /// <summary>Rest image of the notch, or the in-between image while the lever moves.</summary>
    protected override Texture2D? Current() => _from != Notch ? Between[Math.Min(_from, Notch)] : Rest[Notch];
}

/// <summary>
/// Slider: track bitmap, thumb moved along it, value 0...100; thumb travel = track width - thumb width (Inferred).
/// </summary>
public partial class FrontSlider : Control
{
    /// <summary>Image of the slider track.</summary>
    public Texture2D? Track { get; set; }
    /// <summary>Image of the slider thumb.</summary>
    public Texture2D? Thumb { get; set; }
    /// <summary>Size of the thumb in pixels.</summary>
    public Vector2 ThumbSize { get; set; }
    /// <summary>Runs with the new value after the player moves the slider.</summary>
    public Action<int>? Changed { get; set; }

    int _value;
    /// <summary>Slider value from 0 to 100.</summary>
    public int Value { get => _value; set { _value = Math.Clamp(value, 0, 100); QueueRedraw(); } }

    /// <summary>Handles mouse input on the front slider.</summary>
    public override void _GuiInput(InputEvent e)
    {
        float x;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b:
                x = b.Position.X;
                break;
            case InputEventMouseMotion m when Input.IsMouseButtonPressed(MouseButton.Left):
                x = m.Position.X;
                break;
            default:
                return;
        }
        int v = (int)Math.Round((x - ThumbSize.X / 2) / (Size.X - ThumbSize.X) * 100);
        AcceptEvent();
        if (Math.Clamp(v, 0, 100) == Value)
        {
            return;
        }

        Value = v;
        Changed?.Invoke(Value);
    }

    /// <summary>Draws the front slider.</summary>
    public override void _Draw()
    {
        if (Track is not null)
        {
            DrawTextureRect(Track, new Rect2(Vector2.Zero, Size), false);
            DrawLog.Bitmap(this,
            Track, new Rect2(Vector2.Zero, Size));
        }
        // Inferred: thumb vertically centred on the track.
        var at = new Vector2(Value / 100f * (Size.X - ThumbSize.X), (int)((Size.Y - ThumbSize.Y) / 2));
        if (Thumb is not null)
        {
            DrawTextureRect(Thumb, new Rect2(at, ThumbSize), false);
            DrawLog.Bitmap(this, Thumb,
            new Rect2(at, ThumbSize));
        }
    }
}
