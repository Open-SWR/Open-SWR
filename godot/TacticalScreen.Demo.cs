using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenSWR.Sim;

/// <summary>Tactical screen part: demo scenes driven by environment variables.</summary>
public partial class TacticalScreen
{
    /// <summary>
    /// Env OPENSWR_DEMO_TACTICAL, comma-separated steps: view (the opening camera) | abort (Get Immediate Result) |
    /// closing (a task force of the own ships sent at the nearest enemy, 25 s) | fire (the same until an own shot
    /// shows) | select (own-ship mode of the first ship) | tf (a numbered task force of every own ship, slot 1, targets
    /// the nearest enemy and a second one) | multi | enemy | fighter (fighter group Red) | nav (all four nav sets
    /// shown, the shown group's nav points set) | follow (F1) | close / close&lt;N&gt; (orbit around the first own
    /// ship, zoomed in 12 / N steps) | missions | maneuvers | options | withdraw | highlight | pause | observe |
    /// zoom&lt;N&gt; (the mode's subject, N zoom steps) | launch (until an enemy fighter launches) | tractor (closing
    /// until a tractor hold) | retreat (the own withdraw until the first jump) | superlaser (Empire player: the
    /// Superlaser mode and a right click on the first enemy ship, else the computer's; until the beam) | dsrun
    /// (Alliance player: fighter group Red on Attack Death Star until the run starts) | run (10 s) | run&lt;N&gt; (N s)
    /// | intro&lt;N&gt; (N wall ms into the jump-in intro; without an intro step the demo skips the intro) | spark /
    /// hull / explode[&lt;N&gt;] (an effect on the first enemy ship, close up, N zoom steps) | turn&lt;N&gt; /
    /// tilt&lt;N&gt; (N orbit steps left / down). Both sides as in play.
    /// </summary>
    public void Demo(string modes)
    {
        string[] steps = modes.Split(',').Select(s => s.Trim()).Where(s => s != "").ToArray();
        if (!steps.Any(s => s.StartsWith("intro")))
        {
            Battle.SkipIntro();
            // Demos show the battle running.
            Battle.Paused = false;
        }

        foreach (string mode in steps)
        {
            DemoStep(mode);
        }

        Ui.Frame();
        // The demo's backlog stays silent.
        (_soundsSeen, _voicesSeen) = (Battle.Sounds.Count, Ui.Voices.Count);
        if (IsInsideTree())
        {
            UpdateCamera();
            Place();
        }
    }

    // Demo: up to the given seconds of battle, one frame per second, stopping early when stop says so.
    void DemoRun(int seconds, Func<bool>? stop = null)
    {
        for (int i = 0; i < seconds && !Battle.Ending && !Battle.Done && !(stop?.Invoke() ?? false); i++)
        {
            Ui.Frame();
            // Only the last second's bolts and effects are drawn.
            (_shotsSeen, _effectsSeen) = (Battle.Shots.Count, Battle.Effects.Count);
            Battle.Advance(1000);
        }
        // Halfway into a frame: interpolated.
        Battle.Advance(TacticalBattle.FrameMs * 0.5);
    }

    // Demo: a left or right click on a unit (none: nothing), then a frame.
    void DemoClick(TacticalUnit? u, bool right, bool ctrl = false)
    {
        if (u is null)
        {
            return;
        }

        if (right)
        {
            Ui.RightDown(u, ctrl);
        }
        else
        {
            Ui.LeftDown(u, ctrl);
        }

        Ui.Frame();
    }

    // Demo: every own ship selected, the first by a click, the rest by Ctrl clicks.
    void SelectAll(List<TacticalUnit> own)
    {
        DemoClick(own.FirstOrDefault(), false);
        foreach (TacticalUnit u in own.Skip(1))
        {
            DemoClick(u, false, ctrl: true);
        }
    }

    // Demo: the mode's subject, zoomed in the given steps.
    void ZoomOnSubject(int steps)
    {
        Operate(TacticalCameraOperation.ResetSubject);
        for (int i = 0; i < steps; i++)
        {
            Operate(TacticalCameraOperation.ZoomIn);
        }
    }

