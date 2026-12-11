using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class RegionalEconomy(RegionDefinition region, double referenceExchangeRate, OpeningStatistics? opening,
    bool seasonalHouseholdEnergy, double referencePayrollContributionRate, bool calibratedMarket, double? civilPurchasesShare)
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
    private readonly double _industry = region.MonthlyOutputMillions * 0.77 * region.IndustrialShare;
    private readonly double _services = region.MonthlyOutputMillions * 0.77 * (1 - region.IndustrialShare);
    private readonly OpeningStatistics _opening = opening ?? OpeningStatistics.Default;
    private readonly double _workers = region.Population * (opening ?? OpeningStatistics.Default).LaborForceShare;
    private readonly double _industryJobs = region.Labor?.IndustrialJobShare ?? region.IndustrialShare;
    private readonly double _wageMultiplier = region.Labor?.WageMultiplier ?? 1;
    private readonly double _satisfactionTarget = opening?.Satisfaction ?? 67;

    public RegionState Create(double foodStock) => new(region.Id, region.OpeningEnergyStock, 1, 0, 0,
        _opening.Employment, _opening.PurchasingPower, _opening.Satisfaction, 1, region.MonthlyOutputMillions,
        region.MonthlyOutputMillions, region.MonthlyOutputMillions, 1, foodStock, _opening.EducationCoverage,
        _opening.HealthCoverage, 0, null);

    public double HouseholdEnergyDemand(int month) => _householdEnergy?[month - 1] ?? region.EssentialEnergy;

    public EnergyBalance AllocateEnergy(RegionState old, int month, double imports, double exports) =>
        Economy.AllocateEnergy(old.EnergyStock, region.EnergyProduction, imports, exports,
            HouseholdEnergyDemand(month), region.IndustrialEnergy);

    private static double[] SeasonalEnergyDemand(RegionDefinition region)
    {
        var latitude = Math.Abs(region.Latitude);
        var heating = Math.Clamp((latitude - 22) / 38, 0, 1);
        var cooling = Math.Clamp(1 - latitude / 62, 0, 1);
        var offset = region.Latitude < 0 ? 6 : 0;
        var demand = new double[12];
        for (var month = 0; month < demand.Length; month++)
        {
            var season = (month + offset) % demand.Length;
            demand[month] = region.EssentialEnergy * (1 + (HeatingByMonth[season] * heating + CoolingByMonth[season] * cooling) / 100);
        }
        return demand;
    }

    public (double Services, double Funding) AssessTravel(RegionState old, EnergyBalance energy,
        double exchangeRate, double incomeTaxRate, double taxBaseRatio, FoodSupply? staple, DefenseAllocation defense = default,
        FoodAidAllocation foodAid = default, double productionLoss = 0, long populationChange = 0, double pensionPayments = 0,
        double payrollContributionRate = 0, double flexibleTransfers = 1, double publicFinancing = 1)
    {
        var shortage = 1 - energy.IndustrialCoverage(region.IndustrialEnergy);
        var civilianWorkers = Math.Max(0, Workforce(populationChange) - defense.Personnel - defense.RecoveringWorkers);
        var industry = PlanIndustryLabor(old, shortage, civilianWorkers);
        var services = PlanServiceLabor(old, shortage, civilianWorkers);
        var payroll = (industry.WageBase + services.WageBase) * WageScale(old) + defense.Payroll + PublicPayroll(old, publicFinancing);
        var incomeTax = IncomeTax(payroll, incomeTaxRate, taxBaseRatio);
        var savings = old.Accounts?.HouseholdSavings ?? region.MonthlyOutputMillions * 0.5;
        // The lower bound excludes uncertain dividends and protects the full staple requirement.
        var available = savings + payroll - incomeTax - payroll * payrollContributionRate +
            Math.Max(region.MonthlyOutputMillions * 0.03 * flexibleTransfers, pensionPayments) + defense.VeteranBenefits
            - energy.HouseholdUse * EnergyPriceUsd * exchangeRate
            - Math.Max(0, (staple?.Demand ?? 1) - foodAid.Received) * FoodPrice(old, exchangeRate, staple);
        return (ServiceCapacity(old, services, shortage) * (1 - productionLoss), Math.Max(0, available));
    }

    public RegionState Close(RegionState old, DateOnly month, double imports, double exports,
        double exchangeRate, double policyRate, double referenceRate,
        double incomeTaxRate, double referenceIncomeTaxRate, double taxBaseRatio, double salesTaxRate, FoodSupply? staple,
        EnergyBalance? allottedEnergy, TourismAllocation? visitors, double publicFinancing = 1, bool hasState = true,
        bool usesMoney = true, DefenseAllocation defense = default, FoodAidAllocation foodAid = default, double investmentRisk = 0,
        double productionLoss = 0, long populationChange = 0, double capitalDamageShare = 0, InvestmentCredit? credit = null,
        double seasonalHarvestLoss = 0, double publicConstructionBudget = 0, double publicOperatingCost = 0,
        double pensionPayments = 0, double publicMaintenance = 0, double payrollContributionRate = 0, double flexibleTransfers = 1)
    {
        var energyPrice = EnergyPriceUsd * exchangeRate;
        var foodBasePrice = staple is { } traded ? traded.ReferencePriceUsd * referenceExchangeRate
            : region.MonthlyOutputMillions * HarvestPrice;
        var energy = allottedEnergy ?? AllocateEnergy(old, month.Month, imports, exports);
        var coverage = energy.IndustrialCoverage(region.IndustrialEnergy);
        var shortage = 1 - coverage;
        var past = old.Accounts;
        var prices = past?.NextPrices ?? new GoodsPrices(old.PriceIndex, old.PriceIndex, old.PriceIndex);
        var openingInventory = past?.IndustryInventory ?? _industry * InventoryTargetShare;
        var referenceCapital = _industry * (1 - RetailIndustryShare) / CapitalDepreciation;
        var openingCapital = past?.ProductiveCapital ?? referenceCapital;
        var capitalLoss = openingCapital * capitalDamageShare;
        var usableCapital = openingCapital - capitalLoss;
        var resources = region.MonthlyOutputMillions;

        var availableWorkers = Math.Max(0, Workforce(populationChange) - defense.RecoveringWorkers);
        var civilianWorkers = Math.Max(0, availableWorkers - defense.Personnel);
        var industry = PlanIndustryLabor(old, shortage, civilianWorkers);
        var services = PlanServiceLabor(old, shortage, civilianWorkers);

        var wageScale = WageScale(old);
        var industryWages = industry.WageBase * wageScale;
        var serviceWages = services.WageBase * wageScale;
        var publicWages = usesMoney ? PublicPayroll(old, publicFinancing) : 0;
        var payroll = industryWages + serviceWages + defense.Payroll + publicWages;
        var incomeTax = IncomeTax(payroll, incomeTaxRate, taxBaseRatio);
        var payrollContributions = payroll * payrollContributionRate;

        // Public services are purchased at cost from the monthly appropriation. Transfers remain separate.
        var government = Economy.PublicServiceBudget(resources, old.PriceIndex) * publicFinancing + publicOperatingCost + publicMaintenance;
        var transfers = Math.Max(resources * 0.03 * flexibleTransfers, pensionPayments)
            + resources * (shortage * 0.025 + Math.Max(0, _opening.Satisfaction - 1 - old.Satisfaction) * 0.001);
        transfers = hasState ? transfers + defense.VeteranBenefits : 0;
        var dividends = past is null ? resources * 0.20 :
            Math.Max(0, past.Production.Industry.ValueAdded + past.Production.Services.ValueAdded
                + past.Production.FoodDistribution - past.Production.Industry.Wages - past.Production.Services.Wages) * 0.63;
        var travelSpending = (visitors?.Accounts.TravelSpending ?? 0) + (visitors?.Accounts.PassengerFaresPaid ?? 0);
        var openingSavings = past?.HouseholdSavings ?? resources * 0.5;
        var householdEnergyBill = energy.HouseholdUse * energyPrice;
        var disposableIncome = payroll + dividends + transfers - incomeTax - payrollContributions;
        var energyAssistance = hasState ? Math.Max(0, householdEnergyBill - openingSavings - disposableIncome) : 0;
        transfers += energyAssistance;
        disposableIncome += energyAssistance;
        var householdResources = openingSavings + disposableIncome;
        var referenceIncome = Economy.ReferenceHouseholdIncome(resources, referenceIncomeTaxRate, referencePayrollContributionRate,
            _wageMultiplier, civilPurchasesShare);
        var demand = Math.Clamp((past?.HouseholdIncome ?? referenceIncome) / referenceIncome, 0.1, 2);
        var effectiveSalesTax = salesTaxRate * Economy.TaxCollection;

        // Energy and the staple crop have first claim on the household budget.
        var harvest = staple?.Harvest ?? (month.Month == SeasonalHarvestShortfall.HarvestMonth ? 12.2 * (1 - seasonalHarvestLoss) : 0);
        var foodDemand = staple?.Demand ?? 1;
        var foodImports = staple?.Imports ?? 0;
        var foodExports = staple?.Exports ?? 0;
        var foodAvailable = old.FoodStock + harvest + foodImports - foodExports + foodAid.Received - foodAid.Sent;
        var foodPrice = FoodPrice(old, exchangeRate, staple);
        var foodTradePrice = staple is { } market ? market.TradePriceUsd * exchangeRate : foodPrice;
        var donatedConsumption = Math.Clamp(foodAid.Received, 0, Math.Max(0, Math.Min(foodAvailable, foodDemand)));
        var foodPurchased = Math.Max(0, Math.Min(foodAvailable, foodDemand) - donatedConsumption);
        if (usesMoney)
            foodPurchased = Math.Min(foodPurchased, Math.Max(0, householdResources - householdEnergyBill) / foodPrice);
        var foodBill = foodPurchased * foodPrice;

        var seasonalTravel = month.Month is >= 6 and <= 8 ? 0.041 : 0.026;
        var goodsOrders = _industry * RetailIndustryShare * demand / prices.Industry;
        var serviceOrders = _services * demand / prices.Services;
        var plannedRetailBill = (goodsOrders * prices.Industry + serviceOrders * prices.Services) * (1 + effectiveSalesTax);
        var affordableShare = plannedRetailBill > 0 ?
            Math.Clamp((householdResources - householdEnergyBill - foodBill - travelSpending) / plannedRetailBill, 0, 1) : 0;
        goodsOrders *= affordableShare;
        serviceOrders *= affordableShare;

        var rateChange = credit is { } offered ? offered.LendingRate - offered.ReferenceRate : policyRate - referenceRate;
        var investmentOrders = _industry * (1 - RetailIndustryShare) * (1 - investmentRisk)
            * Math.Clamp(1 - rateChange * 3 - (1 - old.EnergyCoverage) * 0.25, 0.2, 1.3);
        if (credit is { } terms)
        {
            var internalFunds = Math.Min(terms.InternalFunds, investmentOrders * prices.Industry * (1 - terms.Share));
            investmentOrders = Math.Min(investmentOrders, (internalFunds + terms.Limit) / prices.Industry);
        }
        var technology = old.TechnologyAdoption?.InUse.Industry ?? old.Technology;
        var industryCapacity = referenceCapital > 0 ?
            _industry * technology * Math.Clamp(usableCapital / referenceCapital, 0, 1.5) * (1 - productionLoss) : 0;
        var industryLaborCapacity = _industry * technology * industry.AvailableShare;
        var energyCapacity = _industry * technology * coverage;
        var constructionOrders = publicConstructionBudget / prices.Industry;
        var industryPlan = Math.Max(0, goodsOrders + investmentOrders + constructionOrders + _industry * InventoryTargetShare - openingInventory);
        var manufactured = Math.Min(Math.Min(industryPlan, industryCapacity), Math.Min(industryLaborCapacity, energyCapacity));
        var industrialEnergy = energyCapacity > 0 ? energy.IndustrialUse * (manufactured / energyCapacity) : 0;
        var closingEnergy = energy.ClosingStock + (energy.IndustrialUse - industrialEnergy);
        var industryAvailable = openingInventory + manufactured;
        var retailGoods = Math.Min(goodsOrders, industryAvailable);
        var constructionGoods = Math.Min(constructionOrders, Math.Max(0, industryAvailable - retailGoods));
        var capitalGoods = Math.Min(investmentOrders, Math.Max(0, industryAvailable - retailGoods - constructionGoods));
        var industryInventory = industryAvailable - retailGoods - constructionGoods - capitalGoods;
        var publicInvestment = Math.Min(publicConstructionBudget, constructionGoods * prices.Industry);
        var investment = capitalGoods * prices.Industry;
        double? borrowing = credit is { } finance ? Math.Min(finance.Limit,
            Math.Max(investment - finance.InternalFunds, investment * finance.Share)) : null;

        var serviceCapacity = ServiceCapacity(old, services, shortage) * (1 - productionLoss);
        var travelServices = (visitors?.VisitorServiceUnits ?? 0) + (visitors?.PassengerServiceUnits ?? 0);
        var residentServices = Math.Min(serviceOrders, Math.Max(0, serviceCapacity - travelServices));
        var providedServices = residentServices + travelServices;
        var tourism = visitors?.Accounts.VisitorValueAdded ?? providedServices * seasonalTravel * prices.Services;
        var visitorTaxes = visitors?.Accounts.VisitorTaxes ?? 0;
        var visitorReceipts = (visitors?.Accounts.VisitorValueAdded ?? 0) + visitorTaxes;
        var operatorReceipts = visitors?.Accounts.PassengerFareRevenue ?? 0;
        var retailRevenue = retailGoods * prices.Industry + residentServices * prices.Services;
        var residentTaxes = retailRevenue * effectiveSalesTax;
        var productTaxes = residentTaxes + visitorTaxes;

        var manufacturing = new SectorAccounts(industry.Jobs, industry.AvailableHours,
            industry.WorkedHours(manufactured, industryLaborCapacity), manufactured * prices.Industry,
            industrialEnergy * energyPrice, industryWages, manufactured);
        var privateServices = new SectorAccounts(services.Jobs, services.AvailableHours,
            services.WorkedHours(providedServices, serviceCapacity), providedServices * prices.Services, 0, serviceWages,
            providedServices);
        var production = new ProductionAccounts(manufacturing, privateServices, harvest * foodTradePrice,
            region.EnergyProduction * energyPrice, government, productTaxes, defense.Spending,
            foodPurchased * (foodPrice - foodTradePrice));

        var foodConsumed = foodPurchased + donatedConsumption;
        var foodStock = foodAvailable - foodConsumed;
        var localHouseholdConsumption = retailRevenue + residentTaxes + householdEnergyBill + foodBill;
        var householdConsumption = localHouseholdConsumption + travelSpending;
        var aidReceipts = foodAid.ReceivedValueUsd * exchangeRate;
        var aidDispatches = foodAid.SentValueUsd * exchangeRate;
        var donatedConsumptionValue = foodAid.Received > 0 ? aidReceipts * donatedConsumption / foodAid.Received : 0;
        // Record the affected inventory flows and both ends of each gift at a single transaction value.
        var aidInventoryAdjustment = aidReceipts - donatedConsumptionValue - aidDispatches
            - (foodAid.Received - donatedConsumption - foodAid.Sent) * foodTradePrice;
        var inventoryValueChange = (industryInventory - openingInventory) * prices.Industry
            + (foodStock - old.FoodStock) * foodTradePrice + (closingEnergy - old.EnergyStock) * energyPrice + aidInventoryAdjustment;
        var expenditure = new ExpenditureAccounts(householdConsumption + donatedConsumptionValue,
            government + defense.Spending, investment + publicInvestment,
            inventoryValueChange, exports * energyPrice + foodExports * foodTradePrice + visitorReceipts + aidDispatches + operatorReceipts,
            imports * energyPrice + foodImports * foodTradePrice + travelSpending + aidReceipts, publicInvestment);
        var baseEnergyPrice = EnergyPriceUsd * referenceExchangeRate;
        var realGdp = manufactured + providedServices + harvest * foodBasePrice
            + (region.EnergyProduction - industrialEnergy) * baseEnergyPrice + resources * 0.20 * publicFinancing
            + (retailGoods + providedServices) * effectiveSalesTax + (defense.Spending + publicOperatingCost + publicMaintenance) / old.PriceIndex;
        var depreciation = usableCapital * CapitalDepreciation;
        var damagedCapital = (past?.CapitalRecovery?.Unrestored ?? past?.ConflictCapitalLoss ?? 0) + capitalLoss;
        CapitalRecoveryAccounts? recovery = null;
        if (damagedCapital > 0)
        {
            // After a month without new destruction, delivered investment first covers depreciation.
            var restored = capitalLoss > 0 ? 0 : Math.Min(damagedCapital, Math.Max(0, capitalGoods - depreciation));
            recovery = new(damagedCapital - restored, restored, restored * prices.Industry);
        }
        var industrialOrders = goodsOrders + investmentOrders + constructionOrders;
        var serviceDemand = serviceOrders + travelServices;
        var localUnitLaborCost = Math.Pow(old.PriceIndex, 0.4) / Math.Sqrt(Math.Max(0.01, old.Technology));
        var importCost = Math.Sqrt(exchangeRate / referenceExchangeRate);
        var nextPrices = new GoodsPrices(
            calibratedMarket ? CalibratedPrice(prices.Industry, industrialOrders,
                Math.Max(0, industryAvailable - _industry * InventoryTargetShare),
                0.75 * localUnitLaborCost + 0.25 * importCost, shortage)
                : NextPrice(prices.Industry, industrialOrders, industryAvailable, shortage * 0.02),
            calibratedMarket ? CalibratedPrice(prices.Services, serviceDemand, serviceCapacity,
                0.92 * localUnitLaborCost + 0.08 * importCost, shortage * 0.4)
                : NextPrice(prices.Services, serviceDemand, serviceCapacity, shortage * 0.01),
            staple.HasValue ? foodPrice / foodBasePrice : NextPrice(prices.Food, foodDemand, Math.Min(foodDemand, foodAvailable), 0));

        var consumerPrices = 0.35 * nextPrices.Industry + 0.40 * nextPrices.Services
            + 0.15 * nextPrices.Food + 0.10 * exchangeRate / referenceExchangeRate;
        var purchasingPowerRatio = disposableIncome / referenceIncome / consumerPrices;
        var purchases = _opening.PurchasingPower * purchasingPowerRatio;
        var satisfaction = Economy.Adjust(old.Satisfaction,
            Math.Clamp(_satisfactionTarget + (purchasingPowerRatio - 1) * 40 - shortage * 11, 0, 100), 0.42);

        var accounts = new MonthlyAccounts(month, production, expenditure, realGdp, disposableIncome + donatedConsumptionValue,
            Math.Max(0, householdResources - householdConsumption), incomeTax, transfers, industryInventory,
            usableCapital + capitalGoods - depreciation, depreciation, energy.HouseholdUse, industrialEnergy, nextPrices,
            staple.HasValue || foodAid != default || seasonalHarvestLoss != 0
                ? new FoodAccounts(foodDemand, harvest, foodImports, foodExports, foodConsumed, foodStock, foodPrice, null, foodAid.Received, foodAid.Sent)
                : null,
            visitors?.Accounts, foodDemand > 0 ? foodConsumed / foodDemand : null, defense.Personnel, capitalLoss, recovery, borrowing,
            defense.RecoveringWorkers, defense.VeteranBenefits, _householdEnergy?[month.Month - 1],
            pensionPayments, publicMaintenance, payrollContributions, publicWages);

        var employment = availableWorkers > 0 ? (industry.Jobs + services.Jobs + defense.Personnel) / availableWorkers : 0;
        return new(old.Id, closingEnergy, coverage, imports, exports, employment,
            purchases, satisfaction, consumerPrices, production.Gdp, realGdp, expenditure.Gdp,
            old.Technology, foodStock, old.EducationCoverage, old.HealthCoverage, tourism, null, accounts);
    }

    private double Workforce(long populationChange) => _workers * (1 + (double)populationChange / region.Population);

    private Labor PlanServiceLabor(RegionState old, double shortage, double workers) =>
        Hire(workers * (1 - _industryJobs), old.Accounts?.Production.Services.Jobs, old.Employment,
            _opening.Employment - shortage * 0.02 + LaborDemand(old.Accounts?.Production.Services),
            0.26, _services, _workers * (1 - _industryJobs));

    private Labor PlanIndustryLabor(RegionState old, double shortage, double workers) =>
        Hire(workers * _industryJobs, old.Accounts?.Production.Industry.Jobs, old.Employment,
            _opening.Employment - shortage * 0.26 + LaborDemand(old.Accounts?.Production.Industry),
            0.52, _industry, _workers * _industryJobs);

    private double LaborDemand(SectorAccounts? prior) => calibratedMarket && prior is { AvailableHours: > 0 }
        ? Math.Clamp((prior.WorkedHours / prior.AvailableHours - 0.75) * 0.085, -0.06, 0.02) : 0;

    private double FoodPrice(RegionState old, double exchangeRate, FoodSupply? staple) =>
        staple is { } supplied ? supplied.UnitPriceUsd * exchangeRate
            : region.MonthlyOutputMillions * HarvestPrice * (old.Accounts?.NextPrices.Food ?? old.PriceIndex);

    private double WageScale(RegionState old) =>
        Math.Sqrt(old.Technology) * Math.Pow(old.PriceIndex, 0.4) * 0.71 * _wageMultiplier;

    private double PublicPayroll(RegionState old, double financing) => civilPurchasesShare.HasValue
        ? Economy.PublicServiceBudget(region.MonthlyOutputMillions, old.PriceIndex) * financing * Economy.PublicWageShare : 0;

    private static double IncomeTax(double payroll, double rate, double taxBaseRatio) =>
        payroll * taxBaseRatio * rate * Economy.TaxCollection;

    private double ServiceCapacity(RegionState old, Labor services, double shortage) =>
        _services * (old.TechnologyAdoption?.InUse.Services ?? old.Technology) * services.AvailableShare * (1 - shortage * 0.04);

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
        double adjustment, double referenceOutput, double referenceWorkforce)
    {
        if (workforce == 0)
        {
            return default;
        }

        var jobs = Math.Min(workforce, Economy.Adjust(previousJobs ?? openingEmployment * workforce, Math.Max(0, target) * workforce, adjustment));
        var utilization = jobs / (referenceWorkforce * _opening.Employment);
        return new(jobs, jobs * (region.Labor?.MonthlyHoursPerJob ?? HoursPerJob), utilization, referenceOutput * utilization);
    }

    private readonly record struct Labor(double Jobs, double AvailableHours, double AvailableShare, double WageBase)
    {
        public double WorkedHours(double output, double capacity) => capacity > 0
            ? AvailableHours * Math.Clamp(output / capacity, 0, 1) : 0;
    }
}
