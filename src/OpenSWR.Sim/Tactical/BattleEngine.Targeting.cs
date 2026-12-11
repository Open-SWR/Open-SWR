namespace OpenSWR.Sim;

/// <summary>Automatic battle engine part: candidate lists and targeting.</summary>
public static partial class BattleEngine
{
    /// <summary>Retreat: Withdrawn and out of the lists and its group; skips retreated / destroyed units.</summary>
    static void Retreat(Unit u, Side[] sides)
    {
        if (u.State is TacticalUnitState.Withdrawn or TacticalUnitState.Destroyed)
        {
            return;
        }

        u.State = TacticalUnitState.Withdrawn;
        sides[0].Undocked.Remove(u);
        Remove(u, sides);
    }

    /// <summary>
    /// Out of the pending list, its group (an empty group leaves the side's group list) and the side's fighter and
    /// non-fighter lists.
    /// </summary>
    internal static void Remove(Unit u, Side[] sides)
    {
        sides[0].Pending.Remove(u);
        if (u.Group is { } g)
        {
            g.Members.Remove(u);
            if (g.Members.Count == 0)
            {
                sides[u.Side].Groups.Remove(g);
            }
        }
        foreach (Side side in sides)
        {
            // An activated unit sits in side index 1's list.
            side.Ships.Remove(u);
            side.Fighters.Remove(u);
        }
    }

    /// <summary>Scene alive: finished, hull != 0, not withdrawn.</summary>
    internal static bool Alive(Unit? scene) => scene is { Unfinished: false, Withdrawn: false } && scene.Hull != 0;
    /// <summary>Scene attackable: alive and no Death Star shield facility.</summary>
    static bool Attackable(Unit? scene) => Alive(scene) && !scene!.Shielded;
    /// <summary>Carrier lookup: a Death Star's key finds no unit and gives the current scene's hangar.</summary>
    internal static Unit? Resolve(Unit? carrier, Side[] sides) => carrier is { Type: TacticalUnitType.DeathStarScene }
        ? sides[1].Scene : carrier;

    // Candidates and targeting (no draws).

    /// <summary>
    /// Threat: 15 * strength + 1.0 per passenger record aboard - 0.01 * R / base SRR - 0.01 * hf - 0.01 when Docked or
    /// Launching; the fire-record term is empty here. A fighter's base is rewritten by the read itself 1.0 while it has
    /// hull, 0 otherwise (Inferred for the 0 / 0 case).
    /// </summary>
    internal static double Threat(Unit u)
    {
        double shield = u.Type == TacticalUnitType.Fighter ? (u.Hull > 0 ? 1 : 0) : u.BaseShieldRecharge > 0
            ? ShieldRate(u) / u.BaseShieldRecharge : 0;
        return Rate(u, true, 1, false) * 15 + u.Passengers - 0.01 * shield - 0.01 * u.Hf
            - (u.State is TacticalUnitState.Docked or TacticalUnitState.Launching ? 0.01 : 0);
    }

    /// <summary>Wanted test: Active and weapon rate != 0.</summary>
    static bool Wanted(Unit u) => u.State == TacticalUnitState.Active && WeaponRate(u) != 0;

    /// <summary>
    /// Group rate: sum over the group's active members (Active, Recovering, JumpOrdered) of the unit rate on <paramref
    /// name="t"/>, rounded to float per member.
    /// </summary>
    internal static double GroupRate(Group g, Unit t, Side[] sides)
    {
        double acc = 0;
        foreach (Unit u in g.Members)
        {
            if (u.State is TacticalUnitState.Active or TacticalUnitState.Recovering or TacticalUnitState.JumpOrdered)
            {
                acc = F(acc + Rate(u, t, sides));
            }
        }

        return acc;
    }

    /// <summary>
    /// Candidates and targeting: the other side's non-fighter units and Active fighter units, wanted gives C, else
    /// Active gives U; its pending units Docked or Launching give C; each by -threat, ties by key; U
    /// appended. L = the fighters of C, then its non-fighters; C := its non-fighters, then L. Each own group not
    /// skipped (scorer skip test) goes to S2 if its leader has a laser, else S1; evaluator(S1, C), evaluator(S2, L).
    /// Groups keep their target until pooled again; an empty candidate list assigns nothing.
    /// </summary>
    internal static void Target(Side side, Side enemy, Side[] sides)
    {
        TtkFn ttk = (Unit t, Group g, ref double acc) => TimeToKill(t, g, ref acc, sides);
        // Scorer skip test (Inferred: a group field stays 0 throughout).
        Targeting(Candidates(side, enemy), side.Groups,
            new Scorer(g => SkipRule(g, side.Groups, Wanted, ttk), Wanted, ttk, (g, t) => g.Target = t), sides);
    }

    /// <summary>Time to kill (the scorer's TTK) with a cumulative rate: acc += the group's rate on t.</summary>
    internal delegate double TtkFn(Unit t, Group g, ref double acc);

    /// <summary>The side's targeting objects: scorer skip test, wanted test, TTK; the evaluator's assignment.</summary>
    internal sealed record Scorer(Func<Group, bool> Skip, Func<Unit, bool> Wanted, TtkFn Ttk, Action<Group,
        Unit> Assign);

