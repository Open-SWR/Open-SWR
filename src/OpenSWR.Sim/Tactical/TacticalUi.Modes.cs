namespace OpenSWR.Sim;

/// <summary>Tactical UI part: selection modes.</summary>
public sealed partial class TacticalUi
{
    // Modes.

    /// <summary>
    /// A mode object: subject, id, and handlers for unit, nav point, empty task-force button, empty click, Space,
    /// mission, tactic, superlaser, refresh, next and previous. Handlers return a new mode or none.
    /// </summary>
    public abstract class Mode(TacticalUi ui)
    {
        /// <summary>The tactical UI the mode belongs to.</summary>
        protected readonly TacticalUi Ui = ui;
        /// <summary>The UI's battle.</summary>
        protected TacticalBattle Battle => Ui._b;
        /// <summary>
        /// Mode id: Idle, TaskForce (slot in the mode), FighterGroup (colour in the mode), NavPoint, OwnShip, Enemy,
        /// Multi, Superlaser.
        /// </summary>
        public abstract TacticalModeId Id { get; }
        /// <summary>Subject for Reset Camera Subject (the ResetSubject camera operation).</summary>
        public virtual TacticalUnit? Subject => null;
        /// <summary>The unit drawn selected.</summary>
        public virtual TacticalUnit? Selected => null;
        /// <summary>Drawn selected (yellow).</summary>
        public virtual bool IsSelected(TacticalUnit u) => Selected == u;
        /// <summary>The shown group.</summary>
        public virtual TacticalGroup? Shown => null;
        /// <summary>The constructor's side effects: info unit and page.</summary>
        internal virtual void Enter() { Ui.Info = null; Ui.ShowPage(TacticalPage.Empty); }
        /// <summary>Handles a click on a unit; returns the next mode, or null to stay.</summary>
        public virtual Mode? Unit(TacticalUnit u, bool ctrl) => null;
        /// <summary>Handles a click on a nav point; returns the next mode, or null to stay.</summary>
        public virtual Mode? Nav(TacticalNavPoint n, bool ctrl) => null;
        /// <summary>Handles the button of an empty task-force slot; returns the next mode, or null to stay.</summary>
        public virtual Mode? EmptyTaskForce(int slot) => null;
        /// <summary>Handles a click on empty space of the screen; returns the next mode.</summary>
        public virtual Mode? Empty() => new IdleMode(Ui);
        /// <summary>Handles the Space key; returns the next mode, or null to stay.</summary>
        public virtual Mode? Space() => null;
        /// <summary>Handles a mission order; returns the next mode, or null to stay.</summary>
        public virtual Mode? Mission(TacticalMissionNumber m) => null;
        /// <summary>Handles a tactic order; returns the next mode, or null to stay.</summary>
        public virtual Mode? Tactic(TacticalTactic t) => null;
        /// <summary>
        /// Enters the superlaser target mode only when a Death Star scene exists, its charge is 100.0 and its hull (SD
        /// Hull) &gt; 0 (no alive test: an unfinished scene enters and the next refresh leaves).
        /// </summary>
        public virtual Mode? Superlaser()
            => Battle.Scene is { } s && s.Charge == BattleEngine.ChargeFull && s.HullMax > 0
            ? new SuperlaserMode(Ui) : null;
        /// <summary>Per-frame check of the mode; returns the next mode, or null to stay.</summary>
        public virtual Mode? Refresh() => null;
        /// <summary>Handles the next-ship command; returns the next mode, or null to stay.</summary>
        public virtual Mode? Next() => null;
        /// <summary>Handles the previous-ship command; returns the next mode, or null to stay.</summary>
        public virtual Mode? Previous() => null;
        /// <summary>The selection selects: an own unit gives own-ship mode, an enemy gives enemy mode.</summary>
        protected Mode Select(TacticalUnit u) => u.Side == Battle.Local ? new OwnShipMode(Ui, u) : new EnemyMode(Ui, u);
        /// <summary>
        /// A nav-point click for group <paramref name="g"/>: without ctrl the voice, mission None and the nav list
        /// replaced (an own ship's voice comes after the orders); with ctrl a new point is added (the voice when the
        /// list was empty), a listed one removed. Returns null (the mode stays).
        /// </summary>
        protected Mode? OrderNavPoint(TacticalGroup g, TacticalNavPoint n, bool ctrl, int alliance, int empire,
            bool voiceLast = false)
        {
            if (!ctrl)
            {
                if (!voiceLast)
                {
                    Ui.Voice(alliance, empire);
                }

                Battle.SetMission(g, TacticalMissionNumber.None);
                Battle.OrderNav(g, TacticalMessage.ReplaceNavPoints, n);
                if (voiceLast)
                {
                    Ui.Voice(alliance, empire);
                }
            }
            else if (!g.UiNav.Contains(n))
            {
                if (g.UiNav.Count == 0)
                {
                    Ui.Voice(alliance, empire);
                }

                Battle.OrderNav(g, TacticalMessage.AddNavPoint, n);
            }
            else
            {
                Battle.OrderNav(g, TacticalMessage.RemoveNavPoint, n);
            }

            return null;
        }

