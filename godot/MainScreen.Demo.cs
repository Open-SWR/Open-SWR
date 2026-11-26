using System.Linq;
using Godot;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using SimOwner = OpenSWR.Sim.Owner;

/// <summary>Strategy screen part: demo scenes driven by environment variables.</summary>
public partial class MainScreen
{
    /// <summary>Headless demo: first own fleet: nearest other own system, then <see cref="DemoDays"/> days.</summary>
    void Demo()
    {
        GameState game = _game!;
        DemoDelegate(start: true);
        // OPENSWR_DEMO_GAMEOVER=1: the victory word set to an Empire win (as Victory.Recompute would, whatever the
        // victory mode), an options request is refused, then the advisor's action 84-87 ends the game through its post
        // command (the end movie and the main menu need the front end).
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_GAMEOVER") == "1")
        {
            game.VictoryState = game.VictoryState with { EmpireWins = true, GameOver = true };
            _advisor?.StatusMask(game.VictoryState);
            RequestOptions();
            _message = $"game over: {game.Winner} wins, options locked = {_advisor?.GameOverUi}";
            UpdateStatus();
            return;
        }
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_BATTLE") is { Length: > 0 } battle)
        {
            DemoBattle(battle);
            return;
        }
        // OPENSWR_DEMO_TACTICAL=<mode>: the demo battle's request answered with take command, then the tactical
        // screen's demo mode.
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_TACTICAL") is { Length: > 0 } tactical)
        {
            DemoBattle("tactical");
            // The tactical screen opens after the wait window's frame.
            GetTree().CreateTimer(0).Timeout += () => _tactical?.Demo(tactical);
            return;
        }
        Fleet? fleet = game.Systems.SelectMany(OwnFleets).FirstOrDefault();
        if (fleet?.System is { } from)
        {
            StarSystem? to = game.Systems.Where(s => s.Owner == _map.Side && s != from)
                .MinBy(s => (s.Definition.X - from.Definition.X) * (s.Definition.X - from.Definition.X)
                    + (s.Definition.Y - from.Definition.Y) * (s.Definition.Y - from.Definition.Y));
            if (to is not null)
            {
                Move(fleet, to);
            }
            // Production: the first own shipyard (else any manager) with members orders one unit of its first product
            // (production window, Done); not with OPENSWR_DEMO_ADVISOR=build, whose helper refuses a busy shipyard.
            ManufacturingManager? manager = System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_ADVISOR") == "build"
                ? null
                : DemoProduction("order");
            // Env OPENSWR_DEMO_TARGET=1: move that queue to the fleet's destination (destination order over a non-empty
            // queue).
            if (manager is not null && to is not null
                && System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_TARGET") == "1")
            {
                Dispatch((int)CommandType.SetProductionTarget, [(manager, GroupMode.Object)], to, confirm: false);
            }
            // Env OPENSWR_DEMO_MISSION=1: the own system with the most free characters sends them on a diplomacy
            // mission to the nearest neutral populated system it knows (mission window, Begin).
            if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_MISSION") == "1")
            {
                DemoMission("send");
            }

            for (int i = 0; i < DemoDays; i++)
            {
                NextDay();
            }

            if (to is not null)
            {
                _info.Text = _map.DescribeSystem(to);
            }
            // OPENSWR_DEMO_FLEETS=1: the demo fleet's fleet window (go to its first capital ship).
            if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_FLEETS") == "1"
                && fleet.Contents.FirstOrDefault(x => Family.IsCapitalShip(x.Type)) is { } ship)
            {
                Only(null);
                GoTo(ship);
            }
            DemoPanels();
            return;
        }
        for (int i = 0; i < DemoDays; i++)
        {
            NextDay();
        }

        DemoPanels();
    }

