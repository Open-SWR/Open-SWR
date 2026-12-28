using System.Text.Json;

namespace OpenSWR.Sim;

/// <summary>Save game part: writing the game to a save.</summary>
public static partial class SaveGame
{
    // Save.

    /// <summary>
    /// Writes the game to <paramref name="stream"/>. Throws if notifications are queued (not a tick boundary).
    /// <paramref name="compact"/>: leave out the staged objects nothing can reach again (<see cref="Compactable"/>;
    /// false for A/B checks).
    /// </summary>
    public static void Save(GameState game, Stream stream, bool compact = true)
    {
        HashSet<GameObject> omit = compact ? Compactable(game) : [];
        while (true)
        {
            (SaveDto? d, List<GameObject>? table) = ToDto(game, omit);
            // A candidate some saved field still names (a mission list, a command, a view, another object...) stays in
            // the save.
            var named = table.Where(omit.Contains).ToList();
            if (named.Count == 0)
            {
                JsonSerializer.Serialize(stream, d, Options);
                return;
            }
            omit.ExceptWith(named);
        }
    }

    /// <summary>
    /// OpenSWR deviation, Inferred: the exact deletion rule keeps forever the staged objects the other side never saw
    /// (fresh view) or whose frozen view stayed outside staging; the original keeps them too. The save leaves out a
    /// staged object that is Destroyed, deletable, empty (real and views), not Locked, without a queued timer event
    /// naming it (its slots, even Active ones, are then dead: a Destroyed target's event acts never again; they are
    /// left out with it), whose every view is fresh (not Created) or Destroyed and Acknowledged and has no view parent
    /// outside staging, and whose key no message of the log names; a candidate any written field still references stays
    /// (checked on the written table). The running game keeps them, so a save changes nothing in it; a reload sees a
    /// game without them (no code path re-parents a staged destroyed object, Inferred).
    /// </summary>
    static HashSet<GameObject> Compactable(GameState game)
    {
        var timed = game.Clock.TimedEvents.OfType<TimerEvent>().Select(e => e.Slot.Target).ToHashSet();
        var logged = game.Log.SelectMany(m => new[] { m.Subject, m.Mission, m.Encyclopedia }).ToHashSet();
        bool Seen(GameObject x, Owner side)
        {
            GameObject? parent = Knowledge.ViewParent(game, x, side);
            if ((parent is not null && parent != game.Staging) || Knowledge.HasContentViews(game, x, side))
            {
                return false;
            }

            return !Knowledge.ViewCreated(game, x, side)
                || (Knowledge.ViewDestroyed(game, x, side) == true && x.AckedViews[side]);
        }
        return [.. game.Staging.Contents.Where(x => x.Destroyed && Objects.Deletable(x) && x.Contents.Count == 0
            && !x.Locked
            && !x.Deleted && !timed.Contains(x.Ref) && !logged.Contains(x.Ref) && Seen(x, Owner.Alliance)
            && Seen(x, Owner.Empire))];
    }

