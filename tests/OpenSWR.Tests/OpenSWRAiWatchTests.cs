using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;
using static OpenSWR.Tests.OpenSWRAiFixture;
using static OpenSWR.Tests.TestSaves;

namespace OpenSWR.Tests;

/// <summary>Watching the enemy: espionage, battle prediction, uprisings, foil marks and captives.</summary>
public class OpenSWRAiWatchTests(ITestOutputHelper output)
{
    /// <summary>
    /// Hold: the own fleets already at the held system count once (the known strength there holds them). With the
    /// force set so the known strength stays below the hold mark but would pass it with those fleets counted twice, an
    /// idle fleet from elsewhere is sent.
    /// </summary>
    [GameFact]
    public void HoldCountsTheFleetsThereOnce()
    {
        (GameState game, OpenSWRController ai) = AllianceGame(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Clock.Step(game);
        ai.DayDue();
        var k = new OpenSWRController.Known(game, Owner.Empire);
        var claims = new Claims();
        var idle = ai.Queries.Fleets(game).Where(f => f.Container is StarSystem && ai.Queries.Idle(game, f, claims)
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing) && Orders.Speed(game, f) > 0)
            .OrderBy(f => f.Key).ToList();
        Fleet there = idle.First();
        var held = (StarSystem)there.Container!;
        Assert.Contains(idle, f => f.Container != held);
        int known = k.Strength(held, Owner.Empire), fleets = ai.Queries.Fleets(game).Where(f => f.Container == held)
            .Sum(f => k.Strength(f, Owner.Empire));
        int force = (int)((known + fleets / 2.0) / DefenceStep.HoldFactor);
        Assert.True(known < DefenceStep.HoldFactor * force);
        ai.SystemValues.RefreshValues(game);
        ai.Defences.Incomings.Clear();
        ai.Defences.Incomings[held] = new DefenceStep.Incoming(held, force, 0, 1000, true);
        int start = ai.Recorded().IssueTrace!.Count;
        ai.Defences.HoldOrEvacuate(game, k, claims);
        Assert.Contains(ai.Recorded().IssueTrace!.Skip(start),
            t => t.Result.Success && t.Command.Type == CommandType.Move && t.Command.ArgRef == held);
    }

