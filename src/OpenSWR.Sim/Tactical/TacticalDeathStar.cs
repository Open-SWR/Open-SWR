namespace OpenSWR.Sim;

/// <summary>
/// Death Star run voice request numbers (Alliance player). The start voice is per group colour; the run voice is the
/// start voice + <see cref="RunOffset"/>, the failure voice + <see cref="FailureOffset"/>. The run's voice list holds
/// the nine scheduled lines (at 120, 108 ... 24 s of the run timer), then the success or failure lines.
/// </summary>
public static class RunVoice
{
    /// <summary>Start voice request number per fighter group colour.</summary>
    public static readonly int[] StartByColour = [313, 301, 305, 309];
    /// <summary>Offset of the run voice line from the start line.</summary>
    public const int RunOffset = 1;
    /// <summary>Offset of the failure voice line from the start line.</summary>
    public const int FailureOffset = 2;
    /// <summary>Empty list slot: never played.</summary>
    public const int NoLine = 317;
    /// <summary>Scheduled run line at 120 seconds of the run timer.</summary>
    public const int At120 = 286;
    /// <summary>Scheduled run line at 108 seconds of the run timer.</summary>
    public const int At108 = 287;
    /// <summary>Scheduled run line at 96 seconds of the run timer.</summary>
    public const int At96 = 288;
    /// <summary>Scheduled run line at 84 seconds of the run timer.</summary>
    public const int At84 = 296;
    /// <summary>Scheduled run line at 72 seconds of the run timer.</summary>
    public const int At72 = 289;
    /// <summary>Scheduled run line at 60 seconds of the run timer.</summary>
    public const int At60 = 290;
    /// <summary>Scheduled run line at 48 seconds of the run timer.</summary>
    public const int At48 = 297;
    /// <summary>Scheduled lines of a run (slot order; the last two are <see cref="NoLine"/>).</summary>
    public static readonly int[] Scheduled = [At120, At108, At96, At84, At72, At60, At48, NoLine, NoLine];
    /// <summary>
    /// Lines that replace the list from slot 1 when a run succeeds after a hit. Meaning in the original is unknown.
    /// </summary>
    public static readonly int[] SuccessLines = [291, 292, 293, 298, 299, 294];
    /// <summary>Lines that replace the list from slot 1 when a run fails: the success lines, then two more.</summary>
    public static readonly int[] FailureLines = [.. SuccessLines, 300, 295];
}

/// <summary>
/// Death Star run states (the run object's State). Meaning of 1 in the original is unknown: <c>SetRunState</c> tests it
/// as an old state, nothing here sets it.
/// </summary>
public enum TacticalRunState
{
    /// <summary>Not set (the default value).</summary>
    None,
    /// <summary>The run has not started.</summary>
    NotStarted,
    /// <summary>The Alliance fighters fly towards the Death Star.</summary>
    Flying,
    /// <summary>The Alliance fighters run the trench.</summary>
    Run,
    /// <summary>The run succeeded.</summary>
    Success,
    /// <summary>The run failed.</summary>
    Failure,
    /// <summary>The run was aborted.</summary>
    Abort,
    /// <summary>Success, waiting for its effects.</summary>
    SuccessPending,
    /// <summary>Failure, waiting for its effects.</summary>
    FailurePending,
}

