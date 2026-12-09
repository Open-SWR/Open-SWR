namespace OpenSWR.Sim;

/// <summary>
/// The original's command type numbers (install ids): the object menu's row ids in the UI RCDATA menus. One number per
/// <see cref="CommandType"/>; code uses the names.
/// </summary>
public static class CommandIds
{
    static readonly Dictionary<CommandType, int> Ids = new()
    {
        [CommandType.TickToken] = 1,
        [CommandType.Encyclopedia] = 256,
        [CommandType.Status] = 259,
        [CommandType.Scrap] = 512,
        [CommandType.Move] = 513,
        [CommandType.MoveVariant] = 514,
        [CommandType.Rename] = 515,
        [CommandType.MoveObject] = 516,
        [CommandType.AcknowledgeDestroyed] = 517,
        [CommandType.ProduceFacility] = 528,
        [CommandType.ProduceShip] = 529,
        [CommandType.ProduceTroop] = 530,
        [CommandType.CancelProduction] = 531,
        [CommandType.SetProductionTarget] = 532,
        [CommandType.SetProductName] = 533,
        [CommandType.SetReserved] = 534,
        [CommandType.Bombard] = 544,
        [CommandType.BombardVariant1] = 545,
        [CommandType.BombardVariant2] = 546,
        [CommandType.BombardDestroy] = 547,
        [CommandType.Assault] = 564,
        [CommandType.CreateMission] = 576,
        [CommandType.CreateMoveMission] = 577,
        [CommandType.CharacterOrder] = 578,
        [CommandType.MissionOrder] = 592,
        [CommandType.ClearCommand] = 608,
        [CommandType.MakeCommander] = 609,
        [CommandType.MakeAdmiral] = 610,
        [CommandType.MakeGeneral] = 611,
        [CommandType.CharacterManagerOrder] = 616,
        [CommandType.CreateFleet] = 624,
        [CommandType.GameSpeed] = 640,
        [CommandType.DestroyedParentPlacement] = 1008,
    };

    static readonly Dictionary<int, CommandType> Types = Ids.ToDictionary(p => p.Value, p => p.Key);

    /// <summary>The install number (menu row id) of a command type.</summary>
    public static int Of(CommandType type) => Ids[type];

    /// <summary>The command type of an install number (menu row id); null for a number that is no command.</summary>
    public static CommandType? TypeOf(int id) => Types.TryGetValue(id, out CommandType type) ? type : null;
}
