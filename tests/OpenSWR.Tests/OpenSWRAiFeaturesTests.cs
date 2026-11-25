using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's experimental step list, as aimatch reads it from the command line.</summary>
public class OpenSWRAiFeaturesTests
{
    /// <summary>"none" is the empty set; an unknown name is refused (null).</summary>
    [Fact]
    public void ParseFeaturesTakesNoneAndRefusesUnknownNames()
    {
        Assert.Empty(OpenSWRController.ParseFeatures("none")!);
        Assert.Null(OpenSWRController.ParseFeatures("NoSuchStep"));
    }
}
