namespace OpenSWR.Sim.Ai;

/// <summary>
/// BareSingle (Empire side): an enemy system the view shows bare (no troops, defence facilities, yards or shields) has nobody to
/// fight the landing, so one troop takes it instead of the usual two.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Measurement: assault and carrier sends that went with one troop because of the lowered need.</summary>
    public int BareSingleUses;

    bool BareView(Known k, StarSystem s) => !EnemyGarrisonSeen(k, s) && ViewShields(k, s) == 0 && ViewYards(k, s) == 0;

    /// <summary>The troops a landing at an enemy system needs: its attack troops, one where the flag is on and the view shows it bare.</summary>
    int LandingNeed(Known k, StarSystem s)
    {
        int need = AttackTroopsFor(k, s);
        return On(V7.BareSingle) && need == 2 && BareView(k, s) ? 1 : need;
    }

    /// <summary>A send with this many troops aboard goes only because of the lowered need (measurement).</summary>
    bool BareSingleSend(Known k, StarSystem s, int aboard) => aboard == 1 && LandingNeed(k, s) < AttackTroopsFor(k, s);
}
