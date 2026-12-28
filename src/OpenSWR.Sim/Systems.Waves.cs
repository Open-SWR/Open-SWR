namespace OpenSWR.Sim;

/// <summary>System rules part: control notification, sector waves and galaxy resource events.</summary>
public static partial class Systems
{
    // Support control notification and the sector wave.

    /// <summary>
    /// Support control notification handler. The emperor-at-Coruscant flag of manager 250 is evaluated on read
    /// (<see cref="GameState.EmperorAtCoruscant"/>). When the owner part changed, the sector wave runs, and for
    /// Coruscant also the victory recompute, then a second wave (S CoruscantOwnerChangeLimit / S
    /// CoruscantOwnerChangeDelta, not gated).
    /// </summary>
    static void OnControlChanged(GameState game, StarSystem s, SystemControl old, SystemControl now)
    {
        Owner o = old.Owner;
        Owner n = now.Owner;
        if (o == n)
        {
            return;
        }

        // openreb deviation: the original starts the waves on every owner change, so opposite waves pending in one
        // tick can make two systems flip each other through neutral forever, and the day never ends. Normal play
        // never comes near the cap.
        if (!FirstOwnerChangeThisTick(game, s))
        {
            if (s.Type == Refs.Coruscant)
            {
                Victory.Recompute(game);
            }

            return;
        }

        Owner o2 = o == Owner.Neutral ? Opp(n) : o;
        Owner n2 = n == Owner.Neutral ? Opp(o) : n;
        RuleSettings p = game.Rules;
        Owner col = n2 == Owner.Alliance ? Owner.Alliance : Owner.Empire;
        int Both(Func<SideSettings, int> pick) => (o == Owner.Alliance || n == Owner.Alliance
            ? pick(p.For(Owner.Alliance)) : 0)
            + (o == Owner.Empire || n == Owner.Empire ? pick(p.For(Owner.Empire)) : 0);
        bool oldMilitary = old.Military != Owner.None;
        bool newMilitary = now.Military != Owner.None;
        (int limit, int delta) = (oldMilitary, newMilitary) switch
        {
            (false, false) => (p.For(col).OwnerChangeLimit, Both(s => s.OwnerChangeDelta)),
            (false, true) => (p.For(col).MilitaryGainedLimit, p.For(col).MilitaryGainedDelta),
            (true, false) => (p.For(col).MilitaryLostLimit, p.For(col).MilitaryLostDelta),
            _ => (p.For(col).MilitaryKeptLimit, p.For(col).MilitaryKeptDelta),
        };
        if (delta != 0 && !(oldMilitary || newMilitary) && Gated(game, o))
        {
            delta = 0;
        }

        Wave(game, s, o2, n2, limit, delta);
        if (s.Type != Refs.Coruscant)
        {
            return;
        }

        Victory.Recompute(game);
        Wave(game, s, o2, n2, p.For(col).CoruscantOwnerChangeLimit, Both(s => s.CoruscantOwnerChangeDelta));
    }

    /// <summary>A system starts sector waves on this many owner changes per tick at most (openreb guard).</summary>
    const int MaxOwnerChangeWaves = 8;

    /// <summary>Counts the system's owner change in this tick; true while it may still start sector waves.</summary>
    static bool FirstOwnerChangeThisTick(GameState game, StarSystem s)
    {
        if (game.WavedTick != game.Clock.Tick)
        {
            game.WavedTick = game.Clock.Tick;
            game.WavedSystems.Clear();
        }

        int n = game.WavedSystems.GetValueOrDefault(s) + 1;
        game.WavedSystems[s] = n;
        return n <= MaxOwnerChangeWaves;
    }

    /// <summary>
    /// Wave gate (row 0/0 only): counters reset when the clock Tick differs from the stored one. A wave is allowed only
    /// while the old owner's counter (side 1 or 2) is 0, and that counter is then incremented. Old owner 3 is never
    /// gated.
    /// </summary>
    static bool Gated(GameState game, Owner old)
    {
        if (!Sided(old))
        {
            return false;
        }

        if (game.WaveTick != game.Clock.Tick)
        {
            game.WaveTick = game.Clock.Tick;
            game.WaveCounts.Clear();
        }
        if (game.WaveCounts.GetValueOrDefault(old) != 0)
        {
            return true;
        }

        game.WaveCounts[old] = 1;
        return false;
    }

    /// <summary>
    /// Wave when D is not 0: every Usable system of the sector (families [lo, hi), key order, the changed one included)
    /// that is Populated, has NeverBeenControlled clear, and has share(X, o') below L gets a sector wave notification
    /// (priority WavePriority) carrying the Alliance-share delta +D if n' = 1, else -D. When the sector wave
    /// notification is handled and the system resolves, support changes by that delta for side 1.
    /// </summary>
    internal static void Wave(GameState game, StarSystem s, Owner o2, Owner n2, int limit, int delta,
        uint lo = Families.CoreSystem, uint hi = Families.Abode) =>
        Wave(game, s.Sector, o2, n2, limit, delta, lo, hi);

