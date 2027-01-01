using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CivicExposure
{
    internal static LocalResilience Region(CountryState country, RegionState r, LocalResilience? old,
        DateOnly date, int seed, double conflict, bool coastal, double rain, double delivery, double budget,
        double treatment, double stress, double gridCoverage = 1)
    {
        var exposure = Exposure.For(country.Id);
        var local = r.Id switch
        {
            "IL-JM" or "PS-GZZ" or "PS-WBK" => 1,
            "IL-TA" or "IL-M" => .63,
            "IL-Z" or "IL-HA" or "IL-D" => .77,
            _ => .42 + .37 * Math.Clamp(((r.District?.Identity ?? 25) - 25) / 45, 0, 1)
        };
        var grievance = Math.Max(0, .62 - r.Satisfaction / 100) + .42 * (1 - r.Employment)
            + .35 * Math.Max(0, (r.District?.Identity ?? 0) / 100 - .55);
        var trigger = country.Development?.Pressure?.Stage switch
        {
            "Public protests" => .2,
            "Confidence crisis" => .34,
            _ => 0
        };
        trigger = Math.Max(trigger, .85 * Nutrition.Risk(r));
        // Persistent hardship raises vulnerability, but a quiet region needs a trigger for a large shock.
        var district = country.PublicOrder?.Districts.FirstOrDefault(x => x.Region == r.Id);
        var tension = Math.Clamp(.002 * (district?.Memory ?? 0) + local * conflict + grievance * (.6 + .4 * Math.Max(conflict, trigger)) + trigger, 0, 1);
        var draw = RandomEventCalendar.Sample(seed, date, "civil-unrest", r.Id);
        var unrest = old?.Unrest ?? 0;
        var months = old?.Months ?? 0;
        if (unrest < .06)
            unrest = draw < .27 * Math.Pow(Math.Max(0, tension - .38), 2) ? .45 + .45 * tension : 0;
        else
            unrest = Math.Clamp(unrest * .96 + .09 * (tension - .43) + .12 * (.5 - draw)
                - .0009 * months - .017 * delivery, 0, 1);
        if (district != null && country.PublicOrder!.Reviewed == date.AddMonths(-1))
            unrest = Math.Clamp(unrest - district.Relief, 0, 1);
        var risk = Math.Clamp(.075 * Math.Max(0, tension - .2) + .77 * unrest + .22 * (r.District?.Damage ?? 0), 0, 1);

        // Only a share of the settled local budget is eligible. All capacities are fractions of local demand.
        var scarcity = Math.Clamp(((exposure.Stress ?? 0) - .2) / 1.2, 0, 1);
        var waterBudget = budget * Math.Clamp(stress * .27 + scarcity * .09, 0, .32);
        var funding = Math.Clamp(waterBudget / Math.Max(.001, r.NominalOutput * .002), 0, 1) * delivery;
        var reuse = Math.Clamp((old?.Recycling ?? .12 * treatment) + .003 * funding * (.3 + treatment), 0, .38);
        var irrigation = Math.Clamp((old?.Irrigation ?? 0) + .0025 * funding, 0, .28);
        var plants = old?.Desalination ?? ExporterProfile.For(country.Id)?.Desalination ?? 0;
        var construction = old?.Construction ?? 0;
        if (coastal && scarcity > .25 && plants < .48 && (stress > .17 || construction > 0))
        {
            construction += funding / 24;
            if (construction >= 1)
            {
                plants = Math.Min(.48, plants + .08);
                construction -= 1;
            }
        }
        var grid = Math.Clamp(r.EnergyCoverage, 0, 1) * gridCoverage;
        var reserve = Math.Clamp((old?.Groundwater ?? 1) + .006 * (rain - .86) -
            .004 * Math.Max(0, scarcity - reuse - irrigation - plants * grid), 0, 1);
        double pumping = 0, rationed = 0;
        var farmsProfile = EconomicHistory.Emerging(country.Id);
        var coverage = IrrigationModel.Coverage(r, country.Id);
        var farmWater = IrrigationModel.FarmWater(country.Id) ??
            (farmsProfile is { FoodReserve: > 0 } ? .50 + .42 * coverage : 0);
        if (farmWater > 0)
        {
            // Municipal/industrial draw has priority. Unmet irrigation affects
            // next season's yield, pumping consumes power in the next dispatch.
            var farms = farmWater * (1 - irrigation) * Math.Clamp(1.7 - .7 * rain, .65, 1.6);
            var towns = (1 - farmWater) * (1 + .2 * stress);
            var surface = Math.Max(0, (1 - .63 * scarcity) * rain + reuse + plants * grid);
            var withdrawal = Math.Max(0, farms + towns - surface);
            var stock = old?.Groundwater ?? 1;
            var price = country.EconomyReport?.External.Electricity ?? 1;
            pumping = Math.Min(withdrawal, .85 * grid * Math.Sqrt(stock) / Math.Max(.7, price));
            rationed = Math.Clamp((withdrawal - pumping) / Math.Max(.01, farms), 0, 1);
            // Where desalination supplies towns, keep their existing reserve
            // balance and its dependence on the grid. Farm withdrawals also
            // enter the district's metered water account in CloseCommunity.
            var network = Math.Min(1, plants / Math.Max(.01, 1 - farmWater));
            var aquifer = Math.Clamp(stock + .004 * rain - .018 * pumping, 0, 1);
            reserve = aquifer + network * (reserve - aquifer);
        }
        return new(tension, unrest, unrest >= .06 ? months + 1 : 0, risk, reserve, reuse, irrigation,
            plants, construction, .11 * plants + .025 * reuse +
                IrrigationModel.NetworkPower(pumping, farmWater, r.RuralLand != null), waterBudget)
        { IrrigationShortage = rationed };
    }

    internal static (double Digital, double Royalties) ServiceSupply(CountryState c, CivicEconomy sector)
    {
        var profile = Exposure.For(c.Id);
        var scale = Math.Max(0, c.Development!.Observation.NominalOutputUsd) *
            Math.Clamp(1 + .45 * sector.TechCycle - .4 * sector.Risk, 0, 1.5);
        var share = Math.Clamp((profile.Digital ?? 0) * (1 + sector.ServiceCapacity), 0, .15);
        return (scale * share, scale * Math.Clamp(profile.Royalties ?? 0, 0, .06));
    }

    internal static CivicEconomy Economy(CountryState c, double risk, double demand, DateOnly date,
        int seed, ImmutableArray<CivilRelation> ties)
    {
        var old = c.Society?.Civic;
        var e = c.EconomyReport!;
        var d = c.Development!;
        var profile = Exposure.For(c.Id);
        var arrivals = Math.Max(0, d.Observation.NetMigration) / (double)Math.Max(1L, d.Observation.Population);
        var integration = Math.Clamp((old?.IntegrationLoad ?? 0) * (.978 - .012 * d.Education) + arrivals, 0, .2);
        var reputation = Math.Max(risk, .948 * (old?.ReputationLoss ?? 0));
        var exposure = Math.Clamp((profile.Electronics ?? .04) + 4 * (profile.Digital ?? .003) +
            2 * (profile.Royalties ?? 0), 0, 1);
        var finance = e.Funding?.Stress ?? 0;
        var dependency = Math.Max(c.Progress?.Finance.Investors.Select(i => i.Influence / 100).DefaultIfEmpty().Max() ?? 0,
            e.Suppliers.Select(x => x.DeliveredUsd).DefaultIfEmpty().Max() / Math.Max(.01, d.Observation.NominalOutputUsd));
        dependency = Math.Clamp(dependency, 0, 1);
        var premium = Math.Min(.085, .036 * reputation + .008 * dependency * finance);
        // Shared external demand plus a local funding cycle.
        var shock = RandomEventCalendar.Sample(seed, new DateOnly(date.Year, 1, 1), "global-ict", "cycle") - .5;
        var cycle = Math.Clamp(.88 * (old?.TechCycle ?? 0) + .12 *
            (2.5 * demand + .7 * shock - finance - .55 * risk), -1, 1);
        var venture = Math.Max(0, e.Industries.Sum(i => i.Investment)) *
            Math.Clamp(.09 * exposure * d.Education * (1 + cycle) * (1 - finance) * (1 - risk), 0, .1);
        var autonomy = CivilRelations.Autonomy(c.Id);
        double capacity = 0, registered = 0;
        if (EconomicHistory.Emerging(c.Id) is { } economy)
        {
            var entry = (c.Institutions?.Practice.Axes.Economic.BusinessEntry ?? 50) / 100;
            var administration = (c.Society?.Administration ?? 50) / 100;
            var conditions = Math.Clamp((entry + administration) / 2 - finance - risk, -1, 1);
            var firms = e.Industries.Sum(i => (double)i.Small + i.Medium + i.Large);
            var entryRate = e.Industries.Sum(i => (double)i.Opened) / Math.Max(1, firms);
            registered = Math.Clamp((old?.Formalization ?? 0) + Math.Min(.0025, .0007 + .08 * entryRate) * conditions, 0, .14);
            var skills = d.Education * (d.Rural?.Electricity ?? 1);
            var expansion = (.5 + skills) * (1 + cycle) * (1 - finance) - risk;
            capacity = Math.Clamp((old?.ServiceCapacity ?? 0) + economy.Outsourcing * expansion / 60,
                0, 1.6 * economy.Outsourcing);
        }
        return new(risk, reputation, integration, cycle, venture, e.DigitalExportsUsd, e.RoyaltiesUsd, premium, dependency, autonomy, ties)
        { Formalization = registered, ServiceCapacity = capacity };
    }
}
