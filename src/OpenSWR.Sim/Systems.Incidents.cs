namespace OpenSWR.Sim;

/// <summary>System rules part: incidents, production modifier and owner change.</summary>
public static partial class Systems
{
    // Incidents.

    /// <summary>
    /// InformantIncident pulse. When the owner is not 3, v = T(INFORMTB, roll(G InformantRoll) + G InformantAdd) is
    /// used for the knowledge update of the opposing side (deferred; Inferred: no draw).
    /// </summary>
    internal static void Informant(GameState game, StarSystem s)
    {
        if (s.Owner != Owner.Neutral)
        {
            RuleSettings g = game.Rules;
            int v = Missions.Table(game, "INFORMTB", game.Random.Roll(g.InformantRoll, DrawSite.Informant)
                + g.InformantAdd) ?? 0;
            Knowledge.Update(game, s, (KnowledgeMode)v, Opp(s.Owner));
        }
        // The informant view posts reach both side views (frozen ones too: the view owners after the knowledge update.
        game.InformantTrace?.Add(new(game.Day, s, ViewOwner(game, s, Owner.Alliance),
            ViewOwner(game, s, Owner.Empire)));
    }

    /// <summary>The owner of the side's view of the system, null without a view (UI records).</summary>
    static Owner? ViewOwner(GameState game, StarSystem s, Owner side) =>
        Knowledge.IsLive(s, side) || game.Views.ContainsKey((s, side)) ? Knowledge.See(game, s, side).Owner : null;

    /// <summary>
    /// Runs a galaxy event of timer Disaster / timer ResourceEvent and records it for the message builder (message type
    /// ResourceEvent): the energy and raw-material values before and after, the facilities [32, 48) destroyed meanwhile
    /// (destroy order, with the live sides of their views: the view Destroyed receivers) and the system's live sides
    /// (the flag pulse reaches live views only). UI only.
    /// </summary>
    static void RecordResources(GameState game, StarSystem s, bool disaster, Action run)
    {
        if (game.ResourceTrace is null)
        {
            run();
            return;
        }
        int e = s.Energy;
        int r = s.RawMaterials;
        List<(GameObject Unit, SideSet Live, bool Completed)>? saved = game.StrikeDestroys;
        // The destroy hook's capture (Objects.Destroy).
        List<(GameObject Unit, SideSet Live, bool Completed)> destroyed = game.StrikeDestroys = [];
        try
        {
            run();
        }
        finally { game.StrikeDestroys = saved; }
        game.ResourceTrace.Add(new(game.Day, s, disaster, s.Owner, Combat.LiveSides(s), e, s.Energy, r, s.RawMaterials,
            [.. destroyed.Where(d => Family.Of(d.Unit.Type) is >= Families.Headquarters and < Families.MajorCharacter)
            .Select(d => (d.Unit, d.Live))]));
    }

    /// <summary>
    /// Uprising incident, for owner 1 or 2 only. Uprising is not tested here. The uprising roll gives r1 and r2 =
    /// roll(G UprisingRollRoll) + G UprisingRollAdd. f = G DeathStarSupportDivisor when DeathStarNearby and the owner
    /// is 2, else 1. key = r1 + r2 + req0(share(o)) - f * n + (S + I) - nST, where n is the Usable troops of side o
    /// directly here and nST is Missions.Stormtroopers. u1 = T(UPRIS1TB, key) and u2 = T(UPRIS2TB, key). Effect u1
    /// runs, then effect u2, and the support change is the surplus of side o.
    /// </summary>
    public static void Incident(GameState game, StarSystem s)
    {
        Owner o = s.Owner;
        if (!Sided(o))
        {
            return;
        }

        Informant(game, s);
        RuleSettings g = game.Rules;
        int r1 = game.Random.Roll(g.UprisingRollRoll, DrawSite.UprisingRoll) + g.UprisingRollAdd;
        int r2 = game.Random.Roll(g.UprisingRollRoll, DrawSite.UprisingRoll) + g.UprisingRollAdd;
        int f = s.DeathStarNearby && o == Owner.Empire ? g.DeathStarSupportDivisor : 1;
        int key = r1 + r2 + BaseRequirement(game, s.SupportFor(o)) - f * Troops(s, o)
            + (s.SubdueTotal + s.InciteTotal) - Missions.Stormtroopers(s);
        int u1 = Missions.Table(game, "UPRIS1TB", key)!.Value;
        int u2 = Missions.Table(game, "UPRIS2TB", key)!.Value;
        IncidentEffect(game, s, u1, o);
        IncidentEffect(game, s, u2, o);
        ChangeSupport(game, s, o, s.IncidentSupportDelta);
    }

