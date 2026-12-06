using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Counter-intelligence (both sides). An espionage of an own system refreshes the side's view of every agent there or
/// travelling there, together with the key of the mission each agent runs, so the side knows the mission's type; the
/// mission itself (its objective) stays hidden. Seen enemy agents on a hostile mission at an own system make the side
/// move its free major characters there away when the mission can take a character (an abduction or assassination
/// ends once its target has left the location it had when the mission began), and send a spare troop there, since
/// every own troop in the system is one more unit that can foil the mission. Characters and special forces never foil
/// a mission themselves, so no agent goes as a guard.
/// </summary>
internal sealed partial class DefenceStep
{
    /// <summary>Days a seen enemy agent counts as a threat after the side's last refresh of its view.</summary>
    public const int ThreatDays = WatchDays;

    /// <summary>The enemy mission types that act against an own system or what it holds.</summary>
    static readonly MissionKind[] HostileKinds =
    [
        MissionKind.Sabotage, MissionKind.Assassination, MissionKind.Abduction, MissionKind.InciteUprising,
        MissionKind.Espionage, MissionKind.Reconnaissance, MissionKind.DeathStarSabotage,
    ];

    /// <summary>Per system ref, the decision day a troop was last sent there to foil a seen threat (saved).</summary>
    readonly SortedDictionary<uint, int> _guarded = [];

    /// <summary>Measurement only: the enemy missions already counted as seen threats; not saved.</summary>
    readonly HashSet<uint> _threatsCounted = [];

    /// <summary>One own system where the side's view shows enemy agents on a hostile mission.</summary>
    internal readonly record struct Threat(StarSystem System, bool TakesCharacters);

    /// <summary>
    /// The own systems where the side's view shows an enemy agent whose mission is hostile, seen within
    /// <see cref="ThreatDays"/>, in key order; whether any of those missions can take a character there.
    /// </summary>
    internal List<Threat> Threats(GameState game, Known known)
    {
        var threats = new List<Threat>();
        foreach (StarSystem system in ai.Queries.Own(game))
        {
            var missions = known.Contents(system)
                .Where(v => v.Owner == ai.Enemy && v.Object is Agent && v.Mission is not null
                    && HostileKinds.Contains(v.Mission.Kind)
                    && game.Day - Knowledge.UpdatedDay(game, v.Object, ai.Side) <= ThreatDays)
                .Select(v => v.Mission!)
                .ToList();
            if (missions.Count == 0)
            {
                continue;
            }

            if (ai.Recorder is { } recorder)
            {
                recorder.CounterIntelThreats += missions.Distinct().Count(m => _threatsCounted.Add(m.Ref));
            }

            threats.Add(new(
                system,
                missions.Any(m => m.Kind is MissionKind.Abduction or MissionKind.Assassination)));
        }

        return threats;
    }

