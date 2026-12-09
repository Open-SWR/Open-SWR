using System.Text.Json.Nodes;
using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Own fleets with bombardment in an enemy-held system bombard its garrison (military-only Bombard command: no support
/// cost unless its one extra shot hits a production facility) at most once every <see cref="BombardDays"/> per system.
/// Commands only, no draws.
/// Empire side, once the view shows the enemy HQ gone, before the landings; Alliance side with the Alliance bombard
/// step on, from the start.
/// </summary>
internal sealed class BombardStep(OpenSWRController ai) : IAiStep, IAiPersisted
{
    /// <summary>Days between two bombardments of one system.</summary>
    public const int BombardDays = 5;

    /// <summary>System ref, mapped to the day of the last bombardment issued there. Saved.</summary>
    readonly SortedDictionary<uint, int> _bombarded = [];

    /// <inheritdoc/>
    public string Part => "attack";

    /// <inheritdoc/>
    public bool ShouldRun(DecisionContext context)
    {
        bool empireHqDown = ai.IsEmpire && ai.Queries.HqDown(context.Game);
        return empireHqDown || ai.On(V7.AllianceBombard);
    }

    /// <inheritdoc/>
    public void Run(DecisionContext context)
    {
        context.Used.Current = "attack";
        Bombard(context.Game, context.K, context.Used);
    }

    /// <summary>
    /// Rule 1-3: per enemy-held system (view, key order) holding own Usable non-Enroute fleets with fleetBombard
    /// &gt; 0, unless its known enemy fleets are stronger than those fleets, the side's support there is at least 50 %
    /// (the bombarder loses support under the combat rules), the view shows no enemy troops or defence facilities, or
    /// it was bombarded less than <see cref="BombardDays"/> ago. The bombarding fleets stay used for this decision,
    /// except carriers whose troops already reach the attack troops: those may still land after the bombardment.
    /// </summary>
    internal void Bombard(GameState game, Known known, Claims used)
    {
        foreach (uint stale in _bombarded.Where(e => game.Day - e.Value >= BombardDays).Select(e => e.Key).ToList())
        {
            _bombarded.Remove(stale);
        }

        foreach (StarSystem? system in ai.Queries.EnemySystems(game)
            .Where(s => !_bombarded.ContainsKey(s.Ref)
                && Knowledge.See(game, s, ai.Side) is var v
                && (ai.Side == Owner.Alliance ? v.Support : 100 - v.Support) < 50)
            .OrderBy(s => s.Key))
        {
            var there = ai.Queries.Fleets(game)
                .Where(f => f.Container == system && f.Usable && !f.Enroute && !used.Contains(f)
                    && Combat.FleetBombard(game, f) > 0)
                .OrderBy(f => f.Key).ToList();
            if (there.Count == 0 || !ai.Queries.EnemyGarrisonSeen(known, system)
                || known.Fleets(system, ai.Enemy).Sum(f => known.Strength(f, ai.Enemy))
                    > there.Sum(f => known.Strength(f, ai.Side)))
            {
                continue;
            }

            if (!IssueBombard(game, system, there, used, CommandType.Bombard))
            {
                if (!ai.Desk.Room)
                {
                    return;
                }

                continue;
            }
            _bombarded[system.Ref] = game.Day;
            if (ai.Recorder is not null)
            {
                ai.Recorder.Bombards++;
            }

            if (ai.IsEmpire)
            {
                // Measurement.
                ai.Recorder?.TailBombardLog?.Add((game.Day, system.Ref));
            }

            var carrying = there.Where(ai.Queries.Carrying).ToList();
            if (carrying.Count > 0
                && ai.Queries.TroopsAboard(carrying) >= ai.Queries.AttackTroopsFor(known, system))
            {
                used.Release(carrying);
            }
        }
    }

    /// <summary>
    /// A bombardment order by these fleets: Bombard = troops, defence, HQ, one extra shot at a production facility;
    /// BombardVariant2 = those, production facilities and energy / raw materials. Only production / energy /
    /// raw-material hits cost support.
    /// </summary>
    internal bool IssueBombard(GameState game, StarSystem system, List<Fleet> fleets, Claims used, CommandType type) =>
        ai.Desk.Issue(
            game,
            new Command(type, ai.Side)
            {
                Targets = [.. fleets.Select(f => ((GameObject)f, GroupMode.Object))],
                ArgRef = system,
            },
            used);

    /// <inheritdoc/>
    public void Save(JsonObject json)
    {
        if (_bombarded.Count > 0)
        {
            json["bombarded"] =
                new JsonArray([.. _bombarded.Select(e => (JsonNode)new JsonArray((uint)e.Key, e.Value))]);
        }
    }

    /// <inheritdoc/>
    public void Load(GameState game, JsonObject json)
    {
        if (json["bombarded"] is JsonArray bombarded)
        {
            foreach (JsonNode? entry in bombarded)
            {
                _bombarded[(uint)entry![0]!] = (int)entry[1]!;
            }
        }
    }
}
