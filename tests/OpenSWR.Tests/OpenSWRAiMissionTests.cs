using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Mission choice: groups, fleets, scouting, diplomacy, covert operations and troops.</summary>
public class OpenSWRAiMissionTests(ITestOutputHelper output) : OpenSWRAiTests(output)
{
    /// <summary>
    /// Group launch with one fleet that cannot move (Enroute): the group order is refused under its own key, the lead
    /// fleet's own move stays allowed, the invalid fleet gets no move, and the remaining fleets go together or not at
    /// all.
    /// </summary>
    [GameFact]
    public void GroupLaunchFallbackLeavesNoFleetStranded()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        game.Clock.Step(game);
        var fleets = game.Systems.SelectMany(x => x.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Empire && f.Usable && !f.Enroute
                && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).OrderBy(f => f.Key).ToList();
        Assert.True(fleets.Count >= 3, $"{fleets.Count} fleets");
        StarSystem target = game.Systems.First(x => x.Owner == Owner.Alliance);
        Fleet bad = fleets[^1];
        bad.Enroute = true;
        int before = ai.Outbox.Count;
        // A fresh budget: the day's decision has used some of it.
        ai.DayDue();
        // Value per fleet 1, defence 0: the group is strong enough whenever a troop is aboard (both outcomes are
        // checked below).
        bool launched = ai.Attacks.Launch(game, fleets, target, 0, _ => 1, new Claims());
        var issued = ai.Outbox.Skip(before).ToList();
        output.WriteLine($"launched {launched}, issued {issued.Count}, carrying {fleets.Count(f => f.Contents.Any(x => x.Contents.Any(y => Family.IsTroop(y.Type))))}");
        Assert.True(
            ai.Desk.Refused(new Command(CommandType.Move, Owner.Empire)
            {
                Targets = [.. fleets.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = target
            })
            || !launched, "the group order is refused (Enroute fleet) or nothing launched");
        Assert.DoesNotContain(issued, c => c.Targets.Count > 1);
        Assert.DoesNotContain(issued, c => c.Targets.Any(t => t.Target == bad));
        Assert.False(ai.Desk.Refused(
            new Command(CommandType.Move, Owner.Empire) { Targets = [(fleets[0], 0)], ArgRef = target }));
        if (launched)
        {
            Assert.Equal(fleets.Take(fleets.Count - 1).Select(f => f.Ref), issued.Select(c => c.Targets[0].Target.Ref));
        }
        else
        {
            Assert.Empty(issued);
        }
    }

    /// <summary>A fleet holding a threatened own system is not sent to help another threatened system.</summary>
    [GameFact]
    public void DefenceKeepsAHoldingFleet()
    {
        // Large galaxy: enough fleets.
        GameState game = Sim.NewGame.Create(new GameSettings(Owner.Alliance, 3, 0, 0, 532947196), Definitions);
        var ai = new OpenSWRController(Owner.Empire);
        game.Controllers[Owner.Empire] = ai;
        var k = new OpenSWRController.Known(game, Owner.Empire);
        static IEnumerable<Fleet> Of(GameState g, Owner o) => g.Systems.SelectMany(x => x.Contents.OfType<Fleet>())
            .Where(f => f.Owner == o && f.Usable && !f.Enroute
                && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing));
        Fleet holder = Of(game, Owner.Empire).OrderByDescending(f => k.Strength(f, Owner.Empire)).First();
        // The enemy fleets' real values (their own side's view): picked by the test only.
        var ka = new OpenSWRController.Known(game, Owner.Alliance);
        var enemies = Of(game, Owner.Alliance)
            .Where(f => ka.Strength(f, Owner.Alliance) > 0
            && ka.Strength(f, Owner.Alliance) <= k.Strength(holder, Owner.Empire))
            .OrderBy(f => f.Key).Take(2).ToList();
        Assert.Equal(2, enemies.Count);
        var own = game.Systems.Where(x => x.Owner == Owner.Empire && !Of(game, Owner.Empire).Any(f => f.Container == x)
            && !Of(game, Owner.Alliance).Any(f => f.Container == x)).OrderBy(x => x.Key).Take(2).ToList();
        Assert.Equal(2, own.Count);
        Objects.SetParent(game, holder, own[0]);
        // Weaker than the holder: own[0] holds.
        Objects.SetParent(game, enemies[0], own[0]);
        // own[1] has no fleet: the holder alone would win there.
        Objects.SetParent(game, enemies[1], own[1]);
        foreach (StarSystem x in own)
        {
            // ObservedBy of the own systems (owner bit): the enemy fleets there turn live.
            Knowledge.RecomputeSystem(game, x);
        }

        k = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Contains(enemies[0], k.Fleets(own[0], Owner.Alliance));
        Assert.Contains(enemies[1], k.Fleets(own[1], Owner.Alliance));
        int before = ai.Outbox.Count;
        // Every other own fleet busy: the holder is the only fleet that could help own[1].
        var busy = new Claims();
        foreach (Fleet f in Of(game, Owner.Empire).Where(f => f != holder))
        {
            busy.Claim(f);
        }

