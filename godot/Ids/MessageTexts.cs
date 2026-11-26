/// <summary>
/// TEXTSTRA.DLL message templates by name (ids in MessageTemplates); the arguments fill the placeholders in order.
/// </summary>
public static class MessageTexts
{
    /// <summary>Formats the battle result title message from its arguments.</summary>
    public static string BattleResultTitle(params object[] args) => Assets.Message(MessageTemplates.BattleResultTitle,
        args);
    /// <summary>Formats the fleet victorious message from its arguments.</summary>
    public static string FleetVictorious(params object[] args) => Assets.Message(MessageTemplates.FleetVictorious,
        args);
    /// <summary>Formats the fleet defeated message from its arguments.</summary>
    public static string FleetDefeated(params object[] args) => Assets.Message(MessageTemplates.FleetDefeated, args);
    /// <summary>Formats the battle indecisive message from its arguments.</summary>
    public static string BattleIndecisive(params object[] args) => Assets.Message(MessageTemplates.BattleIndecisive,
        args);
    /// <summary>Formats the fleet destroyed message from its arguments.</summary>
    public static string FleetDestroyed(params object[] args) => Assets.Message(MessageTemplates.FleetDestroyed, args);
    /// <summary>Formats the fleet withdrawn message from its arguments.</summary>
    public static string FleetWithdrawn(params object[] args) => Assets.Message(MessageTemplates.FleetWithdrawn, args);
    /// <summary>Formats the fleet withdrawn to message from its arguments.</summary>
    public static string FleetWithdrawnTo(params object[] args) => Assets.Message(MessageTemplates.FleetWithdrawnTo,
        args);
    /// <summary>Formats the no victor message from its arguments.</summary>
    public static string NoVictor(params object[] args) => Assets.Message(MessageTemplates.NoVictor, args);
    /// <summary>Formats the all ships destroyed message from its arguments.</summary>
    public static string AllShipsDestroyed(params object[] args) => Assets.Message(MessageTemplates.AllShipsDestroyed,
        args);
    /// <summary>Formats the defeated fleet destroyed message from its arguments.</summary>
    public static string DefeatedFleetDestroyed(params object[] args)
        => Assets.Message(MessageTemplates.DefeatedFleetDestroyed, args);
    /// <summary>Formats the defeated fleet withdrawn to message from its arguments.</summary>
    public static string DefeatedFleetWithdrawnTo(params object[] args)
        => Assets.Message(MessageTemplates.DefeatedFleetWithdrawnTo, args);
    /// <summary>Formats the victorious blockade message from its arguments.</summary>
    public static string VictoriousBlockade(params object[] args)
        => Assets.Message(MessageTemplates.VictoriousBlockade, args);
    /// <summary>Formats the go to buttons message from its arguments.</summary>
    public static string GoToButtons(params object[] args) => Assets.Message(MessageTemplates.GoToButtons, args);
    /// <summary>Formats the battle start title message from its arguments.</summary>
    public static string BattleStartTitle(params object[] args) => Assets.Message(MessageTemplates.BattleStartTitle,
        args);
    /// <summary>Formats the fleet threatening message from its arguments.</summary>
    public static string FleetThreatening(params object[] args) => Assets.Message(MessageTemplates.FleetThreatening,
        args);
    /// <summary>Formats the break blockade of message from its arguments.</summary>
    public static string BreakBlockadeOf(params object[] args) => Assets.Message(MessageTemplates.BreakBlockadeOf,
        args);
    /// <summary>Formats the fleet entered system message from its arguments.</summary>
    public static string FleetEnteredSystem(params object[] args)
        => Assets.Message(MessageTemplates.FleetEnteredSystem, args);
    /// <summary>Formats the break blockade at message from its arguments.</summary>
    public static string BreakBlockadeAt(params object[] args) => Assets.Message(MessageTemplates.BreakBlockadeAt,
        args);
    /// <summary>Formats the forces about to engage message from its arguments.</summary>
    public static string ForcesAboutToEngage(params object[] args)
        => Assets.Message(MessageTemplates.ForcesAboutToEngage, args);
    /// <summary>Formats the confirm abort mission message from its arguments.</summary>
    public static string ConfirmAbortMission(params object[] args)
        => Assets.Message(MessageTemplates.ConfirmAbortMission, args);
    /// <summary>Formats the confirm stop construction message from its arguments.</summary>
    public static string ConfirmStopConstruction(params object[] args)
        => Assets.Message(MessageTemplates.ConfirmStopConstruction, args);
    /// <summary>Formats the confirm target line message from its arguments.</summary>
    public static string ConfirmTargetLine(params object[] args) => Assets.Message(MessageTemplates.ConfirmTargetLine,
        args);
    /// <summary>Formats the confirm manager line message from its arguments.</summary>
    public static string ConfirmManagerLine(params object[] args)
        => Assets.Message(MessageTemplates.ConfirmManagerLine, args);
}
