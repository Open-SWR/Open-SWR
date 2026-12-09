using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent play for the victory condition: Mon Mothma's abduction and the HQ siege.</summary>
public class OpenSWRAiObjectivesTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game(Owner side)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    static StarSystem HqSystem(GameState game) =>
        game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters and < Families.IonCannon)
            .MinBy(o => o.Key)!.System!;

    /// <summary>
    /// A found Mon Mothma (the HQ system seen by espionage) gets an abduction before any diplomacy mission of the
    /// decision (gate 0).
    /// </summary>
    [GameFact]
    public void FoundMothmaAbductedBeforeDiplomacy()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        StarSystem hq = HqSystem(game);
        Knowledge.Update(game, hq, KnowledgeMode.Everything, Owner.Empire);
        game.Clock.Flush(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        Character mothma = game.Known.Mothma!;
        Assert.Same(hq, Knowledge.Location(game, mothma, Owner.Empire));
        // The hunt gate is not under test here; only the order is.
        ai.HuntGate = 0;
        ai.CharacterMissions.Assign(game, k, ai.Queries.Sectors(game), new Claims());
        var missions = ai.Recorded()
            .IssueTrace!.Where(x => x.Result.Success && x.Command.Type == CommandType.CreateMission)
            .Select(x => x.Command).ToList();
        output.WriteLine(string.Join(", ", missions.Select(c => $"{c.Fields[2]} → {c.ArgRef!.Ref}")));
        int abduction = missions.FindIndex(c => Family.Of(c.Fields[2]) == (uint)MissionKind.Abduction
            && c.ArgRef == mothma);
        int diplomacy = missions.FindIndex(c => Family.Of(c.Fields[2]) == (uint)MissionKind.Diplomacy);
        Assert.True(abduction >= 0);
        Assert.True(diplomacy < 0 || abduction < diplomacy);
    }

    /// <summary>
    /// Siege: with the HQ system known and one swarm group on it, a second fleet in reach takes it too
    /// (one-group-per-target exception).
    /// </summary>
    [GameFact]
    public void SiegeOpensHqToTwoGroups()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        StarSystem hq = HqSystem(game);
        Knowledge.Update(game, hq, KnowledgeMode.Everything, Owner.Empire);
        StarSystem from = game.Systems.Where(s => s != hq).OrderBy(s => Orders.Distance(s, hq)).ThenBy(s => s.Key)
            .First();
        var f1 = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, from, completed: true);
        game.Clock.Flush(game);
        Assert.Same(hq, ai.Swarm.UpdateSiegeTarget(game));
        ai.Swarm.AddSwarmGroup(hq, from, f1);
        // A second group at the same place gets the HQ system as well.
        Assert.Same(hq, ai.Swarm.SiegeTargetFor(game, from));
        // What removes the HQ: its SD sides decide whether a system capture keeps it or destroys it.
        FacilityRecord record = Definitions.Facilities.First(r
            => r.Common.Ref == game.Created.Where(o => Family.Of(o.Type) is >= Families.Headquarters
            and < Families.IonCannon).MinBy(o => o.Key)!.Type);
        output.WriteLine($"HQ {Family.Of(record.Common.Ref)}:{SdRef.IndexOf(record.Common.Ref)}: Alliance {record.Alliance}, Empire {record.Empire}");
    }

    /// <summary>The siege takes the known HQ system as the target for the Empire side only.</summary>
    [GameFact]
    public void SiegeActsForTheEmpireOnly()
    {
        (GameState game, OpenSWRController? ai) = Game(Owner.Empire);
        StarSystem hq = HqSystem(game);
        Knowledge.Update(game, hq, KnowledgeMode.Everything, Owner.Empire);
        StarSystem from = game.Systems.Where(s => s != hq).OrderBy(s => Orders.Distance(s, hq)).ThenBy(s => s.Key)
            .First();
        game.Clock.Flush(game);
        Assert.Same(hq, ai.Swarm.SiegeTargetFor(game, from));
        Assert.Null(new OpenSWRController(Owner.Alliance).Swarm.SiegeTargetFor(game, from));
    }
}
