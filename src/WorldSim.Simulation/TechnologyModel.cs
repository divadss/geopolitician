using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TechnologyModel
{
    private readonly Scenario _scenario;
    private readonly TechnologyDefinition _policy;
    private readonly (int From, int To)[] _connections;
    private readonly int[] _home;
    private readonly int[] _currencies;

    public TechnologyModel(Scenario scenario)
    {
        _scenario = scenario;
        _policy = scenario.Technology ?? new();
        _home = [.. scenario.Countries.SelectMany((country, index) => country.Regions.Select(_ => index))];
        var quotes = scenario.Currencies.Select((item, index) => (item.Id, index)).ToDictionary();
        _currencies = [.. scenario.Countries.Select(item => quotes[item.CurrencyId])];
        var owners = scenario.Countries.SelectMany((country, index) => country.Regions.Select(region => (region.Id, index))).ToDictionary();
        _connections = [.. scenario.EnergyLinks.Select(item => (owners[item.FromRegionId], owners[item.ToRegionId]))];
    }

    public TechnologyState Open(ImmutableArray<RegionState> regions)
    {
        var first = regions.Select((region, index) => (region.Technology, Owner: _home[index])).GroupBy(item => item.Owner)
            .OrderBy(item => item.Key).Select(group => group.Max(item => item.Technology)).ToArray();
        var states = _scenario.Countries.Select((item, index) =>
            new NationalTechnology(item.Id, new(first[index], first[index]), new(0, 0), 0, 0)).ToImmutableArray();
        return new(new(first.Max(), first.Max()), states);
    }

    public TechnologyState Close(WorldState world, RegionState[] settled, DateOnly month, double[] energyFlows, int[][]? administrations)
    {
        var prior = world.Technology ?? Open(world.Regions);
        var funding = new ResearchAccounts[prior.Countries.Length];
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
            var investment = accounts.Expenditure.PrivateInvestment /
                (world.Regions[index].Accounts?.NextPrices.Industry ?? world.Regions[index].PriceIndex) / quote;
            record.Funding += investment * _policy.ResearchInvestmentShare;
            record.Output += accounts.RealGdp / quote;
            record.Education += region.EducationCoverage * accounts.RealGdp / quote;
            record.IndustrialShare += accounts.Production.Industry.RealOutput / quote;
        }
        var annual = month.Month == 12;
        var partners = annual ? Partners(energyFlows) : null;
        var countries = prior.Countries.Select((old, index) =>
        {
            ref var accounts = ref funding[index];
            var totalFunding = old.FundedResearch + accounts.Funding;
            var output = old.ResearchOutput + accounts.Output;
            if (!annual) return old with { FundedResearch = totalFunding, ResearchOutput = output };
            var share = output > 0 ? totalFunding / output : 0;
            var education = accounts.Output > 0 ? Math.Clamp(accounts.Education / accounts.Output, 0, 1) : 0;
            var intensity = Math.Min(0.06, 0.12 * Math.Sqrt(Math.Max(0, share)) * education);
            var specialization = accounts.Output > 0 ? Math.Clamp(accounts.IndustrialShare / accounts.Output, 0, 1) : 0.5;
            var nearby = partners![index];
            var openness = (world.Countries[index].Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100;
            var knowledge = new SectorTechnology(
                AdvanceKnowledge(old.Knowledge.Industry, old.FinancedResults.Industry,
                    nearby.Select(partner => prior.Countries[partner].Knowledge.Industry), openness),
                AdvanceKnowledge(old.Knowledge.Services, old.FinancedResults.Services,
                    nearby.Select(partner => prior.Countries[partner].Knowledge.Services), openness));
            var research = new SectorTechnology(knowledge.Industry * (1 + intensity * (0.65 + specialization)),
                knowledge.Services * (1 + intensity * (1.35 - specialization)));
            return new(old.CountryId, knowledge, research, 0, 0, share);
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
            var financing = capital > 0 ? Math.Clamp(accounts.Expenditure.PrivateInvestment / capital * 30, 0, 1) : 0;
            var skills = Math.Clamp(region.EducationCoverage, 0, 1);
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
        return new(frontier, countries);
    }

    private double AdvanceKnowledge(double knowledge, double funded, IEnumerable<double> partners, double openness)
    {
        var best = partners.DefaultIfEmpty(knowledge).Max();
        return Math.Max(funded, Adopt(knowledge, best, _policy.AnnualTradeDiffusion * openness));
    }

    private static double Adopt(double current, double available, double rate) => current + Math.Max(0, available - current) * rate;

    private HashSet<int>[] Partners(double[] flows)
    {
        var result = _scenario.Countries.Select(_ => new HashSet<int>()).ToArray();
        for (var index = 0; index < _connections.Length; index++)
        {
            var (from, to) = _connections[index];
            if (flows[index] <= 0 || from == to) continue;
            result[from].Add(to);
            result[to].Add(from);
        }
        return result;
    }

    private struct ResearchAccounts
    {
        public double Funding, Output, Education, IndustrialShare;
    }
}
