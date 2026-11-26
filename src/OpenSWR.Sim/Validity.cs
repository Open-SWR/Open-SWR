namespace OpenSWR.Sim;

/// <summary>Request validities in ticks; a cell of 0 means no request on that side.</summary>
public static class Validity
{
    /// <summary>Request validity lengths in ticks; None means no request.</summary>
    public const int None = 0;
    /// <summary>Request validity lengths in ticks; None means no request.</summary>
    public const int Brief = 5;
    /// <summary>Request validity lengths in ticks; None means no request.</summary>
    public const int Normal = 10;
    /// <summary>Request validity lengths in ticks; None means no request.</summary>
    public const int Medium = 50;
    /// <summary>Request validity lengths in ticks; None means no request.</summary>
    public const int Long = 40000;
}
