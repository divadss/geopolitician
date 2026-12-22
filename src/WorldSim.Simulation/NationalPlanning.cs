using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class NationalPlanning
{
    internal static double Weight(NationalCourse? course, string priority) =>
        course?.Priority == priority ? 1 : course?.Secondary == priority ? .45 : 0;

    internal static double TransferFactor(CountryState country)
    {
        if (country.Progress?.Course is not { } course || country.Assembly?.Caretaker == true ||
            country.Budget?.PaymentArrears > 0) return 1;
        var pledge = course.Mandate;
        var promised = pledge?.Term == country.GovernmentTerm ? pledge.WelfareChange : 0;
        return 1 + .022 * Weight(course, "Households") - .017 * Weight(course, "Solvency") + 1.4 * promised;
    }

    private static double Welfare(CountryState c) => c.Budget is { } b
        ? b.Transfers / Math.Max(.001, b.Transfers + b.PublicConsumption + b.PublicInvestment) : 0;

    internal static double Delivery(MandateRecord p, double tax, double welfare)
    {
        static double Score(double delta, double promise) => Math.Abs(promise) < .001
            ? Math.Clamp(1 - Math.Abs(delta) / .025, 0, 1) : Math.Clamp(delta / promise, 0, 1);
        return (Score(tax - p.InitialTax, p.TaxChange) + Score(welfare - p.InitialTransfers, p.WelfareChange)) / 2;
    }

    private static int Months(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month;

    internal static MonthlyChanges? Changes(CountryState before, CountryState after)
    {
        if (before.Development?.Observation is not { RealOutputUsd: > 0 } a ||
            before.EconomyReport is not { } last) return null;
        var b = after.Development!.Observation;
        var e = after.EconomyReport!;
        var jobs = last.Labour.Workforce - last.Labour.Unemployed;
        var employment = jobs > 0 ? (e.Labour.Workforce - e.Labour.Unemployed) / jobs - 1 : 0;
        var output = b.RealOutputUsd / a.RealOutputUsd - 1;
        // Exact sequential decomposition: employment at old productivity, then output per worker.
        return new(output, employment, output - employment, b.Population - a.Population,
            b.Births, b.Deaths, b.NetMigration, b.Population - a.Population - b.Births + b.Deaths - b.NetMigration,
            e.External.ExportsUsd - last.External.ExportsUsd, e.External.ImportsUsd - last.External.ImportsUsd,
            e.External.ReservesUsd - last.External.ReservesUsd, after.GovernmentSupport - before.GovernmentSupport);
    }

    internal static double Stress(EconomicReport? report) => report == null ? 0 :
        Math.Clamp(Math.Max(report.Funding?.Stress ?? 0, report.Crisis?.BankingStress ?? 0)
            + Math.Max(0, -(report.AnnualGrowth ?? 0) - .02) * 2, 0, 1);

    internal static ImmutableArray<SectorCycle> Industries(CountryState c, IReadOnlyDictionary<string, double> shares,
        double risk, double mobilization)
    {
        var branches = c.EconomyReport!.Industries;
        var total = Math.Max(.001, branches.Sum(s => Math.Max(0, s.ValueAdded)));
        var last = c.Progress?.Course?.Sectors;
        var result = ImmutableArray.CreateBuilder<SectorCycle>(branches.Length);
        foreach (var (i, s) in branches.Index())
        {
            var old = last.HasValue && i < last.Value.Length && last.Value[i].Sector == s.Name ? last.Value[i] : null;
            var ratio = s.ValueAdded / total / Math.Max(.0001, shares.GetValueOrDefault(s.Name));
            var advantage = .95 * (old?.Advantage ?? 1) + .05 * Math.Clamp(ratio, .4, 2.5);
            // Orders run ahead of investment. Excess capacity then depresses orders.
            var exposure = s.Name switch { "Agriculture" or "Other services" => .18, "Construction" => .5, _ => 1 };
            var war = s.Name is "Metals" or "Machinery" or "Chemicals" ? mobilization : 0;
            var gap = Math.Clamp(s.Demand / Math.Max(.01, s.ValueAdded) - 1, -.4, .4);
            var orders = Math.Clamp(.74 * (old?.Orders ?? 0) + .2 * gap - .15 * (old?.Expansion ?? 0)
                - .08 * exposure * risk + .12 * war, -.25, .25);
            var expansion = Math.Clamp(.94 * (old?.Expansion ?? 0) + .1 * (old?.Orders ?? 0), -.22, .22);
            result.Add(new(s.Name, advantage, orders, expansion));
        }
        return result.MoveToImmutable();
    }

    internal static NationalCourse Close(CountryState prior, CountryState c, DateOnly date, bool war,
        double conversion, IReadOnlyDictionary<string, double> shares, IReadOnlyDictionary<string, CountryState> countries,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var d = c.Development!;
        var o = d.Observation;
        var e = c.EconomyReport!;
        var old = prior.Progress?.Course;
        var party = c.Politics?.Parties.FirstOrDefault(p => p.Id == PoliticalMonth.IncumbentId(c));
        var platform = party?.Program;
        var record = old?.TrackRecord ?? [];
        var mandate = old?.Mandate;
        var turnover = mandate?.Party != party?.Id || mandate?.Term != c.GovernmentTerm;
        var welfare = Welfare(c);
        if (mandate != null && !turnover)
            mandate = mandate with { Delivery = Delivery(mandate, c.IncomeTaxRate, welfare) };
        if (mandate != null && Months(mandate.Started, date) >= 12 * (mandate.Reviews + 1))
        {
            var last = record.FirstOrDefault(x => x.Party == mandate.Party);
            var kept = mandate.Delivery >= .65;
            var missed = mandate.Delivery < .35;
            var confidence = Math.Clamp(.85 * (last?.Confidence ?? 0) + (kept ? 1 : missed ? -1 : 0), -4, 4);
            record = [new(mandate.Party, (last?.Kept ?? 0) + (kept ? 1 : 0),
                (last?.Missed ?? 0) + (missed ? 1 : 0), confidence), .. record.Where(x => x.Party != mandate.Party).Take(15)];
            mandate = mandate with { Reviews = mandate.Reviews + 1 };
        }
        if (turnover)
            mandate = party == null ? null : new(party.Id, c.GovernmentTerm, date, c.IncomeTaxRate,
                c.IncomeTaxRate == 0 ? 0 : Math.Clamp((party.Program.Taxes - 50) * .00035, -c.IncomeTaxRate, .018),
                welfare, Math.Clamp((party.Program.Welfare - 50) * .0006, -welfare, 1 - welfare), 0, 0);
        var reform = Math.Min(8, .83 * (old?.ReformCost ?? 0) + 175 * Math.Max(0, c.IncomeTaxRate - prior.IncomeTaxRate)
            + (prior.Budget == null ? 0 : 28 * Math.Clamp(Welfare(prior) - welfare - .01, 0, .06)));
        var partnerLoss = e.Suppliers.Sum(s => s.DeliveredUsd * Stress(countries.GetValueOrDefault(s.Supplier)?.EconomyReport));
        var exposure = Math.Clamp(e.Suppliers.Sum(s => s.DeliveredUsd) / Math.Max(.001, e.External.ImportsUsd), 0, 1);
        var risk = .8 * (old?.ImportStress ?? 0) + .2 * Math.Clamp(partnerLoss / Math.Max(.001, e.External.ImportsUsd), 0, 1);
        var flight = Math.Clamp(.75 * (old?.Flight ?? 0) + .09 * (c.Politics?.Direction?.Risk ?? 0) + .25 * e.External.Openness *
            (Math.Max(0, Stress(e) - .23) + .4 * risk + .4 * Math.Max(0, .6 - e.External.Credibility)), 0, 1);
        var rebuild = war ? Math.Min(1, (old?.Rebuilding ?? 0) + .02 + Math.Min(.15, c.Progress!.Damage)) :
            Math.Max(0, (old?.Rebuilding ?? 0) - .006 - .012 * d.InputCoverage * (1 - Stress(e)));
        var competition = (c.Politics?.Power.Competition ?? 50) / 100;
        var needs = new Dictionary<string, double>
        {
            ["Security"] = (war ? 1.8 : 0) + (platform?.Defence ?? 50) / 140 + .24 * (1 - competition),
            ["Resilience"] = .2 + 2 * o.Shortfall + 1.5 * (1 - o.EnergyCoverage) + risk + .5 * flight + .4 * (1 - d.InputCoverage),
            ["Industry"] = .28 + (platform?.Market ?? 50) / 170 + Math.Max(0, .26 - d.InvestmentShare),
            ["Households"] = (platform?.Welfare ?? 50) / 160 + competition * .21 + (1 - o.Employment) * 1.5,
            ["Solvency"] = Math.Min(1.7, .52 * e.Treasury.DebtRatio + Stress(e) + flight),
            ["Recovery"] = war ? 0 : 2 * rebuild + (c.Progress!.Reconstruction?.RecoveringRegions > 0 ? .9 : 0)
        };
        if (c.Politics?.Direction is { } direction)
        {
            needs["Security"] += .65 * direction.Defence;
            needs["Households"] += direction.Power * (direction.Platform.Welfare - 50) / 95;
            needs["Industry"] += direction.Power * (direction.Platform.Market - 50) / 120;
        }
        if (StrategicReview.Last(prior) is { } strategy)
        {
            needs[strategy.Goal] += .11 / (1 + strategy.FailedReviews);
            needs[strategy.Complement] += .05;
            needs["Security"] += .4 * strategy.Alert + .08 * strategy.Interests.Defence;
            needs["Industry"] += .08 * strategy.Interests.Business;
            needs["Households"] += .08 * strategy.Interests.Labour + .1 * strategy.Interests.Regional;
            needs["Solvency"] += .3 * strategy.Production.Refinancing;
        }
        var elapsed = old == null ? 0 : Months(old.Adopted, date);
        var improvement = old == null ? 0 : old.StartingGap - needs.GetValueOrDefault(old.Priority);
        var renew = old == null || turnover || c.Politics?.Direction?.Review(date) == true || elapsed >= 48 || elapsed >= 18 && improvement < -.12 ||
            war && old.Priority != "Security" || !war && old.Priority == "Security" && needs["Recovery"] > .8;
        var primary = renew ? needs.MaxBy(p => p.Value).Key : old!.Priority;
        var secondary = renew || turnover && party != null ? needs.Where(p => p.Key != primary).MaxBy(p => p.Value).Key : old!.Secondary;
        var sequence = Chain(c, date, old?.Sequence, risk, events);
        return new(primary, secondary, renew ? date : old!.Adopted, renew ? needs[primary] : old!.StartingGap,
            (old?.Reviews ?? 0) + (renew && old != null ? 1 : 0), renew ? 0 : improvement,
            mandate, record, reform, risk, flight, exposure, rebuild, Industries(c, shares, risk, conversion),
            sequence, Changes(prior, c));
    }

    internal static CrisisSequence? Chain(CountryState c, DateOnly date, CrisisSequence? prior, double risk,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var o = c.Development!.Observation;
        var trigger = o.Shortfall > .07 ? "Food" : o.EnergyCoverage < .9 ? "Energy" : risk > .14 ? "Trade" : null;
        if (prior == null && trigger == null) return null;
        var months = (prior?.Months ?? 0) + 1;
        var stage = prior?.Stage ?? 0;
        var hardship = o.Shortfall > .04 || o.EnergyCoverage < .94 || risk > .09;
        var strain = (c.EconomyReport!.Inflation ?? 0) > .07 || o.Employment < .9 || o.Shortfall > .12;
        var next = !hardship ? 0 : stage switch
        {
            0 => 1,
            1 when months >= 3 && strain => 2,
            2 when months >= 6 && strain && c.GovernmentSupport < 43 => 3,
            3 when c.GovernmentSupport > 55 || !strain => 2,
            2 when !strain => 1,
            _ => stage
        };
        if (next == stage) return prior == null ? null : prior with { Months = months };
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/supply-chain/{c.Id}");
        var title = next switch { 0 => "Obnovení dodávek", 1 => "Nedostatek dodávek", 2 => "Tlak na domácnosti", _ => "Krize důvěry" };
        var text = next switch
        {
            0 => "Dodávky se stabilizovaly a mimořádný tlak na vládu polevuje.",
            1 => trigger switch { "Food" => "Chybí potraviny.", "Energy" => "Část spotřeby energie zůstala nepokrytá.", _ => "Dodavatelé čelí finanční krizi." },
            2 => "Trvající omezení dodávek snižuje důvěru domácností.",
            _ => "Problémy se zásobováním oslabují podporu vlády."
        };
        events.Add(new(id, "supply_crisis", date, c.Id, null, title, text, prior?.EventId));
        return next == 0 ? null : new(prior?.Trigger ?? trigger!, next, months, id);
    }

    internal static ImmutableArray<DiplomaticMemory> Remember(string id, ImmutableArray<DiplomaticMemory> memory,
        DateOnly date, SecurityState? security, IEnumerable<WorldEvent> events)
    {
        void Update(string partner, double delta)
        {
            var old = memory.FirstOrDefault(m => m.Partner == partner);
            var entry = new DiplomaticMemory(partner, Math.Clamp((old?.Trust ?? 50) + delta, 0, 100),
                old?.Honoured ?? 0, old?.Breaches ?? 0, date);
            memory = [entry, .. memory.Where(m => m.Partner != partner).Take(31)];
        }
        foreach (var aid in events.Where(e => e.Type == "aid_delivered" && e.PartnerCountryId != null)
            .Select(e => e.PartnerCountryId!).Distinct())
            Update(aid, 1.5);
        foreach (var war in security?.Disputes ?? [])
        {
            if (war.DomesticOpposition != null || war.SideA != id && war.SideB != id || war.WarSince == null) continue;
            var other = war.SideA == id ? war.SideB : war.SideA;
            if (war.PeaceOn == null)
                Update(other, war.WarSince > date.AddMonths(-1) ? -16 : -1.5);
            else if (war.PeaceOn > date.AddMonths(-1) && war.PeaceOn <= date) Update(other, 3);
            foreach (var ally in war.Members())
                if (ally.Ally == id && ally.On > date.AddMonths(-1) && ally.On <= date)
                    Update(ally.CountryId, 6);
        }
        return memory;
    }
}
