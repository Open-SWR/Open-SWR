using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Invariants the original keeps by construction, checked between ticks (test only): no non-live view entry is parented
/// to a deleted object and no character / special-force view holds a deleted mission; every mission's lock counter
/// equals the views holding it plus the missions whose objective it is; no lock decrement hits the floor; the view
/// table's parent index matches a full scan of the views. A live view's stored entry is skipped: a live view reads the
/// real object, so its entry is not state the original keeps.
/// </summary>
sealed class ViewInvariants
{
    static readonly Owner[] Sides = [Owner.Alliance, Owner.Empire];
    readonly GameState _game;
    List<GameObject> _known;
    readonly List<GameObject> _floored = [];

    /// <summary>Starts watching the game for lock decrements below zero.</summary>
    public ViewInvariants(GameState game)
    {
        _game = game;
        _known = [.. game.Created];
        game.LockFloor = o => _floored.Add(o);
    }

    /// <summary>
    /// The mission side's views holding a RoleMissionKey: live gives the real key, frozen gives the entry.
    /// </summary>
    static IEnumerable<(Agent Agent, Owner Side, Mission Mission)> Held(GameState game) =>
        from a in game.Created.OfType<Agent>().Concat(game.Characters).Distinct()
        from side in Sides
        let m = Knowledge.IsLive(a, side) ? a.Mission : game.Views.TryGetValue((a, side), out View? v) ? v.RoleMission
            : null
        where m is not null
        select (a, side, m);

    /// <summary>Checks the invariants after a tick; returns the breaks (empty when all hold).</summary>
    public List<string> Check(string where)
    {
        var errors = new List<string>();
        var deleted = _known.Where(o => o.Deleted).ToHashSet();
        _known = [.. _game.Created];
        if (deleted.Count > 0)
        {
            foreach (((GameObject x, Owner side), View? v) in _game.Views)
            {
                if (!Knowledge.IsLive(x, side) && v.Parent is { } p && deleted.Contains(p))
                {
                    errors.Add($"{where}: {side} view of {x.Ref} parented to deleted {p.Ref}");
                }
            }

            foreach ((Agent a, Owner side, Mission? m) in Held(_game))
            {
                if (deleted.Contains(m))
                {
                    errors.Add($"{where}: {side} view of {a.Ref} holds deleted mission {m.Ref}");
                }
            }
        }
        var count = Held(_game).GroupBy(h => h.Mission).ToDictionary(g => g.Key, g => g.Count());
        foreach (Mission m in _game.Missions)
        {
            if (m.Objective is Mission om)
            {
                count[om] = count.GetValueOrDefault(om) + 1;
            }
        }

        foreach (Mission m in _game.Missions)
        {
            if (m.LockCount != count.GetValueOrDefault(m))
            {
                errors.Add($"{where}: mission {m.Ref} lock {m.LockCount}, views {count.GetValueOrDefault(m)}");
            }
        }

        foreach (GameObject o in _floored)
        {
            errors.Add($"{where}: lock of {o.Ref} decremented at 0");
        }

        errors.AddRange(_game.Views.CheckIndex().Select(e => $"{where}: {e}"));
        _floored.Clear();
        return errors;
    }
}
