using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Simulation;

internal static partial class BudgetProcess
{
    // Opening source of finance, not the public share of laboratories.
    // Replace the public part at each close with actual cash disbursements.
    internal static double PublicResearchShare(CountryDefinition country) =>
        country.Fiscal?.Treasury?.PublicResearchShare ?? .35;

    internal static DateOnly YearStart(DateOnly month, int firstMonth) =>
        new(month.Year - (month.Month < firstMonth ? 1 : 0), firstMonth, 1);

    // Reconcile general-government functions to the envelope of the budget.
    // The payroll and the operating bill are two views of the same services.
    internal static void Services(Span<Ministry> rows, ReadOnlySpan<double> weights,
        double spending, double pay)
    {
        double sum = 0;
        for (var i = 0; i <= (int)BudgetChapter.Economy; i++) sum += weights[i];
        var fraction = Math.Clamp(pay / Math.Max(1e-12, spending), 0, 1);
        for (var i = 0; i <= (int)BudgetChapter.Economy; i++)
        {
            var amount = spending * (sum > 0 ? weights[i] / sum : 1d / ((int)BudgetChapter.Economy + 1));
            rows[i] = new(amount * fraction, amount * (1 - fraction), 0, 0);
        }
    }

    internal static double LocalServices(CountryState? authority, RegionDefinition region, RegionState old)
    {
        if (authority?.PublicAccounts?.Law.LocalServiceShare is not > 0 ||
            authority.Institutions is { UsesMoney: false } or { HasState: false }) return 0;
        var contracts = ContractReforms.Share(authority, region.Id);
        var ratio = Math.Clamp(old.Employment / Math.Max(.05, region.Opening?.Employment ?? .9), 0, 1.12);
        var control = 1 - (old.District?.Movement?.ControlLoss ?? 0);
        // The levy is collected from the taxable local payroll and property
        // base. The current service contract cannot exceed what was collected.
        var income = Math.Max(0, old.NominalOutput);
        var capacity = region.MonthlyOutputMillions * old.PriceIndex;
        var baseValue = Math.Min(1.6 * capacity, .65 * income + .35 * capacity * ratio);
        return authority.PublicAccounts.Law.LocalServiceShare * baseValue * (1 - contracts) * Math.Max(0, control);
    }

    // The fund pays pensions from this district's collected premiums.
    // The central guarantee covers only the residual, including any
    // shortfall caused by lost payroll or loss of territorial control.
    internal static double InsuredPensions(CountryState? government, double payroll, double pensions,
        double contracted, double controlLoss)
    {
        if (government?.PublicAccounts?.Law.Insurance is not { PensionCover: > 0 } fund ||
            government.Institutions is { HasState: false } or { UsesMoney: false } ||
            payroll <= 0 || pensions <= 0) return 0;
        var rate = fund.Premium * Math.Clamp(1 - contracted, 0, 1) * Math.Clamp(1 - controlLoss, 0, 1);
        return Math.Min(pensions * fund.PensionCover, payroll * rate);
    }

    internal static double Civil(Appropriation plan)
    {
        double amount = 0;
        for (var i = 0; i <= (int)BudgetChapter.Economy; i++) amount += plan.Chapters[i].Total;
        return amount;
    }

