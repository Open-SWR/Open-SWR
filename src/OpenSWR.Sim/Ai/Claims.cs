namespace OpenSWR.Sim.Ai;

/// <summary>
/// The units one decision of the OpenSWR computer opponent has taken: a unit claimed by one step is left alone by the
/// later
/// steps of the same decision. Each claim keeps the name of the step that made it first. Play code only asks whether a
/// unit
/// is claimed; it never walks the claims, so their order cannot affect play.
/// </summary>
public sealed class Claims
{
    readonly HashSet<GameObject> _claimed = [];
    readonly Dictionary<GameObject, string> _claimedBy = [];

    /// <summary>The step name new claims are recorded under.</summary>
    public string Current { get; set; } = "";

    /// <summary>True when the unit has been claimed in this decision.</summary>
    public bool Contains(GameObject unit) => _claimed.Contains(unit);

    /// <summary>
    /// Claims the unit. True when it was not claimed yet (then the current step name is recorded); false when it
    /// already was
    /// (the first step name stays).
    /// </summary>
    public bool Claim(GameObject unit)
    {
        if (!_claimed.Add(unit))
        {
            return false;
        }

        _claimedBy[unit] = Current;
        return true;
    }

    /// <summary>Releases the units, whoever claimed them; units not claimed are skipped.</summary>
    public void Release(IEnumerable<GameObject> units)
    {
        foreach (GameObject unit in units)
        {
            _claimed.Remove(unit);
            _claimedBy.Remove(unit);
        }
    }

    /// <summary>The step name of the unit's claim, or null when it is not claimed.</summary>
    public string? ClaimedBy(GameObject unit) => _claimedBy.GetValueOrDefault(unit);
}