    /// <summary>
    /// Incident effect for side o, over Usable objects of o directly in the system (key order). Case 1: a random
    /// facility [32, 48). Case 2: a random troop, roll(c - 1), destroyed with DestroyedReason Incident. Case 3: a
    /// non-captured character [48, 60). c is the non-captured count and k = roll(c - 1); the cursor passes k
    /// non-captured ones and picks the character under it, captured or not (quirk), then the injury check. Case 4: the
    /// same over the captured count, setting State to Escaped (the hook runs only on change). Case 5: the same State
    /// write on every captured character. Characters come from the owner-filtered direct-contents iterator (mode 1), so
    /// prisoners held by o here are included.
    /// </summary>
    static void IncidentEffect(GameState game, StarSystem s, int value, Owner o)
    {
        // The incident kinds, the UPRIS1TB / UPRIS2TB table values.
        const int FacilityLost = 1, TroopLost = 2, CharacterInjured = 3, PrisonerEscapes = 4, AllPrisonersEscape = 5;
        if (game.Settings.NoRandomPrisonerEscapes && value is PrisonerEscapes or AllPrisonersEscape)
        {
            return;
        }

        bool Own(GameObject x, uint lo, uint hi) => x.Usable && x.Owner == o && Family.Of(x.Type) >= lo
            && Family.Of(x.Type) < hi;
        var characters = s.Contents.OfType<Character>()
            .Where(c => Own(c, Families.MajorCharacter, Families.SpecialForce)).ToList();
        switch (value)
        {
            case FacilityLost or TroopLost:
                var units = s.Contents.Where(x => value == FacilityLost
                    ? Own(x, Families.Headquarters, Families.MajorCharacter)
                    : Own(x, Families.Troop, Families.CapitalShip)).ToList();
                if (units.Count > 0)
                {
                    Objects.Destroy(game, game.Random.Pick(units, DrawSite.IncidentPick),
                    DestroyedReason.Incident);
                }

                break;
            case CharacterInjured or PrisonerEscapes:
                bool Counted(Character c) => c.Captured == (value == PrisonerEscapes);
                int count = characters.Count(Counted);
                if (count == 0)
                {
                    break;
                }

                int k = game.Random.Roll(count - 1, DrawSite.CharacterPick);
                int i = 0;
                for (int passed = 0; passed < k; i++)
                {
                    if (Counted(characters[i]))
                    {
                        passed++;
                    }
                }

                if (value == CharacterInjured)
                {
                    Missions.InjuryCheck(game, characters[i]);
                }
                else
                {
                    Prisoners.Escape(game, characters[i]);
                }

                break;
            case AllPrisonersEscape:
                foreach (Character? c in characters.Where(c => c.Captured))
                {
                    Prisoners.Escape(game, c);
                }

                break;
        }
    }

    /// <summary>
    /// Subdue end, for owner 1 or 2. Usable troops of any owner directly here, minus the requirement with no doubling.
    /// If the result is 0 or more, Uprising is cleared.
    /// </summary>
    internal static void SubdueEnd(GameState game, StarSystem s)
    {
        if (Sided(s.Owner) && Troops(s) - Requirement(game, s, doubled: false) >= 0)
        {
            SetUprising(game, s, false);
        }
    }