    static (SaveDto, List<GameObject>) ToDto(GameState game, HashSet<GameObject> omit)
    {
        if (game.HostedBattle is not null)
        {
            throw new InvalidOperationException("A battle request is open: answer it first.");
        }

        if (game.Clock.HasQueuedNotifications)
        {
            throw new InvalidOperationException("Notifications are queued: save between host-loop ticks.");
        }

        var table = new List<GameObject>();
        var index = new Dictionary<uint, GameObject>();
        uint RefOf(GameObject o)
        {
            if (!index.TryGetValue(o.Ref, out GameObject? known))
            {
                index[o.Ref] = o;
                table.Add(o);
            }
            else if (known != o)
            {
                throw new InvalidOperationException(
                $"Two objects share the reference {Family.Of(o.Ref)}:{SdRef.IndexOf(o.Ref)}.");
            }

            return o.Ref;
        }
        uint? RefOrNull(GameObject? o) => o is null ? null : RefOf(o);
        List<uint> RefList(IEnumerable<GameObject> list) => [.. list.Select(RefOf)];

        Clock c = game.Clock;
        var d = new SaveDto
        {
            Format = Format,
            Version = Version,
            Settings = new()
            {
                PlayerSide = game.Settings.PlayerSide,
                GalaxySize = game.Settings.GalaxySize,
                Difficulty = game.Settings.Difficulty,
                VictoryFlag = game.Settings.VictoryFlag,
                Seed = game.Settings.Seed,
                HeadToHead = game.Settings.HeadToHead,
                Opponent = game.Settings.Opponent,
                NoNaturalDisasters = game.Settings.NoNaturalDisasters,
                NoResourceDepletion = game.Settings.NoResourceDepletion,
                NoResourceDiscoveries = game.Settings.NoResourceDiscoveries,
                NoBountyHunters = game.Settings.NoBountyHunters,
                NoRandomPrisonerEscapes = game.Settings.NoRandomPrisonerEscapes,
            },
            RngState = game.Random.State,
            RngDraws = game.Random.Draws,
            Tick = c.Tick,
            Day = c.Day,
            TicksPerDay = c.TicksPerDay,
            SubTick = c.SubTick,
            DayDue = c.DayDue,
            Serial = c.Serial,
            NextId = game.IdCounter,
            Ready = game.Ready,
            BattleRequired = game.BattleRequired,
            VictoryState = game.VictoryState,
            StoryFlags = game.StoryFlags,
            WaveTick = game.WaveTick,
            WaveCounts = [.. game.WaveCounts.Select(e => new[] { (int)e.Key, e.Value })],
            Sectors = [.. game.Sectors.Select(s => s.Definition.Common.Index)],
        };
        RefOf(game.Staging);
        RefOf(game.MissionManager);
        d.Headquarters = RefOrNull(game.HeadquartersSystem);
        d.Systems = RefList(game.Systems);
        d.Characters = RefList(game.Characters);
        IEnumerable<GameObject> Kept(IEnumerable<GameObject> list) => list.Where(o => !omit.Contains(o));
        d.Created = RefList(Kept(game.Created));
        d.Fleets = RefList(Kept(game.Fleets));
        d.Facilities = RefList(Kept(game.Facilities));
        d.Missions = RefList(Kept(game.Missions));
        d.Abodes = RefList(game.Abodes.Values);
        foreach ((Owner owner, SideState? s) in game.Sides)
        {
            d.Sides.Add(new()
            {
                Side = owner,
                MaintenanceCapacity = s.MaintenanceCapacity,
                MaintenanceAllocated = s.MaintenanceAllocated,
                Demand = s.Demand,
                Exceeded = s.Exceeded,
                Speed = s.Speed,
                RawStock = s.RawStock,
                RefinedStock = s.RefinedStock,
                RefineryWaitList = [.. s.RefineryWaitList.Select(w => new long[] { RefOf(w.Facility), w.Counter })],
                ManufacturingWaitList = [.. s.ManufacturingWaitList.Select(w => new long[] { RefOf(w.Facility),
                w.Counter })],
                ResearchPoints = [.. s.ResearchPoints],
                ResearchOrder = [.. s.ResearchOrder],
                ResearchExhausted = [.. s.ResearchExhausted],
                CostScale = s.CostScale,
                RecruitmentDone = s.RecruitmentDone,
            });
        }

        foreach (((GameObject? o, Owner side), View? v) in game.Views.Where(e => !omit.Contains(e.Key.Item1)))
        {
            d.Views.Add(new()
            {
                Object = RefOf(o),
                Side = side,
                Owner = v.Owner,
                Parent = RefOrNull(v.Parent),
                Destroyed = v.Destroyed,
                Enroute = v.Enroute,
                Uprising = v.Uprising,
                Populated = v.Populated,
                Explored = v.Explored,
                Captured = v.Captured,
                Support = v.Support,
                Completed = v.Completed,
                Created = v.Created,
                Usable = v.Usable,
                BuilderKey = RefOrNull(v.BuilderKey),
                EnrouteActive = v.EnrouteActive,
                RoleMission = RefOrNull(v.RoleMission),
                Blockade = v.Blockade,
                Battle = v.Battle,
                Damaged = v.Damaged,
                Speed = v.Speed,
                Control = v.Control,
                QueueCount = v.QueueCount,
                TaskStatus = v.TaskStatus,
                CompletionStatus = v.CompletionStatus,
                NeverBeenControlled = v.NeverBeenControlled,
                Updated = v.Updated,
                DefensesUpdated = v.DefensesUpdated > 1 && game.Settings.Difficulty is 1 or 2
                    && game.Controllers.GetValueOrDefault(side) is Ai.OpenSWRController
                    ? v.DefensesUpdated : 0,
            });
        }
        // Dead slots are not written: an inactive slot of an object in staging (destroyed, final move made) that no
        // queued event names never acts again; a later start on it makes a fresh slot (same draws, only its serial
        // restarts). The game itself keeps them, so a save changes nothing in the running game.
        var named = c.TimedEvents.OfType<TimerEvent>().Select(e => e.Slot).ToHashSet();
        var staged = game.Staging.Contents.Select(o => o.Ref).ToHashSet();
        var omitted = omit.Select(o => o.Ref).ToHashSet();
        // A slot whose subject is a deleted object, or whose target is an omitted object, is dead the same way.
        foreach (TimerSlot? slot in game.Timers.Values
            .Where(t => (t.Active || named.Contains(t)
                || (!staged.Contains(t.Target) && t.Subject is not GameObject { Deleted: true }))
            && !omitted.Contains(t.Target)))
        {
            d.Timers.Add(new()
            {
                Type = slot.Type,
                Target = slot.Target,
                Serial = slot.Serial,
                Base = slot.Base,
                Variance = slot.Variance,
                Active = slot.Active,
                Subject = slot.Subject switch
                {
                    null or SideState => null,
                    GameObject o => RefOf(o),
                    var x => throw new InvalidOperationException($"Timer {slot.Type} subject {x} cannot be saved."),
                },
                SubjectSide = slot.Subject is SideState side ? side.Owner : Owner.None,
            });
        }

        foreach (GameEvent e in c.TimedEvents)
        {
            if (e is not TimerEvent t)
            {
                throw new InvalidOperationException($"Timed event {e} cannot be saved.");
            }

            (uint serial, int @base, int variance) = t.Copy;
            d.Events.Add(new()
            {
                Type = t.Slot.Type,
                Target = t.Slot.Target,
                FireDay = t.FireDay,
                Serial = serial,
                Base = @base,
                Variance = variance
            });
        }
        CommandDto ToCommandDto(Command x) => new()
        {
            Type = x.Type,
            Side = x.Side,
            Targets = [.. x.Targets.Select(t => RefOf(t.Target))],
            Modes = [.. x.Targets.Select(t => t.Mode)],
            ArgRef = RefOrNull(x.ArgRef),
            ArgInt = x.ArgInt,
            Fields = [.. x.Fields],
            Decoys = RefList(x.Decoys),
            Serial = x.Serial,
            Sequence = x.Sequence,
            Text = x.Text,
        };
        foreach (Command x in c.PendingCommands)
        {
            d.Commands.Add(ToCommandDto(x));
        }
        // Controllers: counters and outbox; the computer's whole AI.
        if (game.Controllers.Count > 0)
        {
            d.Controllers = [.. game.Controllers.Values.Select(k => new ControllerDto
            {
                Side = k.Side,
                Kind = k.Kind,
                NextSequence = k.NextSequence,
                Outbox = [.. k.Outbox.Select(ToCommandDto)],
                Issued = k switch { Ai.ComputerController x => x.Issued, Ai.OpenSWRController x => x.Issued, _ => 0 },
                DaysSinceReset = (k as Ai.ComputerController)?.DaysSinceReset ?? 0,
                Advisor = (k as Ai.HumanController)?.Advisor?.Save(),
                // Before game start: nothing to keep.
                Computer = k is Ai.ComputerController { Started: true } computer ? computer.Save(RefOf) : null,
                OpenSWR = (k as Ai.OpenSWRController)?.Save(),
            })];
        }
        // The table grows with the references met.
        for (int i = 0; i < table.Count; i++)
        {
            d.Objects.Add(ToDto(game, table[i], RefOf, RefOrNull, RefList, omit));
        }

        d.Log = game.Log.Count == 0 ? null : [.. game.Log];
        d.Mods = game.Definitions.Mods.Count == 0 ? null
            : [.. game.Definitions.Mods.Select(m => new ModDto { Id = m.Id, Version = m.Version })];
        d.FilterMode = game.FilterMode == MapFilter.Off ? null : game.FilterMode;
        d.Windows = game.Windows.Count == 0 ? null : [.. game.Windows];
        return (d, table);
    }