    /// <summary>
    /// Watch missions, the check first: an enemy fleet sent
    /// towards an own system is not in the side's views before; an own espionage on the own system (validated, run to
    /// its success) makes it visible there, Enroute, through the mode-10 update.
    /// </summary>
    [GameFact]
    public void WatchEspionageShowsIncomingFleets()
    {
        // The first day the incoming fleet shows in the side's views while still Enroute (-1: never), with and without
        // the watch.
        (int Seen, int Arrived, int Travel) Run(bool watch)
        {
            (GameState game, OpenSWRController _) = AllianceGame(Owner.Empire);
            // Quiet sides: only the test's orders.
            game.Controllers[Owner.Empire] = new HumanController(Owner.Empire);
            game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
            game.Clock.Step(game);
            MissionRecord type = OpenSWRController.TypeOf(game, MissionKind.Espionage)!;
            // An Empire character free, at an own system; the farthest Alliance fleet with a ship, sent to that system.
            Character spy = game.Characters.Where(c => c.Owner == Owner.Empire && c.Existing && !c.OnMission
                && !c.Captured && c.Injury == 0 && c.CommandKind == 0
                && Missions.Location(c) is StarSystem { Owner: Owner.Empire })
                    .OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Espionage)).First();
            var target = (StarSystem)Missions.Location(spy)!;
            Fleet fleet = game.Systems.SelectMany(s => s.Contents.OfType<Fleet>())
                .Where(f => f.Owner == Owner.Alliance && f.Usable && !f.Enroute
                && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing) && Orders.Speed(game, f) > 0)
                .OrderByDescending(f => Orders.TravelDays(game, (StarSystem)f.Container!, target,
                    Orders.Speed(game, f))).First();
            int travel = Orders.TravelDays(game, (StarSystem)fleet.Container!, target, Orders.Speed(game, fleet));
            Fleets.Move(game, fleet, target);
            game.Clock.Step(game);
            Assert.True(fleet.Enroute);
            bool Shown() => new OpenSWRController.Known(game, Owner.Empire).Fleets(target, Owner.Alliance)
                .Contains(fleet);
            Assert.False(Shown());
            if (watch)
            {
                Assert.Null(MissionEligibility.Validate(game, CommandType.CreateMission, Owner.Empire, type.Common.Ref,
                    [spy], [], target));
                Assert.True(Orders.Execute(game,
                    new Command(CommandType.CreateMission, Owner.Empire)
                    {
                        Targets = [(spy, GroupMode.Object)],
                        ArgRef = target,
                        Fields = [0, 0, type.Common.Ref]
                    }).Success);
            }
            int start = game.Day;
            int seen = -1;
            while (fleet.Enroute && game.Day < start + 120)
            {
                game.Clock.Step(game);
                if (seen < 0 && fleet.Enroute && Shown())
                {
                    // Before the arrival only.
                    seen = game.Day;
                }
            }
            return (seen, game.Day, travel);
        }
        (int Seen, int Arrived, int Travel) with = Run(true);
        (int Seen, int Arrived, int Travel) without = Run(false);
        output.WriteLine($"travel {with.Travel} days; with the watch shown from day {with.Seen} (arrival day {with.Arrived}); without: {without.Seen} (arrival day {without.Arrived})");
        Assert.True(with.Seen >= 0, "the incoming fleet never showed");
        Assert.Equal(-1, without.Seen);
    }

    /// <summary>
    /// Watch missions: over a game the side watches its own high-value border systems (at most 2 running, each system
    /// not again within 15 days); an enemy fleet sent towards a watched own system shows after the watch (mode 10, as
    /// the espionage's success post does); a holdable high-value system is reinforced, a weak one evacuated before the
    /// arrival.
    /// </summary>
    [GameFact]
    public void WatchHoldOrEvacuate()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        int watchesStarted = PlayWatches(game, ai, 200);
        output.WriteLine($"watches started {watchesStarted}");
        Assert.True(watchesStarted > 0);
        (StarSystem held, StarSystem weak) = SendIncoming(game, ai);
        // The decision's watch part.
        ai.DayDue();
        int start = ai.Recorded().IssueTrace!.Count;
        var k = new OpenSWRController.Known(game, Owner.Empire);
        ai.SystemValues.RefreshValues(game);
        ai.Defences.RefreshIncoming(game, k);
        ai.Defences.HoldOrEvacuate(game, k, new Claims());
        (Dictionary<StarSystem, int> targets, Dictionary<StarSystem, int> _) = ai.Defences.GarrisonTargets(game, k);
        DefenceStep.Incoming x1 = ai.Defences.Incomings[held];
        DefenceStep.Incoming x2 = ai.Defences.Incomings[weak];
        output.WriteLine($"held {Family.Of(held.Ref)}:{SdRef.IndexOf(held.Ref)}: force {x1.Force} hold {x1.Hold}; weak {Family.Of(weak.Ref)}:{SdRef.IndexOf(weak.Ref)}: force {x2.Force} hold {x2.Hold}");
        var issued = ai.Recorded().IssueTrace!.Skip(start).Where(t => t.Result.Success).Select(t => t.Command).ToList();
        foreach (Command c in issued.Where(c => c.Type == CommandType.Move))
        {
            output.WriteLine($"  move {Family.Of(c.Targets[0].Target.Ref)}:{SdRef.IndexOf(c.Targets[0].Target.Ref)} from {Missions.Location(c.Targets[0].Target)?.Ref} to {c.ArgRef?.Ref}");
        }

        Assert.False(x2.Hold);
        Assert.Contains(issued, c => c.Type == CommandType.Move
            && c.Targets.Any(t => t.Target.Container == weak || t.Target.Container?.Container == weak)
            && c.ArgRef != weak);
        Assert.True(x1.Hold);
        Assert.True(targets.TryGetValue(held, out int target) && target >= x1.Troops + 1
            && targets.Keys.First() == held);
        Assert.DoesNotContain(weak, targets.Keys);
    }

    /// <summary>
    /// Plays the game to the day and returns the watches the Empire started; checks that no own system is watched again
    /// within the watch days and that at most the maximum of watches run at once.
    /// </summary>
    static int PlayWatches(GameState game, OpenSWRController ai, int days)
    {
        int watchesStarted = 0;
        var started = new Dictionary<uint, int>();
        while (game.Day < days && !game.GameOver)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            game.Clock.Step(game);
            foreach (Command c in ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && t.Command.Type == CommandType.CreateMission
                && Family.Of(t.Command.Fields[2]) == (uint)MissionKind.Espionage).Select(t => t.Command))
            {
                if (c.ArgRef is StarSystem { Owner: Owner.Empire } w)
                {
                    Assert.True(!started.TryGetValue(w.Ref, out int d) || game.Day - d >= DefenceStep.WatchDays,
                        $"day {game.Day}: {Family.Of(w.Ref)}:{SdRef.IndexOf(w.Ref)} watched again");
                    started[w.Ref] = game.Day;
                    watchesStarted++;
                }
            }

            // Only watches count: a scouting espionage whose target became own meanwhile is not one.
            Assert.True(game.Missions.Count(m => m.Owner == Owner.Empire && m.Kind == MissionKind.Espionage
                && m.CompletionStatus == MissionCompletion.None
                && m.TargetLocation is StarSystem { Owner: Owner.Empire } watched
                && started.ContainsKey(watched.Ref)) <= MissionStep.MaxWatches);
        }

        return watchesStarted;
    }

    /// <summary>
    /// Incoming forces: the weakest Alliance fleet sent to the strongest high-value own system, every other Alliance
    /// fleet to the own system with the most ready troops; both shown in the Empire's view as a watch would. Returns
    /// the two own systems.
    /// </summary>
    static (StarSystem Held, StarSystem Weak) SendIncoming(GameState game, OpenSWRController ai)
    {
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        var alliance = game.Systems.SelectMany(x => x.Contents.OfType<Fleet>())
            .Where(f => f.Owner == Owner.Alliance && f.Usable && !f.Enroute
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Existing) && Orders.Speed(game, f) > 0).ToList();
        int Real(GameObject f) => new OpenSWRController.Known(game, Owner.Alliance).Strength(f, Owner.Alliance);
        Fleet weakest = alliance.OrderBy(Real).ThenBy(f => f.Key).First();
        Fleet strongest = alliance.OrderByDescending(Real).ThenBy(f => f.Key).First(f => f != weakest);
        var own = game.Systems.Where(x => x.Owner == Owner.Empire && x.Populated).ToList();
        StarSystem held = own.Where(ai.SystemValues.HighValue).OrderByDescending(x => k.Strength(x, Owner.Empire))
            .ThenBy(x => x.Key).First();
        // The weak one: the own system with the most ready troops (more than 1), every other Alliance fleet sent there.
        StarSystem weak = own.Where(x => x != held)
            .OrderByDescending(x => x.Contents.Count(t => Family.IsTroop(t.Type) && t.Owner == Owner.Empire && t.Usable
            && !t.Enroute))
            .ThenBy(x => x.Key).First();
        Assert.True(weak.Contents.Count(t => Family.IsTroop(t.Type) && t.Owner == Owner.Empire && t.Usable
            && !t.Enroute) > 1);
        Fleets.Move(game, weakest, held);
        foreach (Fleet f in alliance.Where(f => f != weakest))
        {
            Fleets.Move(game, f, weak);
        }

        game.Clock.Step(game);
        Assert.True(weakest.Enroute && strongest.Enroute);
        bool Shown(Fleet f, StarSystem at) => new OpenSWRController.Known(game, Owner.Empire).Fleets(at, Owner.Alliance)
            .Contains(f);
        // The watch's effect (WatchEspionageShowsIncomingFleets runs the real mission).
        Knowledge.Update(game, held, KnowledgeMode.Everything, Owner.Empire);
        Knowledge.Update(game, weak, KnowledgeMode.Everything, Owner.Empire);
        Assert.True(Shown(weakest, held) && Shown(strongest, weak));
        return (held, weak);
    }

    /// <summary>
    /// Battle prediction: the predictor changes neither the game state nor the game generator (save and
    /// generator state equal before and after); it is deterministic (a fresh controller gives the same numbers); own
    /// fighters against a fleet without lasers predict better than the plain value sum (which says they lose);
    /// BattleFloat withdraws from a known superior force.
    /// </summary>
    [GameFact]
    public void BattlePrediction()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        game.Controllers[Owner.Alliance] = new HumanController(Owner.Alliance);
        game.Clock.Step(game);
        int Sd(uint type, int offset) => (int)game.Definitions.Resolve(type)!.U32At(offset);
        int Lasers(uint t) => new[] { 76, 112, 88, 100 }.Sum(a => Sd(t, a + 8));
        int Heavy(uint t) => new[] { 76, 112, 88, 100 }.Sum(a => Sd(t, a) + Sd(t, a + 4));
        uint noLaser = game.Definitions.CapitalShips.Where(r => Family.Of(r.Common.Ref) < Families.DeathStar
            && Lasers(r.Common.Ref) == 0 && Heavy(r.Common.Ref) > 0)
            .OrderByDescending(r => r.Hull).First().Common.Ref;
        uint fighterType = game.Definitions.Fighters.Where(r => r.Empire != 0)
            .OrderByDescending(r => r.TotalAttackStrength).First().Common.Ref;
        var k0 = new OpenSWRController.Known(game, Owner.Empire);
        int vShip = k0.Value(noLaser);
        int vFighter = k0.Value(fighterType);
        var systems = game.Systems.Where(x => x.Owner == Owner.Empire && !x.Contents.OfType<Fleet>().Any(f => f.Usable))
            .OrderBy(x => x.Key).ToList();
        StarSystem s = systems[0];
        // The enemy: one fleet with two ships without lasers; own: fighters directly in the system, value sum below the
        // enemy's.
        var enemyFleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, s, completed: true);
        for (int i = 0; i < 2; i++)
        {
            Objects.Create(game, noLaser, Owner.Alliance, enemyFleet, completed: true);
        }

        // Two carriers' load.
        const int n = 24;
        for (int i = 0; i < n; i++)
        {
            Objects.Create(game, fighterType, Owner.Empire, s, completed: true);
        }

        game.Clock.Flush(game);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        Assert.Contains(enemyFleet, k.Fleets(s, Owner.Alliance));
        byte[] before = Save(game);
        int draws = game.Random.State;
        OpenSWRController.SpacePrediction p = ai.Predictor.PredictSpace(game, k, s, [], k.Fleets(s, Owner.Alliance));
        Assert.Equal(draws, game.Random.State);
        Assert.Equal(Text(before), Text(Save(game)));
        var again = new OpenSWRController(Owner.Empire);
        again.SystemValues.RefreshValues(game);
        Assert.Equal(p,
            again.Predictor.PredictSpace(game, new OpenSWRController.Known(game, Owner.Empire), s, [],
            k.Fleets(s, Owner.Alliance)));
        output.WriteLine($"{n} fighters {fighterType} (value {vFighter} each) against 2 × {noLaser} (value {vShip}): win {p.Win:F2}, own lost {p.OwnLost:F0}, enemy lost {p.EnemyLost:F0}");
        // The value sum says: lose.
        Assert.True(n * vFighter < 2 * vShip);
        // The composition: the fighters take more enemy value than their own, and more than they lose.
        Assert.True(p.EnemyLost > n * vFighter && p.EnemyLost > p.OwnLost,
            "the predictor does not see the fighters' edge");
        // BattleFloat: one own cheap ship against a known strong enemy fleet.
        StarSystem s2 = game.Systems.Where(x => x.Owner == Owner.Empire && x != s).OrderBy(x => x.Key).First();
        uint weakType = game.Definitions.CapitalShips.Where(r => Family.Of(r.Common.Ref) < Families.DeathStar
            && r.Empire != 0).OrderBy(r => r.Hull).First().Common.Ref;
        uint strongType = game.Definitions.CapitalShips.Where(r => Family.Of(r.Common.Ref) < Families.DeathStar
            && r.Alliance != 0).OrderByDescending(r => r.Hull).First().Common.Ref;
        var mine = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, s2, completed: true);
        Objects.Create(game, weakType, Owner.Empire, mine, completed: true);
        var theirs = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Alliance, s2, completed: true);
        for (int i = 0; i < 4; i++)
        {
            Objects.Create(game, strongType, Owner.Alliance, theirs, completed: true);
        }

        game.Clock.Flush(game);
        Assert.Equal(10000.0, ai.BattleFloat(game, s2));
    }

    /// <summary>
    /// Uprising diplomacy: every own populated system below the safe share may get diplomacy (also outside the home
    /// sector), highest value first; a diplomacy at a high-value own system below the safe share is not recalled.
    /// </summary>
    [GameFact]
    public void UprisingDiplomacyByValue()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        int outsideHome = 0;
        int highKept = 0;
        while (game.Day < 300 && !game.GameOver)
        {
            int from = ai.Recorded().IssueTrace!.Count;
            int decided = ai.Decided;
            game.Clock.Step(game);
            if (ai.Decided == decided)
            {
                continue;
            }

            Sector? home = OpenSWRController.HomeSector(game, Owner.Empire);
            int lastValue = int.MaxValue;
            foreach (Command c in ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && t.Command.Type == CommandType.CreateMission
                && Kind(t.Command) == MissionKind.Diplomacy).Select(t => t.Command))
            {
                if (c.ArgRef is not StarSystem { Owner: Owner.Empire } s)
                {
                    continue;
                }

                if (s.Sector != home)
                {
                    outsideHome++;
                }

                // Highest value first within the decision.
                int value = ai.SystemValues.Values.GetValueOrDefault(s.Ref);
                Assert.True(value <= lastValue, $"day {game.Day}: diplomacy out of value order");
                lastValue = value;
            }

            highKept += game.Missions.Count(m => m.Owner == Owner.Empire && m.Kind == MissionKind.Diplomacy
                && m.Objective is StarSystem { Owner: Owner.Empire } s2
                && ai.SystemValues.HighValue(s2) && s2.SupportFor(Owner.Empire) < AiQueries.SafeShare);
            // Never a recall of a high-value own system's diplomacy below the safe share.
            foreach (Command c in ai.Recorded().IssueTrace!.Skip(from)
                .Where(t => t.Result.Success && t.Command.Type == CommandType.MissionOrder).Select(t => t.Command))
            {
                if (game.Missions.FirstOrDefault(m
                    => m.Ref == c.ArgRef?.Ref) is
                    { Kind: MissionKind.Diplomacy, Objective: StarSystem { Owner: Owner.Empire } s3 })
                {
                    Assert.False(ai.SystemValues.HighValue(s3) && s3.SupportFor(Owner.Empire) < AiQueries.SafeShare,
                        $"day {game.Day}: recall at {Family.Of(s3.Ref)}:{SdRef.IndexOf(s3.Ref)}");
                }
            }
        }
        Assert.True(outsideHome > 0);
        Assert.True(highKept > 0);
    }

    /// <summary>
    /// Version 4 foil marks: after a foil at a system every covert estimate there uses a foil chance of at least 0.5, a
    /// second foil raises it to 0.65, and the mark ends 60 days after the last foil.
    /// </summary>
    [GameFact]
    public void FoilMarkRaisesTheEstimate()
    {
        (GameState game, OpenSWRController? ai) = AllianceGame(Owner.Empire);
        game.Clock.Step(game);
        StarSystem s = game.Systems.First(x => x.Owner == Owner.Alliance);
        var team = new List<Agent> { game.Characters.First(c => c.Owner == Owner.Empire && c.Existing) };
        var k = new OpenSWRController.Known(game, Owner.Empire);
        double Foil() => OpenSWRController.FoilChance(game, team, ai.CharacterMissions.KnownAt(game, k, s, true, null));
        double before = Foil();
        int day = game.Day;
        ai.Memory.MarkFoil(s, day);
        Assert.Equal(0.5, ai.Memory.FoilMark(s, day), 6);
        Assert.True(Foil() >= 0.5 && Foil() >= before);
        // Any objective at s.
        Assert.True(OpenSWRController.FoilChance(game, team,
            ai.CharacterMissions.KnownAt(game, k, s, false, null)) >= 0.5);
        ai.Memory.MarkFoil(s, day + 5);
        Assert.Equal(0.65, ai.Memory.FoilMark(s, day + 5), 6);
        Assert.Equal(0.65, ai.Memory.FoilMark(s, day + 5 + CovertMemory.FoilMarkDays - 1), 6);
        Assert.Equal(0, ai.Memory.FoilMark(s, day + 5 + CovertMemory.FoilMarkDays));
        for (int i = 0; i < 6; i++)
        {
            ai.Memory.MarkFoil(s, day + 6 + i);
        }

        // Capped.
        Assert.Equal(0.9, ai.Memory.FoilMark(s, day + 12), 6);
    }

    /// <summary>
    /// Version 3 minimum chance: no diplomacy or character subdue starts below MinChance (the member's attempt chance
    /// at the decision, from the side's view of the target); recalls (the recall command) of low-chance missions pass
    /// validation.
    /// </summary>
    [GameFact]
    public void DiplomacyAndSubdueOnlyAtTheMinimumChance()
    {
        int started = 0;
        int recalls = 0;
        int recallable = 0;
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            (GameState game, OpenSWRController? ai) = AllianceGame(side);
            while (game.Day < 250 && !game.GameOver)
            {
                int from = ai.Recorded().IssueTrace!.Count;
                game.Clock.Step(game);
                // The recall order exists for a repeating mission between attempts (phase 8) and is refused otherwise.
                foreach (Mission m in game.Missions.Where(m => m.Owner == side && m.Kind == MissionKind.Diplomacy
                    && m.CompletionStatus == MissionCompletion.None))
                {
                    OrderResult result = Orders.Validate(game,
                        new Command(CommandType.MissionOrder, side) { Targets = [(m, GroupMode.Object)] });
                    Assert.Equal(m.Phase == 8, result.Success);
                    if (result.Success)
                    {
                        recallable++;
                    }
                }
                var k = new OpenSWRController.Known(game, side);
                foreach ((Command c, OrderResult r) in ai.Recorded().IssueTrace!.Skip(from))
                {
                    if (c.Type == CommandType.MissionOrder)
                    { recalls++; Assert.True(r.Success); }
                    if (c.Type != CommandType.CreateMission || !r.Success
                        || Kind(c) is not (MissionKind.Diplomacy or MissionKind.SubdueUprising))
                    {
                        continue;
                    }
                    // The Empire's Imperial Commandos subdue without the gate: each waiting mission lowers the uprising
                    // incident roll.
                    if (Kind(c) == MissionKind.SubdueUprising && c.Targets[0].Target.Type == Refs.ImperialCommandos)
                    {
                        continue;
                    }

                    started++;
                    int chance = ai.CharacterMissions.Chance(game, k, Kind(c), (Agent)c.Targets[0].Target,
                        (StarSystem)c.ArgRef!);
                    Assert.True(chance >= MissionStep.MinChance,
                        $"day {game.Day}: {(uint)Kind(c)} at {c.ArgRef!.Ref} chance {chance}");
                }
            }
        }
        output.WriteLine($"diplomacy / subdue started {started}, recalls {recalls}, recallable checks {recallable}");
        Assert.True(started > 0);
        Assert.True(recallable > 0);
    }
}
