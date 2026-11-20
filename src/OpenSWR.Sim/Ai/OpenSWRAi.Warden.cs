using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Warden (Empire side): each held enemy objective character keeps a guard in its system. The escape key is the prisoner's combat plus
/// espionage minus the average combat of the captor's free characters directly in the system and minus its troops there; a low key gives
/// a low escape chance, and troops alone cannot bring a strong prisoner's key down.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Warden: the prisoners guarded, in order of worth.</summary>
    static readonly uint[] WardenOrder = [Refs.Luke, Refs.Han, Refs.Chewbacca, Refs.Mothma];

    /// <summary>Warden: the highest escape key a guarded prisoner may have (the escape table's low band starts below it).</summary>
    public const int MaxWardenKey = -12;

    /// <summary>
    /// The guards of one decision: a prisoner whose escape key is already at most <see cref="MaxWardenKey"/> keeps its strongest guard there
    /// (used for the decision); else the nearest free own character whose combat alone brings the key that low moves to its system.
    /// </summary>
    void Warden(GameState game, HashSet<GameObject> used)
    {
        foreach (uint r in WardenOrder)
        {
            if (game.Characters.FirstOrDefault(c => c.Ref == r) is not { Captured: true } p || p.Owner != Side || p.OnMission || p.System is not { } at) continue;
            var there = at.Contents.OfType<Character>().Where(g => g.Owner == Side && g.Usable && !g.Captured && Family.Of(g.Type) < Families.SpecialForce).ToList();
            if (there.Count > 0 && Prisoners.EscapeKey(game, p) <= MaxWardenKey)
            {
                used.Add(there.OrderByDescending(g => Missions.Enhanced(game, g, SkillIndex.Combat)).ThenBy(g => g.Key).First());
                continue;
            }
            int troops = at.Contents.Count(x => Family.IsTroop(x.Type) && x.Usable && x.Owner == Side);
            int need = Missions.Enhanced(game, p, SkillIndex.Combat) + Missions.Enhanced(game, p, SkillIndex.Espionage) - troops - MaxWardenKey;
            var guard = game.Characters.Where(g => Family.Of(g.Type) < Families.SpecialForce && Free(g, used) && Missions.Enhanced(game, g, SkillIndex.Combat) >= need)
                .OrderBy(g => Orders.TravelDays(game, (StarSystem)Missions.Location(g)!, at, Orders.Speed(game, g))).ThenBy(g => g.Key).FirstOrDefault();
            if (guard is not null) Issue(game, Move(Side, guard, at), used);
        }
    }
}
