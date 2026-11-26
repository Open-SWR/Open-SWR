using System.Text;
using System.Text.Json.Nodes;
using OpenSWR.Data.Dat;
using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Economy and unrest messages: uprising, smuggling, informants, disasters and repairs.</summary>
public partial class MessageTests
{
    static StarSystem OwnSystem(GameState game, Owner side) =>
        game.Systems.First(s => s.Owner == side && s.Populated && Knowledge.IsLive(s, side) && !s.Uprising);

    /// <summary>
    /// NearUprising: own Garrisoned system without Uprising. Surplus old != 0 gives 0 (from above, and from below when
    /// the uprising ends at the same time). NearUprising and UnrestPushedCloseUprising texts, picture 1008, sound 1106,
    /// category Support, code 2. None with Uprising.
    /// </summary>
    [GameFact]
    public void NearUprising()
    {
        (GameState? game, Messages? log) = New();
        StarSystem s = OwnSystem(game, Owner.Alliance);
        (s.Garrisoned, s.GarrisonSurplus) = (true, 2);
        log.Update();
        s.GarrisonSurplus = 0;
        GameMessage m = Assert.Single(log.Update(), x => x.Type == MessageType.NearUprising);
        Assert.Equal((MessageCategory.Support, 3, TextId.NearUprising, TextId.UnrestPushedCloseUprising, 1008, 1106,
            AdvisorCode.BadNews, s.Ref),
            (m.Category, m.Kind, m.Title!.Template, m.Body![0].Template, m.Picture, m.Sound, m.AdvisorCode, m.Subject));
        Assert.Equal($"#{s.Definition.Common.StringId}", m.Title.Args[0].Text);

        (s.Uprising, s.GarrisonSurplus) = (true, -1);
        log.Update();
        // Still in uprising: dropped.
        s.GarrisonSurplus = 0;
        Assert.DoesNotContain(log.Update(), x => x.Type == MessageType.NearUprising);
        s.GarrisonSurplus = -1;
        log.Update();
        // The uprising ends and the halved requirement equals the garrison.
        (s.Uprising, s.GarrisonSurplus) = (false, 0);
        Assert.Single(log.Update(), x => x.Type == MessageType.NearUprising);

        (GameState? empire, Messages? elog) = New(Owner.Empire);
        StarSystem e = OwnSystem(empire, Owner.Empire);
        (e.Garrisoned, e.GarrisonSurplus) = (true, 1);
        elog.Update();
        e.GarrisonSurplus = 0;
        GameMessage em = Assert.Single(elog.Update(), x => x.Type == MessageType.NearUprising);
        Assert.Equal((1009, 1107), (em.Picture, em.Sound));
    }

    /// <summary>
    /// Smuggling: begin / end only. Own system: SmugglingLosses and its end texts. Observed enemy system:
    /// SmugglingBenefits and its end texts. Picture 1004, sound 1103 on a begin only, category Support, no code. A
    /// change between two nonzero values gives nothing.
    /// </summary>
    [GameFact]
    public void Smuggling()
    {
        (GameState? game, Messages? log) = New();
        StarSystem s = OwnSystem(game, Owner.Alliance);
        s.SmugglingPercent = 0;
        log.Update();
        s.SmugglingPercent = 10;
        GameMessage begin = Assert.Single(log.Update(), x => x.Type == MessageType.Smuggling);
        Assert.Equal((MessageCategory.Support, 3, TextId.SmugglingLosses, 28772, 1004, 1103, AdvisorCode.None),
            (begin.Category, begin.Kind, begin.Title!.Template, begin.Body![0].Template, begin.Picture, begin.Sound,
            begin.AdvisorCode));
        s.SmugglingPercent = 20;
        Assert.DoesNotContain(log.Update(), x => x.Type == MessageType.Smuggling);
        s.SmugglingPercent = 0;
        GameMessage end = Assert.Single(log.Update(), x => x.Type == MessageType.Smuggling);
        Assert.Equal((28769, 28773, 0), (end.Title!.Template, end.Body![0].Template, end.Sound));

        (GameState? empire, Messages? elog) = New(Owner.Empire);
        StarSystem x = empire.Systems.First(x => x.Owner == Owner.Alliance && x.Populated);
        Fleet fleet = empire.Fleets.First(f => f.Owner == Owner.Empire && f.Usable);
        x.Add(fleet);
        Knowledge.RecomputeSystem(empire, x);
        Assert.True(Knowledge.IsLive(x, Owner.Empire));
        x.SmugglingPercent = 0;
        elog.Update();
        x.SmugglingPercent = 15;
        GameMessage benefits = Assert.Single(elog.Update(), m => m.Type == MessageType.Smuggling);
        Assert.Equal((TextId.SmugglingBenefits, 28774, 1103),
            (benefits.Title!.Template, benefits.Body![0].Template, benefits.Sound));
        x.SmugglingPercent = 0;
        GameMessage ends = Assert.Single(elog.Update(), m => m.Type == MessageType.Smuggling);
        Assert.Equal((28771, 28775, 0), (ends.Title!.Template, ends.Body![0].Template, ends.Sound));
        // A begin of the wrong sign for an Alliance-owned view: old 0 passes (old >= 0).
        x.SmugglingPercent = -5;
        Assert.Single(elog.Update(), m => m.Type == MessageType.Smuggling);
        // An end from below on an owner-1 view: dropped.
        x.SmugglingPercent = 0;
        Assert.DoesNotContain(elog.Update(), m => m.Type == MessageType.Smuggling);
    }