    /// <summary>The wave over a sector.</summary>
    internal static void Wave(GameState game, Sector sector, Owner o2, Owner n2, int limit, int delta,
        uint lo = Families.CoreSystem, uint hi = Families.Abode)
    {
        if (delta == 0)
        {
            return;
        }

        int d = n2 == Owner.Alliance ? delta : -delta;
        foreach (StarSystem? x in game.Systems.Where(x => x.Sector == sector && x.Usable && Family.Of(x.Type) >= lo
            && Family.Of(x.Type) < hi).OrderBy(x => x.Key).ToList())
        {
            if (x.Populated && !x.NeverBeenControlled && x.SupportFor(o2) < limit)
            {
                Objects.Notify(game, g => { if (!x.Destroyed) { ChangeSupport(g, x, Owner.Alliance, d); } },
                    WavePriority);
            }
        }
    }

    // Galaxy resource events.

    /// <summary>
    /// System pick: n is the number of Existing systems (registry order). If n is 0 the pick is none, else roll(n - 1)
    /// picks one.
    /// </summary>
    static StarSystem? Pick(GameState game, string site)
    {
        var systems = game.Systems.Where(x => x.Existing).ToList();
        return systems.Count == 0 ? null : game.Random.Pick(systems, site);
    }

    /// <summary>
    /// Timer ResourceEvent, galaxy resource event. m is whether the owner has a Usable Mine here, and f whether the
    /// owner has a Usable facility (families [32, 48)). It always makes one roll(99) and k = T(RESRCTB, r). Case 1: m
    /// and R above G RawMaterialsMin, so R drops by 1. Case 2: f and E above G EnergyMin, so E drops by 1. Case 3: R
    /// below G RawMaterialsMax and R below E, so R rises by 1. Case 4: E below G EnergyMax, so E rises by 1. A change
    /// sets RawMaterial, then Energy. The Energy flag pulse hook does nothing.
    /// </summary>
    internal static void ResourceEvent(GameState game)
    {
        if (Pick(game, DrawSite.SystemEventB) is not { } s)
        {
            return;
        }

        RuleSettings g = game.Rules;
        bool Own(uint lo, uint hi) => s.Contents.Any(x => Family.Of(x.Type) >= lo && Family.Of(x.Type) < hi
            && x.Owner == s.Owner && x.Usable);
        bool mine = Own(Families.Mine, Families.Refinery),
            facility = Own(Families.Headquarters, Families.MajorCharacter);
        int r = s.RawMaterials;
        int e = s.Energy;
        // The resource event kinds, the RESRCTB table values.
        const int RawMaterialLost = 1, EnergyLost = 2, RawMaterialFound = 3, EnergyFound = 4;
        switch (Missions.Table(game, "RESRCTB", game.Random.Percent(DrawSite.Resources)))
        {
            case RawMaterialLost or EnergyLost when game.Settings.NoResourceDepletion:
            case RawMaterialFound or EnergyFound when game.Settings.NoResourceDiscoveries:
                return;
            case RawMaterialLost when mine && r > g.RawMaterialsMin:
                r--;
                break;
            case EnergyLost when facility && e > g.EnergyMin:
                e--;
                break;
            case RawMaterialFound when r < g.RawMaterialsMax && r < e:
                r++;
                break;
            case EnergyFound when e < g.EnergyMax:
                e++;
                break;
        }
        if (r == s.RawMaterials && e == s.Energy)
        {
            return;
        }

        RecordResources(game, s, false, () =>
        {
            SetRawMaterials(game, s, r);
            SetEnergy(game, s, e);
        });
    }

    /// <summary>
    /// Timer Disaster, galaxy disaster event. If E or R is not 0, the flag hook computes the losses. For each i below
    /// max(R, E): for i below R, a chance of (E - lr - le + R) * G ResourceLossFactor adds 1 to lr; for i below E, a
    /// chance of (R - lr - le + E) * G ResourceLossFactor adds 1 to le. If none came up, lr is set to 1 when R is not
    /// 0, else le is set to 1. Then E drops by le, R becomes min(R - lr, E), Energy is set, then RawMaterial. Then
    /// every Existing facility in families [40, 48) not Enroute (key order) has a chance of G DisasterChance to get
    /// DestroyedReason Disaster, then families [34, 40) follow. Inferred: the destruction chances are labelled by the
    /// flag hook (draw site not given).
    /// </summary>
    internal static void DisasterEvent(GameState game)
    {
        if (game.Settings.NoNaturalDisasters || Pick(game, DrawSite.SystemEventA) is not { } s)
        {
            return;
        }

        int r = s.RawMaterials;
        int e = s.Energy;
        if (r == 0 && e == 0)
        {
            return;
        }

        RuleSettings g = game.Rules;
        int lr = 0;
        int le = 0;
        for (int i = 0; i < Math.Max(r, e); i++)
        {
            if (i < r && game.Random.Chance((e - lr - le + r) * g.ResourceLossFactor, DrawSite.Losses))
            {
                lr++;
            }

            if (i < e && game.Random.Chance((r - lr - le + e) * g.ResourceLossFactor, DrawSite.Losses))
            {
                le++;
            }
        }
        if (lr == 0 && le == 0)
        {
            if (r != 0)
            {
                lr = 1;
            }
            else
            {
                le = 1;
            }
        }
        e -= le;
        RecordResources(game, s, true, () =>
        {
            SetEnergy(game, s, e);
            SetRawMaterials(game, s, Math.Min(r - lr, e));
            foreach ((uint lo, uint hi) in new[] { (Families.Shipyard, Families.MajorCharacter),
                (Families.IonCannon, Families.Shipyard) })
            {
                foreach (GameObject? f in s.Contents
                    .Where(f => Family.Of(f.Type) >= lo && Family.Of(f.Type) < hi && f.Existing
                    && !f.Enroute).ToList())
                {
                    if (game.Random.Chance(g.DisasterChance, DrawSite.Disaster))
                    {
                        Objects.Destroy(game, f, DestroyedReason.Disaster);
                    }
                }
            }
        });
    }

