using WorldSim.Core;
using Route = WorldSim.Simulation.DiplomaticFlows.Route;

namespace WorldSim.Simulation;

internal sealed partial class DiplomaticRound
{
    private CountryAssessment? Brief(string observer, string partner) =>
        world.Security is { } security ? IntelligenceCalendar.Service(security, observer)?.Assessment(partner, date) : null;

    // A cabinet can see its own fiscal position and its own imports. It sees
    // an uncertain assessment of its partner, never that partner's open books.
    private double Risk(string observer, string partner)
    {
        var brief = Brief(observer, partner);
        if (brief?.Stability == null) return .35;
        return Math.Clamp((100 - brief.Stability.Value) / 100d * brief.ConfidenceAt(date) / 100 +
            .35 * (1 - brief.ConfidenceAt(date) / 100d) + (brief.Conflicting ? .08 : 0), 0, 1);
    }

    private (Route Route, double Rank)? Consider(Desk desk)
    {
        var c = desk.Country;
        if (!desk.Available || Chair(c.Id) != c.Id || desk.Agenda.Count(n => n.Active) >= desk.Capacity) return null;
        var last = desk.Agenda.MaxBy(n => n.Opened);
        var prior = last?.Opened ?? c.Society?.Office?.Agenda.MaxBy(n => n.Opened)?.Opened ?? scenario.Start;
        var wait = (int)(DrawAt(prior) * (last == null ? 6 : 3));
        if (date < prior.AddMonths((last == null ? 1 : 2) + wait)) return null;

        var goal = c.Development!.Interest;
        var best = double.NegativeInfinity;
        Route? choice = null;
        foreach (var route in candidates[c.Id])
        {
            if (!flows.Material(route) || Occupied(route) || Chair(route.Supplier) == c.Id ||
                !desks.TryGetValue(route.Supplier, out var partner) || !partner.Available ||
                partner.Inbound >= partner.Capacity * 4 || climate.Contains(BilateralDiplomacy.Key(c.Id, route.Supplier))) continue;
            if (desk.Agenda.Any(n => n.Partner == route.Supplier && n.Topic == route.Topic &&
                (n.Active || n.Updated.AddMonths(n.Stage == "Completed" ? 1 : 6) > date))) continue;
            var strategic = goal?.Partner == route.Supplier && goal.Goal == route.Topic;
            var share = flows.Share(route);
            var need = route.Topic switch
            {
                DiplomaticFlows.Food => .32 + Math.Min(.5, c.Development.Observation.Shortfall),
                DiplomaticFlows.Energy => .32 + .5 * (1 - c.Development.Observation.EnergyCoverage),
                DiplomaticFlows.Industry => .25 + .5 * (1 - c.Development.InputCoverage),
                DiplomaticFlows.Aid => .27 + .3 * NationalPlanning.Stress(c.EconomyReport),
                _ => partner.Country.Development!.Innovation > c.Development.Innovation ? .19 : .05
            };
            var rank = need + .42 * share + (strategic ? .6 : 0) +
                .004 * DiplomaticHistory.Affinity(c, partner.Country) - .18 * Risk(c.Id, route.Supplier) -
                (desk.Agenda.Any(n => n.Partner == route.Supplier && n.Active) ? .26 : 0);
            if (rank < best || rank == best && choice.HasValue && Compare(route, choice.Value) >= 0) continue;
            best = rank;
            choice = route;
        }
        return choice is { } selected ? (selected, best) : null;

        double DrawAt(DateOnly on) => RandomEventCalendar.Sample(scenario.EventSeed, on, "diplomatic-review", c.Id);
        static int Compare(Route x, Route y)
        {
            var partner = string.CompareOrdinal(x.Supplier, y.Supplier);
            if (partner != 0) return partner;
            var goal = string.CompareOrdinal(x.Topic, y.Topic);
            return goal == 0 ? Nullable.Compare(x.Carrier, y.Carrier) : goal;
        }
    }

    private Negotiation Propose(Desk desk, Desk other, Route route)
    {
        var buyer = desk.Country;
        var partner = other.Country;
        var topic = route.Topic;
        var pair = BilateralDiplomacy.Key(buyer.Id, partner.Id);
        var forum = forums.GetValueOrDefault(topic);
        var joint = forum != null && forum.Members.Contains(buyer.Id) && forum.Members.Contains(partner.Id);
        var trust = DiplomaticHistory.Trust(buyer, partner.Id);
        var risk = Risk(buyer.Id, partner.Id);
        var standing = DiplomaticHistory.Reliability(partner);
        var reason = risk > .47 ? "Economic concerns prompted stricter terms." :
            trust < 45 ? "Past disagreements prompted stricter terms." :
            standing < 42 ? "The supplier’s record prompted stricter terms." : null;
        var guarded = reason != null;
        var minimum = Math.Clamp(.57 + .21 * flows.Share(route) + .1 * risk - .07 * (trust - 50) / 50, .4, .9);
        var duration = WorldEngine.AgreementMonths(scenario.EventSeed, date, pair, topic);
        var strategic = topic is DiplomaticFlows.Energy or DiplomaticFlows.Industry or DiplomaticFlows.Technology;
        // A sensitive concession may go through a private channel. An open
        // legislature on either side makes secrecy harder to sustain.
        var scrutiny = Scrutiny(buyer, partner);
        var tension = Math.Max(0, -Score(buyer.Id, partner.Id).FromFirst / 100);
        var discreet = strategic && buyer.Society?.Office != null && scrutiny < .85 && trust >= 35 &&
            Draw(pair + topic, "private talks") < (.11 + .32 * tension) * (1 - scrutiny);
        var term = Math.Min(guarded ? Math.Max(6, duration / 2) : duration, flows.FundingWindow(route));
        var terms = new AgreementTerms(flows.Reference(route), route.Carrier, term,
            guarded ? AgreementPerformance.Verified : AgreementPerformance.Ordinary, buyer.Id, discreet);
        var report = Brief(buyer.Id, partner.Id);
        var record = new Negotiation(joint && !discreet ? forum!.Name : "Bilateral talks", topic, partner.Id,
            "Proposal", 1, minimum, date, date, "A strategic interest prompted talks.", "")
        {
            Terms = terms,
            Review = new(report?.On, report?.ConfidenceAt(date), report?.Stability, report?.Conflicting == true,
                trust, standing, reason ?? "The government proposed standard terms.")
        };
        return Publish(buyer.Id, record, null);
    }

