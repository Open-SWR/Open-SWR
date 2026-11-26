using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The bombardment tuning and the garrison check the bombard, rim drop and siege steps share (the bombardment itself:
/// <see cref="BombardStep"/>).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Days between two bombardments of one system.</summary>
    public const int BombardDays = 5;

    /// <summary>
    /// The view shows enemy troops (families 16 to 19) or defence facilities (families 34 to 39) in the system.
    /// </summary>
    internal bool EnemyGarrisonSeen(Known known, StarSystem system) =>
        known.Contents(system).Any(v => v.Owner == Enemy
            && (v.In(Families.Troop, Families.CapitalShip) || v.In(Families.IonCannon, Families.Shipyard)));
}
