using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct CompactPayment(double Operating = 0, double Projects = 0,
    double Contribution = 0, double Materials = 0, BudgetCompact? Agreement = null,
    string? Phase = null, double Earmarked = 0, RegionalGrant Regional = default)
{
    internal double Bill => Operating + Projects + Materials + Regional.Total;
}

internal static class BudgetCooperation
{
    internal static bool Authorized(CountryState country) =>
        country.Institutions is { HasState: true, UsesMoney: true } && country.Assembly?.Caretaker != true &&
        country.PublicAccounts?.Law is { Status: "Opening" or "Enacted", ProvisionalMonths: 0 };

    // An ordinary grant becomes multi-year support only after a funded
    // partnership and a recipient budget that actually needs grant finance.
    internal static BudgetCompact? Offer(CountryState donor, CountryState recipient, DevelopmentProgram p,
        DateOnly month, double recipientRate, double donorEnvelope, double affinity)
    {
        if (p.Recipient != recipient.Id || p.Months < 12 || p.GrantUsd <= 0 || p.Arrears > 0 ||
            donor.Id == recipient.Id || donorEnvelope <= 0 || donor.Budget?.PaymentArrears > 0 ||
            donor.EconomyReport?.Funding?.Stress > .35 || !Authorized(donor) || !Authorized(recipient) ||
            recipient.PublicAccounts is not { Compact: null, Law: { Vote.Passed: true } law } ||
            law.Decided != month || affinity < 0 || law.Current.Revenue.Grants < .10 * law.Current.Revenue.Total)
            return null;
        var annual = Math.Min(24 * p.GrantUsd, Math.Min(.45 * law.Current.Revenue.Grants / recipientRate, .1 * donorEnvelope));
        if (annual <= 0) return null;
        return new(donor.Id, month, month.AddYears(3), .70 * annual, .30 * annual, 0);
    }

    // Until is the first uncovered month. An original treaty can guarantee
    // a limited negotiation period. It cannot grant its own successor.
    internal static BudgetCompact Review(BudgetCompact pact, CountryState donor, CountryState recipient,
        DateOnly month, double affinity, bool blocked)
    {
        if (pact.Closed || month < pact.Until) return pact;
        var deadline = pact.Until.AddMonths(pact.BridgeMonths);
        var strain = donor.EconomyReport?.Funding?.Stress ?? 0;
        var decision = month == pact.Until || month == deadline ||
            (month.Month - pact.Until.Month + 12) % 3 == 0;
        if (month <= deadline && decision && !blocked && affinity >= 0 && strain < .45 &&
            donor.Budget?.PaymentArrears is not > 0 && donor.GovernmentSupport >= 30 &&
            Authorized(donor) && Authorized(recipient) && recipient.PublicAccounts!.Months.Length == 12)
        {
            var revenue = recipient.PublicAccounts.Law.Current.Revenue;
            var dependence = revenue.Grants / Math.Max(1e-8, revenue.Total);
            if (dependence >= .04)
            {
                var (operating, projects) = Ceiling(pact, month);
                var share = Math.Clamp(.70 + .30 * dependence + .002 * affinity - .5 * strain, .35, 1);
                var save = recipient.PublicAccounts.Law.Reserve == null && dependence >= .20 ? .12 : 0;
                return new(donor.Id, month, month.AddYears(5), operating * share, projects * share,
                    pact.MaterialShare, SetAside: save, DonorBaseRate: pact.DonorBaseRate,
                    Regional: pact.Regional.Scale(share));
            }
        }
        return month >= deadline ? pact with { Closed = true } : pact;
    }

    private static (double Operating, double Projects) Ceiling(BudgetCompact pact, DateOnly month)
    {
        var level = (pact.Operating, pact.Projects);
        foreach (var band in pact.Schedule ?? [])
        {
            if (band.Effective > month) break;
            level = (band.Operating, band.Projects);
        }
        return level;
    }

