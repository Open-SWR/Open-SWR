using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The covert memory of one OpenSWR controller: the days systems were seen, foiled missions and foil marks, the covert experience
/// per kind and the kind gate (foils per kind, paused kinds); written from the side's own mission messages and at the decisions, saved.
/// </summary>
internal sealed class CovertMemory(OpenSWRController ai)
{
    /// <summary>
    /// The last decision day each system's view was live for the side. Missing = never seen
    /// since the AI started keeping it: views store no "last seen" day, so the controller records it at each decision.
    /// </summary>
    readonly SortedDictionary<uint, int> _seen = [];

    /// <summary>
    /// Foiled covert missions: (kind, objective ref) mapped to the day of the foil. The side learns of the foil from its own mission; its
    /// views often do not show the guards that foiled it (a frozen view of the system), so the same estimate would send the
    /// next team into them at once.
    /// </summary>
    readonly SortedDictionary<(MissionKind Kind, uint Target), int> _foiled = [];

    /// <summary>Own ended missions per experience kind, as (succeeded, ended): missions seen succeed (TaskStatus 3) until they end; missions counted.</summary>
    readonly SortedDictionary<MissionKind, (int Succeeded, int Ended)> _experience = [];
    readonly SortedSet<uint> _succeeding = [], _counted = [];

    /// <summary>Foil days per covert kind (within <see cref="PauseDays"/>), and the paused kinds, each with the first day it runs again.</summary>
    readonly SortedDictionary<MissionKind, List<int>> _kindFoils = [];
    readonly SortedDictionary<MissionKind, int> _paused = [];

    /// <summary>
    /// Foil marks per target system ref: (the day of its last foil, foils while marked). The side learns of a foil from its own
    /// mission; a live view can still miss the guards that foiled it, so only the days clear a mark.
    /// </summary>
    readonly SortedDictionary<uint, (int Day, int Count)> _foilMarks = [];

    /// <summary>The last decision day each system's view was live for the side, by system ref.</summary>
    internal SortedDictionary<uint, int> Seen => _seen;

    /// <summary>Foiled covert missions: (kind, objective ref) to the day of the foil.</summary>
    internal SortedDictionary<(MissionKind Kind, uint Target), int> Foiled => _foiled;

    /// <summary>Stamps every system whose view is live for the side with the day.</summary>
    internal void RecordSeen(GameState game)
    {
        foreach (StarSystem? s in game.Systems.Where(s => Knowledge.IsLive(s, ai.Side)))
        {
            _seen[s.Ref] = game.Day;
        }
    }

    /// <summary>The observed success rate of a kind (the prior until <see cref="ExperienceSeen"/> have ended).</summary>
    internal double ObservedRate(MissionKind kind) =>
        _experience.TryGetValue(kind, out (int Succeeded, int Ended) e) && e.Ended >= OpenSWRController.ExperienceSeen ? (double)e.Succeeded / e.Ended : OpenSWRController.ExperiencePrior;

    /// <summary>Test hook: one ended mission of the kind.</summary>
    internal void RecordExperience(MissionKind kind, bool succeeded)
    {
        (int s, int n) = _experience.GetValueOrDefault(kind);
        _experience[kind] = (s + (succeeded ? 1 : 0), n + 1);
    }

    /// <summary>An own mission's TaskStatus 3 (success seen) or end (CompletionStatus != 0): the experience counts.</summary>
    internal void ObserveMission(Mission m)
    {
        if (!OpenSWRController.ExperienceKinds.Contains(m.Kind) || m.Owner != ai.Side)
        {
            return;
        }

        if (m.TaskStatus == MissionTaskStatus.Succeeded)
        {
            _succeeding.Add(m.Ref);
        }

        if (m.CompletionStatus == MissionCompletion.None || !_counted.Add(m.Ref))
        {
            return;
        }

        (int s, int n) = _experience.GetValueOrDefault(m.Kind);
        _experience[m.Kind] = (s + (_succeeding.Remove(m.Ref) ? 1 : 0), n + 1);
    }