        /// <summary>Mode for attacking the unit nearest to the point, if any.</summary>
        protected Mode? Attack(V3 at) => Battle.Nearest(at, Battle.Local) is { } n ? Unit(n, false) : null;
    }

    /// <summary>
    /// Idle (0): own unit selects own-ship mode, enemy selects enemy mode, nav point selects nav-point mode; the empty
    /// page.
    /// </summary>
    public sealed class IdleMode(TacticalUi ui) : Mode(ui)
    {
        /// <summary>The idle mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.Idle;
        /// <summary>A click on a unit selects it.</summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl) => Select(u);
        /// <summary>A click on a nav point selects it.</summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl) => new NavMode(Ui, n);
    }

    /// <summary>
    /// Enemy ship mode: the unit marked; unit selects own-ship or enemy mode, nav selects nav mode; the ship page.
    /// </summary>
    public sealed class EnemyMode(TacticalUi ui, TacticalUnit u) : Mode(ui)
    {
        /// <summary>The enemy unit shown.</summary>
        public TacticalUnit Enemy { get; } = u;
        /// <summary>The enemy mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.Enemy;
        /// <summary>The enemy unit is the camera subject.</summary>
        public override TacticalUnit? Subject => Enemy;
        internal override void Enter() { Ui.Info = Enemy; Ui.ShowPage(TacticalPage.Ship, Enemy); }
        /// <summary>A click on a unit selects it.</summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl) => Select(u);
        /// <summary>A click on a nav point selects it.</summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl) => new NavMode(Ui, n);
    }

    /// <summary>
    /// Nav point mode: the empty page; the point marked (magenta), with the first-point mark cleared; unit selects
    /// own-ship or enemy mode, nav selects nav mode.
    /// </summary>
    public sealed class NavMode(TacticalUi ui, TacticalNavPoint n) : Mode(ui)
    {
        /// <summary>The nav point shown.</summary>
        public TacticalNavPoint Point { get; } = n;
        /// <summary>The nav-point mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.NavPoint;
        /// <summary>A click on a unit selects it.</summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl) => Select(u);
        /// <summary>A click on a nav point selects it.</summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl) => new NavMode(Ui, n);
    }

    /// <summary>Own ship mode: one selected ship S; the ship page.</summary>
    public sealed class OwnShipMode(TacticalUi ui, TacticalUnit s) : Mode(ui)
    {
        /// <summary>The own ship shown.</summary>
        public TacticalUnit S { get; } = s;
        /// <summary>The own-ship mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.OwnShip;
        /// <summary>The ship is the camera subject.</summary>
        public override TacticalUnit? Subject => S;
        /// <summary>The ship is drawn selected.</summary>
        public override TacticalUnit? Selected => S;
        /// <summary>The group of the ship is shown.</summary>
        public override TacticalGroup? Shown => S.UiGroup;
        internal override void Enter() { Ui.Info = S; Ui.ShowPage(TacticalPage.Ship, S); }

