using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's lean guard: an Alliance-only experimental step.</summary>
public class OpenSWRAiLeanGuardTests(ITestOutputHelper output)
{
    /// <summary>The incoming troops of the held system in the test.</summary>
    const int HeldTroops = 5;

    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The lean threat garrison: the full target, at most two troops above the garrison. Never for the Empire side.
    /// </summary>
    [Fact]
    public void LeanTargetFormula()
    {
        Assert.Equal(3, DefenceStep.LeanTarget(7, 1));
        Assert.Equal(5, DefenceStep.LeanTarget(9, 3));
        Assert.Equal(2, DefenceStep.LeanTarget(2, 1));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.LeanGuard] }
            .On(OpenSWRController.V7.LeanGuard));
    }

    /// <summary>
    /// The threat garrisons of an Alliance that knows the Empire's troops: with the step and dominance each is the
    /// lean target, except at the headquarters system and at a held system with a force coming; without the step, or
    /// without dominance, each is the full target.
    /// </summary>
    [GameFact]
    public void LeanTargetsOnlyWhileDominant()
    {
        GameState Game(bool dominant)
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
            game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
            game.BattleResults = _ => null;
            // Every troop researched: threat garrisons are kept only with a cheap troop.
            game.Sides[Owner.Alliance].ResearchOrder[2] = int.MaxValue;
            if (dominant)
            {
                foreach (StarSystem system in game.Systems.Where(s => s.Owner != Owner.Empire && !s.Destroyed))
                {
                    Systems.StoreControl(game, system, system.Control with { Owner = Owner.Alliance });
                }
            }

            game.Clock.Flush(game);
            // The Empire's troops show in the Alliance's views, as after an espionage at each system.
            foreach (StarSystem system in game.Systems.Where(s => s.Owner == Owner.Empire))
            {
                Knowledge.Update(game, system, 10, Owner.Alliance);
            }

            return game;
        }

        (List<KeyValuePair<StarSystem, int>> Targets, OpenSWRController Ai) Targets(
            GameState game, bool stepOn, StarSystem? held = null)
        {
            var ai = new OpenSWRController(Owner.Alliance)
            {
                Features = stepOn ? [OpenSWRController.V7.LeanGuard] : [],
            };
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            ai.SystemValues.RefreshValues(game);
            ai.Defences.RefreshIncoming(game, known);
            if (held is not null)
            {
                ai.Defences.Incomings[held] = new(held, [], 1, HeldTroops, 1, 2, Hold: true);
            }

            Assert.True(ai.Defences.CheapestTroopMaintenance(game) <= DefenceStep.LeanTroopMaintenance);
            return ([.. ai.Defences.GarrisonTargets(game, known).Targets], ai);
        }

        bool Clamped(OpenSWRController ai, KeyValuePair<StarSystem, int> target) =>
            target.Value > ai.Queries.Garrison(target.Key) + DefenceStep.LeanGuardExtra;

        GameState game = Game(dominant: true);
        (List<KeyValuePair<StarSystem, int>> full, OpenSWRController ai) = Targets(game, stepOn: false);
        (List<KeyValuePair<StarSystem, int>> lean, OpenSWRController leanAi) = Targets(game, stepOn: true);
        Assert.True(leanAi.Queries.Dominant(game));
        var headquarters = (StarSystem)game.Known.Headquarters!.Container!;
        output.WriteLine($"dominant: {full.Count} targets, {full.Count(t => Clamped(ai, t))} above the lean target, "
            + $"headquarters target {full.FirstOrDefault(t => t.Key == headquarters).Value}");
        Assert.Equal(full.Select(t => t.Key), lean.Select(t => t.Key));
        Assert.Contains(full, t => t.Key == headquarters && Clamped(ai, t));
        Assert.Contains(full, t => t.Key != headquarters && Clamped(ai, t));
        Assert.All(full.Zip(lean), pair => Assert.Equal(
            pair.First.Key == headquarters
                ? pair.First.Value
                : Math.Min(pair.First.Value, ai.Queries.Garrison(pair.First.Key) + DefenceStep.LeanGuardExtra),
            pair.Second.Value));

        // A held system with a force coming keeps the incoming troops + 1.
        StarSystem heldSystem = full.First(t => t.Key != headquarters && Clamped(ai, t)).Key;
        (List<KeyValuePair<StarSystem, int>> held, OpenSWRController _) = Targets(game, stepOn: true, heldSystem);
        Assert.Equal(new(heldSystem, HeldTroops + 1), held[0]);

        // Not dominant: the step changes nothing.
        GameState even = Game(dominant: false);
        (List<KeyValuePair<StarSystem, int>> evenFull, OpenSWRController evenAi) = Targets(even, stepOn: false);
        (List<KeyValuePair<StarSystem, int>> evenLean, OpenSWRController evenLeanAi) = Targets(even, stepOn: true);
        output.WriteLine($"not dominant: {evenFull.Count} targets, {evenFull.Count(t => Clamped(evenAi, t))} above "
            + "the lean target");
        Assert.False(evenLeanAi.Queries.Dominant(even));
        Assert.Contains(evenFull, t => Clamped(evenAi, t));
        Assert.Equal(evenFull, evenLean);
    }
}
