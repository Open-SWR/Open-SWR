namespace OpenSWR.Sim;

/// <summary>Tactical battle part: groups, formation navigators and the navigator turn.</summary>
public sealed partial class TacticalBattle
{
    // Groups and navigators.

    /// <summary>
    /// A navigator for a group: line for a task force, fighter for a fighter group; founded by the first member
    /// (heading by its key, nav point at its position), then every member added in the order it joined.
    /// </summary>
    void Found(TacticalGroup g)
    {
        var members = g.G.Members.Select(m => _byUnit[m]).Where(g.Members.Contains).ToList();
        g.Nav = new Navigator(g.Fighters ? TacticalFormation.Fighter : TacticalFormation.Line,
            members.FirstOrDefault()?.Key ?? 0);
        foreach (TacticalUnit? u in members)
        {
            AddToNav(g.Nav, u);
        }
    }

    /// <summary>
    /// Add member: count + 1; largest count; spacing max(the spacing, size * 1.2); the first member sets the nav point
    /// and becomes leader; then the slot record for n = the new count.
    /// </summary>
    static void AddToNav(Navigator n, TacticalUnit u)
    {
        n.Count++;
        n.MaxCount = Math.Max(n.MaxCount, n.Count);
        n.Spacing = Math.Max(n.Spacing, u.Size * 1.2);
        if (n.Slots.Count == 0)
        {
            n.Point = u.Position;
            n.Leader = u;
        }
        n.Slots[u] = SlotOffset(n, n.Count, u);
    }

    /// <summary>
    /// Remove member: leader handover to the next member key (Inferred: the next higher key, else the lowest), records
    /// dropped, count - 1.
    /// </summary>
    static void RemoveFromNav(Navigator n, TacticalUnit u)
    {
        if (!n.Slots.Remove(u))
        {
            return;
        }

        n.Overrides.Remove(u);
        // Members at speed 0 are not counted (per-turn reset), so removals can outnumber the count.
        n.Count = Math.Max(0, n.Count - 1);
        if (n.Leader == u)
        {
            n.Leader = n.Slots.Keys.Where(k => k.Key > u.Key).MinBy(k => k.Key) ?? n.Slots.Keys.MinBy(k => k.Key);
        }
    }

