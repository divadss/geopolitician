using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal sealed class CrossBorder
    {
        public Dictionary<int, (double Sold, double Bought)> Flows { get; } = [];
        public Dictionary<string, InvestmentLink> Investors { get; } = [];
        public void Link(string partner, double fdi, double exposure, double stress)
        {
            var old = Investors.GetValueOrDefault(partner);
            Investors[partner] = new(partner, 0, fdi + (old?.NewInvestmentUsd ?? 0),
                exposure + (old?.ExposureUsd ?? 0), Math.Max(stress, old?.Stress ?? 0), 0);
        }

        public LabourMobility? Mobility;
        public long ForeignResidents;
        public double ForeignValueAdded, ProfitPaid, ProfitReceived, HouseholdReceipts, TransitCargo, TransitRevenue;
        public double Digital, Royalties, ReserveDeposit, FieldIncome, AdaptingInputsUsd;
        public OtherTrade? Other;
        public MerchandiseAccount? Merchandise;
        public double PartnerCycle;
        public double Exports, Imports, Income, Transfers, Inward, Outward, Claims, Funding, AtRisk, Exposure;
    }

    private CrossBorder[] SettleExternal(WorldState opening, WorldState world, int[][]? moved,
        List<SupplyContract>[] contracts, double energyFactor, CommunitySettlement? communities, Dictionary<string, double> grants,
        CustomsMonth? customs, IReadOnlyDictionary<string, long> presence, WaterwayMonth? waterways)
    {
        var accounts = world.Countries.Select(_ => new CrossBorder()).ToArray();
        var feeShares = world.Countries.Select(AlpineEconomy.Fees).ToArray();
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
        int Owner(string id) => owners[_regionIndex[id]];
        double Rate(int c) => opening.Currencies[_countryCurrencies[c]].UnitsPerDollar;
        void Record(int seller, int buyer, double value)
        {
            if (seller == buyer) return;
            accounts[seller].Exports += value;
            if (value > 0)
            {
                var outflow = accounts[seller].Flows.GetValueOrDefault(buyer);
                accounts[seller].Flows[buyer] = (outflow.Sold + value, outflow.Bought);
                var inflow = accounts[buyer].Flows.GetValueOrDefault(seller);
                accounts[buyer].Flows[seller] = (inflow.Sold, inflow.Bought + value);
            }
            var partner = opening.Countries[buyer].EconomyReport;
            accounts[seller].PartnerCycle += value * Math.Clamp((partner?.AnnualGrowth ?? .02) - .02 -
                .08 * (partner?.Funding?.Stress ?? 0), -.12, .08);
            accounts[buyer].Imports += value;
            accounts[seller].Exposure += value * (opening.Countries[buyer].EconomyReport?.Funding?.Stress ?? 0);
            accounts[buyer].Exposure += value * (opening.Countries[seller].EconomyReport?.Funding?.Stress ?? 0);
        }
        // Sell previously supplied services to trading partners. This is a use of existing output,
        // not an additional production entry. No buyer can spend more than its import envelope.
        // Weight demand by the size of the buyer's economy. Clear competing claims together
        // so a small market cannot spend its whole budget on the first seller in the scenario.
        var room = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            .09 * Math.Max(0, c.Development?.Observation.NominalOutputUsd ?? 0)).ToArray();
        var requested = new double[room.Length];
        var offers = new List<(int Seller, int Buyer, double Value, double LicenceShare)>();
        foreach (var (seller, c) in world.Countries.Index())
        {
            if (c.Society?.Civic is not { } sector || c.Development == null || room[seller] <= 0) continue;
            var (digital, royalties) = CivicExposure.ServiceSupply(c, sector);
            var supply = digital + royalties;
            if (supply <= 0) continue;
            var markets = sector.Relations.Where(t => t.Commerce > 0 && t.Border > 0 && _countryIndex.ContainsKey(t.Partner))
                .Select(t => (Buyer: _countryIndex[t.Partner], Weight: t.Commerce * Math.Sqrt(room[_countryIndex[t.Partner]]),
                    Access: .55 + .45 * t.Border)).ToArray();
            var size = markets.Sum(t => t.Weight);
            if (size <= 0) continue;
            foreach (var (buyer, weight, access) in markets)
            {
                var value = supply * weight / size * access *
                    TradeAccess.Fraction(c.Id, world.Countries[buyer].Id, world.Date.AddMonths(-1), TradeSector.Services, world.Security);
                if (value <= 0) continue;
                offers.Add((seller, buyer, value, royalties / supply));
                requested[buyer] += value;
            }
        }
        foreach (var (seller, buyer, value, licenceShare) in offers)
        {
            var invoice = value * Math.Min(1, room[buyer] / requested[buyer]);
            accounts[seller].Digital += invoice * (1 - licenceShare);
            accounts[seller].Royalties += invoice * licenceShare;
            Record(seller, buyer, invoice);
        }
        foreach (var (index, country) in world.Countries.Index())
            if (country.Budget is { } budget && (budget.CompactNet != 0 || budget.CompactMaterials > 0 || budget.CompactLocal.Total > 0))
            {
                accounts[index].Transfers += (budget.CompactNet + budget.CompactMaterials + budget.CompactLocal.Total) / Rate(index);
                if (budget.CompactMaterials > 0 && budget.CompactSponsor is { } sponsor)
                    Record(_countryIndex[sponsor], index, budget.CompactMaterials / Rate(index));
            }
        foreach (var (index, country) in world.Countries.Index())
            if (country.Budget is { } settled)
            {
                accounts[index].Transfers += (settled.CustomsSettlement + settled.DevelopmentAid) / Rate(index);
                accounts[index].Income += settled.FishingFees / Rate(index) - settled.FleetPaymentsUsd;
                accounts[index].FieldIncome = settled.SharedRoyalties / Rate(index) - settled.OutwardRoyaltiesUsd;
                accounts[index].Income += accounts[index].FieldIncome;
                // Bilateral interest already reduced the borrower's budget.
                // The creditors include official export and lending agencies,
                // so their receipts belong to national primary income.
                if (settled.BilateralInterest > 0 && _scenario.Countries[index].Fiscal?.Treasury?.Issues is { } loans)
                {
                    var total = 0d;
                    foreach (var claim in loans.Creditors) total += claim.Share * claim.Rate;
                    foreach (var claim in loans.Creditors)
                    {
                        if (claim.Rate <= 0 || !_countryIndex.TryGetValue(claim.Id, out var lender)) continue;
                        var payment = settled.BilateralInterest / Rate(index) * (claim.Share * claim.Rate / total);
                        accounts[index].Income -= payment;
                        accounts[lender].Income += payment;
                    }
                }
            }
        foreach (var state in world.PlayerStates?.States ?? [])
        {
            if (state.Diplomacy == null) continue;
            foreach (var treaty in state.Diplomacy.Treaties)
            {
                if (treaty.Credit is not { LatestInterest: > 0 } credit || credit.Settled != world.Date) continue;
                var debtor = _countryIndex[state.Id];
                var interest = credit.LatestInterest / Rate(debtor);
                accounts[debtor].Income -= interest;
                accounts[_countryIndex[treaty.Partner]].Income += interest;
            }
        }
        if (world.Europe?.Settlement is { } payments)
            foreach (var (id, account) in payments.Accounts)
                accounts[_countryIndex[id]].Transfers += account.Net;
        foreach (var force in world.Security?.Defense ?? [])
            if (force.Burden is { } burden) accounts[_countryIndex[force.CountryId]].Transfers += burden.HostFeesUsd + burden.AidUsd + burden.ReparationsUsd;
        // Bilateral grants are a debit and credit in the same currency.
        // Each contributor pays once per monthly settlement.
        foreach (var w in world.Security?.Disputes ?? [])
        {
            if (w.PeaceOn != null || w.Initiator is not { } sponsor ||
                w.Chronicle?.Operation is not { Role: "Supply" or "Finance", Partner: { } beneficiary, StandDown: null } ||
                !_countryIndex.TryGetValue(sponsor, out var from) || !_countryIndex.TryGetValue(beneficiary, out var to)) continue;
            var grant = Math.Max(0, world.Security!.Defense.FirstOrDefault(f => f.CountryId == sponsor)?.ApprovedMonthlyBudget ?? 0)
                * .005 / Rate(from);
            grants[w.Id] = grant;
            accounts[from].Transfers -= grant;
            accounts[to].Transfers += grant;
        }
        var strain = (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId, f => f.Burden);
        // A bilateral deal is visible in both ledgers. Settle only the buyer's copy.
        foreach (var force in world.Security?.Defense ?? [])
            foreach (var deal in force.Industry?.Deals ?? [])
                if (deal.Buyer == force.CountryId)
                    Record(_countryIndex[deal.Seller], _countryIndex[deal.Buyer], deal.Value);
        if (world.Power is { } power)
        {
            foreach (var (buyer, book) in power.Countries)
                foreach (var f in book.Purchases)
                {
                    Record(_countryIndex[f.Supplier], _countryIndex[buyer], f.InvoiceUsd - f.TransitUsd);
                    foreach (var via in f.Via ?? [])
                        Record(_countryIndex[via], _countryIndex[buyer], f.TransitUsd / f.Via!.Length);
                }
        }
        else
            for (var route = 0; route < _energyRoutes.Length; route++)
                Record(owners[_energyRoutes[route].From], owners[_energyRoutes[route].To],
                    world.EnergyFlows[route] * RegionalEconomy.EnergyPriceUsd * energyFactor);
        if (world.FoodMarket is { } food)
            foreach (var f in food.Flows) Record(Owner(f.FromRegionId), Owner(f.ToRegionId), f.Delivered * food.UnitPriceUsd);
        foreach (var trip in world.Tourism?.Flows ?? [])
        {
            Record(Owner(trip.ToRegionId), Owner(trip.FromRegionId), trip.SpendingUsd);
            if (trip.OperatorRegionId is { } id) Record(Owner(id), Owner(trip.FromRegionId), trip.FareRevenueUsd);
        }
        if (communities is not null)
            SettleLabourMobility(opening, world, accounts, owners, communities);
        else foreach (var flow in world.Migration?.Flows ?? [])
        {
            var a = Owner(flow.FromRegionId);
            var b = Owner(flow.ToRegionId);
            if (a == b || world.Countries[b].Development is not { } d) continue;
            var remittance = flow.Moved * .12 * d.Observation.NominalOutputUsd / Math.Max(1, d.Observation.Population);
            accounts[a].Transfers += remittance;
            accounts[b].Transfers -= remittance;
        }
        // Returning households transfer accrued savings on the next settlement.
        foreach (var (home, nation) in opening.Countries.Index())
            foreach (var community in nation.Progress?.Diaspora ?? [])
                if (community.SavingsBroughtHomeUsd > 0 && _countryIndex.TryGetValue(community.Host, out var host))
                {
                    accounts[home].Transfers += community.SavingsBroughtHomeUsd;
                    accounts[host].Transfers -= community.SavingsBroughtHomeUsd;
                }
        var sanctioned = (opening.Organizations?.Actions ?? []).Where(a => a.Decision == "Investment sanctions")
            .Select(a => a.Country).ToHashSet();
        foreach (var country in opening.Countries)
            if (country.PublicOrder?.SanctionsUntil > opening.Date) sanctioned.Add(country.Id);
        var un = sanctioned.Count > 0 ? OrganizationPolicy.Roster(_scenario, opening, "UN") : null;
        for (var buyer = 0; buyer < contracts.Length; buyer++)
            foreach (var contract in contracts[buyer])
            {
                var seller = _countryIndex[contract.Supplier];
                var amount = contract.DeliveredUsd;
                Record(seller, buyer, amount);
                if (amount <= 0) continue;
                var source = world.Countries[seller];
                var target = world.Countries[buyer];
                var openness = (target.Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100;
                if (target.Access != null) openness = Math.Max(openness * target.Access.FinancialAccess, .75 * target.Access.ZoneShare);
                openness *= source.Access?.FinancialAccess ?? 1;
                if (OrganizationPolicy.Shared(opening, "ASEAN", source.Id, target.Id) ||
                    OrganizationPolicy.Shared(opening, "GCC", source.Id, target.Id))
                    openness = Math.Min(1, openness * 1.15);
                var risk = target.Banking?.Balance.Equity < 0 ? 1 : target.Banking?.Balance.NonperformingShare ?? 0;
                // Tag matched shares of existing non-loan assets and wholesale funding.
                var assets = Math.Max(0, (.1 + 6 * feeShares[seller]) * (source.Banking?.Balance.OtherAssets ?? 0) / Rate(seller) - accounts[seller].Claims);
                var funding = Math.Max(0, (.1 + 6 * feeShares[buyer]) * (target.Banking?.Balance.OtherFunding ?? 0) / Rate(buyer) - accounts[buyer].Funding);
                var claim = Math.Min(Math.Min(assets, funding), amount * (2 + 60 * feeShares[seller]) * openness);
                accounts[seller].Claims += claim;
                accounts[buyer].Funding += claim;
                accounts[seller].AtRisk += claim * risk;
                var interest = claim * (target.Banking?.PortfolioRate ?? 0) / 12;
                accounts[seller].Income += interest;
                accounts[buyer].Income -= interest;
                var stress = source.EconomyReport?.Funding?.Stress ?? 0;
                // World 2000 settles direct investment separately after all claims are booked.
                var fdi = 0d;
                if (_scenario.Id != "world-2000" && !(sanctioned.Contains(target.Id) && un!.Contains(source.Id)))
                {
                    var ties = source.Progress?.Diaspora.FirstOrDefault(x => x.Host == target.Id)?.Residents ?? 0;
                    var network = Math.Min(.18, ties * 12d / Math.Max(1L, source.Development?.Observation.Population ?? 0));
                    fdi = TradeAccess.Fraction(source.Id, target.Id, world.Date.AddMonths(-1), TradeSector.Investment, world.Security)
                        * (amount * .065) * openness * (1 - risk) * (1 - .6 * stress)
                        * (.45 + Appeal(target) + network) * (1 - .55 * (strain.GetValueOrDefault(target.Id)?.Recovery ?? 0));
                }
                accounts[buyer].Link(source.Id, fdi, claim, stress);
                accounts[buyer].Inward += fdi;
                accounts[seller].Outward += fdi;
            }
        if (_scenario.Id == "world-2000")
            ForeignInvestment(world, accounts, sanctioned, un, i => strain.GetValueOrDefault(world.Countries[i].Id)?.Recovery ?? 0);
        if (_scenario.Id == "world-2000" && world.CivilTransport?.Maritime is { } sea)
            Livelihoods.Transit(sea, (provider, payer, cargo, revenue) =>
            {
                if (!_countryIndex.TryGetValue(provider, out var seller) || !_countryIndex.TryGetValue(payer, out var buyer)
                    || world.Countries[seller].Development is null || world.Countries[buyer].Development is null) return;
                accounts[seller].TransitCargo += cargo;
                accounts[seller].TransitRevenue += revenue;
                Record(seller, buyer, revenue);
            });
        if (_scenario.Id == "world-2000") OtherCommerce(world, accounts, Record, moved, customs, presence, waterways);
        return accounts;
    }

    internal void SettlePrimaryDuties(WorldState opening, int[][]? moved, CustomsMonth customs,
        IndustrialTradeSettlement[] rows, double[] energyFlows, double energyFactor, FoodMarketState? food, PowerSystem? power = null)
    {
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
        // Keep the original accumulation order, including any previous receipts.
        // Publish one immutable report per importer, not one per shipment.
        var reports = customs.Reports;
        using var buffer = new Scratch(2 * reports.Length);
        var duties = buffer.Values;
        for (var i = 0; i < reports.Length; i++)
        {
            duties[2 * i] = reports[i].FoodDutyUsd;
            duties[2 * i + 1] = reports[i].EnergyDutyUsd;
        }
        void Charge(int from, int to, double value, bool energy)
        {
            var buyer = owners[to];
            if (value <= 0 || buyer == owners[from]) return;
            var duty = value * customs.Primary(buyer, owners[from], energy);
            if (duty == 0) return;
            var amount = duty * opening.Currencies[_regionCurrencies[to]].UnitsPerDollar;
            var r = rows[to];
            rows[to] = energy ? r with { EnergyDuty = r.EnergyDuty + amount } : r with { FoodDuty = r.FoodDuty + amount };
            duties[2 * buyer + (energy ? 1 : 0)] += duty;
        }
        if (power != null)
        {
            foreach (var (buyer, book) in power.Countries)
            {
                var country = _countryIndex[buyer];
                var regions = moved?[country] ?? _countryRegions[country].RegionIndexes;
                if (regions.Length == 0 || book.Purchases.Length == 0) continue;
                double total = 0;
                foreach (var i in regions) total += _regions[i].MonthlyOutputMillions;
                foreach (var f in book.Purchases)
                {
                    var value = (f.InvoiceUsd - f.TransitUsd) * customs.Primary(country, _countryIndex[f.Supplier], true);
                    if (value == 0) continue;
                    duties[2 * country + 1] += value;
                    foreach (var i in regions)
                    {
                        var local = value * opening.Currencies[_regionCurrencies[i]].UnitsPerDollar *
                            (total > 0 ? _regions[i].MonthlyOutputMillions / total : 1d / regions.Length);
                        rows[i] = rows[i] with { EnergyDuty = rows[i].EnergyDuty + local };
                    }
                }
            }
        }
        else
            for (var i = 0; i < _energyRoutes.Length; i++)
                Charge(_energyRoutes[i].From, _energyRoutes[i].To, energyFlows[i] * RegionalEconomy.EnergyPriceUsd * energyFactor, true);
        if (food != null)
            foreach (var f in food.Flows)
                Charge(_regionIndex[f.FromRegionId], _regionIndex[f.ToRegionId], f.Delivered * food.UnitPriceUsd, false);
        for (var i = 0; i < reports.Length; i++)
        {
            var report = reports[i];
            if (report.FoodDutyUsd != duties[2 * i] || report.EnergyDutyUsd != duties[2 * i + 1])
                reports[i] = report with { FoodDutyUsd = duties[2 * i], EnergyDutyUsd = duties[2 * i + 1] };
        }
    }

    private static ImmutableArray<EconomicPoint> ComparableHistory(WorldState world, CountryState country, DateOnly month)
    {
        if (world.Constitution?.States.Any(s => s.Parent == country.Id && s.Since >= month) == true ||
            (world.Security?.Administration ?? []).Any(a => a.EffectiveOn >= month && a.RecognizedTerritory != a.AccountingAuthority &&
                (a.RecognizedTerritory == country.Id || a.AccountingAuthority == country.Id))) return [];
        return country.EconomyReport?.History ?? [];
    }

    private WorldState CloseMarkets(WorldState opening, WorldState world, int[][]? moved,
        List<SupplyContract>[] contracts, double energyFactor, CustomsMonth? customs, CommunitySettlement? communities,
        WaterwayMonth? waterways, out ForeignFlows[]? partnerships)
    {
        var exchange = MarketDynamics.Commodities(world, opening.Commodities, _scenario.FoodMarket?.ReferencePriceUsd ?? 0);
        // A synchronized downturn or banking distress raises demand for liquid reserve assets.
        var globalStress = opening.Countries.Where(c => c.EconomyReport != null)
            .Select(c => Math.Clamp((c.EconomyReport!.Crisis?.BankingStress ?? 0) +
                10 * Math.Max(0, -(c.EconomyReport.QuarterGrowth ?? 0)) +
                (c.EconomyReport.Funding?.Stress ?? 0), 0, 1)).DefaultIfEmpty().Average();
        var grants = new Dictionary<string, double>();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var flows = SettleExternal(opening, world, moved, contracts, energyFactor, communities, grants, customs, presence, waterways);
        if (grants.Count > 0 && world.Security is { } security)
            world = world with
            {
                Security = security with
                {
                    Disputes = [.. security.Disputes.Select(w =>
                grants.TryGetValue(w.Id, out var paid) && w.Chronicle?.Operation is { } op
                    ? w with { Chronicle = w.Chronicle with { Operation = op with { AidUsd = op.AidUsd + paid } } } : w)]
                }
            };
        partnerships = _scenario.Id == "world-2000" ? Partnerships(opening, world, flows) : null;
        var links = partnerships;
        var imf = OrganizationPolicy.Roster(_scenario, opening, "IMF");
        var countries = world.Countries.ToArray();
        var regions = world.Regions.ToArray();
        if (_scenario.Id == "world-2000") SettleHouseholdFlows(opening, world, moved, flows, regions);
        var notices = new List<WorldEvent>?[countries.Length];
        var dwellings = _housingCapacity;
        var month = world.Date.AddMonths(-1);
        var squeeze = _randomEvents is not null && FundingCycle.Squeeze(opening,
            RandomEventCalendar.Sample(_scenario.EventSeed, month, "wholesale-funding", "world"));
        var shared = _sharedCurrencies;
        var conversions = Conversions(world.Europe);
        var settlement = SettlementCurrencies(conversions, month);
        var weights = EconomicLinksModel.Weights(opening, _countryCurrencies, _openingOutput);
        Dictionary<string, GovernmentGoal>? employment = null;
        if (world.PlayerStates is { } players)
            foreach (var state in players.States)
                if (state.Office?.Goals.FirstOrDefault(g => g.Metric == "jobs" && g.Status == "open") is { } goal)
                    (employment ??= new(StringComparer.Ordinal))[state.Id] = goal;
        ForCountries(index =>
        {
            var country = countries[index];
            if (country.Development is not { } d || country.Institutions?.UsesMoney == false)
            {
                countries[index] = country with { EconomyReport = null };
                return;
            }
            var flow = flows[index];
            var ids = moved?[index] ?? _countryRegions[index].RegionIndexes;
            var old = country.EconomyReport;
            var observation = d.Observation;
            var currency = _countryCurrencies[index];
            var quote = opening.Currencies[currency].UnitsPerDollar;
            var bankRate = country.Banking?.NewLoanRate ?? opening.Currencies[currency].PolicyRate;
            var creditShare = Math.Clamp((country.Banking?.Balance.Loans ?? 0) /
                Math.Max(.001, observation.NominalOutputUsd * quote * 12), 0, 2);
            double available = 0, savings = 0, spending = 0, essential = 0, payroll = 0, workforce = 0, jobs = 0,
                employed = 0, agri = 0, energy = 0, industry = 0, services = 0, tourism = 0, tech = 0, imports = 0,
                capital = 0, inventory = 0, investment = 0, realIndustry = 0, realServices = 0, harvest = 0,
                realEnergy = 0, shortages = 0, surplus = 0, priorOutput = 0, nominal = 0, defense = 0;
            var taxes = new TaxReceipts(0, 0, 0, 0, 0, 0);
            var homes = new List<HousingMarket>(ids.Length);
            var groupExpenses = new double[5];
            var allocated = true;
            double hours = 0, worked = 0;
            var current = _scenario.Countries[index].Historical?.FirstOrDefault(y => y.Year == month.Year);
            var pressure = current?.NetMigration is > 0
                ? (current.BirthRate ?? 0) - (current.DeathRate ?? 0) +
                  current.NetMigration.Value / Math.Max(1d, observation.Population)
                : 0;
            foreach (var i in ids)
            {
                var before = opening.Regions[i];
                var region = regions[i];
                var definition = _regions[i];
                var a = region.Accounts!;
                var p = a.Production;
                var local = opening.Currencies[_regionCurrencies[i]].UnitsPerDollar;
                var factor = quote / local;
                var reference = _scenario.Currencies[_regionCurrencies[i]].UnitsPerDollar;
                var residents = Math.Max(0, definition.Population + presence.GetValueOrDefault(region.Id));
                var size = _scenario.Id == "world-2000" ? before.District?.HouseholdSize ??
                    PopulationDynamics.HouseholdSize(definition, country, reference) : 2.55;
                var previousHousing = before.Housing;
                if (before.District == null && previousHousing != null)
                    previousHousing = previousHousing with { Homes = previousHousing.Homes * 2.55 / size };
                var regionalData = AmericanState.For(region.Id);
                var localCost = (RegionalProfile.For(region.Id) != null || RegionalProfile.LargeMarket(country.Id)) && definition.Opening != null &&
                    _scenario.Countries[index].Opening is { } nationalOpening
                    ? Math.Pow(definition.Opening.PurchasingPower / nationalOpening.PurchasingPower, .55) : 1;
                if (EconomicHistory.OpenMarket(country.Id))
                    localCost *= Math.Exp(Math.Clamp(1.2 * (region.Employment - .94) +
                        .35 * (before.Community?.EmploymentShift ?? 0), -.12, .12));
                if (old?.BalanceSheet is { } previousSheet)
                {
                    var vacant = before.Housing?.Vacancy ?? .06;
                    localCost *= Math.Clamp(1.04 - .85 * vacant - .12 * previousSheet.Deleveraging, .68, 1.08);
                }
                localCost *= before.Community?.Autonomy?.CostIndex ?? 1;
                var housingCapacity = dwellings?.GetValueOrDefault(region.Id) ?? residents;
                if (previousHousing == null && EconomicHistory.OpeningFinance(country.Id).Vacancy is { } openingVacancy)
                {
                    var vacancy = Math.Clamp(openingVacancy - 4 * (RegionalProfile.For(region.Id)?.AnnualPopulationTrend ?? 0), .075, .16);
                    housingCapacity = Math.Max(housingCapacity, (long)Math.Round(residents / (1 - vacancy)));
                }
                var housing = MarketDynamics.Housing(previousHousing, (long)Math.Round(residents * (1 + .12 * (country.Society?.Civic?.IntegrationLoad ?? 0))), housingCapacity,
                    a.Expenditure.FixedInvestment * (1 + .12 * country.Effect("Housing")), definition.MonthlyOutputMillions * before.PriceIndex, bankRate, region.Employment, creditShare + .32 * (old?.Links?.Credit.Speculation ?? 0), size, before.District?.Damage ?? 0, pressure, regionalData?.Price / 119600d ?? localCost,
                    _scenario.GlobalCalibration ? RegionalBalance.VisitorLoad(a.Tourism, residents) : 0,
                    regionalData?.Rent / 602d, regionalData?.PerCapita / 30000d ?? 1,
                    world.Security?.PlayerEffects?.GetValueOrDefault(region.Id)?.Construction ?? 1, old?.Links?.Cycle);
                regions[i] = region with { Housing = housing };
                homes.Add(housing);
                nominal += region.NominalOutput * factor;
                priorOutput += before.NominalOutput * factor;
                available += a.HouseholdIncome * factor;
                spending += a.Expenditure.HouseholdConsumption * factor;
                if (a.QuintileExpenses.IsDefault) allocated = false;
                else for (var q = 0; q < 5; q++) groupExpenses[q] += a.QuintileExpenses[q] * factor;
                savings += a.HouseholdSavings * factor;
                essential += ((a.Food?.Consumed ?? 0) * (a.Food?.UnitPrice ?? 0) +
                    a.EnergyHouseholdUse * local * RegionalEconomy.EnergyPriceUsd * energyFactor) * factor;
                payroll += (p.Industry.Wages + p.Services.Wages) * factor;
                var workers = a.LaborForce ?? 0;
                workforce += workers;
                jobs += p.Industry.Jobs + p.Services.Jobs;
                employed += a.EmployedPeople;
                hours += p.Industry.AvailableHours + p.Services.AvailableHours;
                worked += p.Industry.WorkedHours + p.Services.WorkedHours;
                shortages += Math.Max(0, region.Employment - .95) * workers;
                surplus += Math.Max(0, .91 - region.Employment) * workers;
                tech += workers * region.Technology;
                agri += p.Agriculture * factor;
                energy += p.Energy * factor;
                industry += p.Industry.ValueAdded * factor;
                services += (p.Services.ValueAdded + p.FoodDistribution) * factor;
                tourism += region.TourismOutput * factor;
                capital += a.ProductiveCapital * factor;
                inventory += a.IndustryInventory * (before.Accounts?.NextPrices.Industry ?? before.PriceIndex) * factor;
                investment += a.Expenditure.FixedInvestment * factor;
                defense += p.Defense * factor;
                realIndustry += p.Industry.RealOutput / reference;
                realServices += (p.Services.RealOutput - p.RealElectricity) / reference;
                realEnergy += p.RealElectricity / reference;
                harvest += (a.Food?.Harvest ?? 0) * (_scenario.FoodMarket?.ReferencePriceUsd ?? 0);
                realEnergy += (definition.EnergyProduction - a.EnergyIndustrialUse) * RegionalEconomy.EnergyPriceUsd;
                imports += a.IndustrialImports / (before.Accounts?.NextPrices.Industry ?? before.PriceIndex) / reference;
                if (a.BusinessTaxes is { } t)
                    taxes = new(taxes.Corporation + t.Corporation * factor, taxes.Property + t.Property * factor,
                        taxes.Resources + t.Resources * factor, taxes.Customs + t.Customs * factor,
                        taxes.StateDividends + t.StateDividends * factor, taxes.Uncollected + t.Uncollected * factor)
                    {
                        Production = taxes.Production + t.Production * factor,
                        ResourceDividends = taxes.ResourceDividends + t.ResourceDividends * factor,
                        Fees = taxes.Fees + t.Fees * factor,
                        Recovered = taxes.Recovered + t.Recovered * factor,
                        Deductions = taxes.Deductions + t.Deductions * factor
                    };
            }
            var stock = homes.Sum(h => h.Homes);
            double Weighted(Func<HousingMarket, double> read) => homes.Sum(h => read(h) * h.Homes) / Math.Max(1, stock);
            var housingMarket = new HousingMarket(stock, homes.Sum(h => h.Built), Weighted(h => h.Vacancy), Weighted(h => h.Price),
                Weighted(h => h.Rent), Weighted(h => h.RentBurden), Weighted(h => h.MortgageBurden),
                homes.GroupBy(h => h.Phase).MaxBy(g => g.Sum(h => h.Homes))!.Key)
            { Unfinished = homes.Sum(h => h.Unfinished), ForcedSales = homes.Sum(h => h.ForcedSales) };
            var labour = EnterpriseEconomy.Labour(country, workforce, shortages, surplus, tech / Math.Max(1, workforce),
                ids.Length, employment?.GetValueOrDefault(country.Id));
            if (flow.Mobility is not null) labour = labour with { Mobility = flow.Mobility };
            if (flow.Mobility != null && WorkPermits.ResidentGroups(country.Id))
                labour = ResidentWorkforce.Split(labour, observation.Population, flow.ForeignResidents,
                    WorkPermits.WageRatio(country.Id), country.Institutions?.Practice.Ownership.Industry.Public ?? .5);
            // Annualize only missing months at opening. A single harvest month is not an annual GDP estimate.
            var comparable = ComparableHistory(world, country, month);
            var annualNominal = EconomicFinance.AnnualNominal(comparable, _openingOutput[index], nominal);
            // Recover the same market limit and conditional tranche used at issue.
            if (old is { History.Length: > 0 })
                priorOutput = EconomicFinance.AnnualNominal(old.History, _openingOutput[index]) / 12;
            var treasury = EconomicFinance.Treasury(country, taxes, nominal, priorOutput, d.Education, d.Health,
                ResearchSpending(opening.Technology?.Countries[index], world.Technology?.Countries[index], month,
                    observation.RealOutputUsd, _scenario.Currencies[currency].UnitsPerDollar), defense, annualNominal, imf.Contains(country.Id),
                month == _scenario.Start ? _scenario.Countries[index].Fiscal?.Treasury?.Issues : null)
                with
            { ObservedMonths = Math.Min(12, comparable.Length + 1) };
            var finance = EconomicFinance.Finance(country, housingMarket, flow.Claims, flow.Funding, flow.AtRisk / Math.Max(.001, flow.Claims), nominal);
            var transit = Math.Min(.40 * Math.Max(0, services), .65 * flow.TransitRevenue * quote);
            // Annual agriculture includes work in progress, not just goods entering stores.
            // Reclassify the service component without changing the GDP or harvest ledgers.
            if (_scenario.Id == "world-2000" && Exposure.For(country.Id).Agriculture is { } share)
            {
                var fieldWork = Math.Clamp(share * nominal * (.85 + .15 * observation.EnergyCoverage),
                    0, Math.Max(0, services + agri - transit) * .85);
                services += agri - fieldWork;
                agri = fieldWork;
            }
            var industries = EnterpriseEconomy.Branches(country, agri, energy, industry, services, tourism, jobs, payroll,
                capital, inventory, investment, exchange, flow.Inward * quote, transit,
                _scenario.Id == "world-2000" ? IndustrialAccounts.Survey(country.Id) : null,
                _scenario.Id == "world-2000" ? RuralProfile.For(country.Id) : null, worked, observation.PriceIndex,
                _scenario.Id == "world-2000" ? Parameters(month) : null);
            LivelihoodReport? livelihoods = null;
            if (_scenario.Id == "world-2000")
            {
                var (informal, shortHours) = Livelihoods.Employment(country, labour, hours, worked);
                livelihoods = new(informal, shortHours, flow.ForeignValueAdded, flow.ProfitPaid, flow.ProfitReceived,
                    nominal / quote + flow.Income, available / quote, flow.TransitCargo, flow.TransitRevenue,
                    transit / quote);
            }
            var living = EnterpriseEconomy.Households(country, finance, housingMarket, labour, available, spending, savings,
                payroll, essential, treasury.Progressive, livelihoods, allocated ? groupExpenses : null,
                _scenario.Countries[index].OpeningDemand?.IncomeShares);
            var real = observation.RealOutputUsd;
            var point = new EconomicPoint(month, real, observation.PriceIndex, living.MedianWage / Math.Max(.001, observation.PriceIndex),
                nominal, realIndustry, realServices, harvest, realEnergy, -imports)
            { Employment = observation.Employment, EmployedPeople = employed };
            var history = comparable.Add(point);
            if (history.Length > 13) history = history.RemoveAt(0);
            // The producer and labour series restart when borders move. For CPI
            // retain the actual lagged price indices of the continuing administration.
            var prices = old?.PreviousPrices;
            if (comparable.Length == 0 && prices == null && old?.History.Length > 0)
                prices = [.. old.History.TakeLast(12).Select(p => p.Prices)];
            var inflation = history.Length >= 13 ? MarketDynamics.Growth(point.Prices, history[^13].Prices) :
                prices is { Length: 12 } earlier ? MarketDynamics.Growth(point.Prices, earlier[0]) : null;
            var wageGrowth = history.Length >= 13 ? MarketDynamics.Growth(point.RealWage, history[^13].RealWage) : null;
            var (cycle, annual, quarter) = MarketDynamics.Activity(history, observation.Employment, inflation, finance.CreditBoom);
            var anchor = _currencyAnchors[currency];
            var pegged = FixedRate(currency, old?.External);
            var pegSpread = pegged && _policyIssuers[currency] < 0
                ? opening.Currencies[currency].PolicyRate - opening.Currencies[anchor].PolicyRate : 0;
            var band = _scenario.Id == "world-2000" && quote > 0 && _euro >= 0 &&
                _scenario.Mandate(opening.Currencies[currency].Id)?.EuroParity > 0 && old?.External.FloatingAfterCrisis != true;
            if (band) pegSpread = opening.Currencies[currency].PolicyRate - opening.Currencies[_euro].PolicyRate;
            var commonCurrency = _externalMoney?[index] == true || _policyIssuers[currency] >= 0 || shared.Contains(currency) || conversions.Any(c => c.Currency == currency && c.On <= world.Date);
            var ownCurrency = 0d;
            foreach (var (partner, ordersWithinArea) in flow.Flows)
                if (settlement[partner] == settlement[index]) ownCurrency += ordersWithinArea.Sold - ordersWithinArea.Bought;
            var external = EconomicFinance.External(country, Math.Max(.001, nominal / quote), flow.Exports, flow.Imports,
                flow.Income, flow.Transfers, flow.Inward, flow.Outward, inflation, _regions[ids[0]].OpeningInflation ?? 0,
                _policyIssuers[currency] >= 0 || pegged, observation.EnergyCoverage, links?[index].NetBorrowingUsd ?? 0, pegSpread, band, _euro >= 0 && currency == _euro, globalStress, commonCurrency,
                _scenario.GlobalCalibration ? Math.Clamp((month.Year - _scenario.Start.Year - 5 + (month.Month - 1) / 12d) / 8, 0, 1) : 0,
                links?[index].BookedProfitUsd ?? 0,
                pegged && _scenario.History?.Currencies.GetValueOrDefault(country.Id)?.HistoricalRegime == "Currency board",
                (country.Budget?.ForeignFundPurchase ?? 0) / quote,
                _scenario.GlobalCalibration && _scenario.ReferenceExperiment ? month : null, flow.ReserveDeposit,
                _scenario.Id == "world-2000" ? Parameters(month) : null, flow.FieldIncome, settlementMonth: month, internalTradeUsd: ownCurrency);
            if (conversions.Any(c => c.Currency == currency && c.Anchor == _euro && c.Currency != c.Anchor && c.On == world.Date))
                external = EconomicFinance.JoinCurrencyArea(external, country.Progress?.Review?.Annual);
            external = external with
            {
                Other = flow.Other,
                Rates = _scenario.Id == "world-2000" ? TradeAccess.Rates(_scenario.Mandate(opening.Currencies[currency].Id), old?.External, quote) : null
            };
            if (world.Power?.Countries.GetValueOrDefault(country.Id) is { } power)
                external = external with { Electricity = power.Price };
            if (commonCurrency)
                external = external with { Target = .02, FloatingAfterCrisis = false };
            var funding = FundingCycle.Close(country, nominal,
                flow.Exposure / Math.Max(.001, flow.Imports + flow.Exports), squeeze,
                _randomEvents is null ? 1 : RandomEventCalendar.Sample(_scenario.EventSeed, month, "credit-reversal", country.Id),
                _scenario.Countries[index].OpeningDebtMillions / Math.Max(.001, 12 * _openingOutput[index]), annualNominal,
                interbank: flow.Funding * quote);
            if (links?[index] is { } financeLinks)
                funding = funding with { Stress = Math.Min(1, funding.Stress + .08 * financeLinks.Contagion) };
            FinancialCrisis? crisis = null;
            if (_scenario.Id == "world-2000")
            {
                var closingQuote = world.Currencies[currency];
                var previousPrices = comparable.Length > 0 ? comparable[^1].Prices : month == _scenario.Start ? 1 : point.Prices;
                crisis = FinancialCrises.Close(country, treasury, finance, external, funding,
                    closingQuote.UnitsPerDollar, point.Prices / Math.Max(.000001, previousPrices) - 1,
                    !commonCurrency && closingQuote.Id != "USD");
                if (crisis is { } shock)
                {
                    // Requests settle in next month's actual bank and FX ledgers.
                    var run = Math.Max(finance.RunShare, .045 * shock.BankingStress);
                    finance = finance with
                    {
                        RunShare = run,
                        DefaultPremium = Math.Max(finance.DefaultPremium, .008 * shock.BankingStress),
                        Condition = run > 0 && finance.Condition != "Insolvent" ? "Deposit flight" : finance.Condition
                    };
                    funding = funding with { Stress = Math.Max(funding.Stress, Math.Max(shock.BankingStress, .55 * shock.CurrencyStress)) };
                    external = external with
                    {
                        ExchangePressure = shock.CurrencyStress > 0 ? Math.Max(external.ExchangePressure, .25 * shock.CurrencyStress) : external.ExchangePressure,
                        PriceRegime = shock.Hyperinflation ? "Hyperinflation" : external.PriceRegime
                    };
                }
            }
            var exits = industries.Sum(i => i.Closed - i.Opened) / Math.Max(1d, industries.Sum(i => i.Small + i.Medium + i.Large));
            var demand = Math.Clamp(1 - .055 * funding.Stress - .045 * (living.ConsumptionPressure - .20) + .035 * (housingMarket.Price - 1) +
                .025 * Math.Clamp(wageGrowth ?? 0, -.3, .3) + (cycle == "Recession" ? -.012 : 0), .88, 1.07);
            var capacity = Math.Clamp(1 - .025 * labour.SkillShortage / Math.Max(1, workforce) - .25 * exits +
                .02 * labour.Commuters / Math.Max(1, workforce) - .015 * (external.Electricity - 1) +
                .04 * Math.Clamp((flow.Inward - flow.Outward) * quote / Math.Max(.001, nominal), -.1, .1), .92, 1.04);
            if (flow.Other is { } trade && EconomicHistory.Commerce(country.Id) is { } baseline)
            {
                if (trade.RealExchangeIndex is { } fxIndex)
                    demand *= 1 + .10 * Math.Clamp(fxIndex - 1, -.25, .2);
                demand *= 1 - .08 * Math.Min(1, baseline.Exports) * (1 - trade.ExportDemand);
                capacity *= 1 - .04 * Math.Min(1, baseline.Imports) * (1 - trade.InputCoverage);
            }
            if (flow.Mobility is { } mobility)
            {
                var income = mobility.CommuterIncomeUsd + mobility.RemittancesReceivedUsd - mobility.RemittancesPaidUsd;
                demand *= 1 + .10 * Math.Clamp(income * quote / Math.Max(.001, nominal), -.10, .10);
                capacity *= 1 + .15 * Math.Clamp((mobility.IncomingCommuters - mobility.OutgoingCommuters) /
                    Math.Max(1, workforce), -.10, .10);
            }
            if (country.Progress is { } previousProgress)
                capacity *= 1 - .20 * (1 - previousProgress.Chains.Average(x => x.Capacity))
                    - .02 * previousProgress.Finance.Contagion;
            if (country.Society?.Civic is { } civic)
            {
                var sectors = Exposure.For(country.Id);
                var sensitivity = Math.Clamp((sectors.Electronics ?? .025) + 4 * (sectors.Digital ?? .003), 0, 1);
                demand *= 1 + .12 * sensitivity * civic.TechCycle - .032 * civic.Risk;
                capacity *= 1 - .025 * civic.Dependency * funding.PartnerStress - .04 * civic.Risk;
            }
            // The buyer's last settled cycle is weighted by actual bilateral sales.
            if (EconomicHistory.OpenMarket(country.Id))
                demand *= 1 + .65 * Math.Clamp(flow.PartnerCycle * quote / Math.Max(.001, nominal), -.12, .08);
            var person = Math.Max(1, observation.Population);
            var ppp = Math.Pow(560 / Math.Max(1, _scenario.Countries[index].Opening?.PurchasingPower ?? 560), .28);
            var report = new EconomicReport(month, history, cycle, annual, quarter, inflation, wageGrowth,
                real * 1e6 / person, real * 1e6 / person * Math.Clamp(ppp, .65, 3),
                Contributions(history), industries, living, labour, housingMarket, treasury, finance, external,
                [.. contracts[index]], demand, capacity, funding, customs == null ? null : customs.Reports[index] with
                {
                    IndustrialDutyUsd = contracts[index].Sum(c => c.DeliveredUsd * c.Tariff),
                    RedirectedUsd = contracts[index].Sum(c => c.RedirectedUsd)
                });
            if (history.Length < 13 && prices is { } past)
                report = report with { PreviousPrices = [.. past.TakeLast(11), point.Prices] };
            if (MatureEconomy.Applies(country))
            {
                var sheet = MatureEconomy.Close(country, report, opening.Currencies[currency].PolicyRate, quote,
                    _scenario.Currencies[currency].UnitsPerDollar, !commonCurrency && !pegged && !band);
                var exportExposure = Math.Clamp(external.ExportsUsd * quote / Math.Max(1, nominal), 0, .65);
                var supplierDamage = ids.Sum(i =>
                    (opening.Regions[i].District?.Damage ?? 0) * opening.Regions[i].NominalOutput) / Math.Max(1, nominal);
                var cycleChange = Math.Clamp(flow.PartnerCycle * quote / Math.Max(1, nominal), -.07, .06);
                report = report with
                {
                    BalanceSheet = sheet,
                    DemandFactor = demand * (1 - (.013 + .028 * sheet.Deleveraging) * sheet.Stagnation - .08 * exportExposure * sheet.Appreciation + .28 * cycleChange),
                    CapacityFactor = capacity * (1 - .014 * sheet.DistressedFirms - .08 * sheet.OffshoreShare - .35 * supplierDamage)
                };
            }
            if (_scenario.Id == "world-2000" && ExportMarkets.Exposure(country.Id) > 0)
                report = report with
                {
                    ExportCycle = ExportMarkets.Close(country, report, opening, exchange, quote,
                        _scenario.Currencies[currency].UnitsPerDollar, nominal / quote, _scenario.Start)
                };
            if (_scenario.Id == "world-2000" && PetroleumEconomy.Profile(country.Id) is { } field &&
                world.Power?.Countries.GetValueOrDefault(country.Id) is { } grid &&
                _scenario.EnergyOrigins.TryGetValue(country.Id, out var origin))
            {
                var oil = PetroleumEconomy.Close(field, country, report with { Crisis = crisis }, world.Power, grid,
                    origin, quote, observation.NominalOutputUsd, !commonCurrency && world.Currencies[currency].Id != "USD",
                    RandomEventCalendar.Sample(_scenario.EventSeed, month, "oil-strike", country.Id));
                // Settlement ends the stoppage before experienced staff and supplier networks
                // have returned. The temporary loss fades during the recovery period.
                var recoveryCost = oil.StrikeMonths == 0 ? Math.Min(.15, 1.65 * (1 - oil.Expertise)) *
                    Math.Pow(Math.Min(1, oil.TruceMonths / 30d), 1.5) : 0;
                var disruption = oil.StrikeMonths > 0 ? .085 : 0;
                report = report with
                {
                    Petroleum = oil,
                    DemandFactor = report.DemandFactor * (1 - .09 * oil.Stress - .12 * oil.Informal - disruption),
                    CapacityFactor = report.CapacityFactor * (1 - .60 * oil.Scarring - recoveryCost - .075 * oil.Stress -
                        .08 * oil.GridStress - .09 * oil.DutchDisease - disruption)
                };
            }
            if (flow.Digital + flow.Royalties > 0)
                report = report with { DigitalExportsUsd = flow.Digital, RoyaltiesUsd = flow.Royalties };
            if (CurrencyScale.On(world.Currencies[currency].Id, month) is { } unit)
                report = report with { DisplayUnit = unit };
            if (crisis is not null) report = report with { Crisis = crisis };
            if (livelihoods is not null) report = report with { Livelihoods = livelihoods };
            var inherited = old == null && country.InheritedReservesUsd.HasValue ? country.Maturities : null;
            var openingDebt = old != null ? old.Treasury.ShortBonds + old.Treasury.MediumBonds + old.Treasury.LongBonds :
                inherited == null ? 0 : inherited.ShortTerm.Sum() + inherited.MediumTerm.Sum() + inherited.LongTerm.Sum();
            var calendar = inherited ?? BondMaturities.Reconcile(country.Maturities, old?.Treasury);
            var retainedDebt = EconomicFinance.CarryFactor(country, openingDebt, calendar, out var scheduled);
            var issues = month == _scenario.Start ? _scenario.Countries[index].Fiscal?.Treasury?.Issues : null;
            var initialStock = issues == null ? 0 : Math.Max(0, country.Debt - (country.Budget?.NewBorrowing ?? 0));
            countries[index] = country with
            {
                GovernmentSupport = Math.Max(0, country.GovernmentSupport - (treasury.ProgramMonths == 12 ? 1 : 0)
                    - (old != null ? 1.5 * Math.Max(0, labour.RetirementAge - old.Labour.RetirementAge) : 0)),
                Maturities = _scenario.GlobalCalibration && country.Debt > 0
                    ? BondMaturities.Close(calendar, treasury, retainedDebt, OfficialCredit.Open(issues, initialStock),
                        EconomicFinance.OfficialCarry(country, calendar, retainedDebt, openingDebt - scheduled),
                        initialStock * (issues?.Unsettled ?? 0), country.Budget?.OfficialRelief ?? 0) : null,
                EconomyReport = report,
                InheritedReservesUsd = null,
                Development = d with
                {
                    Stocks = flow.AdaptingInputsUsd > 0 && d.Stocks != null
                        ? d.Stocks with { AdaptingUsd = flow.AdaptingInputsUsd } : d.Stocks,
                    FertilityFactor = d.FertilityFactor * (1 - Math.Clamp(housingMarket.RentBurden - .28 + .2 * Math.Max(0, housingMarket.MortgageBurden - .4), 0, .25))
                    * (report.BalanceSheet is { } household ? 1 - MatureEconomy.FamilyCost(report)
                        - household.DeferredBirths + .85 * (old?.BalanceSheet?.DeferredBirths ?? 0) : 1)
                }
            };
            if (old is not null)
            {
                if (crisis is { DebtRelief: > 0 })
                    Publish("debt_relief", "Sovereign debt relief", "Creditors cancelled part of the outstanding external principal.");
                if (crisis is { CurrencyStress: >= .5 } && old.Crisis is not { CurrencyStress: >= .5 })
                    Publish("currency_crisis", "Currency crisis", "Foreign exchange pressure disrupted access to imports.");
                if (crisis?.Hyperinflation == true && old.Crisis?.Hyperinflation != true)
                    Publish("hyperinflation", "Hyperinflation", "Consumer prices rose by at least 50 percent in a month.");
                if (funding.Stress >= .5 && (old.Funding?.Stress ?? 0) < .5)
                    Publish("funding_squeeze", "Credit conditions tighten", squeeze
                        ? "International lenders reduced funding after a period of credit expansion."
                        : "Local financing tightened under pressure from bank or sovereign risk.");
                if (cycle != old.Cycle && cycle is "Recession" or "Depression" or "Recovery" or "Overheating")
                    Publish("business_cycle", cycle, "The latest three months of real output were compared with the preceding quarter.");
                if (treasury.Rating == "D" && old.Treasury.Rating != "D")
                    Publish("debt_distress", "Sovereign default", treasury.ForcedExtension > 0
                        ? "The government could not refinance maturing debt on agreed terms."
                        : "Persistent unpaid interest triggered an extension of short maturities.");
                if (treasury.ProgramMonths == 12) Publish("fund_program", "IMF stabilization program", "Conditional financing approved for twelve months.");
                if (finance.Condition != old.Finance.Condition && finance.Condition is "Deposit flight" or "Insolvent")
                    Publish("financial_stress", finance.Condition, "Funding and credit conditions deteriorated.");
                if (external.FloatingAfterCrisis && !old.External.FloatingAfterCrisis)
                    Publish("currency_float", "Exchange rate commitment ends", "The monetary authority exhausted its available reserves.");
            }
            void Publish(string kind, string title, string detail) =>
                (notices[index] ??= []).Add(new($"{world.Date:yyyyMMdd}-{kind}-{country.Id}", kind, world.Date, country.Id, null, title, detail, null));
        });
        foreach (var currency in shared)
        {
            if (world.Currencies[currency].Id is not ("XAF" or "XOF")) continue;
            var members = Enumerable.Range(0, countries.Length)
                .Where(i => _countryCurrencies[i] == currency && countries[i].EconomyReport != null)
                .OrderBy(i => countries[i].Id, StringComparer.Ordinal).ToArray();
            EconomicFinance.SettleReservePool(countries, members);
        }
        // The monetary union must settle before the national FX subledgers.
        if (_scenario.Id == "world-2000")
            ForCountries(index =>
            {
                var country = countries[index];
                if (country.EconomyReport is not { } report || country.Development is not { } d) return;
                var ids = moved?[index] ?? _countryRegions[index].RegionIndexes;
                var damage = ids.Sum(i => (opening.Regions[i].District?.Damage ?? 0) *
                    opening.Regions[i].NominalOutput) / Math.Max(1, report.History[^1].Nominal);
                var quote = opening.Currencies[_countryCurrencies[index]].UnitsPerDollar;
                report = report with { Merchandise = flows[index].Merchandise };
                var settled = EconomicLinksModel.Close(world.Countries[index], report, quote, weights,
                    flows[index].Flows, opening, world.Security, Math.Clamp(damage, 0, 1),
                    links?[index].NetBorrowingUsd ?? 0);
                if (report.Merchandise is { Support: > 0 } commerce && country.Budget != null)
                {
                    var payment = commerce.Support * quote;
                    var baseValue = ids.Sum(i => regions[i].Accounts?.Production.Industry.GrossOutput ?? 0);
                    country = BookInvestment(country, payment, duringSettlement: true);
                    foreach (var i in ids)
                    {
                        if (regions[i].Accounts is not { } account) continue;
                        var share = baseValue > 0 ? account.Production.Industry.GrossOutput / baseValue : 1d / ids.Length;
                        regions[i] = regions[i] with
                        {
                            Accounts = account with { DirectInvestment = account.DirectInvestment + payment * share }
                        };
                    }
                }
                countries[index] = country with
                {
                    EconomyReport = settled,
                    InheritedMerchandise = settled.Merchandise == null ? country.InheritedMerchandise : default,
                    Development = d with { FertilityFactor = d.FertilityFactor * (1 - .04 * settled.Links!.LivingPressure) }
                };
            });
        var events = world.Events.ToBuilder();
        foreach (var group in notices) if (group != null) events.AddRange(group);
        return world with { Countries = [.. countries], Regions = [.. regions], Events = events.ToImmutable(), Commodities = exchange };
    }

    private static double ResearchSpending(NationalTechnology? previous, NationalTechnology? current, DateOnly month,
        double output, double reference)
    {
        if (current is null) return 0;
        var funded = month.Month == 12 ? current.LastResearchShare * ((previous?.ResearchOutput ?? 0) + output) :
            current.FundedResearch;
        return Math.Max(0, funded - (previous?.FundedResearch ?? 0)) * reference;
    }

    private static ImmutableArray<GrowthContribution> Contributions(ImmutableArray<EconomicPoint> history)
    {
        if (history.Length < 2 || history[^2].Real <= 0) return [];
        var last = history[^2];
        var current = history[^1];
        var scale = 100 / last.Real;
        var items = new GrowthContribution[]
        {
            new("Industry", (current.IndustrialOutput - last.IndustrialOutput) * scale),
            new("Services", (current.ServicesOutput - last.ServicesOutput) * scale),
            new("Harvest", (current.Harvest - last.Harvest) * scale),
            new("Net energy", (current.Energy - last.Energy) * scale),
            new("Imported inputs", (current.ImportedInputs - last.ImportedInputs) * scale)
        };
        return [.. items, new("Public output, taxes and other", (current.Real - last.Real) * scale - items.Sum(i => i.Points))];
    }
}
