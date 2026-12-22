namespace OpenSWR.Sim.Ai;

internal sealed partial class SwarmStep
{
    Command? PendingMove(GameState game, Fleet fleet) =>
        ai.Outbox.Concat(game.Clock.PendingCommands).FirstOrDefault(c => c.Side == ai.Side
            && c.Type == CommandType.Move && c.Targets.Any(t => t.Target == fleet));

    // Hunt and blockade run before the swarm and can otherwise divert a queued staging partner.
    internal void ClaimQueuedPartners(GameState game, Claims used)
    {
        foreach (Command move in ai.Outbox.Concat(game.Clock.PendingCommands))
        {
            if (move.Side != ai.Side || move.Type != CommandType.Move)
            {
                continue;
            }

            foreach ((GameObject unit, _) in move.Targets)
            {
                if (unit is Fleet fleet && _groups.Any(g => g.Partner == fleet.Ref && g.Staging == move.ArgRef))
                {
                    used.Claim(fleet);
                }
            }
        }
    }
    bool Available(SwarmRound round, Fleet fleet) =>
        ai.Queries.Idle(round.Game, fleet, round.Used)
        && fleet.Container is StarSystem at && at.Owner == ai.Side
        && !ai.Defences.Incomings.ContainsKey(at) && !round.Known.HasFleets(at, ai.Enemy)
        && !ai.Hunt.FleetHunters.Contains(fleet.Ref) && !ai.Hunt.Rallied.ContainsKey(fleet.Ref)
        && !ai.Blockades.FleetRefs.Contains(fleet.Ref);

    static int TravelDays(GameState game, Fleet fleet, StarSystem from, StarSystem to) =>
        Orders.TravelDays(game, from, to, Orders.Speed(game, fleet));

    bool CanLaunchSolo(SwarmRound round, Fleet fleet, StarSystem target, double required) =>
        Orders.TravelDays(round.Game, (StarSystem)fleet.Container!, target, OpenSWRController.ReachSpeed)
            <= OpenSWRController.ReachDays
        && ai.Attacks.CanLaunchSolo(round.Game, round.Known, fleet, target, required);

    static void KeepSolo(AttackGroup group, Fleet fleet)
    {
        group.Fleet = fleet.Ref;
        group.Staging = (StarSystem)fleet.Container!;
        group.Partner = null;
        group.HeldSince = null;
    }

    // Reserve a partner before the remaining idle fleets choose their own targets.
    void TryPair(SwarmRound round, AttackGroup group)
    {
        (GameState game, OpenSWRController.Known known) = (round.Game, round.Known);
        Fleet lead = round.FleetOf(group);
        if (group.Target == Siege)
        {
            group.Partner = null;
            return;
        }
        if (group.Partner is not null || group.Staging is not { } staging
            || lead.Container != staging || !Available(round, lead) || PendingMove(game, lead) is not null
            || !ai.Queries.FreshDefenses(game, group.Target))
        {
            return;
        }

        double required = AttackStep.LaunchMargin * known.Strength(group.Target, ai.Enemy);
        int strength = known.Strength(lead, ai.Side);
        if (strength >= required)
        {
            return;
        }

        var candidates = round.Fleets.Where(f => !ai.Board.Assigned(f) && Available(round, f)
                && PendingMove(game, f) is null && strength + known.Strength(f, ai.Side) >= required)
            .ToList();
        if (candidates.Where(f => CanLaunchSolo(round, f, group.Target, required))
            .OrderBy(f => TravelDays(game, f, (StarSystem)f.Container!, group.Target)).ThenBy(f => f.Key)
            .FirstOrDefault() is { } solo)
        {
            KeepSolo(group, solo);
            return;
        }

        int launchDays = TravelDays(game, lead, staging, group.Target);
        var partners = candidates.Where(f => TravelDays(game, f, staging, group.Target) == launchDays)
            .Select(f => (Fleet: f, Days: TravelDays(game, f, (StarSystem)f.Container!, staging)))
            .Where(p => p.Days <= OpenSWRController.ReachDays)
            .OrderBy(p => p.Days).ThenBy(p => p.Fleet.Key).ToList();
        foreach ((Fleet partner, _) in partners)
        {
            if (partner.Container == staging
                || ai.Desk.Issue(game, OrderDesk.Move(ai.Side, partner, staging), round.Used))
            {
                group.Partner = partner.Ref;
                group.HeldSince = null;
                return;
            }
        }
    }

    void RunPair(SwarmRound round, AttackGroup group, Fleet lead, Fleet? partner)
    {
        (GameState game, OpenSWRController.Known known) = (round.Game, round.Known);
        StarSystem? staging = group.Staging;
        if (partner is null || staging is null || lead.Container != staging || !Available(round, lead)
            || PendingMove(game, lead) is not null)
        {
            _groups.Remove(group);
            return;
        }

        Command? move = PendingMove(game, partner);
        if (ai.Queries.FreshDefenses(game, group.Target))
        {
            double required = AttackStep.LaunchMargin * known.Strength(group.Target, ai.Enemy);
            Fleet? solo = CanLaunchSolo(round, lead, group.Target, required) ? lead : null;
            if (solo is null && move is null && Available(round, partner)
                && CanLaunchSolo(round, partner, group.Target, required))
            {
                solo = partner;
            }
            if (solo is not null)
            {
                KeepSolo(group, solo);
                ai.Attacks.Run(game, known, round.Used, group, [solo]);
                return;
            }
            if (known.Strength(lead, ai.Side) + known.Strength(partner, ai.Side) < required)
            {
                _groups.Remove(group);
                return;
            }
        }

        // Movement reparents a fleet to its destination at departure. Wait for actual arrival.
        if (move is not null && move.ArgRef == staging)
        {
            return;
        }
        if (partner.Container != staging || round.Used.Contains(partner) || move is not null)
        {
            _groups.Remove(group);
            return;
        }
        if (partner.Enroute)
        {
            return;
        }
        if (!Available(round, partner)
            || TravelDays(game, lead, staging, group.Target) != TravelDays(game, partner, staging, group.Target))
        {
            _groups.Remove(group);
            return;
        }
        ai.Attacks.Run(game, known, round.Used, group, [lead, partner]);
    }
}
