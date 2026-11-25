using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    /// <summary>The production need of one decision: a weighted shortfall per category, and the phase.</summary>
    internal sealed record ProductionPlan(string Phase, double Troops, double CapitalShips, double Fighters, double SpecialForces, double Defence);

    /// <summary>Forwards to <see cref="DoctrineService.Plan"/>.</summary>
    internal ProductionPlan Plan(GameState game, Known k, SectorMap map) => Doctrine.Plan(game, k, map);

    /// <summary>Forwards to <see cref="DoctrineService.ProductionFacility"/>.</summary>
    internal SdRecord? ProductionFacility(GameState game, int free) => Doctrine.ProductionFacility(game, free);

    void Why(ManufacturingManager m, string reason)
    {
        if (Recorder?.IdleReasons is { } reasons) reasons[m] = reason;
    }

    /// <summary>
    /// One production order turned down by the estimate (measurement, recorded only while <see cref="IAiRecorder.IdleReasons"/> is on): the
    /// validation result, whether the build-day estimate failed (no non-suspended member) while validation passed, the estimate's
    /// maintenance over the AI's free, the product and count, the AI's free against the side's real free maintenance, the manager's
    /// system against its TargetKey, the TargetKey's owner, and whether the queue was non-empty.
    /// </summary>
    public sealed record RefusedEstimate(int Day, ManufacturingManager Manager, uint Product, int Count, OrderResult Validation, bool EstimateNull,
        bool MaintenanceOver, int AiFree, int RealFree, bool SameSystem, Owner TargetOwner, bool QueueNonEmpty);
}
