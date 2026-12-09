using System.Text.Json.Nodes;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The chat lines of one OpenSWR controller to a human opponent (not a game rule: no command, no draw): owner changes,
/// arrivals at a launch target and battle results, with their saved state.
/// </summary>
internal sealed class ChatLines(OpenSWRController ai)
{
    /// <summary>
    /// Days between two chat lines to a human opponent (<see cref="OpenSWRTaunts"/>); an occasion inside the pause gets
    /// none.
    /// </summary>
    public const int TauntCooldownDays = 10;

    (GameState, StarSystem)? _battle;
    int? _lastTaunt;
    readonly int[] _taunts = new int[OpenSWRTaunts.Keys.Length];
    // Own systems at the last decision; null before the first.
    SortedSet<uint>? _owned;
    // Systems this side saw as the other side's at the last decision.
    SortedSet<uint> _enemyHeld = [];
    // The target of the last launch, until an own fleet is there (its chat line waits for the arrival).
    uint? _launchedAt;

    /// <summary>
    /// The battle this side takes part in, until its result is read by <see cref="BattleDone"/>; not saved.
    /// </summary>
    internal (GameState, StarSystem)? Battle { get => _battle; set => _battle = value; }

    /// <summary>The target of the last launch, until an own fleet is there.</summary>
    internal uint? LaunchedAt { get => _launchedAt; set => _launchedAt = value; }

    /// <summary>
    /// Systems taken from or lost to the other side since the last decision: a chat line, losses first. Lost = own
    /// before, now seen as the other side's (not destroyed); taken = own now, seen as the other side's before. Neutral
    /// changes say nothing. Not only chat: each loss is also marked as a counter-attack target for the attack step
    /// (and recorded for the assault measurement).
    /// </summary>
    internal void OwnerChanges(GameState game, Known? known = null)
    {
        var now = new SortedSet<uint>(ai.Queries.Own(game).Select(s => s.Ref));
        if (_owned is not null)
        {
            foreach (uint lostRef in _owned.Except(now))
            {
                if (game.Systems.First(s => s.Ref == lostRef) is var lost
                    && Knowledge.See(game, lost, ai.Side) is { Destroyed: false } view && view.Owner == ai.Enemy)
                {
                    // A counter-attack target.
                    ai.Attacks.MarkLost(lost, game.Day);
                    // Measurement (aimatch only).
                    ai.Sightings.RecordAssaultSeen(game, known, lost);
                    Taunt(game, OpenSWRTaunts.Occasion.SystemLost, lost);
                }
            }

            foreach (uint takenRef in now.Except(_owned).Where(_enemyHeld.Contains))
            {
                Taunt(game, OpenSWRTaunts.Occasion.SystemTaken, game.Systems.First(s => s.Ref == takenRef));
            }
        }
        _owned = now;
        _enemyHeld = [.. game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Destroyed: false } v && v.Owner == ai.Enemy)
            .Select(s => s.Ref)];
    }

    /// <summary>
    /// The attack's chat line once an own fleet has arrived at the launch target (not at the launch: the move is no
    /// news yet).
    /// </summary>
    internal void Arrivals(GameState game)
    {
        if (_launchedAt is not { } targetRef || game.Systems.First(s => s.Ref == targetRef) is not { } at)
        {
            return;
        }

        if (!ai.Queries.Fleets(game).Any(f => f.Container == at && !f.Enroute))
        {
            return;
        }

        _launchedAt = null;
        Taunt(game, OpenSWRTaunts.Occasion.AttackLaunched, at);
    }

    /// <summary>
    /// One chat line (category Chat; the system named, with go-to, only when the human side sees it, else "that
    /// system") when the other side is a human and the last line is at least
    /// <see cref="TauntCooldownDays"/> old. Each occasion's list is walked in turn from an offset of the game seed (the
    /// counter wraps, so a saved counter stays valid when the file's list changed length); an occasion without lines
    /// stays silent.
    /// </summary>
    void Taunt(GameState game, OpenSWRTaunts.Occasion occasion, StarSystem system)
    {
        if (ai.Taunts?.Lines(occasion) is not { Count: > 0 } lines)
        {
            return;
        }

        if (!game.Controllers.TryGetValue(ai.Enemy, out Controller? other) || other is not HumanController)
        {
            return;
        }

        if (_lastTaunt is { } last && game.Day - last < TauntCooldownDays)
        {
            return;
        }

        string line = lines[(int)((uint)(game.Settings.Seed + _taunts[(int)occasion]++) % (uint)lines.Count)];
        _lastTaunt = game.Day;
        bool seen = ScreenViews.Sees(system, ai.Enemy);
        Messages.Post(game, new GameMessage
        {
            Day = game.Day,
            Category = MessageCategory.Chat,
            Kind = 3,
            Text = line.Replace(
                "{system}",
                seen ? ai.Names?.Invoke(system.Definition.Common) ?? "that system" : "that system"),
            Subject = seen ? system.Ref : 0,
            New = true,
        });
    }

    /// <summary>A battle the side took part in has run: a chat line on a win or a loss.</summary>
    internal void BattleDone()
    {
        if (_battle is not var (game, system))
        {
            return;
        }

        _battle = null;
        // The real result, read only for a battle this side fought in: the participant learns it anyway (the battle
        // report).
        if (system.BattleWon == ai.Side)
        {
            Taunt(game, OpenSWRTaunts.Occasion.BattleWon, system);
        }
        else if (system.BattleWon == ai.Enemy)
        {
            Taunt(game, OpenSWRTaunts.Occasion.BattleLost, system);
        }
    }

    /// <summary>Writes "lastTaunt" (the controller writes it right after the refusals).</summary>
    internal void SaveLastTaunt(JsonObject json)
    {
        if (_lastTaunt is { } last)
        {
            json["lastTaunt"] = last;
        }
    }

    /// <summary>Writes "taunts", "owned", "enemyHeld" and "launchedAt", in that order.</summary>
    internal void Save(JsonObject json)
    {
        if (_taunts.Any(n => n != 0))
        {
            json["taunts"] = new JsonArray([.. _taunts.Select(n => (JsonNode)n)]);
        }

        if (_owned is not null)
        {
            json["owned"] = new JsonArray([.. _owned.Select(r => (JsonNode)r)]);
        }

        if (_enemyHeld.Count > 0)
        {
            json["enemyHeld"] = new JsonArray([.. _enemyHeld.Select(r => (JsonNode)r)]);
        }

        if (_launchedAt is { } launched)
        {
            json["launchedAt"] = launched;
        }
    }

    /// <summary>Restores <see cref="SaveLastTaunt"/>.</summary>
    internal void LoadLastTaunt(JsonObject json) => _lastTaunt = (int?)json["lastTaunt"];

    /// <summary>Restores <see cref="Save"/>.</summary>
    internal void Load(JsonObject json)
    {
        if (json["taunts"] is JsonArray taunts)
        {
            for (int i = 0; i < Math.Min(taunts.Count, _taunts.Length); i++)
            {
                _taunts[i] = (int)taunts[i]!;
            }
        }

        if (json["owned"] is JsonArray owned)
        {
            _owned = [.. owned.Select(r => (uint)r!)];
        }

        if (json["enemyHeld"] is JsonArray held)
        {
            _enemyHeld = [.. held.Select(r => (uint)r!)];
        }

        _launchedAt = (uint?)json["launchedAt"];
    }
}
