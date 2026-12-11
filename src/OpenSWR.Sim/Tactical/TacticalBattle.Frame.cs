namespace OpenSWR.Sim;

/// <summary>Tactical battle part: fixed-step frame update, spatial trees and neighbour queries.</summary>
public sealed partial class TacticalBattle
{
    // Frames and spatial trees.

    /// <summary>
    /// openswr design (not original): the frame update runs at this fixed step, 20 per turn, so a battle is
    /// reproducible for one seed; the original integrates the real frame time.
    /// </summary>
    public const double FrameMs = 50;
    // The world's latency in turns.
    const int Latency = 3;
    // The clamp constants are float( -/+ 2/3).
    static readonly double Bound = (float)(2.0 / 3);

    /// <summary>Side forward vector: side index 0 faces +z, side index 1 -z.</summary>
    static V3 Forward(int side) => new(0, 0, side == 0 ? 1 : -1);

    /// <summary>
    /// One frame update of <paramref name="dt"/> ms: the group per-frame updates (side 0's groups, then
    /// side 1's), then every unit of the world list in state 2 (taken out of its tree, frame update, each coordinate
    /// clamped to +/- (2/3)*W, put back), a unit in state 7 runs the hyperspace timer.
    /// </summary>
    internal void Frame(double dt)
    {
        foreach (TacticalUnit u in _units)
        {
            u.Previous = u.Position;
        }

        foreach (TacticalGroup g in GroupsInOrder())
        {
            if (g.Nav is null)
            {
                continue;
            }

            if (g.Fighters)
            {
                FighterGroupFrame(g, dt);
            }
            else
            {
                TaskForceFrame(g, dt);
            }
        }
        double lim = Size * Bound;
        foreach (TacticalUnit t in _units)
        {
            if (t.State == TacticalUnitState.Active)
            {
                if (t.Fighter)
                {
                    FighterFrame(t, dt);
                }
                else
                {
                    ShipFrame(t, dt);
                }

                V3 p = t.Position;
                t.Position = new V3(Math.Clamp(p.X, -lim, lim), Math.Clamp(p.Y, -lim, lim), Math.Clamp(p.Z, -lim, lim));
            }
            else if (t.State == TacticalUnitState.Accelerating)
            {
                Hyperspace(t, dt);
            }
        }
    }

    /// <summary>Side 0's groups, then side 1's, in creation order; groups without members are skipped.</summary>
    List<TacticalGroup> GroupsInOrder()
        => [.. _groups.Where(g => g.Side == 0 && g.Members.Count > 0),
        .. _groups.Where(g => g.Side == 1 && g.Members.Count > 0)];

    /// <summary>
    /// In a spatial tree: the units of the world unit list (setup: not docked; launch adds; world remove takes out). A
    /// run member (DeathStarRun) stays in the unit list but leaves its tree.
    /// </summary>
    static bool InTree(TacticalUnit t) => t.InWorld && !t.Hidden;

    /// <summary>
    /// Tree walk: the capital-ship tree or the fighter tree, ordered by (x, key);
    /// from the unit's own place first toward lower x until the first entry <paramref name="beyond"/> the bound, then
    /// toward higher x likewise; never the unit itself. The trees are kept implicitly (sorted on each query): a unit is
    /// out of its tree only while its own frame update runs, and that is the query's own unit.
    /// </summary>
    IEnumerable<TacticalUnit> Walk(TacticalUnit t, bool fighters, Func<TacticalUnit, bool> beyond)
    {
        var tree = _units.Where(x => x.Fighter == fighters && x != t && InTree(x)).OrderBy(x => x.Position.X)
            .ThenBy(x => x.Key).ToList();
        int Compare(TacticalUnit x) => x.Position.X != t.Position.X ? x.Position.X.CompareTo(t.Position.X)
            : x.Key.CompareTo(t.Key);
        IEnumerable<TacticalUnit> lower = tree.Where(x => Compare(x) < 0).Reverse().TakeWhile(x => !beyond(x));
        IEnumerable<TacticalUnit> higher = tree.Where(x => Compare(x) > 0).TakeWhile(x => !beyond(x));
        return lower.Concat(higher);
    }

    /// <summary>Reach: |velocity| * 0.5 + size * 0.5556.</summary>
    static double Reach(TacticalUnit u) => u.Velocity.Length * 0.5 + u.Size * 0.5556;

