using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>Objectives recorder part: the daily observation.</summary>
public sealed partial class ObjectivesRecorder
{
    /// <summary>Called once at the end of every game day, after <see cref="BombardRecorder.Day"/>.</summary>
    public void Day(GameState game, IReadOnlyList<OwnerChange> changes, BombardRecorder bombard)
    {
        Mode = game.Settings.VictoryFlag;
        AttemptsDay(game);
        Dictionary<uint, Character?> chars =
            Characters.ToDictionary(r => r, r => game.Characters.FirstOrDefault(c => c.Ref == r));
        PeopleDay(game, chars);
        var newBattles = (game.BattleTrace ?? []).Skip(_battles).ToList();
        var newStrikes = bombard.Strikes.Skip(_strikes).ToList();
        var newAssaults = bombard.Assaults.Skip(_assaults).ToList();
        (_battles, _strikes, _assaults) = (game.BattleTrace?.Count ?? 0, bombard.Strikes.Count, bombard.Assaults.Count);
        foreach (BombardRecorder.AssaultStrike a in newAssaults.Where(a => a.Attacker == Owner.Empire))
        {
            _empireLandings.Add((a.Day, a.System));
        }

        foreach (BombardRecorder.AssaultStrike a in newAssaults.Where(a => a.Won))
        {
            _wonLandings.Add((a.Day, a.System, a.Defender));
        }

        LastSystemsDay(game, newAssaults);
        HqDay(game, chars, changes, newBattles, newStrikes, newAssaults);
        int forceMinors = game.Characters.Count(c => c.Owner == Owner.Empire && c.Existing && c.Force > 0
            && Family.Of(c.Type) is >= Families.MinorCharacter and < Families.SpecialForce);
        if (game.Day == ForceMinorsDay)
        {
            ForceMinors600 = forceMinors;
        }

        ForceMinorsEnd = forceMinors;
        // Luke's system taken under him.
        LukeTakesDay(game, chars, newAssaults);
        LukeRoutesDay(game, chars);
        // Coruscant, wanted by the Alliance.
        CoruscantDay(game, changes, newBattles, newStrikes, newAssaults);
        Score(game, changes);
        AlliancePathDay(game, chars);
        if (game.GameOver && VictoryDay is null)
        {
            (VictoryDay, Winner) = (game.Day, game.Winner);
        }

        JediDay(game);
    }

    /// <summary>New missions against the tracked characters, and the outcomes of the running ones.</summary>
    void AttemptsDay(GameState game)
    {
        foreach (Mission m in game.Missions.Where(m => !_missions.ContainsKey(m) && m.Objective is Character c
            && Characters.Contains(c.Ref)))
        {
            Attempts.Add(_missions[m] = new(m.Owner, m.Objective!.Ref, m.Kind, game.Day)
            {
                CombatAtOrder = Missions.Enhanced(game, (Character)m.Objective, SkillIndex.Combat),
                InSystemAtOrder = m.Objective.Container is StarSystem,
                TravelDays = m.TargetLocation?.System is { } to && m.Team.Count > 0
                    ? m.Team.Max(a => m.Origin == to ? 0 : m.Origin is StarSystem from
                    ? Orders.TravelDays(game, from, to, Orders.Speed(game, a)) : 1) : -1,
            });
        }

        foreach ((Mission m, Attempt? a) in _missions.Where(x => x.Value.Result == "running"))
        {
            if (m.TaskStatus == MissionTaskStatus.Succeeded)
            {
                a.Succeeded = true;
            }

            if (m.CompletionStatus != MissionCompletion.None || m.Deleted)
            {
                a.Result = a.Succeeded ? "succeeded"
                    : m.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled ? "foiled"
                    : "failed";
                (a.EndDay, a.Task, a.Completion) = (game.Day, m.TaskStatus, m.CompletionStatus);
                if (game.Characters.FirstOrDefault(x => x.Ref == a.Target) is { } c)
                {
                    a.CombatAtEnd = Missions.Enhanced(game, c, SkillIndex.Combat);
                    a.InSystemAtEnd = m.TargetLocation?.System is { } s && c.System == s;
                }
            }
        }
    }

