using AssaultThreat = OpenSWR.Sim.Ai.AssaultSightings.AssaultThreat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Defence generals (Alliance): a defending troop's duel subtracts the system general's leadership, so an own system
/// facing a known enemy troop fleet gets a general before the landing.
/// </summary>
internal sealed partial class DefenceStep
{
    /// <summary>The enhanced leadership a defence general needs at least.</summary>
    public const int DefenceGeneralLeadership = 60;

    /// <summary>
    /// Per threatened own system with own usable troops, not evacuated this decision and without a general, at most one
    /// general: a candidate standing in the system is made general, else the nearest candidate that arrives before the
    /// landing moves there (made general at a later decision). The general of a threatened system is kept from the
    /// later steps; once the threat is over it is free for missions again. HQ system first, then by value.
    /// </summary>
    internal void PostDefenceGenerals(GameState game, List<AssaultThreat> threats, Claims used)
    {
        ai.IdleGenerals.Prune(game);
        var targets = new List<AssaultThreat>();
        foreach (AssaultThreat threat in threats)
        {
            StarSystem system = threat.System;
            if (Combat.Commander(null, system, CommandKind.General) is { } general)
            {
                used.Claim(general);
                continue;
            }

            bool evacuated = Incomings.TryGetValue(system, out Incoming? incoming) && !incoming.Hold;
            // A candidate already on its way there is the system's coming general.
            bool coming = system.Contents.OfType<Character>().Any(c => c.Owner == ai.Side && c.Enroute
                && DefenceGeneralSkills(game, c));
            if (!evacuated && !coming && system.Contents.Any(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable
                && !t.Enroute))
            {
                targets.Add(threat);
            }
        }

        foreach (AssaultThreat threat in targets
            .OrderByDescending(t => t.System == game.HeadquartersSystem)
            .ThenByDescending(t => ai.SystemValues.Values.GetValueOrDefault(t.System.Ref))
            .ThenBy(t => t.System.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            StarSystem system = threat.System;
            // Free admits a general only when posted by this step or the idle generals, so one can serve again.
            var candidates = game.Characters.Where(c => ai.Queries.Free(c, used) && DefenceGeneralSkills(game, c))
                .ToList();
            Character? ready = candidates.Where(c => c.Container == system)
                .OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership)).ThenBy(c => c.Key)
                .FirstOrDefault();
            if (ready is not null)
            {
                if (ai.Desk.Issue(
                    game,
                    new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(ready, GroupMode.Object)] },
                    used))
                {
                    ai.IdleGenerals.Adopt(ready);
                    if (ai.Recorder is not null)
                    {
                        ai.Recorder.DefenceGeneralPosts++;
                    }
                }

                continue;
            }

            Character? pick = candidates
                .Select(c => (c, days: Orders.TravelDays(
                    game, (StarSystem)Missions.Location(c)!, system, OpenSWRController.ReachSpeed)))
                .Where(x => x.days <= threat.LandingDays)
                .OrderBy(x => x.days).ThenBy(x => x.c.Key)
                .Select(x => x.c).FirstOrDefault();
            if (pick is not null && ai.Desk.Issue(game, OrderDesk.Move(ai.Side, pick, system), used)
                && ai.Recorder is not null)
            {
                ai.Recorder.DefenceGeneralMoves++;
            }
        }
    }

    /// <summary>
    /// An own character fit to be a defence general: can be a general, not Luke or Mon Mothma, enhanced leadership at
    /// least <see cref="DefenceGeneralLeadership"/>.
    /// </summary>
    internal static bool DefenceGeneralSkills(GameState game, Character character)
    {
        if (character.Definition.CanBeGeneral == 0 || character.Ref is Refs.Luke or Refs.Mothma)
        {
            return false;
        }

        return Missions.Enhanced(game, character, SkillIndex.Leadership) >= DefenceGeneralLeadership;
    }
}
