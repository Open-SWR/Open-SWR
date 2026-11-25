using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Doctrine: production by role shortfall, fighters by the known enemy composition, troops by garrison / assault role, planetary guns and
/// shields by role, gathering by role, dominated units never built. Roles come from <see cref="Roles"/> (definition stats only).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Fighter squadrons one screening ship answers (Inferred: the template's "anti-fighter >= 1.2 x the known fighter attack" in ships).</summary>
    public const int SquadronsPerScreen = 5;

    /// <summary>Forwards to <see cref="DoctrineService.Deciding"/>.</summary>
    internal void Deciding(bool on) => Doctrine.Deciding(on);

    /// <summary>Forwards to <see cref="DoctrineService.BuildableRoles"/>.</summary>
    internal IReadOnlyDictionary<uint, UnitRoles> BuildableRoles(GameState game) => Doctrine.BuildableRoles(game);

    /// <summary>Forwards to <see cref="DoctrineService.BestFor"/>.</summary>
    internal SdRecord? BestFor(GameState game, UnitKind kind, UnitRole role, int free, Func<UnitRoles, bool>? filter = null) => Doctrine.BestFor(game, kind, role, free, filter);

    /// <summary>Forwards to <see cref="DoctrineService.RolesOf"/>.</summary>
    UnitRoles? RolesOf(GameState game, uint type) => Doctrine.RolesOf(game, type);

    /// <summary>Forwards to <see cref="DoctrineService.RoleShortfall"/>.</summary>
    internal Dictionary<UnitRole, double> RoleShortfall(GameState game, Known k) => Doctrine.RoleShortfall(game, k);

    /// <summary>Forwards to <see cref="DoctrineService.DoctrineShip"/>.</summary>
    internal SdRecord? DoctrineShip(GameState game, Known k, int free) => Doctrine.DoctrineShip(game, k, free);

    /// <summary>Forwards to <see cref="DoctrineService.DoctrineFighter"/>.</summary>
    internal SdRecord? DoctrineFighter(GameState game, Known k, int free, bool jumping = false) => Doctrine.DoctrineFighter(game, k, free, jumping);

    /// <summary>Forwards to <see cref="DoctrineService.AssaultShortfall"/>.</summary>
    int AssaultShortfall(GameState game, int deficit) => Doctrine.AssaultShortfall(game, deficit);

    /// <summary>Forwards to <see cref="DoctrineService.AssaultTroopGarrisons"/>.</summary>
    internal bool AssaultTroopGarrisons(GameState game) => Doctrine.AssaultTroopGarrisons(game);

    /// <summary>Forwards to <see cref="DoctrineService.DoctrineDefenceSites"/>.</summary>
    internal List<(StarSystem? Site, SdRecord? Product)> DoctrineDefenceSites(GameState game, Known k) => Doctrine.DoctrineDefenceSites(game, k);

    /// <summary>Screens are wanted only below this share of the side's whole fleet maintenance.</summary>
    public const double MaxScreenShare = 0.25;

    /// <summary>Forwards to <see cref="DoctrineService.Bombardment"/>.</summary>
    static int Bombardment(GameState game, uint type) => DoctrineService.Bombardment(game, type);

    /// <summary>Forwards to <see cref="DoctrineService.BombardNeed"/>.</summary>
    int BombardNeed(GameState game, Known k, StarSystem target) => Doctrine.BombardNeed(game, k, target);

    /// <summary>Forwards to <see cref="DoctrineService.RemoteCarrier"/>.</summary>
    Fleet? RemoteCarrier(GameState game, ManufacturingManager m, StarSystem s, Func<Fleet, int> room) => Doctrine.RemoteCarrier(game, m, s, room);

    /// <summary>Forwards to <see cref="DoctrineService.EnemyBombardInReach"/>.</summary>
    bool EnemyBombardInReach(GameState game, Known k, StarSystem s, List<StarSystem> places) => Doctrine.EnemyBombardInReach(game, k, s, places);
}
