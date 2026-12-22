using System.Text.Json;
using System.Text.Json.Nodes;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;
using Xunit.Abstractions;

namespace OpenSWR.Tests;

/// <summary>Computer opponent swarm groups: idle fleets, stale targets, and the won-assault rule.</summary>
public class OpenSWRAiSwarmTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static (GameState Game, OpenSWRController Ai) Game(bool control, GameDefinitions? definitions = null)
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
            Opponent: ComputerOpponent.OpenSWR), definitions ?? Definitions);
        var ai = new OpenSWRController(Owner.Empire) { Recorder = new TestRecorder { IssueTrace = [] } };
        game.Controllers[Owner.Empire] = control ? ai : new HumanController(Owner.Empire);
        game.Controllers[Owner.Alliance] = control ? new ComputerController(Owner.Alliance) { Rand = _ => 0 }
            : new HumanController(Owner.Alliance);
        foreach (SideState s in game.Sides.Values)
        {
            s.Speed = 12;
        }

        game.BattleResults = _ => null;
        game.Clock.Step(game);
        return (game, ai);
    }

    // Change difficulty after setup and use one rules column for all three levels.
    static (GameState Game, OpenSWRController Ai) MatchedGame(int difficulty, GameDefinitions? definitions = null)
    {
        (GameState original, OpenSWRController ai) = Game(control: false, definitions);
        original.Clock.RunUntilDay(original, OpenSWRController.FreshDays + 3);
        using var save = new MemoryStream();
        SaveGame.Save(original, save);
        JsonNode data = JsonNode.Parse(save.ToArray())!;
        data["settings"]!["difficulty"] = difficulty;
        data["settings"]!["headToHead"] = true;
        using var matched = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(data));
        GameState game = SaveGame.Load(matched, definitions ?? Definitions, _ => _ => 0);
        game.Controllers[Owner.Empire] = ai;
        return (game, ai);
    }

    static Fleet AssaultFleet(GameState game, StarSystem at)
    {
        CapitalShipRecord row = game.Definitions.CapitalShips.Where(r => r.Empire != 0
            && r.TroopCapacity >= SwarmStep.SwarmTroops).OrderBy(r => r.Common.Ref).First();
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, at, completed: true);
        GameObject ship = Objects.Create(game, row.Common.Ref, Owner.Empire, fleet, completed: true);
        uint troop = game.Definitions.Troops.Where(t => t.Empire != 0).OrderBy(t => t.MaintenanceCost).First()
            .Common.Ref;
        for (int i = 0; i < SwarmStep.SwarmTroops; i++)
        {
            Objects.Create(game, troop, Owner.Empire, ship, completed: true);
        }

        game.Clock.Flush(game);
        return fleet;
    }

    static (GameState Game, OpenSWRController Ai, Fleet Fleet, StarSystem Target) Assault(
        int difficulty = 2, GameDefinitions? definitions = null)
    {
        (GameState game, OpenSWRController ai) = MatchedGame(difficulty, definitions);
        StarSystem at = game.Known.Coruscant!;
        StarSystem target = game.Systems.Where(s => s.Owner == Owner.Alliance && s.Explored
            && !s.Contents.OfType<Fleet>().Any(f => f.Existing)).OrderBy(s => Orders.Distance(at, s)).First();
        foreach (GameObject unit in target.Contents.Where(x => Family.IsTroop(x.Type)
            || Family.IsFighter(x.Type) || Family.Of(x.Type) is >= Families.IonCannon and < Families.Shipyard).ToList())
        {
            Objects.Destroy(game, unit, DestroyedReason.Scrapped);
        }
        Fleet fleet = AssaultFleet(game, at);
        ai.Swarm.AddSwarmGroup(target, at, fleet);
        Knowledge.Update(game, target, KnowledgeMode.Everything, ai.Side);
        return (game, ai, fleet, target);
    }

    static void Plan(GameState game, OpenSWRController ai, Claims? used = null)
    {
        List<StarSystem> enemies = [.. ai.Queries.EnemySystems(game)];
        ai.Swarm.SwarmAttack(game, new(game, ai.Side), used ?? new Claims(), enemies, enemies,
            _ => game.Known.Coruscant);
    }

    static (GameState Game, OpenSWRController Ai) Reload(GameState game)
    {
        using var save = new MemoryStream();
        SaveGame.Save(game, save);
        GameState loaded = OpenSWRAiFixture.Load(save.ToArray());
        var ai = (OpenSWRController)loaded.Controllers[Owner.Empire];
        ai.Recorder = new TestRecorder { IssueTrace = [] };
        return (loaded, ai);
    }

    static List<Command> Scouts(OpenSWRController ai, StarSystem target) =>
        [.. ai.Outbox.Where(c => c.Type == CommandType.CreateMission && c.ArgRef == target
            && OpenSWRAiFixture.Kind(c) is MissionKind.Espionage or MissionKind.Reconnaissance)];

    /// <summary>Expert waits for one real mission, including after reload, and uses the refreshed strength.</summary>
    [GameTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void ScoutBeforeAssault(int defenders)
    {
        (GameState game, OpenSWRController ai, Fleet fleet, StarSystem target) = Assault();
        game.Views[(target, ai.Side)].Updated = game.Views[(target, ai.Side)].DefensesUpdated = 2;
        int before = new OpenSWRController.Known(game, ai.Side).Strength(target, ai.Enemy);
        if (defenders > 0)
        {
            Defend(game, target, defenders);
        }
        Assert.False(Knowledge.IsLive(target, ai.Side));
        Assert.Equal(before, new OpenSWRController.Known(game, ai.Side).Strength(target, ai.Enemy));
        Plan(game, ai);
        Plan(game, ai);
        Assert.Empty(Moves(ai, fleet));
        Command scout = Assert.Single(Scouts(ai, target));
        Assert.Equal(MissionKind.Espionage, OpenSWRAiFixture.Kind(scout));
        Assert.True(Orders.Validate(game, scout).Success);
        (game, ai) = Reload(game);
        target = game.Systems.Single(s => s.Ref == target.Ref);
        fleet = ai.Queries.WarFleets(game).Single(f => f.Ref == fleet.Ref);
        Plan(game, ai);
        Assert.Single(Scouts(ai, target));
        ai.SubmitOutbox(game);
        game.Controllers[ai.Side] = new HumanController(ai.Side);
        game.Clock.Step(game);
        game.Controllers[ai.Side] = ai;
        (game, ai) = Reload(game);
        target = game.Systems.Single(s => s.Ref == target.Ref);
        fleet = ai.Queries.WarFleets(game).Single(f => f.Ref == fleet.Ref);
        game.Controllers[ai.Side] = new HumanController(ai.Side);
        Mission mission = Assert.Single(game.Missions, m => m.Owner == ai.Side && m.Objective == target);
        Assert.Equal(MissionTaskStatus.Pending, mission.TaskStatus);
        Plan(game, ai);
        Assert.Empty(Scouts(ai, target));
        Assert.Empty(Moves(ai, fleet));
        int deadline = game.Day + 120;
        while (mission.TaskStatus == MissionTaskStatus.Pending && mission.CompletionStatus == MissionCompletion.None
            && game.Day < deadline && !game.GameOver)
        {
            game.Clock.Step(game);
        }
        if (defenders == 4)
        {
            Assert.Equal(MissionCompletion.Foiled, mission.CompletionStatus);
            ai.Receive(game, ViewMessageType.CompletionStatus, mission, null, null);
            Assert.DoesNotContain(ai.Board.Groups, g => g.Target == target);
            Assert.True(ai.Attacks.Passed(target));
            AssertAlternateAttackAndRetry(game, ai, fleet, target);
            return;
        }
        Assert.Equal(MissionTaskStatus.Succeeded, mission.TaskStatus);
        Assert.True(ai.Queries.FreshDefenses(game, target));
        // Keep the post-scout strength decision to a single available fleet.
        Plan(game, ai, OtherFleets(game, ai, fleet));
        var known = new OpenSWRController.Known(game, ai.Side);
        Assert.Equal(defenders == 0,
            known.Strength(fleet, ai.Side) >= AttackStep.LaunchMargin * known.Strength(target, ai.Enemy));
        Assert.Equal(defenders > 0 ? 0 : 1, Moves(ai, fleet).Count(c => c.ArgRef == target));
    }

    static void Defend(GameState game, StarSystem target, int count)
    {
        uint type = game.Definitions.CapitalShips.Where(s => s.Alliance != 0)
            .MaxBy(s => s.TotalAttackStrength + s.ShieldStrength + s.Hull)!.Common.Ref;
        Fleet defense = OpenSWRAiFixture.NewFleet(game, type, target);
        for (int i = 1; i < count; i++)
        {
            Objects.Create(game, type, Owner.Alliance, defense, completed: true);
        }
        game.Clock.Flush(game);
    }

    /// <summary>Lower difficulties keep the existing stale attack, and a fresh report needs no scout.</summary>
    [GameTheory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void NoExtraScout(int difficulty, bool stale)
    {
        (GameState game, OpenSWRController ai, Fleet fleet, StarSystem target) = Assault(difficulty);
        if (stale)
        {
            game.Views[(target, ai.Side)].Updated = game.Views[(target, ai.Side)].DefensesUpdated = 2;
        }
        Plan(game, ai);
        Assert.Empty(Scouts(ai, target));
        Assert.Same(target, Assert.Single(Moves(ai, fleet)).ArgRef);
    }

    /// <summary>Incomplete intelligence needs a scout or the group passes the target for replanning.</summary>
    [GameTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void IncompleteReport(bool available)
    {
        (GameState game, OpenSWRController ai, Fleet fleet, StarSystem target) = Assault();
        game.Views[(target, ai.Side)].DefensesUpdated = 0;
        var used = new Claims();
        if (!available)
        {
            foreach (Agent agent in ai.CharacterMissions.SpecialForces(game).Concat(game.Characters))
            {
                used.Claim(agent);
            }
        }
        Plan(game, ai, used);
        Assert.Empty(Moves(ai, fleet));
        if (available)
        {
            Assert.Single(Scouts(ai, target));
            return;
        }
        Assert.Empty(Scouts(ai, target));
        Assert.True(ai.Attacks.Passed(target));
        Assert.DoesNotContain(ai.Board.Groups, g => g.Target == target);
        AssertAlternateAttackAndRetry(game, ai, fleet, target);
    }

    static void AssertAlternateAttackAndRetry(GameState game, OpenSWRController ai, Fleet fleet, StarSystem target)
    {
        var staging = (StarSystem)fleet.Container!;
        StarSystem alternate = game.Systems.Where(s => s != target && s != staging && s.Owner != ai.Side
                && !s.Contents.Any(x => x.Existing && (x is Fleet || Family.IsTroop(x.Type)))
                && Orders.TravelDays(game, staging, s, OpenSWRController.ReachSpeed) <= OpenSWRController.ReachDays)
            .MinBy(s => Orders.Distance(staging, s))!;
        alternate.Owner = Owner.Alliance;
        alternate.Populated = true;
        alternate.Support = 100;
        foreach (GameObject facility in target.Contents.Where(x => Family.IsFacility(x.Type)).ToList())
        {
            Objects.Destroy(game, facility, DestroyedReason.Scrapped);
        }
        game.Clock.Flush(game);
        Knowledge.Update(game, target, KnowledgeMode.Production, ai.Side);
        foreach (StarSystem other in game.Systems.Where(s => s != target && s != alternate && s.Owner == ai.Enemy))
        {
            other.Owner = Owner.Neutral;
            OpenSWRAiFixture.View(game, other, ai.Side, Owner.Neutral, 50);
        }

        void PlanAttack()
        {
            ai.DayDue();
            ai.Attacks.Attack(game, new(game, ai.Side), OtherFleets(game, ai, fleet),
                ai.Queries.Own(game).Where(s => s != staging).ToList(), ai.Queries.Sectors(game));
        }

        game.Controllers[ai.Side] = new HumanController(ai.Side);
        int passed = game.Day;
        PlanAttack();
        game.Clock.RunUntilDay(game, passed + SwarmStep.IdleDays + 1);
        Knowledge.Update(game, alternate, KnowledgeMode.Everything, ai.Side);
        PlanAttack();
        Command move = Assert.Single(Moves(ai, fleet));
        Assert.Same(alternate, move.ArgRef);
        Assert.True(Orders.Validate(game, move).Success);
        ai.SubmitOutbox(game);
        game.Clock.Step(game);
        Assert.Same(alternate, fleet.Container);

        // A second idle fleet is ready at the original base while the first is committed elsewhere.
        fleet = AssaultFleet(game, staging);
        PlanAttack();
        game.Clock.RunUntilDay(game, passed + 29);
        foreach (Fleet defender in target.Contents.OfType<Fleet>().Where(f => f.Existing).ToList())
        {
            Objects.Destroy(game, defender, DestroyedReason.Scrapped);
        }
        game.Clock.Flush(game);
        Knowledge.Update(game, target, KnowledgeMode.Everything, ai.Side);
        PlanAttack();
        Assert.True(ai.Attacks.Passed(target));
        Assert.Empty(Moves(ai, fleet));
        game.Clock.RunUntilDay(game, passed + 30);
        PlanAttack();
        Assert.False(ai.Attacks.Passed(target));
        Command retry = Assert.Single(Moves(ai, fleet));
        Assert.Same(target, retry.ArgRef);
        Assert.True(Orders.Validate(game, retry).Success);
    }

    static Claims OtherFleets(GameState game, OpenSWRController ai, Fleet lead, Fleet? partner = null)
    {
        var used = new Claims();
        foreach (Fleet fleet in ai.Queries.WarFleets(game).Where(f => f != lead && f != partner))
        {
            used.Claim(fleet);
        }
        return used;
    }

    /// <summary>A foiled assault scout uses the same mission and agents across a reload.</summary>
    [GameFact]
    public void ScoutRetryRespectsPivotReservationsAcrossReload()
    {
        (GameState game, OpenSWRController ai, Fleet fleet, StarSystem target) = Assault();
        var staging = (StarSystem)fleet.Container!;
        foreach (Agent force in ai.CharacterMissions.SpecialForces(game))
        {
            Objects.Destroy(game, force, DestroyedReason.Scrapped);
        }
        var forces = new List<Agent>();
        for (int i = 0; i < 6; i++)
        {
            forces.Add((Agent)Objects.Create(game, Refs.EspionageDroids, ai.Side, staging, completed: true));
        }
        Objects.Create(game, Refs.ProbeDroids, ai.Side, staging, completed: true);
        game.Clock.Flush(game);

        Character major = game.Characters.First(c => c.Owner == ai.Enemy
            && Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
            && Knowledge.Location(game, c, ai.Side) is StarSystem);
        Character agent = game.Characters.First(c => c.Owner == ai.Side && c.Usable && !c.Captured);
        ai.CharacterMissions.StartPivots(game,
            [new(MissionKind.Assassination, major, [agent], 200, 0.5, forces.Take(5).ToList())]);
        ai.CharacterMissions.ReserveForPivots(game, new(game, ai.Side), new Claims());
        Assert.Equal(6, ai.CharacterMissions.Reserved.Count);
        ai.CharacterMissions.MarkFoiledTarget(target, game.Day);
        game.Views[(target, ai.Side)].DefensesUpdated = 0;
        Assert.True(Knowledge.See(game, target, ai.Side).Explored);
        uint espionage = game.Definitions.Missions.First(m => Family.Of(m.Common.Ref) == (uint)MissionKind.Espionage)
            .Common.Ref;
        Assert.True(ai.Queries.MissionValid(game, espionage, [forces[0]], [forces[1]], target));
        (GameState loaded, OpenSWRController reloadedAi) = Reload(game);
        Assert.Empty(reloadedAi.CharacterMissions.Reserved);

        ai.Think(game);
        reloadedAi.Think(loaded);
        Command scout = Assert.Single(Scouts(ai, target));
        Command reloadedScout = Assert.Single(Scouts(reloadedAi, loaded.Systems.Single(s => s.Ref == target.Ref)));
        Assert.Equal(MissionKind.Reconnaissance, OpenSWRAiFixture.Kind(scout));
        Assert.Equal(OpenSWRAiFixture.Kind(scout), OpenSWRAiFixture.Kind(reloadedScout));
        Assert.Equal(scout.Targets.Select(x => x.Target.Ref), reloadedScout.Targets.Select(x => x.Target.Ref));
        Assert.Equal(scout.Decoys.Select(x => x.Ref), reloadedScout.Decoys.Select(x => x.Ref));
    }

    /// <summary>An inbound fleet does not excuse a blind departure, and an arrived fleet can still land.</summary>
    [GameTheory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void SiegeWithCommittedFleetStillScoutsBeforeNewDepartures(bool arrived, bool scoutAvailable)
    {
        (GameState game, OpenSWRController ai, Fleet fleet, StarSystem target) = Assault();
        foreach (StarSystem other in ai.Queries.EnemySystems(game).Where(s => s != target))
        {
            OpenSWRAiFixture.View(game, other, ai.Side, Owner.Neutral, 50);
        }
        var staging = (StarSystem)fleet.Container!;
        Fleet committed = AssaultFleet(game, staging);
        ai.Swarm.AddSwarmGroup(target, staging, committed);
        Claims used = OtherFleets(game, ai, fleet, committed);
        if (!scoutAvailable)
        {
            foreach (Agent agent in ai.CharacterMissions.SpecialForces(game).Concat(game.Characters))
            {
                used.Claim(agent);
            }
        }
        Fleets.Move(game, committed, target);
        game.Clock.Flush(game);
        if (arrived)
        {
            int travel = Orders.TravelDays(game, staging, target, Orders.Speed(game, committed));
            game.Controllers[ai.Side] = new HumanController(ai.Side);
            game.Clock.RunUntilDay(game, game.Day + travel + 1);
        }
        if (arrived)
        {
            var landing = new Command(CommandType.Assault, ai.Side)
            {
                ArgRef = target, Targets = [(committed, GroupMode.Object)],
            };
            OrderResult legal = Orders.Validate(game, landing);
            Assert.True(legal.Success, $"Expected a legal landing, got {legal}. Blockaded {target.Blockade}, "
                + $"fleet blockade {committed.Blockade}, usable {committed.Usable}.");
            // Arrival normally provides live intelligence. Freeze the report to exercise landing during a scout wait.
            target.LiveSides = SideSet.Only(target.Owner);
        }
        game.Views[(target, ai.Side)].DefensesUpdated = 0;
        Assert.False(ai.Queries.FreshDefenses(game, target));
        Plan(game, ai, used);
        Assert.Same(target, ai.Swarm.Siege);
        Assert.Empty(Moves(ai, fleet));
        Assert.Equal(scoutAvailable ? 1 : 0, Scouts(ai, target).Count);
        Assert.Equal(!scoutAvailable, ai.Attacks.Passed(target));
        bool LandingOrder() => ai.Outbox.Any(c => (c.Type == CommandType.Assault || c.Type.IsBombard())
            && c.ArgRef == target && c.Targets.Any(t => t.Target == committed));
        Assert.Equal(arrived, LandingOrder());
        if (!scoutAvailable)
        {
            game.Controllers[ai.Side] = new HumanController(ai.Side);
            int travel = Orders.TravelDays(game, staging, target, Orders.Speed(game, committed));
            game.Clock.RunUntilDay(game, game.Day + travel + 1);
            Plan(game, ai, used);
            Assert.Empty(Moves(ai, fleet));
            Assert.True(LandingOrder());
        }
    }

    /// <summary>A scout pass leaves the inbound fleet responsible for the landing even if siege status changes.</summary>
    [GameTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CommittedArrivalLandsAfterScoutPass(bool formerSiege, bool expired)
    {
        (GameState game, OpenSWRController ai, Fleet waiting, StarSystem target) = Assault();
        if (formerSiege)
        {
            foreach (StarSystem other in ai.Queries.EnemySystems(game).Where(s => s != target))
            {
                OpenSWRAiFixture.View(game, other, ai.Side, Owner.Neutral, 50);
            }
        }

        var staging = (StarSystem)waiting.Container!;
        Fleet committed = AssaultFleet(game, staging);
        ai.Swarm.AddSwarmGroup(target, staging, committed);
        Claims used = OtherFleets(game, ai, waiting, committed);
        foreach (Agent agent in ai.CharacterMissions.SpecialForces(game).Concat(game.Characters))
        {
            used.Claim(agent);
        }

        Fleets.Move(game, committed, target);
        game.Clock.Flush(game);
        game.Views[(target, ai.Side)].DefensesUpdated = 0;
        Plan(game, ai, used);
        Assert.Equal(formerSiege, ai.Swarm.Siege == target);
        Assert.True(ai.Attacks.Passed(target));
        Assert.DoesNotContain(ai.Board.Groups, g => g.Fleet == waiting.Ref);
        Assert.Empty(Moves(ai, waiting));

        (game, ai) = Reload(game);
        uint committedRef = committed.Ref;
        committed = ai.Queries.WarFleets(game).Single(f => f.Ref == committedRef);
        target = game.Systems.Single(s => s.Ref == target.Ref);
        game.Controllers[ai.Side] = new HumanController(ai.Side);
        int deadline = game.Day + (expired ? AttackStep.PassDays : OpenSWRController.ReachDays + 1);
        while ((committed.Enroute || (expired && game.Day < deadline)) && game.Day < deadline)
        {
            game.Clock.Step(game);
        }
        Assert.False(committed.Enroute);
        Assert.Same(target, committed.Container);
        if (formerSiege)
        {
            StarSystem second = game.Systems.First(s => s.Owner == ai.Enemy && s != target);
            Knowledge.Update(game, second, KnowledgeMode.Everything, ai.Side);
        }

        ai.DayDue();
        for (int i = 0; i < 2; i++)
        {
            ai.Attacks.Attack(game, new(game, ai.Side), OtherFleets(game, ai, committed), [], ai.Queries.Sectors(game));
            Assert.NotSame(target, ai.Swarm.Siege);
            Assert.Equal(!expired, ai.Attacks.Passed(target));
            Command landing = Assert.Single(ai.Outbox.Concat(game.Clock.PendingCommands),
                c => c.Type == CommandType.Assault && c.ArgRef == target);
            Assert.Same(committed, Assert.Single(landing.Targets).Target);
            Assert.True(Orders.Validate(game, landing).Success);
            ai.SubmitOutbox(game);
        }
    }
    static List<Command> Moves(OpenSWRController ai, Fleet fleet) =>
        [.. ai.Recorded().IssueTrace!.Where(t => t.Result.Success && t.Command.Type == CommandType.Move
            && t.Command.Targets.Any(x => x.Target == fleet)).Select(t => t.Command)];

    /// <summary>Only a recently observed exposed yard wins the tie in the fleet's actual move.</summary>
    [GameTheory]
    [InlineData(0, "fresh", false)]
    [InlineData(1, "fresh", true)]
    [InlineData(2, "fresh", true)]
    [InlineData(1, "age29", true)]
    [InlineData(2, "age30", true)]
    [InlineData(1, "guarded", false)]
    [InlineData(2, "guarded", false)]
    [InlineData(1, "stale", false)]
    [InlineData(2, "stale", false)]
    [InlineData(1, "partial", false)]
    [InlineData(2, "partial", false)]
    [InlineData(1, "hidden", true)]
    [InlineData(2, "hidden", true)]
    [InlineData(1, "farther", false)]
    [InlineData(2, "farther", false)]
    public void ShipyardBreaksOnlyDistanceTiesWithRecentDefenseIntel(int difficulty, string report, bool prefer)
    {
        (GameState game, OpenSWRController ai) = MatchedGame(difficulty);
        var pairs = from origin in ai.Queries.Own(game)
                    from targets in game.Systems.Where(s => !s.Populated && s.Owner == Owner.Neutral
                        && Orders.TravelDays(game, origin, s, OpenSWRController.ReachSpeed)
                            <= OpenSWRController.ReachDays).GroupBy(s => Orders.Distance(origin, s))
                    where targets.Count() >= 2
                    select new { Origin = origin, Targets = targets };
        var pair = pairs.First();
        StarSystem at = pair.Origin;
        var ordered = pair.Targets.OrderByDescending(s => ai.SystemValues.Value(game, s,
            SystemValues.HomeSector(game, ai.Side))).ThenBy(s => s.Key).ToList();
        StarSystem first = ordered[0];
        StarSystem yard = ordered[1];
        if (report == "farther")
        {
            first = game.Systems.First(s => !s.Populated && s.Owner == Owner.Neutral
                && Orders.Distance(at, s) < Orders.Distance(at, yard));
        }
        first.Owner = yard.Owner = Owner.Alliance;
        first.Populated = yard.Populated = true;
        first.Energy = yard.Energy = 8;
        uint type = game.Definitions.Facilities.First(f => Family.Of(f.Common.Ref) == Families.Shipyard).Common.Ref;
        GameObject facility = Objects.Create(game, type, Owner.Alliance, yard, completed: true);
        Fleet fleet = AssaultFleet(game, at);
        Knowledge.Update(game, first, KnowledgeMode.Everything, ai.Side);
        Knowledge.Update(game, yard, report == "partial" ? KnowledgeMode.Production : KnowledgeMode.Military, ai.Side);
        if (report == "stale")
        {
            game.Views[(yard, ai.Side)].DefensesUpdated = 2;
            Knowledge.Update(game, yard, KnowledgeMode.Support, ai.Side);
        }
        if (report is "age29" or "age30")
        {
            int age = report == "age29" ? 29 : 30;
            game.Views[(yard, ai.Side)].DefensesUpdated = game.Day - age;
        }
        if (report is "hidden" or "guarded")
        {
            OpenSWRAiFixture.NewFleet(game, game.Definitions.CapitalShips.First(s => s.Alliance != 0).Common.Ref, yard);
            game.Clock.Flush(game);
            if (report == "guarded")
            {
                Knowledge.Update(game, yard, KnowledgeMode.Everything, ai.Side);
            }
        }
        var known = new OpenSWRController.Known(game, ai.Side);
        Assert.Contains(known.Contents(yard), v => v.Object == facility);
        Assert.Equal(report == "guarded", known.HasFleets(yard, Owner.Alliance));
        ai.Swarm.AddSwarmGroup(at, at, fleet);
        ai.Swarm.SwarmAttack(game, known, new Claims(), [first, yard], [first, yard], _ => at);
        Assert.Same(prefer ? yard : first, Assert.Single(Moves(ai, fleet)).ArgRef);
    }

    /// <summary>
    /// Rules 1 and 2: an idle fleet past IdleDays forms a group of its own; a target is shared by at most
    /// MaxShareGroups groups (the Empire: a fleet whose troop room fits shares a target whose holder's does not), the
    /// HQ siege target aside.
    /// </summary>
    [GameFact]
    public void IdleFleetsFormGroupsWithTheirOwnTargets()
    {
        (GameState game, OpenSWRController? ai) = Game(control: true);
        int most = 0;
        while (game.Day < 150 && !game.GameOver)
        {
            game.Clock.Step(game);
            List<AttackGroup> groups = ai.Board.Groups;
            most = Math.Max(most, groups.Count);
            StarSystem? siege = ai.Swarm.UpdateSiegeTarget(game);
            Assert.All(groups.Where(g => g.Target != siege).GroupBy(g => g.Target),
                t => Assert.InRange(t.Count(), 1, SwarmStep.MaxShareGroups));
            Assert.All(groups, g => Assert.NotNull(g.Fleet));
        }
        output.WriteLine($"most groups at once {most}");
        Assert.True(most >= 1);
    }

    /// <summary>Rule 2: a stale target is accepted at the median enemy fleet strength seen, refused below.</summary>
    [GameFact]
    public void StaleTargetAtTheMedian()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        ai.Swarm.SawEnemyFleets(game.Day, 100, 200, 300);
        Assert.Equal(200, ai.Swarm.MedianEnemyFleet);
        Assert.True(ai.Swarm.SwarmStaleAccept(200));
        Assert.False(ai.Swarm.SwarmStaleAccept(199));
    }

    /// <summary>
    /// An unscouted enemy system is stale, not fresh, so on day 2 a loaded swarm fleet weaker than the median enemy
    /// fleet does not launch there.
    /// </summary>
    [GameFact]
    public void WeakFleetWaitsAtAnUnscoutedTarget()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        game.Controllers[Owner.Empire] = ai;
        StarSystem target = game.Systems.Where(s => s.Owner == Owner.Alliance && ai.Queries.Unscouted(game, s))
            .OrderBy(s => s.Key).First();
        StarSystem at = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => Orders.Distance(s, target))
            .First();
        Fleet fleet = AssaultFleet(game, at);
        ai.Swarm.AddSwarmGroup(target, at, fleet);
        var k = new OpenSWRController.Known(game, Owner.Empire);
        // The median enemy fleet: far stronger.
        ai.Swarm.SawEnemyFleets(game.Day - 1, 10 * k.Strength(fleet, Owner.Empire));
        ai.Think(game);
        var launches = ai.Recorded()
            .IssueTrace!.Where(t => t.Result.Success && t.Command.ArgRef == target
            && t.Command.Targets.Any(x => x.Target == fleet)).ToList();
        output.WriteLine($"target {Family.Of(target.Ref)}:{SdRef.IndexOf(target.Ref)} from {Family.Of(at.Ref)}:{SdRef.IndexOf(at.Ref)}, fleet strength {k.Strength(fleet, Owner.Empire)}, median {ai.Swarm.MedianEnemyFleet}, launches {launches.Count}");
        Assert.Empty(launches);
    }

    /// <summary>
    /// Rule 4: after a won assault 2 troops stay (the rest re-embark) and the group moves on to the next target.
    /// </summary>
    [GameFact]
    public void WonAssaultLeavesTwoAndMovesOn()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        // The "taken" system: an own system the fleet sits at, with 5 own troops.
        StarSystem taken = game.Systems.Where(s => s.Owner == Owner.Empire).OrderBy(s => s.Key).First();
        uint troopType = game.Definitions.Troops.First(t => t.Empire != 0).Common.Ref;
        foreach (GameObject t in taken.Contents.Where(x => Family.IsTroop(x.Type) && x.Owner == Owner.Empire).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        for (int i = 0; i < 5; i++)
        {
            Objects.Create(game, troopType, Owner.Empire, taken, completed: true);
        }

        uint ship = game.Definitions.CapitalShips.Where(r => r.Empire != 0 && r.TroopCapacity >= 2)
            .OrderBy(r => r.MaintenanceCost).First().Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, taken, completed: true);
        GameObject x0 = Objects.Create(game, ship, Owner.Empire, fleet, completed: true);
        Objects.Create(game, troopType, Owner.Empire, x0, completed: true);
        game.Clock.Flush(game);
        // 5 - 2 stay.
        Assert.Equal(3, ai.Swarm.SwarmSpareForTest(game, taken).Count);
        // The group's target was taken (now own).
        ai.Swarm.AddSwarmGroup(taken, taken, fleet);
        ai.SystemValues.RefreshValues(game);
        ai.DayDue();
        var k = new OpenSWRController.Known(game, Owner.Empire);
        ai.Attacks.Attack(game, k, new Claims(), [], ai.Queries.Sectors(game));
        AttackGroup g = Assert.Single(ai.Board.Groups, x => x.Fleet == fleet.Ref);
        output.WriteLine(
            $"staging {g.Staging?.Ref}, next target {Family.Of(g.Target.Ref)}:{SdRef.IndexOf(g.Target.Ref)}");
        Assert.Same(taken, g.Staging);
        Assert.NotSame(taken, g.Target);
        Assert.Equal(Owner.Alliance, Knowledge.See(game, g.Target, Owner.Empire).Owner);
    }

    /// <summary>
    /// The measurement changes nothing: the same orders for 120 days with no recorder and with every log on.
    /// </summary>
    [GameFact]
    public void MeasurementChangesNothing()
    {
        List<string> Orders(bool measure)
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 2, 0, 0, 532947196,
                Opponent: ComputerOpponent.OpenSWR), Definitions);
            var ai = new OpenSWRController(Owner.Empire) { Recorder = measure ? TestRecorder.AllOn() : null };
            game.Controllers[Owner.Empire] = ai;
            game.Controllers[Owner.Alliance] = new ComputerController(Owner.Alliance) { Rand = _ => 0 };
            foreach (SideState s in game.Sides.Values)
            {
                s.Speed = 12;
            }

            game.BattleResults = _ => null;
            var orders = new List<string>();
            game.Clock.Executed += (c, r) =>
            {
                if (c.Side == Owner.Empire && c.Type is not (CommandType.TickToken or CommandType.GameSpeed))
                {
                    orders.Add($"{c.Type} {string.Join(",", c.Targets.Select(x => x.Target.Ref))} {c.ArgRef?.Ref} {string.Join(",", c.Fields)} {r.Success}");
                }
            };
            while (game.Day < 120 && !game.GameOver)
            {
                game.Clock.Step(game);
            }

            return orders;
        }
        List<string> off = Orders(false);
        Assert.NotEmpty(off);
        Assert.Equal(off, Orders(true));
    }

    /// <summary>
    /// Assault troops: a swarm base's spare troops leave highest attack strength first, and the assault pick is a buildable troop with at least the cheapest troop's attack strength.
    /// </summary>
    [GameFact]
    public void SpareTroopsLeaveStrongestFirst()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        StarSystem s = game.Systems.Where(x => x.Owner == Owner.Empire).OrderBy(x => x.Key).First();
        foreach (GameObject t in s.Contents.Where(x => Family.IsTroop(x.Type)).ToList())
        {
            Objects.Destroy(game, t, DestroyedReason.Scrapped);
        }

        var types = Definitions.Troops.Where(t => t.Empire != 0).OrderBy(t => t.AttackStrength)
            .ThenBy(t => t.Common.Ref).ToList();
        for (int i = 0; i < 6; i++)
        {
            Objects.Create(game, types[0].Common.Ref, Owner.Empire, s, completed: true);
        }

        for (int i = 0; i < 2; i++)
        {
            Objects.Create(game, types[^1].Common.Ref, Owner.Empire, s, completed: true);
        }

        game.Clock.Flush(game);
        uint Attack(GameObject t) => Definitions.Troops.First(r => r.Common.Ref == t.Type).AttackStrength;
        List<GameObject> on = ai.Swarm.SwarmSpareForTest(game, s);
        Assert.NotEmpty(on);
        Assert.Equal(types[^1].AttackStrength, Attack(on[0]));
        Assert.Equal(on.Select(Attack).OrderByDescending(a => a), on.Select(Attack));
        uint cheapest = Research.Buildable(game, Owner.Empire, Families.TrainingFacility)
            .Where(r => Family.IsTroop(r.Common.Ref))
            .OrderBy(r => game.MaintenanceCost(r.Common.Ref)).First().Common.Ref;
        SdRecord? pick = ai.Doctrine.BestFor(game, UnitKind.Troop, UnitRole.Assault, int.MaxValue);
        Assert.NotNull(pick);
        output.WriteLine($"assault pick {pick!.Common.Ref}, cheapest {cheapest}");
        Assert.True(pick.GetOrZero(SdField.TroopAttackStrength) >= Definitions.Troops.First(r
            => r.Common.Ref == cheapest).AttackStrength);
    }

    /// <summary>
    /// AssaultPrice, from the base install's troop stats: the Empire's best assault troop defends at least half as well
    /// per maintenance as its best garrison troop (assault troops garrison), the Alliance's does not.
    /// </summary>
    [GameFact]
    public void AssaultTroopGarrisonsFromStats()
    {
        GameState game = OpenSWRAiFixture.NewGame(874334749, Owner.Empire);
        game.Clock.Step(game);
        var empire = new OpenSWRController(Owner.Empire);
        var alliance = new OpenSWRController(Owner.Alliance);
        Assert.True(empire.Doctrine.AssaultTroopGarrisons(game));
        Assert.False(alliance.Doctrine.AssaultTroopGarrisons(game));
    }

    /// <summary>
    /// Generals: an attack group fleet at a system with a free character that can be a general and leads better than it
    /// negotiates or spies takes that minor character aboard as its general; a diplomat (diplomacy above leadership) or
    /// a major character is never taken.
    /// </summary>
    [GameFact]
    public void GroupFleetTakesAGeneral()
    {
        (GameState game, OpenSWRController? ai) = Game(control: false);
        int Skill(Character c, int s) => Missions.Enhanced(game, c, s);
        Character c = game.Characters.Where(c => c.Owner == Owner.Empire && c.Definition.CanBeGeneral != 0
            && Missions.Location(c) is StarSystem && Family.Of(c.Type) >= Families.MinorCharacter
                && Skill(c, SkillIndex.Leadership) >= Skill(c, SkillIndex.Diplomacy)
                    && Skill(c, SkillIndex.Leadership) >= Skill(c, SkillIndex.Espionage))
            .OrderBy(c => c.Key).First();
        var at = (StarSystem)Missions.Location(c)!;
        var others = at.Contents.OfType<Character>()
            .Where(x => x.Owner == Owner.Empire
            && (Skill(x, SkillIndex.Diplomacy) > Skill(x, SkillIndex.Leadership)
            || Family.Of(x.Type) < Families.MinorCharacter)).ToList();
        uint plain = Definitions.CapitalShips.Where(r => r.Empire != 0).OrderBy(r => r.MaintenanceCost).First()
            .Common.Ref;
        var fleet = (Fleet)Objects.Create(game, Refs.Fleet, Owner.Empire, at, completed: true);
        Objects.Create(game, plain, Owner.Empire, fleet, completed: true);
        game.Clock.Flush(game);
        Assert.False(SwarmStep.HasGeneral(fleet));
        ai.Swarm.AssignGenerals(game, new Claims(), [fleet]);
        foreach (Command command in ai.Recorded().IssueTrace!.Select(x => x.Command))
        {
            game.Clock.Submit(command);
        }

        for (int i = 0; i < 24 && !SwarmStep.HasGeneral(fleet); i++)
        {
            game.Clock.Step(game);
        }

        output.WriteLine($"general {c.Key} leadership {Skill(c, SkillIndex.Leadership)}, kind {c.CommandKind}");
        Assert.True(SwarmStep.HasGeneral(fleet));
        Assert.All(others, x => Assert.Equal(0, x.CommandKind));
    }
}
