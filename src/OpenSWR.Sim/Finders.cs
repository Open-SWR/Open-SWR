namespace OpenSWR.Sim;

/// <summary>
/// A finder row: the object (system, fleet, ship, character, or a location for the troop / special-force rows),
/// the row text, and for location rows the count per unit type with "all counted Usable" per type.
/// </summary>
public sealed record FinderRow(GameObject Key, string Text, int[]? Counts = null, bool[]? Usable = null);

/// <summary>
/// Finder row queries, from the player side's views only. Rows are sorted by text, case-insensitive,
/// stable (ties keep build order, which is ascending key for systems). The original compares with `_stricmp`;
/// this uses an ordinal case-insensitive compare (Inferred equivalent).
/// UI only: no state change.
/// </summary>
public static class Finders
{
    /// <summary>
    /// System and fleet finder filters, as the finder window's filter buttons number them: all, the Alliance's, the
    /// Empire's, neutral and explored, not explored.
    /// </summary>
    public const int AllFilter = 1, AllianceFilter = 2, EmpireFilter = 3, NeutralExploredFilter = 4,
        UnexploredFilter = 5;

    // Character row texts (TEXTSTRA ids).
    const int Killed = 34712, Retired = 34713, LocationUnknown = 6293, NameSeparator = 6295,
        CommanderTitle = 34818, AdmiralTitle = 34817, GeneralTitle = 34816;

