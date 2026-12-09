using System.Collections.Immutable;

namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the part that names the experimental steps under test.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The steps under test a run can switch on or off (the game plays <see cref="DefaultFeatures"/>). A new step gets a
    /// member here and is gated in play code by <see cref="On"/>; a kept step is folded into plain code.
    /// </summary>
    public enum V7
    {
    }

    /// <summary>
    /// The features of an aimatch command line: comma-separated step names; "none" or empty for no step. Null for an unknown
    /// name.
    /// </summary>
    public static ImmutableHashSet<V7>? ParseFeatures(string list)
    {
        if (list.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        ImmutableHashSet<V7> set = [];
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
    /// The steps that act only when this AI plays the Alliance; as the Empire the AI plays without them.
    /// </summary>
    public static readonly ImmutableHashSet<V7> AllianceOnlyFeatures = [];

    /// <summary>
    /// A step under test is on: in <see cref="Features"/>, and for the Empire side only when it is not Alliance-only.
    /// This is how new steps are gated.
    /// </summary>
    internal bool On(V7 feature) =>
        Features.Contains(feature) && (Side == Owner.Alliance || !AllianceOnlyFeatures.Contains(feature));
}
