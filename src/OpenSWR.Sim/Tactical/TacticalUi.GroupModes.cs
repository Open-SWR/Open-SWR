namespace OpenSWR.Sim;

/// <summary>Tactical UI part: task-force and fighter-group modes.</summary>
public sealed partial class TacticalUi
{
    /// <summary>Task force (1-8; the task force in slot k = id - 1); the task force ship page.</summary>
    public sealed class TaskForceMode(TacticalUi ui, int slot) : Mode(ui)
    {
        /// <summary>The task-force slot, 0-based.</summary>
        public int Slot { get; } = slot;
        /// <summary>The task force of the slot, none: null.</summary>
        public TacticalGroup? TaskForce => Ui.TaskForces[Slot];
        internal TacticalUnit? InfoAtEnter;
        /// <summary>The task-force mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.TaskForce;
        /// <summary>The info unit or the task-force leader is the camera subject.</summary>
        public override TacticalUnit? Subject => Ui.Info ?? TaskForce?.UiLeader;
        /// <summary>The info unit is drawn selected.</summary>
        public override TacticalUnit? Selected => Ui.Info;
        /// <summary>The task force is the shown group.</summary>
        public override TacticalGroup? Shown => TaskForce;
        internal override void Enter()
        {
            Ui.Info = InfoAtEnter ?? TaskForce?.UiLeader;
            Ui.ShowPage(TacticalPage.TaskForceShip, Ui.Info);
        }

        /// <summary>
        /// Handles a click on a unit while a task force is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl)
        {
            if (TaskForce is not { } t)
            {
                return null;
            }

            int k = Slot;
            if (u.Side == t.Side)
            {
                if (!ctrl)
                {
                    if (t.UiMembers.Contains(u))
                    {
                        int j = Ui.FreeSlot();
                        if (j < 0)
                        {
                            return new OwnShipMode(Ui, u);
                        }

                        var others = t.UiMembers.Where(m => m != u).ToList();
                        // Inferred: a one-ship task force does not split.
                        return others.Count == 0 ? null : Ui.FromSelection(others, [], [u], j);
                    }
                    if (!Escortable(u))
                    {
                        return null;
                    }

                    Battle.Order(t, TacticalMessage.ReplaceTargets, u);
                    return Mission(TacticalMissionNumber.Escort);
                }
                if (t.UiTargets.Contains(u))
                {
                    Battle.Order(t, TacticalMessage.RemoveTarget, u);
                    Battle.SetMission(t, TacticalMissionNumber.None);
                    return null;
                }
                if (!t.UiMembers.Contains(u))
                { Battle.JoinTaskForce(t, u); return null; }
                Battle.LeaveTaskForce(u);
                return t.UiMembers.Count == 0 ? new IdleMode(Ui) : null;
            }
            if (!ctrl)
            {
                if (t.UiNav.Count == 0)
                {
                    Ui.Voice(TacticalVoice.TaskForceAttack + k, TacticalVoice.TaskForceAttackEmpire + k);
                }

                Battle.SetMission(t, TacticalMissionNumber.None);
                Battle.Order(t, TacticalMessage.ReplaceTargets, u);
                return null;
            }
            if (t.UiTargets.Contains(u))
            { Battle.Order(t, TacticalMessage.RemoveTarget, u); return null; }
            if (!Attackable(u))
            {
                return new EnemyMode(Ui, u);
            }

            if (t.UiNav.Count == 0 && t.UiTargets.Count == 0)
            {
                Ui.Voice(TacticalVoice.TaskForceAttack + k, TacticalVoice.TaskForceAttackEmpire + k);
            }

            if (t.UiMission == TacticalMissionNumber.Escort)
            { Battle.SetMission(t, TacticalMissionNumber.None); Battle.Order(t, TacticalMessage.ReplaceTargets, u); }
            else
            {
                Battle.Order(t, TacticalMessage.AddTarget, u);
            }

            return null;
        }

        /// <summary>
        /// Handles a click on a nav point while a task force is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl)
        {
            return TaskForce is { } t
                ? OrderNavPoint(t, n, ctrl, TacticalVoice.TaskForceToNav + Slot,
                    TacticalVoice.TaskForceToNavEmpire + Slot)
                : null;
        }

        /// <summary>The empty task-force button leaves the mode.</summary>
        public override Mode? EmptyTaskForce(int slot) => new IdleMode(Ui);
        /// <summary>Space attacks the nearest enemy to the middle of the task force.</summary>
        public override Mode? Space() => TaskForce is { } t ? Attack(Centroid(Alive(t.UiMembers))) : null;

        /// <summary>Gives the mission order to the task force; returns null.</summary>
        public override Mode? Mission(TacticalMissionNumber m)
        {
            if (TaskForce is not { } t)
            {
                return null;
            }

            Ui.Voice(TacticalVoice.TaskForceMission + Slot, TacticalVoice.TaskForceMissionEmpire + Slot);
            Battle.SetMission(t, m);
            return null;
        }

        /// <summary>Gives the tactic order to the task force; returns null.</summary>
        public override Mode? Tactic(TacticalTactic tactic)
        {
            if (TaskForce is not { } t)
            {
                return null;
            }

            Ui.Voice(TacticalVoice.TaskForceTactic + Slot, TacticalVoice.TaskForceTacticEmpire + Slot);
            Battle.SetTactic(t, tactic);
            return null;
        }

        /// <summary>Steps the info unit to the next member.</summary>
        public override Mode? Next() { Cycle(true); return null; }
        /// <summary>Steps the info unit to the previous member.</summary>
        public override Mode? Previous() { Cycle(false); return null; }

