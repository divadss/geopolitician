using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private string? WarObstacle(WorldState world, PlayerState player, OfficialMotion motion)
    {
        if (motion.Target is not { } partner || partner == player.Id ||
            !world.Countries.Any(c => c.Id == partner && c.Institutions?.HasState == true) ||
            world.Constitution?.Order?.Status(partner)?.Lost == true) return "Vyberte jiný existující stát.";
        var pending = world.Security!.Preparations?.FirstOrDefault(p => p.Country == player.Id && p.Opponent == partner);
        if (motion.Option == "standDown")
            return pending != null && motion.Region == null && motion.WarRegions == null && motion.Preparation == null &&
                motion.PeaceMode == null && motion.Limits == null ? null : "Tuto přípravu nelze ukončit.";
        if (pending != null && pending.Motion.Id != motion.Id) return "Přípravy proti této zemi už probíhají.";
        if (CommandLaw.DefensiveOnly(world.Countries[_countryIndex[player.Id]]))
            return "Ústava připouští válku pouze při napadení nebo společné obraně.";
        if (CampaignAims.Restricted(world.Countries.First(c => c.Id == player.Id), partner))
            return "Poválečná dohoda omezuje samostatné vyhlašování války.";
        if (world.Security!.Disputes.Any(d => d.Opposes(player.Id, partner))) return "S touto zemí už probíhá válka.";
        if (world.Constitution?.Federations.Any(f => f.Members.Contains(player.Id) && f.Members.Contains(partner)) == true)
            return "Nelze vyhlásit válku členu vlastní federace.";
        if (CampaignAims.Goal(motion.Option) != null)
            return CampaignAims.Validate(_scenario, world, player.Id, partner, motion);
        if (motion.WarRegions != null) return "Tento cíl nepřipouští seznam regionů.";
        if (motion.Option is null or "limited" or "contain")
            return motion.Region == null ? null : "Region lze vybrat jen pro územní cíl.";
        if (motion.Option != "territory") return "Vyberte platný válečný cíl.";
        if (motion.Region is not { } region) return "Vyberte cílový pohraniční region.";
        var border = StateFrontier.Read(_scenario, world, player.Id).With(partner);
        if (border == null || !border.Across.Contains(region)) return "Vybraný region neleží na společné pozemní hranici.";
        return border.TerritorialTargets.Contains(region) ? null :
            "K vybranému regionu nevede volný přechod. Ověřte okupaci, správu a sporná území na obou stranách hranice.";
    }

    private WarObjective? RequestedAim(WorldState world, string actor, OfficialMotion motion) => motion.Option switch
    {
        _ when CampaignAims.Goal(motion.Option) != null => CampaignAims.Create(_scenario, world, actor, motion),
        "territory" => new("Territorial control", motion.Region, 74, 0),
        "contain" => new("Reduce threat", null, 55, 0),
        "limited" => new("Limited action", null, 36, 0),
        _ => null
    };

    private static TerritorialTerm? TerritoryTerm(string clause) => clause switch
    {
        "return" => TerritorialTerm.ReturnControl,
        "civil" => TerritorialTerm.CivilAdministration,
        "cede" => TerritorialTerm.Cede,
        _ => null
    };

    private static int TruceDays(string clause) => clause switch { "week" => 7, "fortnight" => 14, "truce" => 30, _ => 0 };

    private static bool TruceAvailable(WorldState world, DisputeState war) =>
        CeasefireAccords.CanNegotiate(war, world.Countries) &&
        CeasefireAccords.CanPropose(world.Security!.CeasefireOffers ?? [], war, world.Date);

    private static RegionalOccupation? NegotiableArea(WorldState world, string player, DisputeState war,
        string? region, string clause)
    {
        if (region == null) return null;
        var security = world.Security!;
        var area = security.Occupations?.FirstOrDefault(o => o.RegionId == region && o.DisputeId == war.Id &&
            (o.Sovereign == player || o.Controller == player) && o.CanNegotiate(security));
        if (area == null || area.Disrupted && clause != "return" ||
            !war.Battles.Any(b => b.Id == area.BattleId && b.RegionId == region) ||
            security.ContestedControl?.Any(c => c.RegionId == region) == true ||
            security.TerritorialOffers?.Any(t => t.BattleId == area.BattleId && t.SettledOn == null && t.Accepted != false) == true)
            return null;
        return area;
    }

    private static bool ValidPeace(WorldState world, PlayerState player, OfficialMotion motion)
    {
        if (motion.Target == null || motion.Option == null) return false;
        var security = world.Security!;
        var id = player.Id;
        if (motion.Option is "endorse" or "object")
            return motion.Region == null && motion.Talks == null && Guid.TryParse(motion.Target, out var meeting) &&
                security.Network?.Conferences.Any(c => c.Id == meeting && RegionalConferences.CanVote(world, c, id)) == true;
        var war = security.Disputes.FirstOrDefault(w => w.Id == motion.Target && w.Involves(id) &&
            w.WarSince != null && w.PeaceOn == null && w.DomesticOpposition == null);
        if (war == null) return false;
        if (motion.Option == "timing")
            return motion.Region == null && motion.Talks == null && motion.WarSince == war.WarSince &&
                WarTermination.Valid(motion.PeaceMode) &&
                WarTermination.Mode(war, world.Countries.First(c => c.Id == id)) is { } current &&
                (current != motion.PeaceMode || WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true)?.Limits != motion.Limits);
        if (TerritoryTerm(motion.Option) != null)
            return NegotiableArea(world, id, war, motion.Region, motion.Option) != null;
        if (motion.Region != null) return false;
        if (motion.Option == "conference") return motion.Talks == null &&
            security.Network?.Agendas.Any(a => a.Convenor == id && a.Wars.Any(w => w.Id == war.Id) &&
                RegionalConferences.CanConvene(world, a)) == true;
        return TruceDays(motion.Option) > 0 && (id == war.SideA || id == war.SideB) && TruceAvailable(world, war);
    }

    // An NPC government considers its own losses, ability to hold the region
    // and domestic consent. A civil mandate leaves title and taxes untouched.
    private static bool PeaceVote(WorldState world, CountryState government, DisputeState war,
        RegionalOccupation? area, string clause)
    {
        if (government.Institutions?.HasState != true || government.Assembly?.Caretaker == true) return false;
        var policy = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, government.Id);
        var fatigue = policy?.Exhaustion ?? 0;
        var willing = policy?.Willingness ?? 30;
        var strain = Math.Clamp(government.EconomyReport?.Funding?.Stress ?? 0, 0, 1);
        var consent = .45 * willing + .35 * fatigue + 15 * strain + (policy?.OpenToPeace == true ? 14 : 0);
        double value;
        if (area == null)
            value = 33 + consent - TruceDays(clause) * .28 + Math.Min(8, (war.Chronicle?.QuietDays ?? 0) * .35);
        else
        {
            var occupier = government.Id == area.Controller;
            var months = Math.Min(12, Math.Max(0, world.Date.DayNumber - area.Since.DayNumber) / 30d);
            var grip = Math.Clamp(months * 2 - 30 * area.Resistance - 25 * area.ControlLoss - (area.Disrupted ? 35 : 0), -40, 24);
            var aim = policy?.Primary.Region == area.RegionId ? 12 : 0;
            value = (occupier, clause) switch
            {
                (true, "cede") => 81 + grip + aim,
                (true, "civil") => 57 + .32 * consent + grip - aim,
                (true, _) => 15 + consent - grip - aim,
                (false, "return") => 92,
                (false, "civil") => 21 + .78 * consent + .55 * grip - aim,
                _ => consent + grip - aim - 21
            };
        }
        var support = Math.Clamp(value, 0, 100);
        return TreatyBallots.Decide(government, world.Date, area == null ? "Defense" : "Autonomy",
            support, support >= 50, true).Approved;
    }

    private static WorldState RespondToPeace(WorldState world, PlayerState player, OfficialMotion motion, Division division,
        CountryState peer, DisputeState war, RegionalOccupation? area, int previousRound)
    {
        // The player's new wording and the immediate reply are two distinct rounds.
        var round = previousRound + 2;
        if (round > MaxNegotiationRounds) return Minute(world, player, motion, "rejected", "partner", division);
        var clause = motion.Option!;
        var choices = area == null ? new[] { "fortnight", "week" } : new[] { "civil", "return", "cede" };
        var alternative = choices.FirstOrDefault(c => c != clause &&
            (area == null ? TruceDays(c) < TruceDays(clause) : c == "return" || !area.Disrupted) &&
            PeaceVote(world, peer, war, area, c));
        if (alternative == null) return Minute(world, player, motion, "rejected", "partner", division);
        var ledger = world.PlayerStates!;
        var text = new JointProposal(motion.Id, "peace", alternative, peer.Id,
            new(peer.Id, 0, peer.GovernmentTerm, "", "foreign", 0, ""),
            new(player.Id, motion.Mandate, player.Office!.Leader.GovernmentTerm, player.Office.Leader.Form,
                motion.Authority, player.Charter.Chambers, player.Charter.Assent),
            world.Date, LimitDate(world.Date, OfferDays(player.Office!)), round, 0, 100, 0, area?.RegionId, war.Id, war.ActiveWarId ?? war.Id, area?.BattleId);
        var pending = (ledger.Proposals ?? []).Add(text);
        world = world with { PlayerStates = ledger with { Proposals = pending } };
        return Minute(world, player, motion, "countered", alternative, division);
    }

    private WorldState SeekPeace(WorldState world, PlayerState player, OfficialMotion motion, Division division)
    {
        var security = world.Security!;
        var clause = motion.Option!;
        var draft = Text(world, motion.Talks?.Offer);
        var signer = player.Id;
        try
        {
            if (clause is "conference" or "endorse" or "object")
            {
                var meeting = clause == "conference" ? null :
                    security.Network!.Conferences.First(c => c.Id == Guid.Parse(motion.Target!));
                var kind = clause switch { "endorse" => "conference-accept", "object" => "conference-decline", _ => "conference-propose" };
                var session = NegotiateCeasefire(world, new(motion.Id, kind, null,
                    Ceasefire: new(signer, meeting?.Agenda.Wars[0].Id ?? motion.Target!, world.Revision, OfferId: meeting?.Id)));
                return Minute(world with { Security = session.Security, Events = world.Events.AddRange(session.Events) },
                    player, motion, "implemented", clause, division);
            }

            var war = security.Disputes.First(w => w.Id == motion.Target);
            if (clause == "timing")
            {
                if (!ValidPeace(world, player, motion)) return Minute(world, player, motion, "cancelled", "changed");
                world = WarTermination.Set(world, war, world.Countries[_countryIndex[signer]], motion.PeaceMode!, motion.Limits);
                return Minute(world, player, motion, "implemented", "timing", division);
            }
            var area = NegotiableArea(world, signer, war, motion.Region, clause);
            var partner = area != null ? area.Controller == signer ? area.Sovereign : area.Controller :
                war.SideA == signer ? war.SideB : war.SideA;
            if (draft != null && draft.Other(signer) != partner) return Minute(world, player, motion, "cancelled", "changed");
            if (draft == null && world.PlayerStates!.Proposals?.Any(p => p.Topic == "peace" && p.Dispute == war.Id &&
                p.Region == motion.Region && p.Involves(signer) && p.Involves(partner)) == true)
                return Minute(world, player, motion, "failed", "duplicate", division);
            var signed = motion.Talks?.Response == "accept";
            if (!signed && world.PlayerStates!.Find(partner) is { } other &&
                (!other.Retired || other.HasExecutive || area == null && other.Seats?.Any(s => s.Role == "Foreign affairs") == true))
                return OfferTalks(world, player, other, motion, division, episode: war.ActiveWarId ?? war.Id, battle: area?.BattleId);
            if (draft != null) world = RemoveText(world, draft);
            var peer = world.Countries[_countryIndex[partner]];
            if (!signed && !PeaceVote(world, peer, war, area, clause))
                return RespondToPeace(world, player, motion, division, peer, war, area, draft?.Round ?? 0);

            // Validate and commit both halves in the same simulation step.
            // Neither the proposal nor a half-applied transfer is published
            // when the second validation fails.
            var author = signed ? partner : signer;
            var recipient = signed ? signer : partner;
            var id = signed ? draft!.Id : motion.Id;
            WorldState first;
            WorldState both;
            if (area != null)
            {
                first = NegotiatePeace(world, new(id, "peace-propose", null,
                    Peace: new(author, area.RegionId, world.Revision, TerritoryTerm(clause))));
                both = NegotiatePeace(first, new(motion.Id, "peace-accept", null,
                    Peace: new(recipient, area.RegionId, first.Revision, OfferId: id)));
            }
            else
            {
                first = NegotiateCeasefire(world, new(id, "ceasefire-propose", null,
                    Ceasefire: new(author, war.Id, world.Revision, TruceDays(clause))));
                both = NegotiateCeasefire(first, new(motion.Id, "ceasefire-accept", null,
                    Ceasefire: new(recipient, war.Id, first.Revision, OfferId: id)));
            }
            world = world with { Security = both.Security, Events = world.Events.AddRange(first.Events).AddRange(both.Events) };
            if (draft != null && world.PlayerStates!.Find(partner) is { Office: { } government } counterparty)
                world = ReplaceState(world, counterparty with
                {
                    Office = Minuted(government, new(world.Date, motion.Action, "implemented", clause,
                        draft!.Sender.Authority, "foreign", signer)
                    { MotionId = draft.Id })
                });
            return Minute(world, player, motion, "implemented", clause, division);
        }
        catch (InvalidOperationException)
        {
            return Minute(world, player, motion, "failed", "talks", division);
        }
    }
}