    /// <summary>
    /// Informants: one per incident for the side whose view does not show the system as its own
    /// (InformantsProvideInformation and InformantsProvidedUsInformation, picture 1000, sound 1100, category Support,
    /// code AdvisorCode.ResourceEvent). The owner gets none.
    /// </summary>
    [GameFact]
    public void Informants()
    {
        foreach (Owner side in new[] { Owner.Alliance, Owner.Empire })
        {
            (GameState? game, Messages? log) = New(side);
            StarSystem s = OwnSystem(game, Owner.Alliance);
            Systems.Informant(game, s);
            var added = log.Update().Where(x => x.Type == MessageType.Informants).ToList();
            if (side == Owner.Alliance)
            { Assert.Empty(added); continue; }
            GameMessage m = Assert.Single(added);
            Assert.Equal((MessageCategory.Support, 3, TextId.InformantsProvideInformation,
                TextId.InformantsProvidedUsInformation, 1000, 1100, AdvisorCode.ResourceEvent, s.Ref),
                (m.Category, m.Kind, m.Title!.Template, m.Body![0].Template, m.Picture, m.Sound, m.AdvisorCode,
                m.Subject));
        }
    }

    /// <summary>
    /// ResourceEvent for the system owner with a live view: resources up / down with the raw-material body rule (any
    /// raw change gives raw body; any increase gives "New Resources"). Disaster with and without destroyed facilities
    /// (lines in destroy order, NaturalDisasterDestroyedFacilities, NaturalDisasterDestroyedUnits and
    /// NaturalDisasterDestroyedResources, none when nothing changed). Category Resource, code
    /// AdvisorCode.ResourceEvent. Not for the other side.
    /// </summary>
    [GameFact]
    public void DisasterAndResources()
    {
        (GameState? game, Messages? log) = New();
        StarSystem s = OwnSystem(game, Owner.Alliance);
        var facilities = s.Contents.Where(x => Family.Of(x.Type) is >= Families.Headquarters
            and < Families.MajorCharacter).Take(2).ToList();
        var a = SideSet.Only(Owner.Alliance);
        List<(GameObject, SideSet)> none = [];
        void Event(bool disaster, int e0, int e1, int r0, int r1, List<(GameObject, SideSet)>? lost = null,
            Owner owner = Owner.Alliance, SideSet? live = null) =>
            game.ResourceTrace!.Add(new(game.Day, s, disaster, owner, live ?? a, e0, e1, r0, r1, lost ?? none));
        Event(false, 5, 6, 3, 3);
        Event(false, 5, 4, 3, 3);
        // Energy loss clamping the raw material: depleted, raw body.
        Event(false, 5, 4, 3, 2);
        Event(false, 5, 5, 3, 4);
        Event(true, 5, 4, 3, 3, [.. facilities.Select(f => (f, a))]);
        Event(true, 5, 5, 3, 3, [(facilities[0], a)]);
        Event(true, 5, 4, 3, 3);
        Event(true, 5, 5, 3, 3);
        Event(false, 5, 6, 3, 3, owner: Owner.Empire, live: SideSet.Both);
        Event(false, 5, 6, 3, 3, live: SideSet.Only(Owner.Empire));
        var added = log.Update().Where(x => x.Type == MessageType.ResourceEvent).ToList();
        Assert.Equal([(TextId.NewResources, TextId.NewSourcesSystemEnergy),
            (TextId.ResourcesDepleted, TextId.OperationsReducedSystemEnergy),
            (TextId.ResourcesDepleted, TextId.OperationsReducedNumberRaw),
            (TextId.NewResources, TextId.NewSourcesRawMaterials),
            (TextId.NaturalDisaster, TextId.NaturalDisasterDestroyedFacilities),
            (TextId.NaturalDisaster, TextId.NaturalDisasterDestroyedUnits),
            (TextId.NaturalDisaster, TextId.NaturalDisasterDestroyedResources)],
            added.Select(x => (x.Title!.Template, x.Body![0].Template)));
        Assert.All(added, x =>
            Assert.Equal((MessageCategory.Resource, 3, AdvisorCode.ResourceEvent, s.Ref),
            (x.Category, x.Kind, x.AdvisorCode, x.Subject)));
        Assert.Equal((1002, 1101), (added[0].Picture, added[0].Sound));
        Assert.Equal((1003, 1102), (added[4].Picture, added[4].Sound));
        Assert.Equal(facilities.Select(f => $"#{Definitions.Resolve(f.Type)!.Common.StringId}"),
            added[4].Body!.Skip(1).Select(b => b.Args[0].Text));
        Assert.All(added[4].Body!.Skip(1), b => Assert.Equal(TextId.NaturalDisasterLine, b.Template));

        // The Sim records its galaxy events: a disaster at a system with resources.
        game.ResourceTrace!.Clear();
        for (int i = 0; i < 200 && game.ResourceTrace.Count == 0; i++)
        {
            Systems.DisasterEvent(game);
        }

        ResourceReport r = Assert.Single(game.ResourceTrace);
        Assert.True(r.Disaster && (r.EnergyNew < r.EnergyOld || r.RawNew < r.RawOld));
        Assert.Equal((r.System.Energy, r.System.RawMaterials, r.System.Owner), (r.EnergyNew, r.RawNew, r.Owner));
    }

