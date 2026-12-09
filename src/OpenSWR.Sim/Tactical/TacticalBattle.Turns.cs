namespace OpenSWR.Sim;

/// <summary>Tactical battle part: time base, message queue, side turn and withdraw.</summary>
public sealed partial class TacticalBattle
{
    // Time base.

    /// <summary>
    /// <paramref name="ms"/> milliseconds of world time (in world state 4): a turn whenever 1000 ms have elapsed (the
    /// first at once), between two turns the 20 fixed frame steps of <see cref="FrameMs"/> (openswr design, not
    /// original: turn logic, then the frames up to the next turn); the frame update runs from turn counter 3 on
    /// (latency) and not in the end state; the end test after each; in state 5 the 4000 ms end countdown, then done.
    /// Nothing while paused.
    /// </summary>
    public void Advance(double ms)
    {
        if (Done || Paused)
        {
            return;
        }

        if (InIntro)
        // World state 2 (the intro): no turns.
        { IntroStep(ms); return; }
        _clock += ms;
        if (Ending)
        {
            _end -= ms;
            if (_end <= 0)
            {
                Done = true;
            }

            return;
        }
        // A pause set inside a step (Death Star outcome movie) stops this advance too.
        while (!Ending && !Done && !Paused)
        {
            if (_frameAt + FrameMs <= _clock && _frameAt + FrameMs <= _next)
            {
                _frameAt += FrameMs;
                if (Turn >= Latency)
                {
                    Frame(FrameMs);
                }

                Centroids();
            }
            else if (_clock >= _next)
            {
                Step();
                _next += TurnMs;
            }
            else
            {
                break;
            }

            EndTest();
        }
        EndTest();
    }

    /// <summary>
    /// One turn (single-player world): phase 0 dispatch (turn n >= 3: every queued message stamped n - 1 in queue
    /// order, earlier stamps deleted, later kept); phase 1: side turns (local side first), group update (per group
    /// of side 0, then side 1, the range band, the navigator's per-turn update, then the group step: mission step and
    /// target refresh), unit update
    /// (recharge, ion timers, fire); then the stamp base + 1.
    /// </summary>
    public void Step()
    {
        if (Turn >= 3)
        {
            int due = Turn - 1;
            // Inferred: one queue for both sides' messages, in post order.
            var run = _queue.Where(m => m.Stamp <= due).ToList();
            _queue.RemoveAll(m => m.Stamp <= due);
            foreach (Message m in run.Where(m => m.Stamp == due))
            {
                m.Run();
            }
        }
        SideTurn(Local);
        SideTurn(1 - Local);
        foreach (TacticalGroup g in GroupsInOrder())
        {
            UpdateBand(g);
            if (g.Nav is not null)
            {
                NavTurn(g);
            }

            GroupStep(g);
        }
        // Unit update over the battle units; before the walk the Death Star scene's scheduler, only for a local
        // Empire with a live scene.
        if (Local == 1 && SceneAlive && FindHangar(Scene!) is { } sh)
        {
            Schedule(sh);
        }

        foreach (TacticalUnit t in _part.ToList())
        {
            BattleEngine.Unit u = t.U;
            if (!t.Active)
            {
                continue;
            }

            Recharge(u);
            if (u.Type == TacticalUnitType.CapitalShip)
            {
                // Ion timers and damage control.
                ShipTimers(t);
                if (FindHangar(u) is { } h)
                {
                    // The hangar's schedule.
                    Schedule(h);
                }
            }
            Fire(t);
        }
        Stamp++;
        Turn++;
    }

    void Post(int stamp, TacticalMessage kind, Action run) => _queue.Add(new Message(stamp, kind, run));

    /// <summary>
    /// Insert with an explicit stamp: dropped when a message with that key is queued (Inferred: key = kind and its
    /// object).
    /// </summary>
    void Insert(int stamp, TacticalMessage kind, object key, Action run)
    {
        if (_queue.Any(m => m.Kind == kind && Equals(m.Key, key)))
        {
            return;
        }

        _queue.Add(new Message(stamp, kind, run, key));
    }

    /// <summary>Queued messages of a kind and stamp (tests).</summary>
    internal int Queued(TacticalMessage kind, int? stamp = null)
        => _queue.Count(m => m.Kind == kind && (stamp is null || m.Stamp == stamp));

    /// <summary>The kinds of the queued messages in queue order (tests).</summary>
    internal List<TacticalMessage> QueuedKinds() => [.. _queue.Select(m => m.Kind)];

