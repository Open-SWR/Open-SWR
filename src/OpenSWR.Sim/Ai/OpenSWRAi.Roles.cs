namespace OpenSWR.Sim.Ai;

/// <summary>Unit roles.</summary>
public enum UnitRole
{
    // Capital ships.

    /// <summary>Space fire against capital ships.</summary>
    Line,
    /// <summary>Space fire against fighters.</summary>
    Screen,
    /// <summary>Hull and shields.</summary>
    Durability,
    /// <summary>Fighter capacity.</summary>
    Carrier,
    /// <summary>Troop capacity.</summary>
    Transport,
    /// <summary>Bombardment.</summary>
    Bombard,
    /// <summary>Hyperdrive speed: the negated hyperdrive rating, so higher is faster.</summary>
    Speed,

    // Fighters.

    /// <summary>Space fire against fighters.</summary>
    Interceptor,
    /// <summary>Space fire and torpedoes against capital ships, and bombardment.</summary>
    Bomber,
    /// <summary>Total attack strength times shields.</summary>
    Superiority,

    // Troops.

    /// <summary>Defence and bombardment defence.</summary>
    Garrison,
    /// <summary>Attack strength.</summary>
    Assault,

    // Defence facilities.

    /// <summary>Attack strength.</summary>
    Gun,
    /// <summary>Shield strength.</summary>
    Shield,
    /// <summary>Bombardment defence.</summary>
    BombardDefence,
}

/// <summary>The kind a unit's roles compare within.</summary>
public enum UnitKind
{
    /// <summary>Capital ships.</summary>
    CapitalShip,
    /// <summary>Fighters.</summary>
    Fighter,
    /// <summary>Troops.</summary>
    Troop,
    /// <summary>Defence facilities.</summary>
    Defence,
}

/// <summary>
/// One unit type's roles: the scores per maintenance point, the main role, the flags, and whether another unit of its
/// kind dominates it.
/// </summary>
public sealed record UnitRoles(
    uint Type, UnitKind Kind, int Maintenance, IReadOnlyDictionary<UnitRole, double> Scores, UnitRole Main,
    bool Interdictor, bool NeedsCarrier, bool Dominated)
{
    /// <summary>The score in a role (0 for a role the unit has no score in).</summary>
    public double this[UnitRole role] => Scores.TryGetValue(role, out double score) ? score : 0;
}

/// <summary>
/// Role scores from the definitions' stats only (never names or SdRefs),
/// weighted the way the automatic battle engine and the combat rules use the stats:
/// <list type="bullet">
/// <item>Space fire: a unit fires one arc (the arc with the largest weighted sum against the target kind); its rate is
/// its weapon
/// rate (ships: WeaponRechargeRate; fighters: 3.751 x squadron size) x the arc's weighted share. Against ships: laser x
/// 0.167,
/// ion x 1, turbolaser x 1; against fighters: laser x 1, turbolaser x 0.5, ion x 0, times the attacker / target agility
/// ratio.
/// So anti-ship = rate x (0.167 L + I + T) / (L + I + T), anti-fighter = rate x (L + 0.5 T) / (L + I + T), each on its
/// best arc;
/// the gun count matters only through the shares.</item>
/// <item>Torpedoes (value x squadron size, x 0.5333) hit only ships whose shields are down; fighter bombardment is a
/// separate field.</item>
/// <item>Durability = hull + shield + 20 x shield recharge (shields restore every battle step; 20 steps Inferred).
/// Damage control is strategic repair, not used in battle: left out.</item>
/// <item>Bombardment: ship bombard field (+ fighters' field); defence ion cannons and guns fire at the bombarding ships,
/// planetary shields subtract from the shots. Assault: every Usable defence facility fires at the landing troops with
/// chance attack / GeneralParam.AssaultFireDivisor; troop duels compare the attacker's attack with the defender's
/// defence.
/// Planetary defences take no part in the space battle.</item>
/// </list>
/// </summary>
public static class Roles
{
    static readonly UnitRole[] ShipRoles =
    [
        UnitRole.Line, UnitRole.Screen, UnitRole.Durability, UnitRole.Carrier, UnitRole.Transport, UnitRole.Bombard,
        UnitRole.Speed,
    ];
    static readonly UnitRole[] FighterRoles = [UnitRole.Interceptor, UnitRole.Bomber, UnitRole.Superiority];
    static readonly UnitRole[] TroopRoles = [UnitRole.Garrison, UnitRole.Assault];
    static readonly UnitRole[] DefenceRoles = [UnitRole.Gun, UnitRole.Shield, UnitRole.BombardDefence];

