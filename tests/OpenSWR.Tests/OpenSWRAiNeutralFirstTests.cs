using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's neutral first diplomacy: an Alliance-only experimental step.</summary>
public class OpenSWRAiNeutralFirstTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// The successful mission orders of one decision on day 1 of a new game, by a controller for
    /// <paramref name="side"/> with or without the step: (character, target system, mission kind). The system
    /// <paramref name="lowered"/>, when given, drops to just below the safe share first.
    /// </summary>
    List<(uint Character, StarSystem Target, MissionKind Kind)> Orders(
        Owner side, bool stepOn, out GameState game, out OpenSWRController ai, out OpenSWRController.Known known,
        uint? lowered = null)
    {
        game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = stepOn ? [OpenSWRController.V7.NeutralFirst] : [],
        };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        if (game.Systems.FirstOrDefault(s => s.Ref == lowered) is { } system)
        {
            system.Support = AiQueries.SafeShare - 1;
            Knowledge.Update(game, system, 10, Owner.Alliance);
            game.Clock.Flush(game);
        }

        known = new OpenSWRController.Known(game, side);
        ai.CharacterMissions.Assign(game, known, ai.Queries.Sectors(game), new Claims());
        GameState g = game;
        var kinds = Enum.GetValues<MissionKind>()
            .Select(k => (Kind: k, Type: OpenSWRController.TypeOf(g, k)))
            .Where(x => x.Type is not null)
            .GroupBy(x => x.Type!.Common.Ref)
            .ToDictionary(x => x.Key, x => x.First().Kind);
        return [.. ai.Recorded().IssueTrace!
            .Where(x => x.Result.Success && x.Command.Type == CommandType.CreateMission
                && x.Command.ArgRef is StarSystem)
            .Select(x => (x.Command.Targets[0].Target.Ref, (StarSystem)x.Command.ArgRef!, kinds[(uint)x.Command.Fields[2]]))];
    }

    /// <summary>
    /// The step acts only for the Alliance; with it the Alliance sends diplomacy only to neutral or at-risk own systems,
    /// and a character other than Mon Mothma that recruited without it goes on diplomacy at a neutral.
    /// </summary>
    [GameFact]
    public void DiplomatsGoToNeutralsBeforeRecruitment()
    {
        Assert.Equal(
            Orders(Owner.Empire, false, out _, out _, out _).Select(o => (o.Character, o.Target.Ref, o.Kind)),
            Orders(Owner.Empire, true, out _, out _, out _).Select(o => (o.Character, o.Target.Ref, o.Kind)));
        List<(uint Character, StarSystem Target, MissionKind Kind)> without = Orders(Owner.Alliance, false, out _, out _, out _);
        List<(uint Character, StarSystem Target, MissionKind Kind)> with = Orders(Owner.Alliance, true, out GameState game, out OpenSWRController ai,
            out OpenSWRController.Known known);
        output.WriteLine("without: " + string.Join("; ", without.Select(o => $"{o.Character} {o.Kind} {o.Target.Ref} {o.Target.Owner}")));
        output.WriteLine("with: " + string.Join("; ", with.Select(o => $"{o.Character} {o.Kind} {o.Target.Ref} {o.Target.Owner}")));
        Assert.All(with.Where(o => o.Kind == MissionKind.Diplomacy), o => Assert.True(o.Target.Owner == Owner.Neutral
            || ai.CharacterMissions.OwnAtRisk(game, known, o.Target)));
        Assert.Contains(with, o => o.Kind == MissionKind.Diplomacy && o.Target.Owner == Owner.Neutral
            && o.Character != Refs.Mothma
            && without.Any(w => w.Character == o.Character && w.Kind == MissionKind.Recruitment));

        // An own system just below the safe share and not at risk gets diplomacy without the step only.
        uint lowered = game.Systems.Where(s => s.Owner == Owner.Alliance && s.Populated && !s.Uprising
            && s.SupportFor(Owner.Alliance) >= AiQueries.SafeShare).OrderBy(s => s.Key).First().Ref;
        List<(uint Character, StarSystem Target, MissionKind Kind)> lowWith = Orders(Owner.Alliance, true,
            out game, out ai, out known, lowered);
        StarSystem low = game.Systems.Single(s => s.Ref == lowered);
        Assert.False(ai.CharacterMissions.OwnAtRisk(game, known, low));
        Assert.DoesNotContain(lowWith, o => o.Target == low && o.Kind == MissionKind.Diplomacy);
        Assert.Contains(Orders(Owner.Alliance, false, out _, out _, out _, lowered),
            o => o.Target.Ref == lowered && o.Kind == MissionKind.Diplomacy);
    }
}