    /// <summary>
    /// ProductionModifier = trunc(100 * G ProductionModifierBase / s) for owner 1 or 2, where s is the owner's share (a
    /// share of 0 counts as 1). Owner 3 gets 100. On change it is pushed to the system's Usable Mines, then Refineries
    /// (key order), each changed one recomputing its cycle length (the others take it when they become Usable,
    /// <see cref="Fleets.SystemContentUsableChanged"/>).
    /// </summary>
    public static void UpdateProductionModifier(GameState game, StarSystem s)
    {
        int share = s.SupportFor(s.Owner);
        int modifier = Sided(s.Owner) ? 100 * game.Rules.ProductionModifierBase / (share == 0 ? 1 : share) : 100;
        if (modifier == s.ProductionModifier)
        {
            return;
        }

        s.ProductionModifier = modifier;
        foreach (Facility? f in s.Contents.OfType<Facility>()
            .Where(f => f.Usable && Family.Of(f.Type) is >= Families.Mine
            and < Families.MajorCharacter && f.Modifier != modifier).ToList())
        {
            f.Modifier = modifier;
            Economy.RecomputeCycle(game, f);
        }
    }

    // Owner change.

    /// <summary>
    /// Owner change of a system. Every Existing content (key order) first gets its owner-change request. Then
    /// NeverBeenControlled gets the value (owner 3 or unpopulated) if the update applies, Uprising is cleared,
    /// SmugglingPercent is cleared and recomputed, the garrison requirement is recomputed, timer Informant starts for a
    /// new owner 1 or 2 (it draws only when it was inactive) and stops for owner 3, and the flag pulse notification
    /// flag pulse is sent. The system's own owner notification is posted after the contents' (its manager hook
    /// re-checks missions).
    /// </summary>
    static void ChangeOwner(GameState game, StarSystem s, Owner owner)
    {
        Owner old = s.Owner;
        if (old == owner)
        {
            return;
        }

        s.Owner = owner;
        // OpenSWR deviation (player request): a captured unpopulated system gives its owner full support (the original
        // keeps its setup value 0, so an Alliance owner smuggles at 75 %); written directly, the support setter refuses
        // unpopulated systems.
        if (!s.Populated && Sided(owner))
        {
            s.Support = owner == Owner.Alliance ? StarSystem.FullSupport : 0;
        }
        // The owner setter's copy into the live views posts the Owner view field.
        game.ViewMessage(ViewMessageType.Owner, s);
        // Base owner hook.
        Knowledge.RecomputeLive(game, s);
        // System owner hook, after the game-ready flag.
        Knowledge.RecomputeSystem(game, s);
        // Same hook, after the game-ready flag (position Inferred).
        if (game.Ready)
        {
            Repair.RefreshSystem(game, s);
        }

        foreach (GameObject? o in s.Contents.Where(o => o.Existing).ToList())
        {
            Capture(game, o, owner);
        }
        // Managers are direct contents in the original, families 160-165 after every other content. Their owner hook
        // cancels the whole queue (DestroyedReason ProductionCancelled, no refund) wherever the units sit, then clears
        // Reserved (SetReserved). TargetKey is kept. The base part posts the manager's own owner notification first
        // (its handler only resets TargetKeys). key order (families 160, 162, 164).
        foreach (ManufacturingManager? m in s.Managers.Where(m => m is { Existing: true }).OrderBy(m => m.Ref))
        {
            // View steps 1-2.
            Knowledge.ManagerOwnerChanged(game, m, old);
            Objects.NotifyOwner(game, m, old);
            // Owner follow-up notification after the cancel's notifications (step 5).
            Objects.Notify(game, g => Knowledge.OwnerFollowUp(g, m, old), Objects.OwnerFollowUpPriority);
            foreach (GameObject? unit in m.Orders.ToList())
            {
                Objects.Destroy(game, unit, DestroyedReason.ProductionCancelled);
            }

            m.Reserved = false;
        }
        Objects.NotifyOwner(game, s, old);
        // Owner follow-up notification.
        if (Family.Of(s.Type) is >= Families.CoreSystem and < Families.RimSystem)
        {
            Objects.Notify(game, g => Knowledge.CoreOwnerFollowUp(g, s), Objects.OwnerFollowUpPriority);
        }

        if (s.NeverBeenControlled && owner != Owner.Neutral && s.Populated)
        {
            s.NeverBeenControlled = false;
            // The setter copies into the live views.
            Knowledge.NeverControlledChanged(game, s);
        }
        SetUprising(game, s, false);
        s.SmugglingPercent = 0;
        Economy.UpdateSmuggling(game, s);
        SetRequirement(game, s, Requirement(game, s));
        TimerSlot incident = TimerCatalogue.Slot(game, TimerType.Informant, s.Ref, s);
        if (Sided(owner))
        {
            incident.Start(game, game.Rules.InformantDays, game.Rules.InformantVariance);
        }
        else
        {
            incident.SetActive(game, false);
        }

        Fleets.PulseBattle(game, s);
    }

