using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;
using TroopNeeds = OpenSWR.Sim.Ai.OpenSWRController.TroopNeeds;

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
    public bool ShouldRun(DecisionContext context) => true;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        GameState game = context.Game;
        ai.Doctrine.Deciding(true);
        ai.Desk.PruneRefusals(game);
        ai.Memory.PruneFoils(game);
        ai.CharacterMissions.PruneFoiledTargets(game.Day);
        ai.Memory.PruneGate(game.Day);
        context.K = new Known(game, ai.Side);
        context.Used = new Claims();
        ai.SystemValues.RefreshValues(game);
        ai.Defences.PruneWatched(game);
        ai.Defences.RefreshIncoming(game, context.K);
        context.Incomings = ai.Defences.Incomings;
        ai.Need = TroopNeed(game, context.K);
        context.Need = ai.Need;
    }

    /// <summary>
    /// The troop need, the sum of: the garrisons (rule 1's need of each own system at risk, 1 in every other populated
    /// own system and in every unpopulated rim one); the defence garrisons beyond those (<see cref="DefenceStep.GarrisonTargets"/>: every
    /// high-value threatened system's target garrison, covered or not); the attack troops of each current target. <see
    /// cref="TroopNeeds.Defend"/> holds the systems the side's troops cover.
    /// </summary>
    internal TroopNeeds TroopNeed(GameState game, Known known)
    {
        List<StarSystem> own = ai.Queries.Own(game);
        (Dictionary<StarSystem, int>? targets, Dictionary<StarSystem, int>? covered) =
            ai.Defences.GarrisonTargets(game, known);
        var attack =
            ai.Board.Targets().ToDictionary(t => t, t => ai.Queries.AttackTroopsFor(known, t));
        return new(
            own.Sum(ai.Queries.Garrison)
                + targets.Sum(e => Math.Max(0, e.Value - ai.Queries.Garrison(e.Key)))
                + attack.Values.Sum(),
            covered,
            attack);
    }
}
