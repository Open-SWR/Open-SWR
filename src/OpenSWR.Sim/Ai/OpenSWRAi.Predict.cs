using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Battle prediction from known compositions. Space: the
/// automatic battle engine on a sandbox (<see cref="BattleEngine.Predict"/>) with the own real units against the enemy
/// units the
/// side's views show (their damage unknown: none, the pessimistic choice), <see cref="PredictRuns"/> runs from private
/// generators
/// seeded by (game seed, day, system, run). It touches neither
/// the game generator, the UI generator nor the game state; results are cached per (system, day, forces).
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Runs per prediction.</summary>
    public const int PredictRuns = 5;

    /// <summary>A space prediction: the own side's win chance and the expected value lost by each side.</summary>
    internal readonly record struct SpacePrediction(double Win, double OwnLost, double EnemyLost);

    /// <summary>Space prediction at a system (forwards to <see cref="SpacePredictor.PredictSpace"/>).</summary>
    internal SpacePrediction PredictSpace(
        GameState game, Known known, StarSystem system, IEnumerable<Fleet> own, IEnumerable<GameObject> enemy) =>
        Predictor.PredictSpace(game, known, system, own, enemy);
}