    /// <summary>
    /// Owner-change request, base part: a Completed object that is not EnrouteActive takes the new owner if the SD
    /// record allows it, else DestroyedReason CaptureRefused. Otherwise, unless Destroyed, Autorouting is set. Fleets
    /// do nothing. Characters run <see cref="Prisoners.OwnerCheck"/> (a prisoner under another side's parent is
    /// released). Fighters set Autorouting unless Destroyed. Special forces do nothing if OnMission or Destroyed;
    /// otherwise the owner becomes the parent's owner if the SD allows it, else DestroyedReason CaptureRefused.
    /// </summary>
    internal static void Capture(GameState game, GameObject o, Owner owner)
    {
        if (o is Fleet)
        {
            return;
        }

        if (Family.Of(o.Type) is >= Families.Fighter and < Families.Headquarters)
        {
            if (!o.Destroyed)
            {
                Objects.SetAutorouting(game, o);
            }

            return;
        }

        if (o is Agent a)
        {
            if (a is Character c)
            {
                Prisoners.OwnerCheck(game, c);
                return;
            }
            if (a.OnMission || a.Destroyed || a.Container?.Owner is not { } parent)
            {
                return;
            }

            if (Allowed(game, a, parent))
            {
                Objects.SetOwner(game, a, parent);
            }
            else
            {
                Objects.Destroy(game, a, DestroyedReason.CaptureRefused);
            }

            return;
        }
        if (o.Completed && !o.EnrouteActive)
        {
            if (Allowed(game, o, owner))
            {
                Objects.SetOwner(game, o, owner);
            }
            else
            {
                Objects.Destroy(game, o, DestroyedReason.CaptureRefused);
            }
        }
        else if (!o.Destroyed)
        {
            Objects.SetAutorouting(game, o);
        }
    }

    /// <summary>
    /// Whether the SD record allows the side. Side 1 and side 2 each check their own field; side 3 checks both.
    /// </summary>
    internal static bool Allowed(GameState game, GameObject o, Owner owner) => game.Definitions.Resolve(o.Type) is { } r
        && owner switch
        {
            Owner.Alliance => r.Get(SdField.Alliance) != 0,
            Owner.Empire => r.Get(SdField.Empire) != 0,
            _ => r.Get(SdField.Alliance) != 0 && r.Get(SdField.Empire) != 0,
        };

    /// <summary>
    /// Overflow request: characters do nothing. Special forces set Autorouting only if not OnMission and neither
    /// Completed nor Destroyed. The base case, for Completed and not EnrouteActive, sets DestroyedReason Overflow;
    /// otherwise Autorouting is set (also for family 32, headquarters). Facilities of families 34-37, 40-42, 44 and 45
    /// get DestroyedReason Overflow without any test.
    /// </summary>
    internal static void Overflow(GameState game, GameObject o)
    {
        if (o is Character)
        {
            return;
        }

        if (Family.IsSpecialForce(o.Type))
        {
            if (o is Agent { OnMission: false, Destroyed: false } a && !a.Completed)
            {
                Objects.SetAutorouting(game, a);
            }

            return;
        }
        // Facility overrides for families 40-42, 44, 45 and 34-37: DestroyedReason Overflow unconditionally.
        if (Family.Of(o.Type) is >= Families.IonCannon and <= Families.DeathStarShield or >= Families.Shipyard
            and <= Families.ConstructionYard or Families.Mine
            or Families.Refinery)
        {
            Objects.Destroy(game, o, DestroyedReason.Overflow);
            return;
        }
        if (o.Completed && !o.EnrouteActive)
        {
            Objects.Destroy(game, o, DestroyedReason.Overflow);
        }
        else
        {
            Objects.SetAutorouting(game, o);
        }
    }
}