    /// <summary>Writes "covertSeen", "covertSucceeding" and "covertCounted".</summary>
    internal void SaveExperience(JsonObject j)
    {
        if (_experience.Count > 0)
        {
            j["covertSeen"] = new JsonArray([.. _experience.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value.Succeeded, e.Value.Ended))]);
        }

        if (_succeeding.Count > 0)
        {
            j["covertSucceeding"] = new JsonArray([.. _succeeding.Select(r => (JsonNode)r)]);
        }

        if (_counted.Count > 0)
        {
            j["covertCounted"] = new JsonArray([.. _counted.Select(r => (JsonNode)r)]);
        }
    }

    /// <summary>Restores <see cref="SaveExperience"/>.</summary>
    internal void LoadExperience(JsonObject j)
    {
        if (j["covertSeen"] is JsonArray seen)
        {
            foreach (JsonNode? e in seen)
            {
                _experience[(MissionKind)(uint)e![0]!] = ((int)e[1]!, (int)e[2]!);
            }
        }

        if (j["covertSucceeding"] is JsonArray s)
        {
            foreach (JsonNode? r in s)
            {
                _succeeding.Add((uint)r!);
            }
        }

        if (j["covertCounted"] is JsonArray c)
        {
            foreach (JsonNode? r in c)
            {
                _counted.Add((uint)r!);
            }
        }
    }

    /// <summary>A foil of an own covert mission of this kind: counted; the third within <see cref="PauseDays"/> pauses the kind.</summary>
    internal void KindFoiled(MissionKind kind, int day)
    {
        if (!_kindFoils.TryGetValue(kind, out List<int>? days))
        {
            _kindFoils[kind] = days = [];
        }

        days.RemoveAll(d => day - d >= OpenSWRController.PauseDays);
        days.Add(day);
        if (days.Count < OpenSWRController.PauseFoils)
        {
            return;
        }

        _paused[kind] = day + OpenSWRController.PauseDays;
        days.Clear();
    }

    /// <summary>The kind is paused on that day.</summary>
    internal bool Paused(MissionKind kind, int day) => _paused.TryGetValue(kind, out int until) && day < until;

    /// <summary>Writes "kindFoils" and "paused".</summary>
    internal void SaveGate(JsonObject j)
    {
        if (_kindFoils.Any(e => e.Value.Count > 0))
        {
            j["kindFoils"] = new JsonArray([.. _kindFoils.Where(e => e.Value.Count > 0)
                .Select(e => (JsonNode)new JsonArray([(uint)e.Key, .. e.Value.Select(d => (JsonNode)d)]))]);
        }

        if (_paused.Count > 0)
        {
            j["paused"] = new JsonArray([.. _paused.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Restores <see cref="SaveGate"/>.</summary>
    internal void LoadGate(JsonObject j)
    {
        if (j["kindFoils"] is JsonArray foils)
        {
            foreach (JsonNode? e in foils)
            {
                _kindFoils[(MissionKind)(uint)e![0]!] = [.. e.AsArray().Skip(1).Select(d => (int)d!)];
            }
        }

        if (j["paused"] is JsonArray paused)
        {
            foreach (JsonNode? e in paused)
            {
                _paused[(MissionKind)(uint)e![0]!] = (int)e[1]!;
            }
        }
    }

    /// <summary>Pauses that ended are dropped at the decision.</summary>
    internal void PruneGate(int day)
    {
        foreach (MissionKind kind in _paused.Where(e => e.Value <= day).Select(e => e.Key).ToList())
        {
            _paused.Remove(kind);
        }

        foreach (List<int> days in _kindFoils.Values)
        {
            days.RemoveAll(d => day - d >= OpenSWRController.PauseDays);
        }

        foreach (MissionKind kind in _kindFoils.Where(e => e.Value.Count == 0).Select(e => e.Key).ToList())
        {
            _kindFoils.Remove(kind);
        }
    }

    /// <summary>A system not seen within <see cref="ScoutAgainDays"/> (its view not live, not stamped since).</summary>
    internal bool Stale(GameState game, StarSystem s) => !Knowledge.IsLive(s, ai.Side) && (!_seen.TryGetValue(s.Ref, out int day) || game.Day - day >= OpenSWRController.ScoutAgainDays);

    /// <summary>A foil at the system: a new mark, or one more foil on a running one (its 60 days start again).</summary>
    internal void MarkFoil(StarSystem s, int day) =>
        _foilMarks[s.Ref] = _foilMarks.TryGetValue(s.Ref, out (int Day, int Count) m) && day - m.Day < OpenSWRController.FoilMarkDays ? (day, m.Count + 1) : (day, 1);

    /// <summary>The mark's foil chance on a day: 0.5, + 0.15 per further foil while marked, at most 0.9; 0 without a running mark.</summary>
    internal double FoilMark(StarSystem s, int day) =>
        _foilMarks.TryGetValue(s.Ref, out (int Day, int Count) m) && day - m.Day < OpenSWRController.FoilMarkDays ? Math.Min(0.9, 0.5 + 0.15 * (m.Count - 1)) : 0;

    /// <summary>Test hook: the side saw the system on that day.</summary>
    internal void MarkSeen(StarSystem s, int day) => _seen[s.Ref] = day;

    /// <summary>Foils older than <see cref="OpenSWRController.CovertRetryDays"/> and foil marks older than <see cref="OpenSWRController.FoilMarkDays"/> are dropped at the start of a decision.</summary>
    internal void PruneFoils(GameState game)
    {
        foreach ((MissionKind Kind, uint Target) key in _foiled.Where(e => game.Day - e.Value >= OpenSWRController.CovertRetryDays).Select(e => e.Key).ToList())
        {
            _foiled.Remove(key);
        }

        foreach (var key in _foilMarks.Where(e => game.Day - e.Value.Day >= OpenSWRController.FoilMarkDays).Select(e => e.Key).ToList())
        {
            _foilMarks.Remove(key);
        }
    }

    /// <summary>Writes "seen", "foiled" and "foilMarks", in that order.</summary>
    internal void SaveSeen(JsonObject j)
    {
        if (_seen.Count > 0)
        {
            j["seen"] = new JsonArray([.. _seen.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }

        if (_foiled.Count > 0)
        {
            j["foiled"] = new JsonArray([.. _foiled.Select(e => (JsonNode)new JsonArray((uint)e.Key.Kind, e.Key.Target, e.Value))]);
        }

        if (_foilMarks.Count > 0)
        {
            j["foilMarks"] = new JsonArray([.. _foilMarks.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value.Day, e.Value.Count))]);
        }
    }

    /// <summary>Restores <see cref="SaveSeen"/>.</summary>
    internal void LoadSeen(JsonObject j)
    {
        if (j["seen"] is JsonArray seen)
        {
            foreach (JsonNode? e in seen)
            {
                _seen[(uint)e![0]!] = (int)e[1]!;
            }
        }

        if (j["foiled"] is JsonArray foiled)
        {
            foreach (JsonNode? e in foiled)
            {
                _foiled[((MissionKind)(uint)e![0]!, (uint)e[1]!)] = (int)e[2]!;
            }
        }

        if (j["foilMarks"] is JsonArray marks)
        {
            foreach (JsonNode? e in marks)
            {
                _foilMarks[(uint)e![0]!] = ((int)e[1]!, (int)e[2]!);
            }
        }
    }
}
