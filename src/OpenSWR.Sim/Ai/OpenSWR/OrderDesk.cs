using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The order desk of one OpenSWR controller: every command goes through it. It validates, remembers refusals for
/// <see cref="OpenSWRController.RefusalDays"/>, counts the day's commands against <see cref="OpenSWRController.Budget"/> and appends
/// the command to the controller's outbox.
/// </summary>
internal sealed class OrderDesk(OpenSWRController ai)
{
    /// <summary>Counted commands of the current day.</summary>
    public int Issued { get; set; }

    /// <summary>Refusal memory, keyed by (type, first target ref, argument ref, first field = the product), giving the first day it may be issued again.</summary>
    readonly SortedDictionary<(CommandType Type, uint Target, uint Arg, uint Field), int> _refused = [];

    /// <summary>Remembered refusals.</summary>
    public int Refusals => _refused.Count;

    /// <summary>
    /// Refusal key: type, first target, argument, and in the last slot the product (production) or the mission type (CreateMission command); a
    /// command with several targets keeps its own key (the high bit set, with the target count in that slot), apart from the lead target's single command.
    /// </summary>
    internal static (CommandType, uint, uint, uint) KeyOf(Command c) => (c.Type, c.Targets.Count > 0 ? c.Targets[0].Target.Ref : 0, c.ArgRef?.Ref ?? 0,
        c.Targets.Count > 1 ? 2147483648u + (uint)c.Targets.Count : c.Type == CommandType.CreateMission ? c.Fields[2] : c.Fields.FirstOrDefault());

    /// <summary>Remembered as refused (tests).</summary>
    internal bool Refused(Command c) => _refused.ContainsKey(KeyOf(c));

    /// <summary>Validation only, with the refusal remembered as by <see cref="Issue"/>; nothing goes to the outbox.</summary>
    internal bool Valid(GameState game, Command c)
    {
        (CommandType, uint, uint, uint) key = KeyOf(c);
        if (_refused.ContainsKey(key))
        {
            return false;
        }

        OrderResult result = Orders.Validate(game, c);
        if (result.Success)
        {
            return true;
        }

        ai.Recorder?.IssueTrace?.Add((c, result)); // refusals here; an issued command is traced by Issue
        _refused[key] = game.Day + OpenSWRController.RefusalDays;
        return false;
    }

    /// <summary>Budget left this day.</summary>
    internal bool Room => Issued < OpenSWRController.Budget;

    /// <summary>Validate, then the outbox (counted); a refusal is remembered for <see cref="RefusalDays"/>.</summary>
    internal bool Issue(GameState game, Command c, Claims used)
    {
        if (!Room || !Valid(game, c))
        {
            return false;
        }

        ai.Recorder?.IssueTrace?.Add((c, OrderResult.Ok));
        if (ai.Recorder is { TroopMoveLog: { } moves } recorder && c.Type == CommandType.Move) // measurement only: own troop moves by step
        {
            foreach ((GameObject? t, GroupMode _) in c.Targets)
            {
                if (Family.IsTroop(t.Type) && Missions.Location(t) is StarSystem from)
                {
                    moves.Add(new(game.Day, t.Ref, from.Ref, recorder.Step));
                }
            }
        }

        ai.Append(c);
        Issued++;
        foreach ((GameObject? t, GroupMode _) in c.Targets)
        {
            used.Claim(t);
        }

        foreach (GameObject d in c.Decoys)
        {
            used.Claim(d);
        }

        return true;
    }

    /// <summary>A move order of one object to a container.</summary>
    internal static Command Move(Owner side, GameObject o, GameObject to) => new(CommandType.Move, side) { Targets = [(o, GroupMode.Object)], ArgRef = to };

    /// <summary>Refusals whose wait is over are dropped at the start of a decision.</summary>
    internal void PruneRefusals(GameState game)
    {
        foreach ((CommandType Type, uint Target, uint Arg, uint Field) key in _refused.Where(e => e.Value <= game.Day).Select(e => e.Key).ToList())
        {
            _refused.Remove(key);
        }
    }

    /// <summary>Writes the refusal memory: "refused" [type, target, argument, first day again, field] (always written).</summary>
    internal void Save(JsonObject j)
    {
        var refused = new JsonArray();
        foreach (((CommandType type, uint target, uint arg, uint field), int day) in _refused)
        {
            refused.Add(new JsonArray((int)type, target, arg, day, field));
        }

        j["refused"] = refused;
    }

    /// <summary>Restores <see cref="Save"/>.</summary>
    internal void Load(JsonObject j)
    {
        foreach (JsonNode? e in j["refused"]!.AsArray())
        {
            _refused[((CommandType)(int)e![0]!, (uint)e[1]!, (uint)e[2]!, e.AsArray().Count > 4 ? (uint)e[4]! : 0)] = (int)e[3]!;
        }
    }
}
