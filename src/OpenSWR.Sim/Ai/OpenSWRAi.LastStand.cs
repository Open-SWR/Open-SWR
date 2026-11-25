namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    /// <summary>The final landing waits in orbit for Vader to abduct Luke there: never.</summary>
    bool LastStandHold(GameState game, StarSystem target) => false;
}