    // Paid construction is eligible once, in the next settlement. The
    // materials share uses only the remaining headroom of the same award.
    internal static CompactPayment Invoice(BudgetCompact pact, DateOnly month, bool blocked,
        double eligibleUsd, double donorRate = 1)
    {
        if (pact.Closed || month >= pact.Until.AddMonths(pact.BridgeMonths))
            return new(Agreement: pact with { Closed = true }, Phase: "Expired");
        if (month < pact.Since) return new(Agreement: pact);
        var (annual, ceiling) = Ceiling(pact, month);
        var bridge = month >= pact.Until;
        var factor = (bridge ? pact.BridgeFactor : 1) / 12;
        if (pact.DonorBaseRate > 0) factor *= pact.DonorBaseRate / donorRate;
        var earmarked = (annual + ceiling) * factor;
        if (blocked) return new(Agreement: pact, Phase: "Suspended", Earmarked: earmarked);
        var projects = Math.Min(ceiling * factor, .8 * Math.Max(0, eligibleUsd));
        var materials = Math.Min(ceiling * factor - projects, pact.MaterialShare * projects);
        return new(annual * factor, projects, Materials: materials, Agreement: pact,
            Phase: bridge ? "Negotiating" : "In force", Earmarked: earmarked, Regional: pact.Regional.Scale(factor));
    }

    // Refill the equipment account up to three monthly tranches.
    // The donor keeps undrawn tranches and can use the same headroom elsewhere.
    internal static RegionalGrant Advance(RegionalGrant award, double balance) =>
        award with { Capital = Math.Clamp(3 * award.Capital - balance, 0, award.Capital) };

    internal static CompactPayment Fund(CompactPayment invoice, double fraction) => invoice with
    {
        Operating = invoice.Operating * fraction,
        Projects = invoice.Projects * fraction,
        Materials = invoice.Materials * fraction,
        Regional = invoice.Regional.Scale(fraction),
        Phase = fraction == 0 ? "Suspended" : invoice.Phase
    };

    internal static double Deposit(CompactPayment paid, double quote, double surplus) =>
        paid.Agreement is { Closed: false, SetAside: > 0 } pact
            ? Math.Min(Math.Max(0, surplus), paid.Operating * quote * pact.SetAside) : 0;

    internal static PublicAccounts SettleAgreement(PublicAccounts accounts, BudgetCompact? pact, double assets)
    {
        if (pact?.Closed == true) pact = null;
        var endowment = pact?.Trust == true || (accounts.Endowment && assets > 0);
        if (pact == accounts.Compact && endowment == accounts.Endowment) return accounts;
        return accounts with { Compact = pact, Endowment = endowment };
    }

    internal static double ProjectPayments(CountryState recipient)
    {
        if (recipient.Budget is not { } last) return 0;
        var paid = last.PublicInvestment;
        if (recipient.PublicAccounts?.Months is { Length: > 0 } months)
        {
            var row = months[^1];
            var i = (int)BudgetChapter.Construction;
            paid = row.Charges.Chapters[i].Capital - (row.Overdue?[i] ?? 0) + row.InheritedDue(i);
        }
        else paid -= last.PaymentArrears;
        return Math.Max(0, paid);
    }
}

public sealed partial class WorldEngine
{
    // Only the districts that the recipient currently administers can draw
    // from a regional award. Use local settlement currency for their orders.
    private Dictionary<int, RegionalGrant>? RegionalGrants(WorldState world,
        Dictionary<string, CompactPayment>? payments, int[][]? districts)
    {
        if (payments == null) return null;
        Dictionary<int, RegionalGrant>? grants = null;
        foreach (var (id, payment) in payments)
        {
            if (payment.Regional.Total <= 0) continue;
            var i = _countryIndex[id];
            var regions = districts?[i] ?? _countryRegions[i].RegionIndexes;
            var weight = regions.Sum(j => _regions[j].MonthlyOutputMillions);
            if (weight <= 0) continue;
            grants ??= new();
            foreach (var j in regions)
            {
                var quote = world.Currencies[_regionCurrencies[j]].UnitsPerDollar;
                grants.Add(j, payment.Regional.Scale(quote * _regions[j].MonthlyOutputMillions / weight));
            }
        }
        return grants;
    }

