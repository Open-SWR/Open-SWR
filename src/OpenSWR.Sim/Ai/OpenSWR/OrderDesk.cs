using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The order desk of one OpenSWR controller: every command goes through it. It validates, remembers refusals for
/// <see cref="RefusalDays"/>, counts the day's commands against
/// <see cref="Budget"/> and appends the command to the controller's outbox.
/// </summary>
internal sealed class OrderDesk(OpenSWRController ai)
{
    /// <summary>Counted commands per day.</summary>
    public const int Budget = 10;

    /// <summary>Days a refused command (type, first target, argument) is not issued again.</summary>
    public const int RefusalDays = 5;

    /// <summary>Counted commands of the current day.</summary>
    public int Issued { get; set; }

    /// <summary>
    /// Refusal memory, keyed by (type, first target ref, argument ref, first field = the product), giving the first day
    /// it may be issued again.
    /// </summary>
    readonly SortedDictionary<(CommandType Type, uint Target, uint Arg, uint Field), int> _refused = [];

    /// <summary>
    /// Base of the last key slot for a command with several targets: the target count is added to it, so the key stays
    /// apart from every product and mission type.
    /// </summary>
    const uint SeveralTargetsKey = 2147483648u;

    /// <summary>Remembered refusals.</summary>
    public int Refusals => _refused.Count;

    /// <summary>The field of a CreateMission command that holds the mission type.</summary>
    const int MissionTypeField = 2;

    /// <summary>
    /// Refusal key: type, first target, argument, and in the last slot the product (production) or the mission type
    /// (CreateMission command); a command with several targets keeps its own key (<see cref="SeveralTargetsKey"/> plus the target
    /// count in that slot), apart from the lead target's single command.
    /// </summary>
    internal static (CommandType, uint, uint, uint) KeyOf(Command command) => (
        command.Type,
        command.Targets.Count > 0 ? command.Targets[0].Target.Ref : 0,
        command.ArgRef?.Ref ?? 0,
        command.Targets.Count > 1 ? SeveralTargetsKey + (uint)command.Targets.Count
            : command.Type == CommandType.CreateMission ? command.Fields[MissionTypeField]
            : command.Fields.FirstOrDefault());

    /// <summary>Remembered as refused (tests).</summary>
    internal bool Refused(Command command) => _refused.ContainsKey(KeyOf(command));

    /// <summary>
    /// Validation only, with the refusal remembered as by <see cref="Issue"/>; nothing goes to the outbox.
    /// </summary>
    internal bool Valid(GameState game, Command command)
    {
        (CommandType, uint, uint, uint) key = KeyOf(command);
        if (_refused.ContainsKey(key))
        {
            return false;
        }

        OrderResult result = Orders.Validate(game, command);
        if (result.Success)
        {
            return true;
        }

        // Refusals here; an issued command is traced by Issue.
        ai.Recorder?.IssueTrace?.Add((command, result));
        _refused[key] = game.Day + RefusalDays;
        return false;
    }

    /// <summary>Budget left this day.</summary>
    internal bool Room => Issued < Budget;

    /// <summary>Validate, then the outbox (counted); a refusal is remembered for <see cref="RefusalDays"/>.</summary>
    internal bool Issue(GameState game, Command command, Claims used)
    {
        if (!Room || !Valid(game, command))
        {
            return false;
        }

        ai.Recorder?.IssueTrace?.Add((command, OrderResult.Ok));
        // Measurement only: own troop moves by step.
        if (ai.Recorder is { TroopMoveLog: { } moves } recorder && command.Type == CommandType.Move)
        {
            foreach ((GameObject? target, GroupMode _) in command.Targets)
            {
                if (Family.IsTroop(target.Type) && Missions.Location(target) is StarSystem from)
                {
                    moves.Add(new(game.Day, target.Ref, from.Ref, recorder.Step));
                }
            }
        }

        ai.Append(command);
        Issued++;
        foreach ((GameObject? target, GroupMode _) in command.Targets)
        {
            used.Claim(target);
        }

        foreach (GameObject decoy in command.Decoys)
        {
            used.Claim(decoy);
        }

        return true;
    }

    /// <summary>A move order of one object to a container.</summary>
    internal static Command Move(Owner side, GameObject unit, GameObject to) =>
        new(CommandType.Move, side) { Targets = [(unit, GroupMode.Object)], ArgRef = to };

    /// <summary>A mission order of a team, with its decoys, at a target.</summary>
    internal static Command CreateMission(
        Owner side,
        IEnumerable<GameObject> team,
        GameObject target,
        uint missionType,
        IEnumerable<GameObject>? decoys = null) =>
        new(CommandType.CreateMission, side)
        {
            Targets = [.. team.Select(a => (a, GroupMode.Object))],
            ArgRef = target,
            Fields = [0, 0, missionType],
            Decoys = [.. decoys ?? []],
        };

    /// <summary>Refusals whose wait is over are dropped at the start of a decision.</summary>
    internal void PruneRefusals(GameState game)
    {
        foreach ((CommandType Type, uint Target, uint Arg, uint Field) key in _refused
            .Where(e => e.Value <= game.Day).Select(e => e.Key).ToList())
        {
            _refused.Remove(key);
        }
    }

    /// <summary>
    /// Writes the refusal memory: "refused" [type name, target, argument, first day again, field] (always
    /// written).
    /// </summary>
    internal void Save(JsonObject json)
    {
        var refused = new JsonArray();
        foreach (((CommandType type, uint target, uint arg, uint field), int day) in _refused)
        {
            refused.Add(new JsonArray(type.ToString(), target, arg, day, field));
        }

        json["refused"] = refused;
    }

    /// <summary>Restores <see cref="Save"/>.</summary>
    internal void Load(JsonObject json)
    {
        foreach (JsonNode? entry in json["refused"]!.AsArray())
        {
            string name = (string)entry![0]!;
            // Saved by name only, so a number is refused instead of misread.
            if (!Enum.GetNames<CommandType>().Contains(name))
            {
                throw new InvalidDataException($"Unknown command type {name} in the refusal memory.");
            }

            _refused[(Enum.Parse<CommandType>(name), (uint)entry[1]!, (uint)entry[2]!, (uint)entry[4]!)] = (int)entry[3]!;
        }
    }
}