    internal static PublicAccounts Open(CountryDefinition country, CountryState government,
        DateOnly month, double output, double pensions, double defense, double extractionValue, double grantQuote = 1, double foreignOutput = 0)
    {
        var p = country.Fiscal!.Treasury!;
        var start = YearStart(month, p.FirstMonth);
        pensions = p.PensionShare * output ?? pensions;
        var outside = Math.Min(pensions * p.IndependentPensions, p.LocalRoom * output);
        var spending = output * p.Spending;
        // Entitlements and the armed forces have separate physical ledgers.
        // Leave minimum room for administration when the scope of the accounts
        // is narrower than all the services in the scenario.
        var interest = spending * p.Interest;
        var flexible = Math.Max(0, spending - interest);
        var scale = Math.Min(1, .84 * flexible / Math.Max(1e-10, pensions - outside + defense));
        var retirement = (pensions - outside) * scale;
        var military = defense * scale;
        var rest = flexible - retirement - military;
        // On a matched account an explicit investment appropriation can
        // exceed the usual share of discretionary spending. Protect a
        // minimum operating bill and the recorded pay of civil servants.
        var pay = Math.Max(0, spending * p.PublicPay - .42 * military);
        // A known payroll may use more of the operating budget than
        // the general estimate. Leave 15% for non-pay purchases.
        var maxPay = p.HasPayrollLine ? .85 : .75;
        var servicesFloor = p.HasPayrollLine ? Math.Clamp(pay / maxPay, .15 * rest, .62 * rest) : .15 * rest;
        // Maintenance cannot use 4.5% of the entire appropriation when
        // most of it pays for new projects. Protect it against the current
        // account instead, alongside a minimum transfer budget.
        var capitalLimit = p.HasCapitalLine ? rest - servicesFloor / .92 : .30 * rest;
        var capital = Math.Min(capitalLimit, output * p.Capital);
        var operating = p.HasCapitalLine ? rest - capital : rest;
        var assistance = Math.Clamp(.70 * (p.Protection * output - retirement - outside), .035 * operating, .34 * operating);
        var maintenance = Math.Min(.045 * operating, .1 * capital + .001 * output);
        if (p.HasCapitalLine)
            assistance = Math.Min(assistance, rest - capital - maintenance - servicesFloor);
        var civil = rest - capital - assistance - maintenance;
        var wages = Math.Clamp(pay / Math.Max(1e-10, civil), p.HasPayrollLine ? 0 : .25, maxPay);
        // Reserve the observed public share within the envelope, including
        // a real zero. A narrow central budget can only cover part of it.
        var target = Math.Clamp((country.ResearchOutputShare ?? .005) * PublicResearchShare(country), 0, .05);
        var general = Math.Max(.016, p.Civil - p.Education - p.Health - p.Security - target);
        var otherServices = p.Education + p.Health + p.Security + general;
        var researchRatio = Math.Clamp(output * target / Math.Max(1e-8, civil), 0, .20);
        var research = otherServices * researchRatio / (1 - researchRatio);
        var lines = new Ministry[Appropriation.Count];
        Services(lines, [p.Education, p.Health, p.Security, .68 * general, research, .32 * general],
            civil, wages * civil);
        lines[(int)Maintenance] = new(0, maintenance, 0, 0);
        lines[(int)Construction] = new(0, 0, capital, 0);
        lines[(int)Defence] = new(.42 * military, .38 * military, .20 * military, 0);
        lines[(int)Pensions] = new(0, 0, 0, retirement);
        lines[(int)Benefits] = new(0, 0, 0, assistance);
        lines[(int)Interest] = new(0, 0, 0, interest);

        var m = p.Income;
        var yield = output * p.Revenue / (m.Earnings + m.Insurance + m.Sales + m.Profits +
            m.Property + m.Customs + m.NonTax + m.Grants);
        var health = p.InsuredHealth > 0 ? 0 : Math.Clamp(p.Health / Math.Max(.005, p.Health + p.Protection), .15, .48);
        // One public claim on the gross value at opening prices. Only
        // physical production supports royalties, never the sale of reserves.
        var gross = (extractionValue + foreignOutput) / yield;
        var other = Math.Max(0, m.NonTax - p.MineralShare);
        var resources = Math.Min(.82 * gross, p.ResourceShare ?? Math.Min(.09 * gross, .20 * other));
        var lease = p.Concession?.Share ?? 0;
        var regular = Math.Max(0, other - resources - lease);
        var distributionShare = .35 + .56 * PublicRevenue.StateProduction(government);
        var proceeds = new PublicReceipts(m.Earnings, m.Insurance * (1 - health), m.Insurance * health,
            m.Sales * (1 - p.Excise) * .85, m.Sales * (1 - p.Excise) * .15, m.Sales * p.Excise,
            m.Profits, m.Property, m.Customs, resources + p.MineralShare, regular * distributionShare, lease + regular * (1 - distributionShare),
            m.Grants, 0).Scale(yield);

        // WDI government consumption includes local authorities. The
        // difference can only be supplied up to the independently observed
        // fiscal room outside the national budget, net of overlapping grants.
        var localRoom = Math.Clamp(p.LocalRoom - outside / output, 0, .15);
        var insuredCare = Math.Min(localRoom, p.InsuredHealth);
        var grantServices = (p.Compact?.Regional.Services ?? 0) * grantQuote / output;
        var local = Math.Clamp(p.Civil - (civil + maintenance + military) / output - grantServices, insuredCare, localRoom);
        var payroll = .77 * .71 * output + wages * civil + .42 * military + .68 * (local + grantServices) * output;
        var scheme = outside > 0 || insuredCare > 0
            ? new SocialInsurance(pensions > 0 ? outside / pensions : 0, Math.Min(.30, outside / payroll),
                local > 0 ? insuredCare / local : 0) : null;
        var schedule = PublicRevenue.Open(country, government, proceeds, payroll, output);
        if (p.SharedOil != null) schedule = schedule with { SharedOil = p.SharedOil };
        if (p.Concession is { } rights)
            schedule = schedule with { Concession = new(lease * yield / (12 * grantQuote), rights.Fleets) };
        if (p.ResourceShare != null && gross > 0) schedule = schedule with { ResourceRate = resources / gross };
        if (p.MineralShare > 0)
        {
            var value = MaterialMarket.AnnualValue(government) * grantQuote;
            if (value > 0) schedule = schedule with { MineralTake = Math.Clamp(p.MineralShare * yield / value, 0, .70) };
        }
        // An integrated producer remits both royalties and dividends from
        // the same barrel. Only non-resource dividends are charged to the
        // general business surplus in PublicRevenue.Open.
        var domestic = foreignOutput > 0 ? extractionValue / (extractionValue + foreignOutput) : 1;
        var distribution = .35 * (resources * domestic + p.MineralShare) * yield;
        var wholesale = schedule.Standard == 0 && schedule.Reduced == 0;
        var separate = wholesale ? proceeds.Standard + proceeds.Reduced :
            Math.Min(proceeds.Standard, schedule.ProductionRate * output * .8);
        var original = new Appropriation(proceeds with
        {
            Standard = wholesale ? 0 : proceeds.Standard - separate,
            Reduced = wholesale ? 0 : proceeds.Reduced,
            Production = separate,
            Extraction = proceeds.Extraction - distribution,
            Dividends = proceeds.Dividends + distribution
        }, [.. lines]);
        var constitution = Legislation.Current(government.Institutions);
        var law = new FiscalMandate(start, month, "Opening", "Public services", original, schedule, 1,
            constitution.DeficitLimit, constitution.DeficitLimit != null && !Legislation.Ceiling(government),
            DebtLimit: BorrowingCeiling(government, output, constitution.DeficitLimit),
            ReferenceOutput: output, WageShare: wages, BenefitShare: assistance / output,
            ServiceShare: civil / output, CapitalShare: capital / output)
        {
            LocalServiceShare = local,
            GrantServiceShare = grantServices,
            Insurance = scheme,
            Retirement = p.Retirement,
            Reserve = p.Reserve
        };
        var compact = p.Compact;
        var endowment = compact?.Trust == true;
        if (compact != null && month >= compact.Until.AddMonths(compact.BridgeMonths)) compact = null;
        return new(law, null, [], []) { Compact = compact, Endowment = endowment };
    }
}

