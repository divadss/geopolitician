using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class TechnologyModel
{
    private readonly Scenario _scenario;
    private readonly TechnologyDefinition _policy;
    private readonly (int From, int To)[] _connections;
    private readonly Dictionary<string, int> _regions;
    private readonly int[] _home;
    private readonly int[] _currencies;

    public TechnologyModel(Scenario scenario)
    {
        _scenario = scenario;
        _policy = scenario.Technology ?? new();
        _home = [.. scenario.Countries.SelectMany((country, index) => country.Regions.Select(_ => index))];
        var quotes = scenario.Currencies.Select((item, index) => (item.Id, index)).ToDictionary();
        _currencies = [.. scenario.Countries.Select(item => quotes[item.CurrencyId])];
        _regions = scenario.Countries.SelectMany(country => country.Regions).Select((region, index) => (region.Id, index)).ToDictionary();
        _connections = [.. scenario.EnergyLinks.Select(item => (_regions[item.FromRegionId], _regions[item.ToRegionId]))];
    }

    public TechnologyState Open(ImmutableArray<RegionState> regions)
    {
        var first = regions.Select((region, index) => (region.Technology, Owner: _home[index])).GroupBy(item => item.Owner)
            .OrderBy(item => item.Key).Select(group => group.Max(item => item.Technology)).ToArray();
        var states = _scenario.Countries.Select((item, index) =>
            new NationalTechnology(item.Id, new(first[index], first[index]), new(0, 0), 0, 0)).ToImmutableArray();
        return new(new(first.Max(), first.Max()), states);
    }

    // Awards, hiring and facilities turn over during a budget year. Existing
    // commitments run down on the same schedule after a mandate expires.
    private static readonly double ResearchStep = 1 - Math.Exp(-1d / 12);

    internal static double Commitments(CountryState country, double previous)
    {
        var policy = country.Development?.Policy;
        var active = policy?.Term == country.GovernmentTerm && country.Assembly?.Caretaker != true &&
            country.Institutions is not ({ HasState: false } or { UsesMoney: false } or { Government.Suspended: true }) &&
            (country.Politics == null || LegislativeConsent.Spending(country.Politics, country.Institutions?.Government) >= 1);
        var target = active ? policy!.Research - 1 : 0;
        var next = previous + ResearchStep * (target - previous);
        return Math.Abs(next) < 1e-10 ? 0 : next;
    }

    public TechnologyState Close(WorldState world, RegionState[] settled, DateOnly month, double[] energyFlows, int[][]? administrations,
        FoodMarketState? food, HashSet<TradeContact> contacts, ImmutableArray<CountryState> current = default)
    {
        var realInvestment = new double[settled.Length];
        var prior = world.Technology ?? Open(world.Regions);
        var funding = new ResearchAccounts[prior.Countries.Length];
        for (var country = 0; country < funding.Length; country++)
        {
            var government = world.Countries[country];
            ref var plan = ref funding[country];
            var close = current.IsDefault ? government : current[country];
            if (PublicFunding(close.PublicAccounts, month) is { } recorded)
            {
                plan.PublicRate = recorded.Paid;
                plan.Unpaid = recorded.Unpaid;
            }
            plan.Adjustment = Commitments(government, prior.Countries[country].ResearchAdjustment);
            plan.Multiplier = (1 + plan.Adjustment) * (1 + .08 * government.Effect("Education"));
        }
        var researchOwners = _home;
        if (administrations is not null)
        {
            researchOwners = new int[_home.Length];
            for (var country = 0; country < administrations.Length; country++)
                foreach (var regional in administrations[country])
                    researchOwners[regional] = country;
        }
        for (var index = 0; index < settled.Length; index++)
        {
            var region = settled[index];
            var accounts = region.Accounts!;
            var treasury = researchOwners[index];
            ref var record = ref funding[treasury];
            var quote = _scenario.Currencies[_currencies[_home[index]]].UnitsPerDollar;
            var old = world.Regions[index];
            var prices = old.Accounts?.NextPrices ?? new GoodsPrices(old.PriceIndex, old.PriceIndex, old.PriceIndex);
            var services = accounts.Expenditure.PrivateInvestmentServices;
            realInvestment[index] = (accounts.Expenditure.PrivateInvestment - services) / prices.Industry + services / prices.Services;
            var investment = realInvestment[index] / quote;
            var output = accounts.RealGdp / quote;
            var research = _scenario.Countries[treasury].ResearchOutputShare is { } target
                ? Math.Min(investment, Math.Max(0, output) * target) : investment * _policy.ResearchInvestmentShare;
            var nonpublic = record.PublicRate.HasValue ? 1 - BudgetProcess.PublicResearchShare(_scenario.Countries[treasury]) : 1;
            record.Funding += Math.Clamp(research * nonpublic * record.Multiplier, 0, Math.Max(0, investment));
            record.Output += output;
            record.Education += region.EducationCoverage * accounts.RealGdp / quote;
            var business = _scenario.Id == "world-2000" ? IndustrialAccounts.BusinessShare(world.Countries[treasury].Id) : null;
            var industrial = accounts.Production.Industry.RealOutput / quote;
            // BERD records the performer, not who paid. Preserve funding and
            // allocate only the business part by the local industrial mix.
            record.IndustrialShare += business is { } share
                ? industrial * share + output * (1 - share) / 2 : industrial;
        }
        var annual = month.Month == 12;
        for (var index = 0; index < energyFlows.Length; index++)
            if (energyFlows[index] > 0) Record(_connections[index].From, _connections[index].To);
        foreach (var flow in food?.Flows ?? [])
            if (flow.Delivered > 0) Record(_regions[flow.FromRegionId], _regions[flow.ToRegionId]);
        var (pairs, months) = Calendar(prior, contacts);
        var channels = annual ? Exchanges(world, pairs, months) : null;

        void Record(int origin, int destination)
        {
            var from = researchOwners[origin];
            var to = researchOwners[destination];
            if (from != to) contacts.Add(new(Math.Min(from, to), Math.Max(from, to)));
        }

        var countries = prior.Countries.Select((old, index) =>
        {
            ref var accounts = ref funding[index];
            var previous = old.Research;
            var measured = accounts.PublicRate.HasValue;
            var currentPublic = accounts.Output * (accounts.PublicRate ?? 0);
            var paid = accounts.Funding + currentPublic;
            var totalFunding = old.FundedResearch + paid;
            var output = old.ResearchOutput + accounts.Output;
            var publicTotal = (previous?.PublicResearch ?? 0) + currentPublic;
            var access = (previous?.EducationOutput ?? 0) + accounts.Education;
            var periods = (previous?.Months ?? 0) + 1;
            var reported = (previous?.ReportedMonths ?? 0) + (measured ? 1 : 0);
            var ledger = new ResearchLedger(month, periods, publicTotal, access, paid, accounts.Unpaid, previous?.Review, reported);
            if (!annual) return old with
            {
                FundedResearch = totalFunding,
                ResearchOutput = output,
                ResearchAdjustment = accounts.Adjustment,
                Research = ledger
            };

            var share = output > 0 ? totalFunding / output : 0;
            var education = output > 0 ? Math.Clamp(access / output, 0, 1) : 0;
            var intensity = Math.Min(0.06, 0.12 * Math.Sqrt(Math.Max(0, share)) * education);
            var specialization = accounts.Output > 0 ? Math.Clamp(accounts.IndustrialShare / accounts.Output, 0, 1) : 0.5;
            var exchange = channels![index];
            var industry = Learn(old.Knowledge.Industry, old.FinancedResults.Industry, exchange, prior.Countries, true);
            var services = Learn(old.Knowledge.Services, old.FinancedResults.Services, exchange, prior.Countries, false);
            var knowledge = new SectorTechnology(industry.Level, services.Level);
            var research = new SectorTechnology(knowledge.Industry * (1 + intensity * (0.65 + specialization)),
                knowledge.Services * (1 + intensity * (1.35 - specialization)));
            var review = new ResearchYear(month.Year, periods, share,
                output > 0 && reported == 12 ? publicTotal / output : null, exchange.Routes.Count,
                exchange.Restricted, industry.Change, services.Change);
            return new(old.CountryId, knowledge, research, 0, 0, share)
            {
                ResearchAdjustment = accounts.Adjustment,
                Research = ledger with { Months = 0, ReportedMonths = 0, PublicResearch = 0, EducationOutput = 0, Review = review }
            };
        }).ToImmutableArray();
        var frontier = new SectorTechnology(Math.Max(prior.Frontier.Industry, countries.Max(item => item.Knowledge.Industry)),
            Math.Max(prior.Frontier.Services, countries.Max(item => item.Knowledge.Services)));
        for (var index = 0; index < settled.Length; index++)
        {
            var previous = world.Regions[index];
            var region = settled[index];
            var inUse = previous.TechnologyAdoption?.InUse ?? new(previous.Technology, previous.Technology);
            var knowledge = countries[researchOwners[index]].Knowledge;
            var accounts = region.Accounts!;
            var capital = accounts.ProductiveCapital;
            var financing = capital > 0 ? Math.Clamp(realInvestment[index] / capital * 30, 0, 1) : 0;
            var skills = Math.Clamp(region.EducationCoverage * (previous.District?.Recovery?.SkillFactor ?? 1), 0, 1);
            var access = Math.Clamp(region.EnergyCoverage, 0, 1);
            var bottleneck = Math.Min(financing, Math.Min(skills, access));
            var rate = bottleneck * _policy.MonthlyAdoptionLimit;
            var newUse = new SectorTechnology(Adopt(inUse.Industry, knowledge.Industry, rate), Adopt(inUse.Services, knowledge.Services, rate));
            settled[index] = region with
            {
                Technology = (newUse.Industry + newUse.Services) / 2,
                TechnologyAdoption = new(newUse, rate, bottleneck == financing ? "Investment" : bottleneck == skills ? "Education" : "Infrastructure")
            };
        }
        return new(frontier, countries, annual || pairs.IsEmpty ? null : pairs)
        {
            ContactMonths = annual || pairs.IsEmpty ? null : months
        };
    }

    private static double Adopt(double current, double available, double rate) => current + Math.Max(0, available - current) * rate;

    private struct ResearchAccounts
    {
        public double Funding, Output, Education, IndustrialShare, Adjustment, Multiplier, Unpaid;
        public double? PublicRate;
    }
}
