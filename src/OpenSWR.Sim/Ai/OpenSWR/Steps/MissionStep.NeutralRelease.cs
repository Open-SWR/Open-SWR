using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Neutral release (Alliance): a diplomacy on an own system stops at the release share while a core neutral is still
/// there to win, as the Empire side's early release does, so the diplomat is free for the race.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>
    /// Neutral release: the mission may be recalled. Its team has neither Luke nor Mon Mothma, its system is not the HQ
    /// system, and the side's view shows a populated core neutral with no own mission where the team's best attempt
    /// chance is at least <see cref="MinChance"/>. The core race is what the freed diplomat is for, so once no such
    /// neutral is left the own systems go on to full support.
    /// </summary>
    bool NeutralReleaseAllowed(
        GameState game,
        Known known,
        Mission mission,
        StarSystem system,
        List<Mission> running)
    {
        if (system == game.HeadquartersSystem || mission.Team.Any(a => a.Ref is Refs.Luke or Refs.Mothma))
        {
            return false;
        }

        return game.Systems.Any(s => s.Sector.IsCore
            && Knowledge.See(game, s, ai.Side) is { Owner: Owner.Neutral, Populated: true, Destroyed: false }
            && running.All(m => m.Objective != s)
            && mission.Team.Any(a => Chance(game, known, MissionKind.Diplomacy, a, s) >= MinChance));
    }
}
