using OpenSWR.Sim.Ai;
using static OpenSWR.Sim.GameMath;

namespace OpenSWR.Sim;

/// <summary>Combat part: space battle flow and results.</summary>
public static partial class Combat
{
    // Space battle.

    /// <summary>
    /// BattlePending setter; hook on set (no ready test): BattleToHost := 1, BattleWon
    /// record, ControlKind BattleWon and BattleWithdrew := 0, post battle pending notification and set the game's
    /// BattleRequired flag (only once the game is ready: no notification exists before).
    /// battle pending notification is posted on clear too: manager F8 then regroups the system's autorouting / adrift
    /// agents.
    /// </summary>
    internal static void SetBattlePending(GameState game, StarSystem s, bool value)
    {
        if (s.BattlePending == value)
        {
            return;
        }

        s.BattlePending = value;
        if (!value)
        { Objects.Notify(game, g => Prisoners.Regroup(g, s)); return; }
        s.BattleToHost = true;
        (s.BattleWon, s.ControlBattleWon, s.BattleWithdrew) = (Owner.None, Owner.None, Owner.None);
        if (!game.Ready)
        {
            return;
        }

        Objects.Notify(game, g => g.BattleRequired = true);
    }

    /// <summary>
    /// Battle setter and hook (on change after the game-ready flag): on set the battle loss records :=
    /// 0; fleet Battle flags (set and clear); manager 250's battle hook and its notification and the side views have no
    /// sim effect.
    /// </summary>
    internal static void SetBattle(GameState game, StarSystem s, bool value)
    {
        if (s.Battle == value)
        {
            return;
        }

        s.Battle = value;
        // View copy (live views only); Inferred: posts the Battle view field on change as the Blockade view field.
        game.ViewMessage(ViewMessageType.Battle, s);
        if (!game.Ready)
        {
            return;
        }

        if (value)
        {
            Array.Clear(s.BattleLoss);
        }

        SetFleetBattle(s, value);
    }

    /// <summary>
    /// System content hook from the Existing notification handler with Existing 0: a Destroyed unit of families [16,
    /// 32) adds CombatValue minus a zero from a unit hook, to its owner's battle (DestroyedReason Battle), assault
    /// (DestroyedReason Assault) or bombardment (DestroyedReason Bombardment) loss record. Inferred: its position among
    /// the Existing notification handler's steps (no draws).
    /// </summary>
    internal static void RecordLoss(GameState game, StarSystem s, GameObject o)
    {
        if (!o.Destroyed || !In(o, Families.Troop, Families.Headquarters)
            || o.Owner is not (Owner.Alliance or Owner.Empire or Owner.Neutral))
        {
            return;
        }

        int[]? record = o.DestroyedReason switch
        {
            DestroyedReason.Battle => s.BattleLoss,
            DestroyedReason.Assault => s.AssaultLoss,
            DestroyedReason.Bombardment => s.BombardLoss,
            _ => null
        };
        if (record is not null)
        {
            record[(int)o.Owner - 1] += Sd(game, o, SdField.CombatValue);
        }
    }

    /// <summary>
    /// Host stage 13 with BattleRequired set: battle start walk over the systems with BattleToHost (registry order),
    /// clearing the flag of each one examined; the first that still has BattlePending: one command serial (battle
    /// header), Battle := 1 (<see cref="SetBattle"/>); the recorded result, else the automatic engine's (<see
    /// cref="BattleEngine"/>), applied; battle end and the stage-6 controller delivery; then the walk from the start.
    /// None left, BattleRequired := 0. A system still BattlePending afterwards is not hosted again until BattlePending
    /// falls and rises. Tactical: a controller answered "take command" (answer 2, no recorded result) gives host state
    /// 7: the <see cref="GameState.Tactical"/> battle is created and the host waits (clock paused, <see
    /// cref="GameState.HostedBattle"/> kept) until the front end has finished it (<see cref="TacticalBattle.Done"/>);
    /// state 22: its result applied with the automatic flag 0; a withdraw (ImmediateResult, Get Immediate Result) gives
    /// state 8: the automatic engine on the same system, rebuilt from the game objects as they are after the first
    /// application, applied; then the battle end.
    /// </summary>
    internal static void HostBattles(GameState game)
    {
        while ((game.HostedBattle ?? game.Systems.FirstOrDefault(x => x.BattleToHost)) is { } s)
        {
            if (game.Tactical is { } tactical)
            {
                // Host state 20: the front end runs the turns.
                if (!tactical.Done)
                {
                    return;
                }

                game.Tactical = null;
                game.HostedBattle = null;
                BattleResult commanded = tactical.Result();
                // State 22, automatic flag 0.
                bool withdraw = ApplyBattle(game, s, commanded);
                // Inferred: the first application's notifications run before the state-8 setup.
                game.Clock.Flush(game);
                // State 8 (the human's float: the 0.0 of take command).
                if (withdraw)
                {
                    ApplyBattle(game, s, BattleEngine.Run(game, s));
                }

                Finish(game, s, game.TacticalUnits ?? [], commanded);
                game.TacticalUnits = null;
                continue;
            }
            s.BattleToHost = false;
            if (!s.BattlePending)
            { game.HostedBattle = null; continue; }
            // Host states 5 / 6: wait while a controller has not answered; the clock stays paused.
            game.HostedBattle = s;
            if (!game.Controllers.Values.All(c => c.BattleAnswered(game, s)))
            {
                return;
            }

            BattleResult? recorded = game.BattleResults?.Invoke(s);
            List<GameObject> units = game.BattleTrace is null && game.DebugLog is null ? [] : Units(s);
            if (recorded is null && game.Controllers.Values.FirstOrDefault(c => c.BattleTactical) is { } human)
            {
                game.Clock.NextSerial();
                SetBattle(game, s, true);
                // Host state 7.
                game.Tactical = new TacticalBattle(game, s, human.Side);
                game.TacticalUnits = units;
                return;
            }
            game.HostedBattle = null;
            BattleResult result = recorded ?? BattleEngine.Run(game, s);
            game.Clock.NextSerial();
            SetBattle(game, s, true);
            // A recorded result of a commanded battle that ended in a withdraw is followed by the automatic engine, as
            // the live one is.
            if (ApplyBattle(game, s, result))
            {
                game.Clock.Flush(game);
                ApplyBattle(game, s, BattleEngine.Run(game, s));
            }
            Finish(game, s, units);
        }
        game.BattleRequired = false;
    }

