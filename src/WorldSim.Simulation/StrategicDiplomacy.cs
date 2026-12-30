using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class StrategicDiplomacy
{
    internal static double Estimate(double own, double other, double intelligence, double draw)
    {
        var error = (draw - .5) * 1.4 * (1 - Math.Clamp(intelligence / 100, 0, 1));
        return Math.Clamp(own / Math.Max(1, own + other * Math.Exp(error)), 0, 1);
    }

    internal static DiplomaticDemand? Negotiate(DisputeState d, CountryState a, CountryState b,
        Dictionary<string, DefenseState> forces, SecurityState security, DateOnly date, double pressure, double draw)
    {
        var prior = d.Politics?.Demand;
        if (pressure < 10 && prior?.Status != "Pending") return null;
        if (d.WarSince != null && d.PeaceOn == null || d.DomesticOpposition != null) return prior;
        if (prior is { Status: "Pending" })
        {
            if (pressure < 25) return prior with { Status = "Withdrawn" };
            if (date < prior.Deadline) return prior;
            var target = prior.Target == a.Id ? a : b;
            var resolve = target.GovernmentSupport / 200 + .25 * (StrategicReview.Last(target)?.Alert ?? 0);
            // The recipient cannot see the issuer's private estimate. Reassess
            // the public claim using only the file available at the deadline.
            var file = IntelligenceCalendar.Service(security, target.Id)?.Assessment(prior.Issuer, date);
            var challenged = file?.Signal == "Claim disputed" && file.On >= prior.Deadline.AddMonths(-2);
            var threat = file is { Personnel: { } people, Readiness: { } readiness } ?
                Estimate(people * (double)readiness, Power(target.Id), 100, .5) : .5;
            // Treat a weak or outdated signal as less informative. An
            // undetected bluff influences the report, never the answer directly.
            threat = .5 + (threat - .5) * ((file?.ConfidenceAt(date) ?? 0) / 100d);
            var credibility = (DiplomaticHistory.Trust(target, prior.Issuer) - 50) / 500;
            var claim = challenged ? -.11 : 0;
            var conceded = .5 * prior.Leverage + .3 * threat + credibility + claim + .4 * draw > .48 + resolve;
            return prior with { Status = conceded ? "Accepted" : "Refused", Challenged = challenged };
        }
        if (pressure < 48 || prior?.Deadline.AddMonths(12) >= date) return prior;
        var (issuer, recipient) = d.AttitudeA <= d.AttitudeB ? (a, b) : (b, a);
        if (StrategicReview.Last(issuer) is not { } policy || policy.Doctrine == "Isolation" && pressure < 76)
            return prior;
        var service = IntelligenceCalendar.Service(security, issuer.Id);
        var brief = service?.Assessment(recipient.Id, date);
        double Power(string id) => forces.GetValueOrDefault(id) is { } f ?
            (f.ActivePersonnel ?? 0) * (double)f.Readiness : 0;
        var estimate = IntelligenceCalendar.PlanningEstimate(brief, recipient.Development?.Observation.Population,
            forces.GetValueOrDefault(issuer.Id)?.ActivePersonnel);
        var odds = Estimate(Power(issuer.Id), estimate.Personnel * estimate.Readiness, brief?.ConfidenceAt(date) ?? 0, draw);
        var leverage = NationalReviewModel.Influence(recipient, issuer.Id);
        if (odds + leverage < .26 && pressure < 78) return prior;
        var request = leverage > .22 ? "Trade concessions" : d.EarlierWars?.Length > 0 ?
            "Respect settlement" : "Stand down";
        var bluff = odds < .52 && odds + leverage >= .24 && pressure > 55 &&
            draw < Math.Clamp(.20 + .35 * (1 - policy.Credibility) + .18 * (issuer.Politics?.Direction?.Escalation ?? 0), 0, .7);
        return new(issuer.Id, recipient.Id, request, date.AddMonths(2), "Pending",
            Math.Min(1, leverage + .4 * policy.Credibility), odds)
        { Bluff = bluff };
    }

    // One patron per contested theatre. Operations draw on an existing defence budget.
    internal static ProxyBacking? Support(DisputeState dispute, CountryState a, CountryState b,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces)
    {
        var domestic = dispute.DomesticOpposition != null;
        var prior = dispute.Politics?.Backing;
        ProxyBacking? best = null;
        foreach (var client in domestic ? new[] { a } : new[] { a, b })
        {
            if (client.Id == dispute.Initiator && WarAccountability.Severe(dispute)) continue;
            foreach (var partner in client.Progress?.Review?.Partners ?? [])
            {
                if (partner.Country == a.Id || partner.Country == b.Id || dispute.Involves(partner.Country) ||
                    !countries.TryGetValue(partner.Country, out var sponsor) || sponsor.Institutions?.HasState != true ||
                    sponsor.Budget?.PaymentArrears > 0 || forces.GetValueOrDefault(sponsor.Id)?.ApprovedMonthlyBudget is not > 0 ||
                    StrategicReview.Last(sponsor) is not { } policy || policy.Doctrine == "Isolation") continue;
                var share = partner.Weight * (1 - NationalPlanning.Stress(sponsor.EconomyReport));
                if (sponsor.Politics?.Direction is { } patron && client.Politics?.Direction is { } recipient)
                    share *= Math.Clamp(1 + patron.ForeignPower * (.52 - patron.ForeignPolicy.Distance(recipient.ForeignPolicy) / 35), .45, 1.5);
                if (share < .06) continue;
                var effort = Math.Min(.025, share * .06);
                if (best != null && best.Effort >= effort) continue;
                best = new(sponsor.Id, client.Id, effort, prior?.Sponsor == sponsor.Id ? prior.Months + 1 : 1);
            }
        }
        return best;
    }

    internal static WorldState Memberships(Scenario scenario, WorldState world)
    {
        if (scenario.ReferenceExperiment || world.Date.Month != 1 || world.Security is not { } security) return world;
        var records = (security.Memberships ?? []).ToBuilder();
        var events = world.Events.ToBuilder();
        var fund = OrganizationPolicy.Roster(scenario, world, "IMF");
        foreach (var body in new[] { "WTO", "IBRD", "IMF" })
        {
            var members = OrganizationPolicy.Roster(scenario, world, body);
            if (members.Count == 0) continue;
            var latest = records.Where(x => x.BodyId == body).GroupBy(x => x.CountryId).ToDictionary(x => x.Key, x => x.Last());
            foreach (var c in world.Countries)
            {
                if (c.Institutions?.HasState != true || StrategicReview.Last(c) is not { } policy) continue;
                var prior = latest.GetValueOrDefault(c.Id);
                var openness = c.Institutions.Practice.Axes.InternationalOpenness;
                var eligible = openness > 35 && c.Society?.Administration >= 32 && c.Progress!.Reputation >= 35 &&
                    (body != "IBRD" || fund.Contains(c.Id));
                var backing = c.Progress!.Review!.Partners.Count(p => members.Contains(p.Country));
                var withdrawal = c.Politics?.Direction?.Isolation ?? 0;
                var willing = withdrawal < .48 && policy.Doctrine != "Isolation" && openness >= 42;
                var draw = RandomEventCalendar.Sample(scenario.EventSeed, world.Date, body, c.Id);
                MembershipStatus? next = null;
                if (members.Contains(c.Id))
                {
                    if (!willing && (openness < 20 && c.Progress.Reputation < 25 || withdrawal > .55 && backing < 4) && draw < .12) next = MembershipStatus.Withdrawn;
                    else if (c.Progress.Reputation < 12 && c.Budget?.PaymentArrears > 0) next = MembershipStatus.Suspended;
                }
                else if (prior?.Status == MembershipStatus.Suspended)
                {
                    if (eligible && c.Budget?.PaymentArrears is not > 0) next = MembershipStatus.Member;
                    else if (prior.EffectiveOn.AddYears(3) <= world.Date && !eligible) next = MembershipStatus.Withdrawn;
                }
                else if (prior?.Status is MembershipStatus.Applicant or MembershipStatus.Recommended)
                {
                    if (!willing) next = MembershipStatus.Withdrawn;
                    else if (eligible && draw < .25 + .16 * backing)
                        next = prior.Status == MembershipStatus.Applicant ? MembershipStatus.Recommended : MembershipStatus.Member;
                }
                else if (willing && draw < .16 + .05 * backing) next = MembershipStatus.Applicant;
                if (next == null) continue;
                var id = $"{world.Date.Year}/{body}/{c.Id}/{next}";
                var reason = $"{body} · {next}";
                records.Add(new(id, body, c.Id, world.Date, next.Value,
                    next == MembershipStatus.Member ? world.Date : prior?.AdmittedOn, reason, "Negotiations", false));
                events.Add(new(id, "membership_review", world.Date, c.Id, null, reason, reason, null));
            }
        }
        return world with { Security = security with { Memberships = records.ToImmutable() }, Events = events.ToImmutable() };
    }
}
