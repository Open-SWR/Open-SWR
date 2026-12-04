using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>The computer opponent's neutral release: an Alliance-only experimental step.</summary>
public class OpenSWRAiNeutralReleaseTests(ITestOutputHelper output)
{
    /// <summary>
    /// One Alliance mission decision with a diplomacy between attempts on an own system at own share 75 (the HQ
    /// system or another one), by the best other diplomat or by Mon Mothma; the side's view shows every core system
    /// Empire-held except, when asked, one core neutral at share 50. True when the mission was recalled.
    /// </summary>
    bool Recalled(bool on, bool coreNeutral, bool mothma, bool atHq, out int releases)
    {
        const Owner side = Owner.Alliance;
        (GameState game, OpenSWRController ai) = OpenSWRAiTests.AllianceGame(side);
        ai.Features = on ? [OpenSWRController.V7.NeutralRelease] : [];
        game.Clock.Step(game);
        StarSystem own = atHq
            ? game.HeadquartersSystem!
            : game.Systems.Where(s => s.Owner == side && s.Populated && s != game.HeadquartersSystem)
                .OrderBy(s => s.Key).First();
        Assert.Equal(side, own.Owner);
        own.Support = 75;
        Character diplomat = mothma
            ? game.Characters.First(c => c.Ref == Refs.Mothma)
            : game.Characters.Where(c => c.Owner == side && c.Existing && c.Ref is not (Refs.Luke or Refs.Mothma))
                .OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Diplomacy))
                .ThenBy(c => c.Key)
                .First();
        Mission mission = Missions.Create(game, Refs.DiplomacyMission, side, own, [diplomat], [], 0, mandatory: false);
        // Between attempts: the only phase in which a recall is accepted.
        mission.Phase = 8;
        foreach (StarSystem s in game.Systems.Where(s => s.Sector.IsCore && s.Owner != side))
        {
            OpenSWRAiTests.View(game, s, side, Owner.Empire, 0);
        }

        if (coreNeutral)
        {
            StarSystem core = game.Systems.Where(s => s.Sector.IsCore && s.Owner == Owner.Neutral && s.Populated)
                .OrderBy(s => s.Key).First();
            OpenSWRAiTests.View(game, core, side, Owner.Neutral, 50);
            int chance = ai.CharacterMissions.Chance(
                game, new OpenSWRController.Known(game, side), MissionKind.Diplomacy, diplomat, core);
            output.WriteLine($"core neutral {core.Ref}, chance {chance}");
            Assert.True(chance >= MissionStep.MinChance);
        }

        ai.DayDue();
        int from = ai.Recorded().IssueTrace!.Count;
        ai.CharacterMissions.Assign(
            game, new OpenSWRController.Known(game, side), ai.Queries.Sectors(game), new Claims());
        releases = ai.Recorded().NeutralReleases;
        return ai.Recorded().IssueTrace!.Skip(from).Any(t => t.Result.Success
            && t.Command.Type == CommandType.MissionOrder
            && t.Command.Targets[0].Target == mission);
    }

    /// <summary>
    /// A diplomacy on an own system at own share 75 is recalled only with the flag, only while the view shows a core
    /// neutral the diplomat can still win, never for Mon Mothma and never on the HQ system.
    /// </summary>
    [GameFact]
    public void DiplomatReleasedWhileACoreNeutralIsWinnable()
    {
        Assert.False(Recalled(on: false, coreNeutral: true, mothma: false, atHq: false, out _));
        Assert.True(Recalled(on: true, coreNeutral: true, mothma: false, atHq: false, out int releases));
        Assert.Equal(1, releases);
        Assert.False(Recalled(on: true, coreNeutral: false, mothma: false, atHq: false, out _));
        Assert.False(Recalled(on: true, coreNeutral: true, mothma: true, atHq: false, out _));
        Assert.False(Recalled(on: true, coreNeutral: true, mothma: false, atHq: true, out _));
    }
}
