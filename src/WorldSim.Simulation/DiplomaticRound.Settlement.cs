using WorldSim.Core;
using Route = WorldSim.Simulation.DiplomaticFlows.Route;

namespace WorldSim.Simulation;

internal sealed partial class DiplomaticRound
{
    private Negotiation Advance(Desk buyer, Desk supplier, Negotiation file)
    {
        if (file.Updated >= date) return file;
        var a = buyer.Country;
        var b = supplier.Country;
        var pair = BilateralDiplomacy.Key(a.Id, b.Id);
        var blocked = !buyer.Available || !supplier.Available || climate.Contains(pair);
        if (file.Terms == null)
        {
            // Migrate only from observed flows. Never award trust for an old
            // obligation whose past fulfilment cannot be established.
            var match = candidates[a.Id].Where(r => r.Supplier == b.Id && r.Topic == file.Topic)
                .OrderByDescending(flows.Delivered).ThenBy(r => r.Carrier).FirstOrDefault();
            var volume = flows.Delivered(match);
            if (volume < 1e-8 || blocked)
                return Publish(a.Id, file with
                {
                    Stage = "Suspended",
                    Updated = date,
                    Reason = "The parties could not verify a delivery baseline."
                }, file);
            var active = file.Stage == "In force";
            var migrated = new AgreementTerms(volume, match.Carrier,
                WorldEngine.AgreementMonths(scenario.EventSeed, date, pair, file.Topic),
                AgreementPerformance.Ordinary, a.Id, false, active ? date : null, ReviewedOn: date);
            file = file with { Terms = migrated };
            if (active) return file;
        }
        var terms = file.Terms!;
        var route = new Route(a.Id, b.Id, file.Topic, terms.Carrier);
        var disclosed = !blocked && file.Confidential && Exposed(buyer, supplier, file);
        if (disclosed)
        {
            terms = terms with { DisclosedOn = date };
            file = file with { Terms = terms };
            buyer.Record(-1.5);
            supplier.Record(-1.5);
        }
        if (file.Stage != "In force")
        {
            if (blocked)
                return Publish(a.Id, file with
                {
                    Stage = "Suspended",
                    Updated = date,
                    Reason = "Diplomatic channels closed."
                }, file);
            var round = Bargain(buyer, supplier, file, route, terms);
            if (disclosed) Reveal(round, buyer, supplier);
            return round;
        }

        var floor = AgreementPerformance.Instalment(file.Topic, terms, file.Offer);
        var volumeNow = flows.Delivered(route);
        var reducedCapacity = !supplier.Available || flows.Available(route) + 1e-8 * floor < floor ||
            b.Budget?.PaymentArrears > 0 || NationalPlanning.Stress(b.EconomyReport) > .55 ||
            b.Development?.Observation.EnergyCoverage < .75 ||
            world.Security?.Disputes.Any(w => w.WarSince != null && w.PeaceOn == null && w.Involves(b.Id)) == true;
        var changed = buyer.Changed || supplier.Changed;
        // Only a deliberate policy decision counts as a breach. Failure to
        // observe cargo, even when other exports continue, is not proof of intent.
        var withdrawn = !blocked && !reducedCapacity && terms.Months + 1 < terms.Duration &&
            (supplier.Changed || volumeNow < floor && terms.Delay > 0) &&
            Withdraw(buyer, supplier, file, Score(a.Id, b.Id).FromSecond);
        var settled = AgreementPerformance.Settle(terms, floor, volumeNow, date, reducedCapacity, withdrawn, blocked);
        if (file.Topic != DiplomaticFlows.Technology && DiplomaticHistory.Trust(a, b.Id) >= 38 && Score(a.Id, b.Id).FromFirst >= -25)
            settled = AgreementPerformance.Amend(terms, settled, file.Offer, date);
        var amended = settled.AmendedOn == date;
        if (changed) settled = settled with { ReviewedOn = date };
        var stage = AgreementPerformance.Outcome(settled);
        var alarm = settled.Outcome != terms.Outcome && settled.Outcome is "In arrears" or "Capacity loss" or "Made good" or "Relief applied";
        var significant = stage != file.Stage || changed || disclosed || alarm || amended;
        var reason = settled.Outcome switch
        {
            "Suspended" => "Diplomatic channels closed.",
            "Completed" => "The agreed deliveries were verified.",
            "Incomplete" => "The outstanding deliveries could not be made up.",
            "Repudiation" => "The supplier chose to withdraw despite available capacity.",
            "Relief applied" => "The emergency clause reduced this instalment.",
            "Capacity loss" when amended => "Both sides lowered future minimums. Existing arrears remain due.",
            "Capacity loss" => "The supplier reported a loss of capacity.",
            "In arrears" => "The agreed minimum was not delivered.",
            "Made good" => "The supplier made up the missing deliveries.",
            _ when changed => "The new administration upheld the agreement.",
            _ when disclosed => "A confidential agreement became public.",
            _ => file.Reason
        };
        var next = file with { Stage = stage, Terms = settled };
        if (significant)
            next = Publish(a.Id, next with { Round = file.Round + 1, Updated = date, Reason = reason }, file);
        if (disclosed) Reveal(next, buyer, supplier);
        var influence = .65 + Math.Min(.85, flows.Share(route));
        void Remember(string kind, double impact, int months) =>
            Note(buyer, b.Id, kind, file.Topic, impact * influence, months, next.EventId, confidential: next.Confidential);

        switch (settled.Outcome)
        {
            case "Completed":
                Remember("Agreement fulfilled", 5 * (1 - (double)settled.Excused / settled.Months), 30);
                if (!next.Confidential) supplier.Record(2.5, true);
                Note(supplier, a.Id, "Reliable partner", file.Topic, 1, 18, next.EventId, confidential: next.Confidential);
                break;
            case "Repudiation":
                Remember("Repudiation", -14, 72);
                if (!next.Confidential) supplier.Record(-7, false);
                break;
            case "Suspended":
                Remember("Interrupted contacts", -1, 9);
                break;
            case "Incomplete":
                Remember("Incomplete deliveries", reducedCapacity ? -1.5 : -4, 18);
                if (!next.Confidential) supplier.Record(reducedCapacity ? -.5 : -1.5);
                break;
            case "Made good" when alarm:
                Remember("Made good", 1.5, 12);
                break;
            case "In arrears" when alarm:
                Remember("Delayed deliveries", -1.5, 9);
                break;
            case "On schedule" when settled.Months % 6 == 0 && settled.Excused == 0:
                // Long agreements earn credit in stages. A shortfall makes
                // the entire balance due before another good review.
                Remember("Regular deliveries", 1.5, 18);
                if (!next.Confidential) supplier.Record(.65);
                break;
        }
        return next;
    }