/// <summary>
/// The Death Star run mission object, created by the set-mission handler.
/// Fields: done (<see cref="TacticalMission.Done"/>), init done (<see cref="TacticalMission.Started"/>), run state,
/// timer, request pending, nine voice times and ids, and the voice index.
/// While it lives, the global run flag is set (<see cref="TacticalBattle.DeathStarRun"/>).
/// </summary>
public sealed class TacticalRun : TacticalMission
{
    internal TacticalRun() : base(TacticalMissionNumber.AttackDeathStar) { }
    /// <summary>Run state.</summary>
    public TacticalRunState State { get; internal set; }
    /// <summary>Timer (ms).</summary>
    public double Timer { get; internal set; }
    /// <summary>Request pending.</summary>
    public bool Pending { get; internal set; }
    /// <summary>Voice slots of a run.</summary>
    internal const int VoiceSlots = 9;
    /// <summary>Time between two scheduled run voices (ms).</summary>
    internal const double VoiceStepMs = 12000;
    /// <summary>Run timer value at which each scheduled voice plays.</summary>
    internal readonly double[] Times = new double[VoiceSlots];
    /// <summary>Voice request number of each slot.</summary>
    internal readonly int[] Ids = new int[VoiceSlots];
    /// <summary>The next voice slot to play.</summary>
    internal int VoiceIndex;
}

/// <summary>Tactical unit part: hidden state and saved hull and shield of run members.</summary>
public sealed partial class TacticalUnit
{
    /// <summary>Hidden (a Death Star run member out of its spatial tree, not drawn).</summary>
    public bool Hidden { get; internal set; }
    /// <summary>Saved hull while the run members are hidden.</summary>
    internal double SavedHull;
    /// <summary>Saved shield while the run members are hidden.</summary>
    internal double SavedShield;
}

/// <summary>Tactical UI part: Death Star panel and superlaser target cursor.</summary>
public sealed partial class TacticalUi
{
    /// <summary>
    /// The Death Star panel: created with the tactical main window when the local side is index 1 and a scene
    /// exists; removed by the superlaser-target mode refresh, the Empire's jump start (scene-withdraw message), a run
    /// destroying the scene and the withdraw command; never recreated.
    /// </summary>
    public bool DeathStarPanel { get; internal set; }
    /// <summary>
    /// The panel's bar value: trunc(charge), passed every frame while the scene is alive; the fire button is enabled at
    /// 100.
    /// </summary>
    public int PanelValue { get; internal set; }
    /// <summary>
    /// The superlaser target flag: the superlaser cursor instead of the usual one while the superlaser-target mode is
    /// current.
    /// </summary>
    public bool TargetCursor => _mode is SuperlaserMode;
}

/// <summary>
/// A superlaser beam (superlaser-fire message) at the turn it ran: the beam from the Death Star scene to
/// <paramref name="To"/>.
/// </summary>
public readonly record struct TacticalSuperlaser(int Turn, TacticalUnit To);

/// <summary>
/// The Death Star in tactical battles: the scene of the shared setup (alive / attackable, point (-W/2, 0, 0)), attack
/// possible, the superlaser charge and fire (superlaser-fire message, then the superlaser hit), the Alliance run
/// (AttackDeathStar: object, run-state requests, hide, resolver, outcomes), the computer Alliance rule with side the
/// side flag, the scene withdraw message.
/// </summary>
public sealed partial class TacticalBattle
{
    /// <summary>Death Star run timer reset value in ms (120 s).</summary>
    public const double RunTimerMs = 120000;
    /// <summary>MDATA movie of a successful run (MDATA.201).</summary>
    public const int RunSuccessMovie = 201;
    /// <summary>MDATA movie of a failed run (MDATA.202).</summary>
    public const int RunFailureMovie = 202;
    /// <summary>
    /// The current Death Star scene (the engine's scene): the last registered of the shared setup; none: null.
    /// </summary>
    internal BattleEngine.Unit? Scene => Sides[1].Scene;

    /// <summary>A Death Star scene exists.</summary>
    public bool HasScene => Scene is not null;

    /// <summary>Scene alive: finished, remaining hull not 0, not withdrawn.</summary>
    public bool SceneAlive => BattleEngine.Alive(Scene);

    /// <summary>Unfinished (the shipyard's Death Star; the display shows 5020 instead of 5010).</summary>
    public bool SceneUnfinished => Scene?.Unfinished == true;

    /// <summary>
    /// Withdrawn (set by the scene-withdraw message): the decal is removed at once, with no jump animation.
    /// </summary>
    public bool SceneWithdrawn => Scene?.Withdrawn == true;

