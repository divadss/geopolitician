using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private readonly Scenario _scenario;
    private readonly HashSet<string>? _capitalRegions;
    private readonly Dictionary<string, long>? _housingCapacity;
    private readonly HashSet<int> _sharedCurrencies;
    private readonly bool[]? _externalMoney;
    private readonly IReadOnlyDictionary<string, CivilTerminal> _terminals;
    private static readonly ParallelOptions RegionalWorkers = new() { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) };
    private readonly (int From, int To, double Units, bool ShockSource)[] _energyRoutes;
    private readonly RegionDefinition[] _regions;
    private readonly Lazy<DisasterAtlas> _hazards;
    private readonly RegionalEconomy[] _economies;
    private readonly int[] _countryCurrencies;
    private readonly int[] _regionCurrencies;
    private readonly int[] _regionCountries;
    private readonly int[][] _outboundEnergyRoutes;
    private readonly double[]? _domesticEnergy;
    private readonly int[] _currencyAnchors;
    private readonly int[] _policyIssuers;
    private readonly Conversion[] _datedCurrencyConversions;
    private readonly int _euro;
    private readonly int _dollar;
    private readonly (int[] RegionIndexes, double Satisfaction)[] _countryRegions;
    private readonly Dictionary<string, int> _regionIndex;
    private readonly Dictionary<string, int> _countryIndex;
    private readonly HashSet<int> _importersExposedToShock;
    private readonly FoodMarket? _foodMarket;
    private readonly HashSet<string> _nutritionRegions;
    private readonly Lazy<PowerMarket>? _power;
    private readonly Lazy<TransportProfile[]>? _transport;
    private readonly InlandTrade? _inland;
    private readonly Lazy<IndustrialTradeMarket>? _industrialTrade;
    private readonly CustomsUnion? _customs;
    private readonly ILookup<DateOnly, SeasonalHarvestShortfall> _seasonalHarvestShortfalls;
    private readonly HarvestWeather? _harvestWeather;
    private readonly (double MonthlyPerResident, double BeneficiariesPerResident)[] _pensions;
    private readonly TradePolicy? _tradePolicy;
    private readonly TourismMarket? _tourism;
    private readonly PublicServiceModel? _publicServices;
    private readonly Lazy<CivilTransportNetwork>? _civilTransport;
    private readonly PublicInvestmentModel? _publicInvestment;
    private readonly SecurityMap? _securityMap;
    private readonly Lazy<SecuritySimulation>? _security;
    private SecuritySimulation? SecurityModel => _security?.Value;
    private readonly MigrationMarket? _migration;
    private readonly TechnologyModel _technology;
    private readonly BankingModel?[] _banking;
    private readonly PublicSafetyModel?[] _safety;
    private readonly Lazy<InstitutionCalendar[]> _institutions;
    private readonly double[] _openingTaxFinancing;
    private readonly double[] _openingOutput;
    private readonly Dictionary<string, double> _openingFoodStock;
    private readonly RandomEventCalendar? _randomEvents;

    private readonly bool _useSimd;

    public Scenario PlayableScenario => _scenario;

    public WorldEngine(Scenario scenario) : this(scenario, NumericBatch.Automatic) { }

    private readonly CalibrationParameters _parameters;
    private readonly int _fromYear;
    private CalibrationParameters Parameters(DateOnly month) =>
        month.Year >= _fromYear ? _parameters : CalibrationParameters.Default;

    internal WorldEngine(Scenario scenario, bool useSimd, CalibrationParameters? parameters = null, int fromYear = 1)
        : this(scenario, useSimd, parameters, fromYear, null) { }

    // A series of same-day border changes needs fresh country indexes at
    // every step, but only the map in use should pay to build its calendars.
    // Keep the engine's numeric mode even when first accessed by a worker.
    private Lazy<T> Deferred<T>(Func<T> build) => new(() =>
    {
        using var mode = new NumericBatch.Scope(_useSimd);
        return build();
    });

    private WorldEngine(Scenario scenario, bool useSimd, CalibrationParameters? parameters, int fromYear, WorldEngine? sameMap)
    {
        _parameters = parameters ?? CalibrationParameters.Default;
        _fromYear = fromYear;
        using var numeric = new NumericBatch.Scope(useSimd);
        _useSimd = useSimd;
        scenario = AutonomousWorld.Open(scenario);
        _scenario = scenario;
        _protectiveGuards = scenario.Security?.Defense.Where(d => d.ProtectiveGuard)
            .Select(d => d.CountryId).ToHashSet(StringComparer.Ordinal) ?? [];
        _capitalRegions = scenario.CapitalRegions?.ToHashSet(StringComparer.Ordinal);
        if (scenario.Id == "world-2000" && scenario.EnergyOrigins.Count > 0)
        {
            var grid = sameMap?._power is { IsValueCreated: true } power ? power.Value : null;
            _power = Deferred(() => grid == null ? new PowerMarket(scenario) : new PowerMarket(scenario, grid));
        }
        _regions = [.. scenario.Countries.SelectMany(country => country.Regions)];
        _hazards = new(() => new(scenario, _regions));
        _marketLocations = sameMap?._marketLocations ?? [.. _regions.Select(r => MarketLocation.At(r.Longitude, r.Latitude))];
        var regionIndex = _regionIndex = _regions.Select((region, index) => (region.Id, index)).ToDictionary();
        _countryIndex = scenario.Countries.Select((country, index) => (country.Id, index)).ToDictionary();
        var currencies = scenario.Currencies.Select((currency, index) => (currency.Id, index))
            .ToDictionary(item => item.Id, item => item.index, StringComparer.Ordinal);
        _countryCurrencies = [.. scenario.Countries.Select(country => currencies[country.CurrencyId])];
        _housingCapacity = scenario.Migration?.Regions.ToDictionary(r => r.RegionId, r => r.HousingCapacity, StringComparer.Ordinal);
        foreach (var user in ScenarioIndex.For(scenario).ExternalMoneyUsers)
        {
            _externalMoney ??= new bool[scenario.Countries.Length];
            _externalMoney[_countryIndex[user]] = true;
        }
        _sharedCurrencies = _countryCurrencies.Where((_, i) => _externalMoney?[i] != true)
            .GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        _terminals = ScenarioIndex.For(scenario).Terminals;
        _regionCurrencies = [.. scenario.Countries.SelectMany((country, index) => country.Regions.Select(_ => _countryCurrencies[index]))];
        _regionCountries = [.. scenario.Countries.SelectMany((country, index) => country.Regions.Select(_ => index))];
        _currencyAnchors = [.. scenario.Currencies.Select(currency => currency.Peg is { } peg ? currencies[peg.Anchor] : -1)];
        // Keep local accounting units even when policy is set by a foreign
        // issuer. Ordinary adjustable exchange-rate pegs retain their own rate.
        _policyIssuers = [.. scenario.Currencies.Select(unit => unit.PolicyRateIssuer is { } issuer
            ? currencies.GetValueOrDefault(issuer, -1) : -1)];
        _dollar = currencies.GetValueOrDefault("USD", -1);
        _euro = currencies.GetValueOrDefault("EUR", -1);
        _datedCurrencyConversions = scenario.History?.MonetaryCalendar is { } calendar
            ? [.. scenario.Countries.SelectMany(country => calendar.Countries.GetValueOrDefault(country.Id) ?? [],
                (country, change) => (country.CurrencyId, Change: change)).Where(item => item.Change.Peg is not null)
                .Select(item => new Conversion(currencies[item.CurrencyId], currencies[item.Change.Peg!.Anchor], item.Change.On, item.Change.Peg.Ratio))]
            : [];
        var trends = scenario.Countries.Select(country =>
        {
            var index = currencies[country.CurrencyId];
            var anchored = scenario.Currencies[index].Peg != null || _policyIssuers[index] >= 0;
            return scenario.GlobalCalibration ? MarketDynamics.PriceTrend(country, scenario.Start.Year, anchored) : .02;
        }).ToArray();
        _economies = [.. scenario.Countries.SelectMany((country, i) => country.Regions.Select(region =>
            new RegionalEconomy(region, scenario.Currencies[currencies[country.CurrencyId]].UnitsPerDollar,
                region.Opening ?? country.Opening, scenario.SeasonalHouseholdEnergy,
                country.Fiscal?.PayrollContributionRate ?? 0, scenario.GlobalCalibration,
                scenario.GlobalCalibration ? country.Fiscal?.CivilPurchasesShare : null, scenario.Start, country.OpeningDemand, country.Historical,
                trends[i])))];
        _countryRegions = new (int[], double)[scenario.Countries.Length];
        var offset = 0;
        for (var index = 0; index < _countryRegions.Length; index++)
        {
            var country = scenario.Countries[index];
            var opening = country.Opening ?? OpeningStatistics.Default;
            var satisfaction = country.Regions.Sum(region => (region.Opening ?? opening).Satisfaction * region.Population)
                / country.Regions.Sum(region => region.Population);
            var count = country.Regions.Length;
            _countryRegions[index] = (Enumerable.Range(offset, count).ToArray(), satisfaction);
            offset += count;
        }

        var source = scenario.Countries.FirstOrDefault(country => country.Id == scenario.Shock?.SourceCountryId);
        var sourceRegions = source?.Regions.Select(region => region.Id).ToHashSet() ?? [];
        _energyRoutes = [.. scenario.EnergyLinks.Select(link => (
            regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyUnits * RouteAccess(scenario.History, link),
            sourceRegions.Contains(link.FromRegionId)))];
        if (scenario.GlobalCalibration)
        {
            _domesticEnergy = [.. _regions.Select(r => r.EnergyProduction - r.EssentialEnergy - r.IndustrialEnergy)];
            foreach (var route in _energyRoutes)
            {
                _domesticEnergy[route.From] -= route.Units;
                _domesticEnergy[route.To] += route.Units;
            }
        }
        _importersExposedToShock = _energyRoutes.Where(route => route.ShockSource).Select(route => route.To).ToHashSet();
        _outboundEnergyRoutes = [.. Enumerable.Range(0, _energyRoutes.Length).GroupBy(index => _energyRoutes[index].From)
            .Select(group => group.ToArray())];
        _inland = sameMap?._inland ?? (scenario.GlobalCalibration && scenario.Id == "world-2000" ? new InlandTrade(scenario) : null);
        // A region needs a population ledger to settle hunger deaths exactly once.
        _nutritionRegions = scenario.GlobalCalibration && scenario.Security?.VitalRates is { } vitalRates
            ? vitalRates.Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal) : [];
        _foodMarket = sameMap?._foodMarket ?? (scenario.FoodMarket is { } market ? new FoodMarket(market, regionIndex, scenario.Start, scenario.GlobalCalibration
            ? _regions.ToDictionary(region => region.Id, region => region.Population, StringComparer.Ordinal) : null, _inland, scenario.Id == "world-2000" ? scenario : null)
        { UseSimd = useSimd } : null);
        if (scenario.GlobalCalibration && scenario.Id == "world-2000")
        {
            _customs = sameMap?._customs ?? new CustomsUnion(scenario);
            _transport = sameMap?._transport is { IsValueCreated: true } routes ? routes :
                Deferred(() => TransportMonth.Opening(scenario));
        }
        if (scenario.GlobalCalibration || scenario.IndustrialTrade.Count > 0)
            _industrialTrade = sameMap?._industrialTrade is { IsValueCreated: true } trade ? trade :
                Deferred(() => new IndustrialTradeMarket(scenario.IndustrialTrade, regionIndex, _regions, _regionCurrencies, _regionCountries,
                    scenario.GlobalCalibration ? new CommercialNetwork(scenario, _regions, _regionCountries, _regionCurrencies, regionIndex, _customs) : null, _inland));
        _seasonalHarvestShortfalls = (scenario.SeasonalHarvestShortfalls ?? [])
            .Where(item => _countryIndex.ContainsKey(item.CountryId)).ToLookup(item => item.Month);
        _harvestWeather = scenario.HarvestWeather is { } weather ? new(scenario, weather, regionIndex) : null;
        var pensionPlans = (scenario.Pensions ?? []).ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        _pensions = [.. scenario.Countries.Select(country =>
        {
            if (!pensionPlans.TryGetValue(country.Id, out var pension)) return default;
            var population = country.Regions.Sum(region => region.Population);
            return (pension.AnnualSpendingMillions / 12 / population, (double)pension.OpeningBeneficiaries / population);
        })];
        _tradePolicy = sameMap?._tradePolicy ?? (scenario.GlobalCalibration && scenario.Security != null ? new(scenario) : null);
        _tourism = sameMap?._tourism ?? (scenario.Tourism is { } tourism ? new TourismMarket(scenario, tourism, regionIndex) : null);
        _publicServices = sameMap?._publicServices ?? (scenario.PublicServices is { } services ? new PublicServiceModel(scenario, services, regionIndex) : null);
        if (scenario.CivilTransport is { } transport)
            _civilTransport = sameMap?._civilTransport is { IsValueCreated: true } civil ? civil :
                Deferred(() => new CivilTransportNetwork(scenario, transport));
        _publicInvestment = sameMap?._publicInvestment ?? (scenario.PublicInvestment is { } publicInvestment ? new(scenario, publicInvestment, regionIndex) : null);
        if (scenario.Security is { } security)
        {
            _securityMap = new(scenario, security);
            _security = Deferred(() => new SecuritySimulation(scenario, security, Parameters, _securityMap));
        }
        _migration = sameMap?._migration ?? (scenario.Migration is { } migration ? new(scenario, migration, regionIndex) : null);
        _technology = sameMap?._technology ?? new(scenario);
        var banking = (scenario.Banking ?? []).ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        _banking = [.. scenario.Countries.Select((country, index) => banking.TryGetValue(country.Id, out var item)
            ? new BankingModel(item, scenario.Currencies[_countryCurrencies[index]].ReferenceRate, scenario.GlobalCalibration) : null)];
        var civicByRegion = (scenario.CivicInputs ?? []).ToLookup(input => input.RegionId, StringComparer.Ordinal);
        var regionalPopulation = _regions.ToDictionary(region => region.Id, region => region.Population, StringComparer.Ordinal);
        _safety = [.. scenario.Countries.Select(country =>
        {
            var inputs = country.Regions.SelectMany(region => civicByRegion[region.Id]).ToArray();
            return scenario.Map == "earth" || country.Safety is not null || inputs.Length > 0
                ? new PublicSafetyModel(country, inputs, regionalPopulation) : null;
        })];
        _openingFoodStock = scenario.FoodMarket?.Regions.ToDictionary(profile => profile.RegionId,
            profile => profile.OpeningStock, StringComparer.Ordinal) ?? [];
        var profiles = _openingInstitutions = scenario.Countries.Select(InstitutionProfiles.Opening).ToArray();
        _institutions = Deferred<InstitutionCalendar[]>(() =>
        {
            var reforms = (scenario.InstitutionalReforms ?? []).ToLookup(reform => reform.CountryId, StringComparer.Ordinal);
            return [.. scenario.Countries.Select((country, index) =>
                new InstitutionCalendar(profiles[index], reforms[country.Id].ToArray(), country.InstitutionEvidence,
                    country.ModeledPolitics || scenario.GlobalCalibration, scenario.OpeningLaws?.GetValueOrDefault(country.Id)))];
        });
        _agenda = Deferred(() => new Agenda(scenario, _institutions.Value, _safety));
        _openingTaxFinancing = [.. profiles.Select(profile => profile.Practice.Financing.Tax)];
        _openingOutput = [.. scenario.Countries.Select(country => country.Regions.Sum(region => region.MonthlyOutputMillions))];
        if (scenario.RandomEvents is { Count: > 0 })
            _randomEvents = new(scenario, [.. _countryRegions.Select(country => country.RegionIndexes)]);
    }

    public WorldState Create()
    {
        using var mode = new NumericBatch.Scope(_useSimd);
        var countries = _scenario.Countries.Select((country, index) => ElectionCalendar.Initialize(new CountryState(country.Id,
            (country.Opening ?? OpeningStatistics.Default).GovernmentSupport, country.IncomeTaxRate,
            1, 0, 0, 0, country.OpeningDebtMillions, default, 1, Safety: _safety[index]?.Create(),
            Institutions: _institutions.Value[index].Open(_scenario.Start), Banking: _banking[index]?.Open(),
            Access: AccessState.Open(country),
            ForeignPrincipal: OfficialCredit.Dollars(country.Fiscal?.Treasury?.Issues,
                country.OpeningDebtMillions, _scenario.Currencies[_countryCurrencies[index]]),
            InheritedReservesUsd: _scenario.Id == "world-2000" ? EconomicHistory.Commerce(country.Id)?.Reserves : null),
            country, _scenario.Start, _scenario.Map != "earth")).ToImmutableArray();
        var regions = _economies.Select((economy, index) => economy.Create(_openingFoodStock.GetValueOrDefault(_regions[index].Id, 1.5))).ToImmutableArray();
        if (_transport != null) regions = [.. regions.Select((r, i) => r with { Transport = _transport.Value[i].Network })];
        var world = new WorldState(_scenario.Start, 0, regions,
            countries,
            [.. _scenario.Currencies.Select((currency, index) => new CurrencyState(currency.Id,
                _policyIssuers[index] < 0 ? currency.ReferenceRate : _scenario.Currencies[_policyIssuers[index]].ReferenceRate,
                currency.UnitsPerDollar))],
            [.. new double[_energyRoutes.Length]], [], Security: SecurityModel?.Open(countries), Technology: _technology.Open(regions));
        if (_scenario.Id == "world-2000")
            world = world with
            {
                Security = MaritimeAccounts.Register(_scenario, world, world.Security,
                MaritimeAccounts.Yards(_scenario, world), world.Date, opening: true)
            };
        world = RestoreMandates(RestoreCommunities(RestoreFaith(OpenAccounts(WithEuropeanOpening(world), initial: true))));
        return _scenario.GlobalCalibration || _scenario.OpeningCalibrationCatalog is not null
            ? world with { Regions = OpeningEnergyCoverage(world) } : world;
    }

    // A snapshot can belong to a different constitutional map than the last one advanced.
    // Rebuild region-indexed services once per change, including after a branch restore.
    private WorldEngine? _successor;
    private WorldEngine For(WorldState state, bool cache = true)
    {
        var states = state.Constitution?.States ?? [];
        var measures = state.Security?.Measures ?? [];
        bool IncludesChanges(Scenario s) => s.Countries.Length == state.Countries.Length &&
            (s.Security?.Sanctions?.Count(TradePolicy.IsDynamic) ?? 0) == measures.Length &&
            measures.All(x => s.Security!.Sanctions!.Value.Contains(x.Restriction)) &&
            SameTerritory(s.Successions, states) &&
            (state.Constitution?.Order?.Governments.All(g => !_countryIndex.TryGetValue(g.Id, out var i) ||
                s.Countries[i].Name == g.Name && s.Countries[i].Flag == g.Flag) ?? true) &&
            (state.Security?.AdditionalDisputes is not { } extra || extra.All(x => s.Security!.Disputes.Any(d => d.Id == x.Id)));
        if (IncludesChanges(_scenario)) return this;
        var cached = _successor;
        if (cached != null && IncludesChanges(cached._scenario)) return cached;
        // At appends measures and disputes without changing the map. A new
        // country replaces the catalog and invalidates every regional index.
        var scenario = _scenario.At(state);
        // An unchanged catalog cannot make further progress on redispatch.
        if (ReferenceEquals(scenario, _scenario)) return this;
        var next = new WorldEngine(scenario, _useSimd, _parameters, _fromYear,
            scenario.Countries == _scenario.Countries ? this : null);
        if (cache) _successor = next;
        return next;
    }

    // Restoring another branch can keep state IDs while changing the regions
    // assigned to them, or the grid inherited on the day of independence.
    private static bool SameTerritory(ImmutableArray<Independence> catalog, ImmutableArray<Independence> states)
    {
        if (catalog == states) return true;
        if (catalog.Length != states.Length) return false;
        for (var i = 0; i < states.Length; i++)
        {
            var a = catalog[i];
            var b = states[i];
            if (ReferenceEquals(a, b)) continue;
            if (a.Id != b.Id || a.Parent != b.Parent || a.Name != b.Name || a.Flag != b.Flag ||
                a.Since != b.Since || a.Terms != b.Terms || !a.Regions.SequenceEqual(b.Regions)) return false;
        }
        return true;
    }

    public bool CanRestore(WorldState state) => For(state).Matches(state);
    private bool Matches(WorldState state) =>
        state.Date >= _scenario.Start &&
        !state.Regions.IsDefault && !state.Countries.IsDefault &&
        !state.Currencies.IsDefault && !state.EnergyFlows.IsDefault &&
        state.Regions.Select(region => region.Id).SequenceEqual(_regions.Select(region => region.Id)) &&
        state.Countries.Select(country => country.Id).SequenceEqual(_scenario.Countries.Select(country => country.Id)) &&
        state.Currencies.Select(currency => currency.Id).SequenceEqual(_scenario.Currencies.Select(currency => currency.Id)) &&
        (state.EnergyFlows.Length == _energyRoutes.Length || _scenario.OriginalEnergyRouteCount is { } original &&
            state.EnergyFlows.Length >= original && state.EnergyFlows.Length < _energyRoutes.Length);

    public WorldState RestoreEnergyRoutes(WorldState state) => state.EnergyFlows.Length == _energyRoutes.Length
        ? state : state with { EnergyFlows = state.EnergyFlows.AddRange(new double[_energyRoutes.Length - state.EnergyFlows.Length]) };

    public WorldState RestoreElections(WorldState state, Func<string, WorldEvent?>? readEvent = null)
    {
        if (For(state) is { } current && current != this) return current.RestoreElections(state, readEvent);
        ImmutableArray<CountryState>.Builder? countries = null;
        for (var index = 0; index < _scenario.Countries.Length; index++)
        {
            var previous = state.Countries[index];
            var restored = previous.Institutions?.HasState == false ? previous :
                ElectionCalendar.Restore(previous, _scenario.Countries[index], state.Date, readEvent);
            if (restored.Safety is null && _safety[index] is { } model) restored = restored with { Safety = model.Create() };
            // A settled development report already uses the calibrated institutional baseline.
            // Reapplying opening evidence here can overwrite later constitutional changes.
            var institutions = restored.Progress != null && restored.Institutions != null
                ? restored.Institutions
                : _institutions.Value[index].Restore(restored.Institutions, _scenario.Start);
            if (restored.Access == null && institutions.HasState && _scenario.Countries[index].Access != null)
                restored = restored with { Access = AccessState.Open(_scenario.Countries[index]) };
            if (!ReferenceEquals(institutions, restored.Institutions)) restored = restored with { Institutions = institutions };
            if (restored.Politics is { } politics)
            {
                var cabinet = Portfolio.Expand(politics.Ministers, restored, _scenario.Countries[index]);
                if (cabinet != politics.Ministers) restored = restored with { Politics = politics with { Ministers = cabinet } };
            }
            if (!ReferenceEquals(previous, restored))
            {
                countries ??= state.Countries.ToBuilder();
                countries[index] = restored;
            }
        }
        return RestoreMandates(RestoreCommunities(RestoreFaith(WithEuropeanOpening(countries is null ? state : state with { Countries = countries.ToImmutable() }))));
    }

    public WorldState RestoreOpeningBanking(WorldState state)
    {
        if (state.Date != _scenario.Start) return state;
        ImmutableArray<CountryState>.Builder? countries = null;
        for (var index = 0; index < _banking.Length; index++)
        {
            if (_banking[index] is not { } bank || state.Countries[index].Banking is not null) continue;
            countries ??= state.Countries.ToBuilder();
            countries[index] = state.Countries[index] with { Banking = bank.Open() };
        }
        return countries is null ? state : state with { Countries = countries.ToImmutable() };
    }

    public WorldState RestoreStapleStocks(WorldState state)
    {
        if (!_scenario.GlobalCalibration || _scenario.FoodMarket is not { } market) return state;
        var profiles = market.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        ImmutableArray<RegionState>.Builder? regions = null;
        for (var index = 0; index < state.Regions.Length; index++)
        {
            var region = state.Regions[index];
            if (!profiles.TryGetValue(region.Id, out var profile)) continue;
            var accounts = region.Accounts;
            // Settled demand tracks residents and can differ from the opening profile.
            // A confirmed food account already has an authoritative closing stock.
            if (accounts?.Food is not null || state.Security?.PlayerEffects?.GetValueOrDefault(region.Id)?.StockChanged == true) continue;

            var stock = profile.OpeningStock;
            if (accounts is not null)
            {
                var current = accounts.Month.Month;
                var recent = profile.Harvests().MinBy(m => (current - m + 12) % 12);
                var elapsed = (current - recent + 12) % 12;
                stock = Math.Max(0, profile.AnnualHarvest * profile.Fraction(recent) - (elapsed + 1) * profile.MonthlyDemand);
            }
            if (region.FoodStock == stock) continue;
            regions ??= state.Regions.ToBuilder();
            regions[index] = region with { FoodStock = stock };
        }
        return regions is null ? state : state with { Regions = regions.ToImmutable() };
    }

    public WorldState RestoreSecurity(WorldState state, bool openingDisputes = false)
    {
        if (For(state) is { } current && current != this) return current.RestoreSecurity(state, openingDisputes);
        if (SecurityModel is null) return state;
        var restored = openingDisputes && state.Date == _scenario.Start ? SecurityModel.RestoreOpening(state.Security, state.Countries)
            : state.Security is { } security ? SecurityModel.RestoreDefense(security, state.Countries, state.Date) : null;
        return ReferenceEquals(restored, state.Security) ? state : state with { Security = restored };
    }

    public WorldState NegotiatePeace(WorldState state, WorldCommand command) => _securityMap is not null
        ? PeaceNegotiations.Order(state, command) : throw new InvalidOperationException("The scenario has no security rules.");

    public WorldState NegotiateCeasefire(WorldState state, WorldCommand command) => _securityMap is not null
        ? CeasefireNegotiations.Order(state, command) : throw new InvalidOperationException("The scenario has no security rules.");

    public WorldState OrderTrade(WorldState state, WorldCommand command) =>
        For(state).SecurityModel?.OrderTrade(state, command) ?? throw new InvalidOperationException("This world has no trade consultations.");

    public WorldState OrderEquipment(WorldState state, WorldCommand command) => EquipmentPurchasing.Order(_scenario, state, command);

    public WorldState OrderFleet(WorldState state, WorldCommand command) => OrderArmy(state, command);

    public WorldState OrderArmy(WorldState state, WorldCommand command) => SecurityModel?.OrderArmy(state, command)
        ?? throw new InvalidOperationException("This world has no maritime regions.");

    internal Action<PowerMarket.PlantMonth>? ObservePlantMonth { get; init; }

    public WorldState Advance(WorldState state, bool shockEnabled, bool harvestShortfallEnabled = true,
        bool transportRestrictionEnabled = true, bool schoolStaffShortageEnabled = true, bool healthcareRestrictionEnabled = true,
        bool terminalDisruptionEnabled = true)
    {
        var effective = For(state);
        // Keep the experiment in force across new disputes, trade measures and borders,
        // including the first day after the intervention is lifted on the parent engine.
        if (effective != this && effective.TradeTrial != TradeTrial) effective.TradeTrial = TradeTrial;
        using var mode = new NumericBatch.Scope(effective._useSimd);
        if (state.Regions[0].Faith == null && effective._scenario.Id == "world-2000") state = effective.RestoreFaith(state);
        if (state.Regions[0].Communities == null && effective._scenario.Id == "world-2000") state = effective.RestoreCommunities(state);
        var next = effective.AdvanceDay(state, shockEnabled, harvestShortfallEnabled,
            transportRestrictionEnabled, schoolStaffShortageEnabled, healthcareRestrictionEnabled, terminalDisruptionEnabled, ObservePlantMonth);
        if (effective._scenario.GlobalCalibration) next = effective.AdvanceDisasters(next);
        var result = effective.OpinionThresholds(state, CollectiveDefense.ApplyPoliticalCosts(next));
        result = effective.ApplyCampaignSettlements(state, result);
        result = TerritorialControl.PreserveTitles(state, result);
        if (result.Date.Day == 1 && (effective._scenario.GlobalCalibration || result.PlayerStates != null))
            result = effective.For(result).ClosePublicAffairs(result);
        if (result.Date.Day == 1 && effective._scenario.GlobalCalibration)
            result = effective.For(result).CloseIntelligence(result, ObserveThreats);
        if (result.PlayerStates != null) result = ReviewPlayerStates(result, state);
        // A stand-down or change of government approved today takes precedence over departure.
        if (result.Security?.Preparations is { Length: > 0 })
            result = effective.For(result).ReviewPreparations(result);
        if (effective._scenario.GlobalCalibration)
        {
            result = WarAccountability.OnDeclaration(effective._scenario, result);
            result = GeneralStaff.Review(result);
        }
        if (effective._scenario.Id == "world-2000")
        {
            if (result.Date.Day == 1)
            {
                var current = effective.For(result);
                result = current.CloseCommunities(current.CloseFaith(result, true), true);
                WorldHealth.Validate(result);
            }
            else if (result.Countries.Length != state.Countries.Length ||
                result.Security?.Administration != state.Security?.Administration &&
                !(result.Security?.Administration ?? []).SequenceEqual(state.Security?.Administration ?? []))
            {
                var current = effective.For(result);
                result = current.CloseCommunities(current.CloseFaith(result, false), false);
            }
        }
        // Retain one prior term, including during review of a provisional return.
        for (var i = 0; i < result.Countries.Length; i++)
        {
            var country = result.Countries[i];
            if (country.Assembly is not { } chamber || chamber.Election != result.Date) continue;
            var before = i < state.Countries.Length && state.Countries[i].Id == country.Id
                ? state.Countries[i] : state.Countries.FirstOrDefault(c => c.Id == country.Id);
            if (before?.Assembly is not { Provisional: false } old || old.Election >= chamber.Election) continue;
            var updated = country with { Assembly = chamber with { PreviousSeats = old.Seats } };
            result = result with { Countries = result.Countries.SetItem(i, updated) };
        }
        return result;
    }

    private WorldState AdvanceDay(WorldState state, bool shockEnabled, bool harvestShortfallEnabled,
        bool transportRestrictionEnabled, bool schoolStaffShortageEnabled, bool healthcareRestrictionEnabled,
        bool terminalDisruptionEnabled, Action<PowerMarket.PlantMonth>? observePlants)
    {
        var date = state.Date.AddDays(1);
        if (date.Day != 1)
        {
            ImmutableArray<CountryState>.Builder? updated = null;
            ImmutableArray<WorldEvent>.Builder? electionEvents = null;
            foreach (var index in _agenda.Value.Due(state.Countries, date))
            {
                var previous = state.Countries[index];
                var definition = _scenario.Countries[index];
                var electionDue = previous.Institutions?.HasState != false && ElectionCalendar.IsDue(previous, definition, date);
                var institutionsDue = _institutions.Value[index].IsDue(previous, date);
                var safety = _safety[index];
                var civicDue = safety?.IsDue(previous.Safety, date) == true;
                if (!electionDue && !civicDue && !institutionsDue) continue;

                electionEvents ??= ImmutableArray.CreateBuilder<WorldEvent>();
                var current = electionDue ? ElectionCalendar.Advance(previous, definition, date, electionEvents, seed: _scenario.EventSeed) : previous;
                if (institutionsDue) current = _institutions.Value[index].Advance(current, date, electionEvents);
                if (civicDue) current = current with { Safety = safety!.Advance(previous.Safety!, date, electionEvents) };
                if (!ReferenceEquals(previous, current))
                {
                    updated ??= state.Countries.ToBuilder();
                    updated[index] = current;
                }
            }
            var dayCountries = updated?.ToImmutable() ?? state.Countries;
            var security = state.Security;
            if (SecurityModel is not null && security is not null)
                security = SecurityModel.Advance(security, dayCountries, date,
                    electionEvents ??= ImmutableArray.CreateBuilder<WorldEvent>(), state.Migration, state.Regions, state.CivilTransport,
                    currencies: state.Currencies, constitution: state.Constitution);
            var daily = state with
            {
                Date = date,
                Revision = state.Revision + 1,
                Countries = dayCountries,
                Events = electionEvents?.ToImmutable() ?? [],
                Security = security,
            };
            if (date.Day != 2 || _scenario is not { Id: "world-2000", GlobalCalibration: true }) return daily;
            return date.Month switch
            {
                2 => ReviewConstitution(daily),
                5 or 8 or 11 => ReviewStatusBallots(daily),
                _ => daily
            };
        }

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var timer = new SettlementTimer();
        var shock = shockEnabled ? _scenario.Shock : null;
        var shockStarts = shock?.Start == date;
        var shockEnds = shock?.End == date;
        var shockId = shock is null ? null : EventId(shock.Start, "energy_supply_cut", shock.SourceCountryId);
        if (shock is not null && (shockStarts || shockEnds))
        {
            const string type = "energy_supply_cut";
            events.Add(new(EventId(date, type, shock.SourceCountryId), type, date, shock.SourceCountryId,
                null, shockStarts ? "Energy exports disrupted" : "Energy exports restored",
                shockStarts ? FormattableString.Invariant($"Contracted deliveries were reduced by {shock.LostShare:P0} through {shock.End.AddDays(-1):dd MMM yyyy}.")
                    : "Contracted export volumes returned to their usual level.",
                shockEnds ? shockId : null));
        }

        // At the first instant of the new month, settle production in the month that just ended.
        state = OpenAccounts(state);
        var month = new DateOnly(state.Date.Year, state.Date.Month, 1);
        var randomEvents = _randomEvents?.Close(state, month, date, events);
        if (state.Disasters != null)
        {
            randomEvents ??= new();
            for (var j = 0; j < state.Regions.Length; j++)
            {
                if (state.Regions[j].Hazard is not { } h) continue;
                randomEvents.Add("production", j, -h.Production, h.Cause);
                randomEvents.Add("care", j, -h.Care, h.Cause);
                randomEvents.Add("harvest", j, -h.Harvest, h.Cause);
            }
        }
        var presence = DisplacementLedger.PresenceChanges(state.Security, state.Migration);
        var children = (state.Security?.VitalBalances ?? []).ToDictionary(balance => balance.RegionId, balance => balance.ChildrenBelow(15));
        var movedRegions = AccountingRegions(state.Security);
        var defenseRegions = movedRegions?.Select((indexes, index) => (_scenario.Countries[index].Id, Regions: indexes.Select(i => _regions[i]).ToArray()))
            .ToDictionary(item => item.Id, item => item.Regions, StringComparer.Ordinal);
        var yards = _scenario.Id == "world-2000" ? MaritimeAccounts.Yards(_scenario, state) : null;
        var defense = SecurityModel is not null && state.Security is { } securityState
            ? SecurityModel.Close(securityState, month, state, defenseRegions, presence, events, yards) : default;
        var resistance = defense.State?.Occupations?.ToDictionary(o => o.RegionId,
            o => .04 * o.Resistance + (o.Disrupted ? .09 : 0));
        foreach (var title in defense.State?.Administration ?? [])
            if (CampaignAims.Resistance(title, month) is > 0 and var hostility)
            {
                resistance ??= [];
                resistance[title.RegionId] = Math.Max(resistance.GetValueOrDefault(title.RegionId), hostility * .13);
            }
        var collectionLoss = FieldOperations.CollectionLoss(defense.State);
        var mines = defense.State?.Clearance?.ToDictionary(h => h.Region, h => .055 * h.Hazard);
        var reviews = defense.State?.Defense.ToDictionary(f => f.CountryId, f => f.Industry?.Review);
        var investment = _publicInvestment?.Plan(state, month, movedRegions, reviews);
        // Share the same settled market pressure with the actual and comparison accounts.
        var nuclear = defense.State?.NuclearAffairs;
        if (nuclear is not null && state.Security is { } original)
            state = state with { Security = original with { NuclearAffairs = nuclear } };
        var marketShock = nuclear?.MarketShock ?? 0;
        var energyPriceFactor = (1 + .6 * marketShock) * (state.Commodities?.EnergyCost ?? 1);
        var serviceReports = defense.State?.Defense.ToDictionary(force => force.CountryId, force => force.Service, StringComparer.Ordinal);
        var aid = defense.State is { } closedSecurity ? SecurityModel!.DeliverAid(state, closedSecurity, month, date, events) : default;
        var exposure = state.Security?.Transport?.Exposure;
        if (_scenario.CivilTransport != null && state.Regions.Any(r => r.Infrastructure?.Transport > 0 || r.Hazard != null))
        {
            var terminalLosses = (exposure ?? []).ToDictionary(x => x.TerminalId);
            foreach (var terminal in _scenario.CivilTransport.Terminals)
            {
                var region = state.Regions[_regionIndex[terminal.RegionId]];
                var loss = Math.Max(InfrastructureLedger.Transport(region),
                    (terminal.Mode == "port" ? region.Hazard?.Port : region.Hazard?.Airport) ?? 0);
                var days = DateTime.DaysInMonth(month.Year, month.Month);
                if (loss * days > (terminalLosses.GetValueOrDefault(terminal.Id)?.LostCapacityDays ?? 0))
                    terminalLosses[terminal.Id] = new(terminal.Id, days, loss * days, region.Hazard?.Cause ?? region.Infrastructure?.CauseId, loss);
            }
            exposure = [.. terminalLosses.Values];
        }
        var terminals = _civilTransport?.Value.Open(month, terminalDisruptionEnabled, exposure, investment, state.Security?.PlayerEffects);
        if (yards != null && terminals != null) terminals.StartShipping(_scenario, state, month, yards, TradeTrial?.Passages);
        var shockActive = shock is not null && state.Date >= shock.Start && state.Date < shock.End;
        using var importBuffer = new Scratch(_regions.Length);
        using var exportBuffer = new Scratch(_regions.Length);
        var imports = importBuffer.Values;
        var exports = exportBuffer.Values;
        var energyFlows = new double[_energyRoutes.Length];
        var embargoes = _scenario.Id == "world-2000" ? WarCoalition.HostilePairs(state.Security) : null;
        bool Blocked(int i)
        {
            if (embargoes is not { Count: > 0 }) return false;
            var link = _energyRoutes[i];
            var a = _regionCountries[link.From];
            var b = _regionCountries[link.To];
            return a != b && embargoes.Contains(BilateralDiplomacy.Key(state.Countries[a].Id, state.Countries[b].Id));
        }
        for (var index = 0; index < _energyRoutes.Length; index++)
        {
            var route = _energyRoutes[index];
            energyFlows[index] = Blocked(index) ? 0 : route.Units * (shockActive && route.ShockSource ? 1 - shock!.LostShare : 1);
            if (_regionCountries[route.From] != _regionCountries[route.To])
            {
                energyFlows[index] *= 1 - .25 * marketShock;
                if (_scenario.GlobalCalibration)
                    energyFlows[index] *= AutonomousWorld.Availability(_scenario.EventSeed, month, state.Regions[route.From]);
            }
        }
        string?[]? restrictedRoutes = null;
        var settledSecurityAccounts = aid.State is { } securityAccounts
            ? SecurityModel!.RestrictEnergy(securityAccounts, month, energyFlows, out restrictedRoutes) : null;
        if (_scenario.GlobalCalibration)
        {
            var cuts = ProtectDomesticEnergy(state, month, date, movedRegions, energyFlows, ref restrictedRoutes, events);
            if (settledSecurityAccounts is not null)
                settledSecurityAccounts = settledSecurityAccounts with { EnergyExportCuts = cuts };
        }
        double[]? stapleCapacities = null;
        if (settledSecurityAccounts is not null)
            settledSecurityAccounts = SecurityModel!.RestrictStaples(settledSecurityAccounts, month, out stapleCapacities);
        var conflict = settledSecurityAccounts is { } afterRestrictions
            ? SecurityModel!.CloseConflictEffects(afterRestrictions, month, date, events) : default;
        energyFlows = terminals?.Settle(TerminalTraffic.Energy, energyFlows) ?? energyFlows;
        if (terminals is not null && state.CivilTransport?.Movements is { } previousMovements &&
            previousMovements.Any(item => item.DeferredEnergy > 0))
        {
            using var commitments = new Scratch(_regions.Length);
            var committed = commitments.Values;
            for (var index = 0; index < _energyRoutes.Length; index++) committed[_energyRoutes[index].From] += energyFlows[index];
            var surplus = _regions.Select((region, index) => (region.Id, Quantity: Math.Max(0,
                state.Regions[index].EnergyStock + region.EnergyProduction - _economies[index].HouseholdEnergyDemand(month.Month)
                - _economies[index].IndustrialDemand(state.Regions[index]) - committed[index])))
                .ToDictionary(item => item.Id, item => item.Quantity, StringComparer.Ordinal);
            terminals.RecoverDeferredEnergy(previousMovements, energyFlows, surplus,
                index => !Blocked(index) && restrictedRoutes?[index] is null && (!shockActive || !_energyRoutes[index].ShockSource));
        }
        var restrictedImporters = new Dictionary<int, string>();
        for (var index = 0; index < _energyRoutes.Length; index++)
        {
            var route = _energyRoutes[index];
            var volume = energyFlows[index];
            var restrictionCause = terminals?.ImporterCause(TerminalTraffic.Energy, _regions[route.To].Id) ?? restrictedRoutes?[index];
            if (restrictionCause is not null) restrictedImporters.TryAdd(route.To, restrictionCause);
            imports[route.To] += volume;
            exports[route.From] += volume;
        }

        var domesticEnergy = BalanceDomesticEnergy(state, month, movedRegions, imports, exports);
        var regions = new RegionState[_regions.Length];
        var countries = new CountryState[_countryRegions.Length];
        var proposedRates = new TaxDecision?[_countryRegions.Length];
        var crisisRisk = CrisisDiplomacy.InvestmentRisk(state.Security);
        var inflation = new Dictionary<string, (double WeightedChange, double Weight, double WeightedOpenness)>(StringComparer.Ordinal);
        var fiscal = PlanFiscalPolicies(state, month, movedRegions, reviews, out var civilFunding);
        timer.Next("opening");
        var accountingOwners = CommercialNetwork.AccountingOwners(_regionCountries, movedRegions);
        var compact = CompactPayments(state, month, fiscal, date, events, movedRegions);
        var localGrants = RegionalGrants(state, compact, movedRegions);
        var serviceSettlement = _publicServices?.Close(state, month, schoolStaffShortageEnabled, healthcareRestrictionEnabled,
            conflict.Pressure, presence, investment, civilFunding, randomEvents, accountingOwners, localGrants);
        if (serviceSettlement is { } publishedServices)
        {
            events.AddRange(publishedServices.Events);
        }
        var harvest = _scenario.FoodMarket?.Shortfall;
        var harvestShock = harvestShortfallEnabled && harvest?.Month == month ? harvest : null;
        var harvestCause = harvestShock is null ? null : EventId(date, "harvest_shortfall", harvestShock.RegionId);
        Dictionary<int, HarvestAdjustment>? seasonalLosses = null;
        foreach (var shortfall in harvestShortfallEnabled ? _seasonalHarvestShortfalls[month] : [])
        {
            var cause = EventId(date, "harvest_shortfall", shortfall.CountryId);
            events.Add(new(cause, "harvest_shortfall", date, shortfall.CountryId, null, "Food harvest falls short",
                FormattableString.Invariant($"The model applies a {shortfall.LostShare:P1} harvest reduction. {shortfall.Source}"), null));
            seasonalLosses ??= [];
            foreach (var regionIndex in _countryRegions[_countryIndex[shortfall.CountryId]].RegionIndexes)
                seasonalLosses.Add(regionIndex, new(shortfall.LostShare, cause));
        }
        if (_harvestWeather is not null) seasonalLosses = _harvestWeather.Settle(month, date, seasonalLosses, events);
        foreach (var (i, country) in state.Countries.Index())
        {
            if (country.Exposure is not { WaterLoss: > 0 } drought) continue;
            seasonalLosses ??= [];
            foreach (var j in _countryRegions[i].RegionIndexes)
            {
                var oldLoss = seasonalLosses.GetValueOrDefault(j);
                seasonalLosses[j] = new(1 - (1 - oldLoss.LostShare) * (1 - .18 * drought.WaterLoss),
                    oldLoss.CauseId ?? EventId(date, "river_crisis", country.Id));
            }
        }
        if (randomEvents is not null) seasonalLosses = randomEvents.AdjustHarvest(seasonalLosses, _regions.Length);
        // Scripted incidents already have calibrated regional production losses.
        if (_scenario.GlobalCalibration)
            seasonalLosses = NuclearAftermath.Harvest(nuclear, _regions.Length, _regionIndex, seasonalLosses);
        if (terminals?.Shipping?.ReliefArrivals is { Count: > 0 } arrivals)
        {
            aid.Regions ??= new FoodAidAllocation[_regions.Length];
            ReceiveMaritimeAid(state, date, accountingOwners, arrivals, aid.Regions, events);
        }
        aid.Regions = EmergencyRelief(state, date, movedRegions, aid.Regions, ref stapleCapacities, events);
        state = PrimarySector.Prepare(state, _scenario, _regions, accountingOwners, month, seasonalLosses, randomEvents);
        var food = _foodMarket?.Close(state, month, harvestShortfallEnabled, terminals, aid.Regions, stapleCapacities,
            harvestAdjustments: seasonalLosses, populationChanges: presence, owners: accountingOwners);
        if (food != null && state.Regions.Any(r => r.Accounts?.Food?.Nutrition?.ExportBan == true))
        {
            foreach (var owner in FoodMarket.ExportBans(state.Regions, accountingOwners).Order())
            {
                var countryId = state.Countries[owner].Id;
                events.Add(new($"{date:yyyyMMdd}/food-export-ban/{countryId}", "food_export_ban", date, countryId,
                    null, "Omezení vývozu jídla", "Domácí zásobování dostalo tento měsíc přednost před komerčním vývozem.", null));
            }
        }
        var reliefLoads = new Dictionary<int, double>();
        var regionalAid = RegionalRelief(state, month, date, movedRegions, food, aid.Regions, events, reliefLoads);
        var maritimeAid = MaritimeRelief(state, month, date, movedRegions, food, terminals, regionalAid, events, reliefLoads);
        var foodAid = CrisisRelief(state, date, accountingOwners, food, terminals, maritimeAid, events, reliefLoads);
        timer.Next("services-food");
        var restrictions = transportRestrictionEnabled ? _tourism?.Restrictions(state, month) ?? [] : [];
        var origins = restrictions.ToLookup(r => r.FromRegionId);
        var destinations = restrictions.ToLookup(r => r.ToRegionId);
        EnergyBalance[]? allottedEnergy = null;
        TourismSettlement? tourism = null;
        TourismSettlement? normalTourism = null;
        if (_tourism is not null)
        {
            allottedEnergy = new EnergyBalance[_regions.Length];
            var serviceCapacity = new double[_regions.Length];
            var travelFunding = new double[_regions.Length];
            // Each region belongs to exactly one accounting owner. This step
            // writes disjoint slots. Allocation and aggregation stay in source order.
            void AssessCountry(int countryIndex)
            {
                var country = _scenario.Countries[countryIndex];
                var previousCountry = state.Countries[countryIndex];
                var ratio = AdjustTaxBase(country, previousCountry);
                var pensionPerResident = previousCountry.Institutions?.HasState != false && previousCountry.Institutions?.UsesMoney != false
                    ? _pensions[countryIndex].MonthlyPerResident * (previousCountry.PublicAccounts?.Law.PensionFactor ?? 1) : 0;
                var pensionCurrency = state.Currencies[_countryCurrencies[countryIndex]].UnitsPerDollar;
                var eligible = RetirementRules.Eligible(previousCountry);
                foreach (var index in movedRegions?[countryIndex] ?? _countryRegions[countryIndex].RegionIndexes)
                {
                    var previous = state.Regions[index];
                    var economy = _economies[index];
                    allottedEnergy[index] = economy.AllocateEnergy(previous, month.Month, imports[index], exports[index]);
                    var (populationChange, retirementBase, contractJobs) = LabourBases(previousCountry.Development, _regions[index].Population,
                        presence.GetValueOrDefault(previous.Id), children.GetValueOrDefault(previous.Id), state.Migration, previous.Id);
                    var localRate = state.Currencies[_regionCurrencies[index]].UnitsPerDollar;
                    populationChange += (long)Math.Round(retirementBase * _pensions[countryIndex].BeneficiariesPerResident * (1 - eligible));
                    var pensions = pensionPerResident * retirementBase * eligible * localRate / pensionCurrency;
                    var constraints = RegimeCalendar.ProductionConstraints(previousCountry, previous.Id,
                        conflict.Pressure?.GetValueOrDefault(previous.Id).ProductionLoss ?? 0);
                    (serviceCapacity[index], travelFunding[index]) = economy.AssessTravel(previous, month, allottedEnergy[index],
                        localRate,
                        previousCountry.Institutions?.HasState == false ? 0 : previousCountry.IncomeTaxRate, ratio * (1 - collectionLoss.GetValueOrDefault(previous.Id)),
                        food?.Supplies[index], defense.Regions?.GetValueOrDefault(previous.Id) ?? default, foodAid?[index] ?? default,
                        ProductionLoss(constraints.Loss, index),
                        populationChange, pensions,
                        fiscal[countryIndex].PayrollRate, fiscal[countryIndex].FlexibleTransfers, civilFunding[index], constraints.Labour * Productivity(previousCountry, previous.Id) * (state.Security?.PlayerEffects?.GetValueOrDefault(previous.Id)?.Productivity ?? 1), energyPriceFactor,
                        previousCountry.EconomyReport?.Labour.HiringDemand ?? 0,
                        previousCountry.EconomyReport?.Crisis?.PriceMultiplier ?? 1, previousCountry, fiscal[countryIndex].ExtraTransfers, fiscal[countryIndex].Taxes,
                        localGrants?.GetValueOrDefault(index).Services ?? 0, fiscal[countryIndex].PayShare, contractJobs);
                    if (previousCountry.Institutions?.UsesMoney == false) travelFunding[index] = 0;
                }
            }
            ForCountries(AssessCountry);
            tourism = _tourism.Close(state, month, serviceCapacity, travelFunding, transportRestrictionEnabled, terminals,
                randomEvents: randomEvents, restrictions: restrictions);
            if (restrictions.Length > 0)
            {
                normalTourism = _tourism.Close(state, month, serviceCapacity, travelFunding, restrictionEnabled: false,
                    terminals, recordTerminals: false, randomEvents: randomEvents);
            }
        }
        if (terminals is not null)
        {
            events.AddRange(terminals.Events);
        }
        timer.Next("tourism");
        var tradeContacts = new HashSet<TradeContact>();
        var contracts = _scenario.GlobalCalibration ? _scenario.Countries.Select(_ => new List<SupplyContract>()).ToArray() : null;
        var customs = _customs?.Review(state, date, events);
        var pool = _scenario.Id == "world-2000" ? SouthernAfrica.Pool(state, _scenario) : null;
        var europeanBudget = EuropeanBudget(state, month, movedRegions);
        var support = DevelopmentGrants(state, fiscal, europeanBudget, compact);
        var licences = LicenceIncome.Settle(state, _countryIndex, _openingOutput, _countryCurrencies);
        var europe = state.Europe is { } union
            ? EuropeanIntegration.Close(union, _scenario, state, date, europeanBudget, customs?.TradeVote, events) : null;
        var mobility = _transport is null ? null : new TransportMonth(_scenario, state, month, _regions, _regionIndex,
            accountingOwners, _regionCurrencies, _transport.Value, presence);
        var industrialTrade = _industrialTrade?.Value.Close(state, movedRegions, tradeContacts, contracts, customs, terminals?.Shipping, mobility?.FreightFactors, mobility?.Waterways);
        var transportFuel = mobility?.Measure(industrialTrade, tourism?.State, food?.Market);
        var construction = new PowerConstruction();
        var power = _power?.Value.Close(state, month, energyFlows, terminals?.Shipping, events, transportFuel, customs, construction, Parameters(month), observePlants);
        var sharedOil = ResourceFinance.SharedOil(state, _countryIndex, power);
        if (customs != null && industrialTrade != null)
            SettlePrimaryDuties(state, movedRegions, customs, industrialTrade, energyFlows, energyPriceFactor, food?.Market, power);
        var securityStateForApproval = (state.Security?.Defense ?? []).ToDictionary(f => f.CountryId, f => f.Burden);
        timer.Next("trade-power");
        // The comparison has its own shipping ledger. Regional accounts only
        // read the already settled deliveries and terminal disruption causes.
        var funded = conflict.State;
        void MeasureTradeImpacts()
        {
            if (funded is not null && food is not null)
                funded = SecurityModel!.MeasureTradeImpacts(funded, state, month, harvestShortfallEnabled, _foodMarket!, food.Market,
                    terminals, aid.Regions, seasonalLosses, presence, accountingOwners);
        }

        var bankClosures = new BankingModel.BankingMonth?[countries.Length];
        var reports = new ImmutableArray<WorldEvent>.Builder[countries.Length];
        using var surplusBuffer = new Scratch(_regions.Length);
        var regionalSurpluses = surplusBuffer.Values;
        ForCountries(index =>
        {
            var notices = reports[index] = ImmutableArray.CreateBuilder<WorldEvent>();
            var definition = _scenario.Countries[index];
            var previous = state.Countries[index];
            var investmentRisk = Economy.Adjust(previous.CrisisInvestmentRisk, Math.Min(.4, crisisRisk.GetValueOrDefault(previous.Id) + .5 * marketShock), 0.35);
            var hasState = previous.Institutions?.HasState != false;
            var usesMoney = previous.Institutions?.UsesMoney != false;
            var pension = _pensions[index];
            var eligible = RetirementRules.Eligible(previous);
            var pensionPerResident = hasState && usesMoney ? pension.MonthlyPerResident * (previous.PublicAccounts?.Law.PensionFactor ?? 1) : 0;
            var incomeTaxRate = hasState ? previous.IncomeTaxRate : 0;
            var salesTaxRate = previous.SalesRate(definition.SalesTaxRate);
            var policy = fiscal[index];
            var cabinet = previous.DeploymentMandate != null ? state.PlayerStates?.Find(previous.Id)?.Office : null;
            var currency = state.Currencies[_countryCurrencies[index]];
            var ratio = AdjustTaxBase(definition, previous);
            var (openingRegions, openingSatisfaction) = _countryRegions[index];
            var regionalIndexes = movedRegions?[index] ?? openingRegions;
            var powerBook = power?.Countries.GetValueOrDefault(definition.Id);
            var energyTrade = powerBook?.Trade;
            if (energyTrade != null && powerBook?.Nuclear?.Fuel is { } fuel)
                energyTrade = energyTrade with
                {
                    PurchasesUsd = energyTrade.PurchasesUsd + (fuel.Contract?.Price ?? 0) * fuel.Imports,
                    SalesUsd = energyTrade.SalesUsd + fuel.SalesUsd
                };
            var levy = _scenario.Id == "world-2000" && powerBook != null
                ? ResourceFinance.Assessment(power!, powerBook, definition.Id, previous.EconomyReport?.Petroleum,
                    previous.PublicAccounts?.Law.Taxes.ResourceRate) : (double?)null;
            var mining = policy.Taxes?.Minerals ?? default;
            var levyWeight = levy > 0 || mining.Assessed > 0 ? regionalIndexes.Sum(i => ResourceFinance.Weight(_regions[i])) : 0;
            double resourceReceipts = 0, otherDutyUsd = 0;
            var energyWeight = regionalIndexes.Sum(i => _regions[i].MonthlyOutputMillions);
            // Detailed exporters use the measured oil and gas mix in RegionalEconomy.
            // Aggregate other deposits once per economy, outside the regional loop.
            var extraction = _scenario.GlobalCalibration && ExporterProfile.For(definition.Id) == null
                ? DevelopmentModel.Extraction(energyWeight, _scenario.Currencies[_countryCurrencies[index]].UnitsPerDollar,
                    _scenario.EnergyOrigins.GetValueOrDefault(definition.Id), powerBook?.Fuels, previous.Progress?.Minerals ?? [])
                : default;
            var fleet = licences?[index] ?? default;
            var rent = policy.Taxes?.RentUsd ?? 0;
            var concession = previous.Institutions?.HasState == false ? 0 : previous.Primary?.Concessions ?? 0;
            var rights = energyWeight > 0 ? (fleet.InwardUsd + rent + concession) / energyWeight : 0;
            var projectFunds = previous.Progress?.Finance.ProjectFundingUsd ?? 0;
            var (bank, nationalSurplus) = PrepareBanking(index, regionalIndexes, regionalSurpluses, state, month, currency,
                policy.Credit?.Limit, (randomEvents?.Get("credit", index).Factor ?? 1) * (1 - marketShock) *
                (1 - .32 * (previous.EconomyReport?.Funding?.Stress ?? 0)));
            bankClosures[index] = bank;
            var delegated = previous.Institutions?.Government is { Districts.Length: > 0 };
            ImmutableArray<LocalAppropriation>.Builder? localAppropriations = null;
            var entries = new FiscalEntries();
            double companyReceipts = 0, realServices = 0;
            double nominal = 0, incomeTax = 0, salesTax = 0, publicServices = 0, publicConsumption = 0, transfers = 0, publicInvestment = 0;
            double weightedSatisfaction = 0, purchasingPower = 0, disruptionTransfers = 0, alternativeServices = 0;
            double pensionPayments = 0, publicMaintenance = 0, payrollContributions = 0;
            WorldEvent? civicCause = null;
            string? disruptionCause = null;
            long people = 0, pensionPopulation = 0;
            foreach (var regionIndex in regionalIndexes)
            {
                var old = state.Regions[regionIndex];
                var region = _regions[regionIndex];
                var staple = food?.Supplies[regionIndex];
                var pressure = conflict.Pressure?.GetValueOrDefault(region.Id) ?? default;
                var populationChange = presence.GetValueOrDefault(region.Id);
                var present = region.Population + populationChange;
                var (workingAgeChange, pensionBasis, contractJobs) = LabourBases(previous.Development, region.Population,
                    populationChange, children.GetValueOrDefault(region.Id), state.Migration, region.Id);
                var localCurrency = state.Currencies[_regionCurrencies[regionIndex]];
                var referenceRate = _scenario.Currencies[_regionCurrencies[regionIndex]].ReferenceRate;
                var fiscalRate = currency.UnitsPerDollar / localCurrency.UnitsPerDollar;
                var privateSurplus = regionalSurpluses[regionIndex];
                var creditShare = nationalSurplus > 0 ? privateSurplus * fiscalRate / nationalSurplus : 1d / regionalIndexes.Length;
                var credit = bank?.Terms(creditShare, fiscalRate, privateSurplus);
                var seasonalHarvest = seasonalLosses?.GetValueOrDefault(regionIndex);

                if (previous.EconomyReport is { } prior)
                {
                    var delayed = (long)Math.Round(pensionBasis * pension.BeneficiariesPerResident * (1 - eligible));
                    workingAgeChange += delayed;
                    if (MatureEconomy.Applies(previous) && previous.Development is { } demographic)
                    {
                        // Part-time work after retirement is compatible with a pension.
                        var demand = Math.Clamp(10 * prior.Labour.Vacancies / Math.Max(1, prior.Labour.Workforce), 0, .35);
                        workingAgeChange += (long)Math.Round(pensionBasis * MatureEconomy.SeniorPressure(demographic) * demand);
                    }
                }
                var pensions = pensionPerResident * pensionBasis * eligible / fiscalRate;
                pensionPopulation += pensionBasis;
                var constraints = RegimeCalendar.ProductionConstraints(previous, region.Id, pressure.ProductionLoss);
                var emergencyLoss = 0d;
                if (powerBook?.Nuclear is { EmergencyUsd: > 0 } plantEmergency)
                    foreach (var station in plantEmergency.Stations)
                        if (station.Region == region.Id && station.RecoveryMonths > 0)
                            emergencyLoss = Math.Max(emergencyLoss, .09 * Math.Min(1, station.RecoveryMonths / 36d));
                var labour = constraints.Labour;
                if (extraction.Share > 0 && workingAgeChange > 0 && region.Population > 0)
                {
                    var specialized = RegionalProfile.Specialization(region.Id) is "Mining" or "Energy";
                    labour *= DevelopmentModel.ExtractionLabourFactor(extraction.Share * (specialized ? 1 : .55),
                        extraction.Volume, 1 + (double)workingAgeChange / region.Population);
                }
                var levyShare = levyWeight > 0 ? ResourceFinance.Weight(region) / levyWeight * localCurrency.UnitsPerDollar : 0;
                var next = _economies[regionIndex].Close(old, month, imports[regionIndex], exports[regionIndex],
                    localCurrency.UnitsPerDollar, localCurrency.PolicyRate, referenceRate, incomeTaxRate,
                    definition.IncomeTaxRate, ratio * (1 - collectionLoss.GetValueOrDefault(region.Id)), salesTaxRate, staple, allottedEnergy?[regionIndex],
                    tourism?.Regions[regionIndex], civilFunding[regionIndex], hasState, usesMoney,
                    defense.Regions?.GetValueOrDefault(region.Id) ?? default, foodAid?[regionIndex] ?? default, investmentRisk,
                    ProductionLoss(Math.Max(constraints.Loss, emergencyLoss), regionIndex), workingAgeChange,
                    pressure.CapitalDamageShare + (1 - pressure.CapitalDamageShare) *
                    (old.ServiceDamage?.On == month ? old.ServiceDamage.CapitalShare : 0),
                    credit, seasonalHarvest?.LostShare ?? 0,
                    investment?.SpendingLimit(regionIndex) ?? 0, investment?.OperatingCost(regionIndex) ?? 0,
                    pensions, investment?.MaintenanceCost(regionIndex) ?? 0, policy.PayrollRate, policy.FlexibleTransfers, industrialTrade?[regionIndex] ?? default,
                    labour * Productivity(previous, region.Id) * (1 + (previous.Bureau?.IndustrialKnowledge ?? 0)) * (state.Security?.PlayerEffects?.GetValueOrDefault(region.Id)?.Productivity ?? 1) * (previous.EconomyReport?.CapacityFactor ?? 1) * (old.Community?.Productivity ?? 1) * (old.District?.Productivity ?? 1), energyPriceFactor,
                    _scenario.GlobalCalibration ? previous : null, state.Commodities?.MaterialCost ?? 1,
                    powerBook, state.Security?.PlayerEffects?.GetValueOrDefault(region.Id)?.Wages ?? 1, residents: present,
                    projectFunding: energyWeight > 0 ? projectFunds * localCurrency.UnitsPerDollar * region.MonthlyOutputMillions / energyWeight : 0,
                    extractionLevy: levy * levyShare, mining: mining.Scale(levyShare),
                    licenceFees: rights * region.MonthlyOutputMillions * localCurrency.UnitsPerDollar,
                    extraTransfers: policy.ExtraTransfers, assessment: policy.Taxes, renewalShare: policy.Renewal,
                    energyEquipmentShare: policy.EnergyEquipmentShare,
                    exportProceeds: energyWeight > 0 ? (energyTrade?.SalesUsd ?? 0) * localCurrency.UnitsPerDollar *
                        region.MonthlyOutputMillions / energyWeight : 0,
                    grant: localGrants?.GetValueOrDefault(regionIndex) ?? default, payShare: policy.PayShare, contractJobs: contractJobs);
                var productionCause = randomEvents?.Get("production", regionIndex).Cause ?? pressure.CauseId;
                if (productionCause is not null) next = next with { CauseId = productionCause };
                var accounts = next.Accounts!;
                if (_scenario.Id == "world-2000" && hasState && definition.Fiscal != null)
                {
                    var transfer = (civilFunding[regionIndex] - policy.CivilFunding) *
                        Economy.PublicServiceBudget(region.MonthlyOutputMillions, old.PriceIndex);
                    var industry = RegionalBalance.Employer(region.Id)?.Sector;
                    if (transfer != 0 || industry != null)
                        accounts = accounts with { ServiceEqualization = transfer, DominantIndustry = industry };
                }
                if (energyTrade != null)
                {
                    // External invoices replace the proxy flows. Domestic energy
                    // production and consumption retain their local book price.
                    var weight = energyWeight > 0 ? region.MonthlyOutputMillions / energyWeight : 1d / regionalIndexes.Length;
                    var rate = localCurrency.UnitsPerDollar;
                    var deltaIn = rate * (energyTrade.PurchasesUsd * weight -
                        imports[regionIndex] * RegionalEconomy.EnergyPriceUsd * energyPriceFactor);
                    var deltaOut = rate * ((energyTrade.SalesUsd + energyTrade.TransitUsd) * weight -
                        exports[regionIndex] * RegionalEconomy.EnergyPriceUsd * energyPriceFactor);
                    var e = accounts.Expenditure;
                    accounts = accounts with
                    {
                        Expenditure = e with
                        {
                            Imports = e.Imports + deltaIn,
                            Exports = e.Exports + deltaOut,
                            EnergyValuation = deltaIn - deltaOut
                        }
                    };
                }
                if (domesticEnergy is not null && domesticEnergy[regionIndex] != 0)
                    accounts = accounts with { DomesticEnergyNet = domesticEnergy[regionIndex] };
                if (seasonalHarvest?.CauseId is { } seasonalCause && accounts.Food is { } seasonalFood)
                    accounts = accounts with { Food = seasonalFood with { CauseId = seasonalCause } };
                if (terminals?.ImporterCause(TerminalTraffic.Food, region.Id) is { } foodRestrictionCause && accounts.Food is { } staples)
                    accounts = accounts with { Food = staples with { CauseId = foodRestrictionCause } };
                var travelRestrictionCause = terminals?.ImporterCause(TerminalTraffic.Passengers, region.Id) ??
                    randomEvents?.Get("tourism", regionIndex).Cause ?? nuclear?.MarketCause;
                if (travelRestrictionCause is not null && accounts.Tourism is { } trips)
                    accounts = accounts with { Tourism = trips with { CauseId = travelRestrictionCause } };
                if (!ReferenceEquals(next.Accounts, accounts)) next = next with { Accounts = accounts };
                var energyDisruptionCause = shockActive && _importersExposedToShock.Contains(regionIndex) ? shockId
                    : restrictedImporters.GetValueOrDefault(regionIndex);
                // Track the episode separately from CauseId, which can be replaced
                // by a harvest or another event while the shortage is still active.
                var episode = old.EnergyShortageId;
                if (next.EnergyCoverage < 1 - 1e-8 && energyDisruptionCause != null && hasState)
                    disruptionTransfers += (1 - next.EnergyCoverage) * region.MonthlyOutputMillions * .025 * fiscalRate;
                if (episode == null && (next.EnergyCoverage < .95 ||
                    energyDisruptionCause != null && next.EnergyCoverage < 1 - 1e-8))
                {
                    episode = EventId(date, "regional_energy_shortage", region.Id);
                    next = next with { CauseId = episode };
                    var disruption = new WorldEvent(episode, "regional_energy_shortage", date, definition.Id, region.Id,
                        "Industry constrained by energy supplies",
                        FormattableString.Invariant($"Available energy covered {next.EnergyCoverage:P1} of industrial demand. Employment changed by {(next.Employment - old.Employment) * 100:+0.00;-0.00;0.00} percentage points."),
                        energyDisruptionCause);
                    notices.Add(disruption);
                    if (energyDisruptionCause != null && old.EnergyCoverage >= 1) civicCause ??= disruption;
                }
                else if (episode != null && next.EnergyCoverage >= 1 - 1e-8)
                {
                    var id = EventId(date, "regional_energy_recovery", region.Id);
                    next = next with { CauseId = id };
                    notices.Add(new(id, "regional_energy_recovery", date, definition.Id, region.Id,
                        "Industrial energy demand met", "Deliveries covered production needs. Employment recovers gradually.",
                        episode));
                    episode = null;
                }
                if (next.EnergyShortageId != episode) next = next with { EnergyShortageId = episode };
                if (energyDisruptionCause != null && episode != null) disruptionCause ??= episode;
                if (harvestCause is not null && accounts.Food is { } foodAccounts)
                {
                    if (region.Id == harvestShock!.RegionId)
                    {
                        notices.Add(new(harvestCause, "harvest_shortfall", date, definition.Id, region.Id,
                            "Food harvest falls short",
                            FormattableString.Invariant($"The harvest was {harvestShock.LostShare:P0} below normal. Domestic food demand had priority over exports."),
                            null));
                        next = next with { Accounts = accounts with { Food = foodAccounts with { CauseId = harvestCause } } };
                    }
                    else if (staple is { ExposedToShortfall: true } && foodAccounts.UnmetDemand > 1e-10)
                    {
                        var id = EventId(date, "food_import_shortage", region.Id);
                        notices.Add(new(id, "food_import_shortage", date, definition.Id, region.Id, "Food imports run short",
                            FormattableString.Invariant($"Purchases covered {foodAccounts.Consumed / foodAccounts.Demand:P1} of food demand after imports."),
                            harvestCause));
                        next = next with { Accounts = accounts with { Food = foodAccounts with { CauseId = id } } };
                    }
                }
                if (restrictions.Length > 0 && next.Accounts?.Tourism is { } observedTravel)
                {
                    if (origins[region.Id].MaxBy(r => r.LostShare) is { } restriction)
                    {
                        var travelCause = EventId(date, "passenger_route_restriction", region.Id);
                        notices.Add(new(travelCause, "passenger_route_restriction", date, definition.Id, region.Id,
                            "Passenger connection restricted",
                            FormattableString.Invariant($"The affected connection lost {restriction.LostShare:P0} of its passenger capacity this month."),
                            null));
                        next = next with { Accounts = next.Accounts with { Tourism = observedTravel with { CauseId = travelCause } } };
                    }
                    if (destinations[region.Id].MaxBy(r => r.LostShare) is { } inbound &&
                        normalTourism?.Regions[regionIndex] is { } normal)
                    {
                        var travelCause = EventId(date, "passenger_route_restriction", inbound.FromRegionId);
                        var lostTrips = normal.Accounts.OvernightTrips + normal.Accounts.DayTrips
                            - observedTravel.OvernightTrips - observedTravel.DayTrips;
                        if (lostTrips > 0)
                        {
                            var id = EventId(date, "visitor_arrivals_reduced", region.Id);
                            notices.Add(new(id, "visitor_arrivals_reduced", date, definition.Id, region.Id,
                                "Passenger limits reduce arrivals",
                                FormattableString.Invariant($"The destination received {lostTrips:N0} fewer overnight and day visitors than with the usual connection."),
                                travelCause));
                            next = next with { Accounts = next.Accounts with { Tourism = observedTravel with { CauseId = id } } };
                        }
                    }
                }
                if (serviceSettlement?.Reports[regionIndex] is { } serviceReport)
                {
                    next = next with
                    {
                        PublicServices = serviceReport,
                        EducationCoverage = serviceReport.Education is { } intake && intake.IntakeMonth == month
                            ? intake.Coverage ?? next.EducationCoverage : next.EducationCoverage,
                        HealthCoverage = serviceReport.Healthcare?.Coverage ?? next.HealthCoverage
                    };
                }
                if (_nutritionRegions.Contains(region.Id))
                    next = Nutrition.Close(old, next, previous, present, month, date, _scenario.EventSeed, notices);
                regions[regionIndex] = next;
                people += present;
                nominal += next.NominalOutput * fiscalRate;
                if (delegated && RegionalAuthority.Find(previous.Institutions!.Government, region.Id) is { } localRule)
                {
                    var taxes = accounts.IncomeTax + (accounts.BusinessTaxes?.Total ?? 0) +
                        accounts.Production.ProductTaxes;
                    (localAppropriations ??= ImmutableArray.CreateBuilder<LocalAppropriation>()).Add(
                        RegionalAuthority.Settle(localRule, taxes * fiscalRate,
                            (accounts.Production.PublicServices - accounts.Expenditure.LocalServices) * fiscalRate));
                }
                if (policy.Taxes != null)
                {
                    entries.Record(accounts, defense.Regions?.GetValueOrDefault(region.Id) ?? default, fiscalRate);
                    otherDutyUsd += policy.Taxes.ImportDuty * region.MonthlyOutputMillions / localCurrency.UnitsPerDollar;
                }
                incomeTax += accounts.IncomeTax * fiscalRate;
                companyReceipts += (accounts.BusinessTaxes?.Total ?? 0) * fiscalRate;
                if (accounts.BusinessTaxes is { } receipt)
                    resourceReceipts += (receipt.Resources + receipt.ResourceDividends) * fiscalRate;
                payrollContributions += accounts.PayrollContributions * fiscalRate;
                salesTax += accounts.Production.ProductTaxes * fiscalRate;
                publicServices += accounts.Production.PublicServices * fiscalRate;
                publicConsumption += accounts.Expenditure.GovernmentConsumption * fiscalRate;
                publicInvestment += (accounts.Expenditure.PublicInvestment - accounts.Expenditure.LocalInvestment) * fiscalRate;
                pensionPayments += accounts.PensionPayments * fiscalRate;
                publicMaintenance += accounts.PublicMaintenance * fiscalRate;
                var alternative = hasState || previous.Institutions?.ContractReform is { Progress: 1 }
                    ? accounts.ContractServices : Economy.PublicServiceBudget(region.MonthlyOutputMillions, old.PriceIndex) *
                    (previous.Institutions!.Practice.ProviderChoice / 100);
                alternativeServices += alternative * fiscalRate;
                realServices += (accounts.Production.PublicServices - accounts.PublicMaintenance + alternative) *
                    fiscalRate / Math.Max(1e-8, old.PriceIndex);
                transfers += accounts.Transfers * fiscalRate;
                weightedSatisfaction += next.Satisfaction * present;
                purchasingPower += next.PurchasingPower * present;
            }

            if (customs != null && otherDutyUsd > 0)
                customs.Reports[index] = customs.Reports[index] with { OtherDutyUsd = otherDutyUsd };

            var satisfaction = people > 0 ? weightedSatisfaction / people : openingSatisfaction;
            var approvalTarget = definition.Opening is { } opening
                ? Math.Clamp(opening.GovernmentSupport + satisfaction - openingSatisfaction, 0, 100)
                : satisfaction - 8;
            approvalTarget += previous.EconomyReport?.Merchandise?.Approval ?? 0;
            if (previous.Institutions?.Government is { Authority: RegimeState.Interim, FoundingApproval: { } consent } provisional)
                approvalTarget = FoundingMandate.ApprovalTarget(approvalTarget, consent, provisional.Since, date);
            if (serviceReports?.GetValueOrDefault(previous.Id) is { } service)
                approvalTarget = Math.Max(0, approvalTarget - service.Weariness * 0.22 - service.RecoveryBurden * 0.08);
            if (people > 0)
                approvalTarget -= regionalIndexes.Sum(j => _regions[j].Population *
                    Math.Min(8, 80 * (state.Regions[j].Infrastructure?.CapitalShare ?? 0))) / people;
            if (people > 0 && _scenario.GlobalCalibration)
                approvalTarget -= regionalIndexes.Sum(j => Math.Max(0, _regions[j].Population + presence.GetValueOrDefault(regions[j].Id)) *
                    (18 * Nutrition.Risk(regions[j]) + 6 * (regions[j].Accounts?.Food?.Nutrition?.ExternalPressure ?? 0))) / people;
            if (previous.Primary is { } rural) approvalTarget -= 7 * rural.Protests;
            if (securityStateForApproval.GetValueOrDefault(previous.Id) is { } strain)
                approvalTarget -= 12 * strain.Protests + 4 * strain.Trauma;
            if (state.Security?.CivilConflicts?.FirstOrDefault(c => c.CountryId == previous.Id &&
                c.ResolvedOn == null) is { } civil)
                approvalTarget -= Math.Max(0, 50 - civil.Viability) * .25;
            if (previous.EconomyReport is { } social)
                approvalTarget -= 4 * social.Households.ConsumptionPressure + 2 * social.Households.Poverty;
            // Voters adapt to prosperity. Beyond the opening mandate, satisfaction gains
            // have diminishing returns and performance is judged against recent incomes.
            if (previous.Society is { } publicMood && definition.Opening is { } mandate)
            {
                var gain = Math.Max(0, approvalTarget - mandate.GovernmentSupport);
                approvalTarget -= .52 * gain;
                approvalTarget += .12 * (publicMood.HouseholdConfidence - 50);
            }
            approvalTarget += AccessModel.ConsentChange(definition, previous);
            if (reviews?.GetValueOrDefault(previous.Id) is { Vote: { } vote } review)
                approvalTarget += .035 * (review.PublicSupport - 50) * (vote.Approved > 0 ? 1 : -1);
            var approval = Economy.Adjust(previous.GovernmentSupport, approvalTarget, 0.35);
            var existingRate = policy.Credit?.OutstandingCoupon ?? currency.PolicyRate;
            var interest = previous.Debt * (Math.Pow(1 + existingRate, 1.0 / 12) - 1);
            var bankIntervention = bank?.Intervention;
            var equityPurchase = bankIntervention?.PublicEquityPurchase ?? 0;
            // Temporary health spending is funded by the same budget and credit ceiling as other services.
            var emergencyBill = previous.Exposure is { Illness: > 0 } emergency ? .025 * nominal * emergency.Illness : 0;
            publicConsumption += emergencyBill;
            var field = sharedOil?[index] ?? default;
            var royalty = field.InwardUsd * currency.UnitsPerDollar;
            resourceReceipts += royalty;
            var cleanRevenue = incomeTax + salesTax + payrollContributions + companyReceipts + royalty;
            var availableCash = (previous.Budget?.Cash ?? 0) - (bankIntervention?.TreasuryCashUsed ?? 0);
            var earmarkedCredit = bankIntervention?.TreasuryDebtIssued ?? 0;
            var funds = europeanBudget?.Accounts.GetValueOrDefault(previous.Id);
            var payment = compact?.GetValueOrDefault(previous.Id) ?? default;
            var euGrants = (funds?.Received ?? 0) * currency.UnitsPerDollar;
            var euDues = (funds?.Contribution ?? 0) * currency.UnitsPerDollar;
            var settlement = (pool?.GetValueOrDefault(previous.Id) ?? 0) * currency.UnitsPerDollar;
            var assistance = support[index] * currency.UnitsPerDollar;
            var grants = Math.Max(0, assistance) + Math.Max(0, settlement) + euGrants + (payment.Operating + payment.Projects) * currency.UnitsPerDollar;
            var dues = Math.Max(0, -assistance) + Math.Max(0, -settlement) + euDues + payment.Contribution * currency.UnitsPerDollar;
            var compactFund = payment.Agreement is { Trust: true, Closed: false } trust ? trust : null;
            var endowment = compactFund != null || previous.PublicAccounts?.Endowment == true;
            var law = previous.PublicAccounts?.Law;
            var reserve = law?.Reserve;
            var initialPortfolio = previous.Budget?.ForeignFundUsd ?? previous.PublicAccounts?.OpeningPortfolioUsd ?? 0;
            var fundYield = _dollar >= 0 ? state.Currencies[_dollar].PolicyRate : 0;
            var spending = publicConsumption + transfers + dues + publicInvestment + interest;
            var arrears = policy.Credit?.OpeningArrears ?? 0;
            var saving = reserve == null ? 0 : Math.Min(
                ResourceFinance.Saving(law, month, resourceReceipts, cleanRevenue),
                Math.Max(0, cleanRevenue - spending - arrears));
            if (previous.EconomyReport?.Petroleum is { } upstream)
                saving *= Math.Max(0, 1 - .55 * upstream.Control - .4 * upstream.Stress);
            // Protect only unencumbered operating cash. Existing legal
            // deposits and portfolio sales have their own rules below.
            var targetCash = cabinet == null ? 0 : OutputOf(previous) * cabinet.Policy.Reserve / 100;
            var operating = cabinet == null ? FiscalPolicy.CashBuffer(previous.PublicAccounts, policy.Credit) : 0;
            var retained = Math.Min(targetCash,
                Math.Max(0, availableCash - (previous.Budget?.StabilizationFund ?? 0)));
            availableCash -= retained;
            var shortfall = spending + arrears - cleanRevenue - grants - availableCash;
            var draw = reserve?.MonthlyDraw ?? .02;
            if (endowment)
            {
                saving = BudgetCooperation.Deposit(payment, currency.UnitsPerDollar, cleanRevenue + grants - spending - arrears);
                // A scheduled distribution is part of the endowment terms,
                // even in a surplus month. Only assets already held can pay.
                if (compactFund is { AnnualDraw: > 0 })
                {
                    shortfall = compactFund.AnnualDraw * currency.UnitsPerDollar / 12;
                    draw = 1;
                }
                else draw = compactFund == null ? .003 : 0;
            }
            var portfolio = ResourceFinance.Liquidate(initialPortfolio, draw, shortfall, currency.UnitsPerDollar, fundYield);
            availableCash += portfolio.Sale;
            var redemptions = previous.EconomyReport is { } issuer
                ? BondMaturities.Reconcile(previous.Maturities, issuer.Treasury) : previous.Maturities;
            var budget = policy.Credit is { } creditTerms
                ? Economy.SettleBudget(cleanRevenue + grants, publicConsumption, transfers + dues, interest, previous.Debt,
                    availableCash, publicInvestment, creditTerms, earmarkedCredit,
                    saving + operating + targetCash - retained + (redemptions != null ? previous.Budget?.StabilizationFund ?? 0 : 0), redemptions?.Due)
                : Economy.SettleBudget(cleanRevenue + grants, publicConsumption, transfers + dues, interest, previous.Debt, availableCash, publicInvestment);
            budget = budget with
            {
                BilateralInterest = OfficialCredit.Payment(definition.Fiscal?.Treasury?.Issues,
                    month == _scenario.Start ? previous.Debt * (definition.Fiscal?.Treasury?.Issues?.Official ?? 0)
                    : redemptions?.Official?.Total ?? 0, budget),
                Cash = budget.Cash + retained,
                Revenue = cleanRevenue,
                Local = localAppropriations == null ? null : new(month, localAppropriations.DrainToImmutable()),
                Transfers = transfers,
                CustomsSettlement = settlement,
                DevelopmentAid = assistance,
                FishingFees = fleet.InwardUsd * currency.UnitsPerDollar,
                FleetPaymentsUsd = fleet.OutwardUsd,
                SharedRoyalties = royalty,
                OutwardRoyaltiesUsd = field.OutwardUsd,
                ResortRent = rent * currency.UnitsPerDollar,
                SupplementaryShare = policy.SupplementaryShare,
                SupplementaryBenefitsShare = policy.SupplementaryBenefitsShare,
                EuropeanGrants = euGrants,
                EuropeanContribution = euDues,
                CompactSponsor = payment.Phase is null or "Expired" ? null : payment.Agreement?.Donor,
                CompactPhase = payment.Phase,
                CompactGrants = payment.Operating * currency.UnitsPerDollar,
                CompactProjects = payment.Projects * currency.UnitsPerDollar,
                CompactMaterials = payment.Materials * currency.UnitsPerDollar,
                CompactLocal = payment.Regional.Scale(currency.UnitsPerDollar),
                CompactContribution = payment.Contribution * currency.UnitsPerDollar,
                NewBorrowing = budget.NewBorrowing + (policy.Credit is null ? earmarkedCredit : 0),
                BankEquityPurchase = equityPurchase,
                PublicBankEquityCost = (previous.Budget?.PublicBankEquityCost ?? 0) + equityPurchase,
                Pensions = pensionPerResident > 0 || hasState && usesMoney && definition.Fiscal?.Treasury?.BeneficiaryShare == 0
                    ? new(pensionPayments, (long)Math.Round(pensionPopulation * pension.BeneficiariesPerResident * eligible)) : null,
                PublicMaintenance = publicMaintenance,
                PayrollContributions = payrollContributions
            };
            if (saving > 0 || initialPortfolio > 0 || previous.Budget?.StabilizationFund > 0)
                budget = ResourceFinance.Invest(budget, previous.Budget, portfolio, saving,
                    endowment ? 1 : reserve?.Abroad ?? 0, currency.UnitsPerDollar);
            var approvalChange = (randomEvents?.Get("approval", index).Delta ?? 0) +
                (nuclear?.Countries.GetValueOrDefault(previous.Id)?.ApprovalChange ?? 0);
            var updated = previous with
            {
                GovernmentSupport = Math.Clamp(approval + approvalChange
                    - (previous.Progress?.Course?.Sequence?.Stage == 3 ? .35 : 0)
                    - .06 * (previous.Progress?.Course?.ReformCost ?? 0), 0, 100),
                CrisisInvestmentRisk = investmentRisk,
            };
            // Legislative ballots use the approval available before the accounting period closes.
            if (hasState) updated = ElectionCalendar.Advance(updated, definition, date, notices, previous.GovernmentSupport, _scenario.EventSeed);
            if (randomEvents?.Get("presidentialSuccession", index).Cause is { } succession)
                updated = ExecutiveCalendar.Succeed(updated, definition, date, succession, notices);
            var closed = hasState ? CloseCountry(updated, date, nominal, ratio, incomeTax, salesTax, budget, definition.Fiscal is null)
                : updated with { IncomeTaxCollected = 0, SalesTaxCollected = 0, BudgetBalance = 0 };
            if (policy.Taxes is { } taxation)
            {
                var accounts = entries.Settle(previous, closed, month, nominal, emergencyBill, taxation,
                    currency.UnitsPerDollar, out var gaps);
                closed = closed with
                {
                    PublicAccounts = BudgetCooperation.SettleAgreement(accounts, payment.Agreement, budget.ForeignFundUsd)
                };
                if (policy.EnergyEquipmentShare > 0)
                {
                    var capital = accounts.Months[^1].Charges.Chapters[(int)BudgetChapter.Construction].Capital;
                    var unpaid = accounts.Invoices?[(int)BudgetChapter.Construction].Capital ?? 0;
                    var paid = capital > 0 ? Math.Clamp(1 - unpaid / capital, 0, 1) : 0;
                    foreach (var j in regionalIndexes)
                        regions[j] = RegionalEconomy.CommissionEnergyEquipment(regions[j], paid);
                }
                if (gaps != default)
                {
                    foreach (var j in regionalIndexes)
                    {
                        var local = regions[j];
                        var a = local.Accounts!;
                        var force = defense.Regions?.GetValueOrDefault(local.Id) ?? default;
                        var weight = _regions[j].MonthlyOutputMillions / Math.Max(1e-10, taxation.RecoveryBase);
                        var wages = Math.Min(a.PublicServiceWages, Math.Max(0, a.Production.PublicServices - a.PublicMaintenance)) +
                            Math.Min(force.Payroll, force.Spending);
                        var procurement = a.Expenditure.GovernmentConsumption + a.Expenditure.PublicInvestment - a.Expenditure.LocalInvestment -
                            wages + emergencyBill * weight;
                        regions[j] = gaps.Pay(local, Math.Min(force.Payroll, force.Spending), procurement, weight);
                    }
                }
            }
            var taxDecision = _scenario.GlobalCalibration && hasState && people > 0 && cabinet == null &&
                previous.Institutions?.ContractReform is not { Stage: "Devolution" or "Minarchism" or "Referendum pending" }
                ? FiscalPolicy.ReviewIncomeTax(definition, closed, date, budget, nominal, purchasingPower / people) : null;
            if (policy.Taxes != null) proposedRates[index] = taxDecision;
            else if (taxDecision is { } decision) closed = closed with { IncomeTaxRate = decision.Rate };
            if (_safety[index] is { } civic && previous.Safety is { } safetyState)
            {
                var reviewed = civic.IsDue(safetyState, date) ? civic.Advance(safetyState, date, notices) : safetyState;
                var authority = hasState ? "National government" : usesMoney ? "Contractual service providers" : "Community councils";
                closed = closed with
                {
                    Safety = civic.Settle(reviewed, month, people > 0 ? purchasingPower / people : 0,
                        publicServices - publicMaintenance + alternativeServices, civicCause, notices, people, authority,
                        randomEvents?.Get("safety", index).Delta ?? 0, _scenario.GlobalCalibration ? realServices : null, previous, Parameters(month).CrimeResponse),
                };
            }
            if (disruptionTransfers > 0)
            {
                notices.Add(new(EventId(date, "government_energy_response", definition.Id), "government_energy_response",
                    date, definition.Id, null, "Government responds to industrial losses",
                    FormattableString.Invariant($"The monthly budget includes {disruptionTransfers:F1} million {definition.CurrencyId} in regional transfers tied to the energy shortage. Government support is {closed.GovernmentSupport:F1}%."),
                    disruptionCause));
            }
            if (closed.IncomeTaxRate != previous.IncomeTaxRate)
            {
                var explanation = FormattableString.Invariant($"The government changed the income tax rate from {previous.IncomeTaxRate:P1} to {closed.IncomeTaxRate:P1}. The new rate applies to the next monthly settlement.");
                if (taxDecision is { } reviewedTax)
                    explanation += FormattableString.Invariant($" The latest monthly budget balance was {budget.Balance:F2} million {definition.CurrencyId}. The closest alternative was to {reviewedTax.Alternative}.");
                notices.Add(new(EventId(date, "income_tax_reform", definition.Id), "income_tax_reform", date,
                    definition.Id, null, "Income tax reform", explanation, null));
            }
            if (budget.BorrowingLimit == 0 && previous.Budget?.BorrowingLimit != 0 && budget.PaymentArrears > 0)
                notices.Add(new(EventId(date, "sovereign_credit_closed", definition.Id), "sovereign_credit_closed", date, definition.Id,
                    null, "State loses access to new borrowing", "Lenders declined further credit. Unpaid bills remain due.", null));
            var governed = _institutions.Value[index].Advance(closed, date, notices);
            countries[index] = _scenario.GlobalCalibration ? CivicContinuity.Authority(governed, date, notices) : governed;
        }, MeasureTradeImpacts);

        // Shared currencies must accumulate in the original country and region order.
        for (var index = 0; index < countries.Length; index++)
        {
            events.AddRange(reports[index]);
            var previous = state.Countries[index];
            if (previous.Institutions?.HasState == false || _externalMoney?[index] == true) continue;
            var openness = EconomicFinance.FinancialOpenness(previous);
            foreach (var regionIndex in movedRegions?[index] ?? _countryRegions[index].RegionIndexes)
            {
                var old = state.Regions[regionIndex];
                var basket = _scenario.History is null ? _regions[regionIndex].Population + presence.GetValueOrDefault(old.Id)
                    : old.Accounts?.Expenditure.HouseholdConsumption ?? old.NominalOutput;
                var currency = state.Currencies[_regionCurrencies[regionIndex]].Id;
                var prior = inflation.GetValueOrDefault(currency);
                inflation[currency] = (prior.WeightedChange + (regions[regionIndex].PriceIndex / old.PriceIndex - 1) * basket,
                    prior.Weight + basket, prior.WeightedOpenness + openness * basket);
            }
        }

        var conversions = Conversions(europe);
        var currencies = CloseCurrencies(state, date, inflation, conversions);
        if (_scenario.Id == "world-2000")
        {
            var review = month.Month == 1 && month.Year >= _scenario.Start.Year + 3;
            var dollarPrices = review ? MarketDynamics.DollarPrices(12 * (month.Year - _scenario.Start.Year)) : 1;
            var members = review ? OrganizationPolicy.Roster(_scenario, state, "IMF") : null;
            members?.IntersectWith(OrganizationPolicy.Roster(_scenario, state, "IBRD"));
            for (var i = 0; i < countries.Length; i++)
            {
                var quote = _countryCurrencies[i];
                var draw = fiscal[i].Credit?.Draw(countries[i].Budget?.NewBorrowing ?? 0) ?? 0;
                countries[i] = EconomicFinance.Revalue(state.Countries[i], countries[i],
                    state.Currencies[quote], currencies[quote], draw);
                countries[i] = FinancialCrises.Relieve(state.Countries[i], countries[i],
                    members?.Contains(countries[i].Id) == true, dollarPrices);
            }
        }
        if (funded is not null && serviceSettlement is { } care)
            funded = ConflictImpacts.SettleTreatment(funded, care.Reports, _regionIndex);
        if (funded is not null) funded = NuclearDiplomacy.DeliverRelief(funded, _scenario, state, date, events);
        if (state.Disasters != null)
            for (var j = 0; j < regions.Length; j++)
                if (state.Regions[j].Hazard is { } loss) regions[j] = regions[j] with { Hazard = loss };
        if (funded is not null) funded = SecurityModel!.SettleVitalBalances(funded, month, state.Migration, state.Countries,
            _transport == null ? null : state.Regions.Where(r => r.District != null).ToDictionary(r => r.Id, r => r.District!), regions);
        if (funded is not null) funded = SettleReconstructionGrants(funded, state, regions, month, date, events);
        for (var index = 0; index < bankClosures.Length; index++)
        {
            if (bankClosures[index] is not { } bank) continue;
            var regionalIndexes = movedRegions?[index] ?? _countryRegions[index].RegionIndexes;
            var domesticRate = state.Currencies[_countryCurrencies[index]].UnitsPerDollar;
            var loans = regionalIndexes.Sum(regionIndex => (regions[regionIndex].Accounts?.InvestmentBorrowing ?? 0) *
                domesticRate / state.Currencies[_regionCurrencies[regionIndex]].UnitsPerDollar);
            var accounts = bank.Close(date, loans);
            PublishBankStress(state.Countries[index], accounts, date, events);
            countries[index] = countries[index] with { Banking = accounts };
        }
        timer.Next("regional-accounts");
        ImmutableArray<CountryState> settledCountries = [.. countries];
        currencies = CloseMonetaryFacilities(currencies, settledCountries, date, conversions);
        var migration = _migration?.Close(state, funded, month, date, events, Parameters(month).MigrationScale) ?? state.Migration;
        if (funded?.Transport is { } transport)
            funded = funded with { Transport = transport with { Exposure = [] } };
        if (randomEvents is not null) funded = randomEvents.ApplyRelations(funded);
        var settledTransport = terminals?.Finish();
        if (funded != null && power != null) funded = SettlePlantSafety(funded, power, date, events);
        var settledSecurity = funded is not null ? SecurityModel!.Advance(funded, settledCountries, date, events, migration, regions,
            settledTransport, currencies, state.Constitution) : null;
        if (settledTransport?.Maritime is { } maritime)
        {
            if (settledSecurity != null)
                settledSecurity = settledSecurity with
                {
                    NavalGates = maritime.Passages.Where(p => p.RestrictedShare > 0 || p.Channel?.NavalBans.Length > 0)
                        .ToImmutableDictionary(p => p.Id, p => new NavalGate(p.Id, p.RestrictedShare, p.Channel?.NavalBans ?? []))
                };
            foreach (var group in maritime.Shipments.Where(s => s.Rerouted || s.HeldUsd > 0).GroupBy(s => s.From))
            {
                var port = maritime.Ports.First(p => p.TerminalId == group.Key);
                var held = group.Sum(s => s.HeldUsd);
                var diverted = group.Sum(s => s.ValueUsd + s.DivertedUsd);
                if (held + diverted < .01) continue;
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/maritime_delay/{group.Key}"),
                    "maritime_delay", date, port.CountryId, _terminals[group.Key].RegionId,
                    "Maritime trade disrupted", FormattableString.Invariant($"Alternative routes carried USD {diverted:N2} million. USD {held:N2} million remained unshipped."), null));
            }
        }
        var technology = _technology.Close(state, regions, month, energyFlows, movedRegions, food?.Market, tradeContacts, settledCountries);
        if (power != null)
            construction.Settle(power, grid =>
            {
                var i = _regionIndex[grid.Region];
                return (regions[i].Accounts?.Expenditure.PrivateInvestment ?? 0) /
                    state.Currencies[_regionCurrencies[i]].UnitsPerDollar;
            });
        mobility?.Close(regions, power);
        var publicProjects = investment?.Close(state, regions, date, events);
        var result = new WorldState(date, state.Revision + 1, [.. regions], settledCountries, currencies,
            [.. energyFlows], events.ToImmutable(), food?.Market, tourism?.State, serviceSettlement?.State, settledTransport, settledSecurity,
            technology, migration, publicProjects, investment?.Maintenance, randomEvents?.Occurrences, Constitution: state.Constitution, Power: power,
            Europe: europe, International: state.International)
        { PlayerStates = state.PlayerStates, Disasters = state.Disasters };
        if (!_scenario.GlobalCalibration) return result;
        if (result.Countries[0].Primary != null) result = PrimarySector.Publish(result, accountingOwners, _regionIndex);
        if (result.PlayerStates != null) result = ServiceTreatyLoans(state, result);
        var profiles = _scenario.Id == "world-2000" ? MigrationProfiles(result) : null;
        var developed = Aftermath(state, CloseDevelopment(result, movedRegions, tradeContacts, industrialTrade, state.Currencies, profiles, contracts));
        timer.Next("development");
        var communities = _scenario.Id == "world-2000" ? SettleCommunities(developed, state, profiles!) : null;
        var markets = CloseMarkets(state, developed, movedRegions, contracts!, energyPriceFactor, customs, communities, mobility?.Waterways, out var links);
        timer.Next("markets");
        var occupied = markets.Security?.Occupations is { Length: > 0 } occupations
            ? occupations.Where(o => !o.Disrupted).Select(o => o.RegionId).ToHashSet(StringComparer.Ordinal) : null;
        var society = CloseSociety(state, markets, movedRegions, occupied, links, tradeContacts);
        if (links != null) society = CloseProgress(state, society, movedRegions, links, communities!);
        timer.Next("society");
        var published = FederalPolicy(ClosePolitics(society, movedRegions, occupied));
        var impacts = (state.Security?.CivilianImpacts ?? []).ToDictionary(x => x.RegionId);
        var settledRegions = published.Regions.ToBuilder();
        for (var j = 0; j < settledRegions.Count; j++)
        {
            var r = settledRegions[j];
            if (r.Accounts == null) continue;
            var ledger = InfrastructureLedger.Settle(_regions[j], state.Regions[j], r.Accounts, month,
                impacts.GetValueOrDefault(r.Id)?.Reports ?? [], conflict.Pressure?.GetValueOrDefault(r.Id).CauseId);
            if (ledger != null || r.ServiceDamage != null)
                settledRegions[j] = r with { Infrastructure = ledger, ServiceDamage = null };
        }
        published = published with { Regions = settledRegions.MoveToImmutable() };
        published = CloseReconstruction(state, published, movedRegions, funded);
        if (_scenario.Id == "world-2000") published = CloseNationalPlans(state, published);
        var reviewedWorld = _tradePolicy?.Review(published) ?? published;
        timer.Next("politics");
        var organized = CloseOrganizations(state, CloseCivilConflicts(state, reviewedWorld));
        var regional = TerritorialSettlement.Close(_scenario, organized);
        var governedWorld = CloseGovernments(CloseRegionalIncidents(InternationalReview.Close(_scenario, regional, Parameters(month))));
        var accountsClosed = CloseAccounts(ContractReforms.Close(governedWorld, _scenario.EventSeed), month, proposedRates);
        return accountsClosed.PlayerStates == null ? accountsClosed : ServiceInheritedDebt(state, accountsClosed);

        double ProductionLoss(double existing, int index) =>
            ApplyShock(Math.Max(Math.Max(existing, InfrastructureLedger.Industry(state.Regions[index])),
                Math.Max(resistance?.GetValueOrDefault(state.Regions[index].Id) ?? 0,
                    mines?.GetValueOrDefault(state.Regions[index].Id) ?? 0)), index);

        double ApplyShock(double loss, int index) =>
            ApplyExposure(randomEvents?.Get("production", index) is { Delta: not 0 } effect ? 1 - (1 - loss) * effect.Factor : loss, index);

        double ApplyExposure(double loss, int index) =>
            state.Countries[_regionCountries[index]].Exposure is { ProductionLoss: > 0 } exposure
                ? 1 - (1 - loss) * (1 - exposure.ProductionLoss) : loss;
    }

    private FiscalPolicy[] PlanFiscalPolicies(WorldState state, DateOnly month, int[][]? accountingRegions,
        IReadOnlyDictionary<string, DefenseReview?>? reviews, out double[] regionalFunding)
    {
        var imf = OrganizationPolicy.Roster(_scenario, state, "IMF");
        var plans = new FiscalPolicy[_countryRegions.Length];
        regionalFunding = new double[_regions.Length];
        var residents = DisplacementLedger.PresenceChanges(state.Security, state.Migration);
        for (var index = 0; index < plans.Length; index++)
        {
            var regions = accountingRegions?[index] ?? _countryRegions[index].RegionIndexes;
            var currency = state.Currencies[_countryCurrencies[index]].UnitsPerDollar;
            var output = regions.Sum(region => state.Regions[region].NominalOutput *
                currency / state.Currencies[_regionCurrencies[region]].UnitsPerDollar);
            var country = _scenario.Countries[index];
            // The credit ceiling and the spending it finances must use the same
            // seasonally smoothed base as the reported debt ratio.
            if (state.Countries[index].EconomyReport is { History.Length: > 0 } previous)
                output = EconomicFinance.AnnualNominal(previous.History, _openingOutput[index]) / 12;
            var plan = FiscalPolicy.For(country, state.Countries[index], month, _openingOutput[index], output,
                _openingTaxFinancing[index], state.Currencies[_countryCurrencies[index]].PolicyRate,
                _scenario.Currencies[_countryCurrencies[index]].ReferenceRate);
            if (state.Countries[index] is { Development.Policy: { } choice, Institutions.HasState: true, Institutions.UsesMoney: true } cabinet &&
                cabinet.Assembly?.Caretaker != true && choice.Term == cabinet.GovernmentTerm &&
                (cabinet.Budget?.PaymentArrears is not > 0 || choice.Priority == "Debt stabilization"))
                plan = plan with { CivilFunding = plan.CivilFunding * choice.Services, FlexibleTransfers = plan.FlexibleTransfers * choice.Transfers };
            if (state.Countries[index] is { Politics: { } politics, Institutions.HasState: true, Institutions.UsesMoney: true })
                plan = plan with
                {
                    CivilFunding = plan.CivilFunding * (1 + politics.Services) *
                        LegislativeConsent.Spending(politics, state.Countries[index].Institutions?.Government),
                    FlexibleTransfers = plan.FlexibleTransfers * (1 + politics.Transfers) *
                        NationalPlanning.TransferFactor(state.Countries[index]),
                    PayrollRate = plan.PayrollRate * (1 + politics.Payroll)
                };
            var government = state.Countries[index];
            if (government is { Institutions.HasState: true, Institutions.UsesMoney: true, Budget.Cash: > 0 } &&
                government.Budget.PaymentArrears <= 0 && output > 0)
            {
                var policy = government.Directives?.Term == government.GovernmentTerm ? government.Directives : null;
                if (policy?.Prevention != null)
                    plan = plan with { Renewal = plan.Renewal + Math.Min(.002, .015 * government.Budget.Cash / output) };
                // Authorize only a fraction of liquid reserves through ordinary, settled transfers.
                var release = policy?.DisasterResponse == "reserves";
                if (state.Disasters != null && (release || policy?.DisasterResponse == null))
                {
                    var exposure = 0d;
                    foreach (var j in regions)
                        if (state.Regions[j].Hazard is { } hit)
                            exposure += (hit.Damage + .05 * hit.Water) * state.Regions[j].NominalOutput *
                                currency / state.Currencies[_regionCurrencies[j]].UnitsPerDollar;
                    var ceiling = release ? .12 : .045;
                    var draw = Math.Min(ceiling * government.Budget.Cash, Math.Min(.025 * output, (release ? .8 : .3) * exposure));
                    plan = plan with { ExtraTransfers = plan.ExtraTransfers + draw / output };
                }
            }
            if (state.Countries[index].Institutions is { HasState: true, UsesMoney: true, Government.Emergency: not null } system)
                plan = EmergencyProtocol.Relief(plan, system.Government, month);
            if (state.Countries[index].EconomyReport is { } report && plan.Credit is { } credit)
                plan = EconomicFinance.Review(plan, credit, report, output, _openingOutput[index], state.Countries[index].Maturities, imf.Contains(country.Id));
            if (_scenario.Id == "world-2000" && PetroleumEconomy.Profile(country.Id) != null && regions.Length > 0)
            {
                // Civil wages and supplies already receive 60% price indexation. Fund the remaining
                // adjustment explicitly, subject to the same fiscal cuts as other public services.
                var prices = regions.Sum(i => _regions[i].MonthlyOutputMillions * state.Regions[i].PriceIndex) /
                    Math.Max(.001, regions.Sum(i => _regions[i].MonthlyOutputMillions));
                var adjustment = Math.Clamp(Math.Pow(prices, .39), .85, 2.4);
                plan = plan with { CivilFunding = plan.CivilFunding * adjustment };
            }
            if (_scenario.GlobalCalibration)
                plan = FiscalPolicy.Services(plan, state.Countries[index], output, _openingOutput[index],
                    month.Year - _scenario.Start.Year + (month.Month - _scenario.Start.Month) / 12d);
            if (reviews?.GetValueOrDefault(country.Id) is { ServiceCut: > 0 } review)
                plan = plan with { CivilFunding = plan.CivilFunding * (1 - review.ServiceCut) };
            double weights = 0, indexed = 0;
            if (state.Countries[index] is { PublicAccounts: { } accounts, Institutions: { HasState: true, UsesMoney: true } } issuer)
            {
                foreach (var i in regions)
                {
                    var weight = _regions[i].MonthlyOutputMillions;
                    if (accountingRegions != null)
                        weight *= currency / state.Currencies[_regionCurrencies[i]].UnitsPerDollar;
                    weights += weight;
                    indexed += weight * Economy.ProcurementIndex(state.Regions[i].PriceIndex);
                }
                plan = BudgetProcess.Execute(plan, issuer, accounts, month, weights, indexed) with
                {
                    Taxes = PublicRevenue.Assess(country, issuer, accounts, weights, currency)
                };
            }
            if (state.PlayerStates?.Find(country.Id)?.Office is { } ministry &&
                (state.Countries[index].DeploymentMandate != null || ministry.EmergencyUntil > month))
                plan = CabinetBudget(plan, state.Countries[index], ministry, month,
                    state.Countries[index].DeploymentMandate != null, weights, indexed);
            plans[index] = plan;
            var funding = country.Fiscal is null ? 1 : plan.CivilFunding;
            if (_scenario.GlobalCalibration && state.Countries[index].Institutions is { HasState: false } institutions)
                funding = institutions.Practice.ProviderChoice / 100;
            foreach (var region in regions) regionalFunding[region] = funding;
            if (_scenario.GlobalCalibration && country.Fiscal != null && funding > 0 && regions.Length > 1)
            {
                RegionalBalance.Equalize(regions, regionalFunding,
                    i => Economy.PublicServiceBudget(_regions[i].MonthlyOutputMillions, state.Regions[i].PriceIndex) *
                        currency / state.Currencies[_regionCurrencies[i]].UnitsPerDollar,
                    i => Math.Max(1, _regions[i].Population + residents.GetValueOrDefault(_regions[i].Id)) *
                        (1 + .22 * RegionalBalance.Isolation(_regions[i]) + .25 * (1 - state.Regions[i].Employment)) *
                        HomeRule.Weight(country.Id, _regions[i].Id),
                    Math.Clamp(.004 * (state.Countries[index].Institutions?.Practice.Axes.Decentralization ?? 40), 0, .40));
            }
        }
        return plans;
    }

    private (BankingModel.BankingMonth? Month, double TotalSurplus) PrepareBanking(
        int countryIndex, int[] indexes, double[] surpluses, WorldState state, DateOnly month, CurrencyState currency, double? sovereignBorrowingLimit,
        double creditFactor)
    {
        if (_banking[countryIndex] is not { } model || state.Countries[countryIndex].Institutions?.UsesMoney == false)
            return default;

        double totalSurplus = 0, referenceOutput = 0, lostOutput = 0, actualOutput = 0, nominalOutput = 0;
        foreach (var index in indexes)
        {
            var current = state.Regions[index];
            var reference = _regions[index].MonthlyOutputMillions;
            var value = _scenario.GlobalCalibration ? current.Accounts?.BusinessOperatingSurplus ?? reference * 0.3 :
                current.Accounts?.Production is { } production
                ? Math.Max(0, production.Industry.ValueAdded + production.Services.ValueAdded -
                    production.Industry.Wages - production.Services.Wages)
                : reference * 0.3;
            var conversion = currency.UnitsPerDollar / state.Currencies[_regionCurrencies[index]].UnitsPerDollar;
            surpluses[index] = value;
            totalSurplus += value * conversion;
            referenceOutput += reference * conversion;
            lostOutput += Math.Max(0, reference - current.RealOutput) * conversion;
            actualOutput += current.RealOutput * conversion;
            nominalOutput += current.NominalOutput * conversion;
        }
        var government = state.Countries[countryIndex];
        var previous = government.Banking ?? model.Open();
        var businessOutput = _scenario.GlobalCalibration && indexes.Length > 0 && state.Regions[indexes[0]].Accounts is not null
            ? Math.Max(0, actualOutput) : (double?)null;
        var loss = _scenario.GlobalCalibration ? previous.ReferenceBusinessOutput is > 0 && businessOutput is { } output
                ? Math.Clamp(1 - output / previous.ReferenceBusinessOutput.Value, 0, 1) : 0
            : referenceOutput > 0 ? Math.Clamp(lostOutput / referenceOutput, 0, 1) : 0;
        var treasuryCash = government.Institutions?.HasState == false ||
            _scenario.GlobalCalibration && (government.Assembly?.Caretaker == true || government.GovernmentSupport < 35)
                ? (double?)null : government.Budget?.Cash ?? 0;
        var previouslyPaid = government.Budget?.InterestPaid ?? (government.Budget is { PaymentArrears: 0 } paid ? paid.Interest : 0);
        previouslyPaid = Math.Max(0, previouslyPaid - (government.Budget?.BilateralInterest ?? 0) - (government.Budget?.TreatyInterest ?? 0));
        var savings = _scenario.Countries[countryIndex].OpeningDemand?.GrossSavingShare ?? 0;
        var capitalBudget = _scenario.GlobalCalibration ? Math.Max(0, nominalOutput) * savings * 0.18 : 0;
        var memory = government.EconomyReport?.Links?.Cycle;
        var guarantee = BankMandate(state, government, month);
        if (memory != null)
        {
            creditFactor = Math.Max(.15, creditFactor * (1 + .08 * memory.Standards - .28 * memory.CreditScar));
            // An insured run can authorise a limited public equity purchase.
            // BankInterventions charges cash and debt only for the actual gap.
            if (guarantee == null && memory.InsuranceCost > 0 && treasuryCash.HasValue &&
                government.PublicAccounts?.Law.Status != "Shutdown" && state.PlayerStates?.Find(government.Id) == null)
                guarantee = new(month, .1, .7 * memory.InsuranceCost, .3 * memory.InsuranceCost);
        }
        return (model.Prepare(previous, month, currency.TransmittedRate ?? currency.PolicyRate, totalSurplus, loss, treasuryCash, sovereignBorrowingLimit,
            creditFactor, businessOutput, previouslyPaid, capitalBudget, government.EconomyReport?.Finance,
            (government.Society?.Civic?.RiskPremium ?? 0) + (government.PlayerEffect?.LoanPremium ?? 0)
                + .026 * (government.Politics?.Direction?.Risk ?? 0), government.EconomyReport?.BalanceSheet,
            guarantee), totalSurplus);
    }

    private ImmutableArray<CurrencyState> CloseMonetaryFacilities(ImmutableArray<CurrencyState> currencies,
        ImmutableArray<CountryState> countries, DateOnly date, Conversion[] conversions)
    {
        var balances = new Dictionary<int, (double Principal, double InterestDue, double InterestPaid)>();
        for (var index = 0; index < countries.Length; index++)
        {
            if (countries[index].Banking is not { Facility: { } facility } bank ||
                bank.Balance.CentralBankBorrowing == 0 && bank.Balance.CentralBankInterestPayable == 0 &&
                facility.InterestPaid == 0) continue;
            var currency = _countryCurrencies[index];
            var accession = conversions.LastOrDefault(item => item.Currency == currency && item.On <= date);
            var (authority, ratio) = accession.Ratio > 0 ? (accession.Anchor, accession.Ratio) : (currency, 1d);
            var total = balances.GetValueOrDefault(authority);
            balances[authority] = (total.Principal + bank.Balance.CentralBankBorrowing / ratio,
                total.InterestDue + bank.Balance.CentralBankInterestPayable / ratio, total.InterestPaid + facility.InterestPaid / ratio);
        }
        if (balances.Count == 0 && currencies.All(item => item.LiquidityFacility is null)) return currencies;
        return [.. currencies.Select((currency, index) => currency with
        {
            LiquidityFacility = balances.TryGetValue(index, out var amount)
                ? new(amount.Principal, amount.InterestDue, amount.Principal - amount.InterestPaid,
                    amount.InterestPaid + amount.InterestDue) : null
        })];
    }

    private static void PublishBankStress(CountryState country, BankingState bank, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (bank.Flows is { PrivateEquityRaised: > 0 } equity)
            events.Add(new(EventId(date, "bank_private_capital", country.Id), "bank_private_capital", date, country.Id, null,
                "Private investors recapitalize banks", FormattableString.Invariant(
                    $"Investors subscribed {equity.PrivateEquityRaised:N0} million in new bank equity."), null));
        if (bank.Flows is { ImpairedLoansTransferred: > 0 } sale)
            events.Add(new(EventId(date, "bank_impaired_loans_transferred", country.Id), "bank_impaired_loans_transferred", date, country.Id, null,
                "Impaired bank loans transferred", FormattableString.Invariant(
                    $"Banks exchanged {sale.ImpairedLoansTransferred:N0} million in impaired loans for a claim on the consolidation agency."), null));
        if (bank.Flows is { AssetSaleProceeds: > 0 } disposal)
            events.Add(new(EventId(date, "bank_asset_sale", country.Id), "bank_asset_sale", date, country.Id, null,
                "Banks sell assets to meet withdrawals", FormattableString.Invariant(
                    $"Proceeds {disposal.AssetSaleProceeds:N2} million, loss {disposal.AssetSaleLoss:N2} million in local currency."), null));
        if (bank.Flows is { Withdrawals: > 0 } flows)
            events.Add(new(EventId(date, "bank_deposit_withdrawals", country.Id), "bank_deposit_withdrawals", date,
                country.Id, null, "Bank deposits withdrawn", FormattableString.Invariant(
                    $"Banks paid {flows.Withdrawals:N0} million in their accounting currency from available liquidity."), null));
        if (bank.Flows?.Intervention is { } support)
        {
            if (support.LiquidityDrawn > 0)
                events.Add(new(EventId(date, "bank_facility_drawn", country.Id), "bank_facility_drawn", date,
                    country.Id, null, "Banks draw central bank liquidity", "The monetary authority granted a secured loan to the banking sector.", null));
            if (support.PublicEquityPurchase > 0)
                events.Add(new(EventId(date, "bank_recapitalized", country.Id), "bank_recapitalized", date,
                    country.Id, null, "Treasury acquires bank equity", "Treasury cash and authorized bond proceeds fund the equity purchase.", null));
        }
        if (bank.CapitalConstrained && country.Banking?.CapitalConstrained != true)
            events.Add(new(EventId(date, "bank_capital_shortfall", country.Id), "bank_capital_shortfall", date,
                country.Id, null, "Bank capital falls below the lending threshold",
                "Losses have reduced the equity available to support new loans.", null));
        if (bank.LiquidityConstrained && country.Banking?.LiquidityConstrained != true)
            events.Add(new(EventId(date, "bank_liquidity_shortfall", country.Id), "bank_liquidity_shortfall", date,
                country.Id, null, "Bank liquidity constrains new credit",
                "Banks have too few liquid assets relative to deposits and outstanding withdrawals.", null));
        if (country.Banking is { LiquidityConstrained: true } && !bank.LiquidityConstrained)
            events.Add(new(EventId(date, "bank_liquidity_recovery", country.Id), "bank_liquidity_recovery", date,
                country.Id, null, "Bank liquidity recovers",
                "The sector can meet withdrawal requests and has liquidity available to support new credit.", null));
        if (country.Banking is { CapitalConstrained: true } && !bank.CapitalConstrained)
            events.Add(new(EventId(date, "bank_capital_recovery", country.Id), "bank_capital_recovery", date,
                country.Id, null, "Bank capital recovers",
                "Bank capital is above the lending threshold.", null));
    }

    private SecurityState SettleReconstructionGrants(SecurityState security, WorldState previous, RegionState[] regions,
        DateOnly month, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (_scenario.Security?.ReconstructionGrants is not { IsEmpty: false } grants) return security;
        var records = (security.ReconstructionGrants ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var grant in grants.Where(item => item.FirstMonth <= month))
        {
            var old = records.GetValueOrDefault(grant.Id);
            var committed = old?.SpentMillionsUsd ?? 0;
            var index = _regionIndex[grant.RegionId];
            var region = regions[index];
            var local = previous.Currencies[_regionCurrencies[index]].UnitsPerDollar;
            var recoveryAccounts = region.Accounts?.CapitalRecovery;
            var eligible = recoveryAccounts is { } recorded
                ? Math.Max(0, recorded.SettledSpending - recorded.ExternalGrantSpending) / local : 0;
            var spent = Math.Min(eligible, Math.Min(grant.MonthlyLimitMillionsUsd, Math.Max(0, grant.PledgedMillionsUsd - committed)));
            records[grant.Id] = new(grant.Id, committed + spent, spent, month);
            if (spent <= 0 || region.Accounts is not { CapitalRecovery: { } recovery } accounts) continue;
            var grantPayment = spent * local;
            regions[index] = region with
            {
                Accounts = accounts with
                {
                    CapitalRecovery = recovery with { ExternalGrantSpending = recovery.ExternalGrantSpending + grantPayment },
                    InvestmentBorrowing = accounts.InvestmentBorrowing is { } borrowing ? Math.Max(0, borrowing - grantPayment) : null
                }
            };
            const string type = "reconstruction_grant_paid";
            var authority = security.Administration?.FirstOrDefault(item => item.RegionId == region.Id)?.AccountingAuthority ??
                ScenarioIndex.For(_scenario).Owners[region.Id];
            events.Add(new(EventId(date, type, grant.Id), type, date, authority, region.Id,
                "Reconstruction grant paid", FormattableString.Invariant($"The grant funded {spent:N2} million USD of completed repairs."),
                region.CauseId));
        }
        return security with { ReconstructionGrants = [.. records.Values] };
    }

    private int[][]? AccountingRegions(SecurityState? security)
    {
        if (security?.Administration is not { IsEmpty: false } administration ||
            administration.All(item => item.AccountingAuthority == item.RecognizedTerritory)) return null;
        var assigned = _countryRegions.Select(item => item.RegionIndexes.ToList()).ToArray();
        foreach (var item in administration)
        {
            if (item.AccountingAuthority == item.RecognizedTerritory) continue;
            var region = _regionIndex[item.RegionId];
            assigned[_countryIndex[item.RecognizedTerritory]].Remove(region);
            assigned[_countryIndex[item.AccountingAuthority]].Add(region);
        }
        return [.. assigned.Select(indexes => indexes.ToArray())];
    }

    internal static bool PegApplies(int anchor, ExternalAccounts? external) =>
        anchor >= 0 && external?.FloatingAfterCrisis != true;

    private bool FixedRate(int index, ExternalAccounts? external) =>
        PegApplies(_currencyAnchors[index], external) &&
        _scenario.Mandate(_scenario.Currencies[index].Id)?.ManagedShare == null;

    private struct MonetaryArea
    {
        internal double Growth, JobGap, Interference, Weight;
        internal double Pressure, Prices, PriceWeight, Inflation, Measured, Appreciation;
        internal int Members;

        internal void Include(EconomicReport report, double weight, int growthMonths)
        {
            if (weight <= 0) return;
            Members++;
            Weight += weight;
            Pressure += weight * (report.External.ExchangePressure + report.External.ExcessExchangePressure);
            Appreciation += weight * MarketDynamics.DomesticAppreciation(
                MarketDynamics.ProductivityGrowth(report.History), report.Inflation, report.Funding?.Stress ?? 0, growthMonths);
            if (report.History.Length > 0 && report.History[^1].Prices > 0)
            {
                Prices += weight * report.History[^1].Prices;
                PriceWeight += weight;
            }
            if (report.Inflation is { } measured)
            {
                Inflation += weight * measured;
                Measured += weight;
            }
        }
    }

    private ImmutableArray<CurrencyState> CloseCurrencies(WorldState state, DateOnly date,
        Dictionary<string, (double WeightedChange, double Weight, double WeightedOpenness)> inflation, Conversion[] conversions)
    {
        var currencies = state.Currencies.ToBuilder();
        // One authority per currency. Common currency areas retain their joint price target.
        var mandates = state.Countries.Select((country, i) => (currency: _countryCurrencies[i], country.EconomyReport))
            .Where((_, i) => _externalMoney?[i] != true)
            .GroupBy(row => row.currency).Where(group => group.Count() == 1 && group.First().EconomyReport is not null)
            .ToDictionary(group => group.Key, group => group.First().EconomyReport!);
        // Dollar users may have separate national accounts. Keep a single
        // reference for the price of dollars, from the last published year.
        double dollarPrices = 0, dollarWeight = 0;
        // A common central bank responds to area-wide activity and employment.
        var indicators = new MonetaryArea[currencies.Count];
        for (var j = 0; j < state.Countries.Length; j++)
        {
            var member = state.Countries[j];
            if (_externalMoney?[j] == true || member.Development is not { } economy || member.EconomyReport is not { } report) continue;
            var id = _countryCurrencies[j];
            // A new member contributes from its first month under the common
            // policy, on the same basis as the price basket below.
            foreach (var conversion in conversions)
                if (conversion.Currency == id && conversion.On <= state.Date)
                {
                    id = conversion.Anchor;
                    break;
                }
            var weight = economy.Observation.NominalOutputUsd;
            if (id == _dollar && weight > 0 && report.Inflation is { } measured)
            {
                dollarPrices += weight * measured;
                dollarWeight += weight;
            }
            var initial = _scenario.Countries[j].Opening?.Employment ?? economy.Observation.Employment;
            indicators[id].Growth += (report.QuarterGrowth ?? 0) * weight;
            var jobs = economy.Observation.Employment;
            var recent = report.History.Length >= 7 && report.History[^7].Employment > 0
                ? report.History[^7].Employment - jobs : 0;
            indicators[id].JobGap += (initial - jobs + 3 * recent) * weight;
            indicators[id].Interference += (member.Politics?.Direction?.BankPressure ?? 0) * weight;
            indicators[id].Include(report, weight, member.Progress?.GrowthMonths ?? 0);
        }
        var dollarInflation = MarketDynamics.ReferenceInflation(dollarPrices, dollarWeight);
        // Divergence is measured against both price levels at the previous
        // close. Retain the trend proxy for saves without a dollar basket.
        var dollarIndex = _dollar >= 0 && indicators[_dollar].PriceWeight > 0
            ? indicators[_dollar].Prices / indicators[_dollar].PriceWeight : 0;
        // Prices belong to the month just closed. A new member contributes its
        // consumption basket from the first month under the common policy.
        foreach (var conversion in conversions)
        {
            if (conversion.On > state.Date || !inflation.Remove(currencies[conversion.Currency].Id, out var member)) continue;
            var anchor = currencies[conversion.Anchor].Id;
            var area = inflation.GetValueOrDefault(anchor);
            inflation[anchor] = (area.WeightedChange + member.WeightedChange / conversion.Ratio,
                area.Weight + member.Weight / conversion.Ratio,
                area.WeightedOpenness + member.WeightedOpenness / conversion.Ratio);
        }
        for (var index = 0; index < currencies.Count; index++)
        {
            if (_policyIssuers[index] >= 0) continue;
            var currency = currencies[index];
            if (!inflation.TryGetValue(currency.Id, out var aggregate) || aggregate.Weight <= 0) continue;
            var monthlyInflation = aggregate.WeightedChange / aggregate.Weight;
            var annualInflation = Math.Pow(1 + monthlyInflation, 12) - 1;
            var mandate = mandates.GetValueOrDefault(index);
            var external = mandate?.External;
            var target = external?.Target ?? .02;
            ref var area = ref indicators[index];
            var common = _scenario.GlobalCalibration && external == null && area.Members > 1 &&
                index != _dollar && !FixedRate(index, null);
            var measured = common && area.Measured > 0 ? area.Inflation / area.Measured : mandate?.Inflation;
            var interference = indicators[index].Interference / Math.Max(.001, indicators[index].Weight);
            var reaction = external is null ? .05 : .025 + external.Independence * (1 - interference) * .035;
            var inflationSignal = measured ?? annualInflation;
            var outputSignal = .018 * Math.Clamp(mandate?.QuarterGrowth ?? 0, -.05, .05);
            var elapsed = (state.Date.Year - _scenario.Start.Year) * 12 + state.Date.Month - _scenario.Start.Month;
            var correction = _scenario.GlobalCalibration && mandate is { History.Length: > 0 }
                ? MarketDynamics.ExchangeCorrection(currency.UnitsPerDollar / _scenario.Currencies[index].UnitsPerDollar,
                    mandate.History[^1].Prices, elapsed, dollarIndex) : 0;
            // A national central bank cannot trade the union's currency
            // independently. Include each member's net FX demand exactly once
            // in the common quote, using output in the same dollar units.
            if (common && area.PriceWeight > 0)
                correction = MarketDynamics.ExchangeCorrection(currency.UnitsPerDollar /
                    _scenario.Currencies[index].UnitsPerDollar, area.Prices / area.PriceWeight, elapsed, dollarIndex);
            // Compare rates from the same opening snapshot, even if USD has already closed.
            // A currency union shares one spread, weighted like its consumption basket.
            var rateEffect = _dollar < 0 || index == _dollar || FixedRate(index, external) ? 0 :
                MarketDynamics.InterestRateEffect(MarketDynamics.RealSpread(
                    currency.PolicyRate - state.Currencies[_dollar].PolicyRate, measured,
                    mandates.GetValueOrDefault(_dollar)?.Inflation, _scenario.GlobalCalibration ? elapsed : 0),
                    aggregate.WeightedOpenness / aggregate.Weight);
            // The mere presence of a balance sheet is not a permanent
            // appreciation premium. Price only actual deleveraging and QE.
            if (!common && !FixedRate(index, external) && mandate?.BalanceSheet is { } sheet)
                rateEffect += .007 * Math.Max(0, sheet.Deleveraging - .10) + (sheet.Easing ? .002 : 0);
            var reference = _scenario.GlobalCalibration && !FixedRate(index, external) ? dollarInflation : .02 / 12;
            var priceChange = (monthlyInflation - reference) / (1 + reference) + rateEffect;
            // Use evidence of a sustained expansion from the published accounts.
            // A new currency and a new member can build the same track record.
            if (_scenario.GlobalCalibration && !FixedRate(index, external) && area.Weight > 0)
                priceChange -= area.Appreciation / area.Weight;
            if (mandate?.ExportCycle is { } cycle && !FixedRate(index, external))
                priceChange += cycle.CurrencyPressure;
            if (mandate?.Petroleum is { } petroleum && !FixedRate(index, external))
                priceChange += .012 * petroleum.InvestorRisk + .009 * petroleum.Stress +
                    .012 * petroleum.Dollarization - .009 * petroleum.ExchangeControls;
            if (common)
                priceChange += MarketDynamics.ExchangePressureResponse *
                    MarketDynamics.LimitExchangePressure(area.Pressure / area.Weight) + correction;
            var change = external is null ? Math.Clamp(priceChange, -.02, .02) :
                Math.Clamp(priceChange + MarketDynamics.ExchangePressureResponse * external.ExchangePressure + correction,
                    -.045, Math.Max(external.FloatingAfterCrisis ? .25 : .08, mandate?.Crisis?.PriceImpulse ?? 0));
            if (_scenario.GlobalCalibration && external is { FloatingAfterCrisis: true } && !FixedRate(index, external))
            {
                // A failed peg must clear the unmet demand for currency. Avoid
                // returning immediately to the old parity during a financing run.
                var premium = MarketDynamics.CurrencyRun(external.ExchangePressure, external.LiquidUsd,
                    external.ImportsUsd, correction);
                change = Math.Max(change, Math.Min(.25, change + premium));
            }
            if (external?.Rates is { } rates)
                change += Math.Clamp((rates.Commercial / currency.UnitsPerDollar - 1) * .03, -.003, .003);
            if (_scenario.Mandate(currency.Id)?.ManagedShare is { } share && external is { FloatingAfterCrisis: false })
            {
                var room = Math.Clamp(external.LiquidUsd / Math.Max(.001, 3 * external.ImportsUsd), 0, 1);
                change += room * (Math.Clamp(change * share, -.006, .012) - change);
            }
            var (growth, jobGap, weight) = (area.Growth, area.JobGap, area.Weight);
            var decision = MarketDynamics.MonetaryPolicy(currency, target, inflationSignal, (external?.Independence ?? .6) * (1 - interference),
                weight > 0 ? growth / weight : mandate?.QuarterGrowth ?? 0, weight > 0 ? jobGap / weight : 0);
            if (!common && !FixedRate(index, external) && mandate?.BalanceSheet is { ExpectedInflation: < .004 } balance &&
                balance.Deleveraging > .15 && inflationSignal < .03)
            {
                var floor = Math.Clamp(.0005 + .4 * balance.ExpectedInflation, 0, .0025);
                decision.Rate = Math.Min(decision.Rate, .78 * currency.PolicyRate + .22 * floor);
            }
            if (interference > 0 && !FixedRate(index, external))
            {
                decision.Rate = Math.Max(0, decision.Rate - .0015 * interference);
                if (decision.Lending is { } lending) decision.Lending = Math.Max(0, lending - .001 * interference);
            }
            currencies[index] = currency with
            {
                TransmittedRate = _scenario.GlobalCalibration ? decision.Lending : null,
                PolicyRate = Math.Clamp(_scenario.GlobalCalibration
                    ? decision.Rate
                    : currency.PolicyRate + (inflationSignal - target) * reaction + outputSignal, 0,
                    Math.Max(0.18, _scenario.Currencies[index].ReferenceRate)),
                UnitsPerDollar = _scenario.History is not null && currency.Id == "USD"
                    ? 1 : currency.UnitsPerDollar * (1 + change)
            };
        }
        for (var index = 0; index < currencies.Count; index++)
        {
            if (!FixedRate(index, mandates.GetValueOrDefault(index)?.External) ||
                _scenario.Currencies[index].Peg is not { } peg) continue;
            var anchor = currencies[_currencyAnchors[index]];
            currencies[index] = currencies[index] with { UnitsPerDollar = anchor.UnitsPerDollar * peg.Ratio };
        }
        if (_scenario.Id == "world-2000" && _euro >= 0)
            foreach (var (index, report) in mandates)
                if (_scenario.Mandate(currencies[index].Id) is { EuroParity: > 0 } band)
                    currencies[index] = NorthSeaEconomy.Band(state.Currencies[index], currencies[index],
                        currencies[_euro], state.Currencies[_euro].UnitsPerDollar, report.External, band.EuroParity.Value, band.Width);
        foreach (var conversion in conversions)
        {
            if (date < conversion.On) continue;
            var anchor = currencies[conversion.Anchor];
            currencies[conversion.Currency] = currencies[conversion.Currency] with
            {
                UnitsPerDollar = anchor.UnitsPerDollar * conversion.Ratio,
                PolicyRate = anchor.PolicyRate,
                TransmittedRate = anchor.TransmittedRate
            };
        }
        for (int i = 0; i < _policyIssuers.Length; i++)
        {
            if (_policyIssuers[i] < 0) continue;
            var cash = currencies[_policyIssuers[i]];
            var ratio = _scenario.Currencies[i].Peg is { SharesPolicyRate: true } legacy ? legacy.Ratio : 1;
            currencies[i] = currencies[i] with
            {
                UnitsPerDollar = cash.UnitsPerDollar * ratio,
                PolicyRate = cash.PolicyRate,
                TransmittedRate = cash.TransmittedRate
            };
        }
        return currencies.MoveToImmutable();
    }

    private static double RouteAccess(HistoricalWorld? history, EnergyLink link)
    {
        return history is null || history.AuthoredEnergyRoutes.Contains(link.FromRegionId + "/" + link.ToRegionId, StringComparer.Ordinal)
            ? 1 : Math.Sqrt(history.Terrain[link.FromRegionId].SurfaceCapacity * history.Terrain[link.ToRegionId].SurfaceCapacity);
    }

    private static CountryState CloseCountry(CountryState previous, DateOnly date, double output,
        double ratio, double incomeTax, double salesTax, BudgetAccounts budget, bool useLegacyTaxReview)
    {
        var activeRate = previous.IncomeTaxRate;
        if (useLegacyTaxReview && previous.DeploymentMandate == null && date.Month == 1 && previous.Debt > output * 8 && previous.GovernmentSupport >= 45)
        {
            activeRate = Math.Min(0.45, activeRate + 0.01);
        }

        return previous with
        {
            IncomeTaxRate = activeRate,
            IncomeBaseRatio = ratio,
            IncomeTaxCollected = incomeTax,
            SalesTaxCollected = salesTax,
            BudgetBalance = budget.Balance,
            Debt = previous.Debt + budget.NewBorrowing - budget.PrincipalRepaid,
            Budget = budget
        };
    }

    private static double AdjustTaxBase(CountryDefinition country, CountryState previous) =>
        Economy.Adjust(previous.IncomeBaseRatio,
            Economy.TaxTargetRatio(country.IncomeTaxRate, previous.Institutions?.HasState == false ? 0 : previous.IncomeTaxRate,
                Economy.IncomeElasticity), Economy.BaseAdjustment);

    private static string EventId(DateOnly date, string type, string subject) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{subject}");
}