    /// <summary>
    /// The roles a main role is chosen from: ships line, screen,
    /// carrier, transport (bombardment, interdiction, durability and speed are capabilities); defences gun and shield
    /// (bombardment
    /// defence likewise).
    /// </summary>
    public static IReadOnlyList<UnitRole> MainRoles(UnitKind kind) => kind switch
    {
        UnitKind.CapitalShip => [UnitRole.Line, UnitRole.Screen, UnitRole.Carrier, UnitRole.Transport],
        UnitKind.Defence => [UnitRole.Gun, UnitRole.Shield],
        _ => Of(kind),
    };

    /// <summary>
    /// The ship roles dominance compares: the space scores and the capacities that fill a doctrine need (bombardment
    /// and interdiction only protect).
    /// </summary>
    static readonly UnitRole[] ShipDominance =
    [
        UnitRole.Line, UnitRole.Screen, UnitRole.Durability, UnitRole.Speed, UnitRole.Carrier, UnitRole.Transport,
    ];

    /// <summary>
    /// Carrier or transport is a ship's main role only when its line and screen scores are both below this share of the
    /// median of
    /// the side's ships of similar maintenance (0.5 to 2 times this unit's maintenance).
    /// </summary>
    public const double CapacityRoleBelow = 0.5;

    /// <summary>The roles a kind compares in.</summary>
    public static IReadOnlyList<UnitRole> Of(UnitKind kind) => kind switch
    {
        UnitKind.CapitalShip => ShipRoles,
        UnitKind.Fighter => FighterRoles,
        UnitKind.Troop => TroopRoles,
        _ => DefenceRoles,
    };

    /// <summary>
    /// The kind of a unit type: capital ships except the Death-Star class (it has its own rules: none), fighters,
    /// troops, defence facilities except the Death Star shield.
    /// </summary>
    public static UnitKind? KindOf(uint type) => Family.Of(type) switch
    {
        >= Families.CapitalShip and < Families.DeathStar => UnitKind.CapitalShip,
        >= Families.Fighter and < Families.Headquarters => UnitKind.Fighter,
        >= Families.Troop and < Families.CapitalShip => UnitKind.Troop,
        >= Families.IonCannon and < Families.Shipyard and not Families.DeathStarShield => UnitKind.Defence,
        _ => null,
    };

    static double Share(
        SdRecord definition,
        (SdField Turbolaser, SdField Ion, SdField Laser) arc,
        double laser,
        double ion,
        double turbo)
    {
        double turbolasers = (uint)definition.Get(arc.Turbolaser),
            ions = (uint)definition.Get(arc.Ion),
            lasers = (uint)definition.Get(arc.Laser);
        double guns = lasers + ions + turbolasers;
        return guns <= 0 ? 0 : (laser * lasers + ion * ions + turbo * turbolasers) / guns;
    }

    // Engine arc order fore, starboard, aft, port; each arc's turbolaser / ion / laser triple.
    static readonly (SdField Turbolaser, SdField Ion, SdField Laser)[] Arcs =
    [
        (SdField.ForeTurbolaser, SdField.ForeIonCannon, SdField.ForeLaserCannon),
        (SdField.StarboardTurbolaser, SdField.StarboardIonCannon, SdField.StarboardLaserCannon),
        (SdField.AftTurbolaser, SdField.AftIonCannon, SdField.AftLaserCannon),
        (SdField.PortTurbolaser, SdField.PortIonCannon, SdField.PortLaserCannon),
    ];

    /// <summary>Laser weight against a ship (the engine's laser-versus-ship factor, rounded).</summary>
    const double LaserVsShipWeight = 0.167;
    /// <summary>Weapon rate per fighter of a squadron (the engine's fighter weapon rate, rounded).</summary>
    const double FighterWeaponRate = 3.751;
    /// <summary>Weight of a fighter's torpedo (the engine's torpedo factor, rounded).</summary>
    const double TorpedoWeight = 0.5333;
    /// <summary>Battle steps whose shield recharge counts in the durability score.</summary>
    const double ShieldRechargeSteps = 20.0;

    /// <summary>The best arc's weighted share against ships: lasers weakened, ion cannons and turbolasers full.</summary>
    static double AntiShipShare(SdRecord definition) => BestShare(definition, LaserVsShipWeight, 1, 1);

    /// <summary>The best arc's weighted share against fighters: lasers full, turbolasers half, no ion cannons.</summary>
    static double AntiFighterShare(SdRecord definition) => BestShare(definition, 1, 0, 0.5);

    /// <summary>
    /// The weighted share of the best arc against a target kind (the arc the engine picks: largest weighted sum).
    /// </summary>
    static double BestShare(SdRecord definition, double laser, double ion, double turbo)
    {
        (SdField, SdField, SdField)? best = null;
        double top = 0;
        foreach ((SdField Turbolaser, SdField Ion, SdField Laser) arc in Arcs)
        {
            double sum = laser * (uint)definition.Get(arc.Laser)
                + ion * (uint)definition.Get(arc.Ion)
                + turbo * (uint)definition.Get(arc.Turbolaser);
            if (sum > top)
            {
                (best, top) = (arc, sum);
            }
        }
        return best is { } bestArc ? Share(definition, bestArc, laser, ion, turbo) : 0;
    }