    /// <summary>Remaining hull (0 = destroyed).</summary>
    public double SceneHull => Scene?.Hull ?? 0;

    /// <summary>The scene's gameplay position: -0.5*W*(-F1.z, 0, F1.x) = (-W/2, 0, 0).</summary>
    public V3 ScenePoint => new(-Size / 2, 0, 0);

    /// <summary>Superlaser beams (superlaser-fire message) as they ran (the front end draws them).</summary>
    public List<TacticalSuperlaser> Superlasers { get; } = [];

    /// <summary>
    /// An outcome movie requested by the run (201 = MDATA.201 success, 202 = MDATA.202 failure) with the world paused;
    /// the front end plays it (absent file: skipped), then clears it and resumes (Inferred: the pause counter).
    /// </summary>
    public int? Movie { get; set; }

    /// <summary>
    /// Attack possible: the scene attackable (alive, no shield facility), no run in progress (the global run flag is
    /// 0), more fighters of side index 0 than of side index 1 in the taking-part list (any state held there), and no
    /// group of side index 0's group list on UI or simulation mission AttackDeathStar.
    /// </summary>
    public bool AttackPossible
    {
        get
        {
            if (!SceneAlive || Scene!.Shielded || DeathStarRun)
            {
                return false;
            }

            int Fighters(int side) => _part.Count(u => u.Side == side && u.Fighter);
            return Fighters(0) > Fighters(1) && !RunGroup();
        }
    }

    /// <summary>Some group of side index 0's group list has UI mission or simulation mission AttackDeathStar.</summary>
    bool RunGroup()
        => _groups.Any(g => g.Side == 0 && Sides[0].Groups.Contains(g.G)
        && (g.UiMission == TacticalMissionNumber.AttackDeathStar
        || g.Mission == TacticalMissionNumber.AttackDeathStar));

    /// <summary>
    /// The Death Star bonus of the tactical strength: while the scene is alive, side index 1 always, side index 0 when
    /// the attack is possible or a group of it is on AttackDeathStar.
    /// </summary>
    bool SceneBonus(int side) => SceneAlive && (side == 1 || AttackPossible || RunGroup());

    // Charge and superlaser.

    /// <summary>
    /// Charge (step 1000) in side index 1's turn, human or computer, any side state, when a scene exists:
    /// only with remaining hull and finished (a withdrawn or shielded scene still charges): charge becomes min(charge +
    /// f32(1000 * 0.33333334 * 0.001), 100.0), stored in f32 (300 turns from 0 to exactly 100.0). Crossing 100 with a
    /// local Empire: request the superlaser-charged voice.
    /// </summary>
    void Charge()
    {
        if (Scene is not { } sc || !(sc.Hull > 0) || sc.Unfinished)
        {
            return;
        }

        float inc = 1000f * BattleEngine.ChargeRate * BattleEngine.ChargePerMs;
        float before = sc.Charge;
        sc.Charge += inc;
        if (sc.Charge >= BattleEngine.ChargeFull)
        {
            sc.Charge = BattleEngine.ChargeFull;
        }

        if (before < BattleEngine.ChargeFull && sc.Charge >= BattleEngine.ChargeFull && Local == 1)
        {
            Ui.Voices.Add(TacticalVoice.SuperlaserCharged);
        }
    }