    static ObjectDto ToDto(GameState game, GameObject o, Func<GameObject, uint> refOf,
        Func<GameObject?, uint?> refOrNull, Func<IEnumerable<GameObject>, List<uint>> refList, HashSet<GameObject> omit)
    {
        var d = new ObjectDto
        {
            Kind = o switch
            {
                _ when o == game.Staging || o == game.MissionManager => "fixed",
                Mission => "mission",
                StarSystem => "system",
                ManufacturingManager => "manager",
                Facility => "facility",
                Character => "character",
                Agent => "agent",
                Fleet => "fleet",
                _ => "object",
            },
            Type = o.Type,
            Id = o.Id,
            Owner = o.Owner,
            Usable = o.Usable,
            Created = o.Created,
            Completed = o.Completed,
            Destroyed = o.Destroyed,
            Enroute = o.Enroute,
            EnrouteActive = o.EnrouteActive,
            Existing = o.Existing,
            Damaged = o.Damaged,
            HyperdriveActive = o.HyperdriveActive,
            Autorouting = o.Autorouting,
            Locked = o.Locked,
            ReadyForDelete = o.ReadyForDelete,
            Constructed = o.Constructed,
            AutoscrapRequested = o.AutoscrapRequested,
            DestroyedReason = o.DestroyedReason,
            Observed = o.Observed,
            LiveSides = o.LiveSides,
            LockCount = o.LockCount,
            AckedReal = o.AckedReal,
            AckedViews = o.AckedViews,
            BuilderKey = refOrNull(o.BuilderKey),
            Destination = refOrNull(o.Destination),
            Eta = o.Eta,
            DestroyedRunningBlockade = o.DestroyedRunningBlockade,
            WithdrawPercent = o.WithdrawPercent,
            DetectorIsDecoyed = o.DetectorIsDecoyed,
            HullDamage = o.HullDamage,
            SquadSizeDamage = o.SquadSizeDamage,
            CriticalHits = o.CriticalHits,
            RepairActive = o.RepairActive,
            FastRepair = o.FastRepair,
            IonAccumulator = o.IonAccumulator,
            LaserAccumulator = o.LaserAccumulator,
            ShieldsAbsorbed = o.ShieldsAbsorbed,
            Contents = refList(o.Contents.Where(x => !omit.Contains(x))),
        };
        if (o is Fleet f)
        {
            d.Fleet = new FleetDto
            {
                Real = f.Real,
                Reserve = f.Reserve,
                NewFleet = f.NewFleet,
                Battle = f.Battle,
                Blockade = f.Blockade,
                Bombard = f.Bombard,
                Assault = f.Assault
            };
        }

        if (o is Agent a)
        {
            d.Agent = new()
            {
                Skills = [.. a.Skills],
                Mission = refOrNull(a.Mission),
                OnMission = a.OnMission,
                ResignRequest = a.ResignRequest,
                ResignOnInjury = a.ResignOnInjury,
                RemoveRequest = a.RemoveRequest,
                Adrift = a.Adrift,
                IsDecoying = a.IsDecoying,
                ParentAtMission = refOrNull(a.ParentAtMission),
                LocationAtMission = refOrNull(a.LocationAtMission),
            };
        }

        if (o is Character c)
        {
            d.Character = new()
            {
                ForceBonus = c.ForceBonus,
                State = c.State,
                Captured = c.Captured,
                CanEscape = c.CanEscape,
                EscapeRequest = c.EscapeRequest,
                CanHeal = c.CanHeal,
                Healing = c.Healing,
                FastHeal = c.FastHeal,
                Captor = refOrNull(c.Captor),
                Injury = c.Injury,
                KnownJedi = c.KnownJedi,
                JediPotential = c.JediPotential,
                ForceRank = c.ForceRank,
                KnowsHeritage = c.KnowsHeritage,
                FinalBattleReady = c.FinalBattleReady,
                DagobahCompleted = c.DagobahCompleted,
                EncounterKey = refOrNull(c.EncounterKey),
                EncounterSerial = c.EncounterSerial,
                DiscoveredForceUser = refOrNull(c.DiscoveredForceUser),
                ForceActive = c.ForceActive,
                MissionHyperdriveModifier = c.MissionHyperdriveModifier,
                CommandKind = c.CommandKind,
            };
        }

        if (o is Facility x)
        {
            d.Facility = new()
            {
                ProcessingRate = x.ProcessingRate,
                Capacity = x.Capacity,
                Allocated = x.Allocated,
                Modifier = x.Modifier,
                CycleLength = x.CycleLength,
                State = x.State,
                Suspended = x.Suspended,
                PointPresent = x.PointPresent,
                PointProcessed = x.PointProcessed,
                Processing = x.Processing,
                OnStartupCycle = x.OnStartupCycle,
                CompletionDay = x.CompletionDay,
                WaitCounter = x.WaitCounter,
            };
        }

        if (o is ManufacturingManager m)
        {
            d.Manager = new()
            {
                System = refOf(m.System),
                Kind = m.Kind,
                Orders = refList(m.Orders),
                CompletedPoints = m.CompletedPoints,
                Overflow = m.Overflow,
                TargetKey = refOf(m.TargetKey),
                ViewTargetKey = m.ViewTargetKey.Any(x => x is not null) ? [.. m.ViewTargetKey.Select(refOrNull)] : null,
                Reserved = m.Reserved ? true : null,
            };
        }

        if (o is StarSystem s)
        {
            d.System = new()
            {
                InitIndex = s.InitIndex,
                Disloyal = s.Disloyal,
                Populated = s.Populated,
                Support = s.Support,
                Energy = s.Energy,
                RawMaterials = s.RawMaterials,
                UsedEnergy = s.UsedEnergy,
                UsedRaw = s.UsedRaw,
                ProductionModifier = s.ProductionModifier,
                SmugglingPercent = s.SmugglingPercent,
                Garrisoned = s.Garrisoned,
                Control = s.Control,
                NeverBeenControlled = s.NeverBeenControlled,
                Uprising = s.Uprising,
                Suppressing = s.Suppressing,
                DeathStarNearby = s.DeathStarNearby,
                CombatUnitFastRepair = s.CombatUnitFastRepair,
                InciteTotal = s.InciteTotal,
                SubdueTotal = s.SubdueTotal,
                IncidentSupportDelta = s.IncidentSupportDelta,
                GarrisonRequirement = s.GarrisonRequirement,
                GarrisonSurplus = s.GarrisonSurplus,
                BattlePending = s.BattlePending,
                BattleToHost = s.BattleToHost,
                Blockade = s.Blockade,
                Battle = s.Battle,
                Explored = s.Explored,
                BattleReady = s.BattleReady,
                BattleWon = s.BattleWon,
                ControlBattleWon = s.ControlBattleWon,
                BattleWithdrew = s.BattleWithdrew,
                Blockader = s.Blockader,
                BattleLoss = [.. s.BattleLoss],
                AssaultLoss = [.. s.AssaultLoss],
                BombardLoss = [.. s.BombardLoss],
                Managers = refList(s.Managers),
            };
        }

        if (o is Mission n)
        {
            d.Mission = new()
            {
                UserId = n.UserId,
                TaskStatus = n.TaskStatus,
                CompletionStatus = n.CompletionStatus,
                Phase = n.Phase,
                LastPhase = n.LastPhase,
                Ready = n.Ready,
                ImpliedTeam = n.ImpliedTeam,
                Mandatory = n.Mandatory,
                Origin = refOrNull(n.Origin),
                Objective = refOrNull(n.Objective),
                TargetKey = refOrNull(n.TargetKey),
                TargetLocation = refOrNull(n.TargetLocation),
                Leader = refOrNull(n.Leader),
                Team = refList(n.Team),
                Decoys = refList(n.Decoys),
                Captured = refList(n.Captured),
                Recruited = refOrNull(n.Recruited),
                Teacher = refOrNull(n.Teacher),
                StartDay = n.StartDay,
                Accumulator = n.Accumulator,
                LevelsGained = n.LevelsGained,
                Encounters = n.Encounters,
            };
        }

        return d;
    }
}
