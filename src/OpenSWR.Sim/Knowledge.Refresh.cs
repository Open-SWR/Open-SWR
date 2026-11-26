using OpenSWR.Data.Dat;

namespace OpenSWR.Sim;

/// <summary>Knowledge part: view copies, refresh, roles and ObservedBy.</summary>
public static partial class Knowledge
{
    /// <summary>
    /// Core-system support copy (run from the support hook with context 3): for side 1 then side 2 a non-live
    /// view (created fresh if missing: owner 3, flags clear) takes the new support, posting the Support view message
    /// when it changed; live views mirror already. Every post-setup writer (trace run 13); called after the support
    /// hook, core systems only.
    /// </summary>
    internal static void CopySupport(GameState game, StarSystem s)
    {
        foreach (Owner side in Sides.Where(side => !IsLive(s, side)))
        {
            if (!game.Views.TryGetValue((s, side), out View? v))
            {
                game.Views[(s, side)] = v = new View { Owner = Owner.Neutral };
            }

            Changed(game, side, ViewMessageType.Support, s, v.Support != s.Support);
            v.Support = s.Support;
        }
    }

    /// <summary>
    /// Core-system Uprising copy (run from the Uprising hook after its body, context 3): for side
    /// 1 then side 2 a non-live view (created fresh if missing) takes the Uprising value, posting the Uprising view
    /// message when it changed; live views mirror already (their notification came from the setter).
    /// </summary>
    internal static void CopyUprising(GameState game, StarSystem s)
    {
        foreach (Owner side in Sides.Where(side => !IsLive(s, side)))
        {
            if (!game.Views.TryGetValue((s, side), out View? v))
            {
                game.Views[(s, side)] = v = new View { Owner = Owner.Neutral };
            }

            Changed(game, side, ViewMessageType.Uprising, s, v.Uprising != s.Uprising);
            v.Uprising = s.Uprising;
        }
    }

    /// <summary>
    /// The view copy of NeverBeenControlled into side s's view (no post here: the full refresh posts through
    /// <see cref="GameState.ViewRefreshed"/>). A missing entry stands for a fresh view (clear).
    /// </summary>
    static void CopyNeverControlled(GameState game, StarSystem s, Owner side)
    {
        if (game.Views.TryGetValue((s, side), out View? v))
        {
            v.NeverBeenControlled = s.NeverBeenControlled;
        }
        else if (s.NeverBeenControlled)
        {
            game.Views[(s, side)] = new View { Owner = Owner.Neutral, NeverBeenControlled = true };
        }
    }

    /// <summary>
    /// The real NeverBeenControlled setter, after a change: side 1 then side 2, each live view takes the value; a
    /// change of the view posts the NeverBeenControlled view message after game-ready (A = the system when the new
    /// value is set, standing in for the message's new value). Frozen views keep theirs.
    /// </summary>
    internal static void NeverControlledChanged(GameState game, StarSystem s)
    {
        foreach (Owner side in Sides.Where(side => IsLive(s, side)))
        {
            if (NeverControlled(game, s, side) == s.NeverBeenControlled)
            {
                continue;
            }

            CopyNeverControlled(game, s, side);
            if (game.Controllers.ContainsKey(side) && game.Ready)
            {
                game.Messages.Add((side, ViewMessageType.NeverBeenControlled, s, s.NeverBeenControlled ? s : null,
                    null));
            }
        }
    }

    /// <summary>
    /// Side s's view value of NeverBeenControlled (live views too: the view keeps its own copy; fresh: clear).
    /// </summary>
    public static bool NeverControlled(GameState game, StarSystem s, Owner side) =>
        game.Views.TryGetValue((s, side), out View? v) && v.NeverBeenControlled;

    /// <summary>A frozen view's field write that changed it posts its message to the side's controller.</summary>
    static void Changed(GameState game, Owner side, ViewMessageType type, GameObject o, bool changed)
    {
        if (changed && game.Controllers.ContainsKey(side) && game.Ready)
        {
            game.Messages.Add((side, type, o, null, null));
        }
    }

