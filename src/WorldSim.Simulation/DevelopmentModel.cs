using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DevelopmentModel
{
    // Research costs increase with the number of national rollouts. This keeps
    // old saves and purchased progress on the same scale across all branches.
    private static readonly double[] RolloutCosts = [1.1, 1.6, 1.8, 2.4, 2.8, 3.2, 3.8, 4.5];
    internal static double NextMilestoneCost(int count) => count < RolloutCosts.Length ? RolloutCosts[count] : 0;

    private enum Branch { Digital, Industry, Energy }
    private static readonly (string Name, Branch Sector, string? First, string? Second)[] Milestones =
    [
        ("Broadband networks", Branch.Digital, null, null),
        ("Industrial automation", Branch.Industry, null, null),
        ("Smart electricity grids", Branch.Energy, null, null),
        ("Mobile internet", Branch.Digital, "Broadband networks", null),
        ("Advanced energy storage", Branch.Energy, "Smart electricity grids", null),
        ("Digital public services", Branch.Digital, "Mobile internet", null),
        ("Machine learning", Branch.Industry, "Broadband networks", "Industrial automation"),
        ("AI-assisted services", Branch.Digital, "Digital public services", "Machine learning")
    ];

    internal static double InvestmentProductivity(string group, double realIncome, double investment,
        double employment, double inputs, double power, double skills, double ventureReturn)
    {
        // Only equipment in productive use raises output per worker.
        var utilisation = Math.Clamp((employment - .70) / .22, 0, 1);
        var deepening = Math.Clamp((investment - .12) / .11, 0, 1);
        var capacity = deepening * utilisation * inputs * power;
        // Outside integrated manufacturing chains, some equipment
        // replaces obsolete plant before it raises capacity.
        if (group is "mixed" or "islands")
            return -.004 * (1 - .5 * capacity) * Math.Clamp(realIncome / 3000, 0, 1);
        var residual = group switch
        {
            // Venture-backed innovation already contributes to trend.
            "advanced" => Math.Max(0, .008 - ventureReturn),
            "industrializing" => .014,
            "resources" => .010,
            _ => 0
        };
        return residual * capacity * skills;
    }

    internal static double MarketIntegration(EuropeanUnion? europe, string id, DateOnly date)
    {
        if (europe is not { Dissolved: null } ||
            europe.Countries.GetValueOrDefault(id) is not { SingleMarket: true } participant) return 0;
        if (participant.Admitted is not { } joined) return 1;
        // Supplier qualification, training and equipment renewal take several
        // investment cycles. Accession alone does not change current output.
        var months = (date.Year - joined.Year) * 12 + date.Month - joined.Month;
        return Math.Clamp((months - 24) / 96d, 0, 1);
    }

    // Estimate output per job from a full year of production so a
    // single harvest cannot look like sustained productivity growth.
    internal static double ProductivityAdjustment(string group, ImmutableArray<EconomicPoint> history, double jobs,
        double openingOutput, double openingJobs, double investment, double skills, double supply, double stress,
        double integration = 0, double diffusionYears = 0, double manufacturingLearning = 0)
    {
        if (history.Length < 12 || jobs <= 0 || openingOutput <= 0 || openingJobs <= 0) return 0;
        // Older saves have only the current headcount. Replace the fallback
        // one month at a time as the new observations become available.
        var annual = 0d;
        var workers = 0d;
        for (var i = 1; i <= 12; i++)
        {
            var point = history[^i];
            annual += point.Real;
            workers += point.EmployedPeople > 0 ? point.EmployedPeople : jobs;
        }
        if (annual <= 0) return 0;
        var averageJobs = workers / 12;
        var perJob = annual * 1e6 / averageJobs;
        var relative = (annual / averageJobs) / (12 * openingOutput / openingJobs);
        var mature = Math.Clamp((perJob - 4500) / 16000, 0, 1);
        var equipment = Math.Clamp((investment - .08) / .16, 0, 1);
        var adoption = equipment * supply * skills * Math.Clamp(1 - stress, 0, 1);
        // A shared market lets firms adopt suppliers' processes. This is a
        // return on working equipment, not another payment from regional funds.
        var access = integration * Math.Clamp((22500 - perJob) / 10000, 0, 1);
        var convergence = .036 * access * Math.Clamp((2 - relative) / .55, 0, 1);
        // Even a return to the original output per job can leave a gap
        // as equipment improves. The extra scope for adoption is finite.
        var benchmark = 1 + .01 * Math.Clamp(diffusionYears, 0, 20) * (1 - mature);
        var recovery = Math.Clamp((1.08 - relative / benchmark) / .28, 0, 1);
        var saturation = Math.Clamp((relative - 1.1) / .58, 0, 1);
        var frontier = Math.Clamp((investment - .24) / .12, 0, 1);
        var replacement = group is "mixed" or "resources" ? .038 : .015;
        var diffusion = group is "industrializing" or "islands" ? .008 * (1 - mature) : 0;
        var loss = replacement * saturation * mature * (1 - .65 * frontier);
        // Keep the original operation order when replaying the baseline.
        if (manufacturingLearning == 0)
            return (.026 * recovery + diffusion + convergence) * adoption - loss;
        diffusion *= adoption;
        // In low-capital manufacturing, process improvements can spread
        // through subcontracting before full mechanisation. Slow down as
        // output per job converges, or inputs and finance become scarce.
        if (group == "industrializing")
        {
            var gap = Math.Clamp((2000 - perJob) / 1200, 0, 1);
            var learning = Math.Sqrt(equipment) * skills * supply * Math.Clamp(1 - stress, 0, 1);
            diffusion += manufacturingLearning * gap * Math.Clamp((2.6 - relative) / 1.2, 0, 1) * learning;
        }
        return (.026 * recovery + convergence) * adoption + diffusion - loss;
    }

    // For producers without a dedicated extraction profile, estimate the
    // value-added share from physical output. Value both quantities at the
    // same price so that dearer resources never count as additional tonnes.
    internal static (double Share, double Volume) Extraction(double output, double unitsPerDollar,
        EnergyOrigin? origin, FuelBook[]? fuels, ImmutableArray<MineralAccount> minerals)
    {
        if (output <= 0 || unitsPerDollar <= 0) return default;
        // Gross receipts include intermediate purchases. Estimate 55% as local value added.
        const double valueAdded = .55;
        double opening = 0, current = 0;
        if (origin != null && fuels != null)
        {
            var count = Math.Min(3, Math.Min(fuels.Length, origin.Extraction.Length));
            for (var i = 0; i < count; i++)
            {
                var price = PowerMarket.FuelValue(i, 1) * valueAdded;
                opening += price * origin.Extraction[i] / 12;
                current += price * fuels[i].Production;
            }
        }
        foreach (var mine in minerals)
        {
            if (mine.Deposit is not { AnnualTonnes: > 0 } deposit) continue;
            var price = valueAdded * mine.MinePrice / 1e6;
            opening += price * deposit.AnnualTonnes / 12;
            current += price * mine.Extracted;
        }
        return opening > 0 ? (Math.Min(.85, opening * unitsPerDollar / output), current / opening) : default;
    }

    internal static double ExtractionLabourFactor(double miningShare, double volume, double labour)
    {
        if (labour <= 1) return 1;
        // Falling output is already charged in the production account. Only
        // remove the share of new hiring unsupported by additional extraction.
        var supported = Math.Max(1, volume);
        return 1 - Math.Clamp(miningShare * (1 - supported / labour), 0, .50);
    }

    internal static double ExporterProductivity(ExporterProfile profile, double openingPerWorker,
        double currentPerWorker, double investment, double skills, double inputs, double employmentGrowth)
    {
        if (openingPerWorker <= 0 || currentPerWorker <= 0) return 0;
        // Suppliers to new extractive projects can upgrade their equipment.
        // Returns depend on the initial productivity gap, delivered capital
        // and how much of the economy is outside extraction.
        var gap = Math.Clamp((6500 - openingPerWorker) / 3500, 0, 1);
        var room = Math.Clamp((3 - currentPerWorker / openingPerWorker) / 1.5, 0, 1);
        var capital = Math.Clamp((investment - .10) / .12, 0, 1);
        var suppliers = .075 * gap * room * (1 - profile.MiningShare) * capital * skills * inputs;
        // Hiring in local services cannot multiply output from a fixed
        // stock of wells. Real extraction already enters regional output.
        var exposure = profile.MiningShare * Math.Clamp(profile.ContractShare / .55, 0, 1);
        var mature = Math.Clamp((currentPerWorker / openingPerWorker - .55) / .45, 0, 1);
        var dilution = exposure * mature * Math.Clamp(employmentGrowth, 0, .05);
        return suppliers - dilution;
    }

    internal static double Diffusion(double realIncome, double investment, double skills, double power,
        double inputs, double isolation, double supplierStress)
    {
        // Annual real output per resident in opening USD. The return is bounded
        // even at subsistence income and vanishes without investment or usable inputs.
        var gap = Math.Clamp(Math.Log(6000 / Math.Max(1, realIncome)) / Math.Log(10), 0, 1);
        var equipment = Math.Clamp((investment - .065) / .125, 0, 1);
        var access = Math.Clamp(1 - .8 * isolation - .6 * supplierStress, 0, 1);
        var capacity = Math.Clamp(equipment * power * inputs * access, 0, 1);
        return capacity * (.006 * skills + .029 * gap * (.55 + .45 * skills));
    }

    internal static double InvestmentCatchUp(OpeningDemandCalibration demand, double technology,
        double investment, double naturalGrowth)
    {
        // Only investment left after replacement and equipping a growing population
        // can deepen capital per resident. Approximate the capital/output ratio by 3.
        var surplus = investment - .12 - 3 * Math.Max(0, naturalGrowth);
        if (surplus <= 0 || technology >= 1) return 0;
        // Opening technology is the square root of relative productivity. Faster
        // initial expansion already includes most of the convergence dividend.
        var gap = Math.Clamp((1 - technology * technology) / .55, 0, 1);
        // The opening demand cycle already releases part of the unutilised
        // capacity. Use the same effective pace for momentum and headroom.
        var pace = demand.PotentialGrowth + .5 * demand.OpeningCycle;
        var room = Math.Clamp((.06 - pace) / .025, 0, 1);
        var momentum = Math.Clamp(pace / .02, 0, 1);
        // Basic mechanisation has higher returns where output per worker
        // is still very low. Only delivered capital above replacement and
        // population needs qualifies, subject to the same adoption limits.
        var mechanisation = .009 * Math.Clamp((.60 - technology) / .20, 0, 1);
        return (.022 + mechanisation) * gap * room * momentum * Math.Clamp(surplus / .09, 0, 1);
    }

    // Where there is no separate sector calibration of overlap, the
    // opening GDP trend already includes some of the gains from upgrading
    // equipment and processes. Compare output per worker in the same month
    // a year apart. Hiring alone must never trigger this deduction.
    internal static double OpeningOverlap(string group, ImmutableArray<EconomicPoint> history,
        double currentOutput, double employed, double trend)
    {
        if (group is not ("mixed" or "agrarian") || history.Length < 12 || employed <= 0 ||
            history[^12] is not { EmployedPeople: > 0, Real: > 0 } previous) return 0;
        // A smaller workforce alone does not demonstrate a capacity gain.
        var gain = currentOutput / previous.Real * Math.Min(1, previous.EmployedPeople / employed) - 1;
        return Math.Min(Math.Clamp(trend, 0, .025), .48 * Math.Max(0, gain - .01));
    }

    // Existing plant may be restored with less schooling and fewer imported
    // components than a first adoption. Actual installations, workers and
    // electricity still limit restoration. No transfer or new spending here.
    internal static double Rebuild(double trend, double knowHow, double installed, double employment,
        double energy, double coverage, double training, double stress)
    {
        if (trend >= knowHow || installed <= 0) return 0;
        var crew = Math.Clamp((employment - .4) / .45, 0, 1);
        var replacement = Math.Min(.19, installed) * crew * Math.Clamp(energy, 0, 1);
        var domestic = .5 + .25 * Math.Clamp(coverage, 0, 1) + .25 * Math.Clamp(training, 0, 1);
        return (knowHow - trend) * replacement * domestic * (1 - Math.Clamp(stress, 0, 1)) / 12;
    }

    internal static double CapacityRecovery(ImmutableArray<EconomicPoint> history, double current, double opening,
        double employment, double energy, double coverage, double investment)
    {
        if (opening <= 0 || history.Length < 12 || history[^12].Real <= 0) return 0;
        var total = current;
        for (var k = 1; k <= 11; k++) total += history[^k].Real;
        var output = total / 12;
        if (output <= 0) return 0;
        // A structurally smaller basket does not imply unused capacity.
        // Match the same calendar month and retire the impulse as output recovers.
        var contraction = Math.Max(0, 1 - current / history[^12].Real);
        var slack = Math.Clamp(Math.Min(.94 - output / opening, contraction), 0, .2);
        return .25 * slack * Math.Clamp(employment * energy * coverage, 0, 1) *
            Math.Clamp(investment / .10, 0, 1);
    }

    public static (double Coverage, double Reserve) Supply(double reserve, double ordered, double delivered)
    {
        if (ordered <= 0) return (1, reserve);
        var deficit = Math.Clamp(1 - delivered / ordered, 0, 1);
        var used = Math.Min(reserve, deficit);
        var surplus = Math.Clamp(delivered / ordered - 1, 0, 0.1);
        return (1 - deficit + used, Math.Min(0.5, reserve - used + surplus));
    }

    public static AgeStructure Age(AgeStructure? old, long population, long births, long deaths, long migration,
        double birthRate, double seniorShare)
    {
        // Rebase the prior shares for boundary changes. Most voluntary moves are made by working-age people.
        var start = Math.Max(1L, population - births + deaths - migration);
        var young = old?.InitialChildShare ?? Math.Clamp(birthRate * 14, 0.13, 0.45);
        var retired = old?.InitialSeniorShare ?? Math.Clamp(seniorShare, 0.025, 0.23);
        var scale = old is null ? 1 : (double)start / Math.Max(1, old.Children + old.WorkingAge + old.Seniors);
        var children = old is null ? start * young : old.Children * scale + old.ChildRemainder;
        var seniors = old is null ? start * retired : old.Seniors * scale + old.SeniorRemainder;
        var working = Math.Max(0, start - children - seniors);
        var mortalityWeight = Math.Max(1, children * 0.35 + working + seniors * 14);
        var nextChildren = Math.Clamp(children + births - children / 180 - deaths * children * 0.35 / mortalityWeight
            + migration * 0.18, 0, population);
        var nextSeniors = Math.Clamp(seniors + working / 600 - deaths * seniors * 14 / mortalityWeight
            + migration * 0.04, 0, population - nextChildren);
        var c = (long)nextChildren;
        var s = (long)nextSeniors;
        return new(c, population - c - s, s, 1 - young - retired, retired, young, nextChildren - c, nextSeniors - s);
    }

    public static CabinetPolicy Review(CountryDefinition country, CountryState government, CountryObservation data,
        double investment, double education, bool stressed, double? annualDebtRatio = null)
    {
        var date = data.Published;
        var previous = government.Development?.Policy;
        CabinetPolicy Plan(string priority, string reason, double services = 1, double transfers = 1, double research = 1) =>
            new(priority, reason, date, government.GovernmentTerm, services, transfers, research);
        if (government.Institutions is { HasState: false } or { UsesMoney: false } || government.Assembly?.Caretaker == true)
            return Plan("Continuity", "No mandate for a discretionary spending change.");
        var overdue = government.Budget?.PaymentArrears > 0;
        if (previous is not null && previous.Term == government.GovernmentTerm && previous.Priority != "Continuity" &&
            (date.Month - 1) % 3 != 0 && !overdue && !stressed) return previous;
        var market = (PartyPlatform.ForGovernment(country, government, date)?.EconomicFreedom ??
            government.Institutions?.Practice.Axes.MarketCoordination ?? 50) / 100;
        var redistribution = (government.Institutions?.Practice.Axes.Redistribution ?? 50) / 100;
        var debt = annualDebtRatio ?? data.DebtUsd / Math.Max(0.001, data.NominalOutputUsd * 12);
        var options = new (double Score, CabinetPolicy Plan)[]
        {
            (overdue ? 5 : debt + market * 0.3, Plan("Debt stabilization", "Debt service and unpaid bills constrain spending.", 0.96, 0.94)),
            ((stressed ? 2 : 0) + (1 - data.Employment) * 3 + redistribution * 0.5 + (100 - data.Support) / 200,
                Plan("Household relief", "Low employment or household pressure favors transfers.", 0.99, 1.12)),
            ((1 - education) * 2 + redistribution * 0.4, Plan("Public services", "Access to education lags behind demand.", 1.025, 0.96)),
            (market + Math.Max(0, 0.23 - investment), Plan("Innovation", "The cabinet prioritizes research within the investment budget.", 1, 1, 1.18))
        };
        var chosen = options.MaxBy(item => item.Score).Plan;
        return previous?.Priority == chosen.Priority && previous.Term == government.GovernmentTerm ? previous : chosen;
    }

    public static (double Progress, ImmutableArray<TechnologyMilestone> Achieved) Innovate(Development? old,
        double research, double education, double energy, double investment, double peerLead, DateOnly date,
        double industryShare = .2, double regionalUptake = 1, double importDependence = 0,
        ImmutableArray<TechnologyMilestone> peer = default)
    {
        var achieved = old?.Milestones ?? [];
        var cost = NextMilestoneCost(achieved.Length);
        if (cost == 0) return (0, achieved);
        var progress = (old?.Innovation ?? 0) + Math.Sqrt(Math.Clamp(research, 0, 0.10) / 0.02) *
            education * energy * Math.Clamp(investment / 0.2, 0, 1.25) * (1 + Math.Min(0.5, peerLead * 0.1)) / 12;
        // A majority of residents must have local access to current technology.
        if (progress < cost || regionalUptake < .5 || research <= 0)
            return (Math.Min(cost, progress), achieved);
        bool Has(string? name) => name == null || achieved.Any(m => m.Name == name);
        var best = double.NegativeInfinity;
        string? selected = null;
        foreach (var (name, sector, first, second) in Milestones)
        {
            if (Has(name) || !Has(first) || !Has(second)) continue;
            var score = sector switch
            {
                Branch.Digital => .55 - industryShare + .2 * education,
                Branch.Industry => industryShare + .45 * investment,
                _ => .12 + .45 * importDependence + .35 * (1 - energy)
            };
            if (!peer.IsDefaultOrEmpty && peer.Any(m => m.Name == name)) score += .08;
            if (score <= best) continue;
            (best, selected) = (score, name);
        }
        return selected is null ? (progress, achieved) : (progress - cost, achieved.Add(new(selected, date)));
    }

    public static SocialPressure? Escalate(CountryState country, CountryObservation data, string? trigger,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var old = country.Development;
        var prior = old?.Pressure;
        var jump = old is null ? 0 : data.PriceIndex / Math.Max(0.000001, old.Observation.PriceIndex) - 1;
        var stress = Math.Max(data.Shortfall * 4, Math.Max((1 - data.EnergyCoverage) * 0.35, jump));
        var relief = old?.Policy.Priority == "Household relief";
        var threshold = relief ? 0.065 : 0.04;
        var date = data.Published;
        if (stress < threshold && prior is null) return null;
        var months = (prior?.Months ?? 0) + 1;
        var severity = Math.Clamp((prior?.Severity ?? 0) * (relief ? 0.5 : 0.78) + Math.Min(stress, 0.35), 0, 1);
        var overt = severity * (1 - .86 * (country.CivicAccess?.Fear ?? 0));
        var latent = country.CivicAccess?.Grievance ?? 0;
        var stage = stress < threshold && severity < 0.05 ? "Recovery" :
            months >= 4 && (overt >= 0.48 || latent > .67) && country.GovernmentSupport < 45 ? "Confidence crisis" :
            months >= 2 && overt >= 0.18 ? "Public protests" : "Cost pressure";
        if (prior?.Stage == stage) return prior with { Months = months, Severity = severity };
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/living-costs/{country.Id}");
        var reason = FormattableString.Invariant($"Food shortfall {data.Shortfall:P1}, industrial energy coverage {data.EnergyCoverage:P1}, monthly price change {jump:+0.0%;-0.0%;0%}.");
        events.Add(new(id, "living_costs_" + stage.ToLowerInvariant().Replace(' ', '_'), date, country.Id,
            null, stage, reason, prior?.CauseId ?? trigger));
        return stage == "Recovery" ? null : new(stage, id, months, severity);
    }
}