    private bool Withdraw(Desk buyer, Desk supplier, Negotiation file, double opinionOfBuyer)
    {
        var government = supplier.Country;
        var isolation = government.Politics?.Direction?.Isolation ?? 0;
        var cost = .2 * DiplomaticHistory.Reliability(government) +
            .18 * DiplomaticHistory.Trust(government, buyer.Country.Id) + (file.Confidential ? 0 : 6);
        var pressure = (supplier.RegimeChanged ? 26 : supplier.CabinetChanged ? 9 : 0) + 22 * isolation -
            .42 * opinionOfBuyer + (file.Terms?.Delay > 1 ? 7 : 0);
        return pressure > cost && Draw(government.Id + "/" + buyer.Country.Id, "withdraw/" + file.Topic) <
            Math.Clamp((pressure - cost) / 80, 0, .6);
    }

    private ILookup<string, (string Observer, int Confidence)>? coverage;

    private bool Exposed(Desk buyer, Desk seller, Negotiation file)
    {
        var a = buyer.Country;
        var b = seller.Country;
        var scrutiny = Scrutiny(a, b);
        // A foreign service with fresh information about both parties may
        // connect the two accounts. Do not count the parties' own knowledge.
        coverage ??= (world.Security?.Intelligence ?? []).Where(s => s.Quality > 0)
            .SelectMany(s => (s.Assessments ?? []).Where(r => r.SharedBy == null && r.ConfidenceAt(date) >= 30)
                .Select(r => (s.CountryId, r.Subject, Confidence: r.ConfidenceAt(date))))
            .ToLookup(x => x.Subject, x => (x.CountryId, x.Confidence));
        var access = coverage[a.Id].Join(coverage[b.Id], l => l.Observer, r => r.Observer,
            (l, r) => Math.Min(l.Confidence, r.Confidence)).DefaultIfEmpty().Max();
        var risk = .003 + .018 * scrutiny + access * .00016 + (buyer.Changed || seller.Changed ? .14 : 0) +
            (file.Terms?.Delay > 0 ? .045 : 0);
        return Draw(a.Id + "/" + b.Id, "disclosure/" + file.Topic) < risk;
    }

    private void Reveal(Negotiation file, Desk buyer, Desk supplier)
    {
        events.Add(new(file.EventId + "/disclosure", "agreement_disclosed", date, buyer.Country.Id, null,
            "Confidential talks exposed", file.Topic, file.EventId, PartnerCountryId: supplier.Country.Id));
    }
}