    /// <summary>
    /// Recharge: the shared shield part, then the weapon energy W * dt fills the queued arcs in order to capacity
    /// (ready), the rest carrying on.
    /// </summary>
    static void Recharge(BattleEngine.Unit u)
    {
        BattleEngine.Recharge(u);
        double e = BattleEngine.WeaponRate(u) * 1.0;
        while (e > 0 && u.Queue.Count > 0)
        {
            int a = u.Queue[0];
            double need = u.ArcCapacity(a) - u.Energy[a];
            if (e < need)
            { u.Energy[a] += e; break; }
            (u.Energy[a], u.Ready[a]) = (u.ArcCapacity(a), true);
            // Inferred: a full arc leaves the queue.
            u.Queue.RemoveAt(0);
            e -= need;
        }
    }

    static void Enqueue(BattleEngine.Unit u, int a)
    {
        if (!u.Queue.Contains(a))
        {
            // Inferred: an arc is queued once.
            u.Queue.Add(a);
        }
    }

    // Side turn.

    /// <summary>
    /// Side turn: strength; state 2 countdown (to 3; side index 1 with a live scene: scene-withdraw message); the
    /// candidate build (every turn of both sides); side index 1's superlaser charge; state 3 jumps; state 0 and
    /// computer-controlled: the targeting countdown -1.0, at &lt;= 0 the rebuild when due, 6.0, the targeting, the
    /// withdraw decision (not the local side, no Death Star run in progress), then the Death Star cases. Fire-event
    /// records are not kept (their only reader adds 0).
    /// </summary>
    void SideTurn(int i)
    {
        BattleEngine.Side side = Sides[i];
        BattleEngine.Side other = Sides[1 - i];
        // 1. strength of the side.
        side.Strength = Strength(side);
        if (_state[i] == TacticalSideState.WithdrawOrdered)
        {
            _countdown[i] -= TurnMs;
            if (_countdown[i] <= 0)
            {
                _state[i] = TacticalSideState.Jumping;
                if (i == 1 && SceneAlive)
                {
                    // The scene is withdrawn.
                    SceneWithdraw();
                }
            }
        }
        // Resets the side's candidate field (Inferred throughout).
        BuildCandidates(i);
        if (i == 1)
        {
            // Superlaser charge.
            Charge();
        }

        if (_state[i] == TacticalSideState.Jumping)
        {
            Jump(side);
        }

        if (_state[i] == TacticalSideState.Fighting && Computer[i])
        {
            _targeting[i] -= 1.0;
            if (_targeting[i] <= 0)
            {
                if (_rebuildDue[i])
                {
                    Rebuild(i);
                }

                _rebuildDue[i] = false;
                _targeting[i] = TargetingPeriod;
                Targeting(i);
                double own = Strength(side);
                double e = Strength(other);
                if (BattleEngine.Outmatched(own, e, side.Threshold) && RetreatPossible(i) && i != Local
                    && !DeathStarRun)
                {
                    Withdraw(i);
                }

                if (i == 1)
                {
                    // Death Star cases.
                    ComputerSuperlaser();
                }
                else
                {
                    ComputerRun();
                }
            }
        }
    }

    /// <summary>
    /// Tactical strength: the left-out rule against the other side's groups over the side's first unit list; then both
    /// sides add their second unit list, side index 1 the pending list before it; the Death Star
    /// bonus (20000000) where it applies.
    /// </summary>
    double Strength(BattleEngine.Side side)
    {
        BattleEngine.Side other = Sides[1 - side.Index];
        double sum = 0;
        foreach (BattleEngine.Unit u in side.Ships)
        {
            if (other.Groups.Any(g => g.Target == u
                && BattleEngine.GroupRate(g, u, Sides) >= BattleEngine.ShieldRate(u)))
            {
                continue;
            }

            sum += BattleEngine.Rate(u, true, 1, false);
        }
        foreach (BattleEngine.Unit u in side.Index == 1 ? side.Pending.Concat(side.Fighters) : side.Fighters)
        {
            sum += BattleEngine.Rate(u, true, 1, false);
        }

        return SceneBonus(side.Index) ? sum + 20000000.0 : sum;
    }

    /// <summary>Retreat possible: the automatic battle's rule with the tactical side state 0.</summary>
    public bool RetreatPossible(int side) => _state[side] == TacticalSideState.Fighting
        && BattleEngine.RetreatPossible(Sides[side], Sides);

