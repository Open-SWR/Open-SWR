using OpenSWR.Sim;
using static OpenSWR.Tests.TestDraws;

namespace OpenSWR.Tests;

/// <summary>
/// State / Captured polarity and hooks, capture paths, holding (the holding hook), escape check, release paths, jails.
/// </summary>
public class PrisonerTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196), Definitions);

    /// <summary>
    /// A placed, Usable major character of the side, off mission, with Combat 100 (injury check q = 1).
    /// </summary>
    static Character Major(GameState game, Owner side, int skip = 0)
    {
        Character c = game.Characters.Where(c => c.Owner == side && c.Placed && c.Usable && !c.OnMission
            && Family.Of(c.Type) < Families.MinorCharacter).Skip(skip).First();
        c.Skills[SkillIndex.Combat] = 100;
        return c;
    }

    static List<(string Site, int N, int Result)> Trace(GameState game) => game.Random.Trace = [];

    /// <summary>
    /// Captured = (State = Captured). The state hook runs only on change.
    /// </summary>
    [GameFact]
    public void StatePolarityAndHooks()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        Assert.Equal((PrisonerState.Free, false), (c.State, c.Captured));
        Assert.Equal(Owner.Alliance, Prisoners.NaturalSide(game, c));

        // Free gives Released: a change, still not captured.
        Prisoners.Release(game, c);
        Assert.Equal((PrisonerState.Released, false, Owner.Alliance), (c.State, c.Captured, c.Owner));
        Assert.True(c.Autorouting);

        List<(string Site, int N, int Result)> draws = Trace(game);
        Prisoners.Capture(game, c, null);
        Assert.Equal((PrisonerState.Captured, true, Owner.Empire, true), (c.State, c.Captured, c.Owner, c.CanEscape));
        Assert.Equal(DrawSite.Injury, draws[0].Site);
        // Timer start roll(1000).
        Assert.Equal((DrawSite.Timer, 1001), (draws[^1].Site, draws[^1].N));
        TimerSlot slot = game.Timers[(TimerType.Escape, c.Ref)];
        Assert.Equal((true, 100, 1000), (slot.Active, slot.Base, slot.Variance));

        Prisoners.Escape(game, c);
        Assert.Equal((PrisonerState.Escaped, false, Owner.Alliance, false, false),
            (c.State, c.Captured, c.Owner, c.CanEscape, slot.Active));
        Objects.ClearAutorouting(game, c);
        // Escaped gives Escaped: no hook.
        Prisoners.Escape(game, c);
        Assert.False(c.Autorouting);
    }

    /// <summary>
    /// A capture by a capital ship: injury check, State Captured, Captor. The holding hook moves the prisoner aboard
    /// and clears Autorouting and the Captor. Freed aboard the enemy ship, it autoroutes: the grouping sends it home
    /// with an Autorouting mission kind (MissionKind.Autorouting).
    /// </summary>
    [GameFact]
    public void HeldAboardTheCapturingShip()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        GameObject ship = coruscant.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire && f.Usable)
            .SelectMany(f => f.Contents).First(x => Family.IsCapitalShip(x.Type));
        Character c = Major(game, Owner.Alliance);
        coruscant.Add(c);
        game.Clock.Flush(game);

        Prisoners.Capture(game, c, ship);
        Assert.Equal((ship, true), (c.Captor, c.Autorouting));
        game.Clock.Flush(game);
        Assert.Equal((ship, null, false, true), (c.Container, c.Captor, c.Autorouting, c.Captured));

        int serial = (int)game.Clock.Serial;
        Prisoners.Escape(game, c);
        Assert.True(c.Autorouting);
        game.Clock.Flush(game);
        // The enemy ship, its fleet and Coruscant refuse the freed agent, so its destination is a system of its side.
        Mission m = c.Mission!;
        Assert.Equal((Owner.Alliance, false), (c.Owner, c.Autorouting));
        Assert.Equal((coruscant, Owner.Alliance, MissionCompletion.None, c),
            (m.Origin, m.Objective!.Owner, m.CompletionStatus, m.Leader));
        Assert.Equal((Refs.AutoroutingMission, Owner.Alliance, true, false, EncounterCodes.Standard),
            (m.Type, m.Owner, m.Mandatory, m.ImpliedTeam, m.Encounters));
        Assert.True(game.Clock.Serial > serial);
    }

    /// <summary>
    /// A prisoner aboard a ship destroyed in battle is released and goes adrift. The grouping re-parents it into the
    /// ship's system (enemy-owned) and creates an Adrift mission (MissionKind.Adrift) (Adrift encounter codes). Aboard
    /// a scrapped ship (DestroyedReason Scrapped) it only autoroutes and stays Captured.
    /// </summary>
    [GameFact]
    public void PrisonerAboardDestroyedShipGoesAdrift()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        var ships = coruscant.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire && f.Usable)
            .SelectMany(f => f.Contents).Where(x => Family.IsCapitalShip(x.Type)).ToList();
        Character c = Major(game, Owner.Alliance);
        ships[0].Add(c);
        Prisoners.Capture(game, c, ships[0]);
        game.Clock.Flush(game);
        Assert.Equal((ships[0], true), (c.Container, c.Captured));

        GameObject? fleet = ships[0].Container;
        Objects.Destroy(game, ships[0], DestroyedReason.Battle);
        Assert.Equal((true, PrisonerState.Released, Owner.Alliance), (c.Adrift, c.State, c.Owner));
        // Stays in its fleet until its final move (priority 2456).
        Assert.Equal(fleet, ships[0].Container);
        game.Clock.Flush(game);
        // The final move once the prisoner left.
        Assert.Same(game.Staging, ships[0].Container);
        // Origin = Coruscant: re-parented there; its encounters there are not checked here.
        Mission m = game.Missions[^1];
        Assert.Equal((false, false), (c.Adrift, c.Autorouting));
        Assert.Equal((Refs.AdriftMission, Owner.Alliance, EncounterCodes.Adrift, coruscant, true),
            (m.Type, m.Owner, m.Encounters, m.Origin, m.Mandatory));

        Character d = Major(game, Owner.Alliance);
        ships[1].Add(d);
        Prisoners.Capture(game, d, ships[1]);
        game.Clock.Flush(game);
        Objects.Destroy(game, ships[1], DestroyedReason.Scrapped);
        Assert.Equal((false, true, true), (d.Adrift, d.Captured, d.Autorouting));
    }

    /// <summary>
    /// An autorouting agent in its own side's territory just stops: flags cleared, no mission.
    /// </summary>
    [GameFact]
    public void AutoroutingInOwnTerritoryStops()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        Objects.SetParent(game, c, game.Known.Yavin!);
        game.Clock.Flush(game);
        int missions = game.Missions.Count;
        Objects.SetAutorouting(game, c);
        game.Clock.Flush(game);
        Assert.Equal((false, null, missions), (c.Autorouting, c.Mission, game.Missions.Count));
    }

    /// <summary>
    /// A killed member leaves its mission through the remove request, then the phase check (status 5).
    /// </summary>
    [GameFact]
    public void KilledMemberLeavesThroughRemoveRequest()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        Mission m = Missions.Create(game, type, Owner.Alliance, game.Known.Coruscant!, [c], [], 0, mandatory: false);
        c.ResignRequest = true;
        Objects.Destroy(game, c, DestroyedReason.Killed);
        Assert.Equal((true, false, m), (c.RemoveRequest, c.ResignRequest, c.Mission));
        game.Clock.Flush(game);
        Assert.Equal((null, false, MissionCompletion.NoTeam), (c.Mission, m.Team.Contains(c), m.CompletionStatus));
    }

    /// <summary>
    /// Injury hook gives Healing in own territory. A parent change into enemy territory clears CanHeal ( gives
    /// Healing). FastHeal = Force &gt;= the Force general parameter from the Force hook, and a drop to 0 does not
    /// change it.
    /// </summary>
    [GameFact]
    public void HealTriggers()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        Objects.SetParent(game, c, game.Known.Yavin!);
        Prisoners.SetInjury(game, c, 3);
        Assert.Equal((true, true), (c.CanHeal, c.Healing));
        Assert.True(game.Timers[(TimerType.Heal, c.Ref)].Active);
        Objects.SetParent(game, c, game.Known.Coruscant!);
        Assert.Equal((false, false, false), (c.CanHeal, c.Healing, game.Timers[(TimerType.Heal, c.Ref)].Active));

        (c.ForceRank, c.ForceBonus) = (game.Rules.FastHealForce, 0);
        Prisoners.ForceChanged(game, c);
        Assert.True(c.FastHeal);
        (c.ForceRank, c.ForceBonus) = (0, 0);
        Prisoners.ForceChanged(game, c);
        Assert.True(c.FastHeal);
    }

    /// <summary>
    /// A minor killed by the capture's injury check (chance(100), roll(100), roll(29), death chance(25)) is not
    /// captured.
    /// </summary>
    [GameFact]
    public void KilledMinorIsNotCaptured()
    {
        GameState game = Game();
        Character c = game.Characters.First(c => Family.Of(c.Type) is >= Families.MinorCharacter
            and < Families.SpecialForce);
        // q = 100.
        c.Skills[SkillIndex.Combat] = 0;
        while (true)
        {
            var clone = new GameRandom(game.Random.State);
            if (clone.Chance(100) && clone.Roll(100) + clone.Roll(29) >= 0 && clone.Chance(25))
            {
                break;
            }

            game.Random.Percent();
        }
        Prisoners.Capture(game, c, null);
        Assert.Equal((true, DestroyedReason.Killed, PrisonerState.Free, false),
            (c.Destroyed, c.DestroyedReason, c.State, c.Captured));
    }

    /// <summary>
    /// A special force's DestroyedReason is 9.
    /// </summary>
    [GameFact]
    public void CapturedSpecialForceIsDestroyed()
    {
        GameState game = Game();
        var force = (Agent)Objects.Create(game, Definitions.SpecialForces[0].Common.Ref, Owner.Alliance,
            game.Known.Yavin!, completed: true);
        Prisoners.Capture(game, force, null);
        Assert.Equal(DestroyedReason.SpecialForceCaptured, force.DestroyedReason);
    }

    /// <summary>
    /// Abduction success captures the target for the abductor. The holding hook puts it with the abductor (joining the
    /// abduction's Captured list). The abduction then ends with status 6 (its target is Captured).
    /// </summary>
    [GameFact]
    public void AbductionCapturesTheTarget()
    {
        GameState game = Game();
        var vader = (Character)game.Known.Vader!;
        vader.Skills[SkillIndex.Combat] = 1000;
        Character target = Major(game, Owner.Alliance);
        target.Skills[SkillIndex.Combat] = 0;
        vader.System!.Add(target);
        game.Clock.Flush(game);
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Abduction).Common.Ref;
        Mission m = Missions.Create(game, type, Owner.Empire, target, [vader], [], 0, mandatory: false);
        NextChanceSucceeds(game, Missions.Probability(game, m, vader)!.Value);

        Missions.Execute(game, m);
        Assert.Equal((MissionTaskStatus.Succeeded, PrisonerState.Captured, vader, Owner.Empire),
            (m.TaskStatus, target.State, target.Captor, target.Owner));
        game.Clock.Flush(game);
        Assert.Equal((vader.Container, null, true), (target.Container, target.Captor, target.Captured));
        Assert.Equal(MissionCompletion.ObjectiveInvalid, m.CompletionStatus);
    }

    /// <summary>
    /// Rescue success: State Rescued, owner back to the natural side.
    /// </summary>
    [GameFact]
    public void RescueFreesTheTarget()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        Character prisoner = Major(game, Owner.Alliance);
        Character rescuer = Major(game, Owner.Alliance, skip: 1);
        rescuer.Skills[SkillIndex.Combat] = 1000;
        coruscant.Add(prisoner);
        coruscant.Add(rescuer);
        Prisoners.Capture(game, prisoner, null);
        game.Clock.Flush(game);
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Rescue).Common.Ref;
        Mission m = Missions.Create(game, type, Owner.Alliance, prisoner, [rescuer], [], 0, mandatory: false);
        NextChanceSucceeds(game, Missions.Probability(game, m, rescuer)!.Value);

        Missions.Execute(game, m);
        Assert.Equal((MissionTaskStatus.Succeeded, PrisonerState.Rescued, false, Owner.Alliance),
            (m.TaskStatus, prisoner.State, prisoner.Captured, prisoner.Owner));
    }

    /// <summary>
    /// Key = EnhCombat + EnhEsp - guard average EnhancedCombat - guard troops. ESCAPETB threshold lookup.
    /// </summary>
    [GameFact]
    public void EscapeKeyAndChance()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        Character c = Major(game, Owner.Alliance);
        coruscant.Add(c);
        Prisoners.Capture(game, c, null);
        game.Clock.Flush(game);
        var guards = coruscant.Contents.OfType<Character>().Where(g => g.Usable && g.Owner == Owner.Empire
            && !g.Captured && Family.Of(g.Type) < Families.SpecialForce).ToList();
        int a4 = guards.Count == 0 ? 0 : guards.Sum(g => Missions.Enhanced(game, g, SkillIndex.Combat)) / guards.Count;
        int a5 = coruscant.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == Owner.Empire);
        Assert.Equal(coruscant, c.Container);
        Assert.Equal(Missions.Enhanced(game, c, SkillIndex.Combat)
            + Missions.Enhanced(game, c, SkillIndex.Espionage) - a4 - a5, Prisoners.EscapeKey(game, c));
        Assert.Equal([1, 2, 5, 10, 10, 30, 30],
            new[] { -50, -49, -11, 10, 16, 50, 200 }.Select(k => Prisoners.EscapeChance(game, k)));
    }

    /// <summary>Disabling escape rolls leaves explicit releases available.</summary>
    [GameFact]
    public void RandomEscapesOff()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Empire, 1, 0, 0, 532947196,
            NoRandomPrisonerEscapes: true), Definitions);
        Character c = Major(game, Owner.Alliance);
        game.Known.Coruscant!.Add(c);
        Prisoners.Capture(game, c, null);
        game.Clock.Flush(game);
        List<(string Site, int N, int Result)> draws = Trace(game);
        Prisoners.EscapeTimer(game, c);
        game.Clock.Flush(game);
        Assert.DoesNotContain(draws, d => d.Site == DrawSite.Escape);
        Assert.True(c.Captured);
        Assert.False(c.EscapeRequest);
        Prisoners.Release(game, c);
        Assert.False(c.Captured);
    }

    /// <summary>
    /// A successful check sets EscapeRequest. The gate needs not OnMission and is rerun when OnMission clears.
    /// </summary>
    [GameFact]
    public void EscapeRequestWaitsForTheGate()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        game.Known.Coruscant!.Add(c);
        Prisoners.Capture(game, c, null);
        game.Clock.Flush(game);
        c.Skills[SkillIndex.Espionage] = 1000;
        c.OnMission = true;
        NextChanceSucceeds(game, Prisoners.EscapeChance(game, Prisoners.EscapeKey(game, c)));
        List<(string Site, int N, int Result)> draws = Trace(game);
        Prisoners.EscapeCheck(game, c);
        Assert.Equal([DrawSite.Escape], draws.Select(d => d.Site));
        Assert.Equal((true, PrisonerState.Captured), (c.EscapeRequest, c.State));
        c.OnMission = false;
        Prisoners.EscapeGate(game, c);
        Assert.Equal((false, PrisonerState.Escaped, Owner.Alliance), (c.EscapeRequest, c.State, c.Owner));
    }

    /// <summary>
    /// Owner check: a prisoner under a parent of another side is released (State Released). A lost holding ship sets
    /// Adrift and releases.
    /// </summary>
    [GameFact]
    public void ReleasedByOwnerCheckAndParentLoss()
    {
        GameState game = Game();
        StarSystem yavin = game.Known.Yavin!;
        Character c = Major(game, Owner.Alliance);
        Prisoners.Capture(game, c, null);
        yavin.Add(c);
        Prisoners.OwnerCheck(game, c);
        Assert.Equal((PrisonerState.Released, Owner.Alliance), (c.State, c.Owner));

        GameObject ship = game.Created.First(x => Family.IsCapitalShip(x.Type) && x.Owner == Owner.Empire && x.Usable);
        Prisoners.Capture(game, c, null);
        ship.Add(c);
        Objects.Destroy(game, ship, DestroyedReason.Battle);
        Fleets.DeploymentCheck(game, c);
        Assert.Equal((true, PrisonerState.Released, false), (c.Adrift, c.State, c.Captured));
    }

    /// <summary>
    /// No destination: a free member is captured, a prisoner is released. If nothing is found, the member is captured
    /// again and sent to the jail of its (captor-side) owner. Autorouting is cleared.
    /// </summary>
    [GameFact]
    public void NoDestinationGoesToJail()
    {
        GameState game = Game();
        // The mission fallback finds nothing before the game-ready flag.
        game.Ready = false;
        Character luke = Major(game, Owner.Alliance);
        GameObject jail = Prisoners.NoDestination(game, luke);
        Assert.Equal(Prisoners.EmpireJail, jail.Ref);
        Assert.Equal((PrisonerState.Captured, Owner.Empire, false), (luke.State, luke.Owner, luke.Autorouting));
        // Autorouting mission for the member alone, owner = its current owner, ImpliedTeam = its Captured flag.
        Mission m = luke.Mission!;
        Assert.Equal((Refs.AutoroutingMission, Owner.Empire, jail, true, true, true),
            (m.Type, m.Owner, m.Objective, m.ImpliedTeam, m.Mandatory, m.Captured.Contains(luke)));
        // ImpliedTeam: no status 5 without a Team member.
        Assert.Equal(MissionCompletion.None, m.CompletionStatus);

        Character other = Major(game, Owner.Alliance);
        Prisoners.Capture(game, other, null);
        // Released, then captured again.
        Assert.Equal(Prisoners.EmpireJail, Prisoners.NoDestination(game, other).Ref);
        Assert.Equal(PrisonerState.Captured, other.State);
        Character vader = game.Known.Vader!;
        vader.Skills[SkillIndex.Combat] = 100;
        Assert.Equal(Prisoners.AllianceJail, Prisoners.NoDestination(game, vader).Ref);
    }

    /// <summary>
    /// Freed in own territory with an injury: Healing gives timer (Base general parameter = 1). The action heals 1.
    /// </summary>
    [GameFact]
    public void HealingAfterRelease()
    {
        GameState game = Game();
        Character c = Major(game, Owner.Alliance);
        game.Known.Yavin!.Add(c);
        Prisoners.Capture(game, c, null);
        c.Injury = 5;
        Prisoners.Release(game, c);
        Assert.True(c.Healing);
        Assert.Equal((true, 1),
            (game.Timers[(TimerType.Heal, c.Ref)].Active, game.Timers[(TimerType.Heal, c.Ref)].Base));
        Prisoners.Heal(game, c);
        Assert.Equal(4, c.Injury);
    }

    /// <summary>
    /// Capital ships and fleets refuse every category of another owner, and Destroyed or Enroute containers, under
    /// every command type. (Base acceptance.).
    /// </summary>
    [GameFact]
    public void ShipAcceptanceChecksOwnerAndState()
    {
        GameState game = Game();
        GameObject ship = game.Created.First(x => Family.IsCapitalShip(x.Type) && x.Owner == Owner.Empire && x.Usable);
        Character vader = game.Known.Vader!;
        Assert.True(Fleets.CanPlace(game, ship, vader.Type, Owner.Empire, CommandType.CreateMoveMission));
        Assert.False(Fleets.CanPlace(game, ship, vader.Type, Owner.Alliance, CommandType.CreateMoveMission));
        Assert.False(Fleets.CanPlace(game, ship, vader.Type, Owner.Alliance, CommandType.CreateMission));
        Assert.False(Fleets.CanPlace(game, ship.Container!, ship.Type, Owner.Alliance, CommandType.MoveObject));
        Objects.Destroy(game, ship, DestroyedReason.Battle);
        Assert.False(Fleets.CanPlace(game, ship, vader.Type, Owner.Empire, CommandType.CreateMoveMission));
    }

    /// <summary>
    /// No grouping while BattlePending. Its clear posts the grouping message, which groups the system's agents.
    /// </summary>
    [GameFact]
    public void BattlePendingClearRegroups()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        Character c = Major(game, Owner.Alliance);
        Objects.SetParent(game, c, coruscant);
        game.Clock.Flush(game);
        Combat.SetBattlePending(game, coruscant, true);
        Objects.SetAutorouting(game, c);
        game.Clock.Flush(game);
        Assert.Equal((true, null), (c.Autorouting, c.Mission));
        Combat.SetBattlePending(game, coruscant, false);
        game.Clock.Flush(game);
        Assert.Equal((false, Refs.AutoroutingMission), (c.Autorouting, c.Mission?.Type));
    }

    /// <summary>
    /// The resign flag is set from the mission record's ResignOnInjury at the join. An injury makes a standard-type
    /// member resign. A movement-type member (ResignOnInjury clear) does not. Leaving clears the flag.
    /// </summary>
    [GameFact]
    public void InjuryResignsByMissionType()
    {
        GameState game = Game();
        Character a = Major(game, Owner.Alliance);
        Character b = Major(game, Owner.Alliance, skip: 1);
        uint espionage = Definitions.Missions.First(r =>
            Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        Mission m1 = Missions.Create(game, espionage, Owner.Alliance, game.Known.Coruscant!, [a], [], 0,
            mandatory: false);
        Mission m2 = Missions.Create(game, Refs.MoveMission, Owner.Alliance, game.Known.Yavin!, [b], [], 0,
            mandatory: false);
        Assert.Equal((m1.Record.ResignOnInjury, m2.Record.ResignOnInjury), (a.ResignOnInjury, b.ResignOnInjury));
        Prisoners.SetInjury(game, a, 5);
        Prisoners.SetInjury(game, b, 5);
        Assert.Equal((true, false), (a.ResignRequest, b.ResignRequest));
        Missions.Leave(game, m1, a);
        Assert.False(a.ResignOnInjury);
    }

    /// <summary>
    /// Special force from the Destroyed cascade: destroyed with the parent (its reason, no Completed test).
    /// From the deployment check, Autorouting. Never Adrift.
    /// </summary>
    [GameFact]
    public void SpecialForceParentDestroyed()
    {
        GameState game = Game();
        GameObject ship = game.Created.First(x => Family.IsCapitalShip(x.Type) && x.Owner == Owner.Alliance
            && x.Usable);
        var force = (Agent)Objects.Create(game, Definitions.SpecialForces[0].Common.Ref, Owner.Alliance, ship,
            completed: false);
        Objects.Destroy(game, ship, DestroyedReason.Battle);
        Assert.Equal((false, false, true, DestroyedReason.Battle),
            (force.Autorouting, force.Adrift, force.Destroyed, force.DestroyedReason));
        var other = (Agent)Objects.Create(game, Definitions.SpecialForces[0].Common.Ref, Owner.Alliance,
            game.Known.Yavin!, completed: true);
        ship.Add(other);
        Fleets.DeploymentCheck(game, other);
        Assert.Equal((true, false, false), (other.Autorouting, other.Adrift, other.Destroyed));
    }

    /// <summary>
    /// A destroyed ship's Completed, not EnrouteActive, fighters and troops inherit its reason (loss records Battle;
    /// scrap Scrapped refunds them). Characters aboard draw the ship-loss injury check (the ship-loss general
    /// parameters) after the content handling, only for reasons Other to OwnBombardment. The destroyed contents move
    /// out by their own final move, then the ship.
    /// </summary>
    [GameFact]
    public void ContentsDestroyedWithTheShip()
    {
        GameState game = Game();
        StarSystem coruscant = game.Known.Coruscant!;
        var ships = coruscant.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire && f.Usable).SelectMany(f =>
            f.Contents)
            .Where(x => Family.IsCapitalShip(x.Type) && x.Contents.Any(y => y.Completed)).ToList();
        GameObject ship = ships[0];
        var units = ship.Contents.Where(x => x is not Agent && x.Completed && !x.EnrouteActive).ToList();
        Character c = Major(game, Owner.Empire);
        ship.Add(c);
        game.Clock.Flush(game);
        int loss = coruscant.BattleLoss[(int)Owner.Empire - 1];
        List<(string Site, int N, int Result)> draws = Trace(game);
        Objects.Destroy(game, ship, DestroyedReason.Battle);
        Assert.All(units, u => Assert.Equal((true, DestroyedReason.Battle), (u.Destroyed, u.DestroyedReason)));
        // chance(q = max(the ship-loss general parameter, 100 - 100) = 1).
        Assert.Equal((DrawSite.ShipLossInjury, 100), (draws[0].Site, draws[0].N));
        Assert.False(c.Destroyed);
        game.Clock.Flush(game);
        Assert.Equal(loss
            + new[] { ship }.Concat(units).Where(x => Family.Of(x.Type) is >= Families.Troop
            and < Families.Headquarters)
            .Sum(x => Definitions.Resolve(x.Type)!.Get(SdField.CombatValue)),
            coruscant.BattleLoss[(int)Owner.Empire - 1]);
        Assert.All(units, u => Assert.Same(game.Staging, u.Container));
        // The adrift character was regrouped out of it first.
        Assert.Same(game.Staging, ship.Container);
        Assert.NotSame(ship, c.Container);

        GameObject scrapped = ships[1];
        var refits = scrapped.Contents.Where(x => x.Completed && !x.EnrouteActive).ToList();
        Character d2 = Major(game, Owner.Empire, skip: 1);
        scrapped.Add(d2);
        game.Clock.Flush(game);
        SideState side = game.Sides[Owner.Empire];
        int before = side.RefinedStock;
        List<(string Site, int N, int Result)> draws2 = Trace(game);
        Objects.Destroy(game, scrapped, DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        Assert.DoesNotContain(draws2, x => x.Site == DrawSite.ShipLossInjury);
        int expected = new[] { scrapped }.Concat(refits).Sum(x => game.RefinedMaterialCost(x.Type) / 2);
        Assert.Equal(before + expected, side.RefinedStock);
    }

    /// <summary>
    /// Special-force evasion success: resign request only with the resign flag and a mission.
    /// No injury check, no draw.
    /// </summary>
    [GameFact]
    public void SpecialForceEvasionResignIsGated()
    {
        GameState game = Game();
        StarSystem yavin = game.Known.Yavin!;
        Agent Force() =>
            (Agent)Objects.Create(game, Definitions.SpecialForces[0].Common.Ref, Owner.Alliance, yavin,
            completed: true);
        (Agent a, Agent b, Agent? c) = (Force(), Force(), Force());
        MissionRecord espionage = Definitions.Missions.First(r =>
            Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage);
        Assert.True(espionage.ResignOnInjury);
        Missions.Create(game, espionage.Common.Ref, Owner.Alliance, game.Known.Coruscant!, [a], [], 0,
            mandatory: false);
        Missions.Create(game, Refs.MoveMission, Owner.Alliance, yavin, [b], [], 0, mandatory: false);
        List<(string Site, int N, int Result)> draws = Trace(game);
        foreach (Agent x in new[] { a, b, c })
        {
            Missions.Evaded(game, x);
        }

        Assert.Equal((true, false, false), (a.ResignRequest, b.ResignRequest, c.ResignRequest));
        Assert.Empty(draws);
    }

    /// <summary>
    /// Final move: a destroyed objective stays while a mission's ObjectiveKey locks it. A destroyed mission stays while
    /// a member's lock holds it. Both then move to the staging container. Destroyed fleets clear Battle / Bombard /
    /// Assault, not Blockade. Their ships are destroyed with them and leave first.
    /// </summary>
    [GameFact]
    public void FinalMoveWaitsForLocksAndContents()
    {
        GameState game = Game();
        Character a = Major(game, Owner.Alliance);
        Character t = game.Characters.First(c => c.Owner == Owner.Empire && c.Placed && c.Contents.Count == 0);
        GameObject? at = t.Container;
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        Mission m1 = Missions.Create(game, type, Owner.Alliance, t, [], [], 0, mandatory: false,
            origin: game.Known.Yavin!);
        Mission m2 = Missions.Create(game, type, Owner.Alliance, game.Known.Coruscant!, [a], [], 0, mandatory: false);
        // ObjectiveKey at once, RoleMissionKey at the role-lock dispatch.
        Assert.Equal((1, 0), (t.LockCount, m2.LockCount));
        game.Clock.Flush(game);
        Assert.Equal(1, m2.LockCount);

        Objects.Destroy(game, t, DestroyedReason.Assassination);
        game.Clock.Flush(game);
        // Locked by m1's ObjectiveKey.
        Assert.Same(at, t.Container);
        // ObjectiveKey := none releases t.
        Objects.Destroy(game, m1, DestroyedReason.Scrapped);
        Assert.Equal((null, false), (m1.Objective, t.Locked));
        Objects.Destroy(game, m2, DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        // A's lock holds m2.
        Assert.Equal((game.Staging, game.Staging, game.MissionManager), (t.Container, m1.Container, m2.Container));
        Missions.Leave(game, m2, a);
        Assert.True(m2.Locked);
        game.Clock.Flush(game);
        Assert.Equal((0, game.Staging), (m2.LockCount, m2.Container));

        Fleet fleet = game.Fleets.First(f => f.Owner == Owner.Empire && f.Usable && f.Contents.Count > 0);
        GameObject? system = fleet.Container;
        (fleet.Battle, fleet.Blockade, fleet.Bombard, fleet.Assault) = (true, true, true, true);
        Objects.Destroy(game, fleet, DestroyedReason.Battle);
        Assert.Equal((false, true, false, false), (fleet.Battle, fleet.Blockade, fleet.Bombard, fleet.Assault));
        Assert.All(fleet.Contents.Where(x => Family.IsCapitalShip(x.Type)), x =>
            Assert.Equal((true, DestroyedReason.Battle), (x.Destroyed, x.DestroyedReason)));
        Assert.Same(system, fleet.Container);
        game.Clock.Flush(game);
        Assert.Same(game.Staging, fleet.Container);
    }

    /// <summary>
    /// Every view copy of RoleMissionKey posts the role lock message. A full refresh of the frozen Empire view locks
    /// the mission too, so the destroyed mission stays after the member's leave. The character's own final move drops
    /// that view into staging (its view parent is live for the Empire), so it runs the late pass: the real key is
    /// already none, and the processing view's second copy clears it (the lock message gives lock 0). Then the mission
    /// makes its final move.
    /// </summary>
    [GameFact]
    public void FrozenViewHoldsTheMissionLock()
    {
        GameState game = Game();
        Character a = Major(game, Owner.Alliance);
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        Mission m = Missions.Create(game, type, Owner.Alliance, game.Known.Coruscant!, [a], [], 0, mandatory: false);
        game.Clock.Flush(game);
        Knowledge.Refresh(game, a, Owner.Empire);
        game.Clock.Flush(game);
        Assert.Equal(2, m.LockCount);
        Missions.Leave(game, m, a);
        Objects.Destroy(game, m, DestroyedReason.Scrapped);
        game.Clock.Flush(game);
        Assert.Equal((1, game.MissionManager), (m.LockCount, m.Container));
        Objects.Destroy(game, a, DestroyedReason.Assassination);
        game.Clock.Flush(game);
        Assert.Equal((game.Staging, 0, game.Staging), (a.Container, m.LockCount, m.Container));
    }

    /// <summary>
    /// Moved into a travelling carrier: Enroute (not Usable) with the carrier's ETA and DepDest. A destroyed traveller
    /// leaves hyperspace (timer inactive) and its message does nothing.
    /// </summary>
    [GameFact]
    public void ParentChangeAndDestroyRecomputeTravel()
    {
        GameState game = Game();
        GameObject ship = game.Created.First(x => Family.IsCapitalShip(x.Type) && x.Owner == Owner.Alliance
            && x.Usable);
        Character c = Major(game, Owner.Alliance);
        Objects.SetEnrouteActive(game, ship, true);
        (ship.Eta, ship.Destination) = (9, game.Known.Coruscant!);
        Objects.SetParent(game, c, ship);
        Assert.Equal((true, false, 9, game.Known.Coruscant!), (c.Enroute, c.Usable, c.Eta, c.Destination));

        Character d = Major(game, Owner.Alliance, skip: 1);
        Fleets.Travel(game, d, d.Container, game.Known.Coruscant!);
        Assert.True(d.HyperdriveActive);
        GameObject? at = d.Container;
        Objects.Destroy(game, d, DestroyedReason.Killed);
        Assert.Equal((false, false, false, 0, null), (d.HyperdriveActive, d.EnrouteActive,
            game.Timers[(TimerType.Travel, d.Ref)].Active, d.Eta, d.Destination));
        game.Clock.Flush(game);
        Assert.Same(game.Staging, d.Container);
        Assert.NotSame(at, d.Container);
    }

    /// <summary>
    /// Every member draws its loyalty. The betrayer is the traitor. Every other Team character then draws
    /// chance(Force), also for Force 0.
    /// </summary>
    [GameFact]
    public void BetrayalIdentifiesTheTraitor()
    {
        GameState game = Game();
        Character a = Major(game, Owner.Alliance);
        Character b = Major(game, Owner.Alliance, skip: 1);
        (a.Skills[SkillIndex.Loyalty], b.Skills[SkillIndex.Loyalty]) = (0, 100);
        uint type = Definitions.Missions.First(r => Family.Of(r.Common.Ref) == (uint)MissionKind.Espionage).Common.Ref;
        Mission m = Missions.Create(game, type, Owner.Alliance, game.Known.Coruscant!, [a, b], [], 0, mandatory: false);
        List<(string Site, int N, int Result)> draws = Trace(game);
        Assert.Same(a, Missions.Betrayal(game, m));
        Assert.Equal([DrawSite.Loyalty, DrawSite.Loyalty, DrawSite.Traitor], draws.Select(d => d.Site));
        Assert.Equal(100, draws[2].N);
    }
}