    /// <summary>
    /// RawMaterial setter, with its hook on change. If E is below R, R becomes E (this re-enters the setter). Then the
    /// Mines check: u is the owner's Existing Mines (Inferred: 1 each). If R is below u, the first max(0, number of
    /// Mines of any owner - R) Existing Mines in key order get the overflow request. The system's used Mines count
    /// becomes min(u, R).
    /// </summary>
    internal static void SetRawMaterials(GameState game, StarSystem s, int value)
    {
        if (value == s.RawMaterials)
        {
            return;
        }

        s.RawMaterials = value;
        if (s.Energy < s.RawMaterials)
        {
            SetRawMaterials(game, s, s.Energy);
        }

        MinesCheck(game, s);
    }

    /// <summary>Mines check, also run when a Mine is added.</summary>
    internal static void MinesCheck(GameState game, StarSystem s)
    {
        var mines = s.Contents.Where(x => Family.Of(x.Type) == Families.Mine && x.Existing).ToList();
        UpdateUsedRaw(s);
        if (s.RawMaterials < mines.Count(x => x.Owner == s.Owner))
        {
            foreach (GameObject? m in mines.Take(Math.Max(0, mines.Count - s.RawMaterials)))
            {
                Overflow(game, m);
            }
        }
    }

    /// <summary>
    /// Facilities check's used count: the smaller of the owner's Existing facilities and E, one per facility.
    /// </summary>
    internal static void UpdateUsedEnergy(StarSystem s) =>
        s.UsedEnergy = Math.Min(s.Contents.Count(x => Family.IsFacility(x.Type) && x.Existing && x.Owner == s.Owner),
        s.Energy);

    /// <summary>Mines check's used count: the smaller of the owner's Existing Mines (one each) and R.</summary>
    internal static void UpdateUsedRaw(StarSystem s) =>
        s.UsedRaw = Math.Min(s.Contents.Count(x => Family.Of(x.Type) == Families.Mine && x.Existing
        && x.Owner == s.Owner), s.RawMaterials);

    /// <summary>
    /// Energy setter, with its hook on change. The same clamp applies: if E is below R, R becomes E. Then the
    /// facilities check: u is the owner's Existing facilities (families [32, 48)). If E is below u, k = max(0, number
    /// of those of any owner - E). Candidates are taken in key order, minus the Alliance HQ Refs.Headquarters when the
    /// system holds a family-32 facility and k is below the candidate count (Inferred: HQ protected). Then k times,
    /// roll(len - 1) picks one candidate for the overflow request. The system's used facilities count becomes min(u,
    /// E).
    /// </summary>
    internal static void SetEnergy(GameState game, StarSystem s, int value)
    {
        if (value == s.Energy)
        {
            return;
        }

        s.Energy = value;
        if (s.Energy < s.RawMaterials)
        {
            SetRawMaterials(game, s, s.Energy);
        }

        FacilitiesCheck(game, s);
    }

    /// <summary>Facilities check, also run in full when a facility is added, overflow roll included.</summary>
    internal static void FacilitiesCheck(GameState game, StarSystem s)
    {
        var facilities = s.Contents.Where(x => Family.IsFacility(x.Type) && x.Existing).ToList();
        UpdateUsedEnergy(s);
        if (s.Energy >= facilities.Count(x => x.Owner == s.Owner))
        {
            return;
        }

        int k = Math.Max(0, facilities.Count - s.Energy);
        if (facilities.Any(x => Family.Of(x.Type) == Families.Headquarters) && k < facilities.Count)
        {
            facilities.RemoveAll(x => x.Ref == Refs.Headquarters);
        }

        for (; k > 0 && facilities.Count > 0; k--)
        {
            GameObject f = game.Random.Pick(facilities, DrawSite.EnergyOverflow);
            facilities.Remove(f);
            Overflow(game, f);
        }
    }
}
