using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.AiMatch;

/// <summary>
/// Counts the openswr side's missions per kind while they are registered: started, task Succeeded / Failed, and
/// missions that ended without a success (see <see cref="MissionCount"/>).
/// </summary>
sealed class MissionCounter(GameState state, Owner openswr)
{
    readonly Dictionary<uint, (Owner Owner, MissionKind Kind)> _owners = [];
    readonly HashSet<uint> _ended = [];

    /// <summary>The counts per mission kind.</summary>
    public SortedDictionary<MissionKind, MissionCount> Missions { get; } = [];

    void Count(MissionKind kind, MissionCount add) =>
        Missions[kind] = Missions.GetValueOrDefault(kind, new(0, 0, 0)) + add;

    /// <summary>Reads the missions and the TaskStatus facts of one tick, then clears the facts.</summary>
    public void Tick()
    {
        foreach (Mission m in state.Missions.Where(m => !_owners.ContainsKey(m.Ref)))
        {
            _owners[m.Ref] = (m.Owner, m.Kind);
            if (m.Owner == openswr)
            {
                Count(m.Kind, new(1, 0, 0));
            }
        }
        // Foiled (FoiledEnRoute / Foiled), or ended early without a success (a rescue that succeeded ends with
        // ObjectiveInvalid after its task Succeeded: not counted).
        foreach (Mission m in state.Missions.Where(m => (m.Owner == openswr)
            && ((m.CompletionStatus is MissionCompletion.FoiledEnRoute or MissionCompletion.Foiled)
                || ((m.CompletionStatus is not (MissionCompletion.None or MissionCompletion.Done))
                    && (m.TaskStatus != MissionTaskStatus.Succeeded)))
            && _ended.Add(m.Ref)))
        {
            Count(m.Kind, new(0, 0, 0, 1));
        }

        foreach (Fact f in state.FactTrace!.Where(f => f.Kind == FactKind.TaskStatus
            && (MissionTaskStatus)f.New is MissionTaskStatus.Failed or MissionTaskStatus.Succeeded))
        {
            if (_owners.TryGetValue(f.Object, out (Owner Owner, MissionKind Kind) o) && o.Owner == openswr)
            {
                Count(o.Kind,
                (MissionTaskStatus)f.New == MissionTaskStatus.Succeeded ? new(0, 1, 0) : new(0, 0, 1));
            }
        }

        state.FactTrace!.Clear();
    }
}

/// <summary>
/// Tracks system owner changes (each tick compared with the state before it), the systems lost to troop assault with
/// the loser's position the day before, and the production mix per side, 100-day period and category.
/// </summary>
sealed class OwnerTracker
{
    readonly GameState _state;
    readonly Owner _openswr;
    readonly Dictionary<StarSystem, (Owner Owner, bool Uprising, int OwnerTroops)> _before;
    // The owner's troops and the system's value for its owner at the start of the previous day (facilities change
    // owner with the system, so the value is taken before the loss).
    Dictionary<StarSystem, (int Troops, int Value, int Fighters, int Guns)> _yesterday;
    Dictionary<StarSystem, (int Troops, int Value, int Fighters, int Guns)> _today;
    // The openswr side's covered defence targets at the start of the previous day.
    HashSet<StarSystem> _defendedYesterday = [];
    HashSet<StarSystem> _defendedToday = [];
    int _troopDay;
    // First day of a continuous foreign fleet presence.
    readonly Dictionary<StarSystem, int> _orbitSince = [];
    int _created;

    /// <summary>Starts tracking from the current state.</summary>
    public OwnerTracker(GameState state, Owner openswr)
    {
        _state = state;
        _openswr = openswr;
        _before = state.Systems.ToDictionary(s => s, Match.Snapshot);
        _yesterday = state.Systems.ToDictionary(s => s, s => (Troops: 0, Value: 0, Fighters: 0, Guns: 0));
        _today = _yesterday;
        _troopDay = state.Day;
        _created = state.Created.Count;
    }

    /// <summary>The owner changes seen so far.</summary>
    public List<OwnerChange> Changes { get; } = [];