        List<StarSystem> threatened = ai.Defences.CoverThreatened(game, k, busy);
        Assert.Contains(own[0], threatened);
        Assert.DoesNotContain(ai.Outbox.Skip(before), c => c.Targets.Any(t => t.Target == holder));
    }

    /// <summary>
    /// Scouting goes out by ring within each decision; never more than 2 character scouts at a time; no rescouting
    /// within ScoutAgainDays of a sighting.
    /// </summary>
    [GameFact]
    public void ScoutsByRingAndAtMostTwo()
    {
        var seen = new Dictionary<Mission, (StarSystem Target, int Day)>();
        List<(int Day, OpenSWRController.SectorMap Map, List<Command> Missions,
            int Scouting)> days = MissionDays(874334749, 60, seen);
        // Version 7: espionage on own systems is the watch, not scouting by ring.
        var scouts = days.SelectMany(d => d.Missions.Where(c => Kind(c) is MissionKind.Espionage
            or MissionKind.Reconnaissance
            && ((StarSystem)c.ArgRef!).Owner != Owner.Empire)
            .Select(c => (d.Day, d.Map, Target: (StarSystem)c.ArgRef!))).ToList();
        foreach ((int day, OpenSWRController.SectorMap map, StarSystem? target) in scouts)
        {
            output.WriteLine($"day {day}: scout {Family.Of(target.Ref)}:{SdRef.IndexOf(target.Ref)} ring {map.RingOf(target)} (home {map.Home?.Ref})");
        }

        Assert.NotEmpty(scouts);
        Assert.All(scouts.Zip(scouts.Skip(1)).Where(p => p.First.Day == p.Second.Day),
            p => Assert.True(p.First.Map.RingOf(p.First.Target) <= p.Second.Map.RingOf(p.Second.Target)));
        Assert.All(days, d => Assert.InRange(d.Scouting, 0, MissionStep.MaxScouts));
        Assert.All(days,
            d => Assert.InRange(d.Missions.Count(c => Kind(c) is MissionKind.Espionage or MissionKind.Reconnaissance
            && c.Targets[0].Target is Character), 0, MissionStep.MaxScouts));
        // A successful scouting counts as a sighting: no system is scouted again within ScoutAgainDays of it (a failed
        // one, as 90000104's day-1 espionage since the issue-1 fix, is no sighting).
        foreach ((int day, OpenSWRController.SectorMap _, StarSystem? target) in scouts)
        {
            foreach (int success in seen.Values.Where(e => e.Target == target && e.Day <= day).Select(e => e.Day))
            {
                Assert.True(day - success >= MissionStep.ScoutAgainDays,
                    $"{Family.Of(target.Ref)}:{SdRef.IndexOf(target.Ref)} seen on day {success}, scouted again on day {day}");
            }
        }

        Assert.NotEmpty(seen);
    }

    /// <summary>
    /// Diplomacy order within one decision, on a constructed knowledge state: the home sector (and, version 6, own
    /// systems below the safe share in any sector) first, then neutral systems in the power base outside it, then the
    /// frontier. The views make sector P a power-base sector (two systems seen as own) with one neutral system, and
    /// show one neutral system in a frontier sector F; the home sector's targets are left as they are. The other known
    /// neutral systems come after the frontier.
    /// </summary>
    [GameFact]
    public void DiplomacyHomeThenPowerBaseThenFrontier()
    {
        // The Alliance: the Empire side puts early race targets near known enemy systems before the power base.
        const Owner side = Owner.Alliance;
        GameState game = NewGame(874334749, side);
        var ai = (OpenSWRController)game.Controllers[side];
        game.Clock.Step(game);
        Sector home = ai.Queries.Sectors(game).Home!;
        bool Unseen(StarSystem s) => s.Owner != side && !Knowledge.IsLive(s, side);
        var sectors = game.Systems.GroupBy(s => s.Sector).Where(g => g.Key != home && g.Count(Unseen) >= 3)
            .Select(g => g.Key).OrderBy(x => x.Ref).ToList();
        Sector p = sectors.First();
        var inP = game.Systems.Where(s => s.Sector == p && Unseen(s)).OrderBy(s => s.Key).Take(3).ToList();
        View(game, inP[0], side, side, 90);
        View(game, inP[1], side, side, 90);
        View(game, inP[2], side, Owner.Neutral, 40);
        OpenSWRController.SectorMap map = ai.Queries.Sectors(game);
        Assert.Contains(p, map.PowerBase);
        Sector f = map.Frontier.OrderBy(x => x.Ref).First(x => game.Systems.Any(s => s.Sector == x && Unseen(s)));
        StarSystem inF = game.Systems.First(s => s.Sector == f && Unseen(s));
        View(game, inF, side, Owner.Neutral, 40);
        // The day's budget (10) reaches past the home sector: its neutral systems are seen at share 100 (no diplomacy
        // there), so a free character is left for the system beyond the frontier.
        foreach (StarSystem s in game.Systems.Where(s => s.Sector == home && Unseen(s)
            && Knowledge.See(game, s, side).Owner == Owner.Neutral).OrderBy(s => s.Key))
        {
            View(game, s, side, Owner.Neutral, 100);
        }

        map = ai.Queries.Sectors(game);
        Assert.Contains(f, map.Frontier);
        // One known neutral system beyond the frontier (neither home, power base nor frontier).
        StarSystem far = game.Systems.First(s => s.Sector != home && !map.PowerBase.Contains(s.Sector)
            && !map.Frontier.Contains(s.Sector) && Unseen(s) && s.Populated);
        View(game, far, side, Owner.Neutral, 40);
        map = ai.Queries.Sectors(game);
        Assert.DoesNotContain(far.Sector, map.Frontier);
        // The other power-base and frontier neutrals at share 100 too, so the last free character is left for it.
        foreach (StarSystem s in game.Systems.Where(s => s != inP[2] && s != inF && s.Sector != home
            && (map.PowerBase.Contains(s.Sector) || map.Frontier.Contains(s.Sector))
                     && Knowledge.See(game, s, side).Owner == Owner.Neutral))
        {
            View(game, s, side, Owner.Neutral, 100);
        }
        // Only diplomacy: no scouting (every system counts as seen today), plenty of budget.
        foreach (StarSystem s in game.Systems)
        {
            ai.Memory.MarkSeen(s, game.Day);
        }

        foreach (StarSystem s in game.Systems)
        {
            // Version 7: no watch either.
            ai.Defences.MarkWatched(s, game.Day);
        }

        // Nothing left to recruit: recruitment would take the characters first.
        ai.CharacterMissions.SetRecruitCounts(0, 0);
        ai.DayDue();
        int from = ai.Recorded().IssueTrace!.Count;
        ai.CharacterMissions.Assign(game, new OpenSWRController.Known(game, side), map, new Claims());
        var targets = ai.Recorded().IssueTrace!.Skip(from)
            .Where(t => t.Result.Success && Kind(t.Command) == MissionKind.Diplomacy)
            .Select(t => (StarSystem)t.Command.ArgRef!).ToList();
        // Version 6: own systems below the safe share (any sector) come with the home sector.
        int Rank(StarSystem s) => s.Sector == home || Knowledge.See(game, s, side).Owner == side ? 0
            : map.PowerBase.Contains(s.Sector) ? 1 : map.Frontier.Contains(s.Sector) ? 2 : 3;
        foreach (StarSystem s in targets)
        {
            output.WriteLine($"diplomacy {Family.Of(s.Ref)}:{SdRef.IndexOf(s.Ref)} rank {Rank(s)}");
        }

        Assert.Contains(targets, s => Rank(s) == 1);
        // The frontier (inF or another neutral frontier system with more support).
        Assert.Contains(targets, s => Rank(s) == 2);
        Assert.All(targets.Zip(targets.Skip(1)), q => Assert.True(Rank(q.First) <= Rank(q.Second)));
        // The free characters left go beyond the frontier.
        Assert.Contains(targets, s => Rank(s) == 3);
    }

    /// <summary>
    /// The contested neutrals (Alliance), on a constructed knowledge state: a populated neutral near a known Empire
    /// system, where a free own character arrives first, and a safe rim neutral, both at share 50 and every other
    /// neutral at share 100. Without the flag the rim neutral is sent first; with it the contested one.
    /// </summary>
    [GameFact]
    public void ContestedNeutralBeforeRimSafeWithTheFlag()
    {
        List<StarSystem> Targets(bool on, out StarSystem contested, out StarSystem rim)
        {
            const Owner side = Owner.Alliance;
            (GameState game, OpenSWRController ai) = AllianceGame(side);
            ai.Features = on ? [OpenSWRController.V7.ContestedNeutrals] : [];
            game.Clock.Step(game);
            OpenSWRController.SectorMap map = ai.Queries.Sectors(game);
            var known = new OpenSWRController.Known(game, side);
            List<StarSystem> places = ai.Queries.EnemyPlaces(game, known);
            var enemy = game.Systems
                .Where(s => Knowledge.See(game, s, side) is { Owner: Owner.Empire, Destroyed: false }).ToList();
            var free = game.Characters.Where(c => ai.Queries.Free(c, new Claims())).ToList();
            bool Candidate(StarSystem s) => s.Sector != map.Home && s.Populated && s.Owner == Owner.Neutral
                && Knowledge.See(game, s, side) is { Owner: Owner.Neutral, Destroyed: false };
            int EnemyDays(StarSystem s) => enemy.Min(e => Orders.TravelDays(game, e, s, 100));
            int OwnDays(StarSystem s) => free.Min(c => Orders.TravelDays(
                game, (StarSystem)Missions.Location(c)!, s, Orders.Speed(game, c)));
            output.WriteLine($"enemy systems {enemy.Count}, places {places.Count}, free characters {free.Count}");
            contested = game.Systems.Where(Candidate).OrderBy(s => s.Key)
                .First(s => EnemyDays(s) <= OpenSWRController.ReachDays && OwnDays(s) <= EnemyDays(s));
            rim = game.Systems.Where(Candidate).OrderBy(s => s.Key)
                .First(s => ai.Queries.RimSafe(game, s, places));
            foreach (StarSystem s in game.Systems.Where(s => s.Owner != side
                && Knowledge.See(game, s, side).Owner == Owner.Neutral))
            {
                View(game, s, side, Owner.Neutral, 100);
            }

            View(game, contested, side, Owner.Neutral, 50);
            View(game, rim, side, Owner.Neutral, 50);
            foreach (StarSystem s in game.Systems)
            {
                ai.Memory.MarkSeen(s, game.Day);
                ai.Defences.MarkWatched(s, game.Day);
            }

            ai.CharacterMissions.SetRecruitCounts(0, 0);
            ai.DayDue();
            int from = ai.Recorded().IssueTrace!.Count;
            ai.CharacterMissions.Assign(game, known, map, new Claims());
            return [.. ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && Kind(t.Command) == MissionKind.Diplomacy)
                .Select(t => (StarSystem)t.Command.ArgRef!)];
        }

        List<StarSystem> without = Targets(false, out StarSystem contested, out StarSystem rim);
        output.WriteLine($"contested {contested.Ref}, rim {rim.Ref}");
        output.WriteLine($"without: {string.Join(" ", without.Select(s => s.Ref))}");
        Assert.Contains(contested, without);
        Assert.True(without.IndexOf(rim) >= 0 && without.IndexOf(rim) < without.IndexOf(contested));
        // A new game: the same systems by ref.
        var with = Targets(true, out _, out _).Select(s => s.Ref).ToList();
        output.WriteLine($"with: {string.Join(" ", with)}");
        Assert.Contains(rim.Ref, with);
        Assert.True(with.IndexOf(contested.Ref) >= 0 && with.IndexOf(contested.Ref) < with.IndexOf(rim.Ref));
    }

    /// <summary>Covert worth on hand-made cases.</summary>
    [GameFact]
    public void CovertWorth()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        // Placed characters with rolled skills.
        game.Clock.Step(game);
        var placed = game.Characters.Where(c => c.Existing && c.Owner == Owner.Empire).ToList();
        Character minor = placed.Where(c => Family.Of(c.Type) is >= Families.MinorCharacter and < Families.SpecialForce)
            .OrderByDescending(c => c.Skills[SkillIndex.Combat] + c.Skills[SkillIndex.Espionage]).First();
        Character major = placed.First(c => Family.Of(c.Type) is >= Families.MajorCharacter
            and < Families.MinorCharacter);
        int minorValue = OpenSWRController.CharacterValue(minor, live: true),
            majorValue = OpenSWRController.CharacterValue(major, live: true);
        Assert.Equal(100, majorValue - (major.Force > 0 ? 20 : 0));
        Assert.InRange(minorValue, 10, 35 + 15 + 20);
        // The rescuer: a minor character.
        var team = new List<Agent> { minor };
        // Heavy: 4 capital ships, 12 fighter squadrons and 4 troop regiments, commanders shown (espionage and combat
        // 80); light: one troop.
        var guarded = new OpenSWRController.Detector(10, 80, 80);
        var heavy = new OpenSWRController.CovertKnown([.. Enumerable.Repeat(guarded, 4),
            .. Enumerable.Repeat(guarded with { Value = 12 }, 12)],
            [.. Enumerable.Repeat(guarded with { Value = 2 }, 4)]);
        var light = new OpenSWRController.CovertKnown([], [new(1)]);
        int p = Missions.Table(game, "RESCMSTB", Missions.Enhanced(game, minor, SkillIndex.Combat)) ?? 0;
        double heavyFoil = OpenSWRController.FoilChance(game, team, heavy),
            lightFoil = OpenSWRController.FoilChance(game, team, light);
        double heavyLost = OpenSWRController.LostChance(game, minor, heavy),
            lightLost = OpenSWRController.LostChance(game, minor, light);
        output.WriteLine($"rescue p {p}; foil heavy {heavyFoil:F2}, light {lightFoil:F2}; lost heavy {heavyLost:F2}, light {lightLost:F2}; values minor {minorValue}, major {majorValue}");
        Assert.True(heavyFoil > lightFoil);
        Assert.True(heavyLost >= lightLost);
        // A heavily guarded minor captive (value 15): no rescue.
        Assert.True(OpenSWRController.Worth(game, MissionKind.Rescue, team, p, 15, heavy) < 0);
        // A lightly guarded major captive: rescue.
        Assert.True(OpenSWRController.Worth(game, MissionKind.Rescue, team, p, 100, light) > 0);
        // The formula: p_success * value - foil * lost * loss; a plain failure costs nothing.
        double success = (1 - lightFoil) * p / 100.0;
        Assert.Equal(success * 100 - lightFoil * lightLost * minorValue,
            OpenSWRController.Worth(game, MissionKind.Rescue, team, p, 100, light), 6);
        // Jedi training: no encounter, no loss.
        Assert.Equal(0.4 * 40, OpenSWRController.Worth(game, MissionKind.JediTraining, team, 40, 40, heavy), 6);
    }

    /// <summary>
    /// A stale target (not seen within ScoutAgainDays) takes the pools of the median known enemy system, and none
    /// without one; the enemy system seen today is the median (the only one). Its view is live: an own fleet is moved
    /// there.
    /// </summary>
    [GameFact]
    public void StaleTargetUsesTheMedianSystem()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        game.Clock.Step(game);
        var enemy = game.Systems.Where(s => s.Owner == Owner.Alliance
            && Knowledge.See(game, s, Owner.Empire).Owner == Owner.Alliance).OrderBy(s => s.Key).ToList();
        Assert.True(enemy.Count >= 2);
        StarSystem seen = enemy.OrderByDescending(s => s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable))
            .First();
        StarSystem stale = enemy.First(s => s != seen && !Knowledge.IsLive(s, Owner.Empire));
        var k0 = new OpenSWRController.Known(game, Owner.Empire);
        // No enemy system seen yet.
        Assert.Null(ai.CharacterMissions.MedianSystem(game, k0));
        Assert.Equal(OpenSWRController.CovertKnown.None, ai.CharacterMissions.KnownAt(game, k0, stale, true, null));
        Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
            .First(f => f.Owner == Owner.Empire && f.Existing && f.Usable && !f.Enroute);
        Objects.SetParent(game, fleet, seen);
        // The own fleet makes the system's view live.
        Knowledge.RecomputeSystem(game, seen);
        Assert.True(Knowledge.IsLive(seen, Owner.Empire));
        var k = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Equal(seen, ai.CharacterMissions.MedianSystem(game, k));
        OpenSWRController.CovertKnown own = ai.CharacterMissions.KnownAt(game, k, seen, true, null);
        OpenSWRController.CovertKnown viaMedian = ai.CharacterMissions.KnownAt(game, k, stale, true,
            ai.CharacterMissions.MedianSystem(game, k));
        output.WriteLine($"median {Family.Of(seen.Ref)}:{SdRef.IndexOf(seen.Ref)}: phase 7 {own.Phase7.Count}, phase 9 {own.Phase9.Count}");
        Assert.True(own.Count > 0);
        Assert.Equal(own.Phase7, viaMedian.Phase7);
        Assert.Equal(own.Phase9, viaMedian.Phase9);
    }

    /// <summary>
    /// Over two games: never more than MaxCovert covert missions and at most one Jedi training running at a time.
    /// </summary>
    [GameFact]
    public void CovertLimits()
    {
        foreach (Owner side in new[] { Owner.Empire, Owner.Alliance })
        {
            GameState game = NewGame(401859171, side);
            while (game.Day < 200 && !game.GameOver)
            {
                game.Clock.Step(game);
                var running = game.Missions.Where(m => m.Owner == side && !m.Deleted
                    && m.CompletionStatus == MissionCompletion.None).ToList();
                Assert.InRange(running.Count(m => m.Kind is MissionKind.InciteUprising or MissionKind.JediTraining
                    or MissionKind.Rescue or MissionKind.Abduction or MissionKind.Assassination
                    or MissionKind.Sabotage), 0, MissionStep.MaxCovert);
                Assert.InRange(running.Count(m => m.Kind == MissionKind.JediTraining), 0, 1);
            }
        }
    }

    /// <summary>
    /// Within each decision no character goes on two missions, and no target gets a second own mission while one runs.
    /// </summary>
    [GameFact]
    public void NoDoubleAssignmentOrTarget()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        while (game.Day < 120 && !game.GameOver)
        {
            int day = game.Day;
            int from = ai.Recorded().IssueTrace!.Count;
            var running = game.Missions.Where(m => m.Owner == Owner.Empire && !m.Deleted
                && m.CompletionStatus == MissionCompletion.None && m.Kind >= MissionKind.Diplomacy).ToList();
            while (game.Day == day && !game.GameOver)
            {
                game.Clock.Step(game);
            }
            // Still running at the decision (a mission that ended during the day frees its target: version 7 watches
            // end and repeat).
            var before = running.Where(m => m.CompletionStatus == MissionCompletion.None).Select(m => m.Objective)
                .ToHashSet();
            var issued = ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && t.Command.Type == CommandType.CreateMission).Select(t => t.Command)
                .ToList();
            var members = issued.SelectMany(c => c.Targets.Select(t => t.Target)).ToList();
            Assert.Equal(members.Count, members.Distinct().Count());
            // Recruitment goes to the recruiter's own system: several recruiters may share it; the Empire's Imperial
            // Commandos run several one-commando subdue missions on one system in uprising.
            var targetedOnce = issued.Where(c => Kind(c) != MissionKind.Recruitment
                && !(Kind(c) == MissionKind.SubdueUprising && c.Targets[0].Target.Type == Refs.ImperialCommandos))
                .ToList();
            Assert.Equal(targetedOnce.Count, targetedOnce.Select(c => c.ArgRef).Distinct().Count());
            Assert.DoesNotContain(targetedOnce, c => before.Contains(c.ArgRef));
        }
    }

    /// <summary>
    /// A refused mission order is not validated or issued again within RefusalDays; the mission type is part of the
    /// key.
    /// </summary>
    [GameFact]
    public void NoReissueAfterARefusal()
    {
        GameState game = NewGame(874334749, Owner.Empire);
        var ai = (OpenSWRController)game.Controllers[Owner.Empire];
        game.Clock.Step(game);
        Character c = game.Characters.First(x => x.Owner == Owner.Empire && x.Existing && !x.OnMission);
        uint espionage = game.Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage)
            .Common.Ref;
        uint diplomacy = game.Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Diplomacy)
            .Common.Ref;
        // A character is no espionage target.
        var refused =
            new Command(CommandType.CreateMission, Owner.Empire)
            {
                Targets = [(c, GroupMode.Object)],
                ArgRef = c,
                Fields = [0, 0, espionage]
            };
        ai.DayDue();
        Assert.False(ai.Desk.Issue(game, refused, new Claims()));
        int traced = ai.Recorded().IssueTrace!.Count;
        Assert.True(ai.Desk.Refused(refused));
        Assert.False(ai.Desk.Issue(game,
            new Command(CommandType.CreateMission, Owner.Empire)
            {
                Targets = [(c, GroupMode.Object)],
                ArgRef = c,
                Fields = [0, 0, espionage]
            }, new Claims()));
        // Not validated again.
        Assert.Equal(traced, ai.Recorded().IssueTrace!.Count);
        Assert.False(ai.Desk.Refused(
            new Command(CommandType.CreateMission, Owner.Empire)
            {
                Targets = [(c, GroupMode.Object)],
                ArgRef = c,
                Fields = [0, 0, diplomacy]
            }));
    }

    /// <summary>
    /// Scouting units: the side builds reconnaissance special forces (its starting ones removed) and sends them on
    /// reconnaissance to systems its views show unexplored, home sector and lower rings first within each decision;
    /// characters scout explored systems only. The Empire: the Alliance of this seed has no training facility.
    /// </summary>
    [GameFact]
    public void ScoutingSpecialForces()
    {
        const Owner side = Owner.Empire;
        (GameState game, OpenSWRController? ai) = AllianceGame(side);
        var recon = game.Definitions.SpecialForces.Where(f => f.Empire != 0
            && game.Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Reconnaissance)
            .AllowsSpecialForce(f.MissionMask))
            .Select(f => f.Common.Ref).ToHashSet();
        Assert.NotEmpty(recon);
        // The side starts with such units: remove them, so the AI has to build its own.
        foreach (GameObject unit in game.Created.Where(o => o.Owner == side && o.Existing && recon.Contains(o.Type))
            .ToList())
        {
            Objects.Destroy(game, unit, DestroyedReason.Scrapped);
        }

        while (game.Clock.DispatchOne(game, commands: false))
        { }
        int built = 0;
        int sent = 0;
        while (game.Day < 150 && !game.GameOver)
        {
            int day = game.Day;
            int from = ai.Recorded().IssueTrace!.Count;
            OpenSWRController.SectorMap map = ai.Queries.Sectors(game);
            var explored = game.Systems.ToDictionary(s => s, s => Knowledge.See(game, s, side).Explored);
            while (game.Day == day && !game.GameOver)
            {
                game.Clock.Step(game);
            }

            var issued = ai.Recorded().IssueTrace!.Skip(from).Where(t => t.Result.Success).Select(t => t.Command)
                .ToList();
            built += issued.Where(c => c.Type == CommandType.ProduceTroop && recon.Contains(c.Fields[0]))
                .Sum(c => (int)c.Fields[1]);
            var scouting = issued.Where(c => c.Type == CommandType.CreateMission
                && Kind(c) == MissionKind.Reconnaissance).Select(c => (StarSystem)c.ArgRef!).ToList();
            sent += scouting.Count;
            foreach (StarSystem s in scouting)
            {
                output.WriteLine($"day {day}: reconnaissance {Family.Of(s.Ref)}:{SdRef.IndexOf(s.Ref)} ring {map.RingOf(s)}");
            }

            Assert.All(scouting, s => Assert.False(explored[s]));
            Assert.All(scouting.Zip(scouting.Skip(1)), p => Assert.True(map.RingOf(p.First) <= map.RingOf(p.Second)));
            // Characters: explored only.
            Assert.All(issued.Where(c => c.Type == CommandType.CreateMission && Kind(c) == MissionKind.Espionage),
                c => Assert.True(explored[(StarSystem)c.ArgRef!]));
        }
        output.WriteLine($"scouting units ordered {built}, reconnaissance missions {sent}");
        Assert.True(built > 0);
        Assert.True(sent > 0);
    }

    /// <summary>
    /// Version 4 training facilities: the seed 532947196 Alliance has none, orders one within its first 60 days (one at
    /// a time) and, once it stands and scouting units are missing, builds the reconnaissance special forces there.
    /// </summary>
    [GameFact]
    public void TrainingFacilityThenScouts()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame();
        Assert.DoesNotContain(game.Facilities, f => f.Owner == Owner.Alliance && f.Existing
            && Family.Of(f.Type) == Families.TrainingFacility);
        var recon = game.Definitions.SpecialForces.Where(f => f.Alliance != 0
            && game.Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Reconnaissance)
            .AllowsSpecialForce(f.MissionMask))
            .Select(f => f.Common.Ref).ToHashSet();
        // Its starting scouting units are removed, so that it needs new ones.
        foreach (GameObject unit in game.Created.Where(o => o.Owner == Owner.Alliance && o.Existing
            && recon.Contains(o.Type)).ToList())
        {
            Objects.Destroy(game, unit, DestroyedReason.Scrapped);
        }

        while (game.Clock.DispatchOne(game, commands: false))
        { }
        int ordered = -1;
        int scouts = -1;
        int taken = -1;
        while (game.Day < 250 && !game.GameOver && scouts < 0)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            game.Clock.Step(game);
            foreach (Command c in ai.Recorded().IssueTrace!.Skip(from).Where(t => t.Result.Success)
                .Select(t => t.Command))
            {
                // Once one stands, more come from "production facilities first" (version 6), not from the version 4
                // rule.
                if (c.Type == CommandType.ProduceFacility && Family.Of(c.Fields[0]) == Families.TrainingFacility
                    && !game.Facilities.Any(f => f.Owner == Owner.Alliance && f.Usable
                    && Family.Of(f.Type) == Families.TrainingFacility))
                {
                    // One at a time: no second while the first is built, travels or stands.
                    Assert.Equal(-1, ordered);
                    // And none while it holds one (taken with a system: version 7 may lose that system again, then it
                    // orders one).
                    Assert.DoesNotContain(game.Facilities, f => f.Owner == Owner.Alliance && f.Existing && f.Completed
                        && Family.Of(f.Type) == Families.TrainingFacility);
                    ordered = game.Day;
                }
                if (c.Type == CommandType.ProduceTroop && recon.Contains(c.Fields[0]))
                {
                    scouts = game.Day;
                }
            }
            if (ordered < 0 && taken < 0
                && game.Facilities.Any(f => f.Owner == Owner.Alliance && f.Existing
                && Family.Of(f.Type) == Families.TrainingFacility))
            {
                taken = game.Day;
            }

            if (ordered >= 0
                && !game.Facilities.Any(f => f.Owner == Owner.Alliance && f.Usable
                && Family.Of(f.Type) == Families.TrainingFacility))
            {
                Assert.InRange(game.Facilities.Count(f => f.Owner == Owner.Alliance && f.Existing
                    && Family.Of(f.Type) == Families.TrainingFacility), 0, 1);
            }
        }
        output.WriteLine($"training facility ordered on day {ordered} (one taken with a system on day {taken}), scouting units ordered on day {scouts}");
        // Ordered after the Refinery when manufacturing waits for refined material and once its maintenance fits; or a
        // training facility came with a captured system first (version 5 takes systems early in this seed), and then
        // none is ordered.
        if (taken < 0)
        {
            Assert.InRange(ordered, 1, 60);
        }

        Assert.True(scouts > Math.Max(ordered, taken));
    }

    /// <summary>
    /// Version 5 troops by need: (version 6) each defended target is at least 2 and the total covers them and the
    /// attack troops; training facilities order troops; in a decision with troops below 75 % of the need, troop orders
    /// come before capital ships; a launch waits for the target's attack troops aboard.
    /// </summary>
    [GameFact]
    public void TroopsByNeed()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        int troopOrders = 0;
        int lowDecisions = 0;
        while (game.Day < 300 && !game.GameOver)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            OpenSWRController.TroopNeeds need = ai.Need;
            Assert.All(need.Defend.Values, n => Assert.True(n >= 2));
            Assert.All(need.Attack.Values, n => Assert.True(n >= 2));
            Assert.True(need.Total >= need.Defend.Values.Sum() + need.Attack.Values.Sum());
            var issued = ai.Recorded().IssueTrace!.Skip(from).Where(t => t.Result.Success).Select(t => t.Command)
                .ToList();
            int troopIndex = issued.FindIndex(c => c.Type == CommandType.ProduceTroop && Family.IsTroop(c.Fields[0]));
            int shipIndex = issued.FindIndex(c => c.Type == CommandType.ProduceShip
                && Family.IsCapitalShip(c.Fields[0]));
            if (troopIndex >= 0)
            {
                troopOrders++;
            }

            int troops = game.Created.Count(o => Family.IsTroop(o.Type) && o.Owner == Owner.Empire && o.Existing);
            // Version 6 production plan: the larger weighted shortfall first (the version 5 troops-first rule is gone).
            if (troops < 0.75 * need.Total && troopIndex >= 0 && shipIndex >= 0
                && ai.Productions.CurrentPlan.Troops > Math.Max(ai.Productions.CurrentPlan.CapitalShips,
                ai.Productions.CurrentPlan.Fighters))
            {
                lowDecisions++;
                Assert.True(troopIndex < shipIndex, $"day {game.Day}: a capital ship before the troops");
            }
        }
        output.WriteLine($"decisions with troop orders {troopOrders}, low-troop decisions with both orders {lowDecisions}; need at the end {ai.Need.Total}, defended {ai.Need.Defend.Count}");
        Assert.True(troopOrders > 0);
        // The launch condition: not without the attack troops aboard.
        var fleets = game.Systems.SelectMany(x => x.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Empire && f.Usable && !f.Enroute
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing)).ToList();
        ai.DayDue();
        Assert.False(ai.Attacks.Launch(game, fleets, game.Systems.First(x => x.Owner == Owner.Alliance), 0, _ => 1,
            new Claims(), troops: 1000));
    }

    /// <summary>
    /// Version 5 stricter covert gate: every covert candidate of the gated kinds has p_success >= 0.5 (a major's rescue
    /// >= 0.3); three foils of one kind within 90 days pause that kind for 90 days, two do not; the pause and foil
    /// counts survive save gives load gives save.
    /// </summary>
    [GameFact]
    public void StricterCovertGate()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame();
        int checkedCandidates = 0;
        while (game.Day < 300 && !game.GameOver)
        {
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided || game.Day % 10 != 0)
            {
                continue;
            }

            var k = new OpenSWRController.Known(game, Owner.Alliance);
            OpenSWRController.SectorMap map = ai.Queries.Sectors(game);
            var free = game.Characters.Where(c => c.Owner == Owner.Alliance && c.Existing && !c.OnMission && !c.Captured
                && c.Injury == 0 && c.CommandKind == 0).ToList();
            foreach (OpenSWRController.Covert x in ai.CharacterMissions.CovertCandidates(game, k, map, free,
                new HashSet<GameObject?>(), rescueOnly: false))
            {
                if (OpenSWRController.MinSuccess(x.Kind, x.Target) == 0)
                {
                    continue;
                }

                StarSystem at = x.Target as StarSystem
                    ?? (StarSystem)Knowledge.Location(game, x.Target, Owner.Alliance)!;
                OpenSWRController.CovertKnown known = ai.CharacterMissions.KnownAt(game, k, at, x.Target is StarSystem
                    || Knowledge.ViewParent(game, x.Target, Owner.Alliance) is StarSystem,
                    ai.CharacterMissions.MedianSystem(game, k));
                double success = OpenSWRController.Success(game, x.Team,
                    ai.CharacterMissions.Attempt(game, k, x.Kind, x.Team[0], x.Target), known);
                // The candidate's own success (the gated figure; a larger team is scored on the team, which the
                // single-agent recomputation here does not model) passes the gate; the recomputation is printed for
                // reference.
                Assert.True(x.Success >= OpenSWRController.MinSuccess(x.Kind, x.Target),
                    $"day {game.Day}: {(uint)x.Kind} at {Family.Of(x.Target.Ref)}:{SdRef.IndexOf(x.Target.Ref)} p_success {x.Success:F2} (single agent {success:F2}, team {x.Team.Count})");
                checkedCandidates++;
            }
        }
        output.WriteLine($"gated candidates checked {checkedCandidates}");
        // The type pause (a fresh controller: the game's own foils do not count here).
        var fresh = new OpenSWRController(Owner.Alliance);
        int day = 100;
        fresh.Memory.KindFoiled(MissionKind.Abduction, day);
        fresh.Memory.KindFoiled(MissionKind.Abduction, day + 10);
        Assert.False(fresh.Memory.Paused(MissionKind.Abduction, day + 10));
        fresh.Memory.KindFoiled(MissionKind.Assassination, day);
        // The first one is out of the window.
        fresh.Memory.KindFoiled(MissionKind.Assassination, day + CovertMemory.PauseDays);
        fresh.Memory.KindFoiled(MissionKind.Assassination, day + CovertMemory.PauseDays + 1);
        Assert.False(fresh.Memory.Paused(MissionKind.Assassination, day + CovertMemory.PauseDays + 1));
        fresh.Memory.KindFoiled(MissionKind.Abduction, day + 20);
        Assert.True(fresh.Memory.Paused(MissionKind.Abduction, day + 20));
        Assert.True(fresh.Memory.Paused(MissionKind.Abduction, day + 20 + CovertMemory.PauseDays - 1));
        Assert.False(fresh.Memory.Paused(MissionKind.Abduction, day + 20 + CovertMemory.PauseDays));
        for (int i = 0; i < CovertMemory.PauseFoils; i++)
        {
            // A pause in the game's controller, for the save.
            ai.Memory.KindFoiled(MissionKind.Sabotage, game.Day);
        }

        byte[] first = Save(game);
        Assert.Contains("\"paused\":", System.Text.Encoding.UTF8.GetString(first));
        Assert.Equal(Text(first), Text(Save(Load(first))));
    }
}