    /// <summary>
    /// World withdraw:
    /// side state 2 (local side: the withdraw-ordered voice); every group of the side in order: a fighter group leaves
    /// the local side's fighter button and, with a first member, a Death Star run (simulation mission 6) posts its
    /// abort run-state message (group G, state 8) first, then gets mission 2 (that member without a working hyperdrive)
    /// or 3, a task force mission 3, both through the UI setter (its rule 1 keeps a computer group's Recover); then
    /// every capital ship of the first list leaves its group (a numbered task force of the local side frees the button
    /// holding it; UI remove, the task-force leave message) and gets its own new task force (the task-force create
    /// message) with mission 3 (the set-mission message). Countdown max(the side's countdown field, 30000 ms), 150000
    /// ms for side index 1 with a live Death Star scene (Inferred: that field = 0.4 * v4 * 1000 with v4 not computed,
    /// 0).
    /// </summary>
    public void Withdraw(int side)
    {
        if (_state[side] != TacticalSideState.Fighting)
        {
            // Inferred: once.
            return;
        }

        _state[side] = TacticalSideState.WithdrawOrdered;
        if (side == Local)
        {
            Ui.Voices.Add(side == 0 ? TacticalVoice.WithdrawOrdered : TacticalVoice.WithdrawOrderedEmpire);
        }

        foreach (BattleEngine.Group bg in Sides[side].Groups.ToList())
        {
            if (!_byGroup.TryGetValue(bg, out TacticalGroup? g))
            {
                continue;
            }

            if (g.Fighters)
            {
                if (side == Local)
                {
                    for (int c = 0; c < BattleEngine.FighterSlots; c++)
                    {
                        if (Ui.Fighters[c] == g)
                        {
                            Ui.Fighters[c] = null;
                        }
                    }
                }

                if (g.Members.FirstOrDefault() is not { } fm)
                {
                    continue;
                }

                if (g.Mission == TacticalMissionNumber.AttackDeathStar)
                {
                    // A plain post, no pending flag (Inferred).
                    PostRun(g, TacticalRunState.Abort);
                }

                // Working hyperdrives.
                SetMission(g, fm.U.Hyperdrives - fm.U.HyperCh > 0 ? TacticalMissionNumber.Withdraw
                    : TacticalMissionNumber.Recover);
            }
            else
            {
                SetMission(g, TacticalMissionNumber.Withdraw);
            }
        }
        foreach (BattleEngine.Unit u in Sides[side].Ships.ToList())
        {
            TacticalUnit t = _byUnit[u];
            if (t.Group is { } g)
            {
                if (Ui.Unassigned(t) is null && g.Side == Local)
                {
                    for (int i = 0; i < TacticalUi.TaskForceSlots; i++)
                    {
                        if (Ui.TaskForces[i] == g)
                        {
                            Ui.TaskForces[i] = null;
                        }
                    }
                }

                // UI remove, then the task-force leave message.
                UiLeave(g, t);
                Post(Stamp, TacticalMessage.TaskForceLeave, () => { if (t.Group == g) { Leave(t); } });
            }
            // No button.
            SetMission(CreateTaskForce(t), TacticalMissionNumber.Withdraw);
        }
        _countdown[side] = side == 1 && BattleEngine.Alive(Sides[1].Scene) ? WithdrawSceneMs : WithdrawMs;
    }

    /// <summary>
    /// Side state 3: while a unit of the two lists that can jump is active or in state 7 / 8, nothing more; else
    /// state 4 and every unit of both lists that cannot jump gets the scuttle message (scuttle: destroyed). The jumps
    /// themselves start in the groups' withdraw movement (state 6, jump-start message to state 7, 4000 ms to state 8,
    /// retreat message to state 9).
    /// </summary>
    void Jump(BattleEngine.Side side)
    {
        bool CanJump(BattleEngine.Unit u) => this.CanJump(_byUnit[u]);
        if (side.Ships.Concat(side.Fighters)
            .Any(u => CanJump(u) && u.State is TacticalUnitState.Active or TacticalUnitState.Recovering
            or TacticalUnitState.JumpOrdered or TacticalUnitState.Accelerating or TacticalUnitState.InHyperspace))
        {
            return;
        }

        _state[side.Index] = TacticalSideState.JumpFinished;
        foreach (BattleEngine.Unit u in side.Ships.Concat(side.Fighters).Where(u => !CanJump(u)).ToList())
        {
            TacticalUnit t = _byUnit[u];
            // Inferred stamp: the current Stamp.
            Post(Stamp, TacticalMessage.Scuttle, () => Scuttle(t));
        }
    }
}