public sealed partial class WorldEngine
{
    // Also called when resuming an old save, re-establishing money or
    // incorporating a new government. Never fabricate past monthly results.
    private WorldState OpenAccounts(WorldState world, bool initial = false)
    {
        if (!_scenario.GlobalCalibration) return world;
        ImmutableArray<CountryState>.Builder? updated = null;
        Dictionary<string, DefenseState>? forces = null;
        for (var i = 0; i < world.Countries.Length; i++)
        {
            var c = world.Countries[i];
            var country = _scenario.Countries[i];
            if (country.Fiscal?.Treasury is not { } p || c.Institutions is { HasState: false } or { UsesMoney: false } ||
                c.PublicAccounts?.Law.Start == BudgetProcess.YearStart(world.Date, p.FirstMonth) || _openingOutput[i] <= 0)
                continue;
            forces ??= (world.Security?.Defense ?? []).ToDictionary(x => x.CountryId);
            var retirement = _pensions[i].MonthlyPerResident * country.Regions.Sum(x => x.Population);
            var defense = forces.GetValueOrDefault(c.Id)?.ApprovedMonthlyBudget ?? 0;
            double gross = 0;
            if (_scenario.EnergyOrigins.TryGetValue(c.Id, out var fields))
            {
                for (var k = 0; k < Math.Min(3, fields.Extraction.Length); k++)
                    gross += fields.Extraction[k] * PowerMarket.FuelValue(k, 1);
                gross *= _scenario.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            }
            var rate = _scenario.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            var foreignOutput = 0d;
            if (p.SharedOil is { } rights)
                foreach (var right in rights)
                    if (_scenario.EnergyOrigins.TryGetValue(right.Operator, out var producer) && producer.Extraction.Length > 0)
                        foreignOutput += right.Fraction * producer.Extraction[0] * PowerMarket.FuelValue(0, 1) * rate;
            var accounts = BudgetProcess.Open(country, c, world.Date, _openingOutput[i] * 12, 12 * retirement, 12 * defense, gross,
                rate, foreignOutput);
            // If taxation was interrupted, preserve closed records and mark
            // the interrupted exercise by the actual set of observed months.
            if (c.PublicAccounts is { } past)
            {
                var history = past.Archive;
                if (past.ToDate is { } last && last.Last < accounts.Law.Start)
                    history = history.Add(new(past.Law, last, 0, BudgetProcess.Balances(past, last)));
                accounts = accounts with { Archive = history };
            }
            updated ??= world.Countries.ToBuilder();
            if (initial && p.PortfolioUsd > 0)
            {
                accounts = accounts with { OpeningPortfolioUsd = p.PortfolioUsd };
                if (p.IncludedInReserves && c.InheritedReservesUsd is { } stock)
                    c = c with { InheritedReservesUsd = Math.Max(0, stock - p.PortfolioUsd) };
            }
            if (c.PublicAccounts is { } existing)
                accounts = accounts with
                {
                    Law = accounts.Law with { Reserve = existing.Law.Reserve },
                    Compact = existing.Compact,
                    Endowment = existing.Endowment,
                    BeforeTransfer = existing.BeforeTransfer,
                    Taxes = existing.Taxes,
                    Invoices = existing.Invoices,
                    OpeningPortfolioUsd = existing.OpeningPortfolioUsd
                };
            updated[i] = c with { PublicAccounts = accounts };
        }
        return updated == null ? world : world with { Countries = updated.MoveToImmutable() };
    }
}