    /// <summary>
    /// Env OPENSWR_DEMO_BATTLE = start | startlist | wait | report | units | display | bombard | assault | strikeunits
    /// / assaultunits [+1 / +3] | tactical (take command): the first own fleet with capital ships moves to a system
    /// with an enemy fleet; days run until the battle request opens (start; startlist = its Alliance forces tab);
    /// "simulate" is pressed (report, units = the Alliance unit tab (units+N: filter N), display = the 4th tab);
    /// bombard / assault: the fleet goes to an unguarded enemy system instead and strikes it on arrival.
    /// </summary>
    void DemoBattle(string mode)
    {
        GameState game = _game!;
        SimOwner enemy = _map.Side == SimOwner.Alliance ? SimOwner.Empire : SimOwner.Alliance;
        bool Armed(Fleet f) => f.Usable && !f.Enroute && f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Usable);
        bool Troops(Fleet f) => !mode.StartsWith("assault")
            || f.Contents.Any(x => x.Contents.Any(y => Family.IsTroop(y.Type)));
        Fleet? fleet = game.Systems.SelectMany(OwnFleets).FirstOrDefault(f => Armed(f) && Troops(f));
        bool strike = mode.Split('+')[0] is "bombard" or "assault" or "strikeunits" or "assaultunits";
        bool Guarded(StarSystem x) => x.Contents.OfType<Fleet>().Any(f => f.Owner == enemy && Armed(f));
        StarSystem? target = strike ? game.Systems.FirstOrDefault(x => x.Owner == enemy && !Guarded(x))
            : game.Systems.FirstOrDefault(Guarded);
        if (fleet is null || target is null)
        {
            return;
        }

        Move(fleet, target);
        // The arriving fleet may be a new object.
        for (int i = 0; i < 100 && _window is null && !(strike && OwnFleets(target).Count > 0); i++)
        {
            NextDay();
        }

        if (strike)
        {
            if (_window is null && OwnFleets(target).FirstOrDefault() is { } arrived)
            {
                Strike(arrived, mode.StartsWith("assault") ? (int)CommandType.Assault : (int)CommandType.Bombard);
            }
            // strikeunits / assaultunits: the system tab (+1: the attacker tab, +3: the display page).
            if (mode.Split('+')[0] is "strikeunits" or "assaultunits")
            {
                for (int i = 0, n = mode.EndsWith("+1") ? 1 : mode.EndsWith("+3") ? 3 : 2; i < n; i++)
                {
                    NewestStrike?.HandleKey(Key.Right);
                }
            }
            // The strike window again from the message window's Conflict tab.
            if (mode.EndsWith("+msg") || mode.EndsWith("+reopen"))
            {
                NewestStrike?.HandleKey(Key.Escape);
                OpenMessages(MessageTab.Conflict);
                (Windows.Find(WindowKind.Messages) as MessageWindow)?.DemoDisplay();
                // Back to the list on the remembered tab.
                if (mode.EndsWith("+reopen"))
                {
                    NewestStrike?.HandleKey(Key.Escape);
                }
            }
            return;
        }
        // The Alliance forces list.
        if (mode == "startlist" && _window is BattleStartWindow list)
        {
            list.Demo(1);
        }

