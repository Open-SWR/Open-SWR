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

    bool _endgame; // this decision's endgame test

    /// <summary>EndgameVader: the day a landing first waited for Vader, per target system. Saved.</summary>
    readonly SortedDictionary<uint, int> _vaderWait = [];

    bool Endgame(GameState game, Known k) => Side == Owner.Empire && game.Day < EndgameLastDay
        && game.Systems.Count(s => Knowledge.See(game, s, Side) is { Owner: var o, Destroyed: false } && o == Enemy) <= EndgameSystems
        && !game.Systems.Any(s => k.Fleets(s, Enemy).Any(f => k.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type))));

    /// <summary>The endgame step, before the drops and the attack: Vader rides, and stays off the missions.</summary>
    void EndgameRide(GameState game, Known k, HashSet<GameObject> used)
    {
        _endgame = Endgame(game, k);
        if (!_endgame) return;
        VaderRide(game, used, idle: false);
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is { } vader && vader.Owner == Side) used.Add(vader);
    }

    /// <summary>
    /// A landing at the target waits for Vader: in the endgame, while he is not aboard an own fleet in its orbit, is no more than
    /// <see cref="MaxRideDays"/> away, and the landing has waited less than that many days. No wait while the view shows Luke strong
    /// enough to win the duel.
    /// </summary>
    bool AwaitVader(GameState game, StarSystem target)
    {
        if (!On(V7.EndgameVader) || !_endgame) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Vader) is not { } vader || vader.Owner != Side || vader.Captured || !vader.Existing) return false;
        if (game.Characters.FirstOrDefault(c => c.Ref == Refs.Luke) is { } luke && ScreenViews.Sees(luke, Side) && luke.Force >= MaxPicketLukeForce) return false;
        if (vader.Container is GameObject ship && Family.IsCapitalShip(ship.Type) && ship.Container is Fleet riding && riding.Owner == Side && riding.Container == target)
        {
            _vaderWait.Remove(target.Ref);
            return false;
        }
        if (Missions.Location(vader) is not StarSystem at || Orders.TravelDays(game, at, target, Orders.Speed(game, vader)) > MaxRideDays) return false;
        if (!_vaderWait.TryGetValue(target.Ref, out int since)) _vaderWait[target.Ref] = since = game.Day;
        return game.Day - since < MaxRideDays;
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
