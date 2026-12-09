namespace OpenSWR.Sim.Ai;

/// <summary>Agent record: one per character or special force with a view.</summary>
public sealed class AiAgent(Agent agent)
{
    /// <summary>The character or special force this record describes.</summary>
    public Agent Agent { get; } = agent;
    /// <summary>Location key (set once from the view's parent).</summary>
    public GameObject? Location { get; set; }
    /// <summary>Set when the next update must refresh the record.</summary>
    public bool Dirty { get; set; }
    /// <summary>The agent object key.</summary>
    public int Key { get; set; }
    /// <summary>The side that owns the agent.</summary>
    public int Side { get; set; }
    /// <summary>The view owner.</summary>
    public int Owner { get; set; }
    /// <summary>The mission op holding the agent.</summary>
    public int MissionOpKey { get; set; }
    /// <summary>The character op holding the agent.</summary>
    public int CharacterOpKey { get; set; }
    /// <summary>The holding op's priority.</summary>
    public int Priority { get; set; }
    // Set at create, kept by every update.
    /// <summary>Own allegiance (owner = own and not Captured, or owner != own and Captured).</summary>
    public bool Own { get; set; }
    /// <summary>Enemy allegiance.</summary>
    public bool Enemy { get; set; }
    /// <summary>One of the six major characters.</summary>
    public bool Major { get; set; }
    /// <summary>The character is Palpatine.</summary>
    public bool Palpatine { get; set; }
    /// <summary>A CreateMission command was sent with the agent; cleared when that mission ends (kept).</summary>
    public bool MissionSent { get; set; }
    /// <summary>
    /// Not held by an op: set at create and on release, cleared when an op takes the agent (kept); the list builders
    /// treat it like a set priority. Meaning in the original is unknown.
    /// </summary>
    public bool Unassigned { get; set; }
    /// <summary>The agent is a special force.</summary>
    public bool SpecialForce { get; set; }
    /// <summary>The agent is a character.</summary>
    public bool Character { get; set; }
    /// <summary>Luke, Mothma, Palpatine or Vader.</summary>
    public bool VictoryCharacter { get; set; }
    // Rebuilt by every update.
    /// <summary>The agent is not Completed yet.</summary>
    public bool NotCompleted { get; set; }
    /// <summary>The character is injured.</summary>
    public bool Injured { get; set; }
    /// <summary>The agent is travelling.</summary>
    public bool Enroute { get; set; }
    /// <summary>The character is held captive.</summary>
    public bool Captured { get; set; }
    /// <summary>The agent is on a mission.</summary>
    public bool OnMission { get; set; }
    /// <summary>Force 1-99, not Luke or Vader.</summary>
    public bool ForceTrainee { get; set; }
    /// <summary>Force >= 100, Luke or Vader.</summary>
    public bool ForceMaster { get; set; }
    /// <summary>
    /// The special-force pick of planner 5's disband order requires it. No writer: always clear (as in the
    /// original, whose disband pick tests it). Meaning in the original is unknown.
    /// </summary>
    public bool Disbandable { get; set; }
    /// <summary>On a mandatory mission.</summary>
    public bool MandatoryMission { get; set; }
    /// <summary>
    /// The first of the three command kinds a character can fill. Meaning in the original is unknown.
    /// </summary>
    public bool CommandKind1 { get; set; }
    /// <summary>
    /// The second of the three command kinds a character can fill. Meaning in the original is unknown.
    /// </summary>
    public bool CommandKind2 { get; set; }
    /// <summary>
    /// The third of the three command kinds a character can fill. Meaning in the original is unknown.
    /// </summary>
    public bool CommandKind3 { get; set; }
    /// <summary>
    /// A research capability whose line is not exhausted, or Diplomacy capable with Diplomacy &gt; 79: kept out of most
    /// teams. Meaning in the original is unknown.
    /// </summary>
    public bool Specialist { get; set; }
    /// <summary>At least one command kind is set.</summary>
    public bool HasCommandKind => CommandKind1 || CommandKind2 || CommandKind3;
    /// <summary>Set at create, never recomputed.</summary>
    public AgentCapabilities Can { get; } = new();

    /// <summary>Clears the state an update rebuilds.</summary>
    internal void ClearUnkept()
    {
        (NotCompleted, Injured, Enroute, Captured, OnMission, ForceTrainee, ForceMaster, Disbandable) = (false, false,
            false, false, false, false, false, false);
        (MandatoryMission, CommandKind1, CommandKind2, CommandKind3, Specialist, Dirty) = (false, false, false, false,
            false, false);
    }
    /// <summary>The eight enhanced skills by <see cref="SkillIndex"/>.</summary>
    public ref int Skill(int index) => ref _skills[index];
    readonly int[] _skills = new int[8];
    /// <summary>The character's Force value.</summary>
    public int Force { get; set; }
    /// <summary>A special force's MaintenanceCost.</summary>
    public int Maintenance { get; set; }

    /// <summary>Zeroes the update's fields.</summary>
    internal void ClearSkills()
    {
        for (int k = 0; k < 8; k++)
        {
            Skill(k) = 0;
        }

        (Force, Maintenance) = (0, 0);
    }
}
