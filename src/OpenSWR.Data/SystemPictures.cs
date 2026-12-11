namespace OpenSWR.Data;

/// <summary>
/// Sector-window system pictures in STRATEGY.DLL: the bitmap that draws a system's picture number p (SYSTEMSD) in a
/// given install.
/// </summary>
public static class SystemPictures
{
    /// <summary>System picture of the 25th Anniversary install: base + p (p 1-200).</summary>
    public const ushort AnniversaryBase = 14000;
    /// <summary>System pictures 1-23 of an unmodded install: base + p.</summary>
    public const ushort PlainBase = 10211;
    /// <summary>System pictures 24-26 of an unmodded install: base + p (bitmaps 10235 and 10236 are no systems).</summary>
    public const ushort PlainHighBase = 10213;
    /// <summary>Highest picture number a system may name (the 25th Anniversary install has 200).</summary>
    public const int MaxPicture = 200;

    /// <summary>Highest picture number of an unmodded install.</summary>
    const int PlainCount = 26;

    /// <summary>
    /// The STRATEGY.DLL bitmap id of picture <paramref name="picture"/> in <paramref name="strategy"/>, or null when
    /// the install has none. An unmodded install has no 14000 range: its pictures 1-26 lie over bitmaps 10212-10234,
    /// 10237-10239 (Inferred from the art: Bespin, Hoth, Coruscant).
    /// </summary>
    public static ushort? Bitmap(PeResources strategy, int picture)
    {
        if (picture is < 1 or > MaxPicture)
        {
            return null;
        }

        ushort id = (ushort)(AnniversaryBase + picture);
        if (strategy.Find(ResId.Bitmap, id) is not null)
        {
            return id;
        }

        if (picture > PlainCount)
        {
            return null;
        }

        id = (ushort)(picture <= 23 ? PlainBase + picture : PlainHighBase + picture);
        return strategy.Find(ResId.Bitmap, id) is null ? null : id;
    }
}