    /// <summary>The applied battle's end: flush, battle end, controller delivery, the report.</summary>
    static void Finish(GameState game, StarSystem s, List<GameObject> units, BattleResult? commanded = null)
    {
        // The application's notifications run before the battle end (site Inferred).
        game.Clock.Flush(game);
        EndBattle(game, s);
        // The stage-6 delivery, after the battle end's flush.
        Ai.Controller.Deliver(game);
        foreach (Controller c in game.Controllers.Values)
        {
            c.BattleDone();
        }

        if (game.BattleTrace is { } trace)
        {
            trace.Add(new BattleReport(game.Day, s, s.BattleWon, [.. units.Select(u => u.Owner).Distinct()],
                units.Count(u => u.Destroyed && u.Owner == Owner.Alliance),
                    units.Count(u => u.Destroyed && u.Owner == Owner.Empire), units));
        }

        game.DebugLog?.Battle(s, commanded, units);
    }

    /// <summary>
    /// The battle's units for the report: ships, fighters, troops aboard and fighters / troops in the system (Usable,
    /// Alliance / Empire), over Existing fleets and Usable ships as the engine setup; units still in hyperspace
    /// (Enroute, so not Usable) are not participants.
    /// </summary>
    public static List<GameObject> Units(StarSystem s)
    {
        var list = new List<GameObject>();
        void Walk(GameObject o)
        {
            foreach (GameObject x in o.Contents)
            {
                if (In(x, Families.Troop, Families.Headquarters) && x.Usable
                    && x.Owner is Owner.Alliance or Owner.Empire)
                {
                    list.Add(x);
                }

                if (x is Fleet { Existing: true } || Family.IsCapitalShip(x.Type) && x.Usable)
                {
                    Walk(x);
                }
            }
        }
        Walk(s);
        return list;
    }