    /// <summary>
    /// Superlaser fire on target, no test inside: charge set to 0; post the superlaser-fire message (display: the
    /// target active, so the beam, the superlaser fire sound and the superlaser-fired voice for an Alliance player);
    /// insert message 3 with stamp T + 1, flag 1: the target, when still active, is destroyed (plain destroy: no draw,
    /// no shield or crit step; the death effect w = 4 and the explosion sound), else nothing.
    /// </summary>
    internal void FireSuperlaser(TacticalUnit target)
    {
        Scene!.Charge = 0;
        Post(Stamp, TacticalMessage.SuperlaserFire, () =>
        {
            if (!target.Active)
            {
                return;
            }

            Sounds.Add(TacticalEffectSound.SuperlaserFire);
            // The superlaser flag has no reader.
            Superlasers.Add(new TacticalSuperlaser(Turn, target));
            if (Local == 0)
            {
                Ui.Voices.Add(TacticalVoice.SuperlaserFiredAlliance);
            }
        });
        Insert(Stamp + 1, TacticalMessage.SuperlaserHit, target, () =>
        {
            if (!target.Active)
            {
                return;
            }

            Death(target, TacticalWeapon.Superlaser);
            Destroy(target);
        });
    }

    /// <summary>
    /// Computer Empire (after the targeting and the withdraw decision): scene alive and charge exactly 100.0.
    /// the first entry of the candidate list that is a capital ship and active gets the superlaser; none means the
    /// charge stays.
    /// A shielded scene fires too.
    /// </summary>
    void ComputerSuperlaser()
    {
        if (!SceneAlive || Scene!.Charge != BattleEngine.ChargeFull)
        {
            return;
        }

        if (_candidates[1].Select(u => _byUnit[u]).FirstOrDefault(t => !t.Fighter && t.Active) is { } t)
        {
            FireSuperlaser(t);
        }
    }

    // The computer Alliance.

    /// <summary>
    /// Side index 0's Death Star case: scene alive, side flag 0, no run in progress; attack not possible means withdraw
    /// when its unit list is empty and it may retreat; attack possible means the first unit of the list whose
    /// simulation group is not on UI mission AttackDeathStar: side flag set to 1, then AttackDeathStar through the UI
    /// setter (a refusal leaves the flag at 1, as read).
    /// </summary>
    void ComputerRun()
    {
        if (!SceneAlive || _deathStarGiven[0] || DeathStarRun)
        {
            return;
        }

        if (!AttackPossible)
        {
            if (Sides[0].Fighters.Count == 0 && RetreatPossible(0))
            {
                Withdraw(0);
            }

            return;
        }
        if (Sides[0].Fighters.FirstOrDefault() is not { } u || _byUnit[u].Group is not { } g
            || g.UiMission == TacticalMissionNumber.AttackDeathStar)
        {
            return;
        }

        _deathStarGiven[0] = true;
        SetMission(g, TacticalMissionNumber.AttackDeathStar);
    }

    // Scene withdraw.

    /// <summary>
    /// Side index 1 reaching Jumping with a live scene: a local Empire's UI queues drained and refreshed once
    /// (superlaser-target mode left) and the Death Star panel removed; post the scene-withdraw message (handler: if the
    /// scene is alive, withdrawn is set, and the scene hangar's launchable fighters not Launching taken along into its
    /// landed list as Recovered; the Death Star decal goes at once, no jump animation).
    /// </summary>
    void SceneWithdraw()
    {
        if (Local == 1)
        {
            Ui.Drain();
            Ui.DeathStarPanel = false;
        }
        BattleEngine.Unit sc = Scene!;
        Post(Stamp, TacticalMessage.SceneWithdraw, () =>
        {
            if (!BattleEngine.Alive(sc))
            {
                return;
            }

            sc.Withdrawn = true;
            if (FindHangar(sc) is { } h)
            {
                TakeAlong(h);
            }
        });
    }

    // The Alliance run, mission AttackDeathStar.

    /// <summary>
    /// The set-mission handler's AttackDeathStar object (the global run flag is set while it lives; request Flying).
    /// </summary>
    TacticalRun NewRun(TacticalGroup g)
    {
        var r = new TacticalRun();
        Request(g, r, TacticalRunState.Flying);
        return r;
    }

    /// <summary>
    /// Request run state s: pending set; post the run-state message (group, s), flag 1 (Inferred: no dedupe, a plain
    /// post).
    /// </summary>
    void Request(TacticalGroup g, TacticalRun r, TacticalRunState s)
    {
        r.Pending = true;
        PostRun(g, s);
    }

