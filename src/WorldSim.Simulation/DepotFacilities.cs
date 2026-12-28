using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DepotFacilities
{
    internal static AmmunitionLoad Fit(AmmunitionLoad cargo, double room) =>
        room <= 0 ? default : cargo.Tons <= room ? cargo : cargo.Scale(room / cargo.Tons);

    // Suspect lots require additional inspection before issue. Unissued
    // rounds stay physically present and remain part of the national balance.
    internal static RegionalWarehouse InspectIssue(RegionalWarehouse depot, DepotFacility? facility)
    {
        if (facility == null || depot.Used.Rounds.Tons <= 0) return depot;
        var aged = WarProduction.Unit((facility.AgeDays - 365) / 1825);
        var impaired = WarProduction.Unit((.75 - facility.Condition) / .75);
        if (aged == 0 && impaired == 0) return depot;
        var held = depot.Used.Rounds.Scale(.16 * aged + .4 * impaired);
        var issued = depot.Used.WithRounds(depot.Used.Rounds.Minus(held));
        return depot with
        {
            Used = issued,
            Stock = depot.Stock.WithRounds(depot.Stock.Rounds.Add(held)),
            Coverage = CampaignModel.CargoCoverage(issued, depot.Demand)
        };
    }

    // Operations already pay for transport. Only the remaining budget can
    // maintain shelters, repair damage and then add storage. Express the
    // work in the same funded person-days as ordinary deployment logistics.
    internal static RegionalDeploymentSupply Advance(RegionalDeploymentSupply row, RegionalDeploymentSupply? prior,
        MovementDay day, string owner, bool paused, double unitCost, ref double remaining)
    {
        if (row.Warehouse is not { } depot) return row;
        var old = prior?.Facility;
        var date = day.Date;
        if (old?.On >= date) return row with { Facility = old };
        var demand = depot.Demand.Ammunition;
        var elapsed = old == null ? 0 : date.DayNumber - old.On.DayNumber;
        var retained = Math.Max(0, (prior?.Warehouse?.Stock.Ammunition ?? 0) - depot.Forwarded.Ammunition);
        var stored = retained + depot.Incoming.Ammunition + depot.Received.Ammunition;
        var age = stored <= 0 ? 0 : ((old?.AgeDays ?? 0) + elapsed) * (retained / stored);
        // Troops bring a field magazine. A legacy save may already have a
        // larger stock, which is taken as evidence of existing storage.
        var built = old?.BuiltTons ?? Math.Max(stored, Math.Max(.002 * row.Personnel, demand * 1.5));
        if (old == null && !depot.OnRoute.IsEmpty)
            built = Math.Max(built, stored + depot.OnRoute.Sum(batch => batch.Cargo.Ammunition));
        if (built <= 0 && old == null) return row;
        var condition = old?.Condition ?? 1;
        if (old != null)
            foreach (var raid in StrategicIncidentCalendar.On(day.Security.StrategicHistory, old.On))
                if (raid.Mission is { Hits: > 0, Contact.Target: StrikeTarget.Depot } hit && hit.Contact.Enemy == owner &&
                    (hit.Contact.Warehouse ?? hit.Contact.Region) == row.RegionId)
                    condition = Math.Max(0, condition - Math.Min(.55, .08 + hit.Supplies.Ammunition / Math.Max(1, built)));

        var access = paused || day.Blocked(row.RegionId) ? 0 : day.SupplyCapacity(row.RegionId);
        var upkeep = built * .004 / CampaignFreight.StandardLoad;
        var paid = Math.Min(remaining, upkeep * access);
        remaining -= paid;
        var service = upkeep > 0 ? paid / upkeep : 0;
        var priorLevel = prior?.Depot ?? 0;
        var level = row.Depot > priorLevel ? priorLevel + (row.Depot - priorLevel) * service : row.Depot;
        var regional = old?.Role == "Regional" || level >= .25 && day.Domestic(owner, row.RegionId);
        var wear = (regional ? .002 : .004) * (1 - service) * elapsed;
        condition = WarProduction.Unit(condition - wear);
        var repair = Math.Min(1 - condition, .025 * service);
        var repairCost = Math.Min(remaining, repair * built / CampaignFreight.StandardLoad);
        remaining -= repairCost;
        if (built > 0) condition = WarProduction.Unit(condition + repairCost * CampaignFreight.StandardLoad / built);
        var objective = demand * (regional ? 3 + level : 1.5 + level);
        var expansion = Math.Min(Math.Max(0, objective - built), demand * .08 * service * condition);
        var investment = Math.Min(remaining, expansion / CampaignFreight.StandardLoad);
        remaining -= investment;
        built += investment * CampaignFreight.StandardLoad;
        var shortage = old?.ShortageDays ?? 0;
        if (demand > 0 && depot.Used.Ammunition < .7 * demand) shortage = Math.Min(30, shortage + 1);
        else if (demand <= 0 || depot.Used.Ammunition >= .9 * demand) shortage = Math.Max(0, shortage - 2);
        return row with
        {
            Depot = level,
            Facility = new(regional ? "Regional" : "Field", old?.OpenedOn ?? date, date,
                built * (.25 + .75 * condition), built, condition, age, (paid + repairCost) * unitCost,
                investment * unitCost, shortage)
        };
    }

    // The monthly inspection is staggered by opening date. Age is a mean
    // across the stock. Retire a small fraction at a time, never an entire
    // magazine at an arbitrary birthday. The caller posts these losses once
    // after today's combat expenditure and air raids have settled.
    internal static SecurityState Retire(SecurityState state, DateOnly date)
    {
        ImmutableArray<DefenseState>.Builder? changes = null;
        foreach (var (i, force) in state.Defense.Index())
        {
            if (force.Sustainment?.On != date || force.DeploymentSupply is not { } supply) continue;
            ImmutableArray<RegionalDeploymentSupply>.Builder? rows = null;
            foreach (var (j, row) in supply.Regions.Index())
            {
                if (row.Facility is not { ExpiredToday.Tons: 0 } site || site.On != date || site.AgeDays <= 180 ||
                    (date.DayNumber - site.OpenedOn.DayNumber) % 30 != 0 ||
                    row.Warehouse is not { Stock.Rounds.Tons: > 0 } depot) continue;
                var age = WarProduction.Unit((site.AgeDays - 3650) / 3650);
                var exposure = WarProduction.Unit((site.AgeDays - 180) / 730) * (1 - site.Condition);
                var fraction = .002 * age + .006 * exposure;
                if (fraction <= 0) continue;
                var expired = depot.OnLand.Scale(fraction);
                if (expired.Tons <= 0) continue;
                rows ??= supply.Regions.ToBuilder();
                rows[j] = row with
                {
                    Facility = site with { ExpiredToday = expired },
                    Warehouse = depot with
                    {
                        Stock = depot.Stock.WithRounds(depot.Stock.Rounds.Minus(expired)),
                        Aboard = Math.Min(1, depot.Embarked.Tons / (depot.Stock.Ammunition - expired.Tons))
                    }
                };
            }
            if (rows == null) continue;
            changes ??= state.Defense.ToBuilder();
            changes[i] = force with { DeploymentSupply = supply with { Regions = rows.MoveToImmutable() } };
        }
        return changes == null ? state : state with { Defense = changes.MoveToImmutable() };
    }
}
