using WorldSim.Core;

namespace WorldSim.Simulation;

// A dedicated slice of realized private capital formation. No additional expenditure or
// GDP entry. The stock of working plant, not the monthly payment, changes productivity.
internal static class IndustrialProjects
{
    private sealed record Plan(string Name, string Sector, int Earliest, int Months, double DomesticCost,
        double FirstUnit, double AnnualTwh, double ValuePerTwh, double Productivity = 0, double Deposit = 0);

    // Months since January 2000, USD millions paid locally, TWh. See docs/calibration/projekty-tezba.md.
    private static readonly Dictionary<string, Plan> Pilots = new()
    {
        ["TCD"] = new("Doba – Kribi", "Oil", 6, 48, 96, .70, 140, 5.6, Deposit: 1530),
        ["GNQ"] = new("Zafiro", "Oil", 0, 52, 94, .22, 126, 11),
        ["BTN"] = new("Kurichhu", "Hydropower", 0, 30, 18, .56, .40, 32),
        ["MOZ"] = new("Mozal", "Manufacturing", 0, 18, 54, .50, 0, 0, .055)
    };

    internal static IndustrialProject? Settle(CountryState country, DateOnly month, Scenario scenario,
        double investment, PowerAccount? power, double construction)
    {
        var old = country.Progress?.Industry;
        var development = country.Development!;
        var output = development.Observation.RealOutputUsd;
        var stress = country.EconomyReport?.Funding?.Stress ?? 0;
        var free = Math.Max(0, investment - (power?.InvestmentUsd ?? 0));
        var elapsed = (month.Year - 2000) * 12 + month.Month - 1;
        var pilot = scenario.Start.Year == 2000 ? Pilots.GetValueOrDefault(country.Id) : null;
        if (pilot != null)
        {
            // Do not retrofit a mature field on top of years of legacy capacity growth.
            if (old == null && (elapsed < pilot.Earliest || elapsed > pilot.Earliest + pilot.Months)) return null;
            if (power == null && pilot.Sector != "Manufacturing") return old;
        }
        else if (old == null && (month.Month != 1 || output <= 0 || free < output * .10 ||
            country.Progress is not { GrowthMonths: >= 6 } || stress > .35 || construction < .90 ||
            RandomEventCalendar.Sample(scenario.EventSeed, month, "industrial-project", country.Id) >= .08))
            return null;

        var plan = pilot ?? new Plan("Industrial park", "Manufacturing", 0, 24, .24 * output, .70, 0, 0, .012);
        var budget = old?.BudgetUsd ?? plan.DomesticCost;
        var inputs = Math.Clamp(Math.Min(development.Observation.EnergyCoverage, development.InputCoverage), 0, 1);
        var pace = Math.Clamp(Math.Min(inputs, construction) * (1 - .5 * stress), 0, 1);
        var paid = Math.Min(.25 * free, budget / plan.Months * pace);
        var before = old?.SpentUsd ?? 0;
        var spent = Math.Min(budget, before + paid);
        if (budget - spent < 1e-9) spent = budget;
        var progress = spent / budget;
        var previous = old?.OperatingShare ?? 0;
        // Four independent units. A unit accepted at this close first produces next month.
        var commissioned = progress < plan.FirstUnit ? 0 :
            .25 * (1 + Math.Floor(3 * (progress - plan.FirstUnit) / (1 - plan.FirstUnit) + 1e-9));
        var added = (commissioned - previous) * plan.AnnualTwh / 12;
        var deposit = previous == 0 && commissioned > 0 ? plan.Deposit : 0;
        var realized = 0d;
        var gain = previous * plan.Productivity * inputs;
        if (power != null && plan.AnnualTwh > 0)
        {
            var oil = plan.Sector == "Oil";
            var capacity = oil ? power.Fuels[0].Capacity : power.Plants[4].Capacity;
            var delivered = oil ? power.Fuels[0].Production : Math.Max(0, power.Plants[4].Output - power.Spill);
            var projectShare = capacity > 0 ? Math.Min(1, previous * plan.AnnualTwh / (12 * capacity)) : 0;
            realized = delivered * projectShare;
            var baseOutput = scenario.Countries.First(c => c.Id == country.Id);
            var fx = scenario.Currencies.First(c => c.Id == baseOutput.CurrencyId).UnitsPerDollar;
            var monthly = baseOutput.Regions.Sum(r => r.MonthlyOutputMillions) / fx;
            gain = Math.Min(2, realized * plan.ValuePerTwh / Math.Max(.001, monthly));
        }
        return new(plan.Name, plan.Sector, progress, commissioned, spent - before, spent, realized, gain, budget, added, deposit);
    }
}
