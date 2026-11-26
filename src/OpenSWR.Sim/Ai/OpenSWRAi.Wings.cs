using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Fighters as system defence and battle weight: every own system whose view
/// shows an enemy fleet in reach gets a fighter garrison target of ceil((known enemy fighters + capital ships in reach)
/// / 4), at least
/// 2 and at most <see cref="WingsMax"/>; the nearest idle shipyard builds the shortfall with the existing fighter pick,
/// aimed at the
/// system (fighters ordered into an own system stay there). Carriers keep their
/// priority; with the maintenance short for both, the fighters beat the capital ship only while own fighters &lt; own
/// capital
/// ships x 2. Views and own data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The least and the most fighter squadrons a system's fighter garrison target asks for.</summary>
    public const int WingsMin = 2, WingsMax = 8;

    /// <summary>The fighter garrison target for this many known enemy fighters and capital ships in reach.</summary>
    internal static int WingTarget(int enemy) => Math.Clamp((enemy + 3) / 4, WingsMin, WingsMax);
}
