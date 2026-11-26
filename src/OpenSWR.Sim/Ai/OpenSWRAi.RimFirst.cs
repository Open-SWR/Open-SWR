using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Rim-first expansion: prefers rim systems (sector Group != 1) more than
/// <see cref="ReachDays"/> (speed 100) from every known enemy system and fleet. Populated ones go first in the
/// diplomacy
/// expansion; explored unpopulated ones with energy get one troop unit dropped from the weakest idle fleet (one drop at
/// a time),
/// keep it as their garrison, and then want a shield and a gun ahead of other facilities. Views only for the enemy; no
/// draws.
/// The drops themselves are in <see cref="RimDropStep"/>.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Drop trips at once (the Empire side: <see cref="WideDropMax"/>).</summary>
    public const int RimDropMax = 1;

    /// <summary>
    /// A rim system more than ReachDays from every known enemy system and fleet (<paramref name="places"/> =
    /// <see cref="EnemyPlaces"/>).
    /// </summary>
    internal bool RimSafe(GameState game, StarSystem system, List<StarSystem> places) =>
        !system.Sector.IsCore && places.All(e => Orders.TravelDays(game, e, system, 100) > ReachDays);

    /// <summary>The most troops a drop fleet loads at once.</summary>
    public const int DropLoadMax = 3;

    /// <summary>Empire side: drop trips at once.</summary>
    public const int WideDropMax = 2;

    /// <summary>The extra late drop trips at once while the targets outnumber what the open trips can carry.</summary>
    public const int LateTripsMostExtra = 6;

    /// <summary>
    /// The rim defence sites: each own unpopulated rim system wants a shield (family 36), then a gun (family 35), where
    /// its
    /// energy has room and the construction yards can build them. Appended after the threat-driven sites.
    /// </summary>
    internal List<(StarSystem? Site, Data.Dat.SdRecord? Product)> RimDefenceSites(GameState game)
    {
        List<SdRecord> buildable = Research.Buildable(game, Side, Families.ConstructionYard);
        var result = new List<(StarSystem?, Data.Dat.SdRecord?)>();
        foreach (StarSystem? system in Queries.Own(game).Where(s => !s.Populated && !s.Sector.IsCore))
        {
            int room = system.Energy - system.UsedEnergy;
            foreach (uint family in new uint[] { Families.PlanetaryShield, Families.Gun })
            {
                if (room <= 0)
                {
                    break;
                }

                if (system.Contents.Any(x => x.Owner == Side && x.Existing && Family.Of(x.Type) == family))
                {
                    continue;
                }

                if (buildable.FirstOrDefault(r => Family.Of(r.Common.Ref) == family) is not { } product)
                {
                    continue;
                }

                result.Add((system, product));
                room--;
            }
        }
        return result;
    }
}
