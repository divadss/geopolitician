using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class RegionalEconomy(RegionDefinition region, double referenceExchangeRate, OpeningStatistics? opening,
    bool seasonalHouseholdEnergy, double referencePayrollContributionRate, bool calibratedMarket, double? civilPurchasesShare,
    DateOnly start, OpeningDemandCalibration? demandCalibration, IReadOnlyList<HistoricalYearCalibration>? historical, double priceTrend = .02)
{
    public const double EnergyPriceUsd = 0.025;
    private const double HoursPerJob = 160;
    private const double InventoryTargetShare = 0.12;
    private const double RetailIndustryShare = 0.80;
    private const double HarvestPrice = 0.001;
    private const double CapitalDepreciation = 0.005;
    private static readonly int[] HeatingByMonth = [18, 14, 6, -4, -10, -12, -10, -9, -9, -2, 6, 12];
    private static readonly int[] CoolingByMonth = [-4, -4, -3, -2, 1, 5, 8, 7, 3, -2, -4, -5];
    private readonly double[]? _householdEnergy = seasonalHouseholdEnergy ? SeasonalEnergyDemand(region) : null;
    // Observed output is a flow at normal utilization, not the physical ceiling.
    private readonly double _capacityFactor = demandCalibration is null ? 1 : 1 / 0.85;
    private readonly double _industry = region.MonthlyOutputMillions * 0.77 * region.IndustrialShare;
    private readonly double _services = region.MonthlyOutputMillions * 0.77 * (1 - region.IndustrialShare);
    private readonly OpeningStatistics _opening = opening ?? OpeningStatistics.Default;
    private readonly double _workers = region.Population * (opening ?? OpeningStatistics.Default).LaborForceShare;
    private readonly double _industryJobs = region.Labor?.IndustrialJobShare ?? region.IndustrialShare;
    private readonly double _wageMultiplier = region.Labor?.WageMultiplier ?? 1;
    private readonly double _satisfactionTarget = opening?.Satisfaction ?? 67;

    public RegionState Create(double foodStock) => new(region.Id, region.OpeningEnergyStock, 1, 0, 0,
        _opening.Employment, _opening.PurchasingPower, _opening.Satisfaction, 1, region.MonthlyOutputMillions,
        region.MonthlyOutputMillions, region.MonthlyOutputMillions, region.OpeningTechnology, foodStock, _opening.EducationCoverage,
        _opening.HealthCoverage, 0, null, TechnologyReference: region.OpeningTechnology == 1 ? null : region.OpeningTechnology);

    public double HouseholdEnergyDemand(int month) => _householdEnergy?[month - 1] ?? region.EssentialEnergy;

    internal double IndustrialDemand(RegionState old) =>
        region.IndustrialEnergy * (1 - (old.Accounts?.IndustrialEnergySaving ?? 0));

    // The equipment competes for deliveries with other capital purchases.
    // It changes energy intensity only from next month, after settlement.
    internal static RegionState CommissionEnergyEquipment(RegionState region, double fractionPaid)
    {
        if (region.Accounts is not { EnergyEquipment: > 0 } book) return region;
        var paid = book.EnergyEquipment * Math.Clamp(fractionPaid, 0, 1);
        var saving = book.IndustrialEnergySaving;
        if (region.NominalOutput > 0 && paid > 0)
        {
            // Diminishing returns as the accessible share of the existing
            // plant is upgraded. Normal wear is applied at each close.
            const double potential = .04;
            var converted = 1 - Math.Exp(-12 * paid / region.NominalOutput);
            saving += (potential - saving) * converted;
        }
        return region with { Accounts = book with { EnergyEquipment = paid, IndustrialEnergySaving = saving } };
    }

    public EnergyBalance AllocateEnergy(RegionState old, int month, double imports, double exports) =>
        Economy.AllocateEnergy(old.EnergyStock, region.EnergyProduction, imports, exports,
            HouseholdEnergyDemand(month), IndustrialDemand(old));

    private static double[] SeasonalEnergyDemand(RegionDefinition region)
    {
        if (region.HouseholdEnergySeason is { } weights)
        {
            var seasonal = weights.ToArray();
            NumericBatch.Scale(seasonal, region.EssentialEnergy);
            return seasonal;
        }
        var latitude = Math.Abs(region.Latitude);
        var heating = Math.Clamp((latitude - 22) / 38, 0, 1);
        var cooling = Math.Clamp(1 - latitude / 62, 0, 1);
        var offset = region.Latitude < 0 ? 6 : 0;
        var demand = new double[12];
        for (var month = 0; month < demand.Length; month++)
        {
            var season = (month + offset) % demand.Length;
            demand[month] = 1 + (HeatingByMonth[season] * heating + CoolingByMonth[season] * cooling) / 100;
        }
        NumericBatch.Scale(demand, region.EssentialEnergy);
        return demand;
    }

    // The travel reservation and the settlement draw on the same eligible
    // benefit. Restrictions on discretionary support cannot cut pensions.
    private static double TransferFloor(CountryState? payer, double resources, double flexible, double pensions)
    {
        var eligibility = payer?.EconomyReport?.Labour.Residents is { } groups
            ? .55 + .45 * ResidentWorkforce.CitizenShare(groups) : 1;
        return Math.Max(resources * .03 * flexible * eligibility, pensions);
    }

    public (double Services, double Funding) AssessTravel(RegionState old, DateOnly month, EnergyBalance energy,
        double exchangeRate, double incomeTaxRate, double taxBaseRatio, FoodSupply? staple, DefenseAllocation defense = default,
        FoodAidAllocation foodAid = default, double productionLoss = 0, long populationChange = 0, double pensionPayments = 0,
        double payrollContributionRate = 0, double flexibleTransfers = 1, double publicFinancing = 1, double trend = 1, double energyPriceFactor = 1,
        double hiringAdjustment = 0, double priceLevel = 1, CountryState? authority = null, double extraTransfers = 0,
        RevenuePlan? assessment = null, double directServices = 0, double? payShare = null, long contractJobs = 0)
    {
        var shortage = 1 - energy.IndustrialCoverage(IndustrialDemand(old));
        var civilianWorkers = Math.Max(0, Workforce(populationChange) - defense.Personnel - defense.RecoveringWorkers);
        hiringAdjustment += LocalHiring(authority, month, shortage) + (old.Community?.EmploymentShift ?? 0) - (old.Communities?.HiringPenalty ?? 0);
        var industry = PlanIndustryLabor(old, shortage, civilianWorkers, defense.JobShock,
            hiringAdjustment + ProductionHiring(authority) - InputSecurity.HiringLoss(authority?.Development?.Stocks));
        var services = PlanServiceLabor(old, shortage, civilianWorkers, hiringAdjustment);
        var publicChange = WorkplaceTerms(authority, month, ref industry, ref services, out var reductions);
        var potential = Potential(month) * trend;
        var privatePay = (industry.WageBase + services.WageBase) * WageScale(old, PriceLevel(month, false) * priceLevel) *
            NorthSeaEconomy.Bargaining(authority, old) * potential *
            ResidentWorkforce.ContractPay(authority, contractJobs, industry.Jobs + services.Jobs) * NegotiatedPay(authority);
        var local = BudgetProcess.LocalServices(authority, region, old);
        privatePay *= PayrollAdjustment(old.Accounts, privatePay, Renewal(month));
        var contracted = ContractReforms.Share(authority, region.Id);
        var deduction = RevenuePlan.PayrollDeduction((assessment?.PublicMargin ?? 0) * (1 - contracted),
            privatePay, region.MonthlyOutputMillions, old.Accounts);
        var civilPay = PublicPayroll(old, publicFinancing, authority, payShare) * (1 + publicChange);
        var payroll = .68 * (local + directServices) + privatePay * (1 - deduction) + defense.Payroll + civilPay;
        var scale = privatePay * (1 - deduction) / Math.Max(.001, industry.WageBase + services.WageBase);
        var relief = reductions.Relief(payrollContributionRate, civilPay, industry.WageBase * scale, services.WageBase * scale);
        var incomeTax = IncomeTax(payroll, assessment?.UpperBandsOnly == true ? 1 :
            old.Community?.Autonomy?.TaxRate ?? AlpineEconomy.Tax(incomeTaxRate, old.Community?.StateBudget),
            taxBaseRatio) * NorthSeaEconomy.Compliance(authority, old) * (1 - .5 * (old.District?.Movement?.ControlLoss ?? 0)) *
            (old.Community?.StateBudget is { Coverage: > 0 } stateBudget
                ? Math.Clamp(1 + .25 * (.38 - stateBudget.InformalWork), .85, 1.08) : 1);
        incomeTax *= ContractReforms.IncomeFactor(authority, region.Id);
        if (assessment != null)
            incomeTax = WageTax(incomeTax, payroll, assessment).Paid;
        payrollContributionRate *= 1 - contracted;
        pensionPayments -= BudgetProcess.InsuredPensions(authority, payroll, pensionPayments, contracted,
            old.District?.Movement?.ControlLoss ?? 0);
        var savings = old.Accounts?.HouseholdSavings ?? OpeningSavings(authority);
        // The lower bound excludes uncertain dividends and protects the full staple requirement.
        var available = savings + payroll - local - incomeTax - Math.Max(0, payroll * payrollContributionRate - relief * (1 - contracted)) - (old.Accounts?.UnpaidPurchases ?? 0) +
            TransferFloor(authority, region.MonthlyOutputMillions, flexibleTransfers, pensionPayments) +
            region.MonthlyOutputMillions * extraTransfers + defense.VeteranBenefits
            - energy.HouseholdUse * EnergyPriceUsd * exchangeRate * energyPriceFactor
            - Math.Max(0, (staple?.Demand ?? 1) - foodAid.Received) * FoodPrice(old, exchangeRate, staple);
        available -= contracted * Economy.PublicServiceBudget(region.MonthlyOutputMillions, old.PriceIndex) * publicFinancing;
        return (ServiceCapacity(old, services, shortage) * (1 - productionLoss) * potential, Math.Max(0, available));
    }

    public RegionState Close(RegionState old, DateOnly month, double imports, double exports,
        double exchangeRate, double policyRate, double referenceRate,
        double incomeTaxRate, double referenceIncomeTaxRate, double taxBaseRatio, double salesTaxRate, FoodSupply? staple,
        EnergyBalance? allottedEnergy, TourismAllocation? visitors, double publicFinancing = 1, bool hasState = true,
        bool usesMoney = true, DefenseAllocation defense = default, FoodAidAllocation foodAid = default, double investmentRisk = 0,
        double productionLoss = 0, long populationChange = 0, double capitalDamageShare = 0, InvestmentCredit? credit = null,
        double seasonalHarvestLoss = 0, double publicConstructionBudget = 0, double publicOperatingCost = 0,
        double pensionPayments = 0, double publicMaintenance = 0, double payrollContributionRate = 0, double flexibleTransfers = 1,
        IndustrialTradeSettlement industrialTrade = default, double trend = 1, double energyPriceFactor = 1,
        CountryState? authority = null, double materialCost = 1, PowerAccount? power = null, double wageFactor = 1, long? residents = null,
        double? extractionLevy = null, double projectFunding = 0, double extraTransfers = 0,
        RevenuePlan? assessment = null, double renewalShare = 0, double exportProceeds = 0, RegionalGrant grant = default, MiningClaim mining = default,
        double licenceFees = 0, double? payShare = null, long contractJobs = 0, double energyEquipmentShare = 0)
    {
        var grid = power?.Regions.FirstOrDefault(g => g.Region == region.Id);
        var blackout = grid is { Demand: > 0 } ? Math.Clamp(grid.Unserved / grid.Demand, 0, 1) : 0;
        var restrictions = power?.Restrictions == null ? null : PowerRestrictions.Allocate(blackout);
        var fuels = power?.Fuels;
        var fuelDemand = fuels?.Skip(1).Sum(f => f.Demand) ?? 0;
        var shortageShare = fuelDemand > 0 ? 1 - fuels!.Skip(1).Sum(f => f.Used) / fuelDemand : 0;
        productionLoss = 1 - (1 - productionLoss) * (1 - .24 * blackout - .08 * Math.Clamp(shortageShare, 0, 1));
        var energyPrice = EnergyPriceUsd * exchangeRate * energyPriceFactor;
        var foodBasePrice = staple is { } traded ? traded.ReferencePriceUsd * referenceExchangeRate
            : region.MonthlyOutputMillions * HarvestPrice;
        var energy = allottedEnergy ?? AllocateEnergy(old, month.Month, imports, exports);
        var coverage = energy.IndustrialCoverage(IndustrialDemand(old));
        var shortage = 1 - coverage;
        var past = old.Accounts;
        var hunger = past?.Food?.Nutrition;
        var potential = Potential(month) * trend * (1 - .22 * (hunger?.Wasting ?? 0) - .07 * (hunger?.ChildhoodDamage ?? 0));
        var progress = authority?.Progress;
        var disruption = progress?.FarmDisruption ?? 0;
        potential *= (1 - .51 * disruption) * (1 - .07 * (progress?.Care?.Burden ?? 0));
        potential *= 1 + (progress?.Industry?.CapacityGain ?? 0);
        if (authority != null && progress != null)
            potential *= 1 - .04 * MaterialMarket.Mining(authority).Loss;
        if (authority != null && ExporterProfile.For(authority.Id) is { } exporter &&
            demandCalibration is { OpeningGasTwh: > 0, OpeningOilTwh: > 0 } startFlow && fuels is { Length: >= 2 })
        {
            var oilVolume = fuels[0].Production / startFlow.OpeningOilTwh;
            var gasVolume = fuels[1].Production / startFlow.OpeningGasTwh;
            // Where industry already books oil output, only gas adds a direct
            // volume shock. Both fuels can support an expanding workforce.
            var oilChange = progress?.Industry?.Sector == "Oil" ? 0 : oilVolume - 1;
            var gasWeight = Math.Clamp(startFlow.OpeningGasTwh / (startFlow.OpeningGasTwh + startFlow.OpeningOilTwh), .12, .75);
            var energyRegion = RegionalProfile.Specialization(region.Id) == "Energy";
            var exposure = exporter.MiningShare * (energyRegion ? .62 : .34);
            potential *= 1 + exposure * Math.Clamp(oilChange * (1 - gasWeight) + (gasVolume - 1) * gasWeight, -.85, 1.5);
            if (populationChange > 0 && region.Population > 0)
            {
                var volume = oilVolume * (1 - gasWeight) + gasVolume * gasWeight;
                var labour = (region.Population + populationChange) / (double)region.Population;
                potential *= DevelopmentModel.ExtractionLabourFactor(exporter.MiningShare * (energyRegion ? 1 : .55), volume, labour);
            }
        }
        else if (progress?.Industry?.Sector != "Oil" &&
            demandCalibration is { OilExpansion: > 0, OpeningOilTwh: > 0 } oil && fuels is { Length: > 0 })
        {
            // Only realized additional extraction lifts local demand and capacity.
            potential *= ExtractionMultiplier(oil, fuels[0].Production);
        }
        var prices = past?.NextPrices ?? new GoodsPrices(old.PriceIndex, old.PriceIndex, old.PriceIndex);
        var openingInventory = past?.IndustryInventory ?? _industry * InventoryTargetShare;
        var industrialExports = industrialTrade.ExportUnits * prices.Industry - industrialTrade.ExportDiscount;
        var targetInvestment = demandCalibration is { } calibrated ? region.MonthlyOutputMillions * calibrated.InvestmentShare
            : _industry * (1 - RetailIndustryShare);
        var referenceCapital = targetInvestment / CapitalDepreciation;
        var openingCapital = past?.ProductiveCapital ?? referenceCapital;
        var conflictLoss = openingCapital * capitalDamageShare;
        var naturalLoss = (openingCapital - conflictLoss) * (old.Hazard?.Damage ?? 0);
        var capitalLoss = conflictLoss + naturalLoss;
        var usableCapital = openingCapital - capitalLoss;
        var resources = region.MonthlyOutputMillions;

        // The participation estimate cannot be lower than the number already on payroll.
        var availableWorkers = Math.Max(defense.Personnel, Workforce(populationChange) - defense.RecoveringWorkers);
        var civilianWorkers = Math.Max(0, availableWorkers - defense.Personnel);
        var localRisk = old.Community?.Resilience?.Risk ?? 0;
        var hiringAdjustment = (authority?.EconomyReport?.Labour.HiringDemand ?? 0)
            - .06 * (restrictions?.Households ?? 0) - .075 * localRisk - .03 * (authority?.Society?.Civic?.ReputationLoss ?? 0)
            + LocalHiring(authority, month, shortage) + (old.Community?.EmploymentShift ?? 0) - (old.Communities?.HiringPenalty ?? 0);
        var industry = PlanIndustryLabor(old, shortage, civilianWorkers, defense.JobShock + .19 * (restrictions?.Industry ?? 0),
            hiringAdjustment + ProductionHiring(authority) - InputSecurity.HiringLoss(authority?.Development?.Stocks));
        var services = PlanServiceLabor(old, shortage, civilianWorkers, hiringAdjustment);

        var crisis = authority?.EconomyReport?.Crisis;
        var priceLevel = crisis?.PriceMultiplier ?? 1;
        var publicChange = WorkplaceTerms(authority, month, ref industry, ref services, out var reductions);
        var nominalBase = PriceLevel(month, false) * priceLevel;
        var memory = authority?.EconomyReport?.Links?.Cycle;
        var wageScale = WageScale(old, nominalBase) * (1 + (memory?.ExpectedWages ?? 0)) * potential * wageFactor * NorthSeaEconomy.Bargaining(authority, old) *
            ResidentWorkforce.ContractPay(authority, contractJobs, industry.Jobs + services.Jobs) * NegotiatedPay(authority);
        var renewal = Renewal(month);
        wageScale *= PayrollAdjustment(old.Accounts, (industry.WageBase + services.WageBase) * wageScale, renewal);
        var industryWages = industry.WageBase * wageScale;
        var serviceWages = services.WageBase * wageScale;
        var baseWages = usesMoney ? PublicPayroll(old, publicFinancing, authority, payShare) : 0;
        var publicWages = baseWages * (1 + publicChange);
        var contracted = ContractReforms.Share(authority, region.Id);
        var contributionRate = payrollContributionRate;
        payrollContributionRate *= 1 - contracted;
        salesTaxRate *= 1 - contracted;
        if (mining.Assessed > 0) extractionLevy ??= 0;
        var resourceEconomy = authority != null && extractionLevy.HasValue && hasState && usesMoney &&
            (ExporterProfile.For(authority.Id) is { PublicTake: > .1 } || authority.PublicAccounts?.Law.Taxes.MineralTake > 0);
        // Local governments collect and spend their own levy within the
        // district. Pay staff and local contractors, withhold national
        // income taxes on the additional pay, keep the principal out of
        // central receipts and transfer accounts.
        var localLevy = BudgetProcess.LocalServices(authority, region, old);
        var localServices = localLevy + grant.Services;
        // The gross value-added envelope contains the operating margin of
        // public producers. Allocate it before distributing compensation.
        // Its deduction from operating surplus below prevents a second bill.
        var sharing = (assessment?.PublicMargin ?? 0) * (1 - contracted);
        var distribution = sharing * (industryWages + serviceWages);
        var deduction = RevenuePlan.PayrollDeduction(sharing, industryWages + serviceWages, resources, past);
        industryWages *= 1 - deduction;
        serviceWages *= 1 - deduction;
        var compensation = industryWages + serviceWages + defense.Payroll + publicWages + .68 * localServices;
        // The generic wage bill embeds a fiscal residual. Carve out the state's
        // gross production entitlement before paying private wages. It cannot
        // subsequently be distributed as last month's business surplus.
        // Physical fuel exports can be worth much more than the regional
        // electricity proxy. Withhold royalties on that unallocated part at
        // source, then collect only the residual from domestic producers.
        var remitted = assessment == null ? 0 : Math.Min(extractionLevy ?? 0,
            .80 * Math.Max(0, exportProceeds - exports * energyPrice));
        extractionLevy = extractionLevy - remitted + (mining.Assessed - mining.Withheld);
        remitted += mining.Withheld;
        var entitlement = resourceEconomy ? Math.Min(.70 * extractionLevy!.Value,
            Math.Min(.65 * industryWages, compensation * (assessment == null ? payrollContributionRate * .84 : .145))) : 0;
        industryWages -= entitlement;
        var payroll = compensation - entitlement;
        var incomeTax = IncomeTax(payroll, assessment?.UpperBandsOnly == true ? 1 :
            old.Community?.Autonomy?.TaxRate ?? AlpineEconomy.Tax(incomeTaxRate, old.Community?.StateBudget),
            taxBaseRatio) * NorthSeaEconomy.Compliance(authority, old) * (1 - .5 * (old.District?.Movement?.ControlLoss ?? 0)) *
            (old.Community?.StateBudget is { Coverage: > 0 } stateBudget
                ? Math.Clamp(1 + .25 * (.38 - stateBudget.InformalWork), .85, 1.08) : 1);
        incomeTax *= ContractReforms.IncomeFactor(authority, region.Id);
        var payrollContributions = Math.Max(0, (assessment == null ? compensation : payroll) * payrollContributionRate -
            reductions.Relief(contributionRate, publicWages, industryWages, serviceWages) * (1 - contracted));
        double unpaidTax = 0, recoveredTax = 0, taxRelief = 0;
        if (assessment != null)
            (incomeTax, unpaidTax, recoveredTax, taxRelief) = WageTax(incomeTax, payroll, assessment);

        // Public services are purchased at cost from the monthly appropriation. Transfers remain separate.
        var government = Economy.PublicServiceBudget(resources, old.PriceIndex) * publicFinancing + publicOperatingCost + publicMaintenance + baseWages * publicChange;
        var insuredPensions = hasState && usesMoney
            ? BudgetProcess.InsuredPensions(authority, payroll, pensionPayments, contracted,
                old.District?.Movement?.ControlLoss ?? 0) : 0;
        // The separate levy and benefit offset one another for the
        // district's households. Only the residual reaches the treasury.
        pensionPayments -= insuredPensions;
        var transfers = TransferFloor(authority, resources, flexibleTransfers, pensionPayments)
            + resources * (extraTransfers + shortage * 0.025 + Math.Max(0, _opening.Satisfaction - 1 - old.Satisfaction) * 0.001);
        if (old.Community?.StateBudget is { Coverage: > 0 } funded)
            transfers += funded.Coverage * WorldEngine.FamilyNeed(old.Community, resources);
        if (authority?.Development is { } age && MatureEconomy.Applies(authority))
        {
            // Long-term care allowances and income support are paid through the budget.
            var stress = Math.Clamp((authority.EconomyReport?.Treasury.DebtRatio ?? 0) - 1.9, 0, .7);
            // The opening pension and transfer schedules already pay for
            // routine care. Add only the exceptional countercyclical burden.
            var strain = authority.EconomyReport?.BalanceSheet?.Stagnation ?? 0;
            var support = MatureEconomy.Ageing(age) * .055 * Math.Clamp((strain - .20) / .55, 0, 1)
                * (1 - stress) * Math.Clamp((authority.Institutions?.Practice.Axes.ExecutiveChecks ?? 60) / 80, 0, 1);
            transfers += resources * nominalBase * (support + .10 * MatureEconomy.SeniorPressure(age));
        }
        transfers = hasState ? transfers + defense.VeteranBenefits + resources * ((power?.ReliefShare ?? 0) +
                (authority?.EconomyReport?.Petroleum?.SubsidyShare ?? 0) + InfrastructureLedger.Relief(old)) : 0;
        var surplus = (past?.BusinessOperatingSurplus ?? resources * 0.30) + (assessment?.MerchantIncome(past, resources) ?? 0);
        var earnings = Math.Max(0, surplus - (credit?.DebtService ?? 0));
        var assessedDuty = industrialTrade.TariffDue + industrialTrade.FoodDuty + industrialTrade.EnergyDuty +
            (assessment?.ImportDuty ?? 0) * resources;
        var profitTransferTax = 0d;
        var openingCash = past?.BusinessCash ?? resources * 0.38;
        var taxes = authority is not null && hasState && usesMoney && (past is not null || resourceEconomy || assessment != null)
            ? MarketDynamics.Collect(earnings, openingCapital, region.EnergyProduction * energyPrice, assessedDuty, authority, out profitTransferTax,
                extractionLevy - entitlement, Math.Max(0, past?.Production.Gdp ?? resources), assessment == null ? 0 : openingCash,
                assessment != null ? credit?.TaxBase(surplus) : null,
                MarketDynamics.WholesaleOutput(past?.Production, resources))
            : null;
        if (taxes is not null)
        {
            if (contracted > 0)
            {
                var stateShare = 1 - contracted;
                profitTransferTax *= stateShare;
                taxes = taxes.Scale(stateShare);
            }
            openingCash = Math.Max(0, openingCash - Math.Max(0, taxes.Total - earnings));
            earnings = Math.Max(0, earnings - taxes.Total);
            if (assessment != null)
            {
                var garnished = assessment.Garnish(resources, 0, earnings).Firms;
                earnings -= garnished;
                taxes = taxes with { Recovered = garnished };
            }
            // Withheld from the leaseholder's separate settlement. Never
            // debit a second time from the general domestic payroll or cash.
            if (licenceFees > 0) taxes = taxes with { Fees = taxes.Fees + licenceFees };
            if (distribution > 0) taxes = taxes with { StateDividends = taxes.StateDividends + distribution };
            if (entitlement + remitted > 0)
            {
                var payout = authority?.EconomyReport?.Petroleum is { } enterprise
                    ? Math.Clamp(.20 + .25 * enterprise.Ownership + .20 * enterprise.Control -
                        .20 * (1 - enterprise.Maintenance), .1, .7) : .35;
                taxes = taxes with
                {
                    Resources = taxes.Resources + (1 - payout) * (entitlement + remitted),
                    StateDividends = taxes.StateDividends + payout * (entitlement + remitted),
                    ResourceDividends = taxes.ResourceDividends + payout * (entitlement + remitted)
                };
            }
            // Older scenarios use a single residual payroll levy. A statutory
            // insurance scheme always has its own wage base.
            if (assessment == null)
            {
                var separate = extractionLevy.HasValue && !resourceEconomy ? taxes.Resources : 0;
                payrollContributions = Math.Max(0, payrollContributions - (taxes.Total - taxes.Customs - profitTransferTax - separate));
                if (resourceEconomy) payrollContributions = Math.Min(payrollContributions, payroll * .17);
            }
        }
        earnings += .32 * localServices;
        var supplierDebt = past?.SupplierCredit ?? 0;
        var refinance = Math.Min(earnings, supplierDebt);
        earnings -= refinance;
        // Retain cash up to the next investment budget. Distribute the remainder once.
        var adjustment = authority?.EconomyReport?.BalanceSheet;
        var precautionary = adjustment?.Deleveraging ?? 0;
        var retained = demandCalibration is null ? 0 : RetainedEarnings(earnings, openingCash,
            targetInvestment * potential * nominalBase, precautionary, authority?.EconomyReport?.Links?.Integration ?? 0);
        var businessFunds = demandCalibration is null ? 0 : openingCash + retained;
        var dividends = demandCalibration is not null ? earnings - retained :
            past is null ? resources * 0.20 : Math.Max(0, past.Production.Industry.ValueAdded + past.Production.Services.ValueAdded
                + past.Production.FoodDistribution - past.Production.Industry.Wages - past.Production.Services.Wages) * 0.63;
        var travelSpending = (visitors?.Accounts.TravelSpending ?? 0) + (visitors?.Accounts.PassengerFaresPaid ?? 0);
        var advanced = authority == null ? null : EconomicHistory.Advanced(authority.Id);
        var openingSavings = past?.HouseholdSavings ?? OpeningSavings(authority);
        var householdEnergyBill = energy.HouseholdUse * energyPrice;
        // Farm production is outside BusinessOperatingSurplus. Return the farm
        // share of last month's local sales (excluding own consumption) to
        // households. Exclude imports, donated goods and unsold harvests.
        var farmIncome = past?.Food?.FarmIncome ?? 0;
        var disposableIncome = payroll + dividends - localLevy + farmIncome + transfers + (credit?.HouseholdDepositIncome ?? 0) - incomeTax - payrollContributions;
        var energyAssistance = hasState ? Math.Max(0, householdEnergyBill - openingSavings - disposableIncome) : 0;
        transfers += energyAssistance;
        disposableIncome += energyAssistance;
        var bills = past?.UnpaidPurchases ?? 0;
        var settlementRate = old.ServiceDamage is { Sector: "payments" } outage && outage.On == month ? .04 : .15;
        var repaid = Math.Min(bills, settlementRate * Math.Max(0, openingSavings + disposableIncome - householdEnergyBill - travelSpending));
        var householdResources = openingSavings + disposableIncome - repaid;
        var referenceIncome = Economy.ReferenceHouseholdIncome(resources * potential, referenceIncomeTaxRate, referencePayrollContributionRate,
            _wageMultiplier, civilPurchasesShare);
        // Households know their last local consumption basket. Past income
        // buys less after price increases even before wage contracts adjust.
        var maturity = calibratedMarket ? Math.Clamp(((month.Year - start.Year) * 12 + month.Month - start.Month - 60) / 36d, 0, 1) : 0;
        var deflator = nominalBase + .4 * maturity * (old.PriceIndex - nominalBase);
        var demandIncome = demandCalibration is null ? referenceIncome : referenceIncome * deflator;
        // The observed basket is consumption, not income. Compare disposable income with its
        // own benchmark and pass part of a temporary change through to desired purchases.
        var incomeRatio = demandIncome > 0 && past is not null ? past.HouseholdIncome / demandIncome : 1;
        var demand = Math.Clamp(demandCalibration is null ? incomeRatio : 1 + 0.35 * (incomeRatio - 1), 0.1, 2);
        demand *= (authority?.EconomyReport?.DemandFactor ?? 1) * (authority?.Society?.Consumption ?? 1);
        var reducedRate = (assessment?.ReducedRate ?? 0) * (1 - contracted);
        var salesRate = assessment == null ? salesTaxRate * Economy.TaxCollection :
            assessment.StandardRate * (1 - contracted) + reducedRate;
        // A specific excise per physical unit, independent of changes in
        // retail prices. Only the industrial portion contains taxed goods.
        var unitExcise = (assessment?.Excise ?? 0) * (1 - contracted);
        var effectiveSalesTax = salesRate;

        // Energy and the staple crop have first claim on the household budget.
        var harvest = staple?.Harvest ?? (month.Month == SeasonalHarvestShortfall.HarvestMonth ? 12.2 * (1 - seasonalHarvestLoss) : 0);
        var foodDemand = staple?.Demand ?? 1;
        var foodImports = staple?.Imports ?? 0;
        var foodExports = staple?.Exports ?? 0;
        var foodAvailable = old.FoodStock + harvest + foodImports - foodExports + foodAid.Received - foodAid.Sent;
        // Retailers recover part of collected duties through domestic prices.
        // Foreign invoices and trade balances remain exclusive of customs revenue.
        var passThrough = assessedDuty > 0 ? .60 * (taxes?.Customs ?? 0) / assessedDuty : 0;
        var foodPrice = FoodPrice(old, exchangeRate, staple)
            + passThrough * industrialTrade.FoodDuty / Math.Max(.001, Math.Max(foodDemand, foodImports));
        foodPrice *= 1 + (hunger?.InformalPremium ?? 0);
        if (authority?.EconomyReport?.Links?.Defence is { Rationing: > 0 } allocation)
        {
            var shortfall = Math.Clamp(1 - foodAvailable / Math.Max(.001, foodDemand), 0, 1);
            foodPrice *= 1 - .12 * allocation.Rationing + shortfall * allocation.BlackMarket;
        }
        var controls = authority?.CivicAccess;
        var system = authority?.PublicAffairs?.Production;
        var priority = authority?.PublicAffairs?.EconomicPolicy?.Priority;
        var directive = system?.Planning ?? controls?.Planning ?? 0;
        // A subsidised ration and a market basket share the same physical supply.
        // Price controls affect the retail margin, never the invoice paid to the supplier.
        if (controls is { Rationing: > 0 } && staple is { } quote)
        {
            var floor = quote.TradePriceUsd * exchangeRate;
            var missing = Math.Clamp(1 - foodAvailable / Math.Max(.001, foodDemand), 0, 1);
            foodPrice = Math.Max(floor, foodPrice * (1 - .32 * controls.Rationing +
                missing * controls.InformalShare * controls.ExchangePremium));
        }
        var foodTradePrice = staple is { } market ? market.TradePriceUsd * exchangeRate : foodPrice;
        var donatedConsumption = Math.Clamp(foodAid.Received, 0, Math.Max(0, Math.Min(foodAvailable, foodDemand)));
        var foodPurchased = Math.Max(0, Math.Min(foodAvailable, foodDemand) - donatedConsumption);
        // Tickets and travel already cleared. The same cash cannot pay for food.
        var foodBudget = usesMoney ? Math.Max(0, householdResources - householdEnergyBill - travelSpending) / foodPrice : 0;
        if (usesMoney) foodPurchased = Math.Min(foodPurchased, foodBudget);
        FoodAccess? foodAccess = null;
        double pantry = 0;
        if (usesMoney && calibratedMarket && staple.HasValue && authority != null && foodDemand > 0)
        {
            var domestic = old.FoodStock - (past?.Food?.ImportedStock ?? 0) + harvest - foodExports - foodAid.Sent;
            var own = .48 * (RuralProfile.For(authority.Id)?.Smallholders ?? 0) * (1 - (region.OpeningUrban ?? .3));
            // Household stores form part of domestic inventory. Release only against an
            // actual affordability gap and include the draw in non-market consumption.
            var stock = Math.Min(past?.Food?.HouseholdStock ?? 0, Math.Max(0, domestic));
            var draw = Math.Min(stock, Math.Max(0, foodDemand * (1 - own) - donatedConsumption - foodBudget));
            pantry = Math.Max(0, stock - draw) + .08 * harvest;
            own += draw / foodDemand;
            (foodAccess, foodPurchased) = RuralEconomy.Allocate(authority, foodDemand, foodAvailable, domestic,
                donatedConsumption, foodBudget, own);
        }
        var homeFood = foodAccess?.OwnConsumption ?? 0;
        var imputed = homeFood * foodTradePrice;
        var foodBill = foodPurchased * foodPrice;

        var seasonalTravel = month.Month is >= 6 and <= 8 ? 0.041 : 0.026;
        var industryInvestmentShare = demandCalibration is null ? 1 : Math.Clamp(_industry / (_industry + _services), 0.05, 0.85);
        var retailIndustry = _industry * RetailIndustryShare;
        var retailServices = _services;
        if (demandCalibration is { } openingDemand)
        {
            var industryRoom = Math.Max(0, _industry - targetInvestment * industryInvestmentShare);
            var serviceRoom = Math.Max(0, _services - targetInvestment * (1 - industryInvestmentShare));
            effectiveSalesTax += unitExcise / prices.Industry * industryRoom / Math.Max(1e-10, industryRoom + serviceRoom);
            var basket = Math.Max(0, resources * potential * nominalBase * openingDemand.ConsumptionShare - householdEnergyBill - foodBill - travelSpending);
            retailIndustry = basket * industryRoom / (industryRoom + serviceRoom) / (1 + effectiveSalesTax);
            retailServices = basket * serviceRoom / (industryRoom + serviceRoom) / (1 + effectiveSalesTax);
        }
        HouseholdBudget? groupPlan = null;
        if (calibratedMarket && demandCalibration != null && usesMoney)
        {
            var incomeGain = _opening.PurchasingPower > 0 ? old.PurchasingPower / _opening.PurchasingPower : 1;
            var windfall = Math.Clamp(incomeGain - WindfallRatio, 0, 1);
            demand *= 1 - .065 * maturity * windfall;
            var basketCost = (retailIndustry + retailServices) * (1 + effectiveSalesTax);
            groupPlan = HouseholdBudget.Plan(authority?.EconomyReport?.Households, disposableIncome, openingSavings,
                householdEnergyBill + foodBill + travelSpending, basketCost * demand, old.Employment,
                authority?.EconomyReport?.Funding?.Stress ?? 0, maturity * maturity * (1 - .70 * windfall), renewal);
            if (groupPlan != null && basketCost > 0) demand = groupPlan.Orders / basketCost;
        }
        var goodsOrders = retailIndustry * demand / prices.Industry;
        var serviceOrders = retailServices * demand / prices.Services;
        var plannedRetailBill = (goodsOrders * prices.Industry + serviceOrders * prices.Services) * (1 + salesRate)
            + goodsOrders * unitExcise;
        // Households smooth purchases out of liquid assets. A weak labour
        // market encourages saving. Essential bills retain first claim.
        var spendingLimit = householdResources;
        if (advanced != null)
        {
            var precaution = Math.Clamp(.012 + .22 * (1 - old.Employment) + .05 * localRisk, .01, .09);
            spendingLimit = Math.Min(householdResources, disposableIncome * (1 - precaution)
                + openingSavings * (.04 + .03 * Math.Max(0, 1 - incomeRatio)));
        }
        if (old.District?.Insurance is { } cover)
            spendingLimit = Math.Min(householdResources - cover.Reserve, spendingLimit - cover.Premium);
        // Services change payer, not total output. Unfunded orders are not delivered.
        var contractOrder = contracted * Economy.PublicServiceBudget(resources, old.PriceIndex) * publicFinancing;
        var fees = Math.Min(contractOrder, Math.Max(0, spendingLimit - householdEnergyBill - foodBill - travelSpending));
        var unmet = contractOrder - fees;
        if (contracted > 0)
        {
            var providerWages = publicWages * contracted;
            publicWages -= providerWages;
            serviceWages += Math.Min(providerWages, fees);
            var lostPay = Math.Max(0, providerWages - fees);
            disposableIncome -= lostPay;
            householdResources -= lostPay;
            spendingLimit -= fees + lostPay;
            government -= contractOrder;
        }
        var affordableShare = plannedRetailBill > 0 ?
            Math.Clamp((spendingLimit - householdEnergyBill - foodBill - travelSpending) / plannedRetailBill, 0, 1) : 0;
        var postponed = Math.Clamp(-(adjustment?.ExpectedInflation ?? 0) * 2, 0, .06);
        goodsOrders *= affordableShare * (1 - postponed);
        serviceOrders *= affordableShare;

        var rateChange = credit is { } offered ? offered.LendingRate - offered.ReferenceRate : policyRate - referenceRate;
        var plannedInvestment = targetInvestment * potential * nominalBase;
        // The public share finances actual replacement equipment only after
        // satisfying contracts already issued for named works in this region.
        var namedWorks = publicConstructionBudget;
        publicConstructionBudget = Math.Max(namedWorks, Math.Min(plannedInvestment * .32,
            renewalShare * resources * Economy.ProcurementIndex(old.PriceIndex)));
        var energyOrders = energyEquipmentShare > 0 && region.IndustrialEnergy > 0
            ? Math.Min(resources * energyEquipmentShare, Math.Max(0, .4 * plannedInvestment - publicConstructionBudget))
            : 0;
        publicConstructionBudget += energyOrders;
        // District investment grants are restricted deposits. Delivery, not
        // a signed contract, pays for equipment. Stage a large backlog so
        // resumed funding cannot claim an entire industry's output at once.
        var grantBalance = grant.Capital + (past?.Expenditure.LocalGrantBalance ?? 0);
        var grantOrders = Math.Min(grantBalance, .20 * resources * old.PriceIndex);
        publicConstructionBudget += grantOrders;
        // Gross fixed capital formation already includes public construction.
        if (demandCalibration is not null) plannedInvestment = Math.Max(0, plannedInvestment - publicConstructionBudget);
        // Excess storage ties up working capital. Physical losses are settled separately.
        var storage = calibratedMarket ? Math.Min(.025, .0015 * Math.Max(0, old.FoodStock / Math.Max(.001, foodDemand) - 6)) : 0;
        var investmentSpending = plannedInvestment * (1 - .16 * (authority?.EconomyReport?.Petroleum?.InvestorRisk ?? 0)) * (1 - storage) * (authority?.Society?.EnterpriseInvestment ?? 1) * (1 - .165 * (authority?.EconomyReport?.Funding?.Stress ?? 0))
            * (1 - investmentRisk) / Math.Pow(materialCost, .10)
            * Math.Clamp(1 - rateChange * 3 - (1 - old.EnergyCoverage) * 0.25, 0.2, 1.3);
        if (authority?.EconomyReport?.Links is { } markets)
        {
            // Firms avoid exposed districts when rebuilding production lines.
            var safe = 1 - 2 * Math.Clamp(old.District?.Damage ?? 0, 0, 1);
            if (markets.Cycle is { } cycle)
                investmentSpending *= 1 + .1 * cycle.Investment - .035 * cycle.CreditScar;
            investmentSpending *= 1 - .18 * markets.Bonds.Crowding + .18 * safe * markets.Defence.Relocated
                - .04 * markets.Bonds.Conflict;
        }
        if (adjustment != null)
            investmentSpending *= Math.Clamp(1 - .045 * precautionary - .024 * adjustment.Stagnation
                - .08 * adjustment.DistressedFirms - .22 * adjustment.OffshoreShare, .8, 1);
        investmentSpending *= (1 - .56 * disruption) * (1 - .24 * (authority?.Politics?.Direction?.Risk ?? 0));
        if (progress?.Course is { } course)
        {
            var reconstruction = (past?.CapitalRecovery?.Unrestored ?? 0) > 0 ? course.Rebuilding : 0;
            investmentSpending *= 1 + .009 * NationalPlanning.Weight(course, "Industry") +
                .12 * reconstruction - .09 * course.ImportStress - .06 * course.Flight;
        }
        if (demandCalibration is null) investmentSpending *= prices.Industry;
        var investmentCreditLimit = 0d;
        var institutionalFundingLimit = 0d;
        if (demandCalibration is { } capitalPlan)
        {
            var savings = Math.Min(investmentSpending * .65, resources * potential * nominalBase * capitalPlan.GrossSavingShare * .82);
            institutionalFundingLimit = Math.Min(investmentSpending, savings + projectFunding);
            investmentCreditLimit = credit is { } terms ? Math.Min(terms.Limit, Math.Max(investmentSpending - institutionalFundingLimit - businessFunds,
                (investmentSpending - institutionalFundingLimit) * terms.Share)) : 0;
            investmentSpending = Math.Min(investmentSpending, businessFunds + institutionalFundingLimit + investmentCreditLimit);
        }
        else if (credit is { } terms)
        {
            var internalFunds = Math.Min(terms.InternalFunds, investmentSpending * (1 - terms.Share));
            investmentSpending = Math.Min(investmentSpending, internalFunds + terms.Limit);
        }
        // Grid and generation orders use part of the existing investment envelope.
        if (power is { Demand: > 0 } && grid is not null && investmentSpending > 0)
        {
            var committed = power.InvestmentUsd * exchangeRate * grid.Demand / power.Demand;
            industryInvestmentShare += (.82 - industryInvestmentShare) * Math.Clamp(committed / investmentSpending, 0, PowerConstruction.InvestmentLimit);
        }
        var technology = (old.TechnologyAdoption?.InUse.Industry ?? old.Technology) / (old.TechnologyReference ?? 1);
        var capitalRatio = referenceCapital > 0 ? Math.Clamp(usableCapital / referenceCapital, 0, 1.5) : 0;
        var capacity = demandCalibration is null ? capitalRatio : Math.Pow(capitalRatio, 0.38) * Math.Pow(potential, 0.62);
        // Contract employees and capital remain in the industrial totals. Only the
        // uncommitted share can also satisfy civilian orders.
        // Local suppliers are exposed to demand in their leading branch.
        if (calibratedMarket && RegionalProfile.Specialization(region.Id) is { } sector &&
            authority?.EconomyReport?.Industries.FirstOrDefault(b => b.Name == sector) is { ValueAdded: > 0 } branch)
        {
            var exposure = Math.Clamp(AmericanState.For(region.Id)?.Concentration ?? 1.5, 1, 4);
            var cluster = Math.Clamp((branch.Medium + 4d * branch.Large) / Math.Max(1, branch.Small)
                * (old.Transport?.MotorwayQuality ?? 50) / 100, 0, 1);
            var shock = Math.Clamp(branch.Demand / branch.ValueAdded - 1, -.4, .4) * .035 * exposure
                + .005 * cluster * Math.Clamp(branch.Profit / branch.ValueAdded, -.5, .5);
            if (sector is "Tourism" or "Finance" or "IT and communications" or "Transport")
                industryInvestmentShare -= shock * industryInvestmentShare * (1 - industryInvestmentShare);
            else capacity *= 1 + shock;
        }
        // Change the mix of orders within the funded envelope.
        if (authority?.Progress?.Council is { } plan)
            industryInvestmentShare = Math.Clamp(industryInvestmentShare + plan.IndustryShift, .05, .95);
        if (system != null)
        {
            investmentSpending *= 1 - .25 * system.CapitalFlight - .08 * system.Diversion;
            var targetMix = priority switch
            {
                "industry" => .88,
                "services" => .16,
                "essentials" => .68,
                _ => industryInvestmentShare
            };
            industryInvestmentShare += directive * (targetMix - industryInvestmentShare);
        }
        var investmentOrders = investmentSpending * industryInvestmentShare / prices.Industry;
        var investmentServiceOrders = investmentSpending * (1 - industryInvestmentShare) / prices.Services;
        var industryCapacity = (1 - .68 * (restrictions?.Industry ?? 0)) * _industry * _capacityFactor * technology * capacity * (1 - productionLoss) * (1 - defense.CapitalShare);
        var industryLaborCapacity = _industry * _capacityFactor * technology * industry.AvailableShare * potential * (1 - defense.LaborShare);
        var energyCapacity = _industry * _capacityFactor * technology * coverage * potential;
        var constructionOrders = publicConstructionBudget / prices.Industry;
        var inventoryTarget = InventoryTargetShare * (calibratedMarket && past is not null
            ? Math.Max(.5 * _industry, past.Production.Industry.RealOutput) : _industry);
        var industryPlan = Math.Max(0, goodsOrders + investmentOrders + constructionOrders + inventoryTarget - openingInventory + industrialTrade.ExportUnits);
        if (directive > 0)
        {
            // The plan sets desired production only. Labour, energy and capital
            // still bind. Unsold goods stay on the physical inventory ledger.
            var hoarding = directive * (system?.Scarcity ?? 0) * (1 - (system?.Quality ?? 0));
            var quota = priority switch { "industry" => 1.12, "services" => .94, _ => 1 };
            var target = Math.Max(0, _industry * potential * quota + inventoryTarget * (1 + hoarding) -
                openingInventory + industrialTrade.ExportUnits);
            industryPlan += directive * (target - industryPlan);
        }
        var manufactured = Math.Min(Math.Min(industryPlan, industryCapacity), Math.Min(industryLaborCapacity, energyCapacity));
        var industrialEnergy = energyCapacity > 0 ? energy.IndustrialUse * (manufactured / energyCapacity) : 0;
        var closingEnergy = energy.ClosingStock + (energy.IndustrialUse - industrialEnergy);
        var industryAvailable = openingInventory - industrialTrade.ExportUnits + manufactured;
        // Signed capital orders compete for scarce deliveries. A larger
        // household basket must not crowd out every replacement machine.
        var goodsReserve = CommittedCapacity(industryAvailable, constructionOrders + investmentOrders,
            demandCalibration?.InvestmentShare ?? 0, renewal);
        if (directive > 0 && priority is "industry" or "essentials")
            goodsReserve += directive * (Math.Min(industryAvailable, constructionOrders + investmentOrders) - goodsReserve);
        var retailGoods = Math.Min(goodsOrders, Math.Max(0, industryAvailable - goodsReserve));
        var constructionGoods = Math.Min(constructionOrders, Math.Max(0, industryAvailable - retailGoods));
        var capitalGoods = Math.Min(investmentOrders, Math.Max(0, industryAvailable - retailGoods - constructionGoods));
        var industryInventory = industryAvailable - retailGoods - constructionGoods - capitalGoods;
        var publicInvestment = Math.Min(publicConstructionBudget, constructionGoods * prices.Industry);
        var publicEquipment = Math.Max(0, publicInvestment - namedWorks);
        var localInvestment = grantOrders > 0
            ? grantOrders * Math.Clamp(publicEquipment / Math.Max(1e-12, publicConstructionBudget - namedWorks), 0, 1)
            : 0;
        var serviceCapacity = ServiceCapacity(old, services, shortage) * (1 - productionLoss) * potential;
        var travelServices = (visitors?.VisitorServiceUnits ?? 0) + (visitors?.PassengerServiceUnits ?? 0);
        var domesticCapacity = Math.Max(0, serviceCapacity - travelServices);
        if (system != null)
            domesticCapacity *= 1 - Math.Min(.15, system.QueueHours / 200 + system.HiddenUnemployment * .15);
        var serviceReserve = CommittedCapacity(domesticCapacity, investmentServiceOrders,
            demandCalibration?.InvestmentShare ?? 0, renewal);
        var residentServices = Math.Min(serviceOrders, domesticCapacity - serviceReserve);
        var capitalServices = Math.Min(investmentServiceOrders, Math.Max(0, serviceCapacity - travelServices - residentServices));
        var providedServices = residentServices + travelServices + capitalServices;
        var investment = capitalGoods * prices.Industry + capitalServices * prices.Services;
        var totalInvestment = investment + publicInvestment;
        var institutionalFunding = Math.Min(institutionalFundingLimit, totalInvestment - publicInvestment);
        var unfundedInvestment = investment - institutionalFunding;
        double? borrowing = credit is { } finance ? demandCalibration is not null
            ? Math.Min(investmentCreditLimit, Math.Max(unfundedInvestment - businessFunds, unfundedInvestment * finance.Share))
            : Math.Min(finance.Limit, Math.Max(investment - finance.InternalFunds, investment * finance.Share)) : null;
        double? businessCash = demandCalibration is null ? null : Math.Max(0, businessFunds - unfundedInvestment + (borrowing ?? 0));
        var tourism = visitors?.Accounts.VisitorValueAdded ?? providedServices * seasonalTravel * prices.Services;
        var visitorTaxes = visitors?.Accounts.VisitorTaxes ?? 0;
        var visitorReceipts = (visitors?.Accounts.VisitorValueAdded ?? 0) + visitorTaxes;
        var operatorReceipts = visitors?.Accounts.PassengerFareRevenue ?? 0;
        var retailRevenue = retailGoods * prices.Industry + residentServices * prices.Services;
        var excise = Math.Max(0, retailGoods * unitExcise);
        var residentTaxes = retailRevenue * salesRate + excise;
        var productTaxes = residentTaxes + visitorTaxes;

        var manufacturing = new SectorAccounts(industry.Jobs, industry.AvailableHours,
            industry.WorkedHours(manufactured, industryLaborCapacity), manufactured * prices.Industry - industrialTrade.ExportDiscount,
            industrialEnergy * energyPrice + (_industry > 0 ? industrialTrade.ImportCost : 0), industryWages, manufactured);
        var privateServices = new SectorAccounts(services.Jobs, services.AvailableHours,
            services.WorkedHours(providedServices, serviceCapacity), providedServices * prices.Services, _industry > 0 ? 0 : industrialTrade.ImportCost, serviceWages,
            providedServices);
        // Utility services already enter final demand. Reclassify electricity at basic
        // prices without adding the export invoice or spilled generation to GDP.
        double electricity = 0;
        if (power is { Demand: > 0, Plants.Length: > 4 } && grid != null &&
            authority != null && (EconomicHistory.Development(authority.Id) != null || EconomicHistory.Emerging(authority.Id) != null || EconomicHistory.Advanced(authority.Id) != null))
        {
            var utility = EconomicHistory.Advanced(authority.Id) != null;
            var fullMix = utility || EconomicHistory.Emerging(authority.Id) != null;
            var generation = fullMix ? power.Generation : power.Plants[4].Output;
            var share = fullMix && power.Generation > 0 ? grid.Generation / power.Generation : grid.Demand / power.Demand;
            var delivered = Math.Max(0, generation - power.Spill) * share;
            electricity = Math.Min(Math.Max(0, privateServices.ValueAdded - travelServices * prices.Services),
                delivered * (utility ? 32 : fullMix ? 17 : 29) * exchangeRate);
            privateServices = privateServices with { GrossOutput = privateServices.GrossOutput - electricity };
        }
        if (fees > 0)
            privateServices = privateServices with
            {
                GrossOutput = privateServices.GrossOutput + fees,
                RealOutput = privateServices.RealOutput + fees / old.PriceIndex
            };
        var production = new ProductionAccounts(manufacturing, privateServices, harvest * foodTradePrice,
            region.EnergyProduction * energyPrice + electricity, government + localServices, productTaxes, defense.Spending + defense.Exports - defense.Imports,
            foodPurchased * (foodPrice - foodTradePrice))
        { RealElectricity = electricity / prices.Services };

        var foodConsumed = foodPurchased + donatedConsumption + homeFood;
        var circulated = foodPurchased + homeFood + foodExports + foodAid.Sent;
        double storageLoss;
        if (old.RuralLand is { } districtStore && month.Year > start.Year)
        {
            var remaining = Math.Max(0, foodAvailable - foodConsumed);
            var store = districtStore.Farm;
            storageLoss = FoodMarket.WarehouseLoss(old.FoodStock, foodDemand, circulated, remaining,
                store.Storage, store.StorageQuality, pantry);
            pantry += Math.Min(Math.Max(0, remaining - storageLoss - pantry), foodDemand * store.Panic * .22);
        }
        else storageLoss = calibratedMarket && staple.HasValue
            ? FoodMarket.StorageLoss(old.FoodStock, foodDemand, circulated) : 0;
        var foodStock = foodAvailable - foodConsumed - storageLoss;
        // Settle local sales at this month's wholesale price. Carry forward
        // unsold imports and aid so a later resale cannot become farm income.
        var outsideFood = (past?.Food?.ImportedStock ?? 0) + foodImports + foodAid.Received;
        var oldImports = past?.Food?.ImportedStock ?? 0;
        var lostImports = Math.Min(storageLoss, Math.Max(0, oldImports - foodPurchased - foodExports - foodAid.Sent));
        var importedStock = Math.Clamp(outsideFood - (foodConsumed - homeFood) - foodExports - foodAid.Sent - lostImports, 0, Math.Max(0, foodStock));
        var localSales = Math.Max(0, foodConsumed - homeFood + foodExports - outsideFood);
        var nextFarmIncome = demandCalibration == null ? 0 : .55 * localSales * foodTradePrice *
            (old.RuralLand is { Farm: var farm } ? PrimarySector.NetFarmReturn(farm.Gate, farm.Cost) : 1);
        var localHouseholdConsumption = retailRevenue + residentTaxes + householdEnergyBill + foodBill;
        var householdConsumption = localHouseholdConsumption + travelSpending + fees;
        // In-kind transfers pass to the recipient on dispatch. Their value
        // moves out of transit inventory on arrival without a second import.
        var aidReceipts = foodAid.ReceivedValueUsd * exchangeRate;
        var aidImports = (foodAid.ReceivedValueUsd + foodAid.TransitChangeUsd) * exchangeRate;
        var aidDispatches = foodAid.SentValueUsd * exchangeRate;
        var donatedConsumptionValue = foodAid.Received > 0 ? aidReceipts * donatedConsumption / foodAid.Received : 0;
        // Record the affected inventory flows and both ends of each gift at a single transaction value.
        var aidInventoryAdjustment = aidImports - donatedConsumptionValue - aidDispatches
            - (foodAid.Received - donatedConsumption - foodAid.Sent) * foodTradePrice;
        // Physical write-offs reduce wealth, outside the purchases and sales in GDP.
        // Title passes at loading. Buying or drawing down cargo in transit
        // changes inventory and the booked import by the same amount.
        var foodTransit = staple?.TransitChange ?? 0;
        var inventoryValueChange = (industryInventory - openingInventory) * prices.Industry
            + (foodStock + storageLoss - old.FoodStock + foodTransit) * foodTradePrice + (closingEnergy - old.EnergyStock) * energyPrice + aidInventoryAdjustment;
        var expenditure = new ExpenditureAccounts(householdConsumption + donatedConsumptionValue + imputed,
            government + defense.Spending, totalInvestment,
            inventoryValueChange, exports * energyPrice + foodExports * foodTradePrice + visitorReceipts + aidDispatches + operatorReceipts + industrialExports + defense.Exports,
            imports * energyPrice + (foodImports + foodTransit) * foodTradePrice + travelSpending + aidImports + industrialTrade.ImportCost + defense.Imports, publicInvestment,
            capitalServices * prices.Services)
        {
            LocalServices = localServices,
            LocalInvestment = localInvestment,
            LocalGrantBalance = grantBalance - localInvestment
        };
        var baseEnergyPrice = EnergyPriceUsd * referenceExchangeRate;
        var realGdp = manufactured + providedServices + harvest * foodBasePrice - industrialTrade.ImportCost / prices.Industry
            + (region.EnergyProduction - industrialEnergy) * baseEnergyPrice + resources * 0.20 * publicFinancing - unmet / old.PriceIndex
            + (retailGoods + residentServices) * salesRate + excise + visitorTaxes / prices.Services + (defense.Spending + defense.Exports - defense.Imports + publicOperatingCost + publicMaintenance + localServices) / old.PriceIndex;
        var depreciation = usableCapital * (CapitalDepreciation + .008 * disruption);
        var damagedCapital = (past?.CapitalRecovery?.Unrestored ?? past?.ConflictCapitalLoss ?? 0) + capitalLoss;
        CapitalRecoveryAccounts? recovery = null;
        if (damagedCapital > 0)
        {
            // Delivered investment replaces depreciation first. In the world simulation,
            // ongoing disruption slows repairs but does not freeze them indefinitely.
            var ceiling = calibratedMarket ? InfrastructureLedger.RepairLimit(old, month, usableCapital + damagedCapital, capitalLoss > 0)
                : capitalLoss > 0 ? 0 : damagedCapital;
            var restored = Math.Min(Math.Min(damagedCapital, ceiling), Math.Max(0, capitalGoods + capitalServices - depreciation));
            // Repairs are a slice of the delivered investment mix at transaction prices.
            var spending = calibratedMarket && restored > 0
                ? investment * (restored / (capitalGoods + capitalServices)) : restored * prices.Industry;
            recovery = new(damagedCapital - restored, restored, spending);
        }
        var industrialOrders = goodsOrders + investmentOrders + constructionOrders + industrialTrade.ExportUnits;
        var serviceDemand = serviceOrders + travelServices + investmentServiceOrders;
        var benchmark = PriceLevel(month, true) * priceLevel;
        // Expectation and imported input mark-ups affect marginal costs. The
        // actual price impulse is applied only once below, after price controls.
        if (memory != null)
            benchmark *= 1 + .6 * memory.ExpectedWages + memory.Markup;
        var localUnitLaborCost = (calibratedMarket ? benchmark * Math.Pow(old.PriceIndex / nominalBase, 0.24) : Math.Pow(old.PriceIndex, 0.4)) /
            Math.Sqrt(Math.Max(0.01, old.Technology / (old.TechnologyReference ?? 1)));
        var tariffCost = passThrough * (industrialTrade.TariffDue + industrialTrade.EnergyDuty) /
            Math.Max(.001, (manufactured + providedServices) * prices.Industry);
        // Currency depreciation already includes the inflation differential.
        // Blend landed dollar prices and local costs instead of applying inflation twice.
        var dollarPrices = MarketDynamics.DollarPrices((month.Year - start.Year) * 12 + month.Month - start.Month);
        // Only a fraction of imported inputs is bought outside the official market.
        var parallelCost = 1 + .5 * (authority?.EconomyReport?.Petroleum?.Informal ?? 0) + .15 * Math.Min(3, crisis?.ParallelPremium ?? 0);
        // Local price indices follow the currency board. Consolidated invoices stay
        // in national units at the current cross rate.
        var exchangeIndex = EconomicHistory.Local(region.Id) != null
            ? 1 : exchangeRate / referenceExchangeRate;
        var importCost = Math.Sqrt(exchangeIndex * dollarPrices * benchmark * parallelCost);
        var landedCost = Math.Min(.25, tariffCost) * benchmark;
        if (grid is not null) landedCost += .055 * (grid.Price - 1) * benchmark;
        var nextPrices = new GoodsPrices(
            calibratedMarket ? CalibratedPrice(prices.Industry, industrialOrders,
                Math.Max(0, industryAvailable + industrialTrade.ExportUnits - inventoryTarget),
                0.75 * localUnitLaborCost + 0.25 * importCost + landedCost, shortage)
                : NextPrice(prices.Industry, industrialOrders, industryAvailable, shortage * 0.02),
            calibratedMarket ? CalibratedPrice(prices.Services, serviceDemand, serviceCapacity / _capacityFactor,
                0.92 * localUnitLaborCost + 0.08 * importCost + .45 * landedCost, shortage * 0.4)
                : NextPrice(prices.Services, serviceDemand, serviceCapacity, shortage * 0.01),
            staple.HasValue ? foodPrice / foodBasePrice : NextPrice(prices.Food, foodDemand, Math.Min(foodDemand, foodAvailable), 0));

        var planning = system?.Prices ?? Math.Max(controls?.Planning ?? 0, authority?.Politics?.Direction?.Controls ?? 0);
        if (planning > 0)
        {
            var fixedShare = planning * (1 - (controls?.InformalShare ?? 0));
            nextPrices = nextPrices with
            {
                Industry = nextPrices.Industry + fixedShare * (prices.Industry - nextPrices.Industry),
                Services = nextPrices.Services + fixedShare * (prices.Services - nextPrices.Services)
            };
        }
        if (system is { PriceShock: > 0 })
            nextPrices = nextPrices with
            {
                Industry = nextPrices.Industry * (1 + system.PriceShock),
                Services = nextPrices.Services * (1 + system.PriceShock)
            };
        if (crisis is { PriceImpulse: > 0 or < 0 })
        {
            var factor = 1 + crisis.PriceImpulse;
            benchmark *= factor;
            nextPrices = nextPrices with { Industry = nextPrices.Industry * factor, Services = nextPrices.Services * factor };
        }
        // Imported household goods are priced in foreign currency. Use
        // the same dollar price level as the imported production inputs.
        var importedBasket = exchangeIndex * (1 + maturity * (dollarPrices - 1));
        var consumerPrices = 0.35 * nextPrices.Industry + 0.40 * nextPrices.Services
            + 0.15 * nextPrices.Food + 0.10 * importedBasket;
        if (grid is not null)
        {
            // Relief has already reached household income via transfers. Include the gross tariff here.
            var gross = grid.Price - (power?.History.LastOrDefault()?.Regulation ?? 0);
            consumerPrices += .045 * (gross - 1) * benchmark;
            consumerPrices = Math.Max(.01, consumerPrices);
        }
        // The small simulated basket overweights currency, wholesale and food price shocks.
        // Anchor the broader consumption basket to the national price level when observed.
        if (calibratedMarket && historical is { Count: > 0 })
        {
            // Keep the basket weights fixed when the observed rates give way to the model.
            consumerPrices += .68 * (benchmark - consumerPrices);
        }
        if (assessment?.Basket != null)
            consumerPrices *= assessment.RetailPriceFactor(1 - contracted, prices.Industry);
        // Payroll follows the labour force. Living standards use all residents present
        // during the period, including children, retirees and displaced households.
        var present = residents ?? region.Population + populationChange;
        if (authority?.EconomyReport?.Merchandise is { } trade)
        {
            var localPrice = trade.Regions.FirstOrDefault(x => x.Region == region.Id)?.Price ?? 1;
            consumerPrices *= 1 + .035 * Math.Clamp(localPrice - 1.07, -.25, .6);
        }
        var purchasingPowerRatio = RealIncomeRatio(disposableIncome + imputed, referenceIncome / potential, consumerPrices,
            region.Population, present);
        var purchases = _opening.PurchasingPower * purchasingPowerRatio;
        var congestion = calibratedMarket ? RegionalBalance.Congestion(old, region.Population) : 0;
        var standard = old.IncomeStandard;
        var incomeEffect = (purchasingPowerRatio - 1) * 40;
        if (calibratedMarket && usesMoney && present > 0)
        {
            // Use the last settled month, including any unpaid public wages.
            double? settledRatio = past != null && _opening.PurchasingPower > 0
                ? old.PurchasingPower / _opening.PurchasingPower : null;
            standard = UpdateIncomeStandard(standard, settledRatio);
            incomeEffect = IncomeSatisfaction(purchasingPowerRatio, standard.Value);
        }
        var satisfaction = Economy.Adjust(old.Satisfaction,
            Math.Clamp(_satisfactionTarget - 12 * (1 - (foodAccess?.Lower ?? 1)) - 6 * congestion + incomeEffect
                - shortage * 11 - 12 * (restrictions?.Households ?? blackout) - 4 * (power?.Poverty ?? 0)
                - 25 * defense.JobShock, 0, 100), 0.42);

        var equipment = capitalGoods + publicEquipment / prices.Industry;
        var installed = equipment + capitalServices;
        CapitalPipeline? pending = null;
        var readyValue = investment;
        if (calibratedMarket)
            (installed, pending, readyValue) = ProductionCapacity.Install(past?.PendingCapital, equipment, capitalServices,
                depreciation, recovery?.Restored ?? 0, prices);
        var accounts = new MonthlyAccounts(month, production, expenditure, realGdp, disposableIncome + donatedConsumptionValue + imputed,
            Math.Max(0, householdResources - householdConsumption), incomeTax, transfers, industryInventory,
            usableCapital + installed - depreciation, depreciation, energy.HouseholdUse, industrialEnergy, nextPrices,
            staple.HasValue || foodAid != default || seasonalHarvestLoss != 0
                ? new FoodAccounts(foodDemand, harvest, foodImports, foodExports, foodConsumed, foodStock, foodPrice, null, foodAid.Received, foodAid.Sent,
                    staple?.Cultivation ?? 1, importedStock, nextFarmIncome, staple?.LastHarvestLoss ?? 0, storageLoss, staple?.IslandReserveMonths ?? 0, foodAccess)
                {
                    HouseholdStock = Math.Min(Math.Min(.35 * foodDemand, pantry), Math.Max(0, foodStock - importedStock)),
                    InTransit = staple?.InTransit ?? 0
                }
                : null,
            visitors?.Accounts, foodDemand > 0 ? foodConsumed / foodDemand : null, defense.Personnel, conflictLoss, recovery, borrowing,
            defense.RecoveringWorkers, defense.VeteranBenefits, _householdEnergy?[month.Month - 1],
            pensionPayments, publicMaintenance, payrollContributions, publicWages, businessCash, institutionalFunding, industrialExports, industrialTrade.ImportCost, availableWorkers, BusinessTaxes: taxes)
        {
            DisasterCapitalLoss = naturalLoss,
            PendingCapital = pending,
            InsuredPensions = insuredPensions,
            CapitalRenewal = publicEquipment,
            EnergyEquipment = energyOrders > 0
                ? energyOrders * Math.Clamp(publicEquipment / Math.Max(1e-12, publicConstructionBudget - namedWorks), 0, 1)
                : 0,
            IndustrialEnergySaving = past?.IndustrialEnergySaving is > 1e-6 and { } saved ? .99 * saved : 0,
            InstalledInvestment = publicInvestment - publicEquipment + readyValue,
            ReducedTax = retailRevenue * reducedRate,
            Excise = excise,
            UnpaidTax = unpaidTax,
            RecoveredTax = recoveredTax,
            EarningsRelief = taxRelief,
            // A late wage shortfall can leave earlier commitments unpaid.
            UnpaidPurchases = bills - repaid + (usesMoney ? Math.Max(0, householdConsumption - householdResources) : 0),
            SupplierCredit = supplierDebt - refinance,
            ContractOrders = contractOrder,
            ContractServices = fees,
            QuintileExpenses = groupPlan?.Settle(retailRevenue + residentTaxes + fees, donatedConsumptionValue + imputed) ?? default,
            ProductionEntitlement = entitlement + distribution,
            DistributableDividends = calibratedMarket ? Math.Max(0, dividends) : 0
        };

        var employment = availableWorkers > 0 ? (industry.Jobs + services.Jobs + defense.Personnel) / availableWorkers : 0;
        return new(old.Id, closingEnergy, coverage, imports, exports, employment,
            purchases, satisfaction, consumerPrices, production.Gdp, realGdp, expenditure.Gdp,
            old.Technology, foodStock, old.EducationCoverage, old.HealthCoverage, tourism, null, accounts,
            TechnologyReference: old.TechnologyReference)
        {
            // Diplomatic review runs before the public month-end demographic update.
            Faith = old.Faith,
            Communities = old.Communities,
            Recreation = old.Recreation,
            RuralLand = old.RuralLand is { } district && staple is { } meal ? district with
            {
                Farm = district.Farm with
                {
                    Fish = meal.Fish,
                    Animals = meal.Animals,
                    Crops = Math.Max(0, meal.Harvest - meal.Fish - meal.Animals),
                    StockReserve = Math.Min(Math.Max(0, foodStock - pantry), meal.Demand * district.Farm.TargetStock / 30)
                }
            } : old.RuralLand,
            IncomeStandard = standard
        };
    }

    private static readonly double ExpectationsAdjustment = 1 - Math.Pow(.5, 1d / 48);

    // A lasting improvement still matters, but over time households
    // compare most of a change to the standard they have grown used to.
    // Use the previous standard for this month. A one-off windfall cannot
    // reset it, and persistent hardship cannot erase the basic shortfall.
    internal static double UpdateIncomeStandard(double? previous, double? settled)
    {
        var standard = Math.Max(1, previous ?? 1);
        if (settled == null) return standard;
        var observed = Math.Clamp(settled.Value, 1, 2 * standard);
        return standard + ExpectationsAdjustment * (observed - standard);
    }

    private const double WindfallRatio = 1.15;
    internal static double IncomeSatisfaction(double ratio, double standard)
    {
        // Preserve the same basic gain as the household budget. Only
        // persistent windfalls beyond it can raise the reference basket.
        // A fresh rise still matters in full against the previous basket.
        if (standard <= WindfallRatio) return 40 * (ratio - 1);
        var expected = standard / WindfallRatio;
        var established = Math.Clamp(ratio, 1, expected);
        return 40 * (.3 * (ratio - 1) / established + .7 * (ratio / expected - 1));
    }

    internal static double RealIncomeRatio(double income, double reference, double prices, long opening, long residents) =>
        residents <= 0 ? 0 : income / reference / prices * opening / residents;

    private double OpeningSavings(CountryState? country) =>
        region.MonthlyOutputMillions * (calibratedMarket && country != null && EconomicHistory.Advanced(country.Id) != null
            ? 3 * (demandCalibration?.ConsumptionShare ?? .6) : .5);

    private double Workforce(long populationChange) => _workers * (1 + (double)populationChange / region.Population);

    private double Potential(DateOnly month) => demandCalibration is { } demand
        ? OpeningPotential(demand, (month.Year - start.Year) * 12 + month.Month - start.Month) : 1;

    internal static double ExtractionMultiplier(OpeningDemandCalibration demand, double production)
    {
        if (demand.OpeningOilTwh <= 0 || demand.OilExpansion <= 0) return 1;
        // The export share and financing already constrain the capacity ramp.
        // Do not apply those discounts a second time to realised extra volume.
        var extra = Math.Clamp(production / demand.OpeningOilTwh - 1.04, 0, 2.5);
        return 1 + .8 * Math.Sqrt(demand.OilExpansion) * extra;
    }

    internal static double OpeningPotential(OpeningDemandCalibration demand, int elapsedMonths)
    {
        var years = Math.Clamp(elapsedMonths, 0, 60) / 12d;
        // The impulse fades to zero by the end of the opening window, without a level jump.
        return Math.Pow(1 + demand.PotentialGrowth, years) *
            Math.Pow(1 + demand.OpeningCycle, years * (1 - years / 10));
    }

    private double LocalHiring(CountryState? authority, DateOnly month, double shortage)
    {
        if (!calibratedMarket || authority is null) return 0;
        var years = (month.Year - start.Year) + (month.Month - start.Month) / 12d;
        if (authority.EconomyReport?.Labour is { Residents: { } cohorts } labour)
        {
            var contracted = cohorts.ContractWorkers / Math.Max(1, labour.Workforce);
            var vacancies = labour.Vacancies / Math.Max(1, labour.Workforce);
            var response = Math.Clamp(contracted * (.013 + .25 * vacancies) * (1 - shortage), 0, .018);
            return response * Math.Clamp(labour.Unemployed / Math.Max(1, labour.Workforce) / .012, .15, 1);
        }
        // Some displaced workers switch to subsistence and casual work.
        // Count them once as employed. Lower productivity applies even when
        // open unemployment does not rise with the fall in real earnings.
        if (authority.Progress is { FarmDisruption: > 0 } farms)
            return .014 * farms.FarmDisruption * (1 - shortage);
        var oil = authority.EconomyReport?.Petroleum;
        var disruption = oil == null ? 0 : .006 * oil.InvestorRisk + .038 * oil.Stress + (oil.StrikeMonths > 0 ? .08 : 0);
        // Long-running vacancies and expanding services absorb some of the
        // opening slack. Matching falls during shortages and contractions.
        var matching = 0d;
        if (years > 5 && authority.Development is { } development)
        {
            var slack = Math.Clamp(.965 - development.Observation.Employment, 0, .10);
            var access = Math.Clamp(1 + 6 * Math.Min(0, authority.EconomyReport?.AnnualGrowth ?? 0)
                - 2 * shortage - (authority.EconomyReport?.Funding?.Stress ?? 0), 0, 1);
            matching = (.72 + .12 * NationalReviewModel.Policy(authority, "Households")) * slack * access * (.55 + .45 * development.Education) *
                Math.Clamp((years - 5) / 10, 0, 1);
        }
        var demand = authority.EconomyReport is { } report
            ? Math.Clamp(1.5 * (report.AnnualGrowth ?? 0) + 1.5 * report.Labour.Vacancies / Math.Max(1, report.Labour.Workforce)
                - (report.Funding?.Stress ?? 0), 0, .8) : 0;
        // A recovery in commodity receipts supports local hiring only
        // where there is slack and the proceeds can pay domestic suppliers.
        if (authority.EconomyReport is { ExportCycle: { } cycle } exporter && authority.Development is { } economy)
        {
            var receipts = Math.Clamp(exporter.External.ExportsUsd / Math.Max(.001, economy.Observation.NominalOutputUsd), 0, 1);
            var access = Math.Clamp(1 - cycle.Risk - (exporter.Funding?.Stress ?? 0), 0, 1);
            demand += .85 * receipts * cycle.Exposure * access * Math.Clamp(1 + cycle.CommodityCycle, 0, 1);
        }
        var friction = authority.EconomyReport is { } market
            ? Math.Min(1, AlpineEconomy.Fees(authority) / .025) * AlpineEconomy.Matching(region, market) : 0;
        var rebound = RegionalBalance.RecoveryHiring(demand, _opening.Employment, years, shortage);
        if (authority.EconomyReport?.Links?.Cycle is { } cycleMemory)
            rebound -= .016 * cycleMemory.SalesPressure + .012 * cycleMemory.SkillLoss;
        return Math.Max(matching, rebound) - disruption - friction
            + RegionalBalance.EmployerShock(region.Id, authority.EconomyReport);
    }

    private Labor PlanServiceLabor(RegionState old, double shortage, double workers, double hiringAdjustment) =>
        Hire(workers * (1 - _industryJobs), old.Accounts?.Production.Services.Jobs, old.Employment,
            _opening.Employment + hiringAdjustment + (calibratedMarket ? RegionalBalance.SeasonalJobs(old) : 0) - shortage * 0.02 + LaborDemand(old.Accounts?.Production.Services),
            0.26, _services, _workers * (1 - _industryJobs), old, false);

    private Labor PlanIndustryLabor(RegionState old, double shortage, double workers, double jobShock, double hiringAdjustment) =>
        Hire(workers * _industryJobs, old.Accounts?.Production.Industry.Jobs, old.Employment,
            _opening.Employment + hiringAdjustment - shortage * 0.26 - jobShock - .45 * InfrastructureLedger.Industry(old) + LaborDemand(old.Accounts?.Production.Industry),
            0.52, _industry, _workers * _industryJobs, old, true);

    private double LaborDemand(SectorAccounts? prior)
    {
        if (!calibratedMarket || prior is not { AvailableHours: > 0 }) return 0;
        var utilisation = prior.WorkedHours / prior.AvailableHours;
        var hiring = Math.Clamp((utilisation - .75) * .085, -.06, .02);
        // At very high employment it takes time to match vacancies to local skills.
        // Slack amplifies separations. Tight markets absorb this friction again.
        if (AmericanState.For(region.Id) is { } local)
        {
            var tight = Math.Clamp((.08 - local.Jobless) / .04, 0, 1);
            // Do not treat all idle hours as layoffs. Bound the adjustment even in a shutdown.
            hiring -= tight * Math.Clamp(1 - utilisation, 0, .22) * .145;
        }
        // Where local unemployment is measured, employers can tap part of the regional
        // labour reserve. Weak demand or limited training reduces the number of matches.
        if (RegionalProfile.For(region.Id)?.Unemployment != null)
        {
            var reserve = Math.Max(0, .93 - _opening.Employment);
            var access = Math.Clamp((region.OpeningTechnology - .8) / .16, 0, 1);
            var participationGap = Math.Clamp((.5 - _opening.LaborForceShare) / .08, 0, 1);
            hiring += .55 * reserve * access * participationGap * _opening.EducationCoverage *
                Math.Clamp((utilisation - .45) / .32, 0, 1);
        }
        return hiring;
    }

    private double FoodPrice(RegionState old, double exchangeRate, FoodSupply? staple) =>
        staple is { } supplied ? supplied.UnitPriceUsd * exchangeRate * (old.Community?.Autonomy?.CostIndex ?? 1)
            : region.MonthlyOutputMillions * HarvestPrice * (old.Accounts?.NextPrices.Food ?? old.PriceIndex);

    // Firms that are integrated into supply chains pre-finance more of their
    // investment before declaring dividends. Cash already on hand counts
    // towards the same budget, so a fully funded firm pays out the surplus.
    internal static double RetainedEarnings(double profit, double cash, double investment,
        double deleveraging, double integration)
    {
        var share = Math.Clamp(.52 + .15 * deleveraging + .35 * integration, 0, 1);
        var gap = Math.Max(0, investment * (1 + .6 * deleveraging) - cash);
        return Math.Min(profit * share, gap);
    }

    internal static double CommittedCapacity(double available, double orders, double share, double renewal) =>
        Math.Min(Math.Max(0, orders), Math.Max(0, available) * Math.Clamp(share, 0, .35) * renewal);

    private double Renewal(DateOnly month) => calibratedMarket
        ? Math.Clamp(((month.Year - start.Year - 25) * 12 + month.Month - start.Month) / 144d, 0, 1) : 0;

    // Persistent losses cannot finance the same wage offers indefinitely.
    // In regions with surplus deposits, renegotiate from realised private
    // value added, limiting the cut in existing contracts to 1.5% a month.
    internal static double PayrollAdjustment(MonthlyAccounts? accounts, double proposed, double renewal)
    {
        if (accounts is null || proposed <= 0 || renewal <= 0 || accounts.HouseholdSavings <= 12 * proposed) return 1;
        var sectors = accounts.Production;
        var previous = sectors.Industry.Wages + sectors.Services.Wages;
        var proceeds = sectors.Industry.ValueAdded + sectors.Services.ValueAdded + sectors.FoodDistribution;
        if (previous <= 0 || previous <= proceeds) return 1;
        var feasible = Math.Max(.985 * previous, .9 * proceeds);
        var liquid = Math.Clamp((accounts.HouseholdSavings / proposed - 12) / 24, 0, 1);
        return 1 - renewal * liquid * Math.Clamp(1 - feasible / proposed, 0, .95);
    }

    private static double ProductionHiring(CountryState? c) => c?.PublicAffairs?.Production is { } o
        ? .35 * o.HiddenUnemployment - .25 * o.Displacement : 0;

    private static double NegotiatedPay(CountryState? c) => c?.PublicAffairs?.Production is { } o
        ? 1 + .035 * (o.Bargaining - .25) * (1 - o.Planning) + o.Planning * (.45 - o.LabourShare) * .04 : 1;

    private double WageScale(RegionState old, double nominalBase) => Math.Sqrt(old.Technology / (old.TechnologyReference ?? 1)) *
        (calibratedMarket ? nominalBase * Math.Pow(old.PriceIndex / nominalBase, 0.4) : Math.Pow(old.PriceIndex, 0.4)) * 0.71 * _wageMultiplier;

    private double PriceLevel(DateOnly month, bool throughClose)
    {
        if (!calibratedMarket) return 1;
        var elapsed = Math.Max(0, (month.Year - start.Year) * 12 + month.Month - start.Month + (throughClose ? 1 : 0));
        var level = 1d;
        for (var year = start.Year; elapsed > 0 && year <= start.Year + 5; year++)
        {
            var span = Math.Min(elapsed, year == start.Year ? 13 - start.Month : 12);
            var observed = year == start.Year ? region.OpeningInflation ?? 0 : historical?.FirstOrDefault(item => item.Year == year)?.Inflation;
            // Wage agreements signed at opening roll off, even in the absence
            // of later observations. Carry only the extreme component, with
            // the same decay for deflation and very high inflation everywhere.
            var initial = region.OpeningInflation ?? .02;
            var residue = Math.Clamp(initial - .12, 0, .6) + Math.Clamp(initial, -.08, 0);
            var carry = .02 + .35 * residue * Math.Pow(.35, year - start.Year - 1);
            level *= Math.Pow(1 + Math.Clamp(observed ?? carry, -0.15, 1.0), span / 12d);
            elapsed -= span;
        }
        // The opening calibration has ended. The price and payroll bases
        // follow the same domestic trend, without replaying crisis impulses.
        return level * MarketDynamics.Indexation(priceTrend, elapsed);
    }

    private struct ContributionCuts
    {
        public double Public { get; set; }
        public double Industry { get; set; }
        public double Services { get; set; }

        public readonly double Relief(double rate, double civil, double industry, double services) =>
            Math.Min(rate, Public) * civil + Math.Min(rate, Industry) * industry + Math.Min(rate, Services) * services;
    }

    // Each region uses its own payroll. Transport is part of private services.
    private static double WorkplaceTerms(CountryState? country, DateOnly month, ref Labor industry, ref Labor services,
        out ContributionCuts reductions)
    {
        reductions = default;
        if (country?.PublicAffairs is not { Unions.Length: > 0 } life) return 0;
        double publicChange = 0, servicesPay = 0, absence = 0, payChange = 0;
        foreach (var b in life.Unions)
        {
            if (b.Contract is { Kind: "levy" } cut && cut.Until > month && b.Payroll > 0)
            {
                var reduction = Math.Min(IndustrialRelations.Rate(cut, month), cut.LastPaid / b.Payroll);
                if (b.Sector == "public") reductions.Public = reduction;
                else if (b.Sector == "industry") reductions.Industry = reduction;
                else reductions.Services += reduction * b.Payroll;
            }
            var missing = IndustrialRelations.LostTime(b, month);
            var wages = IndustrialRelations.Wage(b, month) - b.Absent;
            if (b.Sector == "public") publicChange = wages;
            else if (b.Sector == "industry") industry = Apply(industry, missing, wages);
            else
            {
                servicesPay += b.Payroll;
                absence += missing * b.Payroll;
                payChange += wages * b.Payroll;
            }
        }
        if (servicesPay > 0) services = Apply(services, absence / servicesPay, payChange / servicesPay);
        if (servicesPay > 0) reductions.Services /= servicesPay;
        return publicChange;

        static Labor Apply(Labor l, double loss, double wages) => l with
        {
            AvailableHours = l.AvailableHours * (1 - loss),
            AvailableShare = l.AvailableShare * (1 - loss),
            WageBase = l.WageBase * (1 + wages)
        };
    }

    private double PublicPayroll(RegionState old, double financing, CountryState? authority, double? payShare) => civilPurchasesShare.HasValue
        ? Economy.PublicServiceBudget(region.MonthlyOutputMillions, old.PriceIndex) * financing *
            (payShare ?? authority?.PublicAccounts?.Law.WageShare ?? Economy.PublicWageShare) : 0;

    private (double Paid, double Unpaid, double Recovered, double Relief) WageTax(double baseline, double payroll, RevenuePlan plan)
    {
        var gross = baseline / Economy.TaxCollection;
        var assessed = Math.Clamp(gross * plan.Liability, 0, payroll * .55);
        var income = assessed * plan.Collection;
        var recovered = plan.Garnish(region.MonthlyOutputMillions, payroll - income, 0).Households;
        return (income + recovered, assessed - income, recovered, gross * plan.Relief);
    }

    private static double IncomeTax(double payroll, double rate, double taxBaseRatio) =>
        payroll * taxBaseRatio * rate * Economy.TaxCollection;

    private double ServiceCapacity(RegionState old, Labor services, double shortage) =>
        _services * _capacityFactor * ((old.TechnologyAdoption?.InUse.Services ?? old.Technology) / (old.TechnologyReference ?? 1)) *
        services.AvailableShare * (1 - shortage * 0.04);

    private static double NextPrice(double price, double demand, double supply, double costChange)
    {
        var volume = Math.Max(demand, supply);
        var pressure = volume > 0 ? (demand - supply) / volume : 0;
        return price * (1 + Math.Clamp(pressure * 0.20 + costChange * 0.30, -0.15, 0.15));
    }

    private static double CalibratedPrice(double price, double demand, double supply, double unitCost, double disruption)
    {
        var volume = Math.Max(demand, supply);
        var pressure = volume > 0 ? (demand - supply) / volume : 0;
        var target = unitCost * (1 + 0.22 * pressure + 0.08 * disruption);
        return price * (1 + Math.Clamp(0.24 * (target / price - 1), -0.075, 0.075));
    }

    private Labor Hire(double workforce, double? previousJobs, double openingEmployment, double target,
        double adjustment, double referenceOutput, double referenceWorkforce, RegionState old, bool industry)
    {
        if (workforce == 0)
        {
            return default;
        }

        if (previousJobs is { } confirmed && old.Accounts is { LaborForce: > 0 } settled &&
            openingEmployment != settled.EmployedPeople / settled.LaborForce.Value)
        {
            // A change since the last close is a change in starting jobs,
            // not a revision of last month's hours, pay or tax receipts.
            var civilians = settled.LaborForce.Value - settled.DefensePersonnel;
            var employed = settled.Production.Industry.Jobs + settled.Production.Services.Jobs;
            var delta = openingEmployment * settled.LaborForce.Value - settled.EmployedPeople;
            if (delta < 0 && employed > 0)
                previousJobs = confirmed * Math.Max(0, 1 + delta / employed);
            else if (delta > 0 && civilians > employed)
            {
                var positions = civilians * (industry ? _industryJobs : 1 - _industryJobs);
                previousJobs = confirmed + Math.Max(0, positions - confirmed) * Math.Min(1, delta / (civilians - employed));
            }
        }
        var jobs = Math.Min(workforce, Economy.Adjust(previousJobs ?? openingEmployment * workforce, Math.Max(0, target) * workforce, adjustment));
        var hoursPerJob = region.Labor?.MonthlyHoursPerJob ?? HoursPerJob;
        var referenceHours = region.Labor?.ReferenceMonthlyHoursPerJob ?? hoursPerJob;
        var availableHours = jobs * hoursPerJob;
        var utilization = availableHours / (referenceWorkforce * _opening.Employment * referenceHours);
        var hourly = 1d;
        if (calibratedMarket && demandCalibration is { InvestmentShare: > 0 } plan && old.Accounts is { } accounts)
        {
            var capital = accounts.ProductiveCapital * CapitalDepreciation / (region.MonthlyOutputMillions * plan.InvestmentShare);
            hourly = ProductionCapacity.HourlyFactor(industry, capital, utilization, old.EducationCoverage - _opening.EducationCoverage);
        }
        return new(jobs, availableHours, utilization * hourly, referenceOutput * utilization * (1 + .5 * (hourly - 1)));
    }

    private readonly record struct Labor(double Jobs, double AvailableHours, double AvailableShare, double WageBase)
    {
        public double WorkedHours(double output, double capacity) => capacity > 0
            ? AvailableHours * Math.Clamp(output / capacity, 0, 1) : 0;
    }
}