    /// <summary>
    /// Repaired: a capital ship repaired (CapitalShipRepaired and AttachedRepairedAllBattle texts with the fleet,
    /// category Fleet, sound 1118, code AdvisorCode.ShipRepaired). A squadron aboard a ship (SquadronFullStrength and
    /// SquadronAttachedReplacedAll texts with the ship's fleet, category Fleet) and in a system (category Defense: the
    /// Defense button lights). Sound 1111 / 1112, code 9. Picture = the object picture.
    /// </summary>
    [GameFact]
    public void Repaired()
    {
        (GameState? game, Messages? log) = New();
        GameObject ship = OwnShip(game, Owner.Alliance);
        var fighters = game.Created.Where(o => o.Owner == Owner.Alliance && Family.Of(o.Type) is >= Families.Fighter
            and < Families.Headquarters && o.Existing).Take(2).ToList();
        GameObject aboard = fighters[0];
        ship.Add(aboard);
        var home = (StarSystem)ship.Container!.Container!;
        home.Add(fighters[1]);
        foreach (GameObject? o in new[] { ship, aboard, fighters[1] })
        {
            o.Damaged = true;
        }

        log.Update();
        foreach (GameObject? o in new[] { ship, aboard, fighters[1] })
        {
            o.Damaged = false;
        }

        var added = log.Update().Where(x => x.Type == MessageType.Repaired).ToList();
        string N(GameObject o) => $"#{Definitions.Resolve(o.Type)!.Common.StringId}";
        GameMessage cap = Assert.Single(added, x => x.Subject == ship.Ref);
        Assert.Equal((MessageCategory.Fleet, 3, TextId.CapitalShipRepaired, TextId.AttachedRepairedAllBattle, 1118,
            AdvisorCode.ShipRepaired, Messages.Picture(game, ship)),
            (cap.Category, cap.Kind, cap.Title!.Template, cap.Body![0].Template, cap.Sound, cap.AdvisorCode,
            cap.Picture));
        Assert.Equal(N(ship), cap.Title.Args[0].Text);
        GameMessage sq = Assert.Single(added, x => x.Subject == aboard.Ref);
        Assert.Equal((MessageCategory.Fleet, TextId.SquadronFullStrength, TextId.SquadronAttachedReplacedAll, 1111,
            AdvisorCode.SquadronFull),
            (sq.Category, sq.Title!.Template, sq.Body![0].Template, sq.Sound, sq.AdvisorCode));
        // P = the ship's fleet for both.
        Assert.Equal(sq.Body[0].Args[1].Text, cap.Body[0].Args[1].Text);
        Assert.EndsWith($" {ship.Container!.Id}", cap.Body[0].Args[1].Text);
        GameMessage def = Assert.Single(added, x => x.Subject == fighters[1].Ref);
        Assert.Equal(MessageCategory.Defense, def.Category);
        Assert.Equal($"#{home.Definition.Common.StringId}", def.Body![0].Args[1].Text);
        Assert.Contains(MessageCategory.Defense, Messages.LitCategories(game));
    }
}
