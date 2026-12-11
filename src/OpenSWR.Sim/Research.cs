namespace OpenSWR.Sim;

/// <summary>
/// Side research lines: accrual (research timer), level advance, buildable list. Lines are indexed by the mission kind
/// k (0 ship / shipyard, 1 facility / construction yard, 2 troop / training facility). Research posts no notification,
/// no event and draws nothing.
/// </summary>
public static class Research
{
    /// <summary>Research line of ships (shipyards).</summary>
    public const int ShipLine = (int)ManufacturingKind.Ship;
    /// <summary>Research line of facilities (construction yards).</summary>
    public const int FacilityLine = (int)ManufacturingKind.Construction;
    /// <summary>Research line of troops (training facilities).</summary>
    public const int TroopLine = (int)ManufacturingKind.Training;

    /// <summary>Facility family of each line, indexed by line.</summary>
    static readonly uint[] LineFacilities = [Families.Shipyard, Families.ConstructionYard, Families.TrainingFacility];

    /// <summary>Facility family of line k; any line other than ship and facility gives the troop line's.</summary>
    public static uint FacilityFamily(int k) => LineFacilities[k is ShipLine or FacilityLine ? k : TroopLine];

    /// <summary>
    /// Line k of a manufacturing kind (0 ship, 1 construction, 2 training; the same numbering as the kind).
    /// </summary>
    public static int Line(ManufacturingKind kind) => (int)kind;

    /// <summary>
    /// Candidates of side for facility family f: any SD record whose producer range contains f, with
    /// RefinedMaterialCost != 0 and the side's flag (Alliance or Empire) set.
    /// </summary>
    public static IEnumerable<SdRecord> Candidates(GameState game, Owner side, uint f)
    {
        if (!game.ResearchCandidates.TryGetValue((side, f), out List<SdRecord>? candidates))
        {
            game.ResearchCandidates[(side, f)] = candidates = [.. game.Definitions.SdFiles.SelectMany(x => x.Records)
                .Where(r => r.Common.ProducerFamilyMin <= f && f < r.Common.ProducerFamilyMax
                    && r.Has(SdField.ResearchDifficulty)
                    && r.Get(SdField.RefinedMaterialCost) != 0
                    && r.Get(side == Owner.Alliance ? SdField.Alliance : SdField.Empire) != 0)];
        }

        return candidates;
    }

    /// <summary>
    /// Buildable list: the side's candidates for f with ResearchOrder &lt;= the line's current order. For the
    /// UI and computer player; the sim's command validation never checks research.
    /// </summary>
    public static List<SdRecord> Buildable(GameState game, Owner side, uint f)
    {
        int order = game.Sides[side].ResearchOrder[LineOf(f)];
        return Candidates(game, side, f).Where(r => r.Get(SdField.ResearchOrder) <= order).ToList();
    }

    static int LineOf(uint f)
    {
        int line = Array.IndexOf(LineFacilities, f);
        return line >= 0 ? line : throw new ArgumentOutOfRangeException(nameof(f));
    }

    /// <summary>
    /// Research timer action: over the systems owned by the side in registry order, sum the non-suspended member
    /// facilities of each manager; a system missing one of its three managers aborts with no update. Then
    /// ship, troop, facility points += their sums, each setter running its hook.
    /// </summary>
    public static void Accrue(GameState game, SideState side)
    {
        if (AccrualSums(game, side.Owner) is not { } sums)
        {
            return;
        }
        // The setters never fail for the real sides (the side test is the only check), so all three lines are updated,
        // in the timer's order: ship, troop, facility.
        foreach (int k in new[] { ShipLine, TroopLine, FacilityLine })
        {
            SetPoints(game, side, k, side.ResearchPoints[k] + sums[k]);
        }
    }

    /// <summary>
    /// Points one accrual adds per line k: the non-suspended member facilities of each manager over the side's systems;
    /// null = a system misses a manager (the accrual aborts).
    /// </summary>
    public static int[]? AccrualSums(GameState game, Owner owner)
    {
        int[] sums = new int[3];
        foreach (StarSystem s in game.Systems.Where(s => s.Owner == owner))
        {
            if (s.Managers.Any(m => m is null))
            {
                return null;
            }

            foreach (ManufacturingManager m in s.Managers)
            {
                sums[Line(m.Kind)] += Economy.Members(m).Count(f => !f.Suspended);
            }
        }
        return sums;
    }

    /// <summary>Points setter: on change, writes the value and runs the level-advance hook.</summary>
    public static void SetPoints(GameState game, SideState side, int k, int value)
    {
        if (side.ResearchPoints[k] == value)
        {
            return;
        }

        side.ResearchPoints[k] = value;
        Advance(game, side, k);
    }

    /// <summary>
    /// Next item of line k: the first candidate of the first ResearchOrder above the current one (up to the largest);
    /// null = none left.
    /// </summary>
    public static SdRecord? Next(GameState game, SideState side, int k)
    {
        var candidates = Candidates(game, side.Owner, FacilityFamily(k)).ToList();
        int max = candidates.Count == 0 ? 0 : candidates.Max(r => r.Get(SdField.ResearchOrder));
        SdRecord? next = null;
        for (int o = side.ResearchOrder[k] + 1; o <= max && next is null; o++)
        {
            next = candidates.FirstOrDefault(r => r.Get(SdField.ResearchOrder) == o);
        }

        return next;
    }

    /// <summary>Cost of an item: ResearchDifficulty * CostScale div 100.</summary>
    public static int Cost(SideState side,
        SdRecord item) => item.Get(SdField.ResearchDifficulty) * side.CostScale / 100;

    /// <summary>
    /// Level-advance hook: next item = the first entry of the first order above the current one (up to maxOrder) with
    /// any candidate; cost = difficulty * CostScale div 100. If that entry lies outside families [16, 64) or does not
    /// resolve, the search stops and the hook does nothing (line stuck). No next item sets exhausted (points kept).
    /// Points >= cost set the order to the next item, then points -= cost (the setter re-runs this hook).
    /// </summary>
    static void Advance(GameState game, SideState side, int k)
    {
        SdRecord? next = Next(game, side, k);
        if (next is not null
            && (Family.Of(next.Common.Ref) is not (>= Families.Troop and < Families.Mission)
            || game.Definitions.Resolve(next.Common.Ref) is null))
        {
            return;
        }

        if (next is null)
        {
            side.ResearchExhausted[k] = true;
            return;
        }

        int cost = Cost(side, next);
        if (side.ResearchPoints[k] < cost)
        {
            return;
        }

        side.ResearchOrder[k] = next.Get(SdField.ResearchOrder);
        SetPoints(game, side, k, side.ResearchPoints[k] - cost);
    }
}