    /// <summary>The raw role scores of a type (not per maintenance), or null for a type without roles.</summary>
    public static Dictionary<UnitRole, double>? RawScores(GameState game, uint type)
    {
        if (KindOf(type) is not { } kind || game.Definitions.Resolve(type) is not { } definition)
        {
            return null;
        }

        int Sd(SdField field) => definition.GetOrZero(field);
        var scores = new Dictionary<UnitRole, double>();
        switch (kind)
        {
            case UnitKind.CapitalShip:
                double wrr = Sd(SdField.WeaponRechargeRate);
                scores[UnitRole.Line] = wrr * AntiShipShare(definition);
                scores[UnitRole.Screen] = wrr * AntiFighterShare(definition);
                scores[UnitRole.Durability] = Sd(SdField.Hull) + Sd(SdField.ShieldStrength)
                    + ShieldRechargeSteps * Sd(SdField.ShieldRechargeRate);
                scores[UnitRole.Carrier] = Sd(SdField.FighterCapacity);
                scores[UnitRole.Transport] = Sd(SdField.TroopCapacity);
                scores[UnitRole.Bombard] = Sd(SdField.Bombardment);
                // The hyperdrive rating is larger for a slower ship: negated so a higher score is faster, like every
                // other role. A ship without any hyperdrive is the slowest.
                int hyperdrive =
                    Sd(SdField.Hyperdrive) != 0 ? Sd(SdField.Hyperdrive) : Sd(SdField.HyperdriveIfDamaged);
                scores[UnitRole.Speed] = hyperdrive != 0 ? -hyperdrive : double.MinValue;
                break;
            case UnitKind.Fighter:
                double squad = Math.Max(1, Sd(SdField.SquadronSize));
                double rate = FighterWeaponRate * squad;
                scores[UnitRole.Interceptor] =
                    rate * AntiFighterShare(definition) * Math.Max(1, Sd(SdField.Maneuverability));
                scores[UnitRole.Bomber] = rate * AntiShipShare(definition)
                    + Sd(SdField.Torpedoes) * squad * TorpedoWeight
                    + Sd(SdField.FighterBombardment);
                scores[UnitRole.Superiority] =
                    (int)(game.Definitions.Fighter(type)?.TotalAttackStrength ?? 0)
                    * Math.Max(1, Sd(SdField.ShieldStrength) * squad);
                break;
            case UnitKind.Troop:
                scores[UnitRole.Garrison] = Sd(SdField.TroopDefenseStrength) + Sd(SdField.TroopBombardmentDefense);
                // Per troop, not per maintenance (Compute): a landing is limited by troop places, one duel per troop.
                scores[UnitRole.Assault] = Sd(SdField.TroopAttackStrength);
                break;
            default:
                scores[UnitRole.Gun] = Sd(SdField.DefenseAttackStrength);
                scores[UnitRole.Shield] = Sd(SdField.DefenseShieldStrength);
                scores[UnitRole.BombardDefence] = Sd(SdField.FacilityBombardmentDefense);
                break;
        }
        return scores;
    }

    /// <summary>
    /// The roles of the given types: scores per maintenance point (maintenance 0 counts as 1; Speed is a rating, not
    /// divided),
    /// each type's main role = its highest score relative to the best other given type of its kind in that role, and
    /// dominated =
    /// another type of the kind, of no more maintenance, at least as good in every compared role and better in one
    /// (ships: line, screen, durability, speed,
    /// carrier, transport; a ship with interdiction or bombardment is never dominated by one without).
    /// </summary>
    public static Dictionary<uint, UnitRoles> Compute(GameState game, IEnumerable<uint> types)
    {
        var raw = new Dictionary<uint, RawUnit>();
        foreach (uint type in types.Distinct().Order())
        {
            if (RawScores(game, type) is not { } scores || game.Definitions.Resolve(type) is not { } definition)
            {
                continue;
            }

            UnitKind kind = KindOf(type)!.Value;
            int maintenance = game.MaintenanceCost(type);
            foreach (UnitRole role in scores.Keys.ToList())
            {
                if (role is not (UnitRole.Speed or UnitRole.Assault))
                {
                    scores[role] /= Math.Max(1, maintenance);
                }
            }

            bool interdictor = kind == UnitKind.CapitalShip && definition.Get(SdField.InterdictionStrength) > 0;
            bool needsCarrier = kind == UnitKind.Fighter
                && definition.Get(SdField.Hyperdrive) == 0
                && definition.Get(SdField.HyperdriveIfDamaged) == 0;
            raw[type] = new(kind, maintenance, scores, interdictor, needsCarrier);
        }
        var result = new Dictionary<uint, UnitRoles>();
        foreach ((uint type, RawUnit unit) in raw)
        {
            var mates = raw.Where(e => e.Value.Kind == unit.Kind).ToList();
            UnitRole main = MainRole(type, unit, mates);
            bool dominated = IsDominated(type, unit, mates);
            result[type] = new(
                type, unit.Kind, unit.Maintenance, unit.Scores, main, unit.Interdictor, unit.NeedsCarrier, dominated);
        }
        return result;
    }

