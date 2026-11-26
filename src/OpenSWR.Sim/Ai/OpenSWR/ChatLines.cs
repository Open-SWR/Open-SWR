using System.Text.Json.Nodes;
using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The chat lines of one OpenSWR controller to a human opponent (not a game rule: no command, no draw): owner changes, arrivals at a
/// launch target and battle results, with their saved state.
/// </summary>
internal sealed class ChatLines(OpenSWRController ai)
{
    (GameState, StarSystem)? _battle;
    int? _lastTaunt;
    readonly int[] _taunts = new int[OpenSWRTaunts.Keys.Length];
    SortedSet<uint>? _owned; // own systems at the last decision; null before the first
    SortedSet<uint> _enemyHeld = []; // systems this side saw as the other side's at the last decision
    uint? _launchedAt; // the target of the last launch, until an own fleet is there (its chat line waits for the arrival)

    /// <summary>The battle this side takes part in, until its result is read by <see cref="BattleDone"/>; not saved.</summary>
    internal (GameState, StarSystem)? Battle { get => _battle; set => _battle = value; }

    /// <summary>The target of the last launch, until an own fleet is there.</summary>
    internal uint? LaunchedAt { get => _launchedAt; set => _launchedAt = value; }

    /// <summary>
    /// Systems taken from or lost to the other side since the last decision: a chat line, losses first. Lost = own before, now
    /// seen as the other side's (not destroyed); taken = own now, seen as the other side's before. Neutral changes say nothing.
    /// </summary>
    internal void OwnerChanges(GameState game, Known? k = null)
    {
        var now = new SortedSet<uint>(ai.Queries.Own(game).Select(s => s.Ref));
        if (_owned is not null)
        {
            foreach (uint r in _owned.Except(now))
            {
                if (game.Systems.First(s => s.Ref == r) is var lost && Knowledge.See(game, lost, ai.Side) is { Destroyed: false } v && v.Owner == ai.Enemy)
                {
                    ai.Attacks.MarkLost(lost, game.Day); // a counter-attack target
                    ai.RecordAssaultSeen(game, k, lost); // measurement (aimatch only)
                    Taunt(game, OpenSWRTaunts.Occasion.SystemLost, lost);
                }
            }

            foreach (uint r in now.Except(_owned).Where(_enemyHeld.Contains))
            {
                Taunt(game, OpenSWRTaunts.Occasion.SystemTaken, game.Systems.First(s => s.Ref == r));
            }
        }
        _owned = now;
        _enemyHeld = [.. game.Systems.Where(s => Knowledge.See(game, s, ai.Side) is { Destroyed: false } v && v.Owner == ai.Enemy).Select(s => s.Ref)];
    }

    /// <summary>The attack's chat line once an own fleet has arrived at the launch target (not at the launch: the move is no news yet).</summary>
    internal void Arrivals(GameState game)
    {
        if (_launchedAt is not { } r || game.Systems.First(s => s.Ref == r) is not { } at)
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
    /// One chat line (category Chat; the system named, with go-to, only when the human side sees it, else "that system") when the
    /// other side is a human and the last line is at least
    /// <see cref="TauntCooldownDays"/> old. Each occasion's list is walked in turn from an offset of the game seed (the counter
    /// wraps, so a saved counter stays valid when the file's list changed length); an occasion without lines stays silent.
    /// </summary>
    void Taunt(GameState game, OpenSWRTaunts.Occasion occasion, StarSystem s)
    {
        if (ai.Taunts?.Lines(occasion) is not { Count: > 0 } lines)
        {
            return;
        }

        if (!game.Controllers.TryGetValue(ai.Enemy, out Controller? other) || other is not HumanController)
        {
            return;
        }

        if (_lastTaunt is { } last && game.Day - last < OpenSWRController.TauntCooldownDays)
        {
            return;
        }

        string line = lines[(int)((uint)(game.Settings.Seed + _taunts[(int)occasion]++) % (uint)lines.Count)];
        _lastTaunt = game.Day;
        bool seen = ScreenViews.Sees(s, ai.Enemy);
        Messages.Post(game, new GameMessage
        {
            Day = game.Day,
            Category = MessageCategory.Chat,
            Kind = 3,
            Text = line.Replace("{system}", seen ? ai.Names?.Invoke(s.Definition.Common) ?? "that system" : "that system"),
            Subject = seen ? s.Ref : 0,
            New = true,
        });
    }

    /// <summary>A battle the side took part in has run: a chat line on a win or a loss.</summary>
    internal void BattleDone()
    {
        if (_battle is not var (game, s))
        {
            return;
        }

        _battle = null;
        // the real result, read only for a battle this side fought in: the participant learns it anyway (the battle report)
        if (s.BattleWon == ai.Side)
        {
            Taunt(game, OpenSWRTaunts.Occasion.BattleWon, s);
        }
        else if (s.BattleWon == ai.Enemy)
        {
            Taunt(game, OpenSWRTaunts.Occasion.BattleLost, s);
        }
    }

    /// <summary>Writes "lastTaunt" (the controller writes it right after the refusals).</summary>
    internal void SaveLastTaunt(JsonObject j)
    {
        if (_lastTaunt is { } last)
        {
            j["lastTaunt"] = last;
        }
    }

    /// <summary>Writes "taunts", "owned", "enemyHeld" and "launchedAt", in that order.</summary>
    internal void Save(JsonObject j)
    {
        if (_taunts.Any(n => n != 0))
        {
            j["taunts"] = new JsonArray([.. _taunts.Select(n => (JsonNode)n)]);
        }

        if (_owned is not null)
        {
            j["owned"] = new JsonArray([.. _owned.Select(r => (JsonNode)r)]);
        }

        if (_enemyHeld.Count > 0)
        {
            j["enemyHeld"] = new JsonArray([.. _enemyHeld.Select(r => (JsonNode)r)]);
        }

        if (_launchedAt is { } launched)
        {
            j["launchedAt"] = launched;
        }
    }

    /// <summary>Restores <see cref="SaveLastTaunt"/> and <see cref="Save"/>.</summary>
    internal void Load(JsonObject j)
    {
        _lastTaunt = (int?)j["lastTaunt"];
        if (j["taunts"] is JsonArray taunts)
        {
            for (int i = 0; i < Math.Min(taunts.Count, _taunts.Length); i++)
            {
                _taunts[i] = (int)taunts[i]!;
            }
        }

        if (j["owned"] is JsonArray owned)
        {
            _owned = [.. owned.Select(r => (uint)r!)];
        }

        if (j["enemyHeld"] is JsonArray held)
        {
            _enemyHeld = [.. held.Select(r => (uint)r!)];
        }

        _launchedAt = (uint?)j["launchedAt"];
    }
}
