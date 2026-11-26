using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Opens the decision: prunes the refusal, foil, gate and watch memories, then the views, the system values, the
/// incoming forces and the troop need.
/// </summary>
internal sealed class SetupStep(OpenSWRController ai) : IAiStep
{
    /// <inheritdoc/>
    public string Part => "setup";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext c) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext c)
    {
        GameState game = c.Game;
        ai.Doctrine.Deciding(true);
        ai.Desk.PruneRefusals(game);
        ai.Memory.PruneFoils(game);
        ai.Memory.PruneGate(game.Day);
        c.K = new Known(game, ai.Side);
        c.Used = new Claims();
        ai.SystemValues.RefreshValues(game);
        ai.Defences.PruneWatched(game);
        ai.RefreshIncoming(game, c.K);
        c.Incomings = ai.Incomings;
        ai.Need = ai.TroopNeed(game, c.K);
        c.Need = ai.Need;
    }
}
