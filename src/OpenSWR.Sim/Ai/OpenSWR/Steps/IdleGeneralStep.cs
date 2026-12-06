using System.Text.Json.Nodes;
using V7 = OpenSWR.Sim.Ai.OpenSWRController.V7;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Idle generals (Empire side): a defending troop's duel subtracts the system general's leadership, and a general in
/// the system also raises the foil chance against enemy missions there. After the missions are assigned, each own
/// minor character left idle directly in an own system without a general becomes its general. Such a general stays
/// free for missions: a mission team may hold a general.
/// </summary>
internal sealed class IdleGeneralStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>The characters made system generals by this step (saved as "idleGenerals").</summary>
    readonly SortedSet<uint> _idleGenerals = [];

    /// <inheritdoc/>
    public string Part => "missions";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context) => ai.IsEmpire;

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        PostIdleGenerals(context.Game, context.Used);
    }

    /// <summary>
    /// A system general made by this step (Empire side) or posted by the defence generals, still free for missions.
    /// </summary>
    internal bool IdleGeneral(Character character) =>
        (ai.IsEmpire || ai.On(V7.DefenceGeneral)) && character.CommandKind == CommandKind.General && _idleGenerals.Contains(character.Ref);

    /// <summary>
    /// After the missions: each own system without a general gets the idle minor character there with the best
    /// leadership.
    /// </summary>
    void PostIdleGenerals(GameState game, Claims used)
    {
        Prune(game);
        IEnumerable<Character> idle = game.Characters.Where(c => c.CommandKind == CommandKind.None
            && ai.Queries.Free(c, used)
            && c.Definition.CanBeGeneral != 0 && Family.Of(c.Type) >= Families.MinorCharacter
            && c.Container is StarSystem at && at.Owner == ai.Side
            && Combat.Commander(null, at, CommandKind.General) is null
            // Only in systems that hold enemy prisoners (rescue teams meet the general's foil there).
            && at.Contents.OfType<Character>().Any(p => p.Captured && p.Owner == ai.Side));
        foreach (IGrouping<StarSystem, Character>? group in idle.GroupBy(c => (StarSystem)c.Container!)
            .OrderBy(g => g.Key.Key))
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            Character best = group.OrderByDescending(c => Missions.Enhanced(game, c, SkillIndex.Leadership))
                .ThenBy(c => c.Key).First();
            if (ai.Desk.Issue(
                game,
                new Command(CommandType.MakeGeneral, ai.Side) { Targets = [(best, GroupMode.Object)] },
                used))
            {
                _idleGenerals.Add(best.Ref);
            }
        }
    }

    /// <summary>Forgets the characters that are no longer existing system generals.</summary>
    internal void Prune(GameState game) =>
        _idleGenerals.RemoveWhere(r => game.Characters.FirstOrDefault(c => c.Ref == r)
            is not { Existing: true, CommandKind: CommandKind.General });

    /// <summary>A system general posted by the defence generals, free for missions like this step's own.</summary>
    internal void Adopt(Character general) => _idleGenerals.Add(general.Ref);

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (_idleGenerals.Count > 0)
        {
            json["idleGenerals"] = new JsonArray([.. _idleGenerals.Select(r => (JsonNode)r)]);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        if (json["idleGenerals"] is JsonArray generals)
        {
            foreach (JsonNode? entry in generals)
            {
                _idleGenerals.Add((uint)entry!);
            }
        }
    }
}
