using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's covert push: an Alliance-only experimental step.</summary>
public class OpenSWRAiCovertPushTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// With the step the Alliance's sabotage and incite gate is lower; without it the gate is unchanged. The Empire
    /// is unchanged, the other gated kinds keep their gate, and ungated kinds stay ungated.
    /// </summary>
    [GameFact]
    public void AllianceLowersTheCovertGate()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        StarSystem target = game.Systems.First(s => s.Owner == Owner.Empire);
        double Gate(Owner side, bool stepOn, MissionKind kind)
        {
            var ai = new OpenSWRController(side)
            {
                Features = stepOn ? [OpenSWRController.V7.CovertPush] : [],
            };
            return OpenSWRController.MinSuccess(kind, target, ai.On(OpenSWRController.V7.CovertPush));
        }

        Assert.Equal(OpenSWRController.MinCovertSuccess, Gate(Owner.Alliance, false, MissionKind.Sabotage));
        Assert.Equal(OpenSWRController.MinCovertPushSuccess, Gate(Owner.Alliance, true, MissionKind.Sabotage));
        Assert.Equal(OpenSWRController.MinCovertPushSuccess, Gate(Owner.Alliance, true, MissionKind.InciteUprising));
        Assert.True(OpenSWRController.MinCovertPushSuccess < OpenSWRController.MinCovertSuccess);
        Assert.Equal(OpenSWRController.MinCovertSuccess, Gate(Owner.Alliance, true, MissionKind.Assassination));
        Assert.Equal(0, Gate(Owner.Alliance, true, MissionKind.Espionage));
        Assert.Equal(Gate(Owner.Empire, false, MissionKind.Sabotage), Gate(Owner.Empire, true, MissionKind.Sabotage));
    }
}
