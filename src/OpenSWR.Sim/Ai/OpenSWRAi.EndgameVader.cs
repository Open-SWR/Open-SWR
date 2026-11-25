using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// EndgameVader (Empire side): once the views show the enemy down to its last few systems and no enemy fleet with a capital ship,
/// Vader takes no new missions and rides a swarm group's fleet (the VaderRide boarding), and a landing waits a while for him to be
/// in orbit aboard an own fleet. When a landing takes the system Luke sits in, his flight's encounters at the origin pair him with
/// the Force users aboard the ships in orbit, and Vader mostly captures him. Luke's flights end in the enemy's last systems, so one
/// of the last takes is likely to find him. No view of Luke is needed; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>EndgameVader: the most enemy systems the views may show, and the last day the rule starts (later waits could push the end past the game's length).</summary>
    public const int EndgameSystems = 3, EndgameLastDay = 1900;

    /// <summary>LastLeg: the first day the rule starts; earlier, the days left would add more systems than a capture is worth.</summary>
    public const int LastLegDay = 1500;

    /// <summary>LastHop: the days a landing waits beyond Vader's travel time to its target.</summary>
    public const int LastHopSlack = 5;

    bool _endgame; // this decision's endgame test

    /// <summary>EndgameVader: the day a landing first waited for Vader, per target system. Saved.</summary>
    readonly SortedDictionary<uint, int> _vaderWait = [];

    bool Endgame(GameState game, Known k) => Side == Owner.Empire && game.Day < EndgameLastDay
        && game.Systems.Count(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy) <= EndgameSystems
        && !game.Systems.Any(s => k.Fleets(s, Enemy).Any(f => k.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type))));

    /// <summary>
    /// LastLeg (Empire side): the views show Mon Mothma held and the Alliance HQ gone while Luke is free, so his capture is the last
    /// victory condition and ends the game at once. The endgame ride then runs whatever Luke's Force: the game is over before a duel
    /// loss or the final battle could matter.
    /// </summary>
    bool LastLeg(GameState game)
    {
        if (!On(V7.LastLeg) || Side != Owner.Empire || game.Day < LastLegDay || game.Day >= EndgameLastDay) return false;
        bool Held(uint r) => game.Characters.FirstOrDefault(c => c.Ref == r) is { } c && Knowledge.See(game, c, Side) is { Captured: true };
        return HqDown(game) && Held(Refs.Mothma) && !Held(Refs.Luke);
    }

    /// <summary>The Empire view shows the Alliance HQ destroyed (or there is no HQ object).</summary>
    bool HqDown(GameState game) => HqObject(game) is not { } hq || Knowledge.See(game, hq, Side).Destroyed;

    /// <summary>The endgame step, before the drops and the attack: Vader rides, and stays off the missions.</summary>
    void EndgameRide(GameState game, Known k, HashSet<GameObject> used)
    {
        _endgame = (On(V7.EndgameVader) && Endgame(game, k)) || LastLeg(game);
        if (!_endgame) return;
        if (!LastHop(game, used)) VaderRide(game, used, idle: false);
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is { } vader && vader.Owner == Side) used.Add(vader);
    }

    /// <summary>
    /// LastHop (Empire side, with LastLeg): Vader goes straight to a capital ship of an own fleet in orbit of the target whose landing
    /// has waited longest for him, wherever he is, so the landing that takes Luke's system has him in orbit. True when Vader is there
    /// or on his way.
    /// </summary>
    bool LastHop(GameState game, HashSet<GameObject> used)
    {
        if (!On(V7.LastHop) || !LastLeg(game)) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader || vader.Owner != Side || vader.Captured || !vader.Existing || vader.OnMission) return false;
        foreach (uint sysRef in _vaderWait.OrderBy(e => e.Value).ThenBy(e => e.Key).Select(e => e.Key))
        {
            if (game.Systems.FirstOrDefault(s => s.Ref == sysRef) is not { } target) continue;
            if (vader.Container is GameObject on && on.Container is Fleet riding && riding.Owner == Side && riding.Container == target) return true;
            var host = target.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable && !f.Enroute)
                .SelectMany(f => f.Contents).Where(s => Family.IsCapitalShip(s.Type) && s.Usable).OrderBy(s => s.Key).FirstOrDefault();
            if (host is null) continue;
            if (vader.Enroute) return true;
            return Issue(game, Move(Side, vader, host), used);
        }
        return false;
    }

    /// <summary>
    /// A landing at the target waits for Vader: in the endgame, while he is not aboard an own fleet in its orbit, is no more than
    /// <see cref="MaxRideDays"/> away, and the landing has waited less than that many days. No wait while the view shows Luke strong
    /// enough to win the duel.
    /// </summary>
    bool AwaitVader(GameState game, StarSystem target)
    {
        if (!(On(V7.EndgameVader) || On(V7.LastLeg)) || !_endgame) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader || vader.Owner != Side || vader.Captured || !vader.Existing) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is { } luke && ScreenViews.Sees(luke, Side) && luke.Force >= MaxPicketLukeForce && !LastLeg(game)) return false;
        if (vader.Container is GameObject ship && Family.IsCapitalShip(ship.Type) && ship.Container is Fleet riding && riding.Owner == Side && riding.Container == target)
        {
            if (vader.Enroute) return true; // a moving Vader is already parented to his ship: the landing waits for his arrival
            _vaderWait.Remove(target.Ref);
            return false;
        }
        if (Missions.Location(vader) is not StarSystem at) return false;
        int days = Orders.TravelDays(game, at, target, Orders.Speed(game, vader));
        bool hop = On(V7.LastHop) && LastLeg(game); // LastHop: Vader comes from anywhere, so the wait follows his travel time
        if (!hop && days > MaxRideDays) return false;
        if (!_vaderWait.TryGetValue(target.Ref, out int since)) _vaderWait[target.Ref] = since = game.Day;
        return game.Day - since < (hop ? days + LastHopSlack : MaxRideDays);
    }

    void SaveEndgame(JsonObject j)
    {
        if (_vaderWait.Count > 0) j["vaderWait"] = new JsonArray([.. _vaderWait.Select(e => (JsonNode)new JsonArray(e.Key, e.Value))]);
    }

    void LoadEndgame(JsonObject j)
    {
        if (j["vaderWait"] is JsonArray a) foreach (var e in a) _vaderWait[(uint)e![0]!] = (int)e[1]!;
    }
}
