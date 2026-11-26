using OpenSWR.Data.Dat;

namespace OpenSWR.Sim;

/// <summary>Fleet rules part: system hooks, Battle evaluation and placeholder fleets.</summary>
public static partial class Fleets
{
    // System hooks, Battle / Blockade.

    /// <summary>
    /// System content hook: for troops control, Garrisoned, surplus and (a Usable troop) its WithdrawPercent copy in
    /// that order (others: Garrisoned); a fighter reported Usable directly here sets BattleReady; for fleets, the
    /// placeholder upkeep, BattleReady, the fleet Blockade flags and the system flag pulse (post the pulse, priority
    /// 1024). ObservedBy; the BattleWithdrew step; facilities: the Mine / Refinery modifier copy and manager balancing.
    /// Inferred: a UsableChanged notification of a Usable fleet / fighter into the system also sets BattleReady.
    /// </summary>
    internal static void SystemContentUsableChanged(GameState game, StarSystem s, GameObject o)
    {
        if (Family.IsFacility(o.Type) && s.Destroyed && s.Populated)
        {
            // Destroyed to Populated := 0.
            s.Populated = false;
            // Populated hook pulses the system flag, not gated.
            PulseBattle(game, s);
        }
        if (Family.IsTroop(o.Type))
        {
            Systems.StoreControl(game, s, Systems.Control(game, s));
        }

        Economy.UpdateGarrison(game, s);
        if (Family.IsTroop(o.Type))
        {
            Systems.UpdateSurplus(game, s);
            if (o.Usable)
            {
                o.WithdrawPercent = s.WithdrawPercent;
            }
        }
        if (o is Facility f)
        {
            // A Mine / Refinery turning Usable takes the system's ProductionModifier.
            if (f.IsMineOrRefinery && f.Usable && f.Modifier != s.ProductionModifier)
            {
                f.Modifier = s.ProductionModifier;
                Economy.RecomputeCycle(game, f);
            }
            // Either direction: a shipyard first writes CombatUnitFastRepair, then the balancing of
            // the matching manager. Balancing runs on a change to a member's Usable state.
            if (Family.Of(f.Type) == Families.Shipyard)
            {
                Repair.SetCombatUnitFastRepair(game, s, Repair.ShipyardActive(s));
            }

            if (Family.Of(f.Type) is >= Families.Shipyard and < Families.ManufacturingEnd
                && s.Managers.FirstOrDefault(m => m?.Kind == Economy.KindOf(f)) is { } manager)
            {
                Economy.Balance(game, manager);
            }
        }
        bool reported = o.Usable && o.Container == s;
        if (Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters && reported)
        {
            s.BattleReady = o.Owner;
        }
        // A fleet / fighter turning un-Usable while Enroute and Existing in a BattlePending system,
        // owner != the BattleWon record: the first such owner (side 1 / 2) becomes BattleWithdrew. A departure reaches
        // it through the UsableChanged notification
        // on the parent captured at post time, i.e. the departure system. Its place in the hook order is Inferred.
        if ((o is Fleet || Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters) && !o.Usable
            && s.BattlePending && o.Enroute && o.Existing
            && o.Owner != s.BattleWon && s.BattleWithdrew == Owner.None && o.Owner is Owner.Alliance or Owner.Empire)
        {
            s.BattleWithdrew = o.Owner;
        }
        // Fighter branch [28, 32) (this hook = the direct parent captured at post time): system flag pulse, not gated.
        if (Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters)
        {
            PulseBattle(game, s);
        }

        if (o is not Fleet)
        {
            return;
        }

        Knowledge.RecomputeSystem(game, s);
        Upkeep(game, s);
        if (reported)
        {
            s.BattleReady = o.Owner;
        }

        Combat.SetFleetBlockade(s, s.Blockade);
        PulseBattle(game, s);
    }

    /// <summary>System flag pulse (a hook): post the pulse (priority 1024) to Battle/Blockade evaluation.</summary>
    internal static void PulseBattle(GameState game, StarSystem s) => Objects.Notify(game, g => EvaluateBattle(g, s),
        Objects.SystemPulsePriority);

    /// <summary>
    /// Pulse handler: p_s = side s has a Usable fleet or Usable fighter directly in the system; BattlePending := p_1
    /// and p_2; Blockade := not BattlePending and (Populated or owner != 3) and a Usable fleet with owner != the
    /// system's owner; both through their hooks (<see cref="Combat.SetBattlePending"/>,
    /// <see cref="Combat.SetBlockade"/>). One system flag (Inferred) is not kept.
    /// </summary>
    static void EvaluateBattle(GameState game, StarSystem s)
    {
        bool Present(Owner side) => s.Contents.Any(x => x.Owner == side && x.Usable
            && (x is Fleet || Family.Of(x.Type) is >= Families.Fighter and < Families.Headquarters));
        Combat.SetBattlePending(game, s, Present(Owner.Alliance) && Present(Owner.Empire));
        Combat.SetBlockade(game, s, !s.BattlePending && (s.Populated || s.Owner != Owner.Neutral)
            && s.Contents.OfType<Fleet>().Any(f => f.Usable && f.Owner != s.Owner));
    }

    // Placeholder fleets.

    /// <summary>
    /// Placeholder upkeep of a system (reserve, then new-fleet), each for sides 1 then 2, any system owner.
    /// Over the system's fleets in key order: a reserve keeps its flag unless Destroyed; a new-fleet placeholder keeps
    /// it only while empty and not Destroyed; a side without one gets a new placeholder (one counter id). No RNG.
    /// </summary>
    internal static void Upkeep(GameState game, StarSystem s)
    {
        Pass(reserve: true, f => !f.Destroyed);
        Pass(reserve: false, f => !f.Destroyed && f.Contents.Count == 0);

        // One pass over the reserve placeholders, or over the new-fleet ones.
        void Pass(bool reserve, Func<Fleet, bool> keeps)
        {
            var sides = new HashSet<Owner>();
            foreach (Fleet? f in s.Contents.OfType<Fleet>().Where(f => reserve ? f.Reserve : f.NewFleet).ToList())
            {
                if (keeps(f))
                {
                    sides.Add(f.Owner);
                }
                else if (reserve)
                {
                    f.Reserve = false;
                }
                else
                {
                    f.NewFleet = false;
                }
            }

            foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
            {
                if (!sides.Contains(side))
                {
                    Fleet created = Objects.Create(game, new Fleet(FleetType, Owner.Neutral, game.NextId()), side, s,
                        created: false, completed: false);
                    if (reserve)
                    {
                        created.Reserve = true;
                    }
                    else
                    {
                        created.NewFleet = true;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Fleet state when a capital ship enters or leaves: with a capital ship of its owner (Existing) the fleet
    /// becomes real (the Real flag, Created, Completed); without one a real fleet is destroyed
    /// (DestroyedReason.Scrapped).
    /// </summary>
    internal static void ShipsChanged(GameState game, Fleet f)
    {
        if (f.Contents.Any(x => Family.IsCapitalShip(x.Type) && x.Owner == f.Owner && x.Existing))
        {
            f.Real = true;
            Objects.SetCreated(game, f);
            Objects.SetCompleted(game, f);
        }
        else if (f.Real)
        {
            Objects.Destroy(game, f, DestroyedReason.Scrapped);
        }
    }
}