        if (mode is "start" or "startlist" || _window is not BattleStartWindow request)
        {
            return;
        }
        // The wait window's art over the start window (it stays).
        if (mode == "wait")
        { ShowWait(); return; }
        if (mode == "tactical")
        {
            if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_DEATHSTAR") == "1"
                && game.HostedBattle is { } at)
            {
                DemoDeathStar(at);
            }
            // The tactical screen opens on the deferred close.
            request.TakeCommand();
            return;
        }
        request.Press(retreat: false);
        // The report is open then.
        GetTree().CreateTimer(0).Timeout += () =>
        {
            for (int i = mode.Split('+')[0] switch { "units" => 1, "display" => 3, _ => 0 }; i > 0; i--)
            {
                _window?.HandleKey(Key.Right);
            }
            // units+N: filter N (3 = personnel).
            if (mode.StartsWith("units+") && int.TryParse(mode[6..], out int filter)
                && _window is BattleReportWindow report)
            {
                report.DemoFilter(filter);
            }
        };
    }

    /// <summary>
    /// Env OPENSWR_DEMO_DEATHSTAR=1 (demo only, not original): a Death Star joins the Empire's fleet of the demo battle
    /// and four X-wing squadrons the first Alliance capital ship at the hosted battle's system, so the tactical demo
    /// shows the superlaser and the run.
    /// </summary>
    void DemoDeathStar(StarSystem at)
    {
        GameState game = _game!;
        Fleet? Of(SimOwner o) => at.Contents.OfType<Fleet>().FirstOrDefault(f => f.Owner == o && f.Usable
            && f.Contents.Any(x => Family.IsCapitalShip(x.Type)));
        Of(SimOwner.Empire)?.Add(new OpenSWR.Sim.GameObject(Refs.DeathStarType, SimOwner.Empire, game.NextId()));
        if (Of(SimOwner.Alliance)?.Contents.FirstOrDefault(x => Family.IsCapitalShip(x.Type)) is { } ship)
        {
            for (int i = 0; i < 4; i++)
            {
                ship.Add(new OpenSWR.Sim.GameObject(Refs.XWingSquadron, SimOwner.Alliance, game.NextId()));
            }
        }
    }

    /// <summary>
    /// Env OPENSWR_DEMO_RESEARCH=1 / OPENSWR_DEMO_LOG=1: open the research panel / event log after the demo days.
    /// </summary>
    void DemoPanels()
    {
        DemoDelegate(start: false);
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_RESEARCH") == "1")
        {
            OpenResearch();
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_LOG") == "1")
        {
            OpenLog();
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_MENU") is { Length: > 0 } menu)
        {
            DemoMenu(menu);
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_FILTER") is { Length: > 0 } filter)
        {
            DemoFilter(filter);
        }
        // OPENSWR_DEMO_SPEED=menu: the speed menu at the speed box.
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_SPEED") == "menu")
        {
            OpenSpeedMenu(SpeedRect.GetCenter());
        }
        // OPENSWR_DEMO_MESSAGES=<tab id 121-130>[+display]: the message window on that tab
        // (display: the newest message shown).
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_MESSAGES") is { Length: > 0 } messages
            && int.TryParse(messages.Split('+')[0], out int tab))
        {
            OpenMessages(tab);
            if (messages.EndsWith("+display"))
            {
                (Windows.Find(WindowKind.Messages) as MessageWindow)?.DemoDisplay();
            }
        }
        DemoWindows();
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_PRODUCTION") is { Length: > 0 } production)
        {
            DemoProduction(production);
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_MISSIONWINDOW") is { Length: > 0 } mission)
        {
            DemoMission(mission);
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_STATUS") is { Length: > 0 } status)
        {
            DemoStatus(status);
        }

        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_ADVISOR") is { Length: > 0 } advisor)
        {
            DemoAdvisor(advisor);
        }
        // OPENSWR_DEMO_MOVIE=<scene 111 / 114 / 115 / 116>: that kind-6 event's movie with its caption.
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_MOVIE") is { Length: > 0 } movie
            && uint.TryParse(movie, out uint scene))
        {
            StarSystem cor = _game!.Known.Coruscant!;
            MessageText body = scene switch
            {
                EventScene.PlanetDestroyed => new(TextId.DeathStarDestroyedSystem,
                    [MessageArg.Of(SimOwner.Empire), "", _map.DisplayName(cor.Definition.Common)]),
                EventScene.DeathStarSabotaged => new(TextId.RebelAllianceSabotagedDeath,
                    [_map.DisplayName(cor.Definition.Common)]),
                EventScene.HeadquartersDestroyed => new(TextId.EmpireDestroyedAllianceHeadquarters, []),
                _ => new(TextId.AllianceSeizedImperialCapital, []),
            };
            _events.Enqueue(new GameMessage { Kind = MessageKinds.Event, Subject = scene, Body = [body] });
            PlayEvent();
        }
        // OPENSWR_DEMO_ENCY = index | entry: the encyclopedia index, or the entry of the first own capital ship.
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_ENCY") is { Length: > 0 } ency && _game is { } g)
        {
            // OPENSWR_DEMO_REF: that definition.
            OpenEncyclopedia(ency == "entry" && DemoRef is null
                ? g.Created.First(o => o.Owner == Side && Family.IsCapitalShip(o.Type)) : null, ency == "entry"
                ? DemoRef ?? 0 : 0);
        }
        // OPENSWR_DEMO_FINDER = system | fleet | ships | troop | personnel | specforces [+empire filter "2"]: that
        // finder open; OPENSWR_DEMO_TYPE=<text> typed into its name box.
        if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_FINDER") is { Length: > 0 } finder)
        {
            WindowKind id = finder switch
            {
                "fleet" or "ships" => WindowKind.FleetFinder,
                "troop" => WindowKind.TroopFinder,
                "personnel" or "specforces" => WindowKind.PersonnelFinder,
                _ => WindowKind.SystemFinder
            };
            OpenFinder(id);
            if (Windows.Find(id) is FinderWindow w)
            {
                w.Demo(finder);
                // Typed into the name box.
                if (System.Environment.GetEnvironmentVariable("OPENSWR_DEMO_TYPE") is { Length: > 0 } typed)
                {
                    w.DemoType(typed);
                }
            }
        }
    }
}
