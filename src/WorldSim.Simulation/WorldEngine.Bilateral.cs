using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private const int MaxNegotiationRounds = 6;

    private static bool OneSided(string? clause) => clause is "embargo" or "sanctions" or "lift";

    private static bool ValidDuration(OfficialMotion motion)
    {
        if (motion.Talks == null) return true;
        var reply = motion.Talks;
        if (motion.Action is not ("treaty" or "peace") || OneSided(motion.Option)) return false;
        if (reply.Years != 0 && (motion.Option is not ("transit" or "embassy" or "banking") ||
            reply.Years is not (1 or 3 or 5))) return false;
        if (reply.Share != 100 && (motion.Option != "loan" || reply.Share is not (25 or 50 or 75))) return false;
        return reply.Offer == null ? reply.Response == null : reply.Response is "accept" or "counter";
    }

    private static JointProposal? Text(WorldState world, Guid? id) =>
        id == null ? null : world.PlayerStates?.Proposals?.FirstOrDefault(draft => draft.Id == id);

    private bool CurrentSignature(WorldState world, OfficialSignature signature)
    {
        if (signature.Mandate == 0)
            return world.PlayerStates?.Protected(signature.Country) != true &&
                _countryIndex.TryGetValue(signature.Country, out var foreign) && world.Countries[foreign] is { } peer &&
                peer.GovernmentTerm == signature.Term && peer.Institutions?.HasState == true &&
                peer.Assembly?.Caretaker != true && world.Constitution?.Order?.Status(peer.Id)?.Lost != true;
        if (world.PlayerStates?.Find(signature.Country) is not { InOffice: true, Status: "Founded" or "Cabinet", Office: { } office } player ||
            player.Retired && !player.HasExecutive && player.Seats?.Any(s => s.Role == "Foreign affairs") != true ||
            !_countryIndex.TryGetValue(signature.Country, out var index) ||
            player.Charter.Chambers != signature.Chambers || player.Charter.Assent != signature.Assent ||
            office.Leader.Form != signature.Form || office.Leader.Mandate != signature.Mandate ||
            world.Countries[index].GovernmentTerm != signature.Term || office.Leader.GovernmentTerm != signature.Term ||
            world.Constitution?.Order?.Status(signature.Country)?.Lost == true) return false;
        var regime = world.Countries[index].Institutions?.Government;
        if (regime == null || regime.Authority is RegimeState.Collapse or RegimeState.Occupation) return false;
        return PlayerAuthority.Model(player).Powers.Treaty != Power.Excluded &&
            (signature.Authority != "chamber" && signature.Authority != "diplomacy" ||
                world.Countries[index].Assembly?.Caretaker != true);
    }

    private bool StillOpen(WorldState world, JointProposal draft)
    {
        if (world.Date >= draft.Expires || !CurrentSignature(world, draft.Sender) ||
            !CurrentSignature(world, draft.Recipient)) return false;
        if (draft.Topic == "treaty")
            return !world.Security!.Disputes.Any(w => w.Opposes(draft.Sender.Country, draft.Recipient.Country));
        var war = world.Security!.Disputes.FirstOrDefault(w => w.Id == draft.Dispute &&
            (w.ActiveWarId ?? w.Id) == draft.Episode && w.WarSince != null && w.PeaceOn == null && w.DomesticOpposition == null);
        if (war == null) return false;
        if (draft.Battle == null)
            return draft.Involves(war.SideA) && draft.Involves(war.SideB) && TruceAvailable(world, war);
        var area = NegotiableArea(world, draft.Sender.Country, war, draft.Region, draft.Clause);
        return area != null && area.BattleId == draft.Battle && draft.Involves(area.Controller) && draft.Involves(area.Sovereign);
    }

    private bool MatchesText(WorldState world, PlayerState player, OfficialMotion motion)
    {
        if (!ValidDuration(motion)) return false;
        if (motion.Talks?.Offer is not { } id) return true;
        var draft = Text(world, id);
        if (draft == null || motion.Review >= draft.Expires || draft.Recipient.Country != player.Id || draft.Topic != motion.Action ||
            (draft.Dispute ?? draft.Sender.Country) != motion.Target || !StillOpen(world, draft)) return false;
        var same = motion.Option == draft.Clause && motion.Region == draft.Region && motion.Talks.Years == draft.Years &&
            motion.Talks.Share == draft.Share;
        if (motion.Talks.Response == "accept") return same;
        if (same || draft.Round >= MaxNegotiationRounds) return false;
        if (draft.Topic == "peace") return draft.Region == motion.Region &&
            (draft.Region == null ? TruceDays(motion.Option!) > 0 : motion.Option != null && TerritoryTerm(motion.Option) != null);
        return motion.Option is "embassy" or "banking" or "transit" ||
            motion.Option == "loan" && draft.Clause == "loan" && motion.Talks.Share < draft.Share;
    }

    private static WorldState RemoveText(WorldState world, JointProposal draft)
    {
        var ledger = world.PlayerStates!;
        var remaining = ledger.Proposals!.Value.Remove(draft);
        return world with { PlayerStates = ledger with { Proposals = remaining.IsEmpty ? null : remaining } };
    }

    private static WorldState CloseTalks(WorldState world, JointProposal draft, string outcome, string reason)
    {
        world = RemoveText(world, draft);
        foreach (var signature in new[] { draft.Sender, draft.Recipient })
        {
            if (world.PlayerStates!.Find(signature.Country) is not { Office: { } office } owner) continue;
            var answer = office.Agenda.FirstOrDefault(m => m.Talks?.Offer == draft.Id);
            if (answer != null)
                office = office with { Agenda = [.. office.Agenda.Where(m => m.Talks?.Offer != draft.Id)] };
            office = Minuted(office, new(world.Date, draft.Topic, outcome, reason, signature.Authority,
                "foreign", draft.Other(signature.Country))
            {
                MotionId = signature.Country == draft.Sender.Country ? draft.Id : answer?.Id ?? Guid.Empty
            });
            world = ReplaceState(world, owner with { Office = office });
        }
        return world;
    }

    private WorldState ExpireTalks(WorldState world)
    {
        foreach (var draft in world.PlayerStates?.Proposals ?? [])
            if (!StillOpen(world, draft))
                world = CloseTalks(world, draft, world.Date >= draft.Expires ? "expired" : "cancelled",
                    world.Date >= draft.Expires ? "signature" : "changed");
        return world;
    }

    private (WorldState World, StateReceipt Receipt) RefuseTalks(WorldState world, PlayerState player, PlayerOrder order)
    {
        var draft = Text(world, order.Talks!.Offer);
        var withdraw = order.Talks.Response == "withdraw";
        if (draft == null || !StillOpen(world, draft) || order.Action != draft.Topic || !player.InOffice ||
            (withdraw ? draft.Sender : draft.Recipient).Country != player.Id || order.Policy != null || order.Lobby ||
            order.Value != 0 || order.Region != null || order.Option != null || order.Target != null)
            throw new InvalidOperationException("Nabídka už není platná pro tento úřad.");
        var reason = withdraw ? "withdrawn" : "declined";
        world = CloseTalks(world with { Events = [], Revision = world.Revision + 1 }, draft, reason, draft.Clause);
        return (world, new(order.Id, player.Id, order.Action, world.Date, reason, draft.Clause, order.Mandate));
    }

    private WorldState OfferTalks(WorldState world, PlayerState sender, PlayerState recipient, OfficialMotion motion,
        Division division, double credit = 0, string? episode = null, string? battle = null)
    {
        var drafts = world.PlayerStates!.Proposals ?? [];
        var prior = Text(world, motion.Talks?.Offer);
        var topic = motion.Action;
        var clause = motion.Option!;
        var region = motion.Region ?? (clause == "guarantee" ? sender.Region : null);
        var duplicate = drafts.Any(p => p.Id == motion.Id || p != prior && p.Involves(sender.Id) && p.Involves(recipient.Id) &&
            p.Topic == topic && p.Region == region && (topic == "treaty" || p.Dispute == motion.Target));
        if (duplicate || drafts.Count(p => p.Sender.Country == sender.Id && p != prior) >= 12)
            return Minute(world, sender, motion, "failed", "duplicate", division);
        var power = PlayerAuthority.Powers(world, recipient, world.Countries[_countryIndex[recipient.Id]])
            .FirstOrDefault(a => a.Id == topic);
        if (power == null || !recipient.InOffice || recipient.Office == null)
            return Minute(world, sender, motion, "failed", "mandate", division);
        OfficialSignature Sign(PlayerState player, string authority)
        {
            var leader = player.Office!.Leader;
            return new(player.Id, leader.Mandate, leader.GovernmentTerm, leader.Form, authority, player.Charter.Chambers, player.Charter.Assent);
        }
        var author = Sign(sender, motion.Authority);
        var counterparty = Sign(recipient, power.Authority);
        var applicant = prior != null && prior.Clause == clause ? prior.Applicant : sender.Id;
        var offer = new JointProposal(motion.Id, topic, clause, applicant, author, counterparty,
            world.Date, LimitDate(world.Date, OfferDays(recipient.Office)), (prior?.Round ?? 0) + 1, motion.Talks?.Years ?? 0,
            motion.Talks?.Share ?? 100, credit, region, topic == "peace" ? motion.Target : null, episode, battle);
        if (!StillOpen(world, offer)) return Minute(world, sender, motion, "failed", "mandate", division);
        drafts = prior == null ? drafts.Add(offer) : drafts.Replace(prior, offer);
        world = world with { PlayerStates = world.PlayerStates with { Proposals = drafts } };
        if (prior != null)
        {
            var owner = world.PlayerStates.Find(recipient.Id)!;
            var office = Minuted(owner.Office!, new(world.Date, topic, "counterReceived", clause,
                prior.Sender.Authority, "foreign", sender.Id)
            { MotionId = prior.Id });
            world = ReplaceState(world, owner with { Office = office });
        }
        return Minute(world, sender, motion, prior == null ? "offered" : "countered", clause, division);
    }
}