    private static double Scrutiny(CountryState a, CountryState b) =>
        Math.Clamp(Math.Max(a.Institutions!.Practice.Axes.ExecutiveChecks, b.Institutions!.Practice.Axes.ExecutiveChecks) / 100, 0, 1);

    private Negotiation Bargain(Desk buyer, Desk supplier, Negotiation file, Route route, AgreementTerms terms)
    {
        var a = buyer.Country;
        var b = supplier.Country;
        var round = file.Round + 1;
        var offer = file.Offer;
        var stage = "In force";
        var reason = "Both delegations accepted the terms.";
        var revised = buyer.Changed || supplier.Changed;
        var forum = file.Confidential ? null : forums.GetValueOrDefault(file.Topic);
        var score = Score(a.Id, b.Id);
        if (terms.ProposedBy == a.Id)
        {
            var headroom = Math.Min(1, flows.Delivered(route) / terms.Reference);
            var confidence = DiplomaticHistory.Trust(b, a.Id);
            var maximum = Math.Clamp(.38 + .002 * (b.Society?.Administration ?? 50) + .002 * confidence +
                .0015 * score.FromSecond + .18 * headroom + .001 * (forum?.Cohesion ?? 0) -
                .10 * Risk(b.Id, a.Id) - .15 * NationalPlanning.Stress(b.EconomyReport) -
                .07 * (b.Politics?.Direction?.Isolation ?? 0) - (buyer.RegimeChanged ? .08 : 0) +
                (terms.Safeguard == AgreementPerformance.Relief ? .045 : 0), .15, .95);
            if (offer > maximum || headroom < offer * .7 || confidence < 24)
            {
                stage = round >= 5 || maximum < .3 || headroom < .25 ? "Declined" : "Counteroffer";
                reason = "The supplier requested a lower minimum and a shorter term.";
                if (stage == "Counteroffer")
                {
                    offer = Math.Max(.2, Math.Min(offer * .92, Math.Min(maximum, headroom)));
                    terms = terms with
                    {
                        ProposedBy = b.Id,
                        Duration = Math.Max(6, terms.Duration * 3 / 4),
                        Safeguard = terms.Safeguard == AgreementPerformance.Verified ?
                            AgreementPerformance.Verified : AgreementPerformance.Relief
                    };
                }
            }
        }
        else
        {
            var floor = .4 + .19 * flows.Share(route) + .1 * Risk(a.Id, b.Id) +
                (terms.Safeguard == AgreementPerformance.Relief ? .04 : 0) +
                (supplier.RegimeChanged ? .08 : 0) - .001 * score.FromFirst;
            if (offer < floor || DiplomaticHistory.Trust(a, b.Id) < 32)
            {
                stage = round >= 5 || floor > offer + .26 ? "Declined" : "Counteroffer";
                reason = "The buyer requested a firmer delivery commitment.";
                if (stage == "Counteroffer")
                {
                    offer += Math.Max(.01, (floor - offer) * .5);
                    terms = terms with { ProposedBy = a.Id, Safeguard = AgreementPerformance.Verified };
                }
            }
        }
        if (stage == "Declined") reason = "The governments could not agree on the level of commitment.";
        if (stage == "Counteroffer" && file.Terms is { } prior)
            terms = terms with
            {
                PreviousOffer = new(file.Updated, prior.ProposedBy,
                file.Offer * prior.Reference, prior.Duration, prior.Safeguard)
            };
        if (stage == "In force") terms = terms with { SignedOn = date };
        if (revised) terms = terms with { ReviewedOn = date };
        return Publish(a.Id, file with
        {
            Stage = stage,
            Updated = date,
            Reason = reason,
            Round = round,
            Terms = terms,
            Offer = Math.Clamp(offer, .1, 1)
        }, file);
    }

    private Negotiation Publish(string requester, Negotiation next, Negotiation? prior)
    {
        if (next.Confidential) return next with { EventId = "" };
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/negotiation/{requester}/{next.Partner}/{next.Topic.Replace(' ', '-')}/{next.Opened:yyyyMMdd}");
        var cause = string.IsNullOrEmpty(prior?.EventId) ? null : prior.EventId;
        events.Add(new(id, "negotiation", date, requester, null, $"{next.Topic} · {next.Stage}",
            next.Reason, cause, PartnerCountryId: next.Partner));
        return next with { EventId = id };
    }
}