    /// <summary>
    /// Full refresh of side s's view (a knowledge refresh copy posts per changed field) (context 3 or 2: only a frozen
    /// view changes; a live one mirrors already).
    /// </summary>
    /// Characters / special forces: a changed RoleMissionKey copy posts the agent-mission notification
    /// (FactKind.AgentMission) (view value to current).
    internal static void Refresh(GameState game, GameObject o, Owner side)
    {
        if (IsLive(o, side))
        {
            return;
        }

        Mission? stale = Role(game, o, side);
        // Every field the copy changes posts its message.
        game.ViewRefreshed(o, side);
        Snapshot(game, o, side);
        PostRole(game, o, stale);
    }

    /// <summary>The frozen view's RoleMissionKey (a fresh view: none).</summary>
    static Mission? Role(GameState game, GameObject o, Owner side) => game.Views.TryGetValue((o, side), out View? v)
        ? v.RoleMission : null;

    /// <summary>
    /// Role chain hook: the copy changed the view's RoleMissionKey and posts the agent-mission notification
    /// (FactKind.AgentMission).
    /// </summary>
    static void PostRole(GameState game, GameObject o, Mission? stale)
    {
        if (o is Agent a && stale != a.Mission)
        {
            Missions.PostRole(game, a, stale, a.Mission);
        }
    }

    /// <summary>
    /// Final move of a destroyed object into staging: the parent-change hook runs the staging pass on the side-1 view,
    /// then side 2 (<see cref="Pass"/>), before the parent-change notification (FactKind.ParentChanged). The parent
    /// copy ran the same passes already (<see cref="ParentCopy"/>); this repeat reaches only views that got no pass
    /// there (a frozen view already in staging or inside a dropped view).
    /// </summary>
    internal static void AtStaging(GameState game, GameObject o)
    {
        foreach (Owner side in Sides)
        {
            Pass(game, o, side);
        }
    }

    /// <summary>
    /// The pass for the processing view of <paramref name="side"/> (<paramref name="pv"/> = its frozen view,
    /// null when live): real key not none: real := none (posts nothing) and copied into the side-1, then side-2 view
    /// (frozen ones included), each changed copy posts a notification when its side's flag is set (the processing
    /// side's = <paramref name="flag"/>, the other 1); live views post once together (the sim's setter posts one
    /// notification per real change). Then the processing view is copied again with both flags set: a live view mirrors
    /// (nothing); a frozen one still holding a mission while the real key was already none takes none and posts a
    /// notification. A frozen view that is not processed keeps its mission.
    /// </summary>
    static void RoleClear(GameState game, Agent a, Owner side, bool flag, View? pv)
    {
        if (a.Mission is not { } real)
        {
            if (pv is { RoleMission: { } h })
            { pv.RoleMission = null; Missions.PostRole(game, a, h, null); }
            return;
        }
        a.Mission = null;
        // Live views post through the real value once, as the setter (Missions.SetMission).
        bool live = false;
        foreach (Owner w in Sides)
        {
            Mission? held = live ? null : real;
            if (IsLive(a, w))
            {
                live = live || w != side || flag;
            }
            else
            {
                // Fresh view: none already.
                if (!game.Views.TryGetValue((a, w), out View? v))
                {
                    continue;
                }

                (held, v.RoleMission) = (v.RoleMission, null);
            }
            if (held is { } x && (w != side || flag))
            {
                Missions.PostRole(game, a, x, null);
            }
        }
    }

    /// <summary>
    /// What side s sees of o. Location through the view's parents; a system or abode is its own location. A
    /// never-refreshed (fresh) view: owner 3, no flags set (not Completed), systems not Populated, support 0.
    /// </summary>
    public static Seen See(GameState game, GameObject o, Owner side)
    {
        if (side is not (Owner.Alliance or Owner.Empire) || IsLive(o, side))
        {
            var sys = o as StarSystem;
            return new(o.Owner, o.Destroyed, o.Enroute, Missions.Location(o), sys?.Uprising ?? false,
            sys?.Populated ?? false,
                (o as Character)?.Captured ?? false, sys?.Support ?? 0, o.Completed, o.BuilderKey,
                sys?.Explored ?? false,
                o.EnrouteActive, sys?.Blockade ?? false, sys?.Battle ?? false);
        }
        game.Views.TryGetValue((o, side), out View? v);
        GameObject? location = o is StarSystem || IsAbode(o) ? o
            : v?.Parent is not { } p ? null
            : p is StarSystem || IsAbode(p) ? p : p.Container is null
                && p.System is { } managed ? managed : See(game, p, side).Location;
        return new(v?.Owner ?? Owner.Neutral, v?.Destroyed ?? false, v?.Enroute ?? false, location,
        v?.Uprising ?? false, v?.Populated ?? false,
            v?.Captured ?? false, v?.Support ?? 0, v?.Completed ?? false, v?.BuilderKey, v?.Explored ?? false,
            v?.EnrouteActive ?? false, v?.Blockade ?? false, v?.Battle ?? false);
    }

