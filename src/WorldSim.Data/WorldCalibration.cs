using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private const string PopulationSource = "https://population.un.org/wpp/";
    private const string BankSource = "https://data.worldbank.org/indicator/FS.AST.PRVT.GD.ZS";
    private const string PensionSource = "https://www.ilo.org/publications/flagship-reports/world-social-protection-report-2024-26";

    private readonly Scenario _world;
    private readonly Dictionary<string, OpeningTreasury> _treasuries;
    private readonly Nation[] _nations;
    private readonly RegionDefinition[] _regions;
    private readonly Dictionary<string, Nation> _owners;
    private readonly Dictionary<string, RegionDefinition> _regionById;
    private readonly WorkServicesCalibration _workServices;
    private readonly OpeningDiplomacy _openingDiplomacy;
    private readonly OpeningCalibration _opening;

    private sealed record Nation(CountryDefinition Country, CurrencyDefinition Currency, RegionDefinition Hub, RegionDefinition? Port, RegionDefinition? TradePort)
    {
        public string Id => Country.Id;
        public long Population { get; } = Country.Regions.Sum(region => region.Population);
        public double MonthlyOutput { get; } = Country.Regions.Sum(region => region.MonthlyOutputMillions);
        public double Prosperity => Math.Clamp(Math.Log10(1 + MonthlyOutput * 12_000_000 /
            Currency.UnitsPerDollar / Math.Max(1, Population) / 500) / 2, 0, 1);
    }

    private WorldCalibration(Scenario world, string path)
    {
        _world = world;
        _treasuries = ReadTreasuries(world, path);
        _workServices = WorkServicesCalibration.Load(world.WorkServicesCatalog, path);
        _openingDiplomacy = OpeningDiplomacy.Load(world.OpeningRelationsCatalog, path);
        _opening = OpeningCalibration.Load(world.OpeningCalibrationCatalog, path, world.Start);
        var currencies = world.Currencies.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ports = (world.Security?.FormationNetwork?.OceanPorts() ?? []).ToHashSet(StringComparer.Ordinal);
        var commercial = (world.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && !t.SmallLanding && !t.Caspian)
            .Select(t => t.RegionId).ToHashSet();
        var regional = RegionalEconomyInputs.Load(world, path);
        var exports = world.EnergyLinks.GroupBy(link => link.FromRegionId).ToDictionary(g => g.Key, g => g.Sum(link => link.MonthlyUnits));
        _nations = world.Countries.Select(CalibrateOpening).Select(RegionalAccounts)
            .Select(c => regional?.Complete(c, world, exports) ?? c)
            .Select(country => new Nation(country, currencies[country.CurrencyId],
            country.Regions.MaxBy(region => region.Population)!,
            country.Regions.Where(region => ports.Contains(region.Id)).MaxBy(region => region.Population),
            country.Regions.Where(region => commercial.Contains(region.Id)).MaxBy(region => region.Population))).ToArray();
        _regions = _nations.SelectMany(nation => nation.Country.Regions).ToArray();
        _regionById = _regions.ToDictionary(region => region.Id, StringComparer.Ordinal);
        _owners = _nations.SelectMany(nation => nation.Country.Regions.Select(region => (region.Id, nation)))
            .ToDictionary(item => item.Id, item => item.nation, StringComparer.Ordinal);
    }

    public static Scenario Apply(Scenario world, string path) => new WorldCalibration(CivilInputs(world, path), path).Apply();

    private Scenario Apply()
    {
        MapLand();
        IndexPorts();
        var routes = Routes();
        var passengerHubs = _nations.SelectMany(nation => nation.Country.Regions.OrderByDescending(region => region.Population)
            .ThenBy(region => region.Id, StringComparer.Ordinal).Take(3)).Select(region => region.Id).ToHashSet(StringComparer.Ordinal);
        var passengerRoutes = routes.Where(route => passengerHubs.Contains(route.From) && passengerHubs.Contains(route.To)).ToArray();
        var tourism = Tourism(passengerRoutes);
        var energyRoutes = EnergyRoutes();
        var transport = Transport(tourism, energyRoutes, out var portRoutes);
        (var food, transport) = Crossings(Food(routes.Concat(portRoutes)), tourism, transport);
        var services = Services();
        var defense = _world.Security is { } security ? Security(security, transport) : null;
        var pensions = Complete(_world.Pensions ?? [], item => item.CountryId, _nations.Select(Pension));
        var annualPensions = pensions.ToDictionary(p => p.CountryId, p => p.AnnualSpendingMillions);
        var standing = defense?.Defense.ToDictionary(row => row.CountryId, row => (row.BudgetShare ?? 0) * 0.75);
        return _world with
        {
            Countries = [.. _nations.Select(nation => Politics(nation.Country) with
            {
                IncomeTaxRate = _treasuries.GetValueOrDefault(nation.Id)?.WageRate ?? nation.Country.IncomeTaxRate,
                Fiscal = (nation.Country.Fiscal ?? Fiscal(nation, standing?.GetValueOrDefault(nation.Id) ?? 0)) with
                {
                    Treasury = _treasuries.TryGetValue(nation.Id, out var profile)
                        ? profile with { PensionShare = annualPensions.GetValueOrDefault(nation.Id) / (nation.MonthlyOutput * 12) }
                        : nation.Country.Fiscal?.Treasury
                },
                Safety = nation.Country.Safety ?? Safety(nation)
            })],
            Pensions = pensions,
            Banking = Banking(),
            FoodMarket = food,
            HarvestWeather = Weather(food),
            Tourism = tourism,
            EnergyLinks = energyRoutes,
            OriginalEnergyRouteCount = _world.EnergyLinks.Length,
            OpeningEvidence = _world.OpeningEvidence?.ToDictionary(k => k.Key, k =>
                k.Value.Country == "CZE" && _opening.Regions.GetValueOrDefault(k.Key)?.IncomePerResident != null
                    ? k.Value with { IncomeSource = OpeningAudit.CzechRegionalIncome } : k.Value),
            Migration = Migration(passengerRoutes),
            Tariffs = _opening.Tariffs,
            EnergyOrigins = _opening.EnergyOrigins,
            IndustrialTrade = IndustrialTrade(),
            VolcanicRegions = ExposedRegions(_opening.Volcanoes),
            SeismicRegions = SeismicExposure(),
            PublicServices = services,
            CivilTransport = transport,
            PublicInvestment = Investment(services, transport),
            Security = defense
        };
    }

    private static Dictionary<string, OpeningTreasury> ReadTreasuries(Scenario world, string path)
    {
        if (world.PublicFinanceCatalog is not { } file) return [];
        if (file != Path.GetFileName(file) || !file.EndsWith(".json", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid filename for public finance.");
        var catalog = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "..", "catalogs", file);
        using var stream = File.OpenRead(catalog);
        var rows = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, OpeningTreasury>>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing public finance accounts.");
        var assigned = new Dictionary<string, double>();
        foreach (var country in world.Countries)
        {
            if (!rows.TryGetValue(country.Id, out var p) || p?.Income is not { } m ||
                p.FirstMonth is < 1 or > 12 || p.Revenue is <= 0 or > 1 || p.Spending is <= 0 or > 1 ||
                p.Concession is { } concession && (concession.Share <= 0 ||
                    concession.Share + p.MineralShare + (p.ResourceShare ?? 0) > m.NonTax + .000001 ||
                    concession.Fleets.IsDefault || concession.Fleets.Any(id => !rows.ContainsKey(id) || id == country.Id) ||
                    concession.Fleets.Distinct().Count() != concession.Fleets.Length) ||
                p.Issues is { } issues && (issues.Unsettled < 0 || issues.Official < 0 ||
                    issues.Concessional < 0 || issues.Concessional > issues.Official + 1e-8 ||
                    issues.Official + issues.Unsettled > 1.00000001 ||
                    issues.DollarShare is < 0 or > 1 || issues.OfficialDollarShare is < 0 or > 1 ||
                    issues.OfficialDollarShare is { } dollars && (issues.DollarShare == null ||
                        issues.Official <= 0 || dollars * issues.Official > issues.DollarShare + 2e-8) ||
                    issues.Interest is < 0 or > .2 || issues.Amortization is < 0 or > .5 ||
                    issues.Creditors.IsDefault || issues.Creditors.Sum(x => x.Share) > 1.00000001 ||
                    issues.Creditors.Any(x => x.Share <= 0 || x.Rate is < 0 or > .2 || x.Id == country.Id || !rows.ContainsKey(x.Id)) ||
                    issues.Creditors.DistinctBy(x => x.Id).Count() != issues.Creditors.Length) ||
                p.PersonalScale is { } scale && !ValidScale(scale) ||
                p.WageRate is < 0 or >= 1 || p.ResourceShare is < 0 || p.LocalTax is < 0 or > 1 ||
                p.MineralShare < 0 || p.MineralShare + (p.ResourceShare ?? 0) > m.NonTax + .000001 ||
                p.Company is < 0 or > 1 || p.Standard is < 0 or > 1 || p.Reduced is < 0 or > 1 ||
                p.Reduced > p.Standard || p.Imports is < 0 or > 3 || p.Assistance is < 0 or > .2 ||
                p.Retirement is { } ages && !ValidRetirement(ages) ||
                p.Compact is { } compact && (compact.Donor == country.Id || !rows.ContainsKey(compact.Donor) ||
                    !ValidCompact(compact, world.Start) || compact.Trust && p.Reserve != null ||
                    compact.Road is { } road && (road.Months <= 0 || road.DomesticUsd <= 0 ||
                        !country.Regions.Any(r => r.Id == road.RegionId))) ||
                p.Reserve is { } rule && (rule.Established < 1 || rule.Established > world.Start.Year ||
                    rule.Share is <= 0 or > 1 || rule.Abroad is < 0 or > 1 || rule.MonthlyDraw is < 0 or > 1) ||
                p.PortfolioUsd < 0 || p.IncludedInReserves && p.PortfolioUsd <= 0 ||
                p.BeneficiaryShare is < 0 or > 1 || p.PensionShare is < 0 or > 1 ||
                p.BeneficiaryShare.HasValue != p.PensionShare.HasValue ||
                (p.BeneficiaryShare == 0) != (p.PensionShare == 0) ||
                p.IndependentPensions is < 0 or > 1 || p.InsuredHealth < 0 ||
                p.InsuredHealth + p.IndependentPensions * (p.PensionShare ?? 0) > p.LocalRoom + .000001 ||
                p.LocalRoom is < 0 or > .3 || p.BroadMoney is < 0 or > 4 || p.Inflation is < -.1 or > .4 ||
                p.Civil is < 0 or > 2 || p.PublicResearchShare is < 0 or > 1 ||
                p.HasCapitalLine && p.Capital > p.Spending + .000001 ||
                new[] { p.Visitors, p.Excise, p.Education, p.Health, p.Security, p.Protection,
                    p.Capital, p.Interest, p.PublicPay, m.Earnings, m.Insurance, m.Sales, m.Profits, m.Property,
                    m.Customs, m.NonTax, m.Grants }.Any(x => x is < 0 or > 1 || !double.IsFinite(x)) ||
                Math.Abs(m.Earnings + m.Insurance + m.Sales + m.Profits + m.Property + m.Customs + m.NonTax + m.Grants - 1) > .000001)
                throw new InvalidDataException($"Invalid public finance accounts for {country.Id}.");
            if (p.SharedOil is not { } fields) continue;
            var partners = new HashSet<string>();
            foreach (var right in fields)
            {
                if (right == null || string.IsNullOrEmpty(right.Operator) || right.Operator == country.Id ||
                    !rows.ContainsKey(right.Operator) || !partners.Add(right.Operator) ||
                    !(right.Fraction > 0) || (assigned[right.Operator] = assigned.GetValueOrDefault(right.Operator) +
                        right.Fraction) > 1 + 1e-10)
                    throw new InvalidDataException($"Invalid oil entitlement for {country.Id}.");
            }
        }
        return rows;
    }

    private static bool ValidCompact(BudgetCompact compact, DateOnly opening)
    {
        if (compact.Since > opening || compact.Until <= opening || compact.Until.Day != 1 || compact.Closed ||
            compact.Operating < 0 || compact.Projects < 0 || compact.Operating + compact.Projects + compact.Regional.Total <= 0 ||
            compact.Regional.Services < 0 || compact.Regional.Capital < 0 ||
            compact.MaterialShare is < 0 or > 1 || compact.BridgeMonths is < 0 or > 120 ||
            compact.BridgeFactor is <= 0 or > 5 || compact.SetAside is < 0 or > 1 || compact.AnnualDraw < 0 ||
            compact.DonorBaseRate < 0 || compact.SetAside > 0 && compact.AnnualDraw > 0) return false;
        var last = opening;
        foreach (var band in compact.Schedule ?? [])
        {
            if (band.Effective <= last || band.Effective >= compact.Until || band.Effective.Day != 1 ||
                band.Operating < 0 || band.Projects < 0) return false;
            last = band.Effective;
        }
        return true;
    }

    private static bool ValidRetirement(PensionAge ages)
    {
        static bool Valid(double age) => age is >= 40 and <= 80;
        if (!Valid(ages.Men) || !Valid(ages.Women) || ages.AddedMonths != 0 ||
            ages.LastReform != null || ages.PhasedMonths != 0) return false;
        var last = 2000;
        foreach (var phase in ages.Schedule ?? [])
        {
            if (phase.Year <= last || phase.Year > 2100 || !Valid(phase.Men) || !Valid(phase.Women)) return false;
            last = phase.Year;
        }
        return true;
    }

    private static bool ValidScale(EarningsScale scale)
    {
        if (scale.Pay <= 0 || scale.Exemption < 0 || scale.Credit < 0 ||
            scale.Bands.IsDefaultOrEmpty || scale.Bands[0].Floor != 0) return false;
        double previous = -1;
        foreach (var band in scale.Bands)
        {
            if (band.Floor <= previous || band.Rate is < 0 or > 1) return false;
            previous = band.Floor;
        }
        return true;
    }

    private PensionDefinition Pension(Nation nation)
    {
        if (_treasuries.GetValueOrDefault(nation.Id) is { PensionShare: { } outlay, BeneficiaryShare: { } share })
            return new(nation.Id, nation.MonthlyOutput * 12 * outlay,
                share > 0 ? Math.Max(1L, (long)Math.Round(nation.Population * share)) : 0L, PensionSource);
        var beneficiaries = (long)Math.Round(nation.Population * (0.025 + 0.125 * nation.Prosperity));
        return new(nation.Id, nation.MonthlyOutput * 12 * (0.009 + 0.045 * nation.Prosperity), beneficiaries, PensionSource);
    }

    private FiscalBaseline Fiscal(Nation nation, double defenseShare)
    {
        var country = nation.Country;
        var spending = 0.075 + 0.075 * nation.Prosperity;
        var observations = _opening.Countries.GetValueOrDefault(country.Id);
        // Gross national savings include foreign income. Treat the residual as a bounded
        // estimate of government consumption, excluding separately budgeted defense.
        // A residual across different vintages of national accounts can include
        // large foreign transfers. Do not book it as government consumption.
        if (observations is { SupplementalDemand: false, ConsumptionShare: { } consumption, GrossSavingShare: { } savings })
            spending = Math.Clamp(1 - consumption - savings - defenseShare, 0.07, 0.10 + 0.13 * nation.Prosperity);
        var transfers = Math.Max(0.03, 0.009 + 0.045 * nation.Prosperity);
        var coupon = FiscalBaseline.OpeningCoupon(nation.Currency.ReferenceRate);
        if (AccessState.Open(country) is { } controls)
            coupon = FiscalBaseline.ControlledCoupon(coupon, controls.Planning * (1 - controls.FinancialAccess));
        var interest = country.OpeningDebtMillions / nation.MonthlyOutput *
            (Math.Pow(1 + coupon, 1d / 12) - 1);
        var revenue = Math.Min(0.17 + 0.15 * nation.Prosperity,
            spending + defenseShare + transfers + Math.Clamp(interest, 0, 0.025));
        // Use the same payroll and tax-inclusive retail bases as the regional settlement.
        var wageBase = 0.77 * 0.71 + spending * 0.60;
        var salesTax = 0.9 * country.SalesTaxRate;
        var productTaxes = country.OpeningDemand!.ConsumptionShare * salesTax / (1 + salesTax);
        var contribution = (revenue - productTaxes) / wageBase - 0.9 * country.IncomeTaxRate;
        return new(Math.Clamp(contribution, 0, 0.34), spending);
    }

    private ImmutableArray<BankingDefinition> Banking()
    {
        var known = (_world.Banking ?? []).ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        return [.. _nations.Select(nation =>
        {
            var estimate = Bank(nation);
            return known.TryGetValue(nation.Id, out var observed)
                ? observed with { LiquidityFacility = observed.LiquidityFacility ?? estimate.LiquidityFacility,
                    AutomaticCapitalSupport = true }
                : estimate;
        })];
    }

    private BankingDefinition Bank(Nation nation)
    {
        var share = nation.Prosperity;
        var published = _opening.Countries.GetValueOrDefault(nation.Id);
        // Sample-based ratios carry less weight than a national balance sheet.
        static double Combine(double prior, double? input, double weight) =>
            input is { } value ? weight == 1 ? value : prior + weight * (value - prior) : prior;
        var loansToOutput = Combine(0.14 + 0.44 * share,
            published?.PrivateCreditShare is { } privateCredit ? Math.Clamp(privateCredit * 0.68, 0.05, 1.3) : null,
            published?.EstimatedCredit == true ? .30 : 1);
        var loans = Math.Max(1e-4, nation.MonthlyOutput * 12 * loansToOutput);
        var assets = loans / (0.58 + 0.10 * share);
        var liquidity = 0.2 * assets;
        var deposits = 0.69 * assets;
        var observedCapital = published?.BankCapitalShare;
        var observedImpaired = published?.NonperformingShare;
        var capitalWeight = published?.CapitalMethod switch { "peers" => .30, "GFDD-returns" => .65, _ => 1d };
        var capital = Combine(0.095 + 0.025 * share + 0.01 * Math.Min(1, loansToOutput), observedCapital, capitalWeight);
        var impaired = Combine(0.1 - 0.068 * share, observedImpaired, published?.EstimatedImpairment == true ? .30 : 1);
        var equity = capital * assets;
        var policyRate = Math.Clamp(nation.Currency.ReferenceRate, 0, 0.35);
        // Deeper credit markets include more long-term loans. Approximate a mixed
        // amortization schedule of five to twenty years for estimated balance sheets.
        var repaymentMonths = 60 + 180 * Math.Min(1, loansToOutput);
        var evidence = ImmutableArray.CreateBuilder<BankingEvidence>();
        if (published?.CapitalMethod == "WDI-capital")
            evidence.Add(new(_world.Start, "Bank capital", "Capital as a share of assets in 2000.",
                "https://data.worldbank.org/indicator/FB.BNK.CAPA.ZS"));
        else if (observedCapital.HasValue && capitalWeight == 1)
            evidence.Add(new(_world.Start, "Bank capital and reserves", "The historical capital and reserves ratio anchors the estimated opening equity share.",
                "https://databank.worldbank.org/metadataglossary/global-financial-development/series/GFDD.SI.03"));
        if (observedImpaired.HasValue && published?.EstimatedImpairment != true)
            evidence.Add(new(_world.Start, "Nonperforming loans", "The historical ratio of nonperforming to gross loans applies to the estimated opening loan stock.",
                "https://databank.worldbank.org/metadataglossary/global-financial-development/series/GFDD.SI.02"));
        if (evidence.Count == 0)
            evidence.Add(new(_world.Start, "Scenario estimate", "The opening balance uses opening output and a broad income-dependent credit range.", BankSource));
        return new(nation.Id, _world.Start, new(loans, loans * impaired, liquidity,
            assets - loans - liquidity, deposits, assets - deposits - equity, equity), policyRate + 0.025,
            policyRate + 0.035, policyRate * 0.65, 0.18 + 0.27 * share,
            MinimumCapitalRatio: Math.Min(0.055 + 0.008 * (1 - share), capital * 0.68),
            MinimumLiquidityRatio: 0.08, MonthlyPrincipalShare: 1 / repaymentMonths,
            MonthlyDefaultShare: 0.0014 + 0.0018 * (1 - share), MonthlyWriteOffShare: 0.008, Source: BankSource,
            LiquidityFacility: new(_world.Start, new DateOnly(9998, 12, 1), assets * 0.12, 0.45, 0.018, 0.15),
            Evidence: evidence.ToImmutable(),
            AutomaticCapitalSupport: true, InterestBearingDepositShare: 0.58 + 0.16 * share);
    }

    private (string From, string To)[] Routes()
    {
        var regional = _nations.SelectMany(nation => nation.Country.Regions.Where(region => region.Id != nation.Hub.Id)
            .Select(region => (From: region.Id, To: nation.Hub.Id)));
        var crossBorder = _nations.SelectMany(nation => Nearest(nation, _nations, other => other.Hub, 2)
            .Select(other => (From: nation.Hub.Id, To: other.Hub.Id)));
        return [.. TwoWay(regional.Concat(crossBorder))];
    }

    private FoodMarketDefinition Food(IEnumerable<(string From, string To)> routes)
    {
        var original = _world.FoodMarket ?? new(0.155, [], [], null);
        var reserved = original.Regions.Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        var profiles = Complete(original.Regions, item => item.RegionId, CalibratedFood(original));
        var demandByRegion = profiles.ToDictionary(item => item.RegionId, item => item.MonthlyDemand, StringComparer.Ordinal);
        var harvestByRegion = profiles.ToDictionary(item => item.RegionId, item => item.AnnualHarvest, StringComparer.Ordinal);
        var secondaryHubs = _nations.Where(nation => reserved.Contains(nation.Hub.Id)).Select(nation =>
            (nation.Hub.Id, Other: nation.Country.Regions.Where(region => !reserved.Contains(region.Id))
                .MaxBy(region => region.Population)?.Id)).Where(item => item.Other is not null)
            .ToDictionary(item => item.Id, item => item.Other!, StringComparer.Ordinal);
        var links = routes.Select(route => (From: secondaryHubs.GetValueOrDefault(route.From, route.From),
                To: secondaryHubs.GetValueOrDefault(route.To, route.To)))
            .Where(route => route.From != route.To && !reserved.Contains(route.From) && !reserved.Contains(route.To))
            .Select(route => new FoodLink(route.From, route.To, 0.34 * Math.Min(demandByRegion[route.From], demandByRegion[route.To])));
        var regionalSuppliers = _nations.SelectMany(nation =>
        {
            var hub = secondaryHubs.GetValueOrDefault(nation.Hub.Id, nation.Hub.Id);
            // An entire urban belt cannot be supplied by the three farms
            // with the largest per-capita output. Rank real surpluses by volume.
            var suppliers = nation.Country.Regions.Where(region => region.Id != hub && !reserved.Contains(region.Id))
                .OrderByDescending(region => nation.Id is "RUS" or "BRA"
                    ? harvestByRegion[region.Id] - 12 * demandByRegion[region.Id]
                    : harvestByRegion[region.Id] / demandByRegion[region.Id])
                .Take(nation.Id is "RUS" or "JPN" or "BRA" ? 16 : 3).ToArray();
            return suppliers.SelectMany(source => nation.Country.Regions.Where(target => target.Id != source.Id &&
                    (!reserved.Contains(target.Id) || harvestByRegion[target.Id] < 6 * demandByRegion[target.Id]))
                .Select(target => new FoodLink(source.Id, target.Id, 0.52 * demandByRegion[target.Id])));
        });
        // A capital may be short of food even when farming regions on the
        // other side of a land border have spare stocks. Keep sea trade at ports.
        var borders = (_world.Security?.FormationNetwork?.Links ?? [])
            .Where(l => !l.SeaCrossing && !l.FleetOnly && _owners.ContainsKey(l.From) && _owners.ContainsKey(l.To))
            .Select(l => (From: _owners[l.From].Id, To: _owners[l.To].Id))
            .Where(l => l.From != l.To).ToArray();
        var adjacent = TwoWay(borders).ToLookup(l => l.From, l => l.To);
        var exporters = _nations.ToDictionary(n => n.Id, n => n.Country.Regions
            .Where(r => !reserved.Contains(r.Id))
            .OrderByDescending(r => harvestByRegion[r.Id]).Take(2).ToArray());
        var borderTrade = _nations.SelectMany(n => n.Country.Regions
            .Where(r => !reserved.Contains(r.Id) && harvestByRegion[r.Id] < 12.6 * demandByRegion[r.Id])
            .SelectMany(target => adjacent[n.Id].SelectMany(id => exporters[id])
                .Where(source => Distance(source, target) <= 1500)
                .OrderBy(source => Distance(source, target)).Take(3)
                .Select(source => new FoodLink(source.Id, target.Id,
                    .38 * Math.Min(demandByRegion[target.Id], demandByRegion[source.Id])))));
        return original with
        {
            Regions = profiles,
            Links = Complete(original.Links, item => (item.FromRegionId, item.ToRegionId),
                regionalSuppliers.Concat(links).Concat(borderTrade)),
            LocalPrices = true
        };
    }

    private HarvestWeatherDefinition Weather(FoodMarketDefinition food)
    {
        var original = _world.HarvestWeather ?? new(2000, []);
        var assigned = original.Areas.SelectMany(item => item.RegionIds).ToHashSet(StringComparer.Ordinal);
        var areas = _nations.Select(nation => new HarvestWeatherArea("estimated-" + nation.Id, nation.Country.Name,
                [.. nation.Country.Regions.Where(region => !assigned.Contains(region.Id)).Select(region => region.Id)]))
            .Where(item => !item.RegionIds.IsEmpty);
        var calendars = food.Regions.ToDictionary(r => r.RegionId);
        var observed = _opening.Countries.Where(row => row.Value.Food is not null)
            .Select(row => new ObservedHarvest(row.Key, new(_world.Start.Year, row.Value.Food!.HarvestMonth, 1)))
            .Concat(_nations.Where(nation => _opening.FoodSupply.GetValueOrDefault(nation.Id)?.SelfSufficiency is not null &&
                _opening.Countries.GetValueOrDefault(nation.Id)?.Food is null)
                // The opening self-sufficiency ratio covers the full year.
                // A random shock to a continuous component would count losses twice.
                .SelectMany(nation => nation.Country.Regions.SelectMany(region =>
                    calendars[region.Id].ContinuousShare > 0 ? Enumerable.Range(1, 12) : calendars[region.Id].Harvests()).Distinct()
                    .Select(month => new ObservedHarvest(nation.Id, new(_world.Start.Year, month, 1)))));
        return original with
        {
            Areas = [.. original.Areas, .. areas],
            ObservedHarvests = Complete(original.ObservedHarvests ?? [], row => (row.CountryId, row.Month), observed),
        };
    }

    private TourismDefinition Tourism(IEnumerable<(string From, string To)> routes)
    {
        var original = _world.Tourism ?? new([], [], null);
        if (_opening.Accommodation.Keys.Any(id => !_regionById.ContainsKey(id)))
            throw new InvalidDataException("Visitor accommodation must refer to a region in the opening world.");
        var observedSeasons = _nations.Where(nation => _opening.Countries.GetValueOrDefault(nation.Id)?.TourismNights is not null)
            .ToDictionary(nation => nation.Id, nation => Normalize(_opening.Countries[nation.Id].TourismNights!, 1), StringComparer.Ordinal);
        foreach (var (id, country) in _opening.Countries)
        {
            if (country.TourismExcludedRegions is { } excluded && (country.TourismNights is null ||
                excluded.Any(region => region is null || _owners.GetValueOrDefault(region)?.Id != id)))
                throw new InvalidDataException($"Invalid tourism region exclusions for {id}.");
        }
        var capacity = Complete(original.Destinations, item => item.RegionId, _regions.Select(region =>
        {
            var nation = _owners[region.Id];
            var share = nation.Prosperity;
            var season = region.Latitude < -15
                ? new[] { 1.15, 1.1, 1, 0.95, 0.9, 0.9, 0.9, 0.9, 0.95, 1, 1.05, 1.25 }
                : new[] { 0.85, 0.85, 0.95, 1, 1.05, 1.1, 1.2, 1.2, 1.05, 1, 0.9, 0.85 };
            var beds = _opening.Accommodation.GetValueOrDefault(region.Id)?.Beds ?? Count(region.Population * (0.001 + 0.004 * share));
            var weights = observedSeasons.TryGetValue(nation.Id, out var national) &&
                _opening.Countries[nation.Id].TourismExcludedRegions?.Contains(region.Id) != true
                ? national : Normalize(season, 1);
            return new TourismDestination(region.Id, beds, 3 + 15 * share, 1.5 + 6 * share, 0.012, [.. weights]);
        }));
        // The three largest passenger hubs can all be on the mainland. Connect the
        // main population centre of each island group to its nearest mainland hub.
        var ferries = _nations.SelectMany(n =>
        {
            var mainland = n.Country.Regions.Where(r => RegionalProfile.For(r.Id)?.Island == null)
                .OrderByDescending(r => r.Population).Take(3).ToArray();
            return n.Country.Regions.Where(r => RegionalProfile.For(r.Id)?.Island != null && mainland.Length > 0)
                .GroupBy(r => RegionalProfile.For(r.Id)!.Island).Select(g => g.MaxBy(r => r.Population)!)
                .Select(r => (r.Id, mainland.MinBy(m => Distance(r, m))!.Id));
        });
        var estimated = routes.Concat(AirRoutes()).Concat(TwoWay(ferries)).Concat(DomesticConnections())
            .Distinct().Select(route =>
            {
                var from = _regionById[route.From];
                var to = _regionById[route.To];
                var distance = Distance(from, to);
                var country = _owners[route.From].Id;
                var domestic = country == _owners[route.To].Id && RegionalProfile.LargeMarket(country);
                var air = !domestic && country != _owners[route.To].Id ||
                    domestic && (distance > 850 || Water(route.From, route.To) && distance > 310);
                var ferry = !air && Water(route.From, route.To);
                var size = Math.Min(from.Population, to.Population);
                var stays = _opening.Accommodation.GetValueOrDefault(to.Id);
                var nights = !domestic && air ? stays?.ForeignNights ?? 4 : stays?.DomesticNights ?? (air ? 3 : 2);
                if (domestic)
                {
                    var mode = air ? "air" : ferry ? "sea" : "road";
                    var popularity = AmericanState.For(to.Id) is { } us
                        ? Math.Clamp(us.Lodging * 4000 / Math.Max(1L, to.Population), .55, 2.8)
                        : RegionalProfile.Specialization(to.Id) == "Tourism" ? 1.8 : 1;
                    // Several links share one domestic travel budget. Leisure
                    // travel cannot grow in proportion to the number of hubs.
                    var frequency = RegionalProfile.RegionalMarket(country) ? .054 : .15;
                    var trips = size * frequency * popularity / (1 + distance / 1300);
                    var day = distance < 240 ? .48 : distance < 600 && !air ? .12 : .012;
                    return new PassengerLink(route.From, route.To, mode, Count(trips * .19), trips * (1 - day), trips * day,
                        nights, (air ? 26 + .04 * distance : 2 + .036 * distance) * (.4 + .6 * _owners[route.To].Prosperity),
                        Purpose: "Leisure");
                }
                var priceLevel = 0.76 + 0.48 * (_owners[route.From].Prosperity + _owners[route.To].Prosperity) / 2;
                return new PassengerLink(route.From, route.To, air ? "air" : ferry ? "sea" : "road",
                    Count(size * (air ? 0.012 : ferry ? .018 : 0.035)),
                    size * (air ? 0.022 : 0.065), size * (air ? 0.009 : 0.14), nights,
                    (air ? 8 + 0.045 * distance : ferry ? 4 + .032 * distance : 0.6 + 0.018 * distance) * priceLevel);
            });
        return CalibrateVisitors(original, capacity, estimated);
    }

    private IEnumerable<(string From, string To)> AirRoutes() => TwoWay(_nations.SelectMany(nation =>
        Nearest(nation, _nations, other => other.Hub, 2).Select(other => (nation.Hub.Id, other.Hub.Id))));

    private ImmutableArray<EnergyLink> EnergyRoutes()
    {
        var exported = _world.EnergyLinks.ToLookup(link => link.FromRegionId, StringComparer.Ordinal);
        var destinations = _nations.Where(nation => nation.TradePort is { } port &&
            port.EnergyProduction < port.EssentialEnergy + port.IndustrialEnergy).ToArray();
        var modeled = new List<EnergyLink>();
        foreach (var nation in _nations)
        {
            if (nation.TradePort is not { } origin) continue;
            var surplus = origin.EnergyProduction - origin.EssentialEnergy - origin.IndustrialEnergy -
                exported[origin.Id].Sum(link => link.MonthlyUnits);
            if (surplus <= 0.02) continue;
            var recipient = Nearest(nation, destinations, other => other.TradePort!, 1, origin).FirstOrDefault()?.TradePort;
            if (recipient is null) continue;
            var deficit = recipient.EssentialEnergy + recipient.IndustrialEnergy - recipient.EnergyProduction;
            modeled.Add(new(origin.Id, recipient.Id, Math.Min(surplus * 0.08, deficit * 0.12)));
        }
        return Complete(_world.EnergyLinks, item => (item.FromRegionId, item.ToRegionId), modeled);
    }

    private CivilTransportDefinition Transport(TourismDefinition tourism, ImmutableArray<EnergyLink> energyLinks,
        out (string From, string To)[] portRoutes)
    {
        var original = _world.CivilTransport ?? new([], [], null);
        var airport = original.Terminals.Where(item => item.Mode == "airport")
            .GroupBy(item => item.RegionId).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var port = original.Terminals.Where(item => item.Mode == "port")
            .GroupBy(item => item.RegionId).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        if (_regionById.ContainsKey("IN-WB"))
            port.TryAdd("IN-WB", new("port-kolkata", "Kolkata", "port", "IN-WB", 88.302, 22.54, new(0, 0, 0)));
        foreach (var (region, site) in port)
        {
            var capacity = Math.Max(.02, _regionById[region].Population / 40_000d * _workServices.PortCapacityFactor(region));
            // Remote North Atlantic ports must handle normal consumption
            // and replenishment, including seasonal interruptions.
            if (region is "GRL" or "FRO") capacity = Math.Max(capacity, _regionById[region].Population / 40000d * 1.85);
            if (site.SmallLanding) capacity = Math.Min(.25, capacity);
            port[region] = site with
            {
                MonthlyCapacity = site.MonthlyCapacity with
                { Food = Math.Max(site.MonthlyCapacity.Food, capacity) }
            };
        }
        var coasts = _nations.Where(nation => nation.TradePort is not null).ToArray();
        var foodPilots = (_world.FoodMarket?.Regions ?? []).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        // Nearby islands may share the same deficit. Give import-dependent ports a
        // commercial connection to a surplus market, still subject to terminal capacity.
        var exporters = coasts.Where(n => _opening.Countries.GetValueOrDefault(n.Id)?.CerealTonnes >
            .45 * n.Population && !foodPilots.Contains(n.TradePort!.Id)).ToArray();
        var caspian = port.Values.Where(p => p.Caspian).ToArray();
        var inland = caspian.SelectMany(a => caspian.Where(b => b.Id != a.Id).Select(b => (a.RegionId, b.RegionId)));
        portRoutes = [.. TwoWay(coasts.SelectMany(nation =>
            Nearest(nation, coasts, other => other.TradePort!, 1, nation.TradePort)
                .Concat(_opening.Countries.GetValueOrDefault(nation.Id)?.CerealTonnes < .2 * nation.Population
                    ? Nearest(nation, exporters, other => other.TradePort!, 2, nation.TradePort) : [])
                .Select(other => (nation.TradePort!.Id, other.TradePort!.Id))).Concat(inland))
            .Where(route => !foodPilots.Contains(route.From) && !foodPilots.Contains(route.To))];
        var boundEnergyRoutes = original.Connections.Where(item => item.Traffic == "energy")
            .Select(item => (From: original.Terminals.First(terminal => terminal.Id == item.FromTerminalId).RegionId,
                To: original.Terminals.First(terminal => terminal.Id == item.ToTerminalId).RegionId)).ToHashSet();
        var energyRoutes = energyLinks.Where(link => port.ContainsKey(link.FromRegionId) &&
            port.ContainsKey(link.ToRegionId) && port[link.FromRegionId].Caspian == port[link.ToRegionId].Caspian &&
            !boundEnergyRoutes.Contains((link.FromRegionId, link.ToRegionId))).ToArray();
        foreach (var group in energyRoutes.SelectMany(link => new[] { (Region: link.FromRegionId, link.MonthlyUnits),
            (Region: link.ToRegionId, link.MonthlyUnits) }).GroupBy(item => item.Region))
        {
            var region = _regionById[group.Key];
            var capacity = group.Sum(item => item.MonthlyUnits);
            var existing = port[region.Id];
            port[region.Id] = existing with
            {
                MonthlyCapacity = existing.MonthlyCapacity with
                { Energy = Math.Max(existing.MonthlyCapacity.Energy, capacity) }
            };
        }
        // Only size existing sites without a recorded capacity. Multiple catchments
        // using the same two airports share one physical connection.
        var flights = tourism.Links.Where(l => l.Mode == "air").ToArray();
        foreach (var group in flights.SelectMany(l => new[] { (Id: l.DepartureRegionId ?? l.FromRegionId, Link: l),
                     (Id: l.GatewayRegionId ?? l.ToRegionId, Link: l) }).GroupBy(x => x.Id))
        {
            var terminal = airport[group.Key];
            if (terminal.MonthlyCapacity.Passengers > 0) continue;
            var demand = group.Sum(x => x.Link.AnnualOvernightDemand + x.Link.AnnualDayDemand);
            airport[group.Key] = terminal with { MonthlyCapacity = new(Count(demand * 1.45 / 12), 0, 0) };
        }
        var connections = flights.Select(link => new TerminalConnection("passengers",
                airport[link.DepartureRegionId ?? link.FromRegionId].Id, airport[link.GatewayRegionId ?? link.ToRegionId].Id))
            .Concat(portRoutes.Select(link => new TerminalConnection("food", port[link.From].Id, port[link.To].Id)))
            .Concat(energyRoutes.Select(link => new TerminalConnection("energy", port[link.FromRegionId].Id, port[link.ToRegionId].Id)));
        var terminals = airport.Values.Concat(port.Values).ToDictionary(item => item.Id, StringComparer.Ordinal);
        return original with
        {
            Terminals = Complete([.. original.Terminals.Select(item => terminals.GetValueOrDefault(item.Id, item))], item => item.Id, terminals.Values),
            Connections = Complete(original.Connections, item => (item.Traffic, item.FromTerminalId, item.ToTerminalId), connections)
        };
    }

    private MigrationDefinition Migration(IEnumerable<(string From, string To)> routes)
    {
        var original = _world.Migration ?? new([], []);
        var countries = _nations.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        // Net departures are a lower bound for gross moves. Leave room for local moves
        // in high-emigration countries without overriding authored route or entry limits.
        var departureShares = _nations.ToDictionary(n => n.Id, n =>
        {
            var net = _opening.Countries.GetValueOrDefault(n.Id)?.Historical?
                .FirstOrDefault(y => y.Year == _world.Start.Year)?.NetMigration ?? 0;
            return Math.Clamp(.00025 - net / (12d * Math.Max(1L, n.Population)), .00055, .004);
        });
        var regions = Complete(original.Regions, item => item.RegionId, _regions.Select(region =>
            new MigrationRegion(region.Id, region.Population + AvailablePlaces(region),
                departureShares[_owners[region.Id].Id], 0.012, EstimatedCapacity: true)));
        var workplaces = _nations.Where(n => RegionalProfile.LargeMarket(n.Id) || n.Country.Regions.Any(r => RegionalProfile.For(r.Id) != null))
            .SelectMany(n => n.Country.Regions.OrderByDescending(r => r.MonthlyOutputMillions *
                (r.Opening?.Employment ?? 1)).Take(3).SelectMany(center => n.Country.Regions
                .Where(r => center.Id != r.Id).Select(r => (From: r.Id, To: center.Id))));
        // Attach any isolated inhabited region to a nearby larger settlement. Use a
        // deterministic spanning tree instead of a quadratic set of direct routes.
        var local = _nations.SelectMany(n =>
        {
            var places = n.Country.Regions.Where(r => r.Population > 0)
                .OrderByDescending(r => r.Population).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
            return places.Skip(1).Select((r, i) => (r.Id, places.Take(i + 1).MinBy(p => Distance(r, p))!.Id));
        });
        var compact = from origin in _nations
                      from host in _nations
                      where IslandEconomy.LabourAccess(origin.Id, host.Id)
                      select (origin.Hub.Id, host.Hub.Id);
        var andes = from host in _nations
                    where host.Id is "COL" or "PER" or "ECU" or "CHL" or "BRA" or "ARG" or "ESP" or "USA"
                    let departure = host.Id switch { "COL" => "VE-S", "BRA" => "VE-F", "ECU" or "PER" => "VE-V", _ => "VE-A" }
                    where _owners.GetValueOrDefault(departure)?.Id == "VEN"
                    select (departure, host.Hub.Id);
        var links = routes.Concat(TwoWay(compact)).Concat(TwoWay(andes)).Concat(TwoWay(local)).Concat(TwoWay(workplaces)).Concat(DomesticConnections()).Distinct().Select(route =>
        {
            var scale = Math.Min(_regionById[route.From].Population, _regionById[route.To].Population);
            var capacity = Count(scale * 0.00032);
            if (_owners[route.From] == _owners[route.To] && RegionalProfile.LargeMarket(_owners[route.From].Id))
            {
                var km = Distance(_regionById[route.From], _regionById[route.To]);
                capacity = Count(scale * .00055 / (1 + km / 1600));
                return new MigrationRoute("estimated-" + route.From + "-to-" + route.To, route.From, route.To, capacity, capacity / 7);
            }
            return new MigrationRoute("estimated-" + route.From + "-to-" + route.To, route.From, route.To, capacity, _owners[route.From] == _owners[route.To] && RegionalProfile.For(route.From) != null ? 0 : capacity / 8);
        });
        return original with
        {
            Regions = regions,
            OpeningCommunities = original.OpeningCommunities ??
                [.. _opening.Migrants.Where(m => countries.Contains(m.Home) && countries.Contains(m.Host))],
            Routes = Complete(original.Routes, item => (item.FromRegionId, item.ToRegionId),
                CalibratedMigration(original).Concat(RegisteredRoutes(original)).Concat(links)),
        };
    }

    private PublicServicesDefinition Services()
    {
        var original = _world.PublicServices ?? new(9, [], [], null, null);
        var prior = original.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var regions = _nations.SelectMany(nation => OpeningServices(nation, prior)).ToImmutableArray();
        var pilots = original.HealthcareLinks.SelectMany(item => new[] { item.ResidenceRegionId, item.ProviderRegionId })
            .ToHashSet(StringComparer.Ordinal);
        var referrals = _nations.SelectMany(nation =>
        {
            var provider = nation.Country.Regions.Where(region => !pilots.Contains(region.Id)).MaxBy(region => region.Population);
            return provider is null ? [] : nation.Country.Regions.Where(region => region != provider && !pilots.Contains(region.Id))
                .Select(region => new HealthcareLink(region.Id, provider.Id, Count(region.Population * 0.0018),
                    Math.Clamp(Count(Distance(region, provider) * 0.9), 15, 1_440)));
        });
        return original with
        {
            Regions = regions,
            HealthcareLinks = Complete(original.HealthcareLinks, item => (item.ResidenceRegionId, item.ProviderRegionId), referrals)
        };
    }

    private PublicInvestmentDefinition Investment(PublicServicesDefinition services, CivilTransportDefinition transport)
    {
        var original = _world.PublicInvestment ?? new(0.05, 1.5, []);
        var service = services.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var connected = transport.Connections.Where(item => item.Traffic == "passengers")
            .SelectMany(item => new[] { item.FromTerminalId, item.ToTerminalId }).ToHashSet(StringComparer.Ordinal);
        var airports = transport.Terminals.Where(item => item.Mode == "airport" && connected.Contains(item.Id)).ToLookup(item => _owners[item.RegionId].Id);
        var foodRoutes = transport.Connections.Where(item => item.Traffic == "food")
            .SelectMany(item => new[] { item.FromTerminalId, item.ToTerminalId }).ToHashSet(StringComparer.Ordinal);
        var freight = transport.Terminals.Where(item => item.Mode == "port" && foodRoutes.Contains(item.Id))
            .ToLookup(item => _owners[item.RegionId].Id);
        var projects = _nations.SelectMany(nation =>
        {
            var hub = nation.Hub;
            var configured = service[hub.Id];
            var inputCost = Math.Max(0.035, nation.MonthlyOutput / nation.Currency.UnitsPerDollar * 0.0012);
            var targets = new List<PublicProjectDefinition>
            {
                new("estimated-school-" + hub.Id, hub.Name + " school capacity", hub.Id, PublicCapacityKind.Education,
                    Count(configured.Education!.PhysicalUnits * 0.12), inputCost, 8, inputCost / 30),
                new("estimated-hospital-" + hub.Id, hub.Name + " hospital capacity", hub.Id, PublicCapacityKind.Healthcare,
                    Count(configured.Healthcare!.PhysicalUnits * 0.12), inputCost * 1.8, 12, inputCost / 18)
            };
            if (airports[nation.Id].MaxBy(item => item.MonthlyCapacity.Passengers) is { } airport)
                targets.Add(new("estimated-capacity-" + airport.Id, airport.Name + " expansion", airport.Id, PublicCapacityKind.Passengers,
                    Count(airport.MonthlyCapacity.Passengers * 0.12), inputCost * 2, 14, inputCost / 30));
            if (freight[nation.Id].Where(item => item.MonthlyCapacity.Food > 0).MaxBy(item => item.MonthlyCapacity.Food) is { } port)
                targets.Add(new("estimated-capacity-" + port.Id, port.Name + " freight expansion", port.Id, PublicCapacityKind.Food,
                    Math.Max(0.01, port.MonthlyCapacity.Food * 0.12), inputCost * 2, 14, inputCost / 30));
            return targets;
        });
        var maintenance = _nations.SelectMany(nation =>
        {
            var hub = nation.Hub.Id;
            var cost = Math.Max(0.004, nation.MonthlyOutput / nation.Currency.UnitsPerDollar * 0.00006);
            return new[] { new PublicMaintenanceDefinition(hub, PublicCapacityKind.Education, cost),
                new PublicMaintenanceDefinition(hub, PublicCapacityKind.Healthcare, cost * 1.3) };
        }).Concat(transport.Terminals.SelectMany(terminal => new[] { PublicCapacityKind.Passengers, PublicCapacityKind.Food, PublicCapacityKind.Energy }
            .Where(kind => terminal.CapacityFor(kind) > 0)
            .Select(kind => new PublicMaintenanceDefinition(terminal.Id, kind, Math.Max(0.004,
                _owners[terminal.RegionId].MonthlyOutput / _owners[terminal.RegionId].Currency.UnitsPerDollar * 0.00002)))));
        return original with
        {
            Projects = Complete(original.Projects, item => (item.TargetId, item.Kind), projects),
            Maintenance = Complete(original.Maintenance ?? [], item => (item.TargetId, item.Kind), maintenance)
        };
    }

    private static ImmutableArray<T> Complete<T, TKey>(ImmutableArray<T> existing, Func<T, TKey> key, IEnumerable<T> estimates)
        where TKey : notnull
    {
        var keys = existing.Select(key).ToHashSet();
        return [.. existing, .. estimates.Where(item => keys.Add(key(item)))];
    }

    private static IEnumerable<(string From, string To)> TwoWay(IEnumerable<(string From, string To)> routes) =>
        routes.SelectMany(route => new[] { route, (route.To, route.From) }).Distinct();

    private static IEnumerable<Nation> Nearest(Nation nation, IEnumerable<Nation> candidates, Func<Nation, RegionDefinition> select,
        int count, RegionDefinition? origin = null) =>
        candidates.Where(other => nation != other).OrderBy(other => Distance(origin ?? nation.Hub, select(other)))
            .ThenBy(other => other.Id, StringComparer.Ordinal).Take(count);

    private static double Distance(RegionDefinition first, RegionDefinition second) =>
        Distance(first.Latitude, first.Longitude, second.Latitude, second.Longitude);

    private static double Distance(double firstLatitude, double firstLongitude, double secondLatitude, double secondLongitude)
    {
        var latitude = (firstLatitude - secondLatitude) * Math.PI / 180;
        var longitude = (firstLongitude - secondLongitude) * Math.PI / 180;
        var half = Math.Pow(Math.Sin(latitude / 2), 2) + Math.Cos(firstLatitude * Math.PI / 180) *
            Math.Cos(secondLatitude * Math.PI / 180) * Math.Pow(Math.Sin(longitude / 2), 2);
        return 12_742 * Math.Asin(Math.Sqrt(Math.Clamp(half, 0, 1)));
    }

    private static int Count(double value) => (int)Math.Clamp(Math.Round(value), 1, int.MaxValue);
    private static int HarvestMonth(double latitude) => latitude < -12 ? 2 : latitude > 18 ? 8 : 10;
}
