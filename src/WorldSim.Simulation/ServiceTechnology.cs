using WorldSim.Core;

namespace WorldSim.Simulation;

// The grade identifies a cohort for its entire life. Effective power is evaluated on the day of use.
internal readonly record struct ServiceTechnology(double Sensors, double Weapons, double Protection,
    double Training, double Availability, double Imported, double Age)
{
    internal double Power => (.32 * Sensors + .42 * Weapons + .26 * Protection) * (.6 + .4 * Training);

    internal static DefenseState Invest(DefenseState force, DateOnly month)
    {
        if (force.Composition == null || force.Refits?.Month >= month) return force;
        var prior = force.Refits;
        double Renewal(MilitaryBranch branch, double previous)
        {
            var service = force.Composition.Services.FirstOrDefault(x => x.Plan.Branch == branch);
            var share = service?.Spent > 0 ? (service.Investment ?? 0) / service.Spent.Value : 0;
            return previous + Math.Clamp(share * 5, 0, 1.5) * (force.Stores?.Availability ?? 1) / 12;
        }
        var plan = new Modernisation(month, Renewal(MilitaryBranch.Land, prior?.Land ?? 0),
            Renewal(MilitaryBranch.Air, prior?.Air ?? 0), Renewal(MilitaryBranch.Navy, prior?.Navy ?? 0));
        return plan is { Land: 0, Air: 0, Navy: 0 } ? force : force with { Refits = plan };
    }

    internal static ServiceTechnology For(DefenseState force, EquipmentCategory category, int grade, DateOnly date,
        bool purchased = false, int baseline = 50)
    {
        var industry = EquipmentTechnology.Opening(force.CountryId, baseline);
        var domestic = industry.Domestic(category);
        var naval = EquipmentRoster.UsesFleetRegister(category);
        var air = category == EquipmentCategory.Aircraft;
        var years = Math.Max(0, date.Year - 2000);
        var refit = naval ? force.Refits?.Navy : air ? force.Refits?.Air : force.Refits?.Land;
        var renewal = Math.Min(years, (refit ?? 0) * (.55 + .65 * domestic));
        var age = Math.Max(0, years - renewal);
        var imports = 1 - domestic;
        if (force.Industry is { Budget: > 0 } plant)
            imports = .65 * imports + .35 * Math.Clamp(plant.Imports / plant.Budget, 0, 1);
        if (purchased)
        {
            // Delivered cohorts age from the actual order, not the scenario start.
            double elapsed = 0;
            var deliveries = 0;
            foreach (var order in force.EquipmentPurchases ?? [])
                if (order.Status == ProcurementStatus.Delivered && order.SettledOn is { } settled && settled <= date &&
                    order.TechPower == grade && EquipmentRoster.CategoryOf(order.Type) == category)
                {
                    elapsed += (date.DayNumber - settled.DayNumber) / 365.25;
                    deliveries++;
                }
            age = deliveries == 0 ? 0 : elapsed / deliveries;
            renewal = 0;
            if (grade > industry.Grade(category) + 10) imports = Math.Max(imports, .85);
        }
        var restricted = false;
        foreach (var restriction in force.Industry?.Restrictions ?? [])
            if (restriction.Buyer == force.CountryId)
            {
                restricted = true;
                break;
            }
        var parts = Math.Clamp(force.Stores?.Availability ?? 1, 0, 1) * (1 - (restricted ? .48 * imports : 0));
        var branch = naval ? MilitaryBranch.Navy : air ? MilitaryBranch.Air : MilitaryBranch.Land;
        ServiceAccounts? service = null;
        foreach (var account in force.Composition?.Services ?? [])
            if (account.Plan.Branch == branch)
            {
                service = account;
                break;
            }
        var practice = service?.Spent > 0 ? Math.Clamp((service.Operations ?? 0) * 3 / service.Spent.Value, 0, 1) : .5;
        var training = Math.Clamp(.006 * force.Readiness + .25 * practice + .15 * domestic, 0, 1);
        var complexity = category switch
        {
            EquipmentCategory.AircraftCarriers => 1.35,
            EquipmentCategory.Submarines or EquipmentCategory.Aircraft => 1.18,
            EquipmentCategory.Artillery => .72,
            _ => 1
        };
        var upkeep = Math.Clamp(1 - complexity * (.24 * (1 - training) + .008 * age + .38 * (1 - parts)), .12, 1);
        var level = Math.Clamp((grade + .62 * renewal - .68 * age) / 100, .04, 1);
        return new(Math.Clamp(level + .06 * (practice - .5), 0, 1), level * (.75 + .25 * parts),
            Math.Sqrt(level) * (.8 + .2 * domestic), training, upkeep * parts, imports, age);
    }
}