    /// <summary>
    /// Damaged and the speed of side s's view of a capital ship: the real values while live, else the frozen view's (a
    /// fresh view: not Damaged).
    /// </summary>
    public static (bool Damaged, int Speed) Damage(GameState game, GameObject o, Owner side)
    {
        if (IsLive(o, side))
        {
            return (o.Damaged, Orders.Speed(game, o));
        }

        return game.Views.TryGetValue((o, side), out View? v) ? (v.Damaged, v.Speed) : (false, 0);
    }

    /// <summary>Location of side s's view of o; null = unknown.</summary>
    public static GameObject? Location(GameState game, GameObject o, Owner side) => See(game, o, side).Location;

    /// <summary>
    /// Command target check (class callback 0) on side s's view: location = its BuilderKey's location if the view
    /// is not Completed, else its own location; none gives Refusal.NoTargetLocation, Refusal.TargetLocationDestroyed
    /// for a Destroyed view. Null = valid.
    /// </summary>
    public static OrderResult? TargetCheck(GameState game, GameObject o, Owner side)
    {
        Seen v = See(game, o, side);
        GameObject? location = v.Completed ? v.Location : v.BuilderKey is { } b ? Missions.Location(b) : null;
        return location is not null ? null : v.Destroyed ? Refusal.TargetLocationDestroyed : Refusal.NoTargetLocation;
    }

    // ObservedBy.

    /// <summary>
    /// Classes that inherit ObservedBy: fleets, troops, ships, fighters, facilities (families [8, 48)).
    /// </summary>
    static bool Inherits(GameObject o) => Family.Of(o.Type) is >= Families.Fleet and < Families.MajorCharacter;

    /// <summary>
    /// ObservedBy recompute of a content: the parent's ObservedBy if the parent is set, the object is not
    /// EnrouteActive and its class inherits, else 0; systems: <see cref="RecomputeSystem"/>.
    /// </summary>
    internal static void RecomputeObserved(GameState game, GameObject o)
    {
        // Setup bypasses the setters; step 24 initialises the live states.
        if (!game.Ready)
        {
            return;
        }

        if (o is StarSystem || !Inherits(o))
        {
            return;
        }

        Set(game, o, o.Container is { } p && !o.EnrouteActive ? p.Observed : SideSet.None);
    }

    /// <summary>
    /// System ObservedBy: side s owns it or a Usable fleet of s is directly in it. Run by the owner hook (after
    /// game-ready) and on a fleet's Usable change there.
    /// </summary>
    internal static void RecomputeSystem(GameState game, StarSystem s)
    {
        // Setup bypasses the setters; step 24 initialises the live states.
        if (!game.Ready)
        {
            return;
        }

        SideSet observed = SideSet.None;
        foreach (Owner side in Sides)
        {
            if (s.Owner == side || s.Contents.Any(f => f is Fleet && f.Usable && f.Owner == side))
            {
                observed = observed.With(side, true);
            }
        }

        Set(game, s, observed);
    }

    /// <summary>
    /// ObservedBy setter (on change): live recompute, then every content's recompute (mode 4, recursive).
    /// </summary>
    static void Set(GameState game, GameObject o, SideSet observed)
    {
        if (o.Observed == observed)
        {
            return;
        }

        o.Observed = observed;
        RecomputeLive(game, o);
        foreach (GameObject x in o.Contents.ToList())
        {
            RecomputeObserved(game, x);
        }
    }
}