    /// <summary>
    /// Result application, no draw. 1. BattleWon from AllianceWon / EmpireWon (both gives opp(BattleReady)); undecided,
    /// not automatic and ImmediateResult gives withdraw, BattleWon not written (how the host uses withdraw is not
    /// verified); else undecided gives the same rule on AllianceWithdrew / EmpireWithdrew, and the BattleWon record :=
    /// w. 2. Fighter strength, walk A
    /// (Existing fleets gives Usable capital ships gives Usable fighters, then Usable fighters directly in the system):
    /// squadron damage to SquadSize - Left (DestroyedReason Battle). 3. Fighter placement, walk A: the carrier if it
    /// has the fighter's owner, else the system; set parent on a change. 4. Walk B per Existing fleet: capital ships
    /// [20, 24) (hyperdrive hits split, hull, the six CH counters), Death-Star class ships (hull, not Alive gives
    /// DestroyedReason Battle), then fighters over FighterCapacity aboard to the system. A unit without a record is an
    /// incomplete battle record (exception). Returns the withdraw flag (host state 8 follows).
    /// </summary>
    public static bool ApplyBattle(GameState game, StarSystem s, BattleResult r)
    {
        // 1. BattleWon.
        Owner Won(bool one, bool two) => one && !two ? Owner.Alliance : two && !one ? Owner.Empire
            : one && two ? Opp(s.BattleReady) : Owner.None;
        Owner w = Won(r.AllianceWon, r.EmpireWon);
        bool withdraw = w == Owner.None && !r.Auto && r.ImmediateResult;
        if (!withdraw)
        {
            if (w == Owner.None)
            {
                w = Won(r.AllianceWithdrew, r.EmpireWithdrew);
            }

            s.BattleWon = w;
        }
        T Record<T>(IReadOnlyDictionary<GameObject, T> map, GameObject unit) =>
            map.TryGetValue(unit, out T? v) ? v : throw new InvalidDataException($"battle record lacks {unit}");

        // Walk A: Existing fleets (any owner, key order) gives Usable capital ships gives Usable fighters; then Usable
        // fighters directly here.
        List<GameObject> WalkA() =>
            [.. s.Contents.OfType<Fleet>().Where(f => f.Existing)
                .SelectMany(f => f.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable))
                .SelectMany(x => x.Contents.Where(y => Fighter(y) && y.Usable)),
                    .. s.Contents.Where(y => Fighter(y) && y.Usable)];
        // 2. fighter strength.
        foreach (GameObject f in WalkA())
        {
            int d = Record(r.Fighters, f).Left - (SquadSize(game, f) - f.SquadSizeDamage);
            if (d > 0)
            {
                Repair.SetSquadSizeDamage(game, f, Math.Max(0, f.SquadSizeDamage - d));
            }
            else if (d < 0)
            {
                DamageSquadron(game, f, -d, DestroyedReason.Battle);
            }
        }
        // 3. fighter placement.
        foreach (GameObject f in WalkA())
        {
            GameObject parent = Record(r.Fighters, f).Carrier is { } c && c.Owner == f.Owner ? c : s;
            if (parent != f.Container)
            {
                Objects.SetParent(game, f, parent);
            }
        }
        // 4. ships, walk B.
        foreach (Fleet? fleet in s.Contents.OfType<Fleet>().Where(f => f.Existing).ToList())
        {
            foreach (GameObject? ship in fleet.Contents
                .Where(x => In(x, Families.CapitalShip, Families.DeathStar) && x.Usable)
                .ToList())
            {
                ApplyShip(game, ship, Record(r.Ships, ship));
            }

            foreach (GameObject? ds in fleet.Contents
                .Where(x => In(x, Families.DeathStar, Families.Fighter) && x.Usable)
                .ToList())
            {
                DeathStarResult rec = Record(r.DeathStars, ds);
                SetHull(game, ds, rec.Hull);
                if (!rec.Alive && ds.Existing)
                {
                    Objects.Destroy(game, ds, DestroyedReason.Battle);
                }
            }
            foreach (GameObject? ship in fleet.Contents.Where(x => Family.IsCapitalShip(x.Type) && x.Usable).ToList())
            {
                int e = ship.Contents.Count(x => Fighter(x) && x.Existing) - Sd(game, ship, SdField.FighterCapacity);
                if (e <= 0)
                {
                    continue;
                }

                foreach (GameObject? f in ship.Contents.Where(x => Fighter(x) && x.Usable).Take(e).ToList())
                {
                    Objects.SetParent(game, f, s);
                }
            }
        }
        return withdraw;
    }

    /// <summary>
    /// Hull from a record: d = r - (Hull - HullDamage); d &gt; 0 repair, d &lt; 0 damage with DestroyedReason Battle.
    /// </summary>
    static void SetHull(GameState game, GameObject ship, int remaining)
    {
        int d = remaining - (Hull(game, ship) - ship.HullDamage);
        if (d > 0)
        {
            Repair.SetHullDamage(game, ship, Math.Max(0, ship.HullDamage - d));
        }
        else if (d < 0)
        {
            DamageHull(game, ship, -d, DestroyedReason.Battle);
        }
    }

    /// <summary>
    /// Capital ship record: h = Hyperdrive split into primary := min(h, Pmax), backup := min(h - primary, Bmax); h left
    /// over gives nothing written. Else hull, then the CH counters set in the order Shield, Weapon, Tractor, Speed
    /// (range 0...G CriticalDamageLimit), primary, backup (0...1), stopping at the first value out of range.
    /// </summary>
    static void ApplyShip(GameState game, GameObject ship, ShipResult c)
    {
        int h = c.Hyperdrive;
        int primary = Math.Min(h, HyperdriveMax(game, ship, CriticalSlot.PrimaryHyperdrive));
        h -= primary;
        int backup = Math.Min(h, HyperdriveMax(game, ship, CriticalSlot.BackupHyperdrive));
        if (h - backup != 0)
        {
            return;
        }

        SetHull(game, ship, c.Hull);
        int max = game.Rules.CriticalDamageLimit;
        (CriticalSlot Slot, int Value, int Limit)[] criticals =
        [
            (CriticalSlot.ShieldRecharge, c.Shield, max),
            (CriticalSlot.WeaponRecharge, c.Weapon, max),
            (CriticalSlot.TractorBeam, c.Tractor, max),
            (CriticalSlot.Speed, c.Speed, max),
            (CriticalSlot.PrimaryHyperdrive, primary, 1),
            (CriticalSlot.BackupHyperdrive, backup, 1),
        ];
        foreach ((CriticalSlot k, int v, int limit) in criticals)
        {
            if (v < 0 || v > limit)
            {
                break;
            }

            Repair.SetCritical(game, ship, k, v);
        }
    }

    /// <summary>
    /// Battle end: Battle := 0; w = BattleWon record, or opp(BattleReady) when 0 and both sides still have a
    /// Usable fleet or fighter directly here; l = opp(w) if w != 0, else 0; w != 0: deployment check of w's Usable
    /// fighters directly in the system; l != 0: Autorouting for l's Usable fleets, then fighters (key order) directly
    /// here; flush; exactly one side with Usable fleets / fighters left gives ControlKind BattleWon := it and the
    /// post-battle wave; none gives 0; flush.
    /// </summary>
    internal static void EndBattle(GameState game, StarSystem s)
    {
        SetBattle(game, s, false);
        bool Present(Owner side) => s.Contents.Any(x => (x is Fleet || Fighter(x)) && x.Usable && x.Owner == side);
        Owner w = s.BattleWon;
        if (w == Owner.None && Present(Owner.Alliance) && Present(Owner.Empire))
        {
            w = Opp(s.BattleReady);
        }

        Owner l = w == Owner.None ? Owner.None : Opp(w);
        if (w != Owner.None && game.Ready)
        {
            foreach (GameObject? f in s.Contents.Where(x => Fighter(x) && x.Usable && x.Owner == w).ToList())
            {
                Fleets.DeploymentCheck(game, f);
            }
        }

        if (l != Owner.None)
        {
            foreach (GameObject? o in s.Contents.Where(x => (x is Fleet || Fighter(x)) && x.Usable && x.Owner == l)
                .ToList())
            {
                Objects.SetAutorouting(game, o);
            }
        }

        game.Clock.Flush(game);
        bool p1 = Present(Owner.Alliance);
        bool p2 = Present(Owner.Empire);
        if (p1 != p2)
        {
            s.ControlBattleWon = p1 ? Owner.Alliance : Owner.Empire;
            PostBattleWave(game, s, s.ControlBattleWon, s.BattleLoss[0], s.BattleLoss[1]);
        }
        else if (!p1)
        {
            s.ControlBattleWon = Owner.None;
        }

        game.Clock.Flush(game);
    }

    /// <summary>
    /// Post-battle support wave. P_s = sum of SD CombatValue over the side's Existing, Completed objects
    /// [16, 32); k = 1 if P_1 &gt; P_2 else 2; vs / vw from S BattleWinnerBase to BattleLoserScale scaled by the battle
    /// records; v by who won; v &lt; 0 flips the winner; D = clamp(v, 0, S BattleWaveMaxDelta(w)); a sector wave
    /// notification over the sector toward w, limit S BattleWaveLimit(opp w).
    /// </summary>
    internal static void PostBattleWave(GameState game, StarSystem s, Owner w, int l1, int l2)
    {
        RuleSettings p = game.Rules;
        int P(Owner side) => game.Created.Where(o => In(o, Families.Troop, Families.Headquarters) && o.Existing
            && o.Completed && o.Owner == side).Sum(o => Sd(game, o, SdField.CombatValue));
        int L(Owner side) => side == Owner.Alliance ? l1 : l2;

        int p1 = P(Owner.Alliance);
        int p2 = P(Owner.Empire);
        Owner k = p1 > p2 ? Owner.Alliance : Owner.Empire;
        Owner ok = Opp(k);
        int big = Math.Max(p1, p2);
        int diff = big - Math.Min(p1, p2);
        int vs = 0;
        int vw = 0;
        if (big != 0)
        {
            vs = p.For(k).BattleWinnerBase + p.For(k).BattleWinnerScale * diff / big;
            vw = p.For(ok).BattleLoserScale + p.For(ok).BattleLoserBase - p.For(ok).BattleLoserScale * diff / big;
        }
        vs = L(k) * vs / 100;
        vw = L(ok) * vw / 100;
        int v = (k == w ? 2 * vw - vs : 2 * vs - vw) / p.BattleSupportDivisor;
        if (v < 0)
        {
            (v, w) = (-v, Opp(w));
        }

        Owner loser = Opp(w);
        Systems.Wave(game, s, loser, w, p.For(loser).BattleWaveLimit, Clamp(v, 0, p.For(w).BattleWaveMaxDelta));
    }
}
