namespace OpenSWR.Sim;

/// <summary>A template argument: a name (text) or a side (formatted by the placeholder's kind in the UI).</summary>
public readonly record struct MessageArg(string? Text = null, Owner Side = Owner.None)
{
    /// <summary>Makes a name text a template argument.</summary>
    public static implicit operator MessageArg(string text) => new(text);
    /// <summary>A template argument naming a side.</summary>
    public static MessageArg Of(Owner side) => new(null, side);
}
