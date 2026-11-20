using OpenSWR.Data.Dat;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Transfer (Empire side): a held enemy objective character outside Coruscant moves there with an own character already beside it
/// as escort. A rescue already under way fails once its prisoner leaves the target system, and on Coruscant a rescue team meets
/// the capital's whole garrison.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>Transfer: the prisoners moved, in order of worth.</summary>
    static readonly uint[] TransferOrder = [Refs.Luke, Refs.Mothma, Refs.Han, Refs.Chewbacca];

    /// <summary>
    /// The transfers of one decision: per prisoner that is not on a mission or under way and sits in an own system other than Coruscant,
    /// the strongest free own character in the same system takes it to Coruscant, while the views show no enemy fleet at either end.
    /// </summary>
    void Transfer(GameState game, Known k, HashSet<GameObject> used)
    {
        if (game.Known.Coruscant is not { } capital || capital.Owner != Side || k.Fleets(capital, Enemy).Any()) return;
        foreach (uint r in TransferOrder)
        {
            if (game.Characters.FirstOrDefault(c => c.Ref == r) is not { Captured: true } p || p.Owner != Side || p.OnMission || p.Enroute
                || Missions.Location(p) is not StarSystem at || at == capital || at.Owner != Side || k.Fleets(at, Enemy).Any()) continue;
            var escort = game.Characters.Where(g => Family.Of(g.Type) < Families.SpecialForce && Free(g, used) && Missions.Location(g) == at)
                .OrderByDescending(g => Missions.Enhanced(game, g, SkillIndex.Combat)).ThenBy(g => g.Key).FirstOrDefault();
            if (escort is null) continue;
            Issue(game, new Command(CommandType.Move, Side) { Targets = [(p, GroupMode.Object), (escort, GroupMode.Object)], ArgRef = capital }, used);
        }
    }
}