    void DemoStep(string mode)
    {
        var own = Battle.Units.Where(u => u.Side == Battle.Local && !u.Fighter && u.Active).ToList();
        var enemies = Battle.Units.Where(u => u.Side != Battle.Local && !u.Fighter && u.Active).ToList();
        switch (mode)
        {
            case "abort":
                Battle.Abort();
                Finish();
                break;
            case "select":
                DemoClick(own.FirstOrDefault(), false);
                break;
            case "enemy":
                DemoClick(enemies.FirstOrDefault(), false);
                break;
            case "multi":
                SelectAll(own);
                break;
            case "tf" or "closing" or "fire":
                DemoTaskForce(mode, own, enemies);
                break;
            case "fighter":
                Ui.Command(TacticalCommand.FighterGroup1);
                Ui.Frame();
                break;
            case "nav":
                foreach (TacticalCommand id in TacticalUi.NavListCommands)
                {
                    Ui.Command(id);
                }

                Ui.Frame();
                var pts = Battle.NavPoints.Where(p => p.Set == 2 && p.Layer == 2).Take(2).ToList();
                Ui.RightDown(pts[0], false);
                Ui.RightDown(pts[1], true);
                Ui.Frame();
                break;
            case "follow":
                Ui.Camera.FollowGroup(0, Ui);
                break;
            case ['c', 'l', 'o', 's', 'e', .. var z]:
                if (own.FirstOrDefault() is { } first)
                {
                    DemoClick(first, false);
                    ZoomOnSubject(int.TryParse(z, out int k) ? k : 12);
                }
                break;
            case "missions":
                Ui.ShowPage(TacticalPage.Missions, Ui.PageObject);
                break;
            case "maneuvers":
                Ui.ShowPage(TacticalPage.Tactics, Ui.PageObject);
                break;
            case "options":
                Ui.ShowPage(TacticalPage.Options);
                break;
            // The Game Options button (front end only).
            case "gameoptions":
                if (!Battle.Paused)
                {
                    TogglePause();
                }

                OptionsRequested?.Invoke();
                break;
            case "withdraw":
                Ui.ShowPage(TacticalPage.Options);
                Ui.WithdrawPressed();
                break;
            case "highlight":
                Ui.Command(TacticalCommand.HighlightAlliance);
                Ui.Command(TacticalCommand.HighlightEmpire);
                Ui.Frame();
                break;
            case "pause":
                TogglePause();
                break;
            case "observe":
                Ui.Command(TacticalCommand.ComputerControl);
                Ui.Frame();
                break;
            // The current mode's subject, zoomed in N steps.
            case ['z', 'o', 'o', 'm', .. var zn] when int.TryParse(zn, out int steps):
                ZoomOnSubject(steps);
                break;
            // Until an enemy fighter launches from its carrier.
            case "launch":
                DemoRun(60, () => Battle.Units.Any(u => u.Fighter && u.Side != Battle.Local && u.Active
                    && u.Carrier is not null));
                GD.Print($"demo launch: turn {Battle.Turn}, launched {Battle.Units.Count(u => u.Fighter && u.Active && u.Carrier is not null)}");
                break;
            // Own ships at the nearest enemy until some unit is held.
            case "tractor":
                DemoStep("closing");
                DemoRun(240, () => Battle.Units.Any(u => u.Holding is not null));
                GD.Print($"demo tractor: turn {Battle.Turn}, "
                    + string.Join(", ",
                    Battle.Units.Where(u => u.Holding is not null)
                    .Select(u => $"{Label(u.Object)} holds {Label(u.Holding!.Object)}, speed {Battle.Speed(u.Holding!):0.00}")));
                break;
            // The local side's world withdraw, then until its first jump.
            case "retreat":
                Ui.Command(TacticalCommand.Withdraw);
                Ui.Frame();
                DemoRun(60, () => Battle.Units.Any(u => u.Side == Battle.Local
                    && u.State is TacticalUnitState.JumpOrdered or TacticalUnitState.Accelerating
                    or TacticalUnitState.InHyperspace or TacticalUnitState.Withdrawn));
                GD.Print($"demo retreat: turn {Battle.Turn}, side state {Battle.SideState(Battle.Local)}, states "
                    + string.Join(" ", Battle.Units.Where(u => u.Side == Battle.Local).Select(u => u.State)));
                break;
            case "superlaser":
                DemoSuperlaser(enemies);
                break;
            case "dsrun":
                DemoDeathStarRun();
                break;
            case "run":
                DemoRun(10);
                break;
            // Presentation only: an effect request on the first enemy ship, viewed from close by. A number is the zoom
            // steps (default 14).
            case var fx when fx.TrimEnd("0123456789".ToCharArray()) is "spark" or "hull" or "explode":
                DemoEffect(fx, enemies);
                break;
            // Orbit N steps to the left (background check).
            case ['t', 'u', 'r', 'n', .. var tn] when int.TryParse(tn, out int turns):
                for (int i = 0; i < turns; i++)
                {
                    Operate(TacticalCameraOperation.RotateLeft);
                }

                break;
            // Orbit N steps down.
            case ['t', 'i', 'l', 't', .. var tl] when int.TryParse(tl, out int tilts):
                for (int i = 0; i < tilts; i++)
                {
                    Operate(TacticalCameraOperation.TiltDown);
                }

                break;
            // N ms of the jump-in intro.
            case ['i', 'n', 't', 'r', 'o', .. var ims] when int.TryParse(ims, out int wall):
                for (int t = 0; t < wall && Battle.InIntro; t += 50)
                {
                    Battle.Advance(50);
                }

                break;
            case ['r', 'u', 'n', .. var n] when int.TryParse(n, out int seconds):
                DemoRun(seconds);
                break;
        }
    }

