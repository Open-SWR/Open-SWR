namespace OpenSWR.Sim.Ai;

/// <summary>
/// A system's view is fresh when the side's view was updated within <see cref="FreshDays"/> (
/// <see cref="Knowledge.UpdatedDay"/>;
/// live = today); the systems in reach whose view is older than <see cref="CoverDays"/> are the intel targets. Views
/// only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// The most days a fresh view is old, and the view age that makes a system in reach an intel target.
    /// </summary>
    public const int FreshDays = 30, CoverDays = 60;

    /// <summary>Days since the side's view of the system was last updated (never: the day itself).</summary>
    internal int ViewAge(GameState game, StarSystem system) => game.Day - Knowledge.UpdatedDay(game, system, Side);

    /// <summary>
    /// The side's view of the system was never refreshed after game setup: not live, and its frozen view never written
    /// or written
    /// only on day 1 (the setup refresh). Its contents are unknown, so it is never fresh (GitHub issue 1: early attacks
    /// at
    /// unscouted systems counted as fresh for the first <see cref="FreshDays"/>).
    /// </summary>
    internal bool Unscouted(GameState game, StarSystem system) =>
        !Knowledge.IsLive(system, Side) && Knowledge.UpdatedDay(game, system, Side) <= 1;

    /// <summary>
    /// The side's view of the system is fresh: updated within <see cref="FreshDays"/> and not unscouted.
    /// </summary>
    internal bool Fresh(GameState game, StarSystem system) =>
        ViewAge(game, system) <= FreshDays && !Unscouted(game, system);

    /// <summary>
    /// One openswr decision against a system and the side's view age there (measurement; aimatch only).
    /// </summary>
    public sealed record IntelDecision(int Day, string Decision, int Age);

    /// <summary>
    /// Measurement (aimatch only): records a decision against a system with the side's view age there.
    /// </summary>
    internal void RecordAge(GameState game, string decision, StarSystem? system)
    {
        if (Recorder?.IntelAges is { } ages && system is not null)
        {
            ages.Add(new(game.Day, decision, ViewAge(game, system)));
        }
    }

    /// <summary>
    /// Measurement (aimatch): the side's known enemy systems in reach and how many of them have a fresh view.
    /// </summary>
    public static (int Fresh, int Total) FreshShare(GameState game, Owner side)
    {
        var controller = new OpenSWRController(side);
        List<StarSystem> reach = controller.CharacterMissions.IntelReach(game, controller.Queries.Sectors(game));
        return (reach.Count(s => controller.Fresh(game, s)), reach.Count);
    }
}
