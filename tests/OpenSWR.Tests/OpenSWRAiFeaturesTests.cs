using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's experimental step list, as aimatch reads it from the command line.</summary>
public class OpenSWRAiFeaturesTests
{
    /// <summary>"none" and an empty list are the empty set; an unknown name is refused (null).</summary>
    [Fact]
    public void ParseFeaturesTakesNoneAndRefusesUnknownNames()
    {
        Assert.Empty(OpenSWRController.ParseFeatures("none")!);
        Assert.Empty(OpenSWRController.ParseFeatures("")!);
        Assert.Empty(OpenSWRController.ParseFeatures(",")!);
        Assert.Null(OpenSWRController.ParseFeatures("NoSuchStep"));
        Assert.Null(OpenSWRController.ParseFeatures(",NoSuchStep"));
    }
}
