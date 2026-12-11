namespace OpenSWR.Sim.Ai;

/// <summary>
/// Planner 14: names own completed, not travelling, unnamed capital ships (Rename command), up to 10 per run, from the
/// side's TEXTSTRA name lists by size class; active only while the model value is &gt; 0. Renames are not counted.
/// </summary>
public sealed class NamingPlanner() : Planner(PlannerType.Naming)
{
    uint? _saved;
    // Index into the ship records, -1 = 0 (not positioned).
    int _cursor = -1;
    int _counter;
    /// <summary>Name list size classes (indices into <see cref="Used"/>).</summary>
    enum NameSize { Small, Medium, Large }
    /// <summary>Small, medium and large name counters.</summary>
    public int[] Used { get; } = new int[3];

    /// <summary>
    /// Load: the walk cursor (a record pointer) is not saved; the next step positions it at the saved key's record,
    /// else the first.
    /// </summary>
    internal override void AfterLoad() => _cursor = -1;

    /// <summary>
    /// Step: a planner that is not Active gives counter 0, done and no cursor. A run starts with one call that only
    /// positions the cursor (the record of the saved key if it is a capital ship, else the first). Then one record per
    /// call: an own, completed, not travelling, unnamed ship gets a Rename command. After 10 renames the next call
    /// saves the next record's key and ends; at the list end the counter is 0 and the saved key is cleared.
    /// </summary>
    public override Command? Step(GameState game, ComputerController controller)
    {
        if (Status != PlannerStatus.Active)
        {
            (_counter, Done, _cursor) = (0, true, -1);
            return null;
        }

        WorldModel m = controller.Model;
        var keys = m.Ships.Keys.ToList();
        if (_cursor < 0)
        {
            int saved = _saved is { } k ? keys.IndexOf(k) : -1;
            _cursor = saved >= 0 ? saved : 0;
            return null;
        }
        if (_counter >= 10)
        {
            (_counter, Done) = (0, true);
            _saved = _cursor < keys.Count ? keys[_cursor] : null;
            _cursor = -1;
            return null;
        }
        if (_cursor >= keys.Count)
        {
            (_counter, Done, _saved, _cursor) = (0, true, null, -1);
            return null;
        }

        AiShip r = m.Ships[keys[_cursor++]];
        // The advance that reaches the list end finishes the run in the same call (clearing the saved key is Inferred).
        if (_cursor >= keys.Count)
        {
            (_counter, Done, _saved, _cursor) = (0, true, null, -1);
        }

        if (!r.Own || (r.Enroute || r.NotCompleted || r.Named))
        {
            return null;
        }

        if (!Done)
        {
            _counter++;
        }

        return new Command(CommandType.Rename, controller.Side)
        {
            Targets = [(r.Ship, GroupMode.Object)],
            Text = Name(m, controller, r.Ship.Type)
        };
    }

    /// <summary>Failure: priority cleared, the command dropped; the walk continues.</summary>
    public override void Failure(OrderResult result, Command command) => Priority = 0;

    /// <summary>TEXTSTRA id base of the small name list of the Alliance.</summary>
    const int AllianceSmallNames = 20992;
    /// <summary>TEXTSTRA id base of the medium name list of the Alliance.</summary>
    const int AllianceMediumNames = 21088;
    /// <summary>TEXTSTRA id base of the large name list of the Alliance.</summary>
    const int AllianceLargeNames = 21184;
    const int EmpireSmallNames = 20736;
    const int EmpireMediumNames = 20832;
    const int EmpireLargeNames = 20928;
    static readonly (int Base, int Count)[] AllianceLists = [(AllianceSmallNames, 20), (AllianceMediumNames, 35),
        (AllianceLargeNames, 16)];
    static readonly (int Base, int Count)[] EmpireLists = [(EmpireSmallNames, 39), (EmpireMediumNames, 34),
        (EmpireLargeNames, 32)];

    /// <summary>
    /// The next name of the ship's size list, larger ships falling back to smaller lists; none gives null (the current
    /// name is kept).
    /// </summary>
    string? Name(WorldModel m, ComputerController controller, uint type)
    {
        Product? p = m.Catalogue[type];
        int size = p is null ? -1 : p.LargeHull ? (int)NameSize.Large : p.MediumHull ? (int)NameSize.Medium
            : p.SmallHull ? (int)NameSize.Small : -1;
        (int Base, int Count)[] lists = controller.Side == Owner.Alliance ? AllianceLists : EmpireLists;
        for (int k = size; k >= 0; k--)
        {
            if (Used[k] < lists[k].Count)
            {
                return controller.Strings?.Invoke(lists[k].Base + Used[k]++);
            }
        }

        return null;
    }
}
