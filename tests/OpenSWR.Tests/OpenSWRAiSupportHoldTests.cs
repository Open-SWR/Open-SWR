using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's support hold: an Alliance-only experimental step.</summary>
public class OpenSWRAiSupportHoldTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    /// <summary>
    /// A new game where one Alliance system with Alliance troops drops just below the control share, and the mission
    /// orders of one decision of a controller for <paramref name="side"/> with or without the step.
    /// </summary>
    List<string> Orders(Owner side, bool stepOn, out uint fragileRef, out int sent)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        var ai = new OpenSWRController(side)
        {
            Recorder = new TestRecorder { IssueTrace = [] },
            Features = stepOn ? [OpenSWRController.V7.SupportHold] : [],
        };
        game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.BattleResults = _ => null;
        game.Clock.Step(game);
        StarSystem fragile = game.Systems
            .Where(s => s.Owner == Owner.Alliance && s.Populated
                && s.Contents.Any(t => Family.IsTroop(t.Type) && t.Owner == Owner.Alliance && t.Usable)
                && !s.Contents.OfType<Fleet>().Any(f => f.Owner == Owner.Empire && f.Usable))
            .OrderBy(s => s.Key)
            .First();
        fragile.Support = game.Rules.SupportControlShare - 1;
        Knowledge.Update(game, fragile, 10, Owner.Alliance);
        game.Clock.Flush(game);
        fragileRef = fragile.Ref;
        output.WriteLine($"control share {game.Rules.SupportControlShare}, fragile system {fragile.Ref}");
        var known = new OpenSWRController.Known(game, side);
        ai.CharacterMissions.Assign(game, known, ai.Queries.Sectors(game), new Claims());
        sent = ai.Recorded().SupportHoldSent;
        return [.. ai.Recorded().IssueTrace!.Where(x => x.Result.Success)
            .Select(x => $"{x.Command.Type} {string.Join("+", x.Command.Targets.Select(t => t.Item1.Ref))} at {x.Command.ArgRef?.Ref} {string.Join(",", x.Command.Fields)}")];
    }

    /// <summary>
    /// The support hold acts only for the Alliance: an Empire controller with the step on orders exactly what it orders
    /// without it, while the Alliance controller sends a diplomat other than Luke or Mon Mothma to the fragile system.
    /// </summary>
    [GameFact]
    public void FragileSystemGetsANonLeaderDiplomatForTheAllianceOnly()
    {
        Assert.Equal(Orders(Owner.Empire, false, out _, out _), Orders(Owner.Empire, true, out _, out _));
        List<string> with = Orders(Owner.Alliance, true, out uint fragile, out int sent);
        output.WriteLine(string.Join("\n", with));
        string? order = with.FirstOrDefault(o => o.Contains($" at {fragile} ", StringComparison.Ordinal));
        Assert.NotNull(order);
        Assert.DoesNotContain($" {Refs.Luke} ", order, StringComparison.Ordinal);
        Assert.DoesNotContain($" {Refs.Mothma} ", order, StringComparison.Ordinal);
        Assert.Equal(1, sent);
    }

    /// <summary>
    /// The support hold margin: an own populated system between the safe share and the release share keeps two
    /// troops with the flag on and one without; at the release share it keeps one.
    /// </summary>
    [GameFact]
    public void MarginSystemKeepsTwoTroops()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), Definitions);
        StarSystem system = game.Systems.Where(s => s.Owner == Owner.Alliance && s.Populated).OrderBy(s => s.Key).First();
        int Garrison(bool on, int share)
        {
            system.Support = share;
            var ai = new OpenSWRController(Owner.Alliance)
            {
                Features = on ? [OpenSWRController.V7.SupportHoldMargin] : [],
            };
            return ai.Queries.Garrison(system);
        }

        Assert.Equal(2, Garrison(true, AiQueries.SafeShare + 5));
        Assert.Equal(1, Garrison(false, AiQueries.SafeShare + 5));
        Assert.Equal(1, Garrison(true, MissionStep.ReleaseShare));
    }
}