    /// <summary>
    /// Post the run-state message (group, s) at the dispatch: if the group exists, has a mission object and simulation
    /// mission AttackDeathStar, set the state; else dropped.
    /// </summary>
    void PostRun(TacticalGroup g, TacticalRunState s) => Post(Stamp, TacticalMessage.RunState, () =>
    {
        if (_groups.Contains(g) && g.Object is TacticalRun r && g.Mission == TacticalMissionNumber.AttackDeathStar)
        {
            SetRunState(g, r, s);
        }
    });

    /// <summary>
    /// Set state s: state becomes s, pending cleared; Run, Success, Failure and Abort act; others nothing more.
    /// </summary>
    void SetRunState(TacticalGroup g, TacticalRun r, TacticalRunState s)
    {
        TacticalRunState old = r.State;
        (r.State, r.Pending) = (s, false);
        switch (s)
        {
            case TacticalRunState.Run:
                RunStart(g, r);
                break;
            case TacticalRunState.Success:
                RunSuccess(g);
                break;
            case TacticalRunState.Failure:
                RunFailure(g);
                break;
            case TacticalRunState.Abort:
                if (old is not (TacticalRunState.Flying or TacticalRunState.NotStarted))
                {
                    foreach (TacticalUnit m in g.Members.ToList())
                    {
                        Restore(m);
                    }
                }

                // Direct handler call: object deleted, global run flag cleared, withdraw.
                MissionMessage(g, TacticalMissionNumber.Withdraw);
                break;
        }
    }

    /// <summary>
    /// Run step (called every turn by the group step, step 1000): first call init (Flying, the all-full case not
    /// handled, voice index 0, the start voice by colour for an Alliance player, the run-started voice for an Empire
    /// player); not pending and SuccessPending / FailurePending: one voice of the schedule when due, timer down by
    /// 1000, at 0 or below request Success or Failure and timer set to the run timer.
    /// </summary>
    void RunStep(TacticalGroup g, TacticalRun r)
    {
        if (!r.Started)
        {
            r.Started = true;
            (r.State, r.AllFullHandled, r.VoiceIndex) = (TacticalRunState.Flying, false, 0);
            Ui.Voices.Add(Local == 0 ? StartVoice(g) : TacticalVoice.RunStarted);
        }
        if (r.Pending || r.State is not (TacticalRunState.SuccessPending or TacticalRunState.FailurePending))
        {
            return;
        }

        if (r.VoiceIndex < TacticalRun.VoiceSlots && r.Timer <= r.Times[r.VoiceIndex])
        {
            if (r.Ids[r.VoiceIndex] != RunVoice.NoLine)
            {
                Ui.Voices.Add(r.Ids[r.VoiceIndex]);
            }

            r.VoiceIndex++;
        }
        r.Timer -= TurnMs;
        if (r.Timer > 0)
        {
            return;
        }

        Request(g, r, r.State == TacticalRunState.SuccessPending ? TacticalRunState.Success : TacticalRunState.Failure);
        r.Timer = RunTimerMs;
    }

    /// <summary>
    /// Mission-6 flight branch of the fighter group per frame: navigator heading set to (-F0.z, 0, F0.x); only in run
    /// state Flying the fighter mover toward 0.5*W*heading = (-W/2, 0, 0), r = 0.2; arrived and not done: mark done,
    /// request 5.
    /// </summary>
    void RunFrame(TacticalGroup g, double dt)
    {
        Navigator n = g.Nav!;
        V3 f = Forward(0);
        n.Heading = new V3(-f.Z, 0, f.X);
        if (g.Object is not TacticalRun { State: TacticalRunState.Flying } r)
        {
            return;
        }

        if (FighterMove(n, n.Heading * (0.5 * Size), dt, 0.2) || r.Done)
        {
            return;
        }

        r.Done = true;
        Request(g, r, TacticalRunState.Run);
    }

