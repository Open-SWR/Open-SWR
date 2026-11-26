using System.Collections.Immutable;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

public sealed partial class OpenSWRController
{
    /// <summary>Nothing to set up at the game start.</summary>
    protected override void Start(GameState game) { }

    /// <summary>A new day: the command budget starts again.</summary>
    internal override void DayDue() => Issued = 0;

    /// <summary>
    /// One decision a day: runs the steps in their fixed order, announcing each part to the recorder.
    /// </summary>
    internal override void Think(GameState game)
    {
        if (game.Day == Decided || game.GameOver)
        {
            return;
        }

        Decided = game.Day;
        var context = new DecisionContext(game);
        string? part = null;
        foreach (IAiStep step in _steps)
        {
            // A part is announced once, by the first step in it.
            if (step.Part != part)
            {
                part = step.Part;
                Recorder?.Part(part);
            }
            if (step.ShouldRun(context))
            {
                step.Run(context);
            }
        }
        Recorder?.Part(null);
    }

    /// <summary>The lowest win chance at which a troop-free fleet fights a fighters-only defence.</summary>
    public const double FighterFightWin = 0.25;

    /// <summary>
    /// Fight (0.0 = never withdraw) when the own known strength is at least the enemy's, or (Empire side, before the
    /// late game) when a
    /// troop-free fleet against fighters only wins with at least <see cref="FighterFightWin"/>; else withdraw at once.
    /// </summary>
    internal override double BattleFloat(GameState game, StarSystem s)
    {
        var known = new Known(game, Side);
        int own = known.Strength(s, Side);
        if (own > 0 || s.Owner == Side)
        {
            // Taking part: the result is read when the battle is done.
            Chat.Battle = (game, s);
        }
        // The fighter rule: the Empire side only, before the late game.
        bool fighterRule = IsEmpire && !Queries.LateGame(game);
        if (!fighterRule)
        {
            return own >= known.Strength(s, Enemy) ? 0.0 : 10000.0;
        }

        if (own >= known.Strength(s, Enemy))
        {
            // The strength test first, then the fighter rule below.
            return 0.0;
        }

        SpacePrediction prediction = Predictor.PredictSpace(
            game, known, s, s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable), known.Fleets(s, Enemy));
        // A fleet with no troops aboard stays against fighters only (no capital ship known) from a win chance of 0.25,
        // trading
        // ships for squadrons.
        bool fightFighters = fighterRule && prediction.Win >= FighterFightWin
            && Queries.TroopsAboard(s.Contents.OfType<Fleet>().Where(f => f.Owner == Side && f.Usable)) == 0
            && !known.Fleets(s, Enemy).Any(f => known.Contents(f).Any(v => Family.IsCapitalShip(v.Object.Type)));
        return fightFighters ? 0.0 : 10000.0;
    }

    /// <summary>A battle the side took part in has run (forwards to <see cref="ChatLines.BattleDone"/>).</summary>
    internal override void BattleDone() => Chat.BattleDone();

    // Chat lines (not a game rule: no command, no draw).
}
