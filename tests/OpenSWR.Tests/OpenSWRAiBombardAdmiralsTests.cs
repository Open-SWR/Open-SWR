using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's bombard admirals: an Alliance-only experimental step.</summary>
public class OpenSWRAiBombardAdmiralsTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A dominant Alliance whose view shows Coruscant, a controller with or without the step, and the best free admiral
    /// candidate.
    /// </summary>
    static (GameState Game, OpenSWRController Ai, Character Pick) Setup(bool stepOn)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState side in game.Sides.Values)
        {
            side.Speed = 12;
        }

        game.BattleResults = _ => null;
        foreach (StarSystem system in game.Systems.Where(s => s.Owner != Owner.Empire && !s.Destroyed))
        {
            Systems.StoreControl(game, system, system.Control with { Owner = Owner.Alliance });
        }

        game.Clock.Step(game);
        Knowledge.Update(game, game.Known.Coruscant!, 10, Owner.Alliance);
        game.Clock.Flush(game);
        var ai = new OpenSWRController(Owner.Alliance)
        {
            Features = stepOn ? [OpenSWRController.V7.BombardAdmirals] : [],
            Recorder = new TestRecorder { IssueTrace = [] },
        };
        Character pick = game.Characters
            .Where(c => c.Definition.CanBeAdmiral != 0 && Family.Of(c.Type) >= Families.MinorCharacter
                && ai.Queries.Free(c, new Claims()))
            .OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key).First();
        return (game, ai, pick);
    }

    /// <summary>A group fleet with one bombarding Alliance capital ship at the system, heading for Coruscant.</summary>
    static Fleet GroupFleet(GameState game, OpenSWRController ai, StarSystem at)
    {
        uint bomber = game.Definitions.CapitalShips.Where(r => r.Alliance != 0 && r.Bombardment > 0)
            .OrderBy(r => r.MaintenanceCost).First().Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, at, completed: true);
        Objects.Create(game, bomber, Owner.Alliance, fleet, completed: true);
        game.Clock.Flush(game);
        ai.Swarm.AddSwarmGroup(game.Known.Coruscant!, at, fleet);
        return fleet;
    }

    /// <summary>
    /// The group fleet is in the system of the best free minor character that can be an admiral: with the step that
    /// character becomes the fleet's admiral at once; without the step no admiral is made.
    /// </summary>
    [GameFact]
    public void GroupFleetAtAShieldedTargetTakesAnAdmiral()
    {
        Character? Admiral(bool stepOn)
        {
            (GameState game, OpenSWRController ai, Character pick) = Setup(stepOn);
            var at = (StarSystem)Missions.Location(pick)!;
            Fleet fleet = GroupFleet(game, ai, at);
            var known = new OpenSWRController.Known(game, Owner.Alliance);
            Assert.True(ai.Queries.Dominant(game));
            Assert.True(ai.Doctrine.BombardNeed(game, known, game.Known.Coruscant!) > 1);
            Assert.True(Combat.FleetBombard(game, fleet) > 0);
            ai.Swarm.AssignAdmirals(game, known, new Claims(), [fleet]);
            foreach (Command command in ai.Recorded().IssueTrace!.Select(x => x.Command))
            {
                game.Clock.Submit(command);
            }

            for (int i = 0; i < 24 && !SwarmStep.HasAdmiral(fleet); i++)
            {
                game.Clock.Step(game);
            }

            Character? admiral = Combat.Commander(fleet, at, CommandKind.Admiral);
            output.WriteLine($"step {stepOn}: pick {pick.Key}, admiral {admiral?.Key}, "
                + $"posts {ai.Recorded().BombardAdmiralPosts}");
            Assert.Equal(stepOn ? 1 : 0, ai.Recorded().BombardAdmiralPosts);
            Assert.Equal(stepOn ? pick : null, admiral);
            return admiral;
        }

        Assert.Null(Admiral(stepOn: false));
        Assert.NotNull(Admiral(stepOn: true));
        Assert.False(new OpenSWRController(Owner.Empire) { Features = [OpenSWRController.V7.BombardAdmirals] }
            .On(OpenSWRController.V7.BombardAdmirals));
    }

    /// <summary>
    /// The group fleet is in another system: run each day after the generals, as in play, the candidate travels aboard,
    /// becomes the admiral on arrival and stays one; the fleet also gets its general and no admiral blocks it.
    /// </summary>
    [GameFact]
    public void AdmiralTravelsToAGroupFleetElsewhere()
    {
        (GameState game, OpenSWRController ai, Character pick) = Setup(stepOn: true);
        var from = (StarSystem)Missions.Location(pick)!;
        StarSystem at = game.Systems.Where(s => s.Owner == Owner.Alliance && s != from)
            .OrderBy(s => Orders.Distance(from, s)).ThenBy(s => s.Key).First();
        Fleet fleet = GroupFleet(game, ai, at);
        int submitted = 0;
        int day = -1;
        for (int i = 0; i < 24 * 60 && !(SwarmStep.HasAdmiral(fleet) && SwarmStep.HasGeneral(fleet)); i++)
        {
            if (game.Day != day)
            {
                day = game.Day;
                ai.DayDue();
                var claims = new Claims();
                ai.Swarm.AssignGenerals(game, claims, [fleet]);
                ai.Swarm.AssignAdmirals(game, new OpenSWRController.Known(game, Owner.Alliance), claims, [fleet]);
                List<(Command Command, OrderResult Result)> trace = ai.Recorded().IssueTrace!;
                foreach (Command command in trace.Skip(submitted).Where(x => x.Result.Success).Select(x => x.Command))
                {
                    game.Clock.Submit(command);
                }

                submitted = trace.Count;
            }

            game.Clock.Step(game);
        }

        Character? admiral = Combat.Commander(fleet, at, CommandKind.Admiral);
        Character? general = Combat.Commander(fleet, at, CommandKind.General);
        output.WriteLine($"day {game.Day}: pick {pick.Key}, admiral {admiral?.Key}, general {general?.Key}, "
            + $"posts {ai.Recorded().BombardAdmiralPosts}");
        Assert.NotNull(admiral);
        Assert.NotNull(general);
        Assert.Equal(1, ai.Recorded().BombardAdmiralPosts);
    }
}