        /// <summary>
        /// Handles a click on a unit while an own ship is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl)
        {
            if (u.Side == S.Side)
            {
                if (ctrl)
                {
                    return u != S ? new MultiMode(Ui, [S, u]) : null;
                }

                if (u == S || !Escortable(u))
                {
                    return null;
                }

                TacticalGroup t = Ui.TaskForceOf(S);
                Ui.Voice(TacticalVoice.ShipMission, TacticalVoice.ShipMissionEmpire);
                Battle.Order(t, TacticalMessage.ReplaceTargets, u);
                Battle.SetMission(t, TacticalMissionNumber.Escort);
                return null;
            }
            if (!Attackable(u))
            {
                return new EnemyMode(Ui, u);
            }

            TacticalGroup g = Ui.TaskForceOf(S);
            if (!ctrl)
            {
                if (g.UiNav.Count == 0)
                {
                    Ui.Voice(TacticalVoice.ShipAttack, TacticalVoice.ShipAttackEmpire);
                }

                Battle.SetMission(g, TacticalMissionNumber.None);
                Battle.Order(g, TacticalMessage.ReplaceTargets, u);
            }
            else if (!g.UiTargets.Contains(u))
            {
                if (g.UiTargets.Count == 0 && g.UiNav.Count == 0)
                {
                    Ui.Voice(TacticalVoice.ShipAttack, TacticalVoice.ShipAttackEmpire);
                }

                if (g.UiMission == TacticalMissionNumber.Escort)
                {
                    Battle.SetMission(g, TacticalMissionNumber.None);
                    Battle.Order(g, TacticalMessage.ReplaceTargets, u);
                }
                else
                {
                    Battle.Order(g, TacticalMessage.AddTarget, u);
                }
            }
            else
            {
                Battle.Order(g, TacticalMessage.RemoveTarget, u);
            }

            return null;
        }

        /// <summary>
        /// Handles a click on a nav point while an own ship is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl)
        {
            return OrderNavPoint(Ui.TaskForceOf(S), n, ctrl, TacticalVoice.ShipToNav, TacticalVoice.ShipToNavEmpire,
                voiceLast: true);
        }

        /// <summary>The empty task-force button creates a task force from the ship.</summary>
        public override Mode? EmptyTaskForce(int slot) => Ui.FromSelection([S], [], [], slot);
        /// <summary>Space attacks the nearest enemy to the ship.</summary>
        public override Mode? Space() => Attack(S.Position);

        /// <summary>Handles a mission order for the ship; returns null.</summary>
        public override Mode? Mission(TacticalMissionNumber m)
        {
            TacticalGroup g = Battle.CreateTaskForce(S);
            Ui.Voice(TacticalVoice.ShipMission, TacticalVoice.ShipMissionEmpire);
            Battle.SetMission(g, m);
            return null;
        }

        /// <summary>Handles a tactic order for the ship; returns null.</summary>
        public override Mode? Tactic(TacticalTactic t)
        {
            Battle.SetTactic(Battle.CreateTaskForce(S), t);
            return null;
        }

        /// <summary>Steps to the next own ship.</summary>
        public override Mode? Next() => Step(Ui.Ships(S.Side), S, true) is { } u ? new OwnShipMode(Ui, u) : null;
        /// <summary>Steps to the previous own ship.</summary>
        public override Mode? Previous() => Step(Ui.Ships(S.Side), S, false) is { } u ? new OwnShipMode(Ui, u) : null;
        /// <summary>Leaves the mode when the ship is no longer active.</summary>
        public override Mode? Refresh() => S.Active ? null : new IdleMode(Ui);
    }

