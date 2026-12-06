namespace OpenSWR.Sim.Ai;

/// <summary>
/// The lists one decision reads many times, each built on first use. The game does not change during a decision (its
/// orders run after it), so a list holds for the whole decision. Nothing that depends on the claims or on the AI's own
/// memories is kept here.
/// </summary>
internal sealed class DecisionLists(GameState game)
{
    /// <summary>The game being decided.</summary>
    internal GameState Game { get; } = game;

    /// <summary>Own systems, not destroyed, in key order.</summary>
    internal List<StarSystem>? Own { get; set; }

    /// <summary>The systems the side's views show enemy-held and not destroyed, in system order.</summary>
    internal List<StarSystem>? EnemySystems { get; set; }

    /// <summary>Own Existing fleets in systems, in system order.</summary>
    internal List<Fleet>? Fleets { get; set; }

    /// <summary>Whether <see cref="Hq"/> has been looked up.</summary>
    internal bool HqLookedUp { get; set; }

    /// <summary>The Alliance HQ object (null: none).</summary>
    internal GameObject? Hq { get; set; }

    /// <summary>Own special forces in key order.</summary>
    internal List<Agent>? SpecialForces { get; set; }

    /// <summary>Own scouting units in key order.</summary>
    internal List<Agent>? ScoutUnits { get; set; }
}
