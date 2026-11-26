using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Doctrine: production by role shortfall, fighters by the known enemy composition, troops by garrison / assault role,
/// planetary guns and
/// shields by role, gathering by role, dominated units never built. Roles come from <see cref="Roles"/> (definition
/// stats only).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// Fighter squadrons one screening ship answers (Inferred: the template's "anti-fighter >= 1.2 x the known fighter
    /// attack" in ships).
    /// </summary>
    public const int SquadronsPerScreen = 5;

    /// <summary>Screens are wanted only below this share of the side's whole fleet maintenance.</summary>
    public const double MaxScreenShare = 0.25;

    /// <summary>Forwards to <see cref="DoctrineService.BuildableRoles"/>.</summary>
    internal IReadOnlyDictionary<uint, UnitRoles> BuildableRoles(GameState game) => Doctrine.BuildableRoles(game);

    /// <summary>Forwards to <see cref="DoctrineService.BestFor"/>.</summary>
    internal SdRecord? BestFor(
        GameState game, UnitKind kind, UnitRole role, int free, Func<UnitRoles, bool>? filter = null) =>
        Doctrine.BestFor(game, kind, role, free, filter);

    /// <summary>Forwards to <see cref="DoctrineService.RoleShortfall"/>.</summary>
    internal Dictionary<UnitRole, double> RoleShortfall(GameState game, Known known) =>
        Doctrine.RoleShortfall(game, known);

    /// <summary>Forwards to <see cref="DoctrineService.DoctrineShip"/>.</summary>
    internal SdRecord? DoctrineShip(GameState game, Known known, int free) =>
        Doctrine.DoctrineShip(game, known, free);

    /// <summary>Forwards to <see cref="DoctrineService.AssaultTroopGarrisons"/>.</summary>
    internal bool AssaultTroopGarrisons(GameState game) => Doctrine.AssaultTroopGarrisons(game);
}
