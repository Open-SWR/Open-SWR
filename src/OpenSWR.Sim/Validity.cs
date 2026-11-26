namespace OpenSWR.Sim;

/// <summary>Request validities in ticks; a cell of 0 means no request on that side.</summary>
public static class Validity
{
    /// <summary>Request validity length in ticks: none, meaning no request.</summary>
    public const int None = 0;
    /// <summary>Request validity length in ticks: brief.</summary>
    public const int Brief = 5;
    /// <summary>Request validity length in ticks: normal.</summary>
    public const int Normal = 10;
    /// <summary>Request validity length in ticks: medium.</summary>
    public const int Medium = 50;
    /// <summary>Request validity length in ticks: long.</summary>
    public const int Long = 40000;
}
