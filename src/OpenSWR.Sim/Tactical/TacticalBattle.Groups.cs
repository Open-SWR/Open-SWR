namespace OpenSWR.Sim;

/// <summary>Tactical battle part: placement, groups and task forces.</summary>
public sealed partial class TacticalBattle
{
    // Placement and groups.

    /// <summary>
    /// Line on y = 0: x in list order 0, +5, -5, -10, +10, +15, -15, -20, ...; facing the side's forward vector.
    /// </summary>
    void Line(List<BattleEngine.Unit> list, double z, double forward)
    {
        for (int i = 0; i < list.Count; i++)
        {
            TacticalUnit t = _byUnit[list[i]];
            t.Previous = t.Position = ((i % 4 < 2 ? 5.0 : -5.0) * ((i + 1) / 2), 0, z);
            t.Heading = (0, forward);
        }
    }

    /// <summary>
    /// Fighter groups: one fighter group per fighter type of the side (first unit leads; types in type-index order
    /// Inferred for this function; docked fighters included, Inferred), then for each of the four slots left
    /// empty the largest group (the first on ties, Inferred) with more than 7 units gives half its members, from the
    /// front after the leader, to a new group in that slot; the local side's groups take their HUD slots. Then the
    /// setup task forces.
    /// </summary>
    void MakeGroups(BattleEngine.Side side)
    {
        var fighters = side.Battle.Where(u => u.Side == side.Index && u.Type == TacticalUnitType.Fighter)
            .GroupBy(u => u.Object.Type).OrderBy(g => g.First().TypeIndex).ToList();
        var slots = new TacticalGroup?[BattleEngine.FighterSlots];
        // openswr deviation: the HUD and the groups have four fighter slots; a fifth and later type of a modded side
        // joins slot i % 4 (left out it would have no group and sit idle, while the automatic battle fights with it).
        var slotUnits = new List<BattleEngine.Unit>?[BattleEngine.FighterSlots];
        for (int i = 0; i < fighters.Count; i++)
        {
            (slotUnits[i % BattleEngine.FighterSlots] ??= []).AddRange(fighters[i]);
        }

        for (int i = 0; i < BattleEngine.FighterSlots; i++)
        {
            if (slotUnits[i] is { } units)
            {
                slots[i] = NewGroup(side, true, i, units);
            }
        }

        for (int slot = 0; slot < BattleEngine.FighterSlots; slot++)
        {
            if (slots[slot] is not null)
            {
                continue;
            }

            TacticalGroup? big = slots.Where(g => g is not null).MaxBy(g => g!.Members.Count);
            if (big is null || big.Members.Count <= BattleEngine.SplitAbove)
            {
                continue;
            }

            var moved = big.Members.Skip(1).Take(big.Members.Count / 2).ToList();
            foreach (TacticalUnit u in moved)
            { big.Members.Remove(u); big.G.Members.Remove(u.U); }
            foreach (TacticalUnit u in moved)
            { big.UiMemberList.Remove(u); u.UiGroup = null; }
            slots[slot] = NewGroup(side, true, slot, moved.Select(u => u.U));
        }
        if (side.Index == Local)
        {
            for (int c = 0; c < BattleEngine.FighterSlots; c++)
            {
                Ui.Fighters[c] = slots[c];
            }
        }

        SetupTaskForces(side);
    }

    /// <summary>
    /// Setup task forces: each sorted list is split over an index range (heavy 0 to 3, laser n1 to n1 + 3, unarmed
    /// n1 + n2 to 7) with the group count and stride of the automatic battle's split. A leader moves to (0, h(k), its
    /// z) (h = 0, +8, -8, +16, -16, +24, -24, then +32) and founds a task
    /// force (line navigator, nav point at it; local side: HUD slot k); the others join the current one (UI and
    /// simulation at once); after each unit every member of that task force snaps into its slot (position += the
    /// desired vector). No messages.
    /// </summary>
    void SetupTaskForces(BattleEngine.Side side)
    {
        (List<BattleEngine.Unit> heavy, List<BattleEngine.Unit> laser, List<BattleEngine.Unit>? unarmed) =
            _setupLists[side.Index] = BattleEngine.SortCapital(side);
        int n1 = Make(heavy, 0, 3);
        int n2 = Make(laser, n1, n1 + 3);
        Make(unarmed, n1 + n2, 7);

        int Make(List<BattleEngine.Unit> list, int lo, int hi)
        {
            int n = list.Count;
            if (n == 0)
            {
                return 0;
            }

            int g = BattleEngine.GroupCount(n, lo, hi);
            int stride = n / g;
            int made = 0;
            int k = lo;
            TacticalGroup? current = null;
            for (int j = 0; j < n; j++)
            {
                TacticalUnit t = _byUnit[list[j]];
                if (BattleEngine.GroupStart(j, stride, made, g))
                {
                    t.Position = t.Previous =
                        new V3(0, k == 0 ? 0 : k >= 7 ? 32 : (k + 1) / 2 * 8 * (k % 2 == 1 ? 1 : -1), t.Position.Z);
                    current = Wrap(BattleEngine.AddGroup(side, false, [list[j]]), side.Index, -1);
                    Found(current);
                    if (side.Index == Local && k < TacticalUi.TaskForceSlots)
                    {
                        Ui.TaskForces[k] = current;
                    }

                    made++;
                    k++;
                }
                else
                {
                    Join(current!, t);
                    current!.UiMemberList.Add(t);
                    t.UiGroup = current;
                }
                foreach (TacticalUnit m in current!.Members)
                {
                    m.Position += DesiredVector(m);
                    m.Previous = m.Position;
                }
            }
            return made;
        }
    }

    TacticalGroup NewGroup(BattleEngine.Side side, bool fighters, int slot, IEnumerable<BattleEngine.Unit> members) =>
        Wrap(BattleEngine.AddGroup(side, fighters, members), side.Index, slot);

    TacticalGroup Wrap(BattleEngine.Group g, int side, int slot)
    {
        var t = new TacticalGroup(g, side, slot);
        // Member list in key order.
        foreach (BattleEngine.Unit u in g.Members.OrderBy(m => _byUnit[m].Key))
        {
            t.Members.Add(_byUnit[u]);
            t.UiMemberList.Add(_byUnit[u]);
            _byUnit[u].Group = _byUnit[u].UiGroup = t;
        }
        if (g.Members.Count > 0)
        {
            // The founder (constructor leader).
            t.SimLeader = t.UiLeader = _byUnit[g.Members[0]];
        }

        _byGroup[g] = t;
        _groups.Add(t);
        return t;
    }

    /// <summary>
    /// A group's current target: the shared group's target holder (the computer targeting writes it).
    /// </summary>
    TacticalUnit? Current(TacticalGroup g) => g.G.Target is { } t ? _byUnit[t] : null;
}