    /// <summary>
    /// Targeting (shared by both engines): L = the fighters of C, then its non-fighters; C := its non-fighters, then
    /// L; each group not skipped goes to S2 if its leader has a laser, else S1; evaluator(S1, C), evaluator(S2, L).
    /// </summary>
    internal static void Targeting(List<Unit> c, IEnumerable<Group> groups, Scorer s, Side[] sides)
    {
        if (c.Count == 0)
        {
            return;
        }

        var l = c.Where(u => u.Type == TacticalUnitType.Fighter)
            .Concat(c.Where(u => u.Type != TacticalUnitType.Fighter)).ToList();
        c = [.. c.Where(u => u.Type != TacticalUnitType.Fighter), .. l];
        List<Group> s1 = [];
        List<Group> s2 = [];
        foreach (Group g in groups.ToList())
        {
            if (!s.Skip(g))
            {
                // No leader gives S1.
                (g.Leader is { } leader && HasLaser(leader) ? s2 : s1).Add(g);
            }
        }

        Evaluate(s1, c, s, sides);
        Evaluate(s2, l, s, sides);
    }

    /// <summary>
    /// Skip rule: a fighter formation with a member Docked or Launching; else the current target wanted and TTK &lt;
    /// 300 ( != -1) alone or cumulative over the side's other groups on it (each adds its rate, the last value counts).
    /// </summary>
    internal static bool SkipRule(Group g, IEnumerable<Group> sideGroups, Func<Unit, bool> wanted, TtkFn ttk)
    {
        if (g.Formation && g.Members.Any(u => u.State is TacticalUnitState.Docked or TacticalUnitState.Launching))
        {
            return true;
        }

        if (g.Target is not { } t || !wanted(t))
        {
            return false;
        }

        double acc = 0;
        double v = ttk(t, g, ref acc);
        if (v < 300 && v != -1)
        {
            return true;
        }

        foreach (Group o in sideGroups.Where(o => o != g && o.Target == t))
        {
            v = ttk(t, o, ref acc);
        }

        return v < 300 && v != -1;
    }

    /// <summary>Candidate list.</summary>
    internal static List<Unit> Candidates(Side side, Side enemy) => Candidates(enemy, side.Pending,
        state => state == TacticalUnitState.Active, Wanted);

    /// <summary>
    /// Candidate list (both battles): the enemy's ships and its fighters in a <paramref name="live"/> state; wanted
    /// ones and the enemy's pending units Docked or Launching give C, the other live ones U; each sorted by -threat,
    /// ties by key; U appended.
    /// </summary>
    internal static List<Unit> Candidates(Side enemy, List<Unit> pending, Func<TacticalUnitState, bool> live,
        Func<Unit, bool> wanted)
    {
        static List<Unit> Sort(IEnumerable<Unit> units) => [.. units.OrderBy(u => -Threat(u)).ThenBy(u => u.Key)];
        var listed = enemy.Ships.Concat(enemy.Fighters.Where(u => live(u.State))).ToList();
        List<Unit> c = Sort(listed.Where(wanted)
            .Concat(pending.Where(u => u.Side == enemy.Index && u.State is TacticalUnitState.Docked
            or TacticalUnitState.Launching)));
        c.AddRange(Sort(listed.Where(u => !wanted(u) && live(u.State))));
        return c;
    }

    /// <summary>
    /// Time to kill: acc += the group's rate on t; max(1, 0.65 * hull + shield) / (acc - R(t)) when positive, else -1
    /// (distance term 0 in automatic battles, Inferred).
    /// </summary>
    internal static double TimeToKill(Unit t, Group g, ref double acc, Side[] sides)
    {
        acc += GroupRate(g, t, sides);
        double value = Math.Max(1, 0.65 * t.Hull + t.Shield);
        double net = acc - ShieldRate(t);
        return net > 0 ? value / net : -1;
    }

    /// <summary>
    /// Evaluator over groups: per wanted candidate, the pool ranked by key (TTK in [0, 180], else
    /// 100000 - rate); one element gives assigned and the evaluator ends; else the walk from the last back to (not
    /// including) the first with the cumulative TTK (acc starting at the first's rate) assigns last...e once within [0,
    /// 180]. Leftovers gives the first wanted candidate, else the first candidate.
    /// </summary>
    static void Evaluate(List<Group> groups, List<Unit> targets, Scorer s, Side[] sides)
    {
        var pool = groups.ToList();
        static bool InRange(double x) => x >= 0 && x <= Horizon;
        foreach (Unit t in targets.Where(s.Wanted))
        {
            if (pool.Count == 0)
            {
                return;
            }

            // Stable.
            var k = pool.Select(g =>
            {
                double acc = 0;
                double ttk = s.Ttk(t, g, ref acc);
                return (Group: g, Key: InRange(ttk) ? ttk : 100000 - acc);
            }).OrderBy(x => x.Key).Select(x => x.Group).ToList();
            if (k.Count == 1)
            {
                s.Assign(k[0], t);
                return;
            }
            double sum = GroupRate(k[0], t, sides);
            for (int e = k.Count - 1; e > 0; e--)
            {
                if (InRange(s.Ttk(t, k[e], ref sum)))
                {
                    for (int i = k.Count - 1; i >= e; i--)
                    {
                        s.Assign(k[i], t);
                        pool.Remove(k[i]);
                    }

                    break;
                }
            }
        }
        if ((targets.FirstOrDefault(s.Wanted) ?? targets.FirstOrDefault()) is { } first)
        {
            foreach (Group g in pool)
            {
                s.Assign(g, first);
            }
        }
    }
}
