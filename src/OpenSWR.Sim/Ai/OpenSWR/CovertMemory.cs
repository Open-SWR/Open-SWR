using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The covert memory of one OpenSWR controller: the days systems were seen, foiled missions and foil marks, the covert
/// experience per kind and the kind gate (foils per kind, paused kinds); written from the side's own mission messages
/// and at the decisions, saved.
/// </summary>
internal sealed class CovertMemory(OpenSWRController ai)
{
    /// <summary>Days a covert kind waits before it goes for the same objective again after a foil.</summary>
    public const int CovertRetryDays = 30;

    /// <summary>
    /// Until this many of a kind have ended, the observed rate is the prior <see cref="ExperiencePrior"/>.
    /// </summary>
    public const int ExperienceSeen = 5;

    /// <summary>The observed success rate of a kind until <see cref="ExperienceSeen"/> of it have ended.</summary>
    public const double ExperiencePrior = 0.1;

    /// <summary>
    /// After this many foils of one kind within <see cref="PauseDays"/>, side-wide, that kind pauses.
    /// </summary>
    public const int PauseFoils = 3;
    /// <summary>The days the foils of <see cref="PauseFoils"/> count over, and the days a paused kind waits.</summary>
    public const int PauseDays = 90;

    /// <summary>Days a foil mark lasts after the system's last foil.</summary>
    public const int FoilMarkDays = 60;
    /// <summary>A foil mark's chance after its first foil.</summary>
    public const double FoilMarkFirst = 0.5;
    /// <summary>A foil mark's chance added by each further foil while marked.</summary>
    public const double FoilMarkStep = 0.15;
    /// <summary>A foil mark's highest chance.</summary>
    public const double FoilMarkMax = 0.9;

    /// <summary>
    /// The last decision day each system's view was live for the side. Missing = never seen
    /// since the AI started keeping it: views store no "last seen" day, so the controller records it at each decision.
    /// </summary>
    readonly SortedDictionary<uint, int> _seen = [];

    /// <summary>
    /// Foiled covert missions: (kind, objective ref) mapped to the day of the foil. The side learns of the foil from
    /// its own mission; its views often do not show the guards that foiled it (a frozen view of the system), so the
    /// same estimate would send the next team into them at once.
    /// </summary>
    readonly SortedDictionary<(MissionKind Kind, uint Target), int> _foiled = [];

    /// <summary>
    /// Own ended missions per experience kind, as (succeeded, ended): missions seen succeed (TaskStatus Succeeded) until
    /// they end; missions counted.
    /// </summary>
    readonly SortedDictionary<MissionKind, (int Succeeded, int Ended)> _experience = [];
    readonly SortedSet<uint> _succeeding = [];
    readonly SortedSet<uint> _counted = [];

    /// <summary>
    /// Foil days per covert kind (within <see cref="PauseDays"/>), and the paused kinds, each with the first day it
    /// runs again.
    /// </summary>
    readonly SortedDictionary<MissionKind, List<int>> _kindFoils = [];
    readonly SortedDictionary<MissionKind, int> _paused = [];

    /// <summary>
    /// Foil marks per target system ref: (the day of its last foil, foils while marked). The side learns of a foil from
    /// its own mission; a live view can still miss the guards that foiled it, so only the days clear a mark.
    /// </summary>
    readonly SortedDictionary<uint, (int Day, int Count)> _foilMarks = [];

    /// <summary>The last decision day each system's view was live for the side, by system ref.</summary>
    internal SortedDictionary<uint, int> Seen => _seen;

    /// <summary>Foiled covert missions: (kind, objective ref) to the day of the foil.</summary>
    internal SortedDictionary<(MissionKind Kind, uint Target), int> Foiled => _foiled;

    /// <summary>Stamps every system whose view is live for the side with the day.</summary>
    internal void RecordSeen(GameState game)
    {
        foreach (StarSystem? system in game.Systems.Where(s => Knowledge.IsLive(s, ai.Side)))
        {
            _seen[system.Ref] = game.Day;
        }
    }

    /// <summary>
    /// The observed success rate of a kind (the prior until <see cref="ExperienceSeen"/> have ended).
    /// </summary>
    internal double ObservedRate(MissionKind kind) =>
        _experience.TryGetValue(kind, out (int Succeeded, int Ended) counts)
        && counts.Ended >= ExperienceSeen
            ? (double)counts.Succeeded / counts.Ended
            : ExperiencePrior;

