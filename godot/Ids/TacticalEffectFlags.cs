/// <summary>
/// Tactical hit-effect flags per unit: a running effect is replaced only by a greater flag, never a spark by a spark or
/// a hull explosion by a hull explosion; Death always replaces.
/// </summary>
public static class TacticalEffectFlags
{
    // ---- Sparks ----
    /// <summary>Effect flag of the ion spark effect.</summary>
    public const int IonSpark = 4;
    /// <summary>Effect flag of the spark effect.</summary>
    public const int Spark = 8;

    // ---- Hull explosions ----
    /// <summary>Effect flag of the ion overflow effect.</summary>
    public const int IonOverflow = 16;
    /// <summary>Effect flag of the hull explosion effect.</summary>
    public const int HullExplosion = 32;
    /// <summary>Effect flag of the torpedo hit effect.</summary>
    public const int TorpedoHit = 64;

    // ---- Death ----
    /// <summary>Effect flag of the death effect.</summary>
    public const int Death = 128;
}
