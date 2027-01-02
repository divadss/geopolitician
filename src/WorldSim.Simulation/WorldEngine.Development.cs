using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Workforce and pension profiles already include the opening age mix.
    internal static (long WorkforceChange, long PensionBase) PopulationBases(Development? prior, long opening, long delta, long children,
        MigrationState? migration = null, string? regionId = null)
    {
        var bases = LabourBases(prior, opening, delta, children, migration, regionId);
        return (bases.WorkforceChange, bases.PensionBase);
    }

    internal static (long WorkforceChange, long PensionBase, long ContractJobs) LabourBases(
        Development? prior, long opening, long delta, long children, MigrationState? migration, string? regionId)
    {
        if (prior is null) return (delta - children, Math.Max(0, opening + delta - children), 0);
        var age = prior.Ages;
        var population = Math.Max(1, prior.Observation.Population);
        long Reweight(long count, double initial) =>
            (long)Math.Round(Math.Max(0, opening + delta) * Math.Clamp(count / (population * initial), 0.5, 2));
        var working = Reweight(age.WorkingAge, age.InitialWorkingShare);
        var additional = 0L;
        // New work-permit holders participate more often than residents of
        // the same age at opening. Only the net stock still present counts.
        if (ExporterProfile.For(prior.Observation.CountryId) is { ContractShare: > .30 } profile && migration != null &&
            migration.Regions.FirstOrDefault(r => r.RegionId == regionId) is { } moves)
        {
            var entrants = Math.Max(0, moves.TotalArrivals - moves.TotalDepartures);
            additional = (long)Math.Round(Math.Min(.32 * working, profile.ContractShare * entrants));
            working += additional;
        }
        return (working - opening, Reweight(age.Seniors, age.InitialSeniorShare), additional);
    }

    private double Productivity(CountryState country, string region)
    {
        var d = country.Development;
        if (d == null) return 1;
        // Export orders can bring idle capacity back into use. This level effect
        // reverses as prices fall and is capped by available labour and inputs.
        var utilisation = 0d;
        if (country.EconomyReport is { ExportCycle: { } cycle } report)
        {
            var room = Math.Clamp(1 - d.Observation.Employment, 0, .12);
            var orders = 1.5 * cycle.Orders + ExportMarkets.Elasticity(country.Id) * cycle.Exposure *
                (cycle.CommodityCycle + .5 * (cycle.Competitiveness - 1));
            var sales = report.External.ExportsUsd / Math.Max(1, d.Observation.NominalOutputUsd);
            utilisation = Math.Clamp(orders * Math.Min(.19, sales), -.025, room * .45) * d.InputCoverage;
        }
        var value = (1 + utilisation) * d.Trend * (1 + 0.006 * d.Milestones.Length) * (1 - 0.035 * (1 - d.InputCoverage));
        if (country.Progress?.Review is { } review)
            value *= 1 + review.Productivity + (review.Network?.OutputEffect ?? 0) + .006 * review.Strategy.Legacy +
                .012 * NationalReviewModel.Policy(country, "Industry") + .01 * NationalReviewModel.Policy(country, "Recovery");
        if (country.Progress?.Review?.Affairs is { Production: var links } policy)
            value *= 1 + .045 * links.KnowHow - .055 * links.Reliance * links.Disruption
                - .025 * links.Defaults + .008 * links.Reorganization - .006 * policy.SwitchingCost;
        if (country.Access is not { } access) return value;
        var local = _scenario.Countries[_countryIndex[country.Id]].Access?.Zone == region
            ? 1 + .08 * access.Isolation * Math.Min(1, access.FinancialAccess * 10) : 1;
        return local * value * (1 - .14 * access.Malnutrition - .08 * access.PowerShortage) *
            (1 - .04 * access.Planning * (1 - d.InputCoverage));
    }

    private WorldState CloseDevelopment(WorldState result, int[][]? moved, HashSet<TradeContact> contacts,
        IndustrialTradeSettlement[]? supplies, ImmutableArray<CurrencyState> openingRates, MigrationProfile[]? profiles,
        List<SupplyContract>[]? contracts)
    {
        var date = result.Date;
        var countries = result.Countries.ToBuilder();
        var events = result.Events.ToBuilder();
        var changes = DisplacementLedger.PresenceChanges(result.Security, result.Migration);
        var vital = (result.Security?.VitalBalances ?? []).ToDictionary(v => v.RegionId);
        var moves = (result.Migration?.Regions ?? []).ToDictionary(v => v.RegionId);
        var security = result.Security;
        var disputed = new CooperationClimate(_scenario.Security, security, date);
        // Select a current partner from the opening snapshot. Previous trade
        // does not sustain an exchange after an embargo or a declaration of war.
        var leaders = new int[countries.Count];
        Array.Fill(leaders, -1);
        foreach (var contact in contacts)
        {
            if (disputed.Contains(BilateralDiplomacy.Key(result.Countries[contact.First].Id, result.Countries[contact.Second].Id))) continue;
            Consider(contact.First, contact.Second);
            Consider(contact.Second, contact.First);
        }

        void Consider(int buyer, int candidate)
        {
            var current = leaders[buyer];
            var partner = result.Countries[candidate];
            var count = partner.Development?.Milestones.Length ?? 0;
            var best = current < 0 ? -1 : result.Countries[current].Development?.Milestones.Length ?? 0;
            if (count > best || count == best && string.CompareOrdinal(partner.Id, result.Countries[current].Id) < 0)
                leaders[buyer] = candidate;
        }

        var recovery = security?.Defense.ToDictionary(d => d.CountryId, d => d.Service?.RecoveryBurden ?? 0);
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
        var deliveries = new Dictionary<(int Buyer, int Seller, string Goal), double>();
        void Record(int from, int to, string goal, double amount)
        {
            if (amount <= 0 || owners[from] == owners[to]) return;
            var key = (owners[to], owners[from], goal);
            deliveries[key] = deliveries.GetValueOrDefault(key) + amount;
        }
        if (result.Power is { } power)
        {
            foreach (var (buyer, book) in power.Countries)
                foreach (var deal in book.Purchases)
                {
                    if (!_countryIndex.TryGetValue(deal.Supplier, out var seller)) continue;
                    var key = (_countryIndex[buyer], seller, "Energy security");
                    deliveries[key] = deliveries.GetValueOrDefault(key) + deal.InvoiceUsd;
                }
        }
        else
        {
            for (var route = 0; route < _energyRoutes.Length; route++)
                Record(_energyRoutes[route].From, _energyRoutes[route].To, "Energy security", result.EnergyFlows[route]);
        }
        foreach (var flow in result.FoodMarket?.Flows ?? [])
            Record(_regionIndex[flow.FromRegionId], _regionIndex[flow.ToRegionId], "Food security", flow.Delivered);
        var imports = deliveries.ToLookup(item => item.Key.Buyer);
        var afloat = (result.CivilTransport?.Maritime?.Afloat ?? []).Where(b => b.Order.Traffic == "industry")
            .ToLookup(b => b.Order.Buyer);
        var triggers = result.Events.Where(e => e.Type.Contains("harvest") || e.Type.Contains("energy") || e.Type.Contains("food"))
            .ToLookup(e => e.CountryId);

        for (var index = 0; index < countries.Count; index++)
        {
            var country = countries[index];
            var definition = _scenario.Countries[index];
            var old = country.Development;
            var regions = moved?[index] ?? _countryRegions[index].RegionIndexes;
            if (regions.Length == 0)
            {
                countries[index] = country with { Development = null };
                continue;
            }
            double industry = 0, adopted = 0, technology = 0, openingJobs = 0, employed = 0;
            var knowledge = result.Technology?.Countries[index].Knowledge;
            long pop = 0, births = 0, deaths = 0, migration = 0, nutritionDeaths = 0;
            double localNominal = 0, installedInvestment = 0;
            var localRate = openingRates[_countryCurrencies[index]].UnitsPerDollar;
            double output = 0, prices = 0, weights = 0, jobs = 0, workforce = 0, education = 0, health = 0, energy = 0,
                demand = 0, shortfall = 0, investment = 0, nominal = 0, orders = 0, delivered = 0;
            double retained = 0, low = 0, middle = 0, high = 0, foodWeight = 0;
            foreach (var i in regions)
            {
                var region = result.Regions[i];
                if (region.Accounts?.Food is { Demand: > 0 } rations)
                {
                    var covered = Math.Clamp(rations.Consumed / rations.Demand, 0, 1);
                    var consumption = rations.Access ?? new FoodAccess(0, covered, covered, covered);
                    if (rations.Nutrition is { } nutrition)
                        nutritionDeaths += nutrition.DirectDeaths + nutrition.DiseaseDeaths;
                    foodWeight += rations.Demand;
                    retained += consumption.OwnConsumption;
                    low += rations.Demand * consumption.Lower;
                    middle += rations.Demand * consumption.Middle;
                    high += rations.Demand * consumption.Upper;
                }
                var residents = Math.Max(0, _regions[i].Population + changes.GetValueOrDefault(region.Id));
                pop += residents;
                if (vital.TryGetValue(region.Id, out var v))
                {
                    births += v.LastMonthBirths;
                    deaths += v.LastMonthDeaths;
                }
                if (moves.TryGetValue(region.Id, out var m)) migration += m.Arrivals - m.Departures;
                var quote = _scenario.Currencies[_regionCurrencies[i]].UnitsPerDollar;
                var weight = _regions[i].MonthlyOutputMillions / quote;
                output += region.RealOutput / quote;
                prices += region.PriceIndex * weight;
                weights += weight;
                technology += weight * region.Technology;
                industry += weight * _regions[i].IndustrialShare;
                if (region.TechnologyAdoption?.InUse is { } local && knowledge != null &&
                    local.Industry >= .85 * knowledge.Industry && local.Services >= .85 * knowledge.Services)
                    adopted += residents;
                var workers = region.Accounts?.LaborForce ?? residents;
                jobs += region.Employment * workers;
                if (region.Accounts is { } ledger)
                    employed += ledger.EmployedPeople;
                var openingLabour = _regions[i].Opening ?? _scenario.Countries[_regionCountries[i]].Opening ?? OpeningStatistics.Default;
                openingJobs += _regions[i].Population * openingLabour.LaborForceShare * openingLabour.Employment;
                workforce += workers;
                education += region.EducationCoverage * residents;
                health += region.HealthCoverage * residents;
                energy += region.EnergyCoverage * residents;
                if (region.Accounts?.Food is { } food)
                {
                    demand += food.Demand;
                    shortfall += food.UnmetDemand;
                }
                var rate = result.Currencies[_regionCurrencies[i]].UnitsPerDollar;
                investment += (region.Accounts?.Expenditure.FixedInvestment ?? 0) / rate;
                installedInvestment += (region.Accounts?.InstalledInvestment ?? region.Accounts?.Expenditure.FixedInvestment ?? 0) / rate;
                nominal += region.NominalOutput / rate;
                localNominal += region.NominalOutput * (localRate / openingRates[_regionCurrencies[i]].UnitsPerDollar);
                orders += supplies?[i].OrderedUsd ?? 0;
                delivered += supplies?[i].DeliveredUsd ?? 0;
            }
            var basis = Math.Max(1, pop);
            energy = Math.Clamp(energy / basis, 0, 1);
            education = Math.Clamp(education / basis, 0, 1);
            health = Math.Clamp(health / basis, 0, 1);
            if (result.Power?.Countries.GetValueOrDefault(country.Id) is { Demand: > 0 } grid)
                energy = Math.Min(energy, Math.Clamp(grid.Used / grid.Demand, 0, 1));
            var malnutrition = country.Access?.Malnutrition ?? 0;
            health *= 1 - .14 * malnutrition;
            education *= 1 - .10 * malnutrition;
            var share = nominal > 0 ? Math.Clamp(investment / nominal, 0, 1) : 0;
            var observation = new CountryObservation(date, country.Id, pop, output, weights > 0 ? prices / weights : 1,
                jobs / Math.Max(1, workforce), country.GovernmentSupport, country.Debt / result.Currencies[_countryCurrencies[index]].UnitsPerDollar,
                // Do not classify floating-point dust as a month of food deprivation.
                demand > 0 && shortfall > 1e-12 * demand ? shortfall / demand : 0, energy, births, deaths, migration, nominal);
            var birthRate = births * 12d / basis;
            var seniors = _pensions[index].BeneficiariesPerResident;
            var ages = DevelopmentModel.Age(old?.Ages, pop, births, deaths, migration, birthRate,
                seniors > 0 ? seniors : 0.21 - 5 * birthRate);
            var vitalProfile = _scenario.Civil?.Profile(country.Id, date.AddMonths(-1).Year);
            RuralConditions? rural = null;
            if (_scenario.Id == "world-2000")
            {
                var meals = foodWeight > 0 ? new FoodAccess(retained / foodWeight, low / foodWeight,
                    middle / foodWeight, high / foodWeight) : new FoodAccess(0, 1, 1, 1);
                var transit = _inland?.Gateway(result, country.Id);
                rural = RuralEconomy.Services(RuralProfile.For(country.Id), old?.Rural, observation, health, education, share,
                    meals, transit?.Port, transit?.Availability ?? 1);
                ages = PopulationDynamics.Advance(country.Id, old?.Ages, ages, observation, vitalProfile?.Mortality,
                    rural.UnderFiveRisk != null ? rural.UnderFiveDeaths : null, profiles?[index], nutritionDeaths);
            }
            var pressure = DevelopmentModel.Escalate(country, observation, triggers[country.Id].FirstOrDefault()?.Id, events);
            if (old?.Pressure?.Stage != pressure?.Stage)
            {
                var penalty = pressure?.Stage switch
                {
                    "Public protests" when old?.Pressure?.Stage != "Confidence crisis" => 3,
                    "Confidence crisis" => 6,
                    null => -1,
                    _ => 0
                };
                observation = observation with { Support = Math.Clamp(country.GovernmentSupport - penalty, 0, 100) };
            }
            var basisMonths = ComparableHistory(result, country, date.AddMonths(-1));
            var annualNominal = EconomicFinance.AnnualNominal(basisMonths, _openingOutput[index], localNominal);
            var policy = DevelopmentModel.Review(definition, country, observation, share, education, pressure is not null,
                country.Debt / Math.Max(1e-8, annualNominal));
            if (old is not null && old.Policy.Priority != policy.Priority)
                Publish("cabinet_review", policy.Priority, policy.Reason, pressure?.CauseId);

            var count = old?.Milestones.Length ?? 0;
            var leader = leaders[index];
            var lead = leader < 0 ? 0 : Math.Max(0, (result.Countries[leader].Development?.Milestones.Length ?? 0) - count);
            if (country.Access is { } barriers)
                lead = (int)Math.Round(lead * (1 - barriers.Isolation * barriers.Censorship));
            var research = result.Technology?.Countries[index].LastResearchShare ?? 0;
            // Disrupted schooling leaves a decaying gap in skills even after services reopen.
            var parameters = Parameters(result.Date.AddMonths(-1));
            var learning = education * parameters.EducationImpact * (1 - .26 * (country.CivicAccess?.Censorship ?? 0)) * (1 - 0.003 * (recovery?.GetValueOrDefault(country.Id) ?? 0));
            learning = Math.Clamp(learning + 4 * (country.Progress?.SkillBalance ?? 0) / basis, 0, 1);
            if (lead > 0 && country.Society?.Office?.Agenda.Any(n => n is
                { Topic: DiplomaticFlows.Technology, Stage: "In force", Terms: { Delay: 0, Received: > 0 } }
                && n.Partner == result.Countries[leader].Id) == true)
                learning = Math.Min(1, learning * 1.04);
            var (progress, achieved) = DevelopmentModel.Innovate(old, research, learning, energy, share, lead, date,
                weights > 0 ? industry / weights : .2, adopted / basis,
                1 - (result.Power?.Countries.GetValueOrDefault(country.Id)?.Independence ?? 1),
                leader >= 0 ? result.Countries[leader].Development?.Milestones ?? [] : []);
            if (achieved.Length > count)
                Publish("technology_milestone", achieved[^1].Name, "Funded research and investment enabled nationwide adoption.");

            // The input stock is carried at the original merchandise value.
            // A price change or a smaller order cannot create additional cargo.
            var stocks = supplies == null || contracts == null ? null : InputSecurity.Close(old?.Stocks,
                old?.InputReserve ?? .5, date.DayNumber - date.AddMonths(-1).DayNumber, orders, delivered,
                afloat[country.Id].Sum(b => b.ValueUsd), nominal, contracts[index],
                country.Institutions?.HasState == true, country.EconomyReport?.Funding?.Stress ?? 0);
            var (coverage, reserve) = stocks is { DemandUsd: > 0 }
                ? (Math.Min(1, stocks.UsedUsd / stocks.DemandUsd), stocks.ClosingUsd / stocks.DemandUsd)
                : DevelopmentModel.Supply(old?.InputReserve ?? .5, orders * .9, delivered);
            if ((old?.InputCoverage < 0.9) != (coverage < 0.9))
                Publish("supply_chain", coverage < 0.9 ? "Industrial inputs disrupted" : "Input deliveries stabilize",
                    FormattableString.Invariant($"Imports and reserves covered {coverage:P1} of industrial input needs."));

            var interest = old?.Interest;
            if (country.Institutions?.HasState == false) interest = null;
            else if (old is null || date.Month == 1 || interest is null || disputed.Contains(BilateralDiplomacy.Key(country.Id, interest.Partner)))
            {
                var options = imports[index].GroupBy(x => x.Key.Goal).SelectMany(group =>
                {
                    var total = group.Sum(item => item.Value);
                    var stress = group.Key == "Food security" ? observation.Shortfall : 1 - energy;
                    if (group.Key == "Energy security" && result.Power?.Countries.GetValueOrDefault(country.Id) is { } account)
                        stress += (1 - account.Independence) * (1 + account.Concentration);
                    return group.Select(item => (Partner: result.Countries[item.Key.Seller].Id, Goal: group.Key,
                        Share: item.Value / total, Score: item.Value / total * (1 + stress) *
                            (.75 + (country.Society?.Relations.FirstOrDefault(m =>
                                m.Partner == result.Countries[item.Key.Seller].Id)?.Trust ?? 50) / 200)));
                }).Where(x => !disputed.Contains(BilateralDiplomacy.Key(country.Id, x.Partner)))
                    .OrderByDescending(x => x.Score).ThenBy(x => x.Partner, StringComparer.Ordinal).ThenBy(x => x.Goal, StringComparer.Ordinal);
                var best = options.FirstOrDefault();
                interest = best.Partner is not null ? new(best.Partner, best.Goal, best.Share, date) :
                    lead > 0 && !disputed.Contains(BilateralDiplomacy.Key(country.Id, result.Countries[leader].Id))
                        ? new(result.Countries[leader].Id, "Technology exchange", 0, date) : null;
                if (interest is not null && old?.Interest is { } last && last.Partner == interest.Partner && last.Goal == interest.Goal)
                {
                    interest = interest with { Since = last.Since };
                    if (date.Month == 1 && security is not null)
                    {
                        var partner = interest.Partner;
                        var opening = BilateralDiplomacy.Opening(_scenario.Security, country.Id, partner);
                        var score = disputed.Score(country.Id, partner, opening).Shift(0.5);
                        disputed.Update(country.Id, partner, score);
                    }
                }
                else if (interest is not null && old is not null)
                    Publish("strategic_interest", interest.Goal, $"Trade with {interest.Partner} has become a diplomatic priority.", partner: interest.Partner);
            }

            var trend = old?.Trend ?? 1;
            var knowHow = Math.Max(trend, (old?.KnowHow ?? 0) * .9997);
            var openingPhase = date <= _scenario.Start.AddYears(5);
            if (_scenario.GlobalCalibration && country.EconomyReport is { } labourMarket)
            {
                // Weak replacement investment and low entry in mature economies can stall productivity.
                var frontier = Math.Clamp(((weights > 0 ? technology / weights : 1) - .8) / .3, 0, 1);
                var firms = labourMarket.Industries.Sum(b => b.Small + b.Medium + b.Large);
                var renewal = labourMarket.Industries.Sum(b => b.Opened) / Math.Max(1d, firms);
                var gapToSavings = Math.Max(0, (definition.OpeningDemand?.InvestmentShare ?? share)
                    - (definition.OpeningDemand?.GrossSavingShare ?? share) - .05
                    - (country.Progress?.Finance.ProjectFundingUsd ?? 0) / Math.Max(.001, observation.NominalOutputUsd));
                var stalled = Math.Clamp((.248 - share) * .22 + (.008 - renewal) * .4, 0, .016);
                // A fast-growing economy with ample room to modernise is less exposed to stagnation.
                var maturity = Math.Clamp((.022 - (definition.OpeningDemand?.PotentialGrowth ?? .02)) / .012, 0, 1);
                // With sound public finances or spare domestic savings, investment can recover
                // without prolonged crowding out of private borrowers.
                var debtPressure = Math.Clamp((labourMarket.Treasury.DebtRatio - .38) / .32, 0, 1);
                var investmentPressure = Math.Max(debtPressure, Math.Min(1, gapToSavings * 20));
                var drag = frontier * (.08 + 1.45 * maturity * investmentPressure) * stalled +
                    frontier * Math.Min(.012, gapToSavings * .21);
                trend *= Math.Pow(1 - drag, 1d / 12);
            }
            // Persistent disruption slows capital formation beyond the immediate loss of demand.
            var ventureReturn = 0d;
            if (country.Society?.Civic is { } civic)
            {
                var overhang = Math.Max(0, civic.ReputationLoss - .15);
                // Once the opening recovery model gives way to actual replacement
                // investment, the same disruption cannot idle the same plant twice.
                if (!openingPhase && knowHow > 0)
                    overhang = Math.Max(0, overhang - 3 * (1 - trend / knowHow));
                var financed = country.EconomyReport?.Industries.Sum(b => b.Investment) ?? 0;
                var innovative = Math.Min(1, civic.VentureCapital / Math.Max(.001, financed) * 50);
                ventureReturn = .006 * innovative * Math.Max(0, 1 + civic.TechCycle);
                trend *= Math.Pow(1 - .067 * overhang + ventureReturn, 1d / 12);
            }
            // The expenditure ledger records investment once, upon purchase.
            // Only completed projects enter the productivity channel.
            var installedShare = nominal > 0 ? Math.Clamp(installedInvestment / nominal, 0, 1) : 0;
            if (openingPhase && definition.OpeningDemand is { } openingDemand)
            {
                // Compare investment with the opening share. The separate return
                // on new capital depends on the remaining productivity gap.
                var gap = Math.Clamp(installedShare - openingDemand.InvestmentShare, -.10, .10);
                var gain = gap > 0 ? gap * learning * energy * coverage : gap;
                // Harvests can concentrate an entire year's crop into one month.
                // Only a full comparable year can establish a sustained gap.
                var history = ComparableHistory(result, country, date);
                var recoveryRate = DevelopmentModel.CapacityRecovery(history, output, weights,
                    observation.Employment, energy, coverage, installedShare);
                // Reducing the opening demand component must not recreate it as
                // extra convergence headroom. New investment still earns a return.
                var pace = EconomicHistory.Emerging(country.Id) is { GrowthOverlap: > 0 } economy
                    ? openingDemand with { PotentialGrowth = openingDemand.PotentialGrowth + economy.GrowthOverlap }
                    : openingDemand;
                var catchUp = DevelopmentModel.InvestmentCatchUp(pace,
                    weights > 0 ? technology / weights : 1, installedShare, 12d * (births - deaths) / basis);
                var overlap = DevelopmentModel.OpeningOverlap(EconomicPeers.Group(country.Id), history, output, employed,
                    openingDemand.PotentialGrowth + .5 * openingDemand.OpeningCycle);
                trend *= Math.Pow(1 + .06 * gain + recoveryRate + catchUp * learning * energy * coverage - overlap, 1d / 12);
            }
            else if (!openingPhase)
            {
                // Research already raises sector productivity via technology adoption.
                // Only investment above the replacement benchmark adds to this trend.
                // Investment and education also improve capacity directly. Their additional
                // contribution to productivity falls as accumulated capital deepens.
                var investmentGap = installedShare - .20;
                // Extraction has its own volume path. Only the rest of the
                // economy earns the general productivity trend. Mature markets
                // below already replace that trend with an investment return.
                var producer = _scenario.GlobalCalibration ? ExporterProfile.For(country.Id) : null;
                var dividend = .0105 * (1 - (producer?.MiningShare ?? 0)) +
                    Math.Max(0, investmentGap) * .075 + (education - .5) * .012;
                // Carry a funded expansion across the end of the opening demand series.
                // Its contribution tapers over two decades, and drops with weak investment or missing inputs.
                var years = (date.Year - _scenario.Start.Year - 5) + (date.Month - 1) / 12d;
                var transitionShare = Math.Clamp(1 - years / 20, 0, 1);
                var capitalDeepening = Math.Clamp((installedShare - .15) / .12, 0, 1);
                var carry = Math.Clamp(((definition.OpeningDemand?.PotentialGrowth ?? 0) - .035) * 2.8, 0, .083)
                    * capitalDeepening * Math.Sqrt(transitionShare) * coverage;
                // The opening basket uses the initial population. Growth in the domestic
                // market is sustainable only with investment and adequate employment.
                var naturalGrowth = Math.Clamp(12d * (births - deaths) / basis, -.02, .035);
                var labourConstraint = Math.Clamp(12d * migration / basis, -.012, 0)
                    + Math.Clamp(naturalGrowth - .004, -.008, 0);
                var expansion = Math.Max(0, naturalGrowth - .012) * capitalDeepening * observation.Employment;
                if (EconomicHistory.Advanced(country.Id) != null)
                {
                    // Mature markets already earn capital and skills returns in
                    // sector output. Credit only the residual technology gap and
                    // investment above the country's own replacement benchmark.
                    var room = Math.Clamp((.90 - (weights > 0 ? technology / weights : 1)) / .35, 0, 1);
                    var net = installedShare - (definition.OpeningDemand?.InvestmentShare ?? .20);
                    dividend = .006 * room * learning + .06 * Math.Clamp(net, -.08, .08);
                }
                // After the five-year opening impulse, funded adoption of existing production
                // methods can still raise output per worker. The gap closes as real income rises.
                if (_scenario.GlobalCalibration && country.Progress?.Course is { } course)
                {
                    var realIncome = 12e6 * observation.RealOutputUsd / Math.Max(1, basis);
                    dividend += DevelopmentModel.InvestmentProductivity(EconomicPeers.Group(country.Id), realIncome,
                        installedShare, observation.Employment, coverage, energy, learning, ventureReturn);
                    var integration = DevelopmentModel.MarketIntegration(result.Europe, country.Id, date);
                    dividend += DevelopmentModel.ProductivityAdjustment(EconomicPeers.Group(country.Id), basisMonths, jobs, weights, openingJobs,
                        installedShare, learning, coverage * energy, course.ImportStress, integration, years,
                        parameters.ManufacturingLearning);
                    var adoption = DevelopmentModel.Diffusion(realIncome, installedShare, learning, energy, coverage,
                        country.Access?.Isolation ?? 0, course.ImportStress);
                    // Do not pay the same return twice during a funded expansion.
                    // High opening investment growth cannot keep compounding at the
                    // same pace once the local productivity gap has narrowed.
                    var headroom = Math.Clamp(1 - realIncome / 20000, .18, 1);
                    carry *= headroom;
                    // Resource rents do not employ the same share of new workers
                    // as manufacturing or a domestic services economy.
                    var catchUp = Math.Clamp(1 - realIncome / 3000, 0, 1);
                    if (producer is { } exporter)
                    {
                        catchUp *= .20;
                        if (basisMonths.Length >= 12 && basisMonths[^12].EmployedPeople > 0 && employed > 0 && openingJobs > 0)
                        {
                            dividend += DevelopmentModel.ExporterProductivity(exporter, 12e6 * weights / openingJobs,
                                12e6 * output / employed, installedShare, learning, coverage * energy,
                                employed / basisMonths[^12].EmployedPeople - 1);
                        }
                    }
                    dividend += Math.Max(0, adoption * (.65 + .52 * catchUp) - .4 * carry);
                    // A growing working population can use existing low-capital
                    // production methods before firms reach the deepening threshold.
                    labourConstraint += catchUp * Math.Max(0, naturalGrowth) * (1 - capitalDeepening)
                        * coverage * energy * observation.Employment * .50;
                }
                dividend += labourConstraint + (EconomicHistory.Emerging(country.Id) == null ? expansion : 0);
                // Keep the labour contribution separate from the falling return on capital.
                var labourGrowth = Math.Clamp(expansion * 1.5, 0, .024) * coverage;
                var growth = (dividend + carry) / Math.Sqrt(Math.Max(1, trend)) + Math.Min(0, investmentGap) * .12
                    + (observation.Employment - .88) * .025 - (1 - energy) * .04;
                trend *= Math.Pow(1 + Math.Clamp(growth + labourGrowth, -0.025, 0.055 + .50 * carry + labourGrowth), 1d / 12);
                trend += DevelopmentModel.Rebuild(trend, knowHow, installedShare, observation.Employment,
                    energy, coverage, learning, country.EconomyReport?.Funding?.Stress ?? 0);
            }
            if (country.EconomyReport?.Links is { } supply)
            {
                // Commercial adoption raises hourly productivity only while
                // technology improves. Obsolete equipment slows the diffusion.
                var technologyLevel = supply.Producers.Average(p => p.Technology);
                var adoption = Math.Clamp(technologyLevel - .4, -.1, .32);
                var skills = Math.Clamp(.25 + .75 * learning, 0, 1);
                var diffusion = adoption * skills * supply.Integration * energy /
                    (1 + Math.Max(0, trend - 1));
                var structural = EconomicLinksModel.Structure(country);
                // Frontier firms already receive the returns on their own research
                // through sector productivity. Imitation needs working infrastructure,
                // invested capital and access to a trading partner.
                var investmentAccess = Math.Clamp(share / .18, 0, 1);
                var adoptionRoom = structural.CatchUp * skills * investmentAccess * energy *
                    (.4 + .6 * supply.Integration) * (1 - supply.Bottleneck);
                var duplication = structural.Established * Math.Clamp(technologyLevel - .4, 0, .25);
                // Let established producers retain the gains from adopting
                // other firms' ideas. Only own innovation overlaps with R&D.
                var catchUpRate = .041 * adoptionRoom + .022 * diffusion - .012 * duplication;
                var annualLearning = (.065 * diffusion) * (1 - structural.Weight) + catchUpRate * structural.Weight;
                trend *= 1 + Math.Clamp(annualLearning, -.008, .016 + .005 * structural.Weight) / 12;
            }
            // Bounded post-baseline demographic transition. Historical observations take precedence.
            var elapsed = date.Year - _scenario.Start.Year + (date.Month - 1) / 12d;
            var baseline = definition.Historical?.FirstOrDefault(row => row.Year == _scenario.Start.Year);
            var lateTransition = Math.Clamp((elapsed - 12) / 13, 0, 1);
            var transition = 1.035 - .205 * lateTransition * (.65 + .35 * education)
                - PopulationDynamics.EarlyFertilityAdjustment(baseline, education) * (1 - lateTransition);
            if (_scenario.GlobalCalibration)
                transition -= PopulationDynamics.FamilyTransition(baseline, education, elapsed);
            var healthGains = .14 * Math.Clamp((elapsed - 5) / 15, 0, 1) * (.5 + .5 * health);
            // Sustained emigration of younger households reduces births beyond the
            // national age average. Better access to care matters most at high initial mortality.
            var emigration = Math.Clamp(-migration * 12d / basis, 0, .012);
            var migrantEffect = Math.Clamp((emigration - .003) * 60, 0, .30) * Math.Clamp((elapsed - 5) / 5, 0, 1);
            var highMortality = Math.Clamp((baseline?.DeathRate ?? .008) / .008 - 1, 0, 1);
            healthGains += highMortality * .30 * health * Math.Clamp(elapsed / 15, 0, 1);
            var exposure = PopulationDynamics.BirthExposure(country.Id, ages, basis, vitalProfile);
            var fertility = Math.Clamp((1 - migrantEffect) * transition * exposure *
                (1 - 0.15 * observation.Shortfall - .18 * malnutrition - 0.05 * (1 - observation.Employment)), 0.65, 1.25);
            // Sustained skilled departures affect the teaching and innovation base.
            // Compare the net balance with the skill mix of all working migrants.
            if (profiles?[index] is { } movesByAge && country.Progress?.Mobility is { } mobility)
            {
                var expected = (mobility.Arrivals.Working - mobility.Departures.Working) *
                    (country.EconomyReport?.Labour.SkilledShare ?? .35);
                var drain = Math.Clamp((country.Progress.SkillBalance - expected) / basis, -.001, .001);
                trend *= 1 + .55 * drain;
                education = Math.Clamp(education + .12 * (movesByAge.Arrivals.Educated - movesByAge.Departures.Educated) / basis, 0, 1);
            }
            var ageingRisk = .85 + 2.4 * Math.Clamp((ages.Seniors / (double)basis - .10) / .075, 0, 1);
            // Only sustained changes in regular activity affect the baseline.
            if (country.PublicAffairs?.Production is { } industryOrder)
            {
                healthGains += .009 * (industryOrder.HealthAccess - .85);
                education = Math.Clamp(education + .0002 * (industryOrder.SchoolAccess - education), 0, 1);
                trend *= 1 + .00005 * (industryOrder.Innovation - .35);
            }
            if (country.PublicAffairs?.Recreation is { } recreation)
                healthGains += Math.Clamp(.0006 * recreation.ParticipationGain, -.006, .006);
            var mortality = Math.Clamp(1 + ageingRisk * (ages.Seniors / (double)basis - ages.InitialSeniorShare)
                - healthGains + 0.1 * (1 - health) + 0.2 * observation.Shortfall + .37 * malnutrition, 0.75, 1.5);
            if (country.EconomyReport?.Petroleum is { } oil)
                mortality = Math.Min(1.7, mortality + .17 * (1 - oil.Medicine) + .08 * oil.GridStress);
            countries[index] = country with
            {
                GovernmentSupport = observation.Support,
                Development = new(observation, ages,
                    policy, pressure, interest, coverage, reserve, progress, achieved, trend, share, education, health, fertility, mortality, rural)
                { Stocks = stocks, KnowHow = knowHow }
            };

            void Publish(string type, string title, string reason, string? cause = null, string? partner = null) =>
                events.Add(new(FormattableString.Invariant($"{date:yyyyMMdd}/{type}/{country.Id}"), type, date, country.Id,
                    null, title, reason, cause, PartnerCountryId: partner));
        }
        security = disputed.Apply(security);
        return result with { Countries = countries.ToImmutable(), Events = events.ToImmutable(), Security = security };
    }
}
