namespace OpenSWR.Sim.Ai;

/// <summary>
/// Fleet-op task (types 1-6 = the theater kind): machine state, the fleet
/// cursors (current fleet, state-5 start, strike cursor), the need targets (one per fleet-op
/// counter, raised only), type 4's site.
/// </summary>
public sealed class FleetTask(FleetTaskType type)
{
    /// <summary>The task's type, the theater kind it runs.</summary>
    public FleetTaskType Type { get; } = type;
    /// <summary>The task's state in its machine.</summary>
    public int State { get; set; }
    /// <summary>The task's current fleet.</summary>
    public AiFleet? Fleet { get; set; }
    /// <summary>The fleet where the state-5 walk started.</summary>
    public AiFleet? Start { get; set; }
    /// <summary>The strike cursor, a member fleet's key (none = start at the lowest key).</summary>
    public uint? Strike { get; set; }
    /// <summary>The producer site (type 4).</summary>
    public StarSystem? Site { get; set; }
    /// <summary>The visited systems (type 2); lives and dies with the task, not saved.</summary>
    public HashSet<StarSystem> Visited { get; } = [];
    // Need targets: the fleet-op counter of the same name loses its target.
    /// <summary>
    /// Target Firepower for the task; the fleet-op counter of the same name is reduced by it. Meaning in the original
    /// is unknown.
    /// </summary>
    public int Firepower { get; set; }
    /// <summary>
    /// Target AntiFighterFirepower for the task; the fleet-op counter of the same name is reduced by it. Meaning in the
    /// original is unknown.
    /// </summary>
    public int AntiFighterFirepower { get; set; }
    /// <summary>Target troop capacity for the task; the fleet-op counter of the same name is reduced by it.</summary>
    public int TroopCapacity { get; set; }
    /// <summary>Target fighter capacity for the task; the fleet-op counter of the same name is reduced by it.</summary>
    public int FighterCapacity { get; set; }
    /// <summary>Target Death Star count for the task; the fleet-op counter of the same name is reduced by it.</summary>
    public int DeathStars { get; set; }
    /// <summary>
    /// Target Bombardment for the task; the fleet-op counter of the same name is reduced by it. Meaning in the original
    /// is unknown.
    /// </summary>
    public int Bombardment { get; set; }
    /// <summary>
    /// Target interdictor count for the task; the fleet-op counter of the same name is reduced by it.
    /// </summary>
    public int Interdictors { get; set; }
    /// <summary>Target troop count for the task; the fleet-op counter of the same name is reduced by it.</summary>
    public int Troops { get; set; }
    /// <summary>Target fighter count for the task; the fleet-op counter of the same name is reduced by it.</summary>
    public int Fighters { get; set; }
    /// <summary>
    /// Target anti-fighter ship count for the task; the fleet-op counter of the same name is reduced by it.
    /// </summary>
    public int AntiFighters { get; set; }
}
