using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Finder rows from the player side's views: alphabetical order, troop / special-force counts, personnel text,
/// type-ahead.
/// </summary>
public class FinderTests
{
    static GameDefinitions? _definitions;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);

    static string Name(GameObject o) => o switch
    {
        StarSystem s => $"S{s.Definition.Common.StringId}",
        Character c => $"c{c.Definition.Common.StringId}",
        _ => $"o{o.Id}",
    };

    static GameState Game() => NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 532947196), Definitions);

    /// <summary>
    /// System filters: all, owner 1 / 2 (Alliance / Empire), neutral and explored, unexplored. Rows are sorted by text.
    /// </summary>
    [GameFact]
    public void SystemRows()
    {
        GameState game = Game();
        List<FinderRow> all = Finders.Systems(game, Owner.Alliance, Finders.AllFilter, Name);
        Assert.Equal(game.Systems.Count, all.Count);
        Assert.Equal(all.Select(r => r.Text).Order(StringComparer.OrdinalIgnoreCase), all.Select(r => r.Text));
        List<FinderRow> own = Finders.Systems(game, Owner.Alliance, Finders.AllianceFilter, Name);
        Assert.All(own, r => Assert.Equal(Owner.Alliance, Knowledge.See(game, r.Key, Owner.Alliance).Owner));
        Assert.Contains(own, r => r.Key.Owner == Owner.Alliance);
        List<FinderRow> unexplored = Finders.Systems(game, Owner.Alliance, Finders.UnexploredFilter, Name);
        Assert.All(unexplored, r => Assert.False(Knowledge.See(game, r.Key, Owner.Alliance).Explored));
        Assert.Equal(all.Count, own.Count + Finders.Systems(game, Owner.Alliance, Finders.EmpireFilter, Name).Count
            + Finders.Systems(game, Owner.Alliance, Finders.NeutralExploredFilter, Name).Count
            + unexplored.Count(r => Knowledge.See(game, r.Key, Owner.Alliance).Owner is Owner.Neutral or Owner.None));
    }

    /// <summary>
    /// Fleet rows are Existing views outside staging. Own fleets are listed, unseen enemy fleets are not.
    /// </summary>
    [GameFact]
    public void FleetRows()
    {
        GameState game = Game();
        List<FinderRow> own = Finders.Fleets(game, Owner.Alliance, ships: false, Finders.AllianceFilter, Name);
        Assert.Equal(game.Fleets.Where(f => f.Owner == Owner.Alliance && f.Existing).Cast<GameObject>().ToHashSet(),
            own.Select(r => r.Key).ToHashSet());
        IEnumerable<Fleet> unseen = game.Fleets.Where(f => f.Owner == Owner.Empire
            && !Knowledge.IsLive(f, Owner.Alliance) && !game.Views.ContainsKey((f, Owner.Alliance)));
        var enemy = Finders.Fleets(game, Owner.Alliance, ships: false, Finders.EmpireFilter, Name).Select(r => r.Key).ToHashSet();
        Assert.DoesNotContain(unseen, f => enemy.Contains(f));
        List<FinderRow> ships = Finders.Fleets(game, Owner.Alliance, ships: true, Finders.AllianceFilter, Name);
        Assert.All(ships, r => Assert.True(Family.IsCapitalShip(r.Key.Type)));
        Assert.NotEmpty(ships);
    }

    /// <summary>
    /// Troop rows: one per system with troops, then one per fleet with troops aboard. Five counts in type order.
    /// Usable decides the fill colour of each count box.
    /// </summary>
    [GameFact]
    public void TroopRows()
    {
        GameState game = Game();
        List<FinderRow> rows = Finders.Locations(game, Owner.Alliance, Owner.Alliance, Families.Troop,
            Families.CapitalShip, Finders.TroopTypes[0], Name);
        Assert.NotEmpty(rows);
        foreach (FinderRow r in rows)
        {
            List<GameObject> units = r.Key is StarSystem s
                ? s.Contents.Where(o => Family.IsTroop(o.Type) && o.Owner == Owner.Alliance && o.Existing).ToList()
                : r.Key.Contents.Where(x => Family.IsCapitalShip(x.Type)).SelectMany(x => x.Contents).Where(o =>
                Family.IsTroop(o.Type) && o.Existing).ToList();
            Assert.Equal(Finders.TroopTypes[0].Select(t => units.Count(u => u.Type == t)), r.Counts!);
            Assert.Equal(units.Count, r.Counts!.Sum());
        }
        FinderRow first = rows[0];
        GameObject? unit = Finders.FirstUnit(game, first.Key, Owner.Alliance, Families.Troop, Families.CapitalShip);
        Assert.NotNull(unit);
        Assert.True(Family.IsTroop(unit!.Type));
    }

    /// <summary>
    /// Personnel rows are listed by definition side, so a captured Alliance character stays under Alliance. Checks the
    /// text pieces.
    /// </summary>
    [GameFact]
    public void PersonnelRows()
    {
        GameState game = Game();
        string Text(int id) => $"[{id}]";
        Character leia = game.Known.Leia!;
        List<FinderRow> rows = Finders.Characters(game, Owner.Alliance, Owner.Alliance, Name, Text);
        FinderRow row = Assert.Single(rows, r => r.Key == leia);
        Assert.StartsWith($"c{leia.Definition.Common.StringId}[6295]", row.Text);
        Assert.DoesNotContain(rows, r => Finders.DefinitionSide((Character)r.Key) != Owner.Alliance);
        (leia.Captured, leia.Owner) = (true, Owner.Empire);
        row = Assert.Single(Finders.Characters(game, Owner.Alliance, Owner.Alliance, Name, Text), r => r.Key == leia);
        Assert.Contains(" ( [34630] ) ", row.Text);
        leia.CommandKind = 3;
        Assert.EndsWith(" ( [34816] ) ", Finders.CharacterText(game, Owner.Alliance, leia, Name, Text));
    }

    /// <summary>
    /// Type-ahead picks the row with the longest case-insensitive prefix match, first in list order. The walk stops
    /// when the match gets shorter. Rows whose first character does not match are skipped. If no row matches, the
    /// first row is picked. Empty text picks nothing.
    /// </summary>
    [Fact]
    public void TypeAhead()
    {
        var o = new GameObject(SdRef.Make(Families.CoreSystem, 1), Owner.Neutral, 1);
        List<FinderRow> rows = [new(o, "Alpha"), new(o, "Bespin"), new(o, "Bestine"), new(o, "Corellia")];
        Assert.Equal(1, Finders.TypeAhead(rows, "be"));
        Assert.Equal(2, Finders.TypeAhead(rows, "BESt"));
        Assert.Equal(0, Finders.TypeAhead(rows, "x"));
        Assert.Equal(3, Finders.TypeAhead(rows, "co"));
        Assert.Equal(-1, Finders.TypeAhead([], "x"));
        Assert.Equal(-1, Finders.TypeAhead(rows, ""));
        Assert.Equal(3, Finders.TypeAhead(rows, "cz"));
        // Matching folds case with the invariant culture, so "ec" finds "Ecole".
        Assert.Equal(1, Finders.TypeAhead([new(o, "Alpha"), new(o, "École")], "éc"));
    }
}
