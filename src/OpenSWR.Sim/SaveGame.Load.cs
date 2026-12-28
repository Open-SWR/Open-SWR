using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenSWR.Sim;

/// <summary>Save game part: loading a game from a save.</summary>
public static partial class SaveGame
{
    // Load.

    // A real save is a few megabytes of JSON; the cap turns a gzip bomb into a load error instead of running out of memory.
    const long MaxSaveBytes = 256L * 1024 * 1024;

    static MemoryStream ReadCapped(Stream source)
    {
        var json = new MemoryStream();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            if (json.Length + read > MaxSaveBytes)
            {
                throw new InvalidDataException("Not a save game: larger than any save the game writes.");
            }

            json.Write(buffer, 0, read);
        }

        json.Position = 0;
        return json;
    }

    /// <summary>
    /// Reads a save written by <see cref="Save"/> with the install's definitions. Throws
    /// <see cref="InvalidDataException"/> for another format or version, or a save that does not fit the definitions.
    /// Plain or gzip-compressed JSON.
    /// </summary>
    public static GameState Load(Stream stream, GameDefinitions definitions) => Load(stream, definitions, null);

    /// <summary>
    /// <see cref="Load(Stream, GameDefinitions)"/> with the controllers' UI-generator source per side (tests; default
    /// the process-wide generator).
    /// </summary>
    public static GameState Load(Stream stream, GameDefinitions definitions, Func<Owner, Func<int, int>>? rand)
    {
        if (!stream.CanSeek)
        {
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            stream = copy;
        }
        long start = stream.Position;
        bool gzip = stream.ReadByte() == 31 && stream.ReadByte() == 139;
        stream.Position = start;
        using GZipStream? unzipped = gzip
            ? new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, true)
            : null;
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(ReadCapped(unzipped ?? stream));
        }
        catch (JsonException e) { throw new InvalidDataException("Not a save game: " + e.Message, e); }
        // A hand-edited or damaged save: every failure is a clean InvalidDataException, never a crash of the load path.
        try
        {
            string? format = root?["format"]?.GetValueKind() == JsonValueKind.String ? (string?)root["format"] : null;
            if (format != Format)
            {
                throw new InvalidDataException("Not an Open-SWR save game.");
            }

            int version = root!["version"]?.GetValueKind() == JsonValueKind.Number ? (int)root["version"]! : 0;
            if (version is 1 or 2 or 3)
            {
                throw new InvalidDataException("This save was made by an older version and can't be loaded.");
            }

            if (version != Version)
            {
                throw new InvalidDataException($"Save game version {version} is not supported (expected {Version}).");
            }

            SaveDto d = root.Deserialize<SaveDto>(Options)!;
            // The save names the mods it was played with; the definitions must come from the same mods, in order.
            static string List(IEnumerable<(string Id, string Version)> mods) => mods.Any()
                ? string.Join(", ", mods.Select(m => $"{m.Id} {m.Version}")) : "none";
            var saved = (d.Mods ?? []).Select(m => (m.Id, m.Version)).ToList();
            if (!saved.SequenceEqual(definitions.Mods))
            {
                throw new InvalidDataException(
                    $"Save game was played with mods: {List(saved)}; active mods: {List(definitions.Mods)}. Enable the same mods in the same order.");
            }

            return FromDto(d, definitions, rand);
        }
        catch (Exception e) when (e is not InvalidDataException)
        {
            throw new InvalidDataException("Save game does not fit the game data: " + e.Message, e);
        }
    }

    static GameState FromDto(SaveDto d, GameDefinitions defs, Func<Owner, Func<int, int>>? rand)
    {
        SettingsDto st = d.Settings;
        var game = new GameState(new GameSettings(st.PlayerSide, st.GalaxySize, st.Difficulty, st.VictoryFlag, st.Seed,
            st.HeadToHead, st.Opponent, st.NoNaturalDisasters, st.NoResourceDepletion, st.NoResourceDiscoveries,
            st.NoBountyHunters, st.NoRandomPrisonerEscapes), defs);
        foreach (uint i in d.Sectors)
        {
            game.Sectors.Add(new Sector(defs.Sectors.First(r => r.Common.Index == i)));
        }

        var sectors = game.Sectors.ToDictionary(s => s.Definition.Common.Index);

        // Pass 1: instances (managers after their systems).
        var map = new Dictionary<uint, GameObject>();
        GameObject ObjectOf(uint r) => map[r];
        T? ObjectOrNull<T>(uint? r) where T : GameObject => r is { } x ? (T)map[x] : null;
        foreach (ObjectDto? o in d.Objects.Where(o => o.Kind != "manager"))
        {
            map[SdRef.Make(Family.Of(o.Type), o.Id)] = o.Kind switch
            {
                "fixed" => new[] { game.Staging, game.MissionManager }.Single(x => x.Type == o.Type && x.Id == o.Id),
                "mission" => new Mission(defs.Missions.First(r => r.Common.Ref == o.Type), o.Id)
                {
                    FactSink = game,
                    UserId = o.Mission!.UserId,
                    ImpliedTeam = o.Mission.ImpliedTeam,
                    Mandatory = o.Mission.Mandatory,
                },
                "system" => Check(new StarSystem(defs.Systems.First(r => r.Common.Ref == o.Type),
                sectors[defs.Systems.First(r => r.Common.Ref == o.Type).SectorIndex])
                { InitIndex = o.System!.InitIndex }, o),
                "facility" => new Facility(Typed(o, defs), o.Owner, o.Id, o.Facility!.ProcessingRate),
                "character" => Check(new Character(defs.MajorCharacters.Concat(defs.MinorCharacters)
                .First(r => r.Common.Ref == o.Type), o.Owner), o),
                "agent" => new Agent(Typed(o, defs), o.Owner, o.Id),
                "fleet" => new Fleet(Typed(o, defs), o.Owner, o.Id),
                "object" => new GameObject(Typed(o, defs), o.Owner, o.Id),
                var k => throw new InvalidDataException($"Unknown object kind {k}."),
            };
        }

        foreach (ObjectDto? o in d.Objects.Where(o => o.Kind == "manager"))
        {
            var system = (StarSystem)ObjectOf(o.Manager!.System);
            map[SdRef.Make(Family.Of(o.Type), o.Id)] = Check(new ManufacturingManager(system, o.Manager.Kind, o.Id), o);
        }

        // Pass 2: fields and references.
        foreach (ObjectDto o in d.Objects)
        {
            GameObject x = ObjectOf(SdRef.Make(Family.Of(o.Type), o.Id));
            x.Owner = o.Owner;
            (x.Usable, x.Created, x.Completed, x.Destroyed, x.Enroute, x.EnrouteActive, x.Existing, x.Damaged,
                x.HyperdriveActive, x.Autorouting, x.Locked, x.ReadyForDelete, x.Constructed) =
                (o.Usable, o.Created, o.Completed, o.Destroyed, o.Enroute, o.EnrouteActive, o.Existing, o.Damaged,
                o.HyperdriveActive, o.Autorouting, o.Locked, o.ReadyForDelete, o.Constructed);
            x.AutoscrapRequested = o.AutoscrapRequested;
            x.DestroyedReason = o.DestroyedReason;
            x.Observed = o.Observed;
            x.LiveSides = o.LiveSides;
            x.LockCount = o.LockCount;
            x.AckedReal = o.AckedReal;
            x.AckedViews = o.AckedViews;
            x.BuilderKey = ObjectOrNull<ManufacturingManager>(o.BuilderKey);
            x.Destination = ObjectOrNull<GameObject>(o.Destination);
            x.Eta = o.Eta;
            x.DestroyedRunningBlockade = o.DestroyedRunningBlockade;
            x.WithdrawPercent = o.WithdrawPercent;
            x.DetectorIsDecoyed = o.DetectorIsDecoyed;
            x.HullDamage = o.HullDamage;
            x.SquadSizeDamage = o.SquadSizeDamage;
            x.CriticalHits = o.CriticalHits;
            (x.RepairActive, x.FastRepair) = (o.RepairActive, o.FastRepair);
            x.IonAccumulator = o.IonAccumulator;
            x.LaserAccumulator = o.LaserAccumulator;
            x.ShieldsAbsorbed = o.ShieldsAbsorbed;
            foreach (uint r in o.Contents)
            {
                x.Add(ObjectOf(r));
            }

            if (x is Fleet f && o.Fleet is { } fl)
            {
                (f.Real, f.Reserve, f.NewFleet, f.Battle, f.Blockade, f.Bombard, f.Assault) = (fl.Real, fl.Reserve,
                    fl.NewFleet, fl.Battle, fl.Blockade, fl.Bombard, fl.Assault);
            }

            if (x is Agent a && o.Agent is { } ad)
            {
                ad.Skills.CopyTo(a.Skills, 0);
                a.Mission = ObjectOrNull<Mission>(ad.Mission);
                a.OnMission = ad.OnMission;
                a.ResignRequest = ad.ResignRequest;
                a.ResignOnInjury = ad.ResignOnInjury;
                a.RemoveRequest = ad.RemoveRequest;
                a.Adrift = ad.Adrift;
                a.IsDecoying = ad.IsDecoying;
                a.ParentAtMission = ObjectOrNull<GameObject>(ad.ParentAtMission);
                a.LocationAtMission = ObjectOrNull<StarSystem>(ad.LocationAtMission);
            }
            if (x is Character c && o.Character is { } cd)
            {
                c.ForceBonus = cd.ForceBonus;
                c.State = cd.State;
                c.Captured = cd.Captured;
                c.CanEscape = cd.CanEscape;
                c.EscapeRequest = cd.EscapeRequest;
                c.CanHeal = cd.CanHeal;
                c.Healing = cd.Healing;
                c.FastHeal = cd.FastHeal;
                c.Captor = ObjectOrNull<GameObject>(cd.Captor);
                c.Injury = cd.Injury;
                c.KnownJedi = cd.KnownJedi;
                c.JediPotential = cd.JediPotential;
                c.ForceRank = cd.ForceRank;
                (c.KnowsHeritage, c.FinalBattleReady, c.DagobahCompleted) = (cd.KnowsHeritage, cd.FinalBattleReady,
                    cd.DagobahCompleted);
                c.EncounterKey = ObjectOrNull<Character>(cd.EncounterKey);
                c.EncounterSerial = cd.EncounterSerial;
                if (cd.DiscoveredForceUser is { } dk)
                {
                    c.DiscoveredForceUser = ObjectOrNull<Character>(dk);
                }
                c.ForceActive = cd.ForceActive;
                c.MissionHyperdriveModifier = cd.MissionHyperdriveModifier;
                c.CommandKind = cd.CommandKind;
            }
            if (x is Facility fa && o.Facility is { } fd)
            {
                fa.Capacity = fd.Capacity;
                fa.Allocated = fd.Allocated;
                fa.Modifier = fd.Modifier;
                fa.CycleLength = fd.CycleLength;
                fa.State = fd.State;
                (fa.Suspended, fa.PointPresent, fa.PointProcessed, fa.Processing, fa.OnStartupCycle) = (fd.Suspended,
                    fd.PointPresent, fd.PointProcessed, fd.Processing, fd.OnStartupCycle);
                fa.CompletionDay = fd.CompletionDay;
                fa.WaitCounter = fd.WaitCounter;
            }
            if (x is ManufacturingManager m && o.Manager is { } md)
            {
                m.Orders.AddRange(md.Orders.Select(ObjectOf));
                m.CompletedPoints = md.CompletedPoints;
                m.Overflow = md.Overflow;
                m.TargetKey = ObjectOf(md.TargetKey);
                for (int i = 0; i < (md.ViewTargetKey?.Length ?? 0); i++)
                {
                    m.ViewTargetKey[i] = md.ViewTargetKey![i] is { } k ? ObjectOf(k) : null;
                }

                m.Reserved = md.Reserved == true;
            }
            if (x is StarSystem s && o.System is { } sd)
            {
                s.Disloyal = sd.Disloyal;
                s.Populated = sd.Populated;
                s.Support = sd.Support;
                s.Energy = sd.Energy;
                s.RawMaterials = sd.RawMaterials;
                (s.UsedEnergy, s.UsedRaw) = (sd.UsedEnergy, sd.UsedRaw);
                s.ProductionModifier = sd.ProductionModifier;
                s.SmugglingPercent = sd.SmugglingPercent;
                s.Garrisoned = sd.Garrisoned;
                s.Control = sd.Control;
                s.NeverBeenControlled = sd.NeverBeenControlled;
                s.Uprising = sd.Uprising;
                s.Suppressing = sd.Suppressing;
                s.DeathStarNearby = sd.DeathStarNearby;
                s.CombatUnitFastRepair = sd.CombatUnitFastRepair;
                s.InciteTotal = sd.InciteTotal;
                s.SubdueTotal = sd.SubdueTotal;
                s.IncidentSupportDelta = sd.IncidentSupportDelta;
                s.GarrisonRequirement = sd.GarrisonRequirement;
                s.GarrisonSurplus = sd.GarrisonSurplus;
                s.BattlePending = sd.BattlePending;
                s.BattleToHost = sd.BattleToHost;
                s.Blockade = sd.Blockade;
                s.Battle = sd.Battle;
                s.Explored = sd.Explored;
                s.BattleReady = sd.BattleReady;
                s.BattleWon = sd.BattleWon;
                s.BattleWithdrew = sd.BattleWithdrew;
                s.Blockader = sd.Blockader;
                s.ControlBattleWon = sd.ControlBattleWon;
                sd.BattleLoss.CopyTo(s.BattleLoss, 0);
                sd.AssaultLoss.CopyTo(s.AssaultLoss, 0);
                sd.BombardLoss.CopyTo(s.BombardLoss, 0);
                for (int i = 0; i < sd.Managers.Count; i++)
                {
                    s.Managers[i] = (ManufacturingManager)ObjectOf(sd.Managers[i]);
                }
            }
            if (x is Mission n && o.Mission is { } nd)
            {
                n.TaskStatus = nd.TaskStatus;
                n.CompletionStatus = nd.CompletionStatus;
                n.Phase = nd.Phase;
                n.LastPhase = nd.LastPhase;
                n.Ready = nd.Ready;
                n.Origin = ObjectOrNull<GameObject>(nd.Origin);
                n.Objective = ObjectOrNull<GameObject>(nd.Objective);
                n.TargetKey = ObjectOrNull<GameObject>(nd.TargetKey);
                n.TargetLocation = ObjectOrNull<GameObject>(nd.TargetLocation);
                n.Leader = ObjectOrNull<Agent>(nd.Leader);
                n.Team.AddRange(nd.Team.Select(r => (Agent)ObjectOf(r)));
                n.Decoys.AddRange(nd.Decoys.Select(r => (Agent)ObjectOf(r)));
                n.Captured.AddRange(nd.Captured.Select(r => (Agent)ObjectOf(r)));
                n.Recruited = ObjectOrNull<Character>(nd.Recruited);
                n.Teacher = ObjectOrNull<Character>(nd.Teacher);
                n.StartDay = nd.StartDay;
                n.Accumulator = nd.Accumulator;
                n.LevelsGained = nd.LevelsGained;
                n.Encounters = nd.Encounters;
            }
        }

        // Game lists and fields.
        game.HeadquartersSystem = ObjectOrNull<StarSystem>(d.Headquarters);
        game.Systems.AddRange(d.Systems.Select(r => (StarSystem)ObjectOf(r)));
        game.Characters.AddRange(d.Characters.Select(r => (Character)ObjectOf(r)));
        game.Created.AddRange(d.Created.Select(ObjectOf));
        game.Fleets.AddRange(d.Fleets.Select(r => (Fleet)ObjectOf(r)));
        game.Facilities.AddRange(d.Facilities.Select(r => (Facility)ObjectOf(r)));
        game.Missions.AddRange(d.Missions.Select(r => (Mission)ObjectOf(r)));
        foreach (uint r in d.Abodes)
        {
            game.Abodes[ObjectOf(r).Type] = ObjectOf(r);
        }
        // A save holds ReadyForDelete only on deleted objects (their delete handling ran in the same tick); they are in
        // no container.
        foreach (GameObject x in map.Values)
        {
            x.Deleted = x.ReadyForDelete && x.Container is null;
        }

        game.IdCounter = d.NextId;
        game.Ready = d.Ready;
        // The mission manager is live for both sides once the game is ready.
        if (game.Ready)
        {
            (game.MissionManager.Observed, game.MissionManager.LiveSides) = (SideSet.Both, SideSet.Both);
        }

        game.BattleRequired = d.BattleRequired;
        game.VictoryState = d.VictoryState;
        game.StoryFlags = d.StoryFlags ?? new();
        game.WaveTick = d.WaveTick;
        foreach (int[] e in d.WaveCounts)
        {
            game.WaveCounts[(Owner)e[0]] = e[1];
        }

        foreach (SideDto sd in d.Sides)
        {
            SideState s = game.Sides[sd.Side];
            s.MaintenanceCapacity = sd.MaintenanceCapacity;
            s.MaintenanceAllocated = sd.MaintenanceAllocated;
            s.Demand = sd.Demand;
            s.Exceeded = sd.Exceeded;
            s.Speed = sd.Speed;
            s.RawStock = sd.RawStock;
            s.RefinedStock = sd.RefinedStock;
            s.RefineryWaitList.AddRange(sd.RefineryWaitList.Select(w => new WaitEntry((Facility)ObjectOf((uint)w[0]),
                (int)w[1])));
            s.ManufacturingWaitList.AddRange(sd.ManufacturingWaitList
                .Select(w => new WaitEntry((Facility)ObjectOf((uint)w[0]), (int)w[1])));
            sd.ResearchPoints.CopyTo(s.ResearchPoints, 0);
            sd.ResearchOrder.CopyTo(s.ResearchOrder, 0);
            sd.ResearchExhausted.CopyTo(s.ResearchExhausted, 0);
            s.CostScale = sd.CostScale;
            s.RecruitmentDone = sd.RecruitmentDone;
        }
        foreach (ViewDto v in d.Views)
        {
            game.Views[(ObjectOf(v.Object), v.Side)] = new View
            {
                Owner = v.Owner,
                Parent = ObjectOrNull<GameObject>(v.Parent),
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
                BuilderKey = ObjectOrNull<ManufacturingManager>(v.BuilderKey),
                EnrouteActive = v.EnrouteActive,
                RoleMission = ObjectOrNull<Mission>(v.RoleMission),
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
                DefensesUpdated = v.DefensesUpdated,
            };
        }

        foreach (TimerDto t in d.Timers)
        {
            object? subject = t.Subject is { } r ? ObjectOf(r) : t.SubjectSide != Owner.None ? game.Sides[t.SubjectSide]
                : null;
            TimerCatalogue.Slot(game, t.Type, t.Target, subject).Restore(t.Serial, t.Base, t.Variance, t.Active);
        }
        foreach (EventDto e in d.Events)
        {
            game.Clock.RestoreTimed(new TimerEvent(game.Timers[(e.Type, e.Target)], e.Serial, e.Base,
                e.Variance)
            { FireDay = e.FireDay });
        }

        Command ToCommand(CommandDto c) => new(c.Type, c.Side)
        {
            Targets = [.. c.Targets.Select((r, i) => (ObjectOf(r), c.Modes[i]))],
            ArgRef = ObjectOrNull<GameObject>(c.ArgRef),
            ArgInt = c.ArgInt,
            Fields = c.Fields,
            Decoys = [.. c.Decoys.Select(ObjectOf)],
            Serial = c.Serial,
            Sequence = c.Sequence,
            Text = c.Text,
        };
        foreach (CommandDto c in d.Commands)
        {
            game.Clock.Submit(ToCommand(c));
        }

        foreach (ControllerDto k in d.Controllers ?? [])
        {
            Ai.Controller controller = k.Kind switch
            {
                Ai.ControllerKind.Human => rand is null ? new Ai.HumanController(k.Side)
                    : new Ai.HumanController(k.Side) { Rand = rand(k.Side) },
                Ai.ControllerKind.Computer => rand is null ? new Ai.ComputerController(k.Side)
                : new Ai.ComputerController(k.Side) { Rand = rand(k.Side) },
                // Draws nothing.
                Ai.ControllerKind.OpenSWR => new Ai.OpenSWRController(k.Side),
                _ => throw new InvalidDataException($"Controller of side {k.Side} has the unknown kind {k.Kind}."),
            };
            controller.NextSequence = k.NextSequence;
            foreach (CommandDto c in k.Outbox)
            {
                controller.Append(ToCommand(c));
            }

            if (controller is Ai.ComputerController computer)
            {
                computer.Restore(k.Issued, k.DaysSinceReset);
            }

            if (controller is Ai.OpenSWRController openswr)
            {
                openswr.Load(game, k.Issued, k.OpenSWR);
            }

            if (controller is Ai.HumanController human && k.Advisor is { } advisor)
            {
                human.Advisor = Advisor.Load(game, k.Side, advisor, () => game.Clock.Tick);
            }

            game.Controllers[k.Side] = controller;
        }
        game.Clock.Restore(d.Tick, d.Day, d.TicksPerDay, d.SubTick, d.DayDue, d.Serial);
        game.Random.Restore(d.RngState, d.RngDraws);
        if (d.Log is not null)
        {
            game.Log.AddRange(d.Log);
        }

        game.FilterMode = d.FilterMode ?? MapFilter.Off;
        if (d.Windows is not null)
        {
            game.Windows.AddRange(d.Windows);
        }

        Messages.Migrate(game);
        // The computer AI continues: restored, then the original's load effects with their draws (side 1, side 2). A
        // save made before game start has none and keeps the rebuild path: game start on the first tick (not the
        // original's behaviour).
        if (d.Controllers?.Any(k => k.Computer is not null) == true)
        {
            foreach (ControllerDto k in d.Controllers)
            {
                if (k.Computer is { } ai && game.Controllers[k.Side] is Ai.ComputerController computer)
                {
                    computer.Load(ai, game, ObjectOf);
                }
            }

            Ai.Controller.AfterLoad(game);
        }
        return game;
    }

    // Kinds whose type comes straight from the save: it must name a record of the game data (readers resolve it).
    /// <summary>An object whose id comes from its definition must have the saved id.</summary>
    static uint Typed(ObjectDto d, GameDefinitions defs) =>
        defs.Resolve(d.Type) is not null ? d.Type
        : throw new InvalidDataException(
        $"Object {d.Id} has type {Family.Of(d.Type)}:{SdRef.IndexOf(d.Type)}, not in the game data.");

    static T Check<T>(T o, ObjectDto d) where T : GameObject =>
        o.Id == d.Id ? o
        : throw new InvalidDataException(
        $"Object {Family.Of(d.Type)}:{SdRef.IndexOf(d.Type)} has id {o.Id}, saved {d.Id}.");
}
