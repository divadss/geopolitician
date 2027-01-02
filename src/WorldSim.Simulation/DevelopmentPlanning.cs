using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DevelopmentPlanning
{
    internal static double BirthWeight(string region, int? limit, double urban, double enforcement = 1)
    {
        if (limit == null) return 1;
        var local = RegionalProfile.For(region)?.Urban ?? urban;
        var coverage = Math.Clamp(enforcement * (.25 + .75 * local), 0, 1);
        return 1 - coverage * (limit == 1 ? .23 : limit == 2 ? .085 : .015);
    }

    internal static bool Registration(CountryState country, string? region = null) =>
        country.CivicAccess?.Residence >= .35 && (region == null || EconomicHistory.Local(region)?.SeparateResidence != true);

    internal static long? Nonlocal(CountryState country, RegionState region, long people, long arrivals,
        long departures, double urban)
    {
        if (!Registration(country, region.Id)) return null;
        var before = region.District?.Market?.Nonlocal ?? EconomicHistory.Province(region.Id)?.Nonlocal ??
            (long)Math.Round(people * .08 * urban);
        // Temporary residents leave more often. Local registration changes
        // access to services, never the number of people in the district.
        var barrier = country.CivicAccess?.Residence ?? 0;
        var exits = departures * Math.Min(1, 2.5 * before / Math.Max(1L, people + departures - arrivals));
        var conversions = before * (.0007 + .005 * (1 - barrier) * (1 - .6 * urban));
        return Math.Clamp((long)Math.Round(before + arrivals * Math.Min(1, .6 + .7 * barrier) - exits - conversions), 0, people);
    }

    internal static PlanningCouncil? Review(CountryState country, DateOnly month, ConstitutionalRules? initial = null)
    {
        var regime = country.Institutions?.Government;
        var charter = regime == null ? initial : regime.Charter;
        if (regime?.Suspended == true || charter is not { Executive: ExecutiveModel.Party, Leadership.PlanTarget: { } benchmark } ||
            country.EconomyReport is not { } economy || country.Development is not { } development) return null;
        var last = country.Progress?.Council;
        var opening = (month.Year - 1) / 5 * 5 + 1;
        var renewed = last?.StartYear != opening;
        var target = renewed ? benchmark + .01 * ((last?.Performance ?? 1) - 1) : last!.TargetGrowth;
        var jobs = development.Observation.Employment;
        var growth = economy.AnnualGrowth;
        var score = Math.Clamp(.7 * (growth ?? target) / target + .3 * (1 + 6 * (jobs - .95)), 0, 1.4);
        var months = renewed ? 1 : last!.Months + 1;
        var performance = renewed ? score : last!.Performance + (score - last.Performance) / months;
        // Influence shifts gradually with outcomes. An existing plan keeps its
        // target and allocation mandate until the next five-year review.
        var caucus = regime?.Committee?.Agenda ?? 0;
        var reform = .32 + .22 * (1 - score) + .1 * (economy.External.Other?.ExportDemand ?? 1) + .08 * caucus;
        var industry = .24 - .08 * caucus + .30 * (country.Access?.Planning ?? .5) + .18 * (1 - (economy.External.Other?.InputCoverage ?? 1));
        var welfare = .20 + .5 * economy.Households.Poverty + .45 * (country.CivicAccess?.Grievance ?? 0);
        var sum = reform + industry + welfare;
        double Shift(double? old, double value) => old is null ? value / sum : .93 * old.Value + .07 * value / sum;
        var reformers = Shift(last?.Reformers, reform);
        var planners = Shift(last?.Planners, industry);
        var social = 1 - reformers - planners;
        var allocation = renewed ? Math.Clamp(.12 * (planners - social) + .025 * (1 - performance), -.05, .06)
            : last!.IndustryShift;
        return new(opening, target, months, performance, reformers, planners, social, allocation, Legislation.Current(country.Institutions).ChildLimit);
    }
}
