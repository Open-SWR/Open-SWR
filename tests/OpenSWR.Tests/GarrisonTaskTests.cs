using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>Garrison task balance.</summary>
public class GarrisonTaskTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The balance is the task fleet's strength (0 without a fleet) less the best buildable armed ship's score, that
    /// score doubled in headquarters mode.
    /// </summary>
    [GameFact]
    public void BalanceIsFleetStrengthLessTheBestArmedShip()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);
        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>()).First();
        int Balance(bool headquarters, bool withFleet)
        {
            var m = new WorldModel(Owner.Empire) { BestArmedFirepower = 300, HeadquartersMode = headquarters };
            var task = new GarrisonTask(1)
            {
                State = (int)GarrisonTaskState.Balance,
                Fleet = withFleet ? new AiFleet(fleet) { FirepowerAllFighters = 1000 } : null,
            };
            task.Produce(m, Owner.Empire);
            return task.Balance;
        }

        Assert.Equal(700, Balance(false, true));
        Assert.Equal(400, Balance(true, true));
        Assert.Equal(-300, Balance(false, false));
        Assert.Equal(-600, Balance(true, false));
    }
}
