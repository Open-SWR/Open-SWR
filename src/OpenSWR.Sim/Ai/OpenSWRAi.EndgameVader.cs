namespace OpenSWR.Sim.Ai;

/// <summary>
/// The Empire view of the Alliance HQ. No draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The Empire view shows the Alliance HQ destroyed (or there is no HQ object).</summary>
    internal bool HqDown(GameState game) => HqObject(game) is not { } hq || Knowledge.See(game, hq, Side).Destroyed;
}