        /// <summary>Info unit becomes the next / previous UI member of T after it (wraps); the mode stays.</summary>
        void Cycle(bool next)
        {
            if (TaskForce is { } t && Step([.. Alive(t.UiMembers)], Ui.Info, next) is { } u)
            {
                Ui.Info = u;
            }
        }

        /// <summary>Per-frame check of the task force; returns the next mode, or null to stay.</summary>
        public override Mode? Refresh()
        {
            if (TaskForce is not { } t || t.UiMembers.Count == 0 || t.UiMission == TacticalMissionNumber.Withdraw)
            {
                return new IdleMode(Ui);
            }

            if (Ui.Info is not { Active: true } i || !t.UiMembers.Contains(i))
            {
                // The UI leader.
                Ui.Info = t.UiLeader;
            }

            return null;
        }
    }

    /// <summary>Fighter group (9-12; the group in colour slot c); the fighter group page.</summary>
    public sealed class FighterMode(TacticalUi ui, int colour) : Mode(ui)
    {
        /// <summary>The colour slot of the fighter group.</summary>
        public int Colour { get; } = colour;
        /// <summary>The fighter group of the colour, none: null.</summary>
        public TacticalGroup? Group => Ui.Fighters[Colour];
        /// <summary>The fighter-group mode id.</summary>
        public override TacticalModeId Id => TacticalModeId.FighterGroup;
        /// <summary>Inferred: a destroyed fighter can stay a UI member until its group is deleted; skip it.</summary>
        public override TacticalUnit? Subject => Alive(Group?.UiMembers ?? []).FirstOrDefault();
        /// <summary>The fighter group is the shown group.</summary>
        public override TacticalGroup? Shown => Group;
        internal override void Enter() { Ui.Info = Subject; Ui.ShowPage(TacticalPage.FighterGroup, Group); }

        /// <summary>
        /// Handles a click on a unit while a fighter group is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Unit(TacticalUnit u, bool ctrl)
        {
            if (Group is not { } g)
            {
                return null;
            }

            int c = Colour;
            if (u.Side == g.Side)
            {
                if (ctrl && g.UiTargets.Contains(u))
                {
                    Battle.Order(g, TacticalMessage.RemoveTarget, u);
                    Battle.SetMission(g, TacticalMissionNumber.None);
                }
                else if (Escortable(u))
                {
                    Battle.Order(g, TacticalMessage.ReplaceTargets, u);
                    Battle.SetMission(g, TacticalMissionNumber.Escort);
                }

                return null;
            }
            if (!ctrl)
            {
                if (g.UiNav.Count == 0)
                {
                    Ui.Voice(TacticalVoice.FighterGroupAttack + c, TacticalVoice.FighterGroupAttackEmpire + c);
                }

                Battle.SetMission(g, TacticalMissionNumber.None);
                Battle.Order(g, TacticalMessage.ReplaceTargets, u);
            }
            else if (!g.UiTargets.Contains(u))
            {
                if (g.UiNav.Count == 0 && g.UiTargets.Count == 0)
                {
                    Ui.Voice(TacticalVoice.FighterGroupAttack + c, TacticalVoice.FighterGroupAttackEmpire + c);
                }

                Battle.Order(g, TacticalMessage.AddTarget, u);
            }
            else
            {
                Battle.Order(g, TacticalMessage.RemoveTarget, u);
            }

            return null;
        }

        /// <summary>
        /// Handles a click on a nav point while a fighter group is shown; returns the next mode, or null to stay.
        /// </summary>
        public override Mode? Nav(TacticalNavPoint n, bool ctrl)
        {
            return Group is { } g
                ? OrderNavPoint(g, n, ctrl, TacticalVoice.FighterGroupToNav + Colour,
                    TacticalVoice.FighterGroupToNavEmpire + Colour)
                : null;
        }

        /// <summary>The empty task-force button leaves the mode.</summary>
        public override Mode? EmptyTaskForce(int slot) => new IdleMode(Ui);
        /// <summary>Space attacks the nearest enemy to the middle of the fighter group.</summary>
        public override Mode? Space() => Group is { } g ? Attack(Centroid(Alive(g.UiMembers))) : null;

        /// <summary>
        /// Mission: 6 is refused (leads to idle) unless G is side index 0 and the Death Star attack is possible; the
        /// voice; the setter.
        /// </summary>
        public override Mode? Mission(TacticalMissionNumber m)
        {
            if (Group is not { } g)
            {
                return null;
            }

            if (m == TacticalMissionNumber.AttackDeathStar && !(g.Side == 0 && Battle.AttackPossible))
            {
                return new IdleMode(Ui);
            }

            Ui.Voice(TacticalVoice.FighterGroupMission + Colour, TacticalVoice.FighterGroupMissionEmpire + Colour);
            Battle.SetMission(g, m);
            return null;
        }

        /// <summary>Gives the tactic order to the fighter group; returns null.</summary>
        public override Mode? Tactic(TacticalTactic t)
        {
            if (Group is { } g)
            {
                Battle.SetTactic(g, t);
            }

            return null;
        }

        /// <summary>Steps to the next own ship.</summary>
        public override Mode? Next()
            => Step(Ui.Ships(Battle.Local), Ui.Info, true) is { } u ? new OwnShipMode(Ui, u) : null;
        /// <summary>Steps to the previous own ship.</summary>
        public override Mode? Previous()
            => Step(Ui.Ships(Battle.Local), Ui.Info, false) is { } u ? new OwnShipMode(Ui, u) : null;
        /// <summary>Per-frame check of the fighter group; returns the next mode, or null to stay.</summary>
        public override Mode? Refresh() => Group is not { } g || g.UiMembers.Count == 0
            || g.UiMission is TacticalMissionNumber.Recover or TacticalMissionNumber.Withdraw ? new IdleMode(Ui) : null;
    }
}