    static readonly V3[] SphereDirections =
    [
        new(1, -1, 0), new(0, 0, 1), new(0, 0, -1), new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0),
        new(1, 1, 1),
        new(-1, -1, -1), new(-1, 1, 1), new(1, -1, -1), new(1, -1, 1), new(-1, 1, -1), new(-1, -1, 1), new(1, 1, -1),
        new(0, -1, -1),
        new(0, -1, 1), new(-1, 1, 0), new(1, 1, 0), new(0, -1, -1), new(0, 1, 1), new(-1, -1, 0),
    ];

    /// <summary>
    /// Slot offsets (desired position = nav point - offset; h = the heading at the add): line, sphere
    /// (absolute directions), fighter (x / y outputs from the decompile only).
    /// </summary>
    internal static V3 SlotOffset(Navigator nav, int n, TacticalUnit u)
    {
        V3 h = nav.Heading;
        double sigma = n % 2 == 1 ? 1 : -1;
        if (nav.Kind == TacticalFormation.Sphere)
        {
            return SphereDirections[n % 22].Normalised() * (((n / 22) * 0.25 + 1) * 12.5);
        }

        if (n == 1)
        {
            return V3.Zero;
        }

        if (nav.Kind == TacticalFormation.Line)
        {
            double s = Math.Max(nav.Spacing, u.Size * 1.2),
                k = Math.Truncate(sigma * s) * (Math.Max(n, nav.MaxCount) / 2);
            return new V3(-h.Z * k, 0, h.X * k);
        }
        double i = Math.Truncate(sigma * 3 * -1.5);
        double m = 1 - i * (n / 2);
        double a = m * Math.PI;
        double al = a * 2 / 3;
        double be = a * 0.5;
        double ga = a * 0.4;
        double z1 = Math.Sin(al) * h.X + Math.Cos(al) * h.Z;
        double x1 = Math.Cos(al) * h.X - Math.Sin(al) * h.Z;
        double y2 = Math.Sin(be) * z1 + Math.Cos(be) * h.Y;
        double z2 = Math.Cos(be) * z1 - Math.Sin(be) * h.Y;
        return new V3(Math.Sin(ga) * x1 + Math.Cos(ga) * y2, Math.Cos(ga) * x1 - Math.Sin(ga) * y2, z2);
    }

    /// <summary>
    /// Formation change (set-formation message): 1 sphere, 3 fighter (only with a fighter leader), else 2 line; the
    /// navigator is deleted and every member re-added in member-list order (Inferred: the new navigator is founded by
    /// the first member).
    /// </summary>
    internal void ChangeFormation(TacticalGroup g, TacticalFormation kind)
    {
        if (!_groups.Contains(g))
        {
            return;
        }

        kind = kind == TacticalFormation.Sphere ? TacticalFormation.Sphere
            : kind == TacticalFormation.Fighter && g.Members.FirstOrDefault() is { Fighter: true }
            ? TacticalFormation.Fighter : TacticalFormation.Line;
        // The new navigator is founded on the simulation leader, then the other members are added.
        TacticalUnit? founder = g.SimLeader is { } l && g.Members.Contains(l) ? l : g.Members.FirstOrDefault();
        g.Nav = new Navigator(kind, founder?.Key ?? 0);
        if (founder is not null)
        {
            AddToNav(g.Nav, founder);
        }

        foreach (TacticalUnit u in g.Members)
        {
            if (u != founder)
            {
                AddToNav(g.Nav, u);
            }
        }
    }

    /// <summary>
    /// A unit leaves its group (destroyed, withdrawn, moved to another group): member lists and navigator.
    /// </summary>
    void Leave(TacticalUnit t)
    {
        if (t.Group is not { } g)
        {
            return;
        }

        g.Members.Remove(t);
        g.G.Members.Remove(t.U);
        if (g.SimLeader == t)
        {
            // Lowest other key of the member list (key order), else none.
            g.SimLeader = g.Members.FirstOrDefault();
        }

        if (g.G.Members.Count == 0)
        {
            // An empty group leaves the side's group list.
            Sides[g.Side].Groups.Remove(g.G);
        }

        if (g.Nav is { } n)
        {
            RemoveFromNav(n, t);
        }

        t.Group = null;
        t.U.Group = null;
    }

    /// <summary>
    /// A unit joins a group in the simulation (task-force create and join messages): out of its old group, into the
    /// member list (key order) and the navigator. Inferred: a withdrawn or destroyed unit does not join; a group
    /// emptied before takes its place in the side's group list again.
    /// </summary>
    void Join(TacticalGroup g, TacticalUnit t, bool leader = false)
    {
        if (t.Group == g || t.State is TacticalUnitState.Withdrawn or TacticalUnitState.Destroyed)
        {
            return;
        }

        if (leader || g.SimLeader is null)
        {
            // Set by the task-force create message; a join only while the simulation leader is none.
            g.SimLeader = t;
        }

        Leave(t);
        if (!Sides[g.Side].Groups.Contains(g.G))
        {
            Sides[g.Side].Groups.Add(g.G);
        }

        g.G.Members.Add(t.U);
        int at = g.Members.FindIndex(m => m.Key > t.Key);
        g.Members.Insert(at < 0 ? g.Members.Count : at, t);
        (t.Group, t.U.Group) = (g, g.G);
        if (g.Nav is { } n)
        {
            AddToNav(n, t);
        }
    }

    // Navigator per turn.

    static readonly V3[] Sidesteps = [new(20, 0, 0), new(-20, 10, 5), new(5, 0, 20), new(0, -10, -20)];

    /// <summary>
    /// Group speed = the slowest moving member's speed, turn rate = the slowest-turning moving member's, sidesteps of
    /// blocked capital ships in a stuck formation (every 12 clock units), the stuck counter. Clock = the stamp base.
    /// </summary>
    void NavTurn(TacticalGroup g)
    {
        Navigator n = g.Nav!;
        double speed = float.MaxValue;
        var rate = new V3(99, 99, 99);
        int count = 0;
        double clock = Stamp;
        foreach (TacticalUnit u in g.Members)
        {
            double s = Speed(u);
            if (s <= 0)
            {
                continue;
            }

            speed = Math.Min(speed, s);
            if (u.TurnRate < rate.Length)
            {
                rate = new V3(u.TurnRate, 0, 0);
            }

            count++;
            if (u.Fighter)
            {
                continue;
            }

            if (u.Blocked && n.Velocity.IsZero && n.Stuck >= 5)
            {
                if (clock - u.SideTimer > 12.0)
                {
                    u.SideTimer = clock;
                    n.Overrides.Remove(u);
                    // Keys are positive.
                    u.OverrideIndex = (u.Key + 1 + u.OverrideIndex) % 4;
                    n.Overrides[u] = Sidesteps[u.OverrideIndex];
                }
            }
            else if (!u.Blocked && clock - u.SideTimer > 12.0)
            {
                n.Overrides.Remove(u);
            }
        }
        n.GroupSpeed = speed == float.MaxValue ? 0 : speed;
        n.TurnRate = rate;
        n.Count = count;
        n.Stuck = n.Point == n.Previous ? n.Stuck + 1 : 0;
        n.Previous = n.Point;
    }
}
