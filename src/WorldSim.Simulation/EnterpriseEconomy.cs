using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EnterpriseEconomy
{
    // Allocate each parent industry's value added once. Output taxes and public
    // administration stay in the national accounts outside the business sector.
    internal static readonly string[] Names = ["Agriculture", "Energy", "Mining", "Metals", "Chemicals", "Machinery",
        "Vehicles", "Electronics", "Construction", "Transport", "Finance", "Tourism", "IT and communications", "Other services", "Textiles"];

    public static ImmutableArray<IndustryBranch> Branches(CountryState country, double agriculture, double energy,
        double industry, double services, double tourism, double jobs, double payroll, double capital, double inventory,
        double investment, CommodityExchange commodities, double foreignInvestment, double transitValueAdded = 0,
        NationalIndustry? survey = null, RuralProfile? rural = null, double workedHours = 0, double deflator = 1, CalibrationParameters? parameters = null)
    {
        var practice = country.Institutions?.Practice;
        var freedom = (practice?.Axes.Economic.BusinessEntry ?? 60) / 100;
        var learning = country.Development!.Education;
        var investmentShare = country.Development.InvestmentShare;
        var skill = .35 + learning;
        var minerals = commodities.MaterialCost;
        var previous = country.EconomyReport;
        var energyIntensity = Math.Clamp(energy / Math.Max(.001, industry + services), 0, .45);
        double[] weights = [1, 1, .07 + energyIntensity, .115, .12, .17 * skill, .12 * skill, .15 * skill,
            .13 + .5 * investmentShare, .16 + .2 * investmentShare, .12 * skill,
            Math.Clamp(tourism / Math.Max(.001, services), 0, .8), .13 * skill, .56, .055 / skill];
        double[] costs = [1, 1, 1, 1.4, 1.3, 1.1, 1.15, .95, .88, 1.2, .4, .75, .48, .7, .82];
        var exposure = Exposure.For(country.Id);
        var cycle = country.Society?.Civic?.TechCycle ?? 0;
        weights[12] *= (1 + Math.Min(1, 10 * (exposure.Digital ?? 0))) * (1 + .4 * cycle);
        weights[7] *= (1 + (exposure.Electronics ?? 0)) * (1 + .55 * cycle);
        if (survey == null && exposure.Manufacturing is { } manufacturing)
            weights[8] *= Math.Clamp(1.7 - 4 * manufacturing, .35, 1.8);
        var network = country.Progress?.Review?.Network;
        var positions = network?.Sectors.Length == Names.Length ? network.Sectors : [];
        var demand = new double[Names.Length];
        // A supply chain can outlive a boom, but cannot be inferred
        // from nationality. Preserve the observed mix when a survey exists.
        if (previous?.Industries is { Length: > 0 } incumbents)
        {
            var baseShare = Math.Max(.001, incumbents.Sum(b => b.ValueAdded));
            for (int i = 2; i < Math.Min(Names.Length, incumbents.Length); i++)
            {
                var b = incumbents[i];
                if (b.Name != Names[i]) continue;
                var depth = Math.Clamp(5 * b.ValueAdded / baseShare + .3 * b.Concentration, 0, 1);
                weights[i] *= 1 + .08 * depth;
            }
        }
        // The observed part replaces the opening estimates. Retain the model
        // mix for unclassified manufacturing and let current conditions move it.
        var valueWeights = survey?.Value.Allocate(Names, weights);
        var payrollWeights = survey?.Payroll.Allocate(Names, weights);
        var jobWeights = survey?.Employment?.Allocate(Names, weights);
        var investmentWeights = survey?.Investment?.Allocate(Names, weights);
        for (var i = 0; i < Names.Length; i++)
        {
            var sector = country.Progress?.Chains.FirstOrDefault(b => b.Sector == Names[i]);
            var capacity = sector?.Capacity ?? 1;
            if (valueWeights != null && IndustryWeights.Industrial(i)) weights[i] = valueWeights[i];
            weights[i] *= capacity;
            var inputs = i switch
            {
                2 or 3 => commodities.Markets[3].Price,
                4 or 9 => commodities.Markets[0].Price,
                5 or 7 => commodities.Markets[4].Price,
                8 => commodities.Markets[5].Price,
                6 => minerals,
                _ => 1
            };
            var signal = i switch
            {
                5 or 8 => investmentShare - .2,
                6 or 7 => country.Development.InputCoverage - 1,
                9 => transitValueAdded / Math.Max(.001, services),
                10 => country.Banking?.CapitalConstrained == true ? -.25 : 0,
                11 => weights[11] - .05,
                12 => .02 * country.Development.Milestones.Length,
                _ => 0
            };
            if (country.Society?.Civic is { } market)
            {
                var exports = Math.Max(.001, country.Development.Observation.NominalOutputUsd);
                signal += i switch
                {
                    7 => .45 * market.TechCycle * (exposure.Electronics ?? .04),
                    12 => .24 * market.TechCycle + Math.Min(.15, market.DigitalExportsUsd / exports),
                    11 => -.55 * market.ReputationLoss,
                    _ => 0
                };
            }
            // Domestic substitutes gain demand where foreign competitors face a duty.
            if (previous?.Customs != null && i is 3 or 5 or 6 or 7)
            {
                double imports = 0, burden = 0;
                foreach (var contract in previous.Suppliers)
                {
                    if (contract.Duties is not { } rates) continue;
                    imports += contract.DeliveredUsd;
                    burden += contract.DeliveredUsd * (i switch
                    {
                        3 => rates.Metals,
                        5 => rates.Machinery,
                        6 => rates.Vehicles,
                        _ => rates.Electronics
                    });
                }
                signal += Math.Min(.18, .45 * burden / Math.Max(.001, imports));
            }
            if (country.Progress?.Review?.Industries is { } capitalPlan && i < capitalPlan.Length && capitalPlan[i].Sector == Names[i])
            {
                weights[i] *= 1 + capitalPlan[i].Efficiency;
                signal += .15 * capitalPlan[i].Transfer;
            }
            if (country.Progress?.Course?.Sectors is { } phases && i < phases.Length && phases[i].Sector == Names[i])
            {
                var phase = phases[i];
                weights[i] *= 1 + .055 * (phase.Advantage - 1) + .18 * phase.Expansion;
                signal += .32 * phase.Orders - .14 * phase.Expansion;
            }
            if (!positions.IsDefaultOrEmpty && positions[i].Sector == Names[i])
            {
                var plant = positions[i];
                weights[i] *= 1 + network!.Adjustment * .025 * (plant.Potential - 1);
                signal -= .04 * (1 - plant.InputCoverage) * network.Adjustment;
            }
            if (previous?.Links is { } supply)
            {
                var producer = supply.Producers[i];
                weights[i] *= Math.Clamp(1 + .1 * (producer.Efficiency - 1) - .08 * producer.Risk
                    - producer.Priority + .03 * supply.Integration * producer.ImportShare, .65, 1.15);
                signal += .08 * producer.Substitution - .07 * producer.Risk;
            }
            if (i == 0 && country.Primary is { } farms)
            {
                var workers = previous?.Industries.FirstOrDefault(b => b.Name == "Agriculture")?.Workers ?? 0;
                signal -= .08 * farms.Protests + .12 * Math.Min(1, farms.FarmJobsLost / Math.Max(1, workers));
            }
            demand[i] = capacity * Math.Clamp((previous?.DemandFactor ?? 1) + signal - .25 * (inputs - 1), .5, 1.5);
            if (previous is not null && i < previous.Industries.Length)
            {
                var old = previous.Industries[i];
                var firms = old.Small + old.Medium + old.Large;
                if (country.PublicAffairs?.Production is { } system)
                {
                    var branch = system.Sectors[i];
                    // Ration scarce inputs inside each existing envelope. Failure
                    // to report a shortfall reduces next month's corrective allocation.
                    var shortage = Math.Clamp((branch.Quota - branch.Reported) / Math.Max(.001, branch.Quota), -.4, .4);
                    var protectedIndustry = country.PublicAffairs.EconomicPolicy?.Priority == "essentials" && i is 0 or 1 or 9;
                    var allocation = system.Planning * system.Quality * (.28 * shortage + (protectedIndustry ? .12 : 0));
                    weights[i] *= 1 + allocation - .04 * system.Diversion * branch.Equity.Public;
                }
                weights[i] *= Math.Clamp(1 + .25 * (demand[i] - 1) + .1 * (old.Opened - old.Closed) / Math.Max(1d, firms)
                    - .04 * old.Concentration, .7, 1.3);
            }
        }
        var exporter = ExporterProfile.For(country.Id);
        if (exporter != null && valueWeights == null)
        {
            // Mining is a share of existing industrial value added. Capital-intensive
            // extraction requires fewer jobs per dollar than manufacturing.
            var other = weights[3..9].Sum() + weights[14];
            weights[2] = other * exporter.MiningShare / (1 - exporter.MiningShare);
            costs[2] *= 4;
        }
        var industrial = weights[2..9].Sum();
        industrial += weights[14];
        var service = weights[9..14].Sum();
        var value = weights.Select((w, i) => i switch
        {
            0 => agriculture,
            1 => energy,
            < 9 or 14 => industry * w / industrial,
            // Transit is an observed component of the service envelope. Split
            // only the remaining value using the general industry weights.
            _ => (services - transitValueAdded) * w / service + (i == 9 ? transitValueAdded : 0)
        }).ToArray();
        var labor = value.Select((v, i) => Math.Max(0, v) / costs[i]).ToArray();
        var positive = Math.Max(1e-8, value.Sum(v => Math.Max(0, v)));
        double[]? wageShares = null, investmentShares = null;
        if (valueWeights != null)
        {
            var activity = new double[Names.Length];
            for (var i = 0; i < activity.Length; i++)
                if (valueWeights[i] > 0) activity[i] = weights[i] / valueWeights[i];
            var shares = value.Select(v => Math.Max(0, v) / positive).ToArray();
            wageShares = NationalIndustry.Redistribute(shares, payrollWeights!, activity);
            if (jobWeights != null) labor = NationalIndustry.Redistribute(labor, jobWeights, activity);
            if (investmentWeights != null) investmentShares = NationalIndustry.Redistribute(shares, investmentWeights, activity);
        }
        // The industrial survey splits jobs within industry only. Scale all
        // three ILO groups independently, preserving the surveyed mix inside each.
        if (rural is { Farm: { } farm, Industry: { } factories, Services: { } serviceJobs })
        {
            double[] targets = [farm, factories, serviceJobs];
            static int Group(int i) => i == 0 ? 0 : i < 9 || i == 14 ? 1 : 2;
            double[] basis = new double[3];
            for (int i = 0; i < labor.Length; i++) basis[Group(i)] += labor[i];
            var prior = previous?.Industries;
            if (prior is { Length: 15 } past && past.Sum(x => x.Workers) > 0)
            {
                var total = past.Sum(x => x.Workers);
                var actual = new double[3];
                for (int i = 0; i < past.Length; i++)
                    actual[Group(i)] += past[i].Workers / total *
                        (1 + .012 * Math.Clamp(past[i].Demand / Math.Max(.001, past[i].ValueAdded) - 1, -.4, .4));
                for (int i = 0; i < targets.Length; i++) targets[i] = .98 * actual[i] + .02 * targets[i];
                if (EconomicHistory.Emerging(country.Id) is { } development)
                {
                    // New jobs pull labour out of agriculture. Keep the sum of all three shares fixed.
                    var hiring = Math.Clamp(2 * investmentShare + learning - (previous?.Funding?.Stress ?? 0), 0, 1.25);
                    var moved = Math.Min(.012 * targets[0], development.FarmExit * hiring);
                    var factoryShare = Math.Clamp(.55 + investmentShare - .55 * learning, .2, .8);
                    targets[0] -= moved;
                    targets[1] += factoryShare * moved;
                    targets[2] += (1 - factoryShare) * moved;
                }
            }
            for (int i = 0; i < labor.Length; i++)
                labor[i] = basis[Group(i)] > 0 ? labor[i] / basis[Group(i)] * targets[Group(i)] : 0;
        }
        // Survey weights already incorporate the opening energy supply.
        // Reallocate payroll jobs only after a shortfall has been observed.
        if (previous != null && country.Development.Observation.EnergyCoverage < 1)
        {
            var gap = 1 - country.Development.Observation.EnergyCoverage;
            for (int i = 2; i < 9; i++) labor[i] *= 1 - (i is 2 or 3 or 4 ? .64 : .34) * gap;
        }
        // Reallocate existing jobs before normalizing so every worker is counted once.
        if (!positions.IsDefaultOrEmpty)
            for (int i = 0; i < labor.Length; i++)
                if (positions[i].Sector == Names[i]) labor[i] *= 1 + positions[i].Hiring;
        var totalLabor = Math.Max(1e-8, labor.Sum());
        var assets = parameters == null ? null : SectorNetwork.Capital(previous?.Industries ?? [],
            Math.Max(0, capital), value.Select(v => Math.Max(0, v) / positive).ToArray(),
            investmentShares, parameters.CapitalWear);
        // Apportion actual hours once across branches, including informal work.
        // Shift hours, not headcounts, when orders change.
        var intensity = new double[Names.Length];
        var totalHoursWeight = 0d;
        for (var i = 0; i < Names.Length; i++)
        {
            intensity[i] = labor[i] * Math.Clamp(demand[i], .65, 1.15);
            totalHoursWeight += intensity[i];
        }
        var result = ImmutableArray.CreateBuilder<IndustryBranch>();
        for (var i = 0; i < Names.Length; i++)
        {
            var old = previous != null && previous.Industries.Length > i ? previous.Industries[i] : null;
            var share = Math.Max(0, value[i]) / positive;
            var workers = jobs * labor[i] / totalLabor;
            var hours = totalHoursWeight > 0 ? workedHours * (intensity[i] / totalHoursWeight) : 0;
            var wages = payroll * (wageShares?[i] ?? share);
            var order = country.PublicAffairs?.Production;
            var equity = order?.Sectors[i];
            var ownership = equity?.Equity ?? (i < 9 || i == 14 ? practice?.Ownership.Industry : practice?.Ownership.Services);
            var owned = ownership is null ? .18 : ownership.Public / Math.Max(.001, ownership.Total);
            var plantCapital = assets?[i] ?? share * capital;
            var profit = value[i] - wages - plantCapital * (.005 + (country.Banking?.NewLoanRate ?? 0) / 120);
            var stress = Math.Clamp((1 - demand[i]) + (profit < 0 ? .15 : 0) +
                (country.Banking?.LiquidityConstrained == true ? .2 : 0), 0, 1);
            if (profit < 0 && !positions.IsDefaultOrEmpty && positions[i].Sector == Names[i])
                stress = Math.Max(0, stress - .15 * Math.Min(1, positions[i].Cash * deflator / -profit));
            var plant = previous?.Links?.Producers[i];
            stress = Math.Clamp(stress + .31 * (plant?.Risk ?? 0), 0, 1);
            if (equity != null)
            {
                var protectedShare = equity.Rescue / Math.Max(.001, Math.Max(0, -profit));
                stress = Math.Clamp(stress * (1 - .75 * owned * Math.Min(1, protectedShare)) +
                    .025 * owned * (1 - order!.Quality) - .01 * equity.Joint * order.Quality, 0, 1);
            }
            var target = workers / (12 + 30 * owned + 9 * costs[i]);
            var count = old is null ? (long)Math.Round(target) : old.Small + old.Medium + old.Large;
            if (country.Progress?.Review?.Affairs?.Production is { } pipeline)
            {
                var exposed = i is >= 2 and <= 8 ? .12 : .035;
                stress = Math.Clamp(stress + exposed * pipeline.Disruption + .06 * pipeline.Defaults
                    - .04 * pipeline.Reorganization, 0, 1);
            }
            var entry = (.002 + freedom * .004 + Math.Min(.012, foreignInvestment / positive)) *
                (1 - .65 * owned * (order?.Planning ?? 0) + .04 * (order?.Innovation ?? 0));
            if (i is 7 or 12 && previous != null)
            {
                var invested = previous.Industries.Sum(b => b.Investment);
                var venture = country.Society?.Civic?.VentureCapital ?? 0;
                entry += Math.Min(.012, .4 * venture / Math.Max(.001, invested));
            }
            // Keep fractional flows separate from whole businesses. A missing formal
            // producer is independent production until a complete entry accumulates.
            if (plant != null)
            {
                var persistentLoss = Math.Clamp(plant.Loss / Math.Max(.001, plant.Installed), 0, 1);
                stress = Math.Clamp(stress + .09 * persistentLoss, 0, 1);
                entry *= Math.Clamp(1 - .45 * plant.Scarring - .12 * (old?.Concentration ?? 0)
                    + .08 * (previous?.Links?.Cycle?.ForeignCapital ?? 0), .35, 1.1);
            }
            var entries = (old?.EntryRemainder ?? 0) + (Math.Max(0, target - count) * .06 + target * entry) * (1 - stress);
            var exits = Math.Min(count, EconomicLinksModel.Acquisitions(old, plant) + (old?.ExitRemainder ?? 0) + Math.Max(0, count - target) * .06 +
                count * (.003 + stress * .035 + .015 * Math.Max(0, (old?.Concentration ?? 0) - .55)));
            var opened = (long)Math.Floor(entries);
            var closed = (long)Math.Floor(exits);
            count += opened - closed;
            var consolidated = (double)EconomicLinksModel.Acquisitions(old, plant) / Math.Max(1, count);
            var large = (long)Math.Round(count * (.006 + owned * .04 + .2 * consolidated));
            var medium = (long)Math.Round(count * (.065 + owned * .08));
            if (old != null && plant != null)
            {
                var scale = Math.Clamp(plant.LargeEfficiency - plant.SmallEfficiency, -.5, .5);
                large = Math.Clamp((long)Math.Round(.75 * old.Large + .25 * large * (1 + scale)), 0, count);
                medium = Math.Clamp((long)Math.Round(.8 * old.Medium + .2 * medium), 0, count - large);
            }
            var concentration = count == 0 ? 0 : Math.Min(1, .15 + owned * .45 + 5 * consolidated + 1 / Math.Sqrt(count));
            if (country.PublicAffairs?.EconomicPolicy?.Antitrust == true)
                concentration *= 1 - .22 * (order?.Quality ?? 0) * (1 - owned);
            result.Add(new(Names[i], value[i], wages, workers, plantCapital, i is >= 2 and <= 8 or 14 ? inventory * weights[i] / industrial : 0,
                Math.Max(0, value[i]) * demand[i], workers > 0 ? value[i] / workers : 0, profit, owned, concentration,
                count - medium - large, medium, large, opened, closed, investment * (investmentShares?[i] ?? share),
                entries - opened, exits - closed)
            {
                WorkedHours = hours,
                RealValuePerHour = hours > 0 && deflator > 0 ? value[i] * 1e6 / deflator / hours : 0
            });
        }
        return result.ToImmutable();
    }

    // A jobs programme earmarks part of the economic development chapter.
    // Only the share paid this month can finance courses. Existing training
    // and vacancies are counted first. The target itself creates no jobs.
    internal static double ProgrammeTraining(CountryState country, GovernmentGoal? jobs,
        double workforce, double jobseekers, double vacancies)
    {
        if (jobs is not { Metric: "jobs", Status: "open", Allocation.Amount: > 0 } ||
            country.PublicAccounts is not { Law: var law, Months: [.., var period] } ||
            jobs.Started < law.Start || jobs.Started > period.Last || jobs.Deadline <= period.First ||
            law.Status == "Shutdown" || workforce < 1 || jobseekers <= 0 || vacancies <= 0 ||
            period.NominalOutput <= 0) return 0;
        var ceiling = law.Current.Amount(BudgetChapter.Economy);
        if (ceiling <= 0) return 0;
        var due = period.Charges.Amount(BudgetChapter.Economy);
        var paid = Math.Max(0, due - (period.Overdue?[(int)BudgetChapter.Economy] ?? 0));
        var spent = Math.Min(jobs.Allocation.Amount / 12, paid * Math.Min(1, jobs.Allocation.Amount / ceiling));
        // Course and income support cost roughly 1.5 months of output per worker.
        // Monthly enrolment is limited by the education system and employers.
        var places = Math.Min(.04 * jobseekers, Math.Min(.25 * vacancies, spent * workforce / (1.5 * period.NominalOutput)));
        return places * (.25 + .75 * (country.Development?.Education ?? 0));
    }

    public static LabourMarket Labour(CountryState country, double workforce, double localShortages, double localSurplus,
        double tech, int regions, GovernmentGoal? jobs = null)
    {
        var d = country.Development!;
        var old = country.EconomyReport?.Labour;
        var unemployed = Math.Max(0, workforce * (1 - d.Observation.Employment));
        var need = Math.Clamp(.22 + .13 * tech + .02 * d.Milestones.Length, .2, .8);
        var skilled = old?.SkilledShare ?? .14 + .42 * d.Education;
        var migration = country.Progress?.SkillBalance ?? d.Observation.NetMigration * .78 * Math.Clamp(skilled + .1, 0, 1);
        var flex = EconomicHistory.Northern(country.Id) ?
            Math.Clamp(d.Education * (1 - (country.EconomyReport?.Funding?.Stress ?? 0)), 0, 1) : 0;
        var retrained = Math.Min(unemployed * .04, Math.Max(0, need - skilled) * workforce * .025) * d.Education
            * (country.PlayerEffect?.Retraining ?? 1);
        retrained = Math.Min(unemployed, retrained + flex * Math.Min(unemployed * .025,
            .18 * (old?.Vacancies ?? 0)) * (country.PlayerEffect?.Retraining ?? 1));
        var training = ProgrammeTraining(country, jobs, workforce, unemployed - retrained, old?.Vacancies ?? 0);
        retrained += training;
        skilled = Math.Clamp(skilled + (retrained + migration - skilled * d.Observation.NetMigration * .78) /
            Math.Max(1, workforce) + (.16 + .5 * d.Education - skilled) * .004, .05, .95);
        var missing = workforce * Math.Max(0, need - skilled);
        // Vacancies are a demand impulse. Half of the outstanding change is
        // still advertised next month. Employers' actual hiring is capacity-limited.
        var hiring = .5 * (old?.HiringAdjustment ?? 0);
        if (Math.Abs(hiring) < 1e-10) hiring = 0;
        var vacancies = Math.Clamp(localShortages + .1 * missing + workforce * hiring, 0, workforce);
        var commuters = regions > 1 ? Math.Min(localShortages, localSurplus) * .55 : 0;
        if (EconomicHistory.OpenMarket(country.Id) && regions > 1)
        {
            var reach = Math.Clamp(.59 + .25 * d.Education - .3 * (country.EconomyReport?.Funding?.Stress ?? 0), .3, .9);
            commuters = Math.Min(localShortages, localSurplus) * reach;
            hiring += Math.Min(unemployed, Math.Min(vacancies, .4 * commuters + .6 * retrained)) / Math.Max(1, workforce);
        }
        var automation = Math.Max(0, tech - 1) * workforce * .0003;
        var longTerm = Math.Min(unemployed, (old?.LongTerm ?? .25 * unemployed) * (.93 - .07 * flex) + unemployed * .023);
        var ages = country.PublicAccounts?.Law.Retirement is { } rule
            ? RetirementRules.Ages(rule, d.Observation.Published.AddMonths(-1))
            : (Men: old?.RetirementMen ?? old?.RetirementAge ?? 65,
                Women: old?.RetirementWomen ?? old?.RetirementAge ?? 65);
        var rate = unemployed / Math.Max(1, workforce);
        var youth = Math.Min(1, 1.75 * rate);
        double discouraged = 0, mismatch = 0;
        if (SouthernAfrica.Labour(country.Id) is { } anchor)
        {
            var young = d.Ages.Children / (double)Math.Max(1, d.Ages.WorkingAge);
            var entrants = Math.Clamp(young / 15, 0, .12);
            var openings = (vacancies + retrained) / Math.Max(1, workforce);
            var skills = Math.Max(0, need - skilled);
            var friction = Math.Min(anchor.Adult * .5, .08 * (1 - d.Education) + .36 * skills + .5 * entrants);
            mismatch = Math.Min(unemployed, workforce * friction);
            longTerm = Math.Clamp(longTerm + .019 * mismatch - .22 * retrained, 0, unemployed);
            var potential = Math.Max(0, d.Ages.WorkingAge - workforce);
            discouraged = Math.Clamp(.96 * (old?.Discouraged ?? .45 * longTerm)
                + .023 * longTerm - .04 * (vacancies + retrained), 0, potential);
            var target = anchor.Youth + 1.32 * (rate - anchor.Adult)
                - .024 * (country.Progress?.FarmDisruption ?? 0) + .54 * (friction - Math.Min(.06, .5 * anchor.Adult))
                + .13 * (longTerm / Math.Max(1, unemployed) - .30) - .52 * openings;
            youth = Math.Clamp((old?.YouthRate ?? anchor.Youth) * .83 + .17 * target, 0, 1);
            hiring += Math.Clamp(.12 * openings - .014 * mismatch / Math.Max(1, workforce), -.004, .003);
        }
        return new(workforce, unemployed, vacancies, skilled, missing, retrained, longTerm,
            youth, commuters, migration, automation,
            (ages.Men + ages.Women) / 2, hiring)
        {
            ProgrammeTraining = training,
            Discouraged = discouraged,
            Mismatch = mismatch,
            RetirementMen = ages.Men == ages.Women ? null : ages.Men,
            RetirementWomen = ages.Men == ages.Women ? null : ages.Women
        };
    }

    public static LivingStandards Households(CountryState country, FinancialSystem finance, HousingMarket housing,
        LabourMarket labour, double available, double spent, double savings, double wages, double essential, bool progressive,
        LivelihoodReport? livelihoods = null, double[]? groupExpenses = null, IReadOnlyList<double>? sample = null)
    {
        var old = country.EconomyReport?.Households;
        // Less predictable work shifts earnings away from the lower quintiles.
        // The household total already reflects hours actually paid by employers.
        var unstable = livelihoods is null ? 0 : (.18 * livelihoods.InformalWorkers + .65 * livelihoods.Underemployed)
            / Math.Max(1, labour.Workforce - labour.Unemployed);
        var mobility = Math.Clamp(.003 + country.Development!.Education * .009 - labour.YouthRate * .006
            - .006 * unstable - .003 * (country.Progress?.Review?.Affairs?.Production.MobilityBarrier ?? 0), .001, .02);
        var skew = Math.Clamp(.5 + .003 * (50 - (country.Institutions?.Practice.Axes.Redistribution ?? 50))
            + .25 * labour.YouthRate - .12 * country.Development.Education + .24 * unstable, .25, .75);
        if (country.PublicAffairs?.Production is { } system)
        {
            mobility *= .7 + .45 * system.Mobility;
            skew = Math.Clamp(skew + .1 * (system.Wealth - .4) - .06 * system.Bargaining +
                .035 * (1 - system.HousingAccess) - .08 * system.Aggregate.Industry.Cooperative, .25, .75);
        }
        double[] Weights(double factor)
        {
            var w = Enumerable.Range(0, 5).Select(i => Math.Exp((i - 2) * factor)).ToArray();
            var total = w.Sum();
            return [.. w.Select(v => v / total)];
        }
        var shares = Weights(skew);
        if (sample is not null)
        {
            // Centre the distribution on the opening income shares while keeping
            // the response to employment, wages, grants and fiscal policy.
            // The survey already measures disposable income. Absolute tax and
            // benefit levels would redistribute the same income a second time.
            var change = country.EconomyReport?.AnnualWageGrowth ?? 0;
            var tilt = Math.Clamp(.18 * (skew - .46) - .04 * change, -.055, .055);
            var weights = Weights(tilt);
            var total = sample.Select((s, i) => s * weights[i]).Sum();
            shares = [.. sample.Select((s, i) => s * weights[i] / total)];
        }
        // Worker dividends are a redistribution within available income.
        // Each fifth receives the same worker portion per household.
        if (available > 0 && country.PublicAffairs?.Production is { } settled)
        {
            var pool = Math.Min(.25, settled.Sectors.Sum(b => b.LabourDividend) / available);
            for (var i = 0; i < shares.Length; i++) shares[i] += pool * (.2 - shares[i]);
        }
        var taxes = Weights(skew + (progressive ? .23 : 0));
        if (sample is not null)
        {
            taxes = [.. shares.Select((s, i) => s * (1 + (progressive ? .12 : .02) * i))];
            var totalTax = taxes.Sum();
            for (var i = 0; i < taxes.Length; i++) taxes[i] /= totalTax;
        }
        if (country.PublicAccounts?.Taxes is { ByFifth.Length: 5 } distribution && country.IncomeTaxCollected > 0)
            taxes = [.. distribution.ByFifth];
        var consumption = groupExpenses ?? Weights(skew * .58);
        var debts = Weights(skew * .62);
        var reserves = Weights(skew * 1.55);
        if (old is { Groups.Length: 5 })
        {
            // Outstanding loans age more slowly than the income distribution.
            var stock = old.Groups.Sum(g => g.Debt);
            if (stock > 0)
                for (int i = 0; i < debts.Length; i++)
                    debts[i] = .92 * old.Groups[i].Debt / stock + .08 * debts[i];
        }
        var groups = ImmutableArray.CreateBuilder<IncomeGroup>();
        var rate = country.Banking?.PortfolioRate ?? .05;
        var debt = finance.ConsumerLoans + finance.Mortgages;
        var tax = country.IncomeTaxCollected;
        var priorIncome = old?.Groups.Sum(g => g.Income) ?? 0;
        var openingSavings = Math.Max(0, savings + spent - available);
        var previousSavings = old?.Groups.Sum(g => g.Savings) ?? 0;
        var carried = old is null ? null : PopulationDynamics.SavingsChanges(old.Groups, mobility);
        // Deaths transfer the existing estate. Keep the same aggregate
        // savings, with some bequests crossing quintiles.
        if (old != null && previousSavings > 0 && carried != null)
        {
            var people = country.Development.Observation;
            var succession = Math.Clamp(people.Deaths / (double)Math.Max(1, people.Population), 0, .02);
            for (int i = 0; i < 5; i++)
                carried[i] += succession * (.2 * previousSavings - old.Groups[i].Savings)
                    * (.12 + 6 * mobility);
        }
        var cash = new double[5];
        var incomes = new double[5];
        for (var i = 0; i < 5; i++)
        {
            var net = available * shares[i];
            if (sample == null)
                net += Math.Min(tax, Math.Max(0, available) * .5) * (shares[i] - taxes[i]);
            var persistent = priorIncome > 0 ? old!.Groups[i].Income / priorIncome * available : net;
            var income = (net * .65 + persistent * .35) * (1 - mobility) + available * .2 * mobility;
            incomes[i] = income;
            var share = previousSavings > 0 ? (old!.Groups[i].Savings + carried![i]) / previousSavings : reserves[i];
            cash[i] = income + share * openingSavings;
        }
        // Debit purchases from each group's cash. Redistribute unmet orders among
        // groups that still have funds, without inventing household credit.
        var purchases = new double[5];
        var remaining = spent;
        for (var pass = 0; pass < 5 && remaining > 0; pass++)
        {
            var active = 0d;
            for (var i = 0; i < 5; i++)
                if (cash[i] > purchases[i]) active += consumption[i];
            if (active == 0)
            {
                // A late transfer can change who can settle an existing bill.
                // Use the remaining balances if all funded orders were cleared.
                consumption = [.. cash.Select((v, i) => Math.Max(0, v - purchases[i]))];
                active = consumption.Sum();
                if (active == 0) break;
            }
            for (var i = 0; i < 5; i++)
                purchases[i] = Math.Min(cash[i], purchases[i] + remaining * consumption[i] / active);
            remaining = spent - purchases.Sum();
        }
        for (var i = 0; i < 5; i++)
        {
            var coupon = country.EconomyReport?.Links?.Credit.MortgageRate ?? rate;
            var service = debts[i] * (finance.ConsumerLoans * (rate + .075)
                + finance.Mortgages * (coupon + .035)) / 12;
            var necessary = essential / 5 + housing.RentBurden * purchases[i] + service;
            var closing = Math.Max(0, cash[i] - purchases[i]);
            groups.Add(new(i + 1, incomes[i], purchases[i], closing, debts[i] * debt, tax * taxes[i],
                Math.Clamp(necessary / Math.Max(.000001, incomes[i]), 0, 1), closing / Math.Max(.000001, purchases[i]), service,
                carried?[i] ?? 0));
        }

        var gini = available <= 0 ? 0 : groups.Sum(a => groups.Sum(b => Math.Abs(a.Income - b.Income))) / (10 * available);
        var vulnerable = groups.Count(g => g.ReserveMonths < 1) * .2;
        var pressure = groups.Average(g => Math.Max(0, g.EssentialShare - .55)) + .2 * vulnerable;
        return new(groups.ToImmutable(), gini, PopulationDynamics.Poverty(incomes),
            wages * shares[2] * 5e6 / Math.Max(1, labour.Workforce - labour.Unemployed), vulnerable, mobility, pressure);
    }
}
