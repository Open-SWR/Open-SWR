using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that names the experimental steps under test.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The experimental steps under test, for benchmark runs: empty when none is being tested. A new step gets a member
    /// here and
    /// is gated in play code by <see cref="On"/>.
    /// </summary>
    public enum V7
    {
    }

    /// <summary>
    /// The features of an aimatch command line: comma-separated step names; "none" for no step. Null for an unknown
    /// name.
    /// </summary>
    public static ImmutableHashSet<V7>? ParseFeatures(string list)
    {
        if (list.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        ImmutableHashSet<V7> set = ImmutableHashSet<V7>.Empty;
        foreach (string name in list.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            if (Enum.TryParse(name, ignoreCase: true, out V7 feature)
                && Enum.IsDefined(feature)
                && !int.TryParse(name, out _))
            {
                set = set.Add(feature);
            }
            else
            {
                return null;
            }
        }

        return set;
    }

    /// <summary>
    /// The steps under test that act only when this AI plays the Empire; as the Alliance the AI plays without them.
    /// Empty when none is being tested.
    /// </summary>
    public static readonly ImmutableHashSet<V7> EmpireOnlyFeatures = [];

    /// <summary>
    /// A step under test is on: in <see cref="Features"/>, and for the Empire side when it is Empire-only. This is how
    /// new steps are gated.
    /// </summary>
    bool On(V7 feature) =>
        Features.Contains(feature) && (Side == Owner.Empire || !EmpireOnlyFeatures.Contains(feature));
}