    /// <summary>Multi-selection mode: two or more own units; the task force ship page.</summary>
    public sealed class MultiMode(TacticalUi ui, List<TacticalUnit> selection) : Mode(ui)
    {
        /// <summary>The selected units.</summary>
        public List<TacticalUnit> Selection { get; } = selection;
        /// <summary>The multi-selection mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.Multi;
        /// <summary>The first selected unit is the camera subject.</summary>
        public override TacticalUnit? Subject => Selection.FirstOrDefault();
        /// <summary>The info unit is drawn selected.</summary>
        public override TacticalUnit? Selected => Ui.Info;
        /// <summary>
        /// The multi-selection mode's per-frame slot: every selected active unit is drawn selected (yellow).
        /// </summary>
        public override bool IsSelected(TacticalUnit u) => u.Active && Selection.Contains(u);
        /// <summary>The info unit is the unit added last (Inferred: ctrl 1 add).</summary>
        internal override void Enter()
        {
            Ui.Info = Selection[^1];
            Ui.ShowPage(TacticalPage.TaskForceShip, Ui.Info);
        }

        int Side => Selection[0].Side;

        /// <summary>
        /// Handles a click on a unit while several are selected; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl)
        {
            int k = Ui.FreeSlot();
            if (u.Side == Battle.Local)
            {
                if (ctrl)
                {
                    if (!Selection.Contains(u))
                    { Selection.Add(u); Ui.Info = u; return null; }
                    Selection.Remove(u);
                    if (Selection.Count == 1)
                    {
                        return new OwnShipMode(Ui, Selection[0]);
                    }

                    Ui.Info = Selection[0];
                    return null;
                }
                if (!Escortable(u))
                {
                    return null;
                }

                if (k < 0)
                {
                    return new OwnShipMode(Ui, u);
                }

                Selection.Remove(u);
                return Selection.Count == 0 ? null : Ui.FromSelection(Selection, [], [u], k);
            }
            if (!Attackable(u))
            {
                return new EnemyMode(Ui, u);
            }

            if (k < 0)
            {
                Ui.Voices.Add(Side == 0 ? TacticalVoice.NoFreeSlot : TacticalVoice.NoFreeSlotEmpire);
                foreach (TacticalUnit s in Selection)
                {
                    Battle.Order(Battle.CreateTaskForce(s), TacticalMessage.AddTarget, u);
                }

                return new OwnShipMode(Ui, Selection[0]);
            }
            Ui.Voice(TacticalVoice.TaskForceAttack + k, TacticalVoice.TaskForceAttackEmpire + k);
            return Ui.FromSelection(Selection, [], [u], k);
        }

        /// <summary>
        /// Handles a click on a nav point while several are selected; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl)
        {
            int k = Ui.FreeSlot();
            if (k < 0)
            {
                Ui.Voices.Add(Side == 0 ? TacticalVoice.NoFreeSlot : TacticalVoice.NoFreeSlotEmpire);
                foreach (TacticalUnit s in Selection)
                {
                    Battle.OrderNav(Battle.CreateTaskForce(s), TacticalMessage.AddNavPoint, n);
                }

                return new OwnShipMode(Ui, Selection[0]);
            }
            Ui.Voice(TacticalVoice.TaskForceToNav + k, TacticalVoice.TaskForceToNavEmpire + k);
            return Ui.FromSelection(Selection, [n], [], k);
        }

        /// <summary>The empty task-force button creates a task force from the selection.</summary>
        public override Mode? EmptyTaskForce(int slot) => Ui.FromSelection(Selection, [], [], slot);
        /// <summary>Space attacks the nearest enemy to the middle of the selection.</summary>
        public override Mode? Space() => Attack(Centroid(Selection));

        /// <summary>Gives the mission order to the selection.</summary>
        public override Mode? Mission(TacticalMissionNumber m)
            => Order(TacticalVoice.TaskForceMission, TacticalVoice.TaskForceMissionEmpire,
                g => Battle.SetMission(g, m));
        /// <summary>Gives the tactic order to the selection.</summary>
        public override Mode? Tactic(TacticalTactic t)
            => Order(TacticalVoice.TaskForceTactic, TacticalVoice.TaskForceTacticEmpire, g => Battle.SetTactic(g, t));