    /// <summary>The systems lost to troop assault so far.</summary>
    public List<AssaultLoss> Assaults { get; } = [];

    /// <summary>Units built and their maintenance per side, 100-day period and category.</summary>
    public Dictionary<(Owner Side, int Period, ProductCategory Category), (int Units, int Maintenance)> Production { get; } = [];

    int OwnTroops(StarSystem s, Owner o) => s.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == o);

    /// <summary>Reads one tick.</summary>
    public void Tick()
    {
        if (_state.Day != _troopDay)
        {
            NewDay();
        }

        Orbits();
        OwnerChanges();
        NewProducts();
    }

    void NewDay()
    {
        (_yesterday, _troopDay) = (_today, _state.Day);
        (_defendedYesterday, _defendedToday) = (_defendedToday,
            (_state.Controllers[_openswr] as OpenSWRController)?.DefendedSystems.ToHashSet() ?? []);
        Dictionary<Owner, Sector?> homes = new[] { Owner.Alliance, Owner.Empire }.ToDictionary(o => o,
            o => OpenSWRController.HomeSector(_state, o));
        _today = _state.Systems.ToDictionary(s => s, s => (OwnTroops(s, s.Owner),
            s.Owner is Owner.Alliance or Owner.Empire
            ? OpenSWRController.SystemValue(_state, s.Owner, s, homes[s.Owner], x => (x.Owner, x.Populated)) : 0,
            s.Contents.Count(x => x.Owner == s.Owner && x.Usable && Family.IsFighter(x.Type)),
            s.Contents.Count(x => x.Owner == s.Owner && x.Usable
            && Family.Of(x.Type) is >= Families.IonCannon and < Families.PlanetaryShield)));
    }

    void Orbits()
    {
        foreach (StarSystem s in _state.Systems)
        {
            bool foreign = s.Contents.Any(x => x is Fleet f && f.Usable && f.Existing
                && (f.Owner is Owner.Alliance or Owner.Empire) && (f.Owner != s.Owner));
            if (!foreign)
            {
                _orbitSince.Remove(s);
            }
            else
            {
                _orbitSince.TryAdd(s, _state.Day);
            }
        }
    }

    void OwnerChanges()
    {
        foreach (StarSystem s in _state.Systems)
        {
            (Owner Owner, bool Uprising, int OwnerTroops) was = _before[s];
            if (s.Owner != was.Owner)
            {
                ChangeCause cause = Match.Cause(s, was.Uprising, was.OwnerTroops);
                Changes.Add(new(_state.Day, s.Ref, was.Owner, s.Owner, cause));
                if (cause == ChangeCause.Troops && was.Owner is Owner.Alliance or Owner.Empire)
                {
                    AssaultLost(s, was.Owner);
                }
            }
            _before[s] = Match.Snapshot(s);
        }
    }

    void AssaultLost(StarSystem s, Owner loser)
    {
        bool border = _state.Systems.Any(x => x.Owner == s.Owner && x != s
            && Orders.TravelDays(_state, x, s, Match.BorderSpeed) <= OpenSWRController.ReachDays);
        bool orbit = _orbitSince.TryGetValue(s, out int since) && _state.Day - since >= 1;
        (int troopsBefore, int value, int fighters, int guns) = _yesterday.GetValueOrDefault(s);
        bool battle = (_state.BattleTrace ?? []).Any(b => b.System == s && _state.Day - b.Day <= 3);
        Assaults.Add(new(_state.Day, loser, value, troopsBefore, OwnTroops(s, s.Owner), orbit, border,
            loser == _openswr && _defendedYesterday.Contains(s),
            fighters, guns, battle));
    }

    void NewProducts()
    {
        for (; _created < _state.Created.Count; _created++)
        {
            GameObject o = _state.Created[_created];
            if (o.Owner is not (Owner.Alliance or Owner.Empire) || Match.Category(o.Type) is not { } category)
            {
                continue;
            }

            (Owner Side, int Period, ProductCategory Category) key = (o.Owner, (_state.Day - 1) / 100, category);
            (int n, int m) = Production.GetValueOrDefault(key);
            Production[key] = (n + 1, m + _state.MaintenanceCost(o.Type));
        }
    }
}