    /// <summary>
    /// The counter-intelligence moves of one decision: at every seen threat, the free own major characters directly in
    /// the system leave for the nearest own system without a threat, an incoming force or known enemy fleets (when the
    /// mission can take a character), and the spare own troop with the best detection within
    /// <see cref="ReachDays"/> goes there (at most one per system within <see cref="ThreatDays"/>).
    /// </summary>
    internal void CounterIntel(GameState game, Known known, Claims used)
    {
        if (!ai.On(V7.CounterIntel))
        {
            return;
        }

        foreach (uint key in _guarded.Where(e => game.Day - e.Value >= ThreatDays).Select(e => e.Key).ToList())
        {
            _guarded.Remove(key);
        }

        List<Threat> threats = Threats(game, known);
        var threatened = threats.Select(t => t.System).ToHashSet();
        List<StarSystem> own = ai.Queries.Own(game);
        foreach ((StarSystem system, bool takesCharacters) in threats)
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            if (takesCharacters)
            {
                Protect(game, known, system, own, threatened, used);
            }

            if (!_guarded.ContainsKey(system.Ref) && SendDetector(game, system, own, threatened, used))
            {
                _guarded[system.Ref] = game.Day;
            }
        }
    }

    /// <summary>The free own major characters directly in the system leave for the nearest safe own system.</summary>
    void Protect(
        GameState game, Known known, StarSystem system, List<StarSystem> own, HashSet<StarSystem> threatened,
        Claims used)
    {
        var majors = system.Contents.OfType<Character>()
            .Where(c => Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
                && ai.Queries.Free(c, used))
            .OrderBy(c => c.Key)
            .ToList();
        if (majors.Count == 0)
        {
            return;
        }

        StarSystem? safe = own
            .Where(o => o != system && !threatened.Contains(o) && !Incomings.ContainsKey(o)
                && known.Fleets(o, ai.Enemy).Count == 0)
            .OrderBy(o => Orders.Distance(o, system)).ThenBy(o => o.Key).FirstOrDefault();
        if (safe is null)
        {
            return;
        }

        foreach (Character major in majors)
        {
            if (!ai.Desk.Room || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, major, safe), used))
            {
                return;
            }

            if (ai.Recorder is { } recorder)
            {
                recorder.CounterIntelProtects++;
            }
        }
    }

    /// <summary>
    /// Sends the spare own troop (beyond what its system keeps, from an own system neither at risk nor threatened)
    /// with the best detection to the system, nearest first among equals, if one is within <see cref="ReachDays"/>.
    /// </summary>
    bool SendDetector(
        GameState game, StarSystem system, List<StarSystem> own, HashSet<StarSystem> threatened, Claims used)
    {
        GameObject? troop = own
            .Where(o => o != system && !threatened.Contains(o) && !ai.Queries.AtRisk(o)
                && Orders.TravelDays(game, o, system, ReachSpeed) <= ReachDays)
            .SelectMany(o => ai.Queries.Spare(o, used).Select(t => (Troop: t, From: o)))
            .OrderByDescending(x => game.Definitions.Resolve(x.Troop.Type)?.GetOrZero(SdField.Detection) ?? 0)
            .ThenBy(x => Orders.Distance(x.From, system))
            .ThenBy(x => x.Troop.Key)
            .Select(x => x.Troop)
            .FirstOrDefault();
        if (troop is null || !ai.Desk.Issue(game, OrderDesk.Move(ai.Side, troop, system), used))
        {
            return false;
        }

        if (ai.Recorder is { } recorder)
        {
            recorder.CounterIntelDetectors++;
        }

        return true;
    }

    /// <summary>
    /// The own systems the counter-intelligence wants watched first: those holding an own headquarters or a key
    /// character (the Alliance: Luke or Mon Mothma; the Empire: any of its major characters), in key order.
    /// </summary>
    List<StarSystem> KeySystems(GameState game) =>
        [.. ai.Queries.Own(game).Where(s =>
            s.Contents.Any(x => x.Owner == ai.Side && x.Existing
                && Family.Of(x.Type) is >= Families.Headquarters and < Families.IonCannon)
            || game.Characters.Any(c => c.Owner == ai.Side && c.Existing && !c.Captured
                && Missions.Location(c) == s
                && (ai.IsEmpire
                    ? Family.Of(c.Type) is >= Families.MajorCharacter and < Families.MinorCharacter
                    : c.Ref is Refs.Luke or Refs.Mothma)))];

    /// <summary>Saves the guarded systems ("guarded": system ref, day); none without any.</summary>
    void SaveGuarded(JsonObject json)
    {
        if (_guarded.Count > 0)
        {
            json["guarded"] = new JsonArray([.. _guarded.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Loads the guarded systems.</summary>
    void LoadGuarded(JsonObject json)
    {
        if (json["guarded"] is JsonArray guarded)
        {
            foreach (JsonNode? entry in guarded)
            {
                _guarded[(uint)entry![0]!] = (int)entry[1]!;
            }
        }
    }
}
