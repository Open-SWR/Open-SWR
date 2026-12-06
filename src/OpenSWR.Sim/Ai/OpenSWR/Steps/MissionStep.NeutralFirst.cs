using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Neutral first (Alliance): the diplomats go to the populated neutral systems before recruitment and before the own
/// systems, the strongest diplomats to the neutral where their chance is best; own systems get diplomacy only when at
/// risk, and diplomats left idle take the frontier neutrals at a lower chance gate.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>Neutral first: a free character with at least this enhanced diplomacy picks its best neutral.</summary>
    public const int StrongDiplomacy = 50;

    /// <summary>
    /// Neutral first: diplomacy by an idle diplomat at a frontier neutral starts at this chance (%) or more.
    /// </summary>
    public const int IdleChance = MinChance - 10;

    /// <summary>The Send call in progress is the idle diplomats' pass, at the lower chance gate.</summary>
    bool _idleGate;

    /// <summary>
    /// Neutral first: while the best free diplomat has at least <see cref="StrongDiplomacy"/>, the untargeted neutral
    /// where his chance is highest (at least <see cref="MinChance"/>; ties keep the order of the list) gets a diplomacy.
    /// A neutral the send fails at is left to the later passes.
    /// </summary>
    void StrongDiplomatsFirst(
        GameState game,
        Known known,
        List<StarSystem> neutrals,
        ISet<GameObject?> targeted,
        List<Character> free,
        Func<StarSystem, bool> send)
    {
        var failed = new HashSet<StarSystem>();
        while (ai.Desk.Room
            && free.OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Diplomacy)).ThenBy(c => c.Key)
                .FirstOrDefault() is { } top
            && Missions.Enhanced(game, top, SkillIndex.Diplomacy) >= StrongDiplomacy)
        {
            StarSystem? best = neutrals.Where(s => !targeted.Contains(s) && !failed.Contains(s))
                .Select(s => (System: s, Chance: Chance(game, known, MissionKind.Diplomacy, top, s)))
                .Where(x => x.Chance >= MinChance)
                .OrderByDescending(x => x.Chance)
                .Select(x => x.System)
                .FirstOrDefault();
            if (best is null)
            {
                return;
            }

            if (!send(best))
            {
                failed.Add(best);
            }
        }
    }

    /// <summary>
    /// Neutral first: an own system below the safe share that is at risk: in uprising or with a known enemy fleet
    /// within reach. The garrison keeps exactly the requirement below the safe share, so a troop count test would
    /// pass nearly every such system.
    /// </summary>
    internal bool OwnAtRisk(GameState game, Known known, StarSystem system) =>
        system.SupportFor(ai.Side) < AiQueries.SafeShare
        && (system.Uprising
            || game.Systems.Any(s => known.Fleets(s, ai.Enemy).Count > 0
                && Orders.TravelDays(game, s, system, ReachSpeed) <= ReachDays));
}
