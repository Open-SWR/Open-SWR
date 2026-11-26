using System;
using Godot;
using TextFormat = OpenSWR.Data.TextFormat;

/// <summary>
/// A HUD button (TACTICAL bitmaps, TEXTTACT tooltip) with an optional caption and the camera repeat (press / release).
/// </summary>
public partial class HudButton : FrontButton
{
    /// <summary>Text drawn on the button.</summary>
    public string Caption { get; set; } = "";
    /// <summary>Runs when the button is pressed.</summary>
    public Action? Pressed { get; set; }
    /// <summary>Runs when the button is released.</summary>
    public Action? Released { get; set; }

    /// <summary>Runs the Pressed action.</summary>
    protected override void OnPress() => Pressed?.Invoke();

    /// <summary>Runs the Released action, then the base release.</summary>
    protected override void OnRelease(bool inside)
    {
        Released?.Invoke();
        base.OnRelease(inside);
    }

    /// <summary>Draws the hud button.</summary>
    public override void _Draw()
    {
        base._Draw();
        // Button label: drawn without clipping.
        if (Caption != "")
        {
            Assets.DrawText(this, new Rect2(Vector2.Zero, Size), Caption, 3, Disabled ? new Color(0.5f, 0.5f, 0.5f)
            : Colors.White, new TextFormat { Center = true, VCenter = true, SingleLine = true, NoClip = true });
        }
    }
}