    /// <summary>
    /// Run: hide every member (out of its tree, saved hull / shield, DeathStarRun, hidden), the run timer, the nine
    /// voice times (Alliance player) and the run voice; then the resolver at once.
    /// </summary>
    void RunStart(TacticalGroup g, TacticalRun r)
    {
        foreach (TacticalUnit m in g.Members)
        {
            (m.SavedHull, m.SavedShield) = (m.U.Hull, m.U.Shield);
            m.U.State = TacticalUnitState.DeathStarRun;
            m.Hidden = true;
        }
        r.Timer = RunTimerMs;
        if (Local == 0)
        {
            r.VoiceIndex = 0;
            for (int i = 0; i < TacticalRun.VoiceSlots; i++)
            {
                r.Times[i] = RunTimerMs - TacticalRun.VoiceStepMs * i;
            }

            Ui.Voices.Add(StartVoice(g) + RunVoice.RunOffset);
        }
        else
        {
            // The nine times stay uninitialised (as read; here 0).
            Ui.Voices.Add(TacticalVoice.RunInProgress);
        }

        Resolve(g, r);
    }

    /// <summary>
    /// Resolver: Q = the members by ascending key; per visit U = Q's first: a = trunc(agility), r1 = rand(1, 10) &gt; a
    /// means hit (t = trunc(hull / 8): t &lt;= 1 gives the destroy damage, else r2 = rand(1, t), r2 * 8.0, then the
    /// destroy damage when emptied); hull &gt; 0: v = torpedo value + min(commander bonus, 9), r3 = rand(1, 100) &lt;=
    /// trunc(v * 0.5) means success; visit 1001 means failure; a surviving U goes back to Q's front (lowest key), so
    /// the same squadron is visited again; Q empty means failure.
    /// </summary>
    void Resolve(TacticalGroup g, TacticalRun r)
    {
        RunVoice.Scheduled.CopyTo(r.Ids, 0);
        bool hit = false;
        // Visit cap of the member walk.
        const int MaxVisits = 1000;
        int visits = 0;
        var q = g.Members.OrderBy(m => m.Key).ToList();
        while (q.Count > 0)
        {
            TacticalUnit u = q[0];
            q.RemoveAt(0);
            bool keep = false;
            int a = (int)Math.Truncate(Maneuverability(u));
            if (_between(1, 10) > a)
            {
                hit = true;
                int t = (int)Math.Truncate(u.U.Hull / BattleEngine.HullPerFighter);
                if (t <= 1)
                {
                    Take(u, BattleEngine.Destroy);
                }
                else
                {
                    Take(u, _between(1, t) * BattleEngine.HullPerFighter);
                    if (u.U.Hull <= 0)
                    {
                        Take(u, BattleEngine.Destroy);
                    }
                }
            }
            if (u.U.Hull > 0)
            {
                keep = true;
                double b = Math.Min(Commander(0), 9.0);
                double v = u.U.Hf * u.U.Torpedo * BattleEngine.Torpedo + b;
                if (_between(1, 100) <= Math.Truncate(v * 0.5))
                {
                    if (hit)
                    {
                        RunVoice.SuccessLines.CopyTo(r.Ids, 1);
                    }

                    (r.Pending, r.State, r.Timer) = (false, TacticalRunState.SuccessPending, RunTimerMs);
                    foreach (TacticalUnit m in g.Members)
                    {
                        (m.U.Hull, m.U.Shield) = (m.SavedHull, m.SavedShield);
                    }

                    return;
                }
            }
            if (++visits > MaxVisits)
            {
                break;
            }

            if (keep)
            {
                q.Insert(0, u);
            }
        }
        RunVoice.FailureLines.CopyTo(r.Ids, 1);
        (r.Pending, r.Timer, r.State) = (false, RunTimerMs, TacticalRunState.FailurePending);
    }

    /// <summary>The start voice of a run group by its colour.</summary>
    static int StartVoice(TacticalGroup g) => RunVoice.StartByColour[Math.Max(0, g.Colour) % 4];

