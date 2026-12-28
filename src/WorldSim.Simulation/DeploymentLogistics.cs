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
            ? force?.DeploymentSupply?.At(formation.Mission!.RegionId)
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

    // Both limits use personnel equivalents. A mature corridor discounts
    // the space taken by its own cargo, never the bill for those supplies.
    internal readonly record struct SupportRoom(double Funding, double Freight,
        IReadOnlyDictionary<string, double>? Routes = null)
    {
        internal static readonly SupportRoom Unlimited = new(double.PositiveInfinity, double.PositiveInfinity);
        internal double Rate(string region) => Routes?.GetValueOrDefault(region, 1) ?? 1;
        internal double People(double rate = 1) =>
            rate > 0 ? Math.Floor(Math.Max(0, Math.Min(Funding, Freight * rate))) : 0;
        internal SupportRoom Share(int weight, int total) =>
            new(Funding * weight / total, Freight * weight / total, Routes);
        internal SupportRoom Spend(int people, double rate) =>
            new(Funding - people, Freight - people / rate, Routes);
    }

    private static Dictionary<string, double>? GroundFactors(IEnumerable<FormationFront> fronts)
    {
        Dictionary<string, double>? routes = null;
        foreach (var front in fronts)
        {
            var rate = GroundFactor(front);
            if (rate <= 1) continue;
            routes ??= new(StringComparer.Ordinal);
            routes[front.RegionId] = Math.Max(rate, routes.GetValueOrDefault(front.RegionId));
        }
        return routes;
    }

    internal static SupportRoom Remaining(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date,
        IEnumerable<ArmyFormation> formations, IEnumerable<FormationFront> fronts, double coverage)
    {
        var routes = GroundFactors(fronts);
        double demand = 0, transport = 0;
        foreach (var group in formations)
        {
            if (!IsAway(group)) continue;
            demand += group.Personnel;
            var mission = group.Mission!;
            var efficiency = mission.Lift switch
            {
                { Equipped: true } lift => Math.Max(1, lift.Sustainment),
                null => routes?.GetValueOrDefault(mission.RegionId, 1) ?? 1,
                _ => 1
            };
            transport += group.Personnel / efficiency;
        }
        var room = CampaignFreight.People(force, policy) / coverage - transport;
        var budget = FundedCapacity(force, policy, date, double.PositiveInfinity) / coverage - demand;
        return new(Math.Max(0, budget), Math.Max(0, room), routes);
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
        var loads = ArmyFormations.For(composition).Where(IsAway).ToLookup(g => g.Mission!.RegionId, StringComparer.Ordinal);
        var old = force.DeploymentSupply;
        if (loads.Count == 0 && old is null) return force;
        var demand = new Dictionary<string, int>(loads.Count, StringComparer.Ordinal);
        Dictionary<string, double>? seaAndAir = null;
        foreach (var group in loads)
        {
            var personnel = 0;
            double? sustainment = null;
            foreach (var unit in group)
            {
                personnel = checked(personnel + unit.Personnel);
                if (unit.Mission?.Lift is { Arrived: true } lift)
                    sustainment = Math.Max(sustainment ?? double.NegativeInfinity, lift.Sustainment);
            }
            demand.Add(group.Key, personnel);
            if (sustainment is { } level) (seaAndAir ??= new(StringComparer.Ordinal)).Add(group.Key, level);
        }
        var prior = (old?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var unitCost = policy.DailyCostMillionsPerThousand / 1_000;
        // Supplying troops already in theatre requires less space than moving an entire formation.
        // The operations budget and daily embarkation limit still apply.
        var established = GroundFactors(fronts ?? []);
        var available = FundedCapacity(force, policy, date, double.PositiveInfinity);
        double Efficiency(string region) => Math.Max(seaAndAir?.GetValueOrDefault(region, 1) ?? 1,
            established?.GetValueOrDefault(region, 1) ?? 1) * (1 + .35 * (prior.GetValueOrDefault(region)?.Depot ?? 0));
        var regions = ImmutableArray.CreateBuilder<RegionalDeploymentSupply>(demand.Count);
        double delivered = 0;
        Dictionary<string, RegionalWarehouse>? warehouses = null;
        Dictionary<string, double>? reachable = null;
        double fundingRatio = 0, freightLimit = 0, allocated = 0;
        ImmutableArray<DepotTransfer>.Builder? transfers = null;
        if (force.Deployment != null && traffic != null)
        {
            freightLimit = CampaignFreight.FreightLimit(force, traffic, available);
            if (force.Sustainment != null && prior.Count != 0) transfers = ImmutableArray.CreateBuilder<DepotTransfer>(0);
            warehouses = CampaignFreight.Supply(force, demand, loads, prior, fronts ?? [], traffic, available, Efficiency,
                out delivered, transfers, freightLimit);
            allocated = delivered;
        }
        else
        {
            // Only the aggregate model needs a personnel coverage estimate.
            // Physical warehouses already account for deliveries and cost.
            reachable = demand.ToDictionary(pair => pair.Key,
                pair => Math.Min(pair.Value, policy.DailyTransportCapacity * Efficiency(pair.Key) * (1 - (regionalLosses?.GetValueOrDefault(pair.Key) ?? 0))),
                StringComparer.Ordinal);
            var requested = reachable.Values.Sum();
            var freight = reachable.Sum(p => p.Value / Efficiency(p.Key));
            fundingRatio = requested > 0 ? Math.Min(1, Math.Min(available / requested, policy.DailyTransportCapacity / freight)) : 0;
            allocated = requested * fundingRatio;
        }
        var worksBudget = unitCost > 0 ? Math.Max(0, available - allocated) : 0;
        var remaining = worksBudget;
        foreach (var region in demand.Keys.Union(prior.Keys, StringComparer.Ordinal))
        {
            var personnel = demand.GetValueOrDefault(region);
            var previous = prior.GetValueOrDefault(region);
            void Register(RegionalDeploymentSupply row, bool paused = false)
            {
                if (force.Sustainment != null && traffic != null && row.Warehouse != null)
                    row = DepotFacilities.Advance(row, previous, traffic, force.CountryId, paused, unitCost, ref remaining);
                regions.Add(row);
            }
            // A review freezes reinforcements, but soldiers still in contact need supplies.
            bool InField() => personnel > 0 && fronts?.Any(f => f.RegionId == region && f.Condition != null) == true;
            var cutOff = force.Sustainment != null && traffic?.DepotCutOff(force.CountryId, region) == true;
            var suspended = previous?.WithdrawUntil is { } until && until > date && !InField();
            var parked = force.Sustainment != null && warehouses?.ContainsKey(region) != true &&
                previous?.Warehouse is { } kept && (kept.Stock.Rounds.Tons > 0 || !kept.OnRoute.IsEmpty ||
                    old?.Incoming(region).Tons > 0);
            RegionalWarehouse? Hold() => previous?.Warehouse is { } held ?
                new RegionalWarehouse(held.Stock, default, default, default, default, default, 0, held.Repairs)
                { Aboard = held.Aboard, OnRoute = cutOff ? [.. held.OnRoute.Where(s => s.Due > date)] : held.OnRoute } : null;
            if (cutOff || suspended || parked && personnel == 0)
            {
                // Preserve even a depot whose last unit just withdrew until
                // control is settled tonight. Diverted shipments return to the
                // free balance on their due date, never to the occupying force.
                var paused = Hold();
                if (personnel == 0 && cutOff && paused is not ({ Stock.Rounds.Tons: > 0 } or { OnRoute.IsEmpty: false })) continue;
                var priorRow = previous ?? new(region, personnel, 0, 0, null);
                Register(priorRow with { Personnel = personnel, Coverage = 0, Warehouse = paused }, cutOff || suspended);
                continue;
            }
            if (personnel == 0)
            {
                if (previous != null && warehouses?.GetValueOrDefault(region) is { } idle)
                    Register(previous with { Personnel = 0, Depot = Math.Max(0, previous.Depot - .02), Warehouse = idle });
                continue;
            }
            var supplied = reachable == null ? 0 : reachable[region] * fundingRatio;
            var warehouse = warehouses?[region];
            var coverage = warehouse?.Coverage ?? supplied / personnel;
            // While a physical deployment plan is inactive, keep its balance
            // separate from the aggregate service rate for troops still away.
            if (parked) warehouse = Hold();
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
            Register(new(region, personnel, coverage, shortfallDays, withdrawUntil) { Depot = depot, Warehouse = warehouse });

            void Report(string type, string title, string explanation) => events.Add(new(
                FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{force.CountryId}-{region}"),
                type, date, force.CountryId, region, title, explanation, null));
        }
        var queue = old?.Transfers;
        if (transfers is { Count: > 0 }) queue = (queue ?? []).AddRange(transfers);
        return force with
        {
            DeploymentSupply = (old ?? new([], 0)) with
            {
                Regions = regions.DrainToImmutable(),
                Transfers = queue,
                AccruedCost = (old?.AccruedCost ?? 0) + (delivered + (worksBudget - remaining)) * unitCost,
                IssuedOn = warehouses != null && force.Sustainment != null ? date : null,
                SpareFreightTons = warehouses == null || force.Sustainment == null ? 0 :
                    Math.Max(0, Math.Min(remaining * CampaignFreight.StandardLoad,
                        freightLimit - delivered * CampaignFreight.StandardLoad))
            }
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
