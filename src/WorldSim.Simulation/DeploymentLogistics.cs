using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DeploymentLogistics
{
    internal const int ReinforcementHorizon = 7;

    // A short rest or a busy corridor can delay a march without cancelling
    // it. A denied route no longer keeps another operation on hold.
    internal static bool Approaching(FormationMovement? march, string region) =>
        march is { WaitingDays: < ReinforcementHorizon } && march.DestinationRegionId == region &&
        FormationTravel.HasPassage(march);

    // Zero means no confirmed arrival. A unit at a departure hub is still
    // waiting if its equipment must travel on the same ship or aircraft.
    internal static int IncomingDays(ArmyFormation unit, DateOnly date)
    {
        if (unit.Movement is { } march)
            return march is { Waiting: null, WaitingDays: 0 } &&
                (unit.Mission == null || unit.Mission.RegionId == march.DestinationRegionId)
                ? Math.Max(1, march.ArrivesOn.DayNumber - date.DayNumber) : 0;
        if (unit.Mission?.Lift is not { Returning: false, Remaining: > 0, Approach: null } lift) return 0;
        var load = unit.Personnel + (lift.Freight == null ? lift.Cargo : 0);
        return lift.Loaded >= load ? lift.Remaining : 0;
    }

    internal static double Load(ArmyFormation group) => group.Branch != MilitaryBranch.Land ? 1 :
        group.Mobility == GroundMobility.Mechanized ? 1.5 : 1.15;

    internal static double NetworkGain(DefenseState force) => .45 * Math.Clamp(
        ((force.Deployment?.Theatres.Select(t => t.LogisticsDays).DefaultIfEmpty().Max() ?? 0) - 14) / 166d, 0, 1)
        * (force.Stores?.Availability ?? 1);

    internal static int MovementLimit(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date)
    {
        var expansion = force.Deployment?.Theatres.Select(t => t.Scale switch
        {
            "Total" or "Existential" => .5,
            "Major" or "Attrition" => .3,
            "Regional" => .1,
            _ => 0
        }).DefaultIfEmpty().Max() ?? 0;
        var depth = force.DeploymentSupply?.Regions.Select(r => r.Depot).DefaultIfEmpty().Max() ?? 0;
        var funding = FundedCapacity(force, policy, date, double.PositiveInfinity);
        var domestic = Math.Min(funding, policy.DailyTransportCapacity * (1 + expansion * depth + NetworkGain(force)));
        return (int)Math.Clamp(domestic + (force.Deployment?.SharedMovement ?? 0), 0, Math.Min(int.MaxValue, funding));
    }

    internal static int Dispatched(IEnumerable<ArmyFormation> roster, DateOnly date) =>
        (int)Math.Ceiling(roster.Where(g => g.Movement is { Purpose: MarchPurpose.Deployment } move &&
            move.StartedOn == date).Sum(g => g.Personnel * Load(g)) - 1e-7);

    public static bool IsAway(ArmyFormation formation) => formation.Mission is { } mission && (mission.Lift != null || formation.Home != mission.RegionId);

    // A recall releases the front, not the soldiers or the transport.
    // Keep counting the column in IsAway until the return is complete.
    internal static FormationMission? CommittedMission(ArmyFormation formation) =>
        formation.Mission is { Lift.Returning: true } ? null : formation.Mission;

    // A ground order is not proof of arrival. A disembarked formation keeps
    // its administrative home on the map and its actual station in the mission.
    internal static bool PresentAt(ArmyFormation group, string battle, string region) =>
        group.Movement == null && (group.Mission?.Lift is { } lift
            ? lift.Arrived && lift.LandingBattle == battle && group.Mission.RegionId == region
            : group.RegionId == region && (group.Mission == null || group.Mission.BattleId == battle));

    public static bool CanDeploy(DefenseState force, string region, DateOnly date)
    {
        foreach (var item in force.DeploymentSupply?.Regions ?? [])
            if (item.WithdrawUntil > date && item.RegionId == region) return false;
        return true;
    }

    public static double EffectivePersonnel(ArmyFormation formation, DefenseState? force)
    {
        var supply = IsAway(formation)
            ? force?.DeploymentSupply?.Regions.FirstOrDefault(item => item.RegionId == formation.Mission!.RegionId)
            : null;
        return formation.Personnel * (supply?.Coverage ?? 1) * (1 - formation.Fatigue / 250);
    }

    public static double FundedCapacity(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date, double sustainment = 1)
    {
        // Callers can request the funding ceiling with unlimited sustainment.
        // A force with no freight capacity cannot ship anything in that case either.
        var capacity = CampaignFreight.People(force, policy);
        if (capacity <= 0) return 0;
        var days = DateTime.DaysInMonth(date.Year, date.Month);
        var operations = force.Composition!.Services.Sum(item => item.Plan.BudgetShare * (1 - item.Plan.PayrollShare - item.Plan.InvestmentShare));
        var budget = force.ApprovedMonthlyBudget.GetValueOrDefault() * 0.75 * operations * policy.OperationsBudgetShare / days;
        var unitCost = policy.DailyCostMillionsPerThousand / 1_000;
        return Math.Min(capacity * sustainment, budget / unitCost);
    }

    internal static double FundedStrength(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date) =>
        FundedCapacity(force, policy, date, double.PositiveInfinity) / policy.MinimumCoverage;

    // A mature bridge consumes fewer daily transport slots per deployed
    // person. It never discounts payroll or the cost of supplies.
    internal static double GroundRoom(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date,
        double groundFactor, IEnumerable<ArmyFormation> formations)
    {
        double demand = 0, transport = 0;
        foreach (var group in formations.Where(IsAway))
        {
            demand += group.Personnel;
            var efficiency = group.Mission!.Lift is { Equipped: true } lift ? Math.Max(1, lift.Sustainment) : groundFactor;
            transport += group.Personnel / efficiency;
        }
        var room = CampaignFreight.People(force, policy) / policy.MinimumCoverage - transport;
        var budget = FundedStrength(force, policy, date) - demand;
        return Math.Floor(Math.Max(0, Math.Min(room * groundFactor, budget)));
    }

    internal static double GroundFactor(FormationFront front)
    {
        if (front.Limited || front.ActiveDays < 14 || front.Condition is not { Isolation: 0, Routes: > 0 } side) return 1;
        // A bad delivery day reduces the benefit of established supply routes
        // progressively, instead of closing all extra capacity at 60% coverage.
        var build = Math.Min(1.5 + 2 * front.Effort, (front.ActiveDays - 13) / 42d * (1 + front.Effort));
        var usable = Math.Clamp((side.Delivery - .2) / .4, 0, 1);
        var expansion = 1 + front.Effort * Math.Clamp((front.ActiveDays - 30) / 120d, 0, 1);
        if (side.Routes >= 2) expansion *= 1 + .35 * front.Effort * side.Delivery;
        return 1 + expansion * build * usable * side.Delivery * Math.Min(1, side.Routes / 2d);
    }

    internal static int RegionalRoom(FormationFront front, DeploymentLogisticsPolicy policy,
        double access, int assigned, DefenseState? force = null)
    {
        var capacity = (force == null ? policy.DailyTransportCapacity : CampaignFreight.People(force, policy)) *
            GroundFactor(front) * access;
        var coverage = Math.Min(1, policy.MinimumCoverage + .1);
        return (int)Math.Clamp(Math.Floor(capacity / coverage) - assigned, 0, int.MaxValue);
    }

    public static DefenseState Advance(DefenseState force, DeploymentLogisticsPolicy policy,
        IReadOnlyDictionary<string, double>? regionalLosses, DateOnly date, ImmutableArray<WorldEvent>.Builder events, IEnumerable<FormationFront>? fronts = null, MovementDay? traffic = null)
    {
        if (force.Composition is not { } composition) return force;
        var demand = ArmyFormations.For(composition).Where(IsAway)
            .GroupBy(item => item.Mission!.RegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Personnel), StringComparer.Ordinal);
        var old = force.DeploymentSupply;
        if (demand.Count == 0 && old is null) return force;
        var prior = (old?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var unitCost = policy.DailyCostMillionsPerThousand / 1_000;
        // Supplying troops already in theatre requires less space than moving an entire formation.
        // The operations budget and daily embarkation limit still apply.
        var seaAndAir = ArmyFormations.For(composition).Where(g => g.Mission?.Lift is { Arrived: true })
            .GroupBy(g => g.Mission!.RegionId).ToDictionary(g => g.Key, g => g.Max(u => u.Mission!.Lift!.Sustainment));

        var established = (fronts ?? []).Where(f => GroundFactor(f) > 1).GroupBy(f => f.RegionId)
            .ToDictionary(g => g.Key, g => g.Max(GroundFactor));
        var available = FundedCapacity(force, policy, date, double.PositiveInfinity);
        double Efficiency(string region) => Math.Max(seaAndAir.GetValueOrDefault(region, 1),
            established.GetValueOrDefault(region, 1)) * (1 + .35 * (prior.GetValueOrDefault(region)?.Depot ?? 0));
        var reachable = demand.ToDictionary(pair => pair.Key,
            pair => Math.Min(pair.Value, policy.DailyTransportCapacity * Efficiency(pair.Key) * (1 - (regionalLosses?.GetValueOrDefault(pair.Key) ?? 0))),
            StringComparer.Ordinal);
        var requested = reachable.Values.Sum();
        // Each corridor pays its own daily transport cost. A mature bridge cannot
        // subsidise an unrelated front which has no working supply route.
        var freight = reachable.Sum(p => p.Value / Efficiency(p.Key));
        var fundingRatio = requested > 0 ? Math.Min(1, Math.Min(available / requested, policy.DailyTransportCapacity / freight)) : 0;
        var regions = ImmutableArray.CreateBuilder<RegionalDeploymentSupply>();
        double delivered = 0;
        var warehouses = force.Deployment != null && traffic != null
            ? CampaignFreight.Supply(force, demand, prior, fronts ?? [], traffic, available, Efficiency, out delivered) : null;
        foreach (var region in demand.Keys.Concat(prior.Keys).Distinct(StringComparer.Ordinal))
        {
            var personnel = demand.GetValueOrDefault(region);
            var previous = prior.GetValueOrDefault(region);
            // A review freezes reinforcements, but soldiers still in contact need supplies.
            bool InField() => personnel > 0 && fronts?.Any(f => f.RegionId == region && f.Condition != null) == true;
            if (previous?.WithdrawUntil is { } until && until > date && !InField())
            {
                var paused = previous.Warehouse;
                if (paused is { ShoreTons: > 0 }) paused = paused with { ShoreTons = 0 };
                regions.Add(previous with { Personnel = personnel, Coverage = 0, Warehouse = paused });
                continue;
            }
            if (personnel == 0)
            {
                if (previous != null && warehouses?.GetValueOrDefault(region) is { } idle)
                    regions.Add(previous with { Personnel = 0, Depot = Math.Max(0, previous.Depot - .02), Warehouse = idle });
                continue;
            }
            var supplied = reachable[region] * fundingRatio;
            var warehouse = warehouses?.GetValueOrDefault(region);
            var coverage = warehouse?.Coverage ?? supplied / personnel;
            var shortfallDays = coverage < policy.MinimumCoverage ? (previous?.ConsecutiveShortfallDays ?? 0) + 1 : 0;
            DateOnly? withdrawUntil = previous?.WithdrawUntil > date ? previous.WithdrawUntil : null;
            if (shortfallDays >= policy.ShortfallDays && withdrawUntil == null)
            {
                withdrawUntil = date.AddDays(Math.Min(policy.ReviewDays, DateOnly.MaxValue.DayNumber - date.DayNumber));
                shortfallDays = 0;
                Report("deployment_supply_withdrawal", "Government withdraws an unsustainable deployment",
                    FormattableString.Invariant($"The deployment received {coverage:P0} of its supply requirement. Assignments are suspended until {withdrawUntil:yyyy-MM-dd}."));
                if (!InField()) supplied = coverage = 0;
            }
            else if (shortfallDays == 1)
            {
                Report("deployment_supply_shortfall", "Deployment supply falls short",
                    FormattableString.Invariant($"Transport capacity and funding covered {coverage:P0} of the deployment's requirement."));
            }
            if (warehouses == null) delivered += supplied;
            var depot = force.Deployment == null || withdrawUntil != null ? 0 :
                Math.Clamp((previous?.Depot ?? 0) + (coverage >= .85 ? .012 : coverage < .6 ? -.06 : 0), 0, 1);
            regions.Add(new(region, personnel, coverage, shortfallDays, withdrawUntil) { Depot = depot, Warehouse = warehouse });

            void Report(string type, string title, string explanation) => events.Add(new(
                FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{force.CountryId}-{region}"),
                type, date, force.CountryId, region, title, explanation, null));
        }
        return force with
        {
            DeploymentSupply = new(regions.ToImmutable(), (old?.AccruedCost ?? 0) + delivered * unitCost, old?.LastMonthSpending ?? 0)
        };
    }

    public static DefenseState Close(DefenseState force)
    {
        var operations = force.Composition?.Services.Sum(item => item.Operations ?? 0) ?? 0;
        return force with
        {
            DeploymentSupply = force.DeploymentSupply is { } supply
                ? supply with { AccruedCost = 0, LastMonthSpending = Math.Min(operations, supply.AccruedCost) } : null,
            Travel = force.Travel is { } travel ? new(new(), travel.Accrued.Scale(Math.Min(1,
                Math.Max(0, operations - (force.DeploymentSupply?.AccruedCost ?? 0)) / Math.Max(1e-12, travel.Accrued.Total)))) : null
        };
    }
}
