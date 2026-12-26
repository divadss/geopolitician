using WorldSim.Core;

namespace WorldSim.Cli;

// A historical reference describes a fixed territory. Keep sovereign fiscal,
// military and diplomatic results as observed, and independently accumulate
// local physical flows within each opening set of regions, once per region.
// This is used only by the offline audit, never for gameplay.
internal sealed class ReferenceGeography
{
    private sealed class Area
    {
        public long Residents, Statistical;
        public double Output, Consumption, Income, Jobs, Employed, Workforce, Generation;
        public bool Changed;
        public readonly Queue<Month> Window = new(12);

        public void Close()
        {
            if (Window.Count == 12) Window.Dequeue();
            Window.Enqueue(new(Changed, Residents, Statistical, Output, Jobs, Employed / Math.Max(1, Workforce),
                Consumption, Income, Generation));
            Residents = Statistical = 0;
            Output = Consumption = Income = Jobs = Employed = Workforce = Generation = 0;
            Changed = false;
        }
    }

    private readonly record struct Month(bool Changed, long Residents, long Statistical, double Output,
        double Jobs, double Employment, double Consumption, double Income, double Generation);

    private readonly Dictionary<string, Area> countries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Area Area, string Country, long Population, bool Separate)> regions =
        new(StringComparer.Ordinal);

    internal ReferenceGeography(Scenario opening)
    {
        foreach (var country in opening.Countries)
        {
            var area = new Area();
            countries.Add(country.Id, area);
            foreach (var region in country.Regions)
                regions.Add(region.Id, (area, country.Id, region.Population, PopulationScope.Separate(country.Id, region.Id)));
        }
    }

    internal void Observe(RegionState region, string administrator, long change, double rate)
    {
        var (area, country, population, separate) = regions[region.Id];
        var residents = population + change;
        area.Residents += residents;
        if (!separate) area.Statistical += residents;
        if (country != administrator)
        {
            area.Changed = true;
            if (countries.TryGetValue(administrator, out var recipient)) recipient.Changed = true;
        }
        area.Output += region.RealOutput / rate;
        var ledger = region.Accounts!;
        area.Consumption += ledger.Expenditure.HouseholdConsumption / region.PriceIndex / rate;
        area.Income += ledger.HouseholdIncome / region.PriceIndex / rate;
        area.Jobs += ledger.EmployedPeople;
        var workers = ledger.LaborForce ?? residents;
        area.Workforce += workers;
        area.Employed += workers * region.Employment;
    }

    internal void Close(PowerSystem? power)
    {
        if (power != null)
            foreach (var (id, account) in power.Countries)
            {
                // A regional grid can include redispatch. Allocate each
                // national generator total exactly once, in grid proportions.
                var total = account.Regions.Sum(grid => grid.Generation);
                if (total <= 0)
                {
                    if (account.Generation > 1e-8)
                        throw new InvalidDataException($"Missing regional generation in {id} on {power.Month}");
                    continue;
                }
                foreach (var grid in account.Regions)
                {
                    var (area, opening, _, _) = regions[grid.Region];
                    if (id != opening) area.Changed = true;
                    area.Generation += account.Generation * (grid.Generation / total);
                }
            }
        foreach (var area in countries.Values) area.Close();
    }

    internal ReferenceTotals? Read(string id, double startingOutput)
    {
        var months = countries[id].Window;
        if (!months.Any(m => m.Changed)) return null;
        var latest = months.Last();
        return new(latest.Residents, latest.Statistical, months.Average(m => m.Output) / Math.Max(1e-8, startingOutput),
            months.Average(m => m.Employment), months.Average(m => m.Jobs), months.Sum(m => m.Consumption),
            months.Sum(m => m.Income), months.Sum(m => m.Generation));
    }
}

internal sealed record ReferenceTotals(long Population, long StatisticalPopulation, double RealRatio,
    double Employment, double AnnualEmployment, double AnnualRealConsumption, double AnnualRealHouseholdIncome,
    double AnnualGenerationTwh);