    /// <summary>Luke's state at the Alliance's fall, and every tracked character's captures and place.</summary>
    void PeopleDay(GameState game, Dictionary<uint, Character?> chars)
    {
        if (LukeAtFall is null && game.SystemsOf(Owner.Alliance).Count() <= 1
            && chars.GetValueOrDefault(Refs.Luke) is { } fallLuke)
        {
            LukeAtFall = fallLuke.Captured ? "captured" : !fallLuke.Existing ? "gone"
                : fallLuke.OnMission
                ? $"on a mission ({game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None && m.Team.Contains(fallLuke))?.Kind.ToString() ?? "unknown"})"
                : fallLuke.Enroute ? "moving"
                : fallLuke.System is { } fallAt
                ? $"idle in {(fallAt.Owner == Owner.Alliance ? "the last Alliance system" : fallAt.Owner == Owner.Empire ? "an Empire system" : "a neutral system")}"
                : "elsewhere";
        }

        foreach ((uint r, Character? c) in chars)
        {
            if (c is null)
            {
                continue;
            }

            Person p = People[r];
            bool was = _captured.GetValueOrDefault(r);
            if (c.Captured && !was)
            { p.Captures++; p.FirstCaptured ??= game.Day; }
            if (!c.Captured && was)
            {
                if (_missions.Any(x => x.Key.Kind == MissionKind.Rescue && x.Value.Target == r
                    && x.Value.Side == c.Owner && x.Key.TaskStatus == MissionTaskStatus.Succeeded))
                {
                    p.Rescued++;
                }
                else
                {
                    p.Escaped++;
                }
            }
            _captured[r] = c.Captured;
            p.CapturedAtEnd = c.Captured;
            string where = c.Destroyed ? "dead" : c.Captured ? "captured"
                : game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None
                && (m.Team.Contains(c) || m.Decoys.Contains(c))) is { } on
                    ? on.Kind is (>= MissionKind.Move and <= MissionKind.Adrift) or MissionKind.Vacation
                    or MissionKind.Pickup ? "moving"
                    : $"mission {on.Kind} at {Owned(on.TargetLocation as StarSystem, c.Owner)}" : Place(c);
            // Luke in an own system: the HQ system or another, and whether an enemy fleet is in its orbit.
            if (r == Refs.Luke && where == "own system" && c.System is { } at)
            {
                where += (at == HqSystem(game) ? " (HQ)" : " (not HQ)")
                    + (at.Contents.OfType<Fleet>().Any(f => f.Usable && f.Owner != c.Owner) ? " enemy fleet" : "");
            }
            // Mon Mothma in an own system: the HQ system or another, and whether an own fleet with at least 3 detecting
            // units (capital ships and the fighters aboard) is in its orbit.
            if (r == Refs.Mothma && where == "own system" && c.System is { } restAt)
            {
                where += (restAt == HqSystem(game) ? " (HQ)" : " (not HQ)")
                    + (restAt.Contents.OfType<Fleet>().Any(f => f.Usable && !f.Enroute && f.Owner == c.Owner
                    && f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable)
                    .Sum(x => 1 + x.Contents.Count(y => Family.IsFighter(y.Type) && y.Usable)) >= 3) ? " guarded" : "");
            }
            // Luke on a mission: whether an enemy fleet with a usable capital ship is in the orbit of the mission's
            // system.
            if (r == Refs.Luke && where.StartsWith("mission ")
                && game.Missions.FirstOrDefault(m => !m.Deleted && m.CompletionStatus == MissionCompletion.None
                && m.Team.Contains(c))?.TargetLocation is StarSystem ms
                && ms.Contents.OfType<Fleet>()
                .Any(f => f.Usable && f.Owner != c.Owner
                && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Usable)))
            {
                where += " enemy fleet";
            }

            p.Days[where] = p.Days.GetValueOrDefault(where) + 1;
        }
    }

    /// <summary>The Alliance's last systems by the first reason an Empire landing there would fail.</summary>
    void LastSystemsDay(GameState game, List<BombardRecorder.AssaultStrike> newAssaults)
    {
        var allianceSystems = game.SystemsOf(Owner.Alliance).ToList();
        IReadOnlyCollection<uint> blockading =
            (game.Controllers.GetValueOrDefault(Owner.Empire) as OpenSWRController)?.BlockadeFleetRefs
            ?? [];
        if (allianceSystems.Count <= 2)
        {
            foreach (StarSystem s in allianceSystems)
            {
                var fleets = s.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Empire && f.Existing && !f.Enroute)
                    .ToList();
                string why = s.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield
                    && x.Usable) >= game.Rules.BombardShieldCount ? "shields"
                    : fleets.Count == 0
                    ? "no Empire fleet in orbit, Empire view "
                    + Knowledge.See(game, s, Owner.Empire)
                    .Owner switch
                    { Owner.Alliance => "Alliance", Owner.Neutral => "neutral", _ => "other" }
                    : !s.Blockade ? "not blockaded"
                    : !fleets.Any(f => f.Contents.SelectMany(ship => ship.Contents)
                    .Any(x => Family.IsTroop(x.Type) && x.Usable)) ? fleets.Any(f => blockading.Contains(f.Ref))
                    ? "fleet in orbit without troops, a blockade fleet" : "fleet in orbit without troops, no blockade "
                    + "fleet"
                    : newAssaults.Any(x => x.System == s.Ref && x.Attacker == Owner.Empire) ? "landing"
                    : "troops in orbit, no landing";
                LastSystems[why] = LastSystems.GetValueOrDefault(why) + 1;
            }
        }
    }

    /// <summary>
    /// The Alliance HQ, wanted by the Empire: known, destroyed, relocated, Empire fleets in orbit, events.
    /// </summary>
    void HqDay(GameState game, Dictionary<uint, Character?> chars, IReadOnlyList<OwnerChange> changes,
        List<BattleReport> newBattles, List<BombardRecorder.Strike> newStrikes,
        List<BombardRecorder.AssaultStrike> newAssaults)
    {
        GameObject? hq = AllianceHq(game);
        if (hq is not null && hq.Destroyed)
        {
            Hq.DestroyedDay ??= game.Day;
        }

        StarSystem? hqAt = hq is { Destroyed: false } ? hq.System : null;
        // The Empire side's view knows the HQ system.
        if (hqAt is not null && Knowledge.Location(game, hq!, Owner.Empire) == hqAt)
        {
            HqKnownDays++;
        }

        if (hqAt is not null)
        {
            if (_hqAt is not null && hqAt != _hqAt)
            {
                Hq.Relocations++;
                if (_sinceOrbit <= RelocationWindow)
                {
                    RelocationsFleetInOrbit++;
                }
                else if (_sinceSector <= RelocationWindow)
                {
                    RelocationsFleetInSector++;
                }
                else
                {
                    RelocationsNoFleet++;
                }

                (_sinceOrbit, _sinceSector) = (LongAgo, LongAgo);
            }
            bool Imperial(StarSystem x) => x.Contents.OfType<Fleet>()
                .Any(f => f.Owner == Owner.Empire && f.Existing && !f.Enroute);
            (_sinceOrbit, _sinceSector) = (Imperial(hqAt) ? 0 : _sinceOrbit + 1,
                game.Systems.Any(x => x.Sector == hqAt.Sector && x != hqAt && Imperial(x)) ? 0 : _sinceSector + 1);
            if (_sinceOrbit == 0)
            {
                HqOrbitDays++;
                if (hqAt.Blockade)
                {
                    HqBlockadedDays++;
                }

                if (hqAt.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield
                    && x.Usable) >= game.Rules.BombardShieldCount)
                {
                    HqShieldedDays++;
                }

                HqOrbitTroops += hqAt.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable
                    && x.Owner == Owner.Alliance);
                if (chars[Refs.Mothma] is { Captured: false } mothma && mothma.System == hqAt)
                {
                    HqOrbitMothmaDays++;
                }
            }
            _hqAt = hqAt;
            if (Hq.KnownDay is null && Knowledge.Location(game, hq!, Owner.Empire) == hqAt)
            {
                Hq.KnownDay = game.Day;
            }

            Events(Hq, hqAt, Owner.Empire, newBattles, newStrikes, newAssaults, changes, game.Day);
        }
        // The kill day: count the battle, bombard or landing that destroyed the HQ at its last system.
        else if (hq is not null && Hq.DestroyedDay == game.Day && _hqAt is not null)
        {
            Events(Hq, _hqAt, Owner.Empire, newBattles, newStrikes, newAssaults, changes, game.Day);
        }
    }

    /// <summary>The Alliance system Luke sat in taken by the Empire, by the situation the day before.</summary>
    void LukeTakesDay(GameState game, Dictionary<uint, Character?> chars,
        List<BombardRecorder.AssaultStrike> newAssaults)
    {
        void Take(string key) => LukeTakes[key] = LukeTakes.GetValueOrDefault(key) + 1;
        if (_lukeIn is { Owner: Owner.Empire } taken && chars[Refs.Luke] is { } lk)
        {
            LukeSystemTaken++;
            LukeSystemTakenForce += lk.Force;
            bool landing = newAssaults.Any(x => x.System == taken.Ref && x.Attacker == Owner.Empire && x.Won);
            string force = lk.Force < 60 ? "below 60" : lk.Force < 100 ? "60-99" : "100+";
            Take("cause " + (landing ? "landing" : "other"));
            Take("fleet in orbit " + (_lukeBefore.Fleet ? "yes" : "no"));
            Take("view " + _lukeBefore.View);
            Take("Force " + force);
            Take("Vader " + _lukeBefore.Vader);
            if (landing && _lukeBefore.View == "there, <= 30 days" && force == "60-99"
                && _lukeBefore.Vader == "free, <= 15 days")
            {
                Take("all: landing, fresh view, Force 60-99, Vader near");
            }

            if (landing && _lukeBefore.Fleet && force == "60-99"
                && _lukeBefore.Vader == "free, <= 15 days")
            {
                Take("landing, fleet, Force 60-99, Vader near (any view)");
            }

            if (_lukeBefore.VaderAboard)
            {
                Take("Vader aboard orbit fleet");
            }

            if (Hq.DestroyedDay is not null)
            {
                Take("after HQ gone");
            }
        }
        _lukeIn = chars[Refs.Luke] is
        {
            Captured: false, OnMission: false,
            Container: StarSystem { Owner: Owner.Alliance } li
        } ? li : null;
        if (_lukeIn is { } lin && chars[Refs.Luke] is { } luke)
        {
            bool fleet = lin.Contents.OfType<Fleet>().Any(f => f.Owner == Owner.Empire && f.Usable && !f.Enroute);
            string view = Knowledge.ViewParent(game, luke, Owner.Empire) != lin ? "not there"
                : game.Day - Knowledge.UpdatedDay(game, luke, Owner.Empire) <= 30 ? "there, <= 30 days"
                : "there, older";
            string vader = chars[Refs.Vader] is not { Captured: false, Destroyed: false, OnMission: false } v
                || v.System is not StarSystem vs ? "busy"
                : Orders.TravelDays(game, vs, lin, Orders.Speed(game, v)) <= 15 ? "free, <= 15 days" : "free, far";
            bool aboard = chars[Refs.Vader] is { Container: GameObject ship } && Family.IsCapitalShip(ship.Type)
                && ship.Container is Fleet { Owner: Owner.Empire } vf && vf.Container == lin;
            _lukeBefore = (fleet, view, vader, aboard);
        }
    }

    /// <summary>The ends of the autorouting missions Luke was on.</summary>
    void LukeRoutesDay(GameState game, Dictionary<uint, Character?> chars)
    {
        if (chars[Refs.Luke] is { } routed)
        {
            foreach (Mission m in game.Missions.Where(m => !m.Deleted && m.Kind == MissionKind.Autorouting
                && m.Team.Contains(routed)))
            {
                _lukeRoutes.Add(m);
            }

            foreach (Mission m in _lukeRoutes.Where(m => m.CompletionStatus != MissionCompletion.None || m.Deleted)
                .ToList())
            {
                string end = m.CompletionStatus + (routed.Captured ? ", Luke captured" : "");
                LukeAutorouting[end] = LukeAutorouting.GetValueOrDefault(end) + 1;
                _lukeRoutes.Remove(m);
            }
        }
    }

    /// <summary>Coruscant, wanted by the Alliance: Empire defences, state changes, events, Alliance landings.</summary>
    void CoruscantDay(GameState game, IReadOnlyList<OwnerChange> changes, List<BattleReport> newBattles,
        List<BombardRecorder.Strike> newStrikes, List<BombardRecorder.AssaultStrike> newAssaults)
    {
        StarSystem? cor = game.Known.Coruscant;
        if (cor is null)
        {
            return;
        }

        if (cor.Destroyed)
        {
            Coruscant.DestroyedDay ??= game.Day;
        }

        if (cor.Owner == Owner.Empire && !cor.Destroyed)
        {
            CoruscantDays++;
            CoruscantShields += cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable);
            CoruscantGuns += cor.Contents.Count(x => Family.Of(x.Type) is >= Families.IonCannon
                and < Families.Shipyard && Family.Of(x.Type) != Families.PlanetaryShield && x.Usable);
            CoruscantTroops += cor.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable
                && x.Owner == Owner.Empire);
            (int UsableShields, int Shields, int Troops, int EnemyShips, bool Blockade) state =
                (cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable),
                cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield),
                cor.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == Owner.Empire),
                cor.Contents.OfType<Fleet>().Where(f => f.Owner == Owner.Alliance && f.Existing && !f.Enroute)
                .Sum(f => f.Contents.Count(x => Family.IsCapitalShip(x.Type))), cor.Blockade);
            if (_coruscantStates.Count == 0
                || (_coruscantStates[^1].UsableShields, _coruscantStates[^1].Shields, _coruscantStates[^1].Troops,
                _coruscantStates[^1].EnemyShips, _coruscantStates[^1].Blockade) != state)
            {
                _coruscantStates.Add((game.Day, state.UsableShields, state.Shields, state.Troops, state.EnemyShips,
                    state.Blockade));
            }
        }
        Events(Coruscant, cor, Owner.Alliance, newBattles, newStrikes, newAssaults, changes, game.Day);
        foreach (BombardRecorder.AssaultStrike landing
            in newAssaults.Where(x => x.System == cor.Ref && x.Attacker == Owner.Alliance))
        {
            CoruscantLandings.Add((landing.Day, landing.AttackerTroops, landing.DefenderTroops,
                cor.Contents.Count(x => Family.Of(x.Type) == Families.PlanetaryShield && x.Usable),
                landing.Won));
            if (landing.Won)
            {
                CoruscantFalls.Add(
                    $"taken day {landing.Day}; before (day: usable shields of all shields, Empire troops, Alliance capital ships in orbit, blockade): "
                    + string.Join("; ",
                    _coruscantStates.TakeLast(14)
                    .Select(s => $"{s.Day}: {s.UsableShields} of {s.Shields}, {s.Troops}, {s.EnemyShips}, {(s.Blockade ? "yes" : "no")}"))
                    + $"; energy used {cor.UsedEnergy} of {cor.Energy}; facilities by family: "
                    + string.Join(", ",
                    cor.Contents.Where(x => Family.Of(x.Type) is >= Families.IonCannon and <= Families.Refinery)
                    .GroupBy(x => Family.Of(x.Type)).OrderBy(g => g.Key)
                    .Select(g => $"{FamilyNames.Name(g.Key)} {g.Count()}")));
            }
        }
        Coruscant.OwnerChanges += changes.Skip(_changes).Count(c => c.System == cor.Ref);
        _changes = changes.Count;
    }

    /// <summary>The Alliance's road to its victory: a line per day one of its conditions changed.</summary>
    void AlliancePathDay(GameState game, Dictionary<uint, Character?> chars)
    {
        StarSystem? cor = game.Known.Coruscant;
        bool C(uint r) => chars[r]?.Captured ?? false;
        (bool Vader, bool Palpatine, bool Coruscant, bool Luke) road =
            (C(Refs.Vader), C(Refs.Palpatine), cor is not null && (cor.Owner == Owner.Alliance || cor.Destroyed),
            C(Refs.Luke));
        if (road != _allianceState)
        {
            _allianceState = road;
            AlliancePath.Add(
                $"{game.Day}: Vader {(road.Vader ? "held" : "free")}, Palpatine {(road.Palpatine ? "held" : "free")}, Coruscant {(road.Coruscant ? "lost" : "ours")}, Luke {(road.Luke ? "held by the Empire" : "free")} (Force {chars[Refs.Luke]?.Force})");
        }
    }
}