    /// <summary>
    /// An own mission's TaskStatus Succeeded (success seen) or end (CompletionStatus not None): the experience counts.
    /// </summary>
    internal void ObserveMission(Mission mission)
    {
        if (!OpenSWRController.ExperienceKinds.Contains(mission.Kind) || mission.Owner != ai.Side)
        {
            return;
        }

        if (mission.TaskStatus == MissionTaskStatus.Succeeded)
        {
            _succeeding.Add(mission.Ref);
        }

        if (mission.CompletionStatus == MissionCompletion.None || !_counted.Add(mission.Ref))
        {
            return;
        }

        (int wins, int ended) = _experience.GetValueOrDefault(mission.Kind);
        _experience[mission.Kind] = (wins + (_succeeding.Remove(mission.Ref) ? 1 : 0), ended + 1);
    }

    /// <summary>Writes "covertSeen", "covertSucceeding" and "covertCounted".</summary>
    internal void SaveExperience(JsonObject json)
    {
        if (_experience.Count > 0)
        {
            json["covertSeen"] = new JsonArray([.. _experience
                .Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value.Succeeded, e.Value.Ended))]);
        }

        if (_succeeding.Count > 0)
        {
            json["covertSucceeding"] = new JsonArray([.. _succeeding.Select(r => (JsonNode)r)]);
        }

        if (_counted.Count > 0)
        {
            json["covertCounted"] = new JsonArray([.. _counted.Select(r => (JsonNode)r)]);
        }
    }

    /// <summary>Restores <see cref="SaveExperience"/>.</summary>
    internal void LoadExperience(JsonObject json)
    {
        if (json["covertSeen"] is JsonArray seen)
        {
            foreach (JsonNode? entry in seen)
            {
                _experience[(MissionKind)(uint)entry![0]!] = ((int)entry[1]!, (int)entry[2]!);
            }
        }

        if (json["covertSucceeding"] is JsonArray succeeding)
        {
            foreach (JsonNode? entry in succeeding)
            {
                _succeeding.Add((uint)entry!);
            }
        }

        if (json["covertCounted"] is JsonArray counted)
        {
            foreach (JsonNode? entry in counted)
            {
                _counted.Add((uint)entry!);
            }
        }
    }

    /// <summary>
    /// A foil of an own covert mission of this kind: counted; the third within <see cref="PauseDays"/> pauses the kind.
    /// </summary>
    internal void KindFoiled(MissionKind kind, int day)
    {
        if (!_kindFoils.TryGetValue(kind, out List<int>? days))
        {
            _kindFoils[kind] = days = [];
        }

        days.RemoveAll(d => day - d >= PauseDays);
        days.Add(day);
        if (days.Count < PauseFoils)
        {
            return;
        }

        _paused[kind] = day + PauseDays;
        days.Clear();
    }

    /// <summary>The kind is paused on that day.</summary>
    internal bool Paused(MissionKind kind, int day) => _paused.TryGetValue(kind, out int until) && day < until;

    /// <summary>Writes "kindFoils" and "paused".</summary>
    internal void SaveGate(JsonObject json)
    {
        if (_kindFoils.Any(e => e.Value.Count > 0))
        {
            json["kindFoils"] = new JsonArray([.. _kindFoils.Where(e => e.Value.Count > 0)
                .Select(e => (JsonNode)new JsonArray([(uint)e.Key, .. e.Value.Select(d => (JsonNode)d)]))]);
        }

        if (_paused.Count > 0)
        {
            json["paused"] = new JsonArray([.. _paused.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <summary>Restores <see cref="SaveGate"/>.</summary>
    internal void LoadGate(JsonObject json)
    {
        if (json["kindFoils"] is JsonArray foils)
        {
            foreach (JsonNode? entry in foils)
            {
                _kindFoils[(MissionKind)(uint)entry![0]!] = [.. entry.AsArray().Skip(1).Select(d => (int)d!)];
            }
        }

        if (json["paused"] is JsonArray paused)
        {
            foreach (JsonNode? entry in paused)
            {
                _paused[(MissionKind)(uint)entry![0]!] = (int)entry[1]!;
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
            days.RemoveAll(d => day - d >= PauseDays);
        }

        foreach (MissionKind kind in _kindFoils.Where(e => e.Value.Count == 0).Select(e => e.Key).ToList())
        {
            _kindFoils.Remove(kind);
        }
    }

    /// <summary>
    /// A system not seen within <see cref="MissionStep.ScoutAgainDays"/> (its view not live, not stamped since).
    /// </summary>
    internal bool Stale(GameState game, StarSystem system) => !Knowledge.IsLive(system, ai.Side)
        && (!_seen.TryGetValue(system.Ref, out int day) || game.Day - day >= MissionStep.ScoutAgainDays);

    /// <summary>
    /// A foil at the system: a new mark, or one more foil on a running one (its 60 days start again).
    /// </summary>
    internal void MarkFoil(StarSystem system, int day) =>
        _foilMarks[system.Ref] = _foilMarks.TryGetValue(system.Ref, out (int Day, int Count) mark)
            && day - mark.Day < FoilMarkDays
            ? (day, mark.Count + 1)
            : (day, 1);

    /// <summary>
    /// The mark's foil chance on a day: <see cref="FoilMarkFirst"/>, + <see cref="FoilMarkStep"/> per further foil
    /// while marked, at most <see cref="FoilMarkMax"/>; 0 without a running mark.
    /// </summary>
    internal double FoilMark(StarSystem system, int day) =>
        _foilMarks.TryGetValue(system.Ref, out (int Day, int Count) mark)
        && day - mark.Day < FoilMarkDays
            ? Math.Min(FoilMarkMax, FoilMarkFirst + FoilMarkStep * (mark.Count - 1))
            : 0;

    /// <summary>
    /// Foils older than <see cref="CovertRetryDays"/> and foil marks older than
    /// <see cref="FoilMarkDays"/> are dropped at the start of a decision, and the experience refs of missions no longer
    /// in the game (mission ids are never reused).
    /// </summary>
    internal void PruneFoils(GameState game)
    {
        if (_succeeding.Count > 0 || _counted.Count > 0)
        {
            var missions = game.Missions.Select(m => m.Ref).ToHashSet();
            _succeeding.RemoveWhere(r => !missions.Contains(r));
            _counted.RemoveWhere(r => !missions.Contains(r));
        }

        foreach ((MissionKind Kind, uint Target) key in _foiled
            .Where(e => game.Day - e.Value >= CovertRetryDays).Select(e => e.Key).ToList())
        {
            _foiled.Remove(key);
        }

        foreach (uint key in _foilMarks
            .Where(e => game.Day - e.Value.Day >= FoilMarkDays).Select(e => e.Key).ToList())
        {
            _foilMarks.Remove(key);
        }
    }

    /// <summary>Writes "seen", "foiled" and "foilMarks", in that order.</summary>
    internal void SaveSeen(JsonObject json)
    {
        if (_seen.Count > 0)
        {
            json["seen"] = new JsonArray([.. _seen.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }

        if (_foiled.Count > 0)
        {
            json["foiled"] = new JsonArray([.. _foiled
                .Select(e => (JsonNode)new JsonArray((uint)e.Key.Kind, e.Key.Target, e.Value))]);
        }

        if (_foilMarks.Count > 0)
        {
            json["foilMarks"] = new JsonArray([.. _foilMarks
                .Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value.Day, e.Value.Count))]);
        }
    }

    /// <summary>Restores <see cref="SaveSeen"/>.</summary>
    internal void LoadSeen(JsonObject json)
    {
        if (json["seen"] is JsonArray seen)
        {
            foreach (JsonNode? entry in seen)
            {
                _seen[(uint)entry![0]!] = (int)entry[1]!;
            }
        }

        if (json["foiled"] is JsonArray foiled)
        {
            foreach (JsonNode? entry in foiled)
            {
                _foiled[((MissionKind)(uint)entry![0]!, (uint)entry[1]!)] = (int)entry[2]!;
            }
        }

        if (json["foilMarks"] is JsonArray marks)
        {
            foreach (JsonNode? entry in marks)
            {
                _foilMarks[(uint)entry![0]!] = ((int)entry[1]!, (int)entry[2]!);
            }
        }
    }
}