    static List<FinderRow> Sorted(IEnumerable<FinderRow> rows) => [.. rows.OrderBy(r => r.Text,
        StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// System Finder: every system view of the side (ascending key) with filter AllFilter all, AllianceFilter view
    /// owner Alliance, EmpireFilter owner Empire, NeutralExploredFilter owner Neutral and Explored, UnexploredFilter
    /// not Explored; row text = the name.
    /// </summary>
    public static List<FinderRow> Systems(GameState game, Owner side, int filter, Func<GameObject, string> name) =>
        Sorted(game.Systems.OrderBy(s => s.Key).Where(s =>
        {
            Seen v = Knowledge.See(game, s, side);
            return filter switch
            {
                AllianceFilter => v.Owner == Owner.Alliance,
                EmpireFilter => v.Owner == Owner.Empire,
                NeutralExploredFilter => v.Owner == Owner.Neutral && v.Explored,
                UnexploredFilter => !v.Explored,
                _ => true,
            };
        }).Select(s => new FinderRow(s, name(s))));

    /// <summary>The view parent of an object for side s (real container while own / live).</summary>
    public static GameObject? ViewParent(GameState game, GameObject o, Owner side) =>
        ScreenViews.Sees(o, side) ? o.Container : game.Views.TryGetValue((o, side), out View? v) ? v.Parent : null;

    /// <summary>
    /// Fleet Finder: every view of the side in [8, 16) (fleets) or [20, 28) (<paramref name="ships"/>) that is Existing
    /// with a view parent outside staging; filter AllianceFilter / EmpireFilter = view owner Alliance / Empire.
    /// </summary>
    public static List<FinderRow> Fleets(GameState game, Owner side, bool ships, int filter,
        Func<GameObject, string> name)
    {
        IEnumerable<GameObject> candidates = ships ? game.Created.Where(o => Family.IsCapitalShip(o.Type))
            : game.Fleets;
        return Sorted(candidates.OrderBy(o => o.Key).Select(o => (o, v: ScreenViews.View(game, o, side)))
            .Where(x => x.v.Existing && ViewParent(game, x.o, side) is { } p && p != game.Staging
                && Family.Of(p.Type) != Families.Staging
                && (filter == AllFilter || x.v.Owner == (filter == AllianceFilter ? Owner.Alliance : Owner.Empire)))
            .Select(x => new FinderRow(x.o, name(x.o))));
    }

    /// <summary>Troop types per side, in the order of the count cells.</summary>
    public static readonly uint[][] TroopTypes =
        [[Refs.AllianceArmy, Refs.AllianceFleetRegiment, Refs.MonCalamariRegiment, Refs.SullustanRegiment,
            Refs.WookieeRegiment],
                [Refs.EmpireArmy, Refs.DarkTrooperRegiment, Refs.ImperialFleetRegiment, Refs.Stormtroopers,
                    Refs.WarDroidRegiment]];
    /// <summary>Special-force types per side, in the order of the count cells.</summary>
    public static readonly uint[][] SpecialForceTypes =
        [[Refs.BothanSpies, Refs.Infiltrators, Refs.Guerrillas, Refs.LongprobeRecon],
            [Refs.ImperialCommandos, Refs.EspionageDroids, Refs.NoghriCommandos, Refs.ProbeDroids]];

    /// <summary>
    /// Troop Finder / SpecForces rows: over every system view of the side (ascending key): a row for the system when
    /// it directly holds units of [lo, hi) of side <paramref name="s"/> (Existing), then a row per fleet there of owner
    /// s whose capital ships hold such units (counts summed over its ships). Counts per type of
    /// <paramref name="types"/>; a cell's Usable = every counted unit Usable.
    /// </summary>
    public static List<FinderRow> Locations(GameState game, Owner side, Owner s, uint lo, uint hi, uint[] types,
        Func<GameObject, string> name)
    {
        var rows = new List<FinderRow>();
        FinderRow? Row(GameObject key, List<ViewObject> units)
        {
            units = [.. units.Where(u => u.In(lo, hi) && u.Owner == s)];
            if (units.Count == 0)
            {
                return null;
            }

            return new FinderRow(key, name(key), [.. types.Select(t => units.Count(u => u.Object.Type == t))],
                [.. types.Select(t => units.Where(u => u.Object.Type == t).All(u => u.Usable))]);
        }
        foreach (StarSystem system in game.Systems.OrderBy(x => x.Key))
        {
            List<ViewObject> contents = ScreenViews.Existing(game, system, side);
            if (Row(system, contents) is { } here)
            {
                rows.Add(here);
            }

            foreach (ViewObject fleet in contents.Where(c => c.In(Families.Fleet, Families.Troop) && c.Owner == s))
            {
                var aboard = ScreenViews.Ships(game, fleet.Object, side)
                    .SelectMany(x => ScreenViews.Existing(game, x.Object, side)).ToList();
                if (Row(fleet.Object, aboard) is { } row)
                {
                    rows.Add(row);
                }
            }
        }
        return Sorted(rows);
    }

    /// <summary>
    /// Definition side of a character: 1 when only the Alliance flag is set, 2 when only the Empire flag, else 0.
    /// </summary>
    public static Owner DefinitionSide(Character c) =>
        c.Definition.Alliance != 0 && c.Definition.Empire == 0 ? Owner.Alliance : c.Definition.Empire != 0
            && c.Definition.Alliance == 0 ? Owner.Empire : Owner.None;

    /// <summary>
    /// Personnel Finder characters: every character [48, 60) whose side view is Created and whose definition side is
    /// the filter. Text = name + NameSeparator + location (Destroyed: Killed for DestroyedReason Scrapped,
    /// MaintenanceScrap and ProductionCancelled, else Retired (branch Inferred); else the view parent's name when a
    /// system, capital ship or abode, else LocationUnknown), then " ( status ) " (Captured, on a mission [80, 128)
    /// OnMission, Injury Injured, Enroute; at most one), then " ( command ) " (the commander, admiral or general
    /// title). Injury and command kind are not kept in views: the real values (Inferred).
    /// </summary>
    public static List<FinderRow> Characters(GameState game, Owner side, Owner filter, Func<GameObject, string> name,
        Func<int, string> text) =>
        Sorted(game.Characters.Where(c => Family.Of(c.Type) is >= Families.MajorCharacter and < Families.SpecialForce)
            .OrderBy(c => c.Key)
            .Where(c => DefinitionSide(c) == filter
                && (ScreenViews.Sees(c, side) ? c.Created : game.Views.TryGetValue((c, side), out View? v)
                && v.Created))
            .Select(c => new FinderRow(c, CharacterText(game, side, c, name, text))));

    /// <summary>Finder text of one character row.</summary>
    public static string CharacterText(GameState game, Owner side, Character c, Func<GameObject, string> name,
        Func<int, string> text)
    {
        ViewObject v = ScreenViews.View(game, c, side);
        string location;
        if (v.Destroyed)
        {
            location = text(c.DestroyedReason is DestroyedReason.Scrapped or DestroyedReason.MaintenanceScrap
                or DestroyedReason.ProductionCancelled ? Killed : Retired);
        }
        else
        {
            location = ViewParent(game, c, side) is { } p
            && (p is StarSystem || Family.IsCapitalShip(p.Type)
                || Family.Of(p.Type) is >= Families.Abode and < Families.ConstructionManager)
            ? name(p) : text(LocationUnknown);
        }

        string result = name(c) + text(NameSeparator) + location;
        bool captured = Knowledge.See(game, c, side).Captured;
        int status = captured ? StatusPage.Text.Captured
            : v.Mission is { Kind: >= MissionKind.Diplomacy and <= MissionKind.Pickup } ? StatusPage.Text.OnMission
            : c.Injury != 0 ? StatusPage.Text.Injured : v.Enroute ? StatusPage.Text.Enroute : 0;
        if (status != 0)
        {
            result += " ( " + text(status) + " ) ";
        }

        int? title = c.CommandKind switch
        {
            CommandKind.Commander => CommanderTitle,
            CommandKind.Admiral => AdmiralTitle,
            CommandKind.General => GeneralTitle,
            _ => null,
        };
        if (title is { } t)
        {
            result += " ( " + text(t) + " ) ";
        }

        return result;
    }

    /// <summary>
    /// Type-ahead: the walk keeps a best row and length, starting with the first row and 0; a row
    /// without a first-character match is skipped, a longer case-insensitive common prefix replaces the best, an equal
    /// one keeps the earlier row, a shorter one ends the walk. So a non-empty list always yields a row (the first when
    /// nothing matches); -1 only for an empty text or list. The original folds case by the user's locale. This uses the
    /// invariant case fold, which gives the same result for the install's ASCII text (Inferred).
    /// </summary>
    public static int TypeAhead(IReadOnlyList<FinderRow> rows, string typed)
    {
        if (typed.Length == 0 || rows.Count == 0)
        {
            return -1;
        }

        static char Fold(char c) => char.ToUpperInvariant(c);
        int best = 0;
        int length = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string t = rows[i].Text;
            int n = 0;
            while (n < typed.Length && n < t.Length && Fold(typed[n]) == Fold(t[n]))
            {
                n++;
            }

            if (n == 0)
            {
                continue;
            }

            if (n > length)
            {
                (best, length) = (i, n);
            }
            else if (n < length)
            {
                break;
            }
        }
        return best;
    }

    /// <summary>
    /// Troop Finder go-to: the first Existing regiment directly at a system, or aboard the first capital ship of a
    /// fleet that holds one.
    /// </summary>
    public static GameObject? FirstUnit(GameState game, GameObject location, Owner side, uint lo, uint hi)
    {
        if (location is StarSystem s)
        {
            return ScreenViews.Existing(game, s, side).FirstOrDefault(u => u.In(lo, hi)).Object;
        }

        return ScreenViews.Ships(game, location, side)
            .Select(x => ScreenViews.Existing(game, x.Object, side).FirstOrDefault(u => u.In(lo, hi)).Object)
            .FirstOrDefault(o => o is not null);
    }
}