    // Demo tf / closing / fire: a task force of every own ship sent at the nearest enemy.
    void DemoTaskForce(string mode, List<TacticalUnit> own, List<TacticalUnit> enemies)
    {
        SelectAll(own);
        Ui.PressTaskForce(0);
        Ui.Frame();
        Ui.Command(TacticalCommand.Space);
        Ui.Frame();
        if (mode == "tf")
        {
            DemoClick(enemies.Skip(1).FirstOrDefault(), true, ctrl: true);
        }

        if (mode == "closing")
        {
            DemoRun(25);
        }

        if (mode == "fire")
        {
            DemoRun(240, () => Battle.Shots.Any(s => s.From.Side == Battle.Local));
            // That turn's beams drawn.
            _shotsSeen = Math.Max(0, Battle.Shots.FindLastIndex(s => s.From.Side == Battle.Local));
        }
    }

    // Demo superlaser: the Empire player's Superlaser mode on the first enemy ship, then until the beam.
    void DemoSuperlaser(List<TacticalUnit> enemies)
    {
        if (Battle.Local == EmpireSide)
        {
            Ui.Command(TacticalCommand.Superlaser);
            Ui.Frame();
            DemoClick(enemies.FirstOrDefault() ?? Battle.Units.FirstOrDefault(u => u.Side != Battle.Local
                && u.Active), true);
        }
        DemoRun(10, () => Battle.Superlasers.Count > 0);
        _superSeen = Math.Max(0, Battle.Superlasers.Count - 1);
        GD.Print(
            $"demo superlaser: turn {Battle.Turn}, beams {Battle.Superlasers.Count}, panel {Ui.DeathStarPanel} {Ui.PanelValue}");
    }

    // Demo dsrun: fighter group Red on Attack Death Star until the run starts.
    void DemoDeathStarRun()
    {
        int alliance = Battle.Taking.Count(u => u.Fighter && u.Side == AllianceSide);
        int empire = Battle.Taking.Count(u => u.Fighter && u.Side == EmpireSide);
        GD.Print(
            $"demo dsrun: fighters {alliance} / {empire}, scene alive {Battle.SceneAlive}, attack possible {Battle.AttackPossible}");
        Ui.Command(TacticalCommand.FighterGroup1);
        Ui.Frame();
        Ui.AssignMission(TacticalMissionNumber.AttackDeathStar);
        Ui.Frame();
        DemoRun(120, () => Battle.Units.Any(u => u.Hidden));
        GD.Print(
            $"demo dsrun: turn {Battle.Turn}, attack possible {Battle.AttackPossible}, run {Battle.DeathStarRun}, hidden {Battle.Units.Count(u => u.Hidden)}");
    }

    // Demo spark / hull / explode[N]: an effect on the first enemy ship, viewed from close by (N zoom steps, 14).
    void DemoEffect(string fx, List<TacticalUnit> enemies)
    {
        if (enemies.FirstOrDefault() is not { } victim)
        {
            return;
        }

        string kind = fx.TrimEnd("0123456789".ToCharArray());
        DemoClick(victim, false);
        Battle.Effects.Add(new TacticalEffect(victim, kind == "spark" ? TacticalWeapon.Ion
            : TacticalWeapon.Turbolaser,
            kind switch
            {
                "spark" => TacticalEffectKind.Spark,
                "hull" => TacticalEffectKind.HullExplosion,
                _ => TacticalEffectKind.Death
            }));
        ZoomOnSubject(int.TryParse(fx[kind.Length..], out int k) ? k : 14);
    }
}
