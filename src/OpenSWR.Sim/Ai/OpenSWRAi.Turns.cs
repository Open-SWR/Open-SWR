using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{

    protected override void Start(GameState game) { }

    internal override void DayDue() => Issued = 0;

    internal override void Think(GameState game)
    {
        if (game.Day == Decided || game.GameOver)
        {
            return;
        }

        Decided = game.Day;
        var c = new DecisionContext(game);
        string? part = null;
        foreach (IAiStep step in _steps)
        {
            // a part is announced once, by the first step in it
            if (step.Part != part)
            {
                part = step.Part;
                Recorder?.Part(part);
            }
            if (step.ShouldRun(c))
            {
                step.Run(c);
            }
        }
        Recorder?.Part(null);
    }

    /// <summary>The lowest win chance at which a troop-free fleet fights a fighters-only defence.</summary>
    public const double FighterFightWin = 0.25;

    /// <summary>
    /// Fight (0.0 = never withdraw) when the own known strength is at least the enemy's, or (Empire side, before the late game) when a
    /// troop-free fleet against fighters only wins with at least <see cref="FighterFightWin"/>; else withdraw at once.
    /// </summary>
    internal override double BattleFloat(GameState game, StarSystem s)
    {
        var k = new Known(game, Side);
        int own = k.Strength(s, Side);
        if (own > 0 || s.Owner == Side)
        {
            Chat.Battle = (game, s); // taking part: the result is read when the battle is done
        }
        // the fighter rule: the Empire side only, before the late game
        bool fighterRule = IsEmpire && !Queries.LateGame(game);
        if (!fighterRule)
        {
            return own >= k.Strength(s, Enemy) ? 0.0 : 10000.0;
        }

        if (own >= k.Strength(s, Enemy))
        {
            return 0.0; // the strength test first, then the fighter rule below
        }

        SpacePrediction p = Predictor.PredictSpace(game, k, s, s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable), k.Fleets(s, Enemy));
        // a fleet with no troops aboard stays against fighters only (no capital ship known) from a win chance of 0.25, trading ships for squadrons
        bool fightFighters = fighterRule && p.Win >= FighterFightWin
            && Queries.TroopsAboard(s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable)) == 0
            && !k.Fleets(s, Enemy).Any(f => k.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type)));
        return fightFighters ? 0.0 : 10000.0;
    }

    /// <summary>A battle the side took part in has run (forwards to <see cref="ChatLines.BattleDone"/>).</summary>
    internal override void BattleDone() => Chat.BattleDone();

    // ---- chat lines (not a game rule: no command, no draw) ----
}