    /// <summary>A type's kind, maintenance, scores per maintenance point and flags, before the roles are compared.</summary>
    sealed record RawUnit(
        UnitKind Kind,
        int Maintenance,
        Dictionary<UnitRole, double> Scores,
        bool Interdictor,
        bool NeedsCarrier);

    /// <summary>
    /// A type's main role: its highest score relative to the best other type of its kind (<paramref name="mates"/>,
    /// the type included); a capital ship weak in both line and screen with capacity is placed as carrier or transport.
    /// </summary>
    static UnitRole MainRole(uint type, RawUnit unit, List<KeyValuePair<uint, RawUnit>> mates)
    {
        // Relative to the best of the other units of the kind (a unit that leads two roles is placed by its larger
        // lead).
        double Rel(UnitRole role)
        {
            double own = unit.Scores[role];
            double best = mates.Where(e => e.Key != type).Select(e => e.Value.Scores[role]).DefaultIfEmpty(0).Max();
            return own <= 0 ? 0 : best <= 0 ? double.MaxValue : own / best;
        }
        // The median of the kind's units of similar maintenance ( x 0.5 to x 2, this unit included).
        double Median(UnitRole role)
        {
            var band = mates
                .Where(e => e.Value.Maintenance * 2 >= unit.Maintenance
                    && e.Value.Maintenance <= 2 * unit.Maintenance)
                .Select(e => e.Value.Scores[role])
                .Order()
                .ToList();
            return band.Count == 0
                ? 0
                : band.Count % 2 == 1
                    ? band[band.Count / 2]
                    : (band[band.Count / 2 - 1] + band[band.Count / 2]) / 2;
        }
        IReadOnlyList<UnitRole> candidates = MainRoles(unit.Kind);
        if (unit.Kind == UnitKind.CapitalShip)
        {
            candidates = unit.Scores[UnitRole.Line] < CapacityRoleBelow * Median(UnitRole.Line)
                && unit.Scores[UnitRole.Screen] < CapacityRoleBelow * Median(UnitRole.Screen)
                && (unit.Scores[UnitRole.Carrier] > 0 || unit.Scores[UnitRole.Transport] > 0)
                ? [UnitRole.Carrier, UnitRole.Transport] : [UnitRole.Line, UnitRole.Screen];
        }

        return candidates.OrderByDescending(Rel).First();
    }

    /// <summary>
    /// Dominated: another type of the kind, of no more maintenance, at least as good in every compared role and better
    /// in one (an interdictor or a bombarding ship only by one with the same ability).
    /// </summary>
    static bool IsDominated(uint type, RawUnit unit, List<KeyValuePair<uint, RawUnit>> mates)
    {
        IReadOnlyList<UnitRole> compared = unit.Kind == UnitKind.CapitalShip ? ShipDominance : Of(unit.Kind);
        // Never by a dearer unit (it may not fit).
        return mates.Any(e => e.Key != type && e.Value.Maintenance <= unit.Maintenance
            && compared.All(role => e.Value.Scores[role] >= unit.Scores[role])
            && compared.Any(role => e.Value.Scores[role] > unit.Scores[role])
            && (!unit.Interdictor || e.Value.Interdictor)
            && (unit.Kind != UnitKind.CapitalShip
                || unit.Scores[UnitRole.Bombard] <= 0
                || e.Value.Scores[UnitRole.Bombard] > 0));
    }

    /// <summary>Every type of the side's definitions (Alliance / Empire field set) of the kinds with roles.</summary>
    public static IEnumerable<uint> SideTypes(GameState game, Owner side)
    {
        GameDefinitions definitions = game.Definitions;
        bool Mine(uint alliance, uint empire) => side == Owner.Alliance ? alliance != 0 : empire != 0;
        return definitions.CapitalShips.Where(r => Mine(r.Alliance, r.Empire)).Select(r => r.Common.Ref)
            .Concat(definitions.Fighters.Where(r => Mine(r.Alliance, r.Empire)).Select(r => r.Common.Ref))
            .Concat(definitions.Troops.Where(r => Mine(r.Alliance, r.Empire)).Select(r => r.Common.Ref))
            .Concat(definitions.DefenseFacilities.Where(r => Mine(r.Alliance, r.Empire)).Select(r => r.Common.Ref))
            .Where(t => KindOf(t) is not null);
    }
}
