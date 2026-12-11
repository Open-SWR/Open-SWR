namespace OpenSWR.Sim.Ai;

/// <summary>Computer world model, part: the producer-facility turn and model constants.</summary>
public sealed partial class WorldModel
{
    /// <summary>
    /// Advance the producer-facility turn: no requests gives the turn := the next turn, the next turn moves on one slot
    /// (after the last the first); otherwise the turn stays when its own slot is requested, else moves on (wrapping) to
    /// the next requesting slot; that request is consumed.
    /// </summary>
    public void AdvanceTurn()
    {
        if (!TurnRequests.Contains(true))
        {
            Turn = NextTurn;
            NextTurn = (NextTurn + 1) % TurnSlots;
            return;
        }
        int t = Turn;
        while (!TurnRequests[t])
        {
            // The current slot is tested first.
            t = (t + 1) % TurnSlots;
        }

        Turn = t;
        TurnRequests[t] = false;
    }

    /// <summary>Adds 1 to the constant <paramref name="k"/>, then every system record is dirtied.</summary>
    public void RaiseConstant(ModelConstant k)
    {
        Constant(k)++;
        foreach (AiSystem r in Systems.Values)
        {
            DirtySystem(r);
        }
    }

    /// <summary>Coruscant's system record (first in record order), or null.</summary>
    public AiSystem? CoruscantRecord => Systems.Values.FirstOrDefault(r => r.System.Id == Refs.CoruscantIndex);

    /// <summary>The system record of a system object (null for anything else).</summary>
    public AiSystem? Record(GameObject? o) => o is StarSystem s ? Systems.GetValueOrDefault(s) : null;
}