    // One clearing currency, one national envelope per contributor. Reconcile
    // all claims before releasing any payment, independently of country order.
    private Dictionary<string, CompactPayment>? CompactPayments(WorldState opening, DateOnly month,
        FiscalPolicy[] plans, DateOnly date, ImmutableArray<WorldEvent>.Builder events, int[][]? districts)
    {
        if (!_scenario.GlobalCalibration) return null;
        var climate = new CooperationClimate(_scenario.Security, opening.Security, month);
        var countries = opening.Countries;
        double Rate(int i) => opening.Currencies[_countryCurrencies[i]].UnitsPerDollar;
        bool Blocked(string a, string b) => climate.Contains(BilateralDiplomacy.Key(a, b));
        var payments = new Dictionary<string, CompactPayment>(StringComparer.Ordinal);
        var claims = new List<(int Donor, string Recipient, CompactPayment Invoice)>();
        var demand = new double[countries.Length];

        Dictionary<string, BudgetCompact>? offers = null;
        foreach (var (i, donor) in countries.Index())
        {
            if (donor.Progress?.Finance.Programs is not { Length: > 0 } programs ||
                donor.PublicAccounts is not { } book) continue;
            var envelope = (_scenario.Countries[i].Fiscal?.Treasury?.Assistance ?? 0) * book.Law.ReferenceOutput / Rate(i);
            if (envelope <= 0) continue;
            foreach (var program in programs)
            {
                if (program.GrantUsd <= 0 || program.Months < 12 || program.Organization != null ||
                    !_countryIndex.TryGetValue(program.Recipient, out var j)) continue;
                var c = countries[j];
                if (c.PublicAccounts?.Law.Decided != month || Blocked(donor.Id, c.Id)) continue;
                var offer = BudgetCooperation.Offer(donor, c, program, month, Rate(j), envelope,
                    AccessModel.Affinity(_scenario, opening, donor.Id, c.Id));
                if (offer == null) continue;
                offers ??= new(StringComparer.Ordinal);
                if (!offers.TryGetValue(c.Id, out var old) || offer.Operating > old.Operating ||
                    offer.Operating == old.Operating && string.CompareOrdinal(offer.Donor, old.Donor) < 0)
                    offers[c.Id] = offer;
            }
        }

        foreach (var (j, c) in countries.Index())
        {
            if ((c.PublicAccounts?.Compact ?? offers?.GetValueOrDefault(c.Id)) is not { } prior ||
                !_countryIndex.TryGetValue(prior.Donor, out var i) || c.PublicAccounts == null) continue;
            var donor = countries[i];
            var blocked = plans[i].Taxes == null || plans[j].Taxes == null ||
                donor.PublicAccounts?.Law.Status == "Shutdown" || Blocked(donor.Id, c.Id);
            var affinity = month >= prior.Until && !prior.Closed ? AccessModel.Affinity(_scenario, opening, donor.Id, c.Id) : 0;
            var pact = BudgetCooperation.Review(prior, donor, c, month, affinity, blocked);
            var invoice = BudgetCooperation.Invoice(pact, month, blocked, BudgetCooperation.ProjectPayments(c) / Rate(j), Rate(i));
            if (invoice.Regional.Total > 0)
            {
                var current = districts?[j] ?? _countryRegions[j].RegionIndexes;
                double available = 0, weight = 0;
                foreach (var k in current)
                {
                    weight += _regions[k].MonthlyOutputMillions;
                    var held = opening.Regions[k].Accounts?.Expenditure.LocalGrantBalance ?? 0;
                    available += held / opening.Currencies[_regionCurrencies[k]].UnitsPerDollar;
                }
                invoice = invoice with
                {
                    Regional = weight > 0 ? BudgetCooperation.Advance(invoice.Regional, available) : default
                };
            }
            demand[i] += invoice.Bill;
            claims.Add((i, c.Id, invoice));
            if (c.PublicAccounts.Compact == null)
                Publish("budget_partnership", "Budget support agreed",
                    "A funded development programme led to an agreement on direct budget support.");
            else if (pact.Since != prior.Since)
                Publish("budget_renewal", "Budget support renewed",
                    "Both governments approved new terms for ongoing budget support.");
            else if (pact.Closed && !prior.Closed)
                Publish("budget_expiry", "Budget support expired",
                    "The agreement ended without a successor. Existing assets remain with the recipient.");
            else if (month == pact.Until && !pact.Closed)
                Publish("budget_extension", "Budget support under review",
                    "An interim extension applies while the two governments negotiate.");

            void Publish(string type, string title, string explanation) =>
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{c.Id}"), type, date, c.Id,
                    null, title, explanation, null, PartnerCountryId: donor.Id));
        }
        foreach (var (i, id, claim) in claims)
        {
            var donor = countries[i];
            var room = donor.Budget?.PaymentArrears > 0 ? 0 :
                .20 * ((donor.Budget?.GrantCapacity ?? 0) + (plans[i].Credit?.Limit ?? 0)) / Rate(i);
            var paid = BudgetCooperation.Fund(claim, demand[i] == 0 ? 1 : Math.Clamp(room / demand[i], 0, 1));
            payments[id] = paid with { Contribution = payments.GetValueOrDefault(id).Contribution };
            if (paid.Bill <= 0) continue;
            var outlay = payments.GetValueOrDefault(donor.Id);
            payments[donor.Id] = outlay with { Contribution = outlay.Contribution + paid.Bill };
        }
        return payments;
    }
}
