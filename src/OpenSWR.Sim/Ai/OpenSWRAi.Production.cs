using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The fighter and troop room of own fleets and ships, shared by the production, carrier, doctrine, rim drop and attack
/// steps.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Free fighter places over a fleet's capital ships (own fleet: real contents).</summary>
    internal static int FighterRoom(GameState game, Fleet fleet) =>
        fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Existing).Sum(ship =>
            (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == ship.Type)?.FighterCapacity ?? 0)
            - ship.Contents.Count(y => Family.Of(y.Type) is >= Families.Fighter and < Families.Headquarters));

    /// <summary>Free troop places on a capital ship (own ship: real contents).</summary>
    internal static int TroopRoom(GameState game, GameObject ship) =>
        (int)(game.Definitions.CapitalShips.FirstOrDefault(r => r.Common.Ref == ship.Type)?.TroopCapacity ?? 0)
        - ship.Contents.Count(y => Family.IsTroop(y.Type));
}