    /// <summary>The run-state handler's set state at once (tests: without the turn latency).</summary>
    internal void RunTo(TacticalGroup g, TacticalRunState s) => SetRunState(g, (TacticalRun)g.Object!, s);

    /// <summary>Posts the run-state message (group, s) (tests: a request at a chosen turn).</summary>
    internal void RequestRun(TacticalGroup g, TacticalRunState s) => PostRun(g, s);

    /// <summary>
    /// "Takes d": hull &lt;= 0 means hull set to 0; else shield set to 0 and hull set to max(hull - d, 0). No crit, no
    /// destroy, no draw.
    /// </summary>
    static void Take(TacticalUnit t, double d)
    {
        BattleEngine.Unit u = t.U;
        if (u.Hull <= 0)
        {
            u.Hull = 0;
            return;
        }

        u.Shield = 0;
        u.Hull = Math.Max(u.Hull - d, 0);
    }

    /// <summary>Restore: hull and shield set back to the saved values, Active, back into its tree, visible.</summary>
    static void Restore(TacticalUnit t)
    {
        if (t.State != TacticalUnitState.DeathStarRun)
        {
            // Inferred: only hidden run members (every member of a started run is).
            return;
        }

        (t.U.Hull, t.U.Shield, t.U.State, t.Hidden) = (t.SavedHull, t.SavedShield, TacticalUnitState.Active, false);
    }

    /// <summary>
    /// Success: the first n div 2 members take the destroy damage and are destroyed, the others restored; a scene gets
    /// charge 0, remaining hull 0 (destroyed), every fighter of its hangar's launchable and landed lists destroyed, an
    /// Empire player's Death Star panel removed; world paused with movie MDATA.201; an Alliance player's group gets its
    /// fighter button back; mission cleared by a direct handler call (object deleted, global run flag cleared). No
    /// alive test: a withdrawn scene is destroyed too (as read).
    /// </summary>
    void RunSuccess(TacticalGroup g)
    {
        var members = g.Members.ToList();
        int k = members.Count / 2;
        for (int i = 0; i < members.Count; i++)
        {
            if (i < k)
            {
                Take(members[i], BattleEngine.Destroy);
                Destroy(members[i]);
            }
            else
            {
                Restore(members[i]);
            }
        }
        if (Scene is { } sc)
        {
            // The decal is deleted at once (no explosion).
            (sc.Charge, sc.Hull) = (0, 0);
            if (FindHangar(sc) is { } h)
            {
                foreach (TacticalUnit f in h.Launchable.Concat(h.Landed).ToList())
                {
                    Destroy(f);
                }
            }

            if (Local == 1)
            {
                Ui.DeathStarPanel = false;
            }
        }
        (Paused, Movie) = (true, RunSuccessMovie);
        if (Local == 0 && g.Colour >= 0)
        {
            Ui.Fighters[g.Colour] = g;
        }

        MissionMessage(g, TacticalMissionNumber.None);
    }

    /// <summary>
    /// Failure: an Alliance player's failure voice by colour; world paused with movie MDATA.202; then every member
    /// destroyed (the current first member, n times); each leaves its group (UI and simulation) and the emptied group
    /// is deleted with its mission object (Inferred: group deletion deletes the object; the global run flag is
    /// cleared).
    /// </summary>
    void RunFailure(TacticalGroup g)
    {
        if (Local == 0)
        {
            Ui.Voices.Add(StartVoice(g) + RunVoice.FailureOffset);
        }

        (Paused, Movie) = (true, RunFailureMovie);
        foreach (TacticalUnit m in g.Members.ToList())
        {
            Take(m, BattleEngine.Destroy);
            // World remove: out of the group.
            Destroy(m);
            g.UiMemberList.Remove(m);
            if (m.UiGroup == g)
            {
                m.UiGroup = null;
            }
        }
        DeleteGroup(g);
    }
}
