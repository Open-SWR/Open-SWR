using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using SectorMap = OpenSWR.Sim.Ai.OpenSWRController.SectorMap;
using TroopNeeds = OpenSWR.Sim.Ai.OpenSWRController.TroopNeeds;
using Incoming = OpenSWR.Sim.Ai.OpenSWRController.Incoming;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// One decision of the OpenSWR computer opponent: the game, the side's views, the claims, and the values earlier steps
/// hand to later ones. Each value is filled by the step that computes it, at the point the decision computes it.
/// </summary>
internal sealed class DecisionContext(GameState game)
{
    /// <summary>The game being decided.</summary>
    internal GameState Game { get; } = game;

    /// <summary>The side's views of this decision (set by the setup step).</summary>
    internal Known K { get; set; } = null!;

    /// <summary>The units claimed in this decision (set by the setup step).</summary>
    internal Claims Used { get; set; } = null!;

    /// <summary>The troop need (set by the setup step; the controller keeps it too).</summary>
    internal TroopNeeds Need { get; set; } = null!;

    /// <summary>The incoming forces (set by the setup step; the controller keeps them too).</summary>
    internal Dictionary<StarSystem, Incoming> Incomings { get; set; } = [];

    /// <summary>The garrison deficit the production step makes up (set by the garrison step).</summary>
    internal int Deficit { get; set; }

    /// <summary>
    /// The threatened own systems the attack and carrier steps leave defended (set by the defence step).
    /// </summary>
    internal List<StarSystem> Threatened { get; set; } = [];

    /// <summary>The sector map (set by the production step).</summary>
    internal SectorMap Map { get; set; } = null!;
}