        /// <summary>
        /// Mission / tactic: no free slot gives every unit its own task force with it, then own-ship mode of the first;
        /// else a numbered task force in slot k with the voice, giving task-force mode k.
        /// </summary>
        Mode Order(int alliance, int empire, Action<TacticalGroup> set)
        {
            int k = Ui.FreeSlot();
            if (k < 0)
            {
                foreach (TacticalUnit s in Selection)
                {
                    set(Battle.CreateTaskForce(s));
                }

                return new OwnShipMode(Ui, Selection[0]);
            }
            var mode = (TaskForceMode)Ui.FromSelection(Selection, [], [], k);
            Ui.Voice(alliance + k, empire + k);
            set(Ui.TaskForces[k]!);
            return mode;
        }

        /// <summary>Steps to the next own ship.</summary>
        public override Mode? Next()
            => Step(Ui.Ships(Battle.Local), Ui.Info, true) is { } u ? new OwnShipMode(Ui, u) : null;
        /// <summary>Steps to the previous own ship.</summary>
        public override Mode? Previous()
            => Step(Ui.Ships(Battle.Local), Ui.Info, false) is { } u ? new OwnShipMode(Ui, u) : null;

        /// <summary>Per-frame check of the multi-selection; returns the next mode, or null to stay.</summary>
        public override Mode? Refresh()
        {
            Selection.RemoveAll(u => !u.Active);
            if (Selection.Count == 0)
            {
                return new IdleMode(Ui);
            }

            if (Selection.Count == 1)
            {
                return new OwnShipMode(Ui, Selection[0]);
            }

            if (Ui.Info is null || !Selection.Contains(Ui.Info))
            {
                Ui.Info = Selection[0];
            }

            return null;
        }
    }

    /// <summary>
    /// Superlaser target mode: a right-clicked unit: own unit or no scene gives idle; any enemy unit (capital ship or
    /// fighter; no state, alive or charge test) fires the superlaser, plays voice SuperlaserFired, and gives idle.
    /// Space picks the enemy capital ship nearest to the scene point, else the nearest fighter, then acts as a right
    /// click. Per frame: no scene, hull at or below 0, or charge under 100 gives idle; a scene not withdrawn, with side
    /// index 1 in state 0 and alive, stays while in command, else idle; otherwise the Death Star panel is removed and
    /// idle. Leaving the mode clears the target cursor and unpresses the panel button.
    /// </summary>
    public sealed class SuperlaserMode(TacticalUi ui) : Mode(ui)
    {
        /// <summary>The superlaser mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.Superlaser;
        internal override void Enter() { }
        /// <summary>
        /// A click on a unit fires the superlaser at it when possible; returns the next mode, or null.
        /// </summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl)
        {
            if (u.Side == Battle.Local || Battle.Scene is null)
            {
                return new IdleMode(Ui);
            }

            Battle.FireSuperlaser(u);
            Ui.Voices.Add(TacticalVoice.SuperlaserFired);
            return new IdleMode(Ui);
        }
        /// <summary>Space targets the enemy nearest to the Death Star scene.</summary>
        public override Mode? Space()
            => Battle.Nearest(Battle.ScenePoint, Battle.Local) is { } n ? Unit(n, false) : null;
        /// <summary>The superlaser cannot be entered again while this mode runs.</summary>
        public override Mode? Superlaser() => null;
        /// <summary>Per-frame check of the mode; returns the next mode, or null to stay.</summary>
        public override Mode? Refresh()
        {
            if (Battle.Scene is not { } s || !(s.HullMax > 0) || s.Charge < BattleEngine.ChargeFull)
            {
                return new IdleMode(Ui);
            }

            if (!s.Withdrawn && Battle.SideState(1) == TacticalSideState.Fighting && Battle.SceneAlive)
            {
                return Ui.InCommand ? null : new IdleMode(Ui);
            }

            Ui.DeathStarPanel = false;
            return new IdleMode(Ui);
        }
    }
}