    /// <summary>
    /// Neighbour query on the capital-ship tree: other capital ships with |dx| &lt;= R_N + R_own, |dy| &lt;= N.h + h +
    /// 0.4 * q0 and |dz| &lt;= R_N + R_own, in walk order, whatever their state. Inferred: each walk ends at the first
    /// entry whose |dx| exceeds its own R_N + R_own.
    /// </summary>
    internal List<TacticalUnit> Neighbours(TacticalUnit t, double q0)
    {
        double own = Reach(t);
        return [.. Walk(t, false, x => Math.Abs(x.Position.X - t.Position.X) > Reach(x) + own)
            .Where(x => Math.Abs(x.Position.Y - t.Position.Y) <= x.HalfHeight + t.HalfHeight + 0.4 * q0
                && Math.Abs(x.Position.Z - t.Position.Z) <= Reach(x) + own)];
    }

    /// <summary>Overlap test: |dy| &lt; h1 + h2 and horizontal distance &lt; (size1 + size2) * 0.5.</summary>
    static bool Overlaps(TacticalUnit a, IEnumerable<TacticalUnit> others) => others.Any(b =>
    {
        double dx = b.Position.X - a.Position.X;
        double dz = b.Position.Z - a.Position.Z;
        return Math.Abs(b.Position.Y - a.Position.Y) < a.HalfHeight + b.HalfHeight
        && Math.Sqrt(dx * dx + dz * dz) < (a.Size + b.Size) * 0.5;
    });

    /// <summary>
    /// Vertical classification: neighbours above / below, ceiling / floor, whether the unit is above the ceiling or
    /// below the floor.
    /// </summary>
    sealed class Vertical
    {
        /// <summary>Some neighbour counts as above.</summary>
        public bool NeighbourAbove;
        /// <summary>Some neighbour counts as below.</summary>
        public bool NeighbourBelow;
        /// <summary>The unit is above the ceiling.</summary>
        public bool AboveCeiling;
        /// <summary>The unit is below the floor.</summary>
        public bool BelowFloor;
        /// <summary>Floor height of the vertical classification.</summary>
        public double Floor = double.MinValue;
        /// <summary>Ceiling height of the vertical classification.</summary>
        public double Ceiling = double.MaxValue;
    }

    /// <summary>
    /// Neighbours above (neighbour above, ceiling, above ceiling), below (neighbour below, floor, below floor), then
    /// the level ones by the key tie-break; with both marks set, more room below (y - floor &gt; ceiling - y) makes the
    /// neighbour count as above, the marks unchanged.
    /// </summary>
    static Vertical Classify(TacticalUnit t, List<TacticalUnit> near)
    {
        var v = new Vertical();
        double y = t.Position.Y;
        double h = t.HalfHeight;
        void Above(TacticalUnit n)
        {
            v.Ceiling = Math.Min(v.Ceiling, n.Position.Y - n.HalfHeight - h);
            if (y > v.Ceiling)
            {
                v.AboveCeiling = true;
            }
        }
        void Below(TacticalUnit n)
        {
            v.Floor = Math.Max(v.Floor, n.Position.Y + n.HalfHeight + h);
            if (y < v.Floor)
            {
                v.BelowFloor = true;
            }
        }
        var level = new List<TacticalUnit>();
        foreach (TacticalUnit n in near)
        {
            double dy = n.Position.Y - y;
            if (dy > 0)
            {
                v.NeighbourAbove = true;
                Above(n);
            }
            else if (dy < 0)
            {
                v.NeighbourBelow = true;
                Below(n);
            }
            else if (!level.Contains(n))
            {
                level.Add(n);
            }
        }
        foreach (TacticalUnit n in level)
        {
            bool higher = n.Key > t.Key;
            if (higher ? !v.NeighbourBelow : (v.NeighbourAbove && !v.NeighbourBelow))
            {
                // Higher key: none below gives above; lower: one above and none below gives above.
                v.NeighbourAbove = true;
                Above(n);
            }
            else if (!v.NeighbourAbove)
            {
                // Higher key: one below and none above gives below; lower: none above gives below.
                v.NeighbourBelow = true;
                Below(n);
            }
            else if (y - v.Floor > v.Ceiling - y)
            {
                // Both set: more room.
                Above(n);
            }
            else
            {
                Below(n);
            }
        }
        return v;
    }
}
