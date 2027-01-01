using System.Runtime.CompilerServices;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class RankingViews
{
    private sealed record Edition(Lazy<byte[]> Map, Lazy<byte[]> Details)
    {
        public Lazy<JsonElement> Ranking { get; } = new(() => JsonSerializer.Deserialize<JsonElement>(Details.Value));
    }

    private static readonly string[] PulseMetrics = ["gdp", "population", "perCapita", "employment", "debt", "support",
        "growth", "education", "health", "stability", "energy", "satisfaction", "foodShortfall", "waterStress",
        "livingStandard", "corruption"];

    // Count strict comparisons on the same JSON numbers used by the full table.
    // Ties share the first rank. Only the selected row needs its history.
    internal static IResult Pulse(string id, Worlds worlds, string territory, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run == null) return Results.NotFound();
        var rows = For(runner, run).Ranking.Value.GetProperty("rows");
        var row = rows.EnumerateArray().FirstOrDefault(r => r.GetProperty("id").GetString() == territory);
        var comparisons = new Dictionary<string, object>();
        if (row.ValueKind != JsonValueKind.Undefined)
        {
            foreach (var metric in PulseMetrics)
            {
                if (!row.TryGetProperty(metric, out var item) || item.ValueKind != JsonValueKind.Number) continue;
                double value = item.GetDouble();
                int higher = 0, lower = 0, count = 0;
                foreach (var other in rows.EnumerateArray())
                {
                    if (!other.TryGetProperty(metric, out var v) || v.ValueKind != JsonValueKind.Number) continue;
                    count++;
                    if (v.GetDouble() > value) higher++;
                    else if (v.GetDouble() < value) lower++;
                }
                comparisons[metric] = new { higher, lower, count };
            }
        }
        return Results.Ok(new
        {
            run.BranchId,
            run.World.Date,
            run.World.Revision,
            territory,
            comparisons,
            Row = row.ValueKind == JsonValueKind.Undefined ? (JsonElement?)null : row
        });
    }

    private static Edition For(WorldRunner runner, RunState run) => Revisions.GetValue(run.World,
        _ => new(new(() => Build(runner, run, true)), new(() => Build(runner, run, false))));
    private static readonly ConditionalWeakTable<WorldState, Edition> Revisions = new();

    // One world revision and a single, bounded read. No historical observations are synthesized.
    internal static IResult Read(string id, Worlds worlds, DateOnly? date) => ReadEdition(id, worlds, date, false);
    internal static IResult Map(string id, Worlds worlds, DateOnly? date) => ReadEdition(id, worlds, date, true);

    // The trade ledger is requested only while the dialogue is open. Do not copy
    // thousands of bilateral price series into map updates for every observer.
    internal static IResult Commerce(string id, Worlds worlds, string country, string? product, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run == null || country.Length > 60 || product?.Length > 40) return Results.NotFound();
        var world = run.World;
        var state = world.Countries.FirstOrDefault(c => c.Id == country);
        if (state?.EconomyReport?.Merchandise is not { } book) return Results.NotFound();
        var index = product == null ? 0 : Array.FindIndex(book.Products.ToArray(), p => p.Id == product);
        if (index < 0) return Results.BadRequest();
        var hubs = runner.Scenario.At(world).Countries.ToDictionary(c => c.Id, c => c.Regions.MaxBy(r => r.Population));
        var purchases = book.Invoices.ToDictionary(x => x.Seller);
        var rows = world.Countries.Where(c => c.EconomyReport?.Merchandise != null).Select(c =>
        {
            var market = c.EconomyReport!.Merchandise!;
            var p = market.Products[index];
            var hub = hubs.GetValueOrDefault(c.Id);
            var sale = market.Invoices.FirstOrDefault(v => v.Seller == country);
            return new
            {
                c.Id,
                hub?.Longitude,
                hub?.Latitude,
                p.Imports,
                p.Exports,
                p.Concentration,
                p.Price,
                p.Supplier,
                p.SupplierShare,
                p.Days,
                p.Unmet,
                Bought = purchases.GetValueOrDefault(c.Id)?.Goods[index] ?? 0,
                Sold = sale?.Goods[index] ?? 0,
                Sale = sale == null ? null : new
                {
                    sale.Amount,
                    sale.Currency,
                    sale.Fx,
                    sale.Insured,
                    sale.Netted,
                    sale.Days,
                    sale.Deferred,
                    sale.Arrears,
                    sale.Mode,
                    sale.Via,
                    sale.Additional,
                    Cargo = MerchandiseData.CargoValue(sale),
                    sale.Freight,
                    sale.Duty
                }
            };
        });
        return Results.Ok(new
        {
            run.BranchId,
            state.EconomyReport.Month,
            Book = book,
            Orders = state.EconomyReport.External.Other?.Orders,
            Rows = rows
        });
    }

    internal static IResult Rural(string id, Worlds worlds, string country, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run == null || country.Length > 60) return Results.NotFound();
        var world = run.World;
        var scenario = runner.Scenario.At(world);
        var selected = world.Countries.FirstOrDefault(c => c.Id == country);
        if (selected == null) return Results.NotFound();
        var authority = (world.Security?.Administration ?? []).ToDictionary(r => r.RegionId, r => r.AccountingAuthority);
        var regions = world.Regions.ToDictionary(r => r.Id);
        var districts = scenario.Countries.SelectMany(c => c.Regions.Select(r =>
            (Owner: authority.GetValueOrDefault(r.Id, c.Id), Region: regions[r.Id]))).Where(r => r.Region.RuralLand != null)
            .ToLookup(item => item.Owner, item => item.Region);
        var rows = world.Countries.Where(c => c.Primary != null).Select(c =>
        {
            var a = c.Primary!;
            var area = districts[c.Id].Select(r => r.RuralLand!.Land).ToArray();
            var size = Math.Max(1, area.Sum(l => l.Area));
            var fields = area.Sum(l => l.Fields);
            var year = a.History.TakeLast(12).ToArray();
            var output = year.Sum(m => m.Food);
            return new
            {
                c.Id,
                Output = output,
                Productivity = fields > 0 ? year.Sum(m => m.Crops) / fields * 1000 : (double?)null,
                Fertility = fields > 0 ? area.Sum(l => l.Fields * l.Fertility) / fields : (double?)null,
                Irrigation = fields > 0 ? area.Sum(l => l.Fields * l.Irrigation) / fields : (double?)null,
                WaterStress = fields > 0 ? area.Sum(l => l.Fields * l.FarmWaterStress) / fields : (double?)null,
                a.FarmJobsLost,
                Cover = a.Forest / size,
                Clearing = area.Sum(l => l.BaseWoods - l.Woods),
                a.Balance,
                a.Stock,
                Logs = year.Sum(m => m.Logs),
                Fishing = year.Sum(m => m.Fish),
                Exports = a.Timber.Exports,
                a.FoodExports
            };
        });
        var local = districts[country].Select(r =>
        {
            var d = r.RuralLand!;
            return new
            {
                r.Id,
                d.Land,
                d.Farm,
                d.Forest.Harvest,
                d.Forest.Damage,
                d.Forest.Hazard,
                d.Forest.Planted,
                d.Forest.Cleared,
                d.Forest.CarbonChange,
                d.Forest.Illegal,
                IrrigationShortage = r.Community?.Resilience?.IrrigationShortage,
                d.FishTonnes,
                d.FishingStock,
                Need = r.Accounts?.Food?.Demand ?? 0
            };
        });
        return Results.Ok(new { world.Date, Rows = rows, Report = selected.Primary, Districts = local });
    }

    // Load only the selected ore and the edition being inspected, never the entire trade graph.
    internal static IResult Minerals(string id, Worlds worlds, string mineral, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run == null || mineral.Length > 60) return Results.NotFound();
        var rows = run.World.Countries.Select(c => (c.Id, Account: c.Progress?.Minerals.FirstOrDefault(m => m.Mineral == mineral)))
            .Where(item => item.Account != null).Select(item =>
            {
                var m = item.Account!;
                return new
                {
                    item.Id,
                    m.Extracted,
                    m.Exported,
                    m.Reserves,
                    m.Inventory,
                    Sites = m.Sites.IsDefaultOrEmpty ? null : m.Sites.GroupBy(s => s.Region)
                        .Select(g => new { Region = g.Key, Economic = g.Sum(s => s.Economic), Output = g.Sum(s => s.Output) }),
                    Flows = m.Deliveries.IsDefaultOrEmpty ? null : m.Deliveries.Where(d => d.Delivered > 0)
                        .Select(d => new { d.Supplier, d.Delivered, d.Route })
                };
            });
        return Results.Ok(new { run.World.Date, Rows = rows });
    }

    private static IResult ReadEdition(string id, Worlds worlds, DateOnly? date, bool map)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run is null) return Results.NotFound();
        var result = For(runner, run);
        return Results.Bytes((map ? result.Map : result.Details).Value, "application/json");
    }

    private static byte[] Build(WorldRunner runner, RunState run, bool map)
    {
        using var sample = BackendMetrics.Time("rankings");
        var world = run.World;
        var scenario = runner.Scenario.At(world);
        var month = new DateOnly(world.Date.Year, world.Date.Month, 1);
        var first = month.Year > 1 ? month.AddYears(-1) : DateOnly.MinValue;
        var history = runner.PublishedBetween(first, month).ToLookup(o => o.CountryId);
        var currencies = world.Currencies.ToDictionary(c => c.Id);
        var reference = scenario.Currencies.ToDictionary(c => c.Id);
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        long Residents(RegionDefinition r) => Math.Max(0, r.Population + presence.GetValueOrDefault(r.Id));
        var regions = world.Regions.ToDictionary(r => r.Id);
        var authority = (world.Security?.Administration ?? []).ToDictionary(r => r.RegionId, r => r.AccountingAuthority);
        var openingOwners = map ? null : runner.Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Owner: c.Id)))
            .ToDictionary(r => r.Id, r => r.Owner);
        var territories = scenario.Countries.SelectMany(c => c.Regions.Select(r =>
            (Owner: authority.GetValueOrDefault(r.Id, c.Id), Region: r, c.CurrencyId))).ToLookup(t => t.Owner);
        var unions = world.Constitution?.Federations ?? [];
        var membership = unions.SelectMany(f => f.Members.Select(m => (m, f))).ToDictionary(t => t.m, t => t.f);
        var byId = world.Countries.ToDictionary(c => c.Id);
        var domesticRates = scenario.Countries.ToDictionary(c => c.Id, c => currencies[c.CurrencyId].UnitsPerDollar);
        var military = map ? null : (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId);
        var conflicts = map ? null : ConflictViews.Indicators(world);
        DateOnly? published = null;
        var rows = new List<object>(world.Countries.Length);
        for (var index = 0; index < world.Countries.Length; index++)
        {
            var c = world.Countries[index];
            if (world.Constitution?.Order?.Status(c.Id)?.Lost == true) continue;
            var def = scenario.Countries[index];
            var federation = membership.GetValueOrDefault(c.Id);
            if (federation != null && federation.Chair != c.Id) continue;
            var members = federation?.Members ?? [c.Id];
            var since = FiscalIndicators.ComparableSince(world, members, federation?.Since ?? default);
            var d = c.Development;
            var observed = d?.Observation;
            var economy = c.EconomyReport;
            var rate = currencies[def.CurrencyId].UnitsPerDollar;
            var territory = members.SelectMany(m => territories[m]).ToArray();
            var people = territory.Sum(t => Residents(t.Region));
            var statisticalPopulation = territory.Where(t => !PopulationScope.Separate(t.Owner, t.Region.Id)).Sum(t => Residents(t.Region));
            var monetary = c.Institutions?.UsesMoney != false;
            var state = c.Institutions?.HasState != false;
            var series = members.SelectMany(m => history[m]).Where(o => o.Published > since)
                .GroupBy(o => o.Published).Where(g => g.Count() == members.Length).OrderBy(g => g.Key)
                .Select(g => new
                {
                    Published = g.Key,
                    Population = g.Sum(o => o.Population),
                    RealOutputUsd = g.Sum(o => o.RealOutputUsd),
                    NominalOutputUsd = g.Sum(o => o.NominalOutputUsd),
                    Employment = g.Count() == 1 ? (double?)g.First().Employment : null,
                    Support = g.Count() == 1 ? (double?)g.First().Support : null,
                    DebtUsd = g.Sum(o => o.DebtUsd)
                }).ToArray();
            var prior = series.FirstOrDefault(row => row.Published == first);
            published ??= series.LastOrDefault()?.Published;
            var current = federation == null && since < month && observed != null ? observed.NominalOutputUsd : territory.Sum(t => regions[t.Region.Id].NominalOutput / currencies[t.CurrencyId].UnitsPerDollar);
            var volume = federation == null && since < month && observed != null ? observed.RealOutputUsd : territory.Sum(t => regions[t.Region.Id].RealOutput / reference[t.CurrencyId].UnitsPerDollar);
            var annualized = current * 12;
            var joint = federation is null ? [] : members.Select(m => byId[m]).ToArray();
            double? Average(Func<CountryState, double?> selector) => joint.Any(m => selector(m) == null)
                ? null : Ratio(joint.Sum(m => selector(m)!.Value * (m.Development?.Observation.Population ?? 0)), people);
            var growth = monetary || federation != null ? Change(volume, prior?.RealOutputUsd) : null;
            var stability = federation is null ? c.Politics?.Power.Stability : Average(m => m.Politics?.Power.Stability);
            if (map)
            {
                rows.Add(new
                {
                    Id = federation?.Id ?? c.Id,
                    Members = federation?.Members,
                    Gdp = monetary || federation != null ? (double?)annualized : null,
                    Growth = growth,
                    Stability = stability
                });
                continue;
            }

            var budget = FiscalIndicators.Measure(members, byId, domesticRates, since, month);
            var (warCount, borderPressure) = conflicts?.For(members) ?? default;
            var air = members.Select(member =>
            {
                var force = military!.GetValueOrDefault(member);
                var branch = force?.Composition?.Services.FirstOrDefault(b => b.Plan.Branch == MilitaryBranch.Air);
                return (Aircraft: SecurityViews.AircraftCount(scenario.Security, force, world.Date),
                    Personnel: branch?.Plan.Personnel,
                    Spending: branch?.Spent / domesticRates[member]);
            }).ToArray();
            int? aircraft = air.All(a => a.Aircraft.HasValue) ? air.Sum(a => a.Aircraft) : null;
            int? airPersonnel = air.All(a => a.Personnel.HasValue) ? air.Sum(a => a.Personnel) : null;
            double? airSpending = air.All(a => a.Spending.HasValue) ? air.Sum(a => a.Spending) : null;
            var openingTerritories = territory.Select(t => openingOwners!.GetValueOrDefault(t.Region.Id, t.Owner))
                .Distinct(StringComparer.Ordinal).ToArray();
            var area = territory.Sum(t => t.Region.AreaKm2);
            var lastYear = series.Where(row => row.Published > first).ToArray();
            // Group public services and distribution with other services. Product taxes
            // are excluded from the composition of gross value added.
            var accounts = territory.Select(t => (Production: regions[t.Region.Id].Accounts?.Production,
                Rate: currencies[t.CurrencyId].UnitsPerDollar)).ToArray();
            double Sector(Func<ProductionAccounts, double> sector) =>
                accounts.Sum(a => sector(a.Production!) / a.Rate);
            var sectors = accounts.Any(a => a.Production == null) ? null : new
            {
                Industry = Sector(p => p.Industry.ValueAdded),
                Services = Sector(p => p.Services.ValueAdded + p.PublicServices + p.FoodDistribution),
                Agriculture = Sector(p => p.Agriculture),
                Energy = Sector(p => p.Energy),
                Defense = Sector(p => p.Defense)
            };
            double? annual = lastYear.Length == 12 ? lastYear.Sum(o => o.NominalOutputUsd) : null;
            var power = members.Select(m => world.Power?.Countries.GetValueOrDefault(m)).OfType<PowerAccount>().ToArray();
            double? SumPower(Func<PowerAccount, double> read) => power.Length == members.Length ? power.Sum(read) : null;
            double? PowerMean(Func<PowerAccount, double> read) => power.Length == members.Length
                ? Ratio(power.Sum(p => read(p) * p.Demand), power.Sum(p => p.Demand)) : null;
            var Generation = SumPower(p => p.Generation);
            var PowerImports = SumPower(p => p.Purchases.Where(f => f.Carrier == 4 && !members.Contains(f.Supplier)).Sum(f => f.Volume));
            var PowerExports = SumPower(p => p.Exports - p.Purchases.Where(f => f.Carrier == 4 && members.Contains(f.Supplier)).Sum(f => f.Volume));
            var PowerUse = people > 0 ? SumPower(p => p.Used) * 1e9 / people : null;
            var PowerPrice = PowerMean(p => p.Price);
            var Independence = PowerMean(p => p.Independence);
            var Efficiency = volume > 0 ? SumPower(p => p.Used) * 1000 / volume : null;
            var CleanPower = Generation > 0 ? SumPower(p => p.Plants.Skip(3).Sum(g => g.Output)) / Generation : null;
            var Unserved = PowerMean(p => p.Unserved / Math.Max(1e-10, p.Demand));
            var OilProduction = SumPower(p => p.Fuels[0].Production);
            var GasProduction = SumPower(p => p.Fuels[1].Production);
            var CoalProduction = SumPower(p => p.Fuels[2].Production);
            var EnergyPoverty = PowerMean(p => p.Poverty);
            var support = c.Politics?.Power;
            var social = c.Society;
            var debt = observed?.DebtUsd ?? c.Debt / rate;
            if (federation != null)
            {
                debt = joint.Sum(m => m.Debt / domesticRates[m.Id]);
                var basis = joint.All(m => m.EconomyReport?.Treasury.AnnualNominal != null)
                    ? joint.Sum(m => m.EconomyReport!.Treasury.AnnualNominal!.Value / domesticRates[m.Id])
                    : annual ?? annualized;
                rows.Add(new
                {
                    openingTerritories,
                    aircraft,
                    airPersonnel,
                    airSpending,
                    federation.Id,
                    federation.Name,
                    federation.Flag,
                    federation.Chair,
                    federation.Members,
                    Regime = "Federation",
                    Population = people,
                    StatisticalPopulation = statisticalPopulation,
                    PopulationGrowth = Change(people, prior?.Population),
                    Density = Ratio(people, area),
                    Area = area,
                    Gdp = annualized,
                    AnnualGdp = annual,
                    PerCapita = Ratio(annualized * 1e6, people),
                    RealGdp = volume * 12,
                    Growth = growth,
                    Inflation = Average(m => m.EconomyReport?.Inflation),
                    Debt = debt,
                    DebtRatio = Ratio(debt, basis),
                    budget.MonthlyBalance,
                    budget.FiscalBalance,
                    budget.PublicRevenue,
                    budget.OverdueBills,
                    DebtRatioEstimated = joint.Any(m => m.EconomyReport?.Treasury.ObservedMonths is not 12),
                    // Member exports include internal transactions. A consolidated series is unavailable.
                    Exports = (double?)null,
                    Inequality = (double?)null,
                    Investment = Average(m => m.Development?.InvestmentShare),
                    Employment = Mean(r => r.Employment),
                    Health = Mean(r => r.HealthCoverage),
                    ElectricityAccess = Average(m => m.Development?.Rural?.Electricity),
                    DrinkingWater = Average(m => m.Development?.Rural?.DrinkingWater),
                    Education = Mean(r => r.EducationCoverage),
                    Satisfaction = Mean(r => r.Satisfaction),
                    Support = Average(m => m.GovernmentSupport),
                    Stability = stability,
                    WarCount = warCount,
                    BorderPressure = borderPressure,
                    CrisisPressure = joint.Max(m => m.Progress?.Review?.Affairs?.History.LastOrDefault()?.Score),
                    PressureKind = joint.Select(m => m.Progress?.Review?.Affairs?.History.LastOrDefault())
                        .OfType<PressureReport>().MaxBy(p => p.Score)?.Kind,
                    Corruption = Average(m => m.Politics?.Power.Corruption),
                    Administration = Average(m => m.Society?.Administration),
                    CultureAccess = Average(m => m.PublicAffairs?.Recreation?.Culture),
                    SportStrength = Average(m => m.PublicAffairs?.Recreation?.SportStrength),
                    SportParticipation = Average(m => m.PublicAffairs?.Recreation?.Participation),
                    SoftPower = Average(m => m.PublicAffairs?.Recreation?.SoftPower),
                    LivingStandard = Average(m => m.Society?.LivingStandard),
                    Urban = Average(m => m.Society?.Urban),
                    BusinessConfidence = Average(m => m.Society?.BusinessConfidence),
                    WaterStress = Average(m => m.Society?.WaterStress),
                    Pollution = Average(m => m.Society?.Pollution),
                    Generation,
                    PowerImports,
                    PowerExports,
                    PowerUse,
                    PowerPrice,
                    Independence,
                    Efficiency,
                    CleanPower,
                    Unserved,
                    OilProduction,
                    GasProduction,
                    CoalProduction,
                    EnergyPoverty,
                    Energy = Mean(r => r.EnergyCoverage),
                    FoodShortfall = Average(m => m.Development?.Observation.Shortfall),
                    Births = joint.Sum(m => m.Development?.Observation.Births),
                    Deaths = joint.Sum(m => m.Development?.Observation.Deaths),
                    Migration = joint.Sum(m => m.Development?.Observation.NetMigration),
                    Sectors = sectors,
                    History = series
                });
                continue;
            }
            double? Mean(Func<RegionState, double> metric) => Ratio(territory.Sum(t =>
                metric(regions[t.Region.Id]) * Residents(t.Region)), people);
            rows.Add(new
            {
                openingTerritories,
                aircraft,
                airPersonnel,
                airSpending,
                c.Id,
                def.Name,
                def.Flag,
                Regime = InstitutionViews.Regime(def, c.Institutions),
                Population = people,
                StatisticalPopulation = statisticalPopulation,
                PopulationGrowth = Change(people, prior?.Population),
                Density = Ratio(people, area),
                Area = area,
                Gdp = monetary ? (double?)annualized : null,
                AnnualGdp = monetary ? annual : null,
                PerCapita = monetary ? Ratio(annualized * 1e6, people) : null,
                RealGdp = monetary ? (double?)volume * 12 : null,
                Growth = growth,
                Inflation = economy?.Inflation,
                Debt = monetary && state ? (double?)debt : null,
                DebtRatio = monetary && state ? economy?.Treasury.DebtRatio ?? Ratio(debt, annual ?? annualized) : null,
                DebtRatioEstimated = economy?.Treasury.ObservedMonths is not 12,
                budget.MonthlyBalance,
                budget.FiscalBalance,
                budget.PublicRevenue,
                budget.OverdueBills,
                Exports = economy?.External.ExportsUsd,
                Investment = d?.InvestmentShare,
                Inequality = economy?.Households.Gini,
                Employment = observed?.Employment ?? Mean(r => r.Employment),
                Health = d?.Health ?? Mean(r => r.HealthCoverage),
                ElectricityAccess = d?.Rural?.Electricity,
                DrinkingWater = d?.Rural?.DrinkingWater,
                Education = d?.Education ?? Mean(r => r.EducationCoverage),
                Satisfaction = Mean(r => r.Satisfaction),
                Support = state ? (double?)c.GovernmentSupport : null,
                Stability = stability,
                WarCount = warCount,
                BorderPressure = borderPressure,
                CrisisPressure = c.Progress?.Review?.Affairs?.History.LastOrDefault()?.Score,
                PressureKind = c.Progress?.Review?.Affairs?.History.LastOrDefault()?.Kind,
                Corruption = support?.Corruption,
                Administration = social?.Administration,
                CultureAccess = c.PublicAffairs?.Recreation?.Culture,
                SportStrength = c.PublicAffairs?.Recreation?.SportStrength,
                SportParticipation = c.PublicAffairs?.Recreation?.Participation,
                SoftPower = c.PublicAffairs?.Recreation?.SoftPower,
                LivingStandard = social?.LivingStandard,
                Urban = social?.Urban ?? (world.Date == scenario.Start ? Ratio(territory.Sum(t =>
                    (t.Region.OpeningUrban ?? 0) * Residents(t.Region)), people) : null),
                BusinessConfidence = social?.BusinessConfidence,
                WaterStress = social?.WaterStress,
                Pollution = social?.Pollution,
                Generation,
                PowerImports,
                PowerExports,
                PowerUse,
                PowerPrice,
                Independence,
                Efficiency,
                CleanPower,
                Unserved,
                OilProduction,
                GasProduction,
                CoalProduction,
                EnergyPoverty,
                Energy = observed?.EnergyCoverage ?? Mean(r => r.EnergyCoverage),
                FoodShortfall = observed?.Shortfall,
                Births = observed?.Births,
                Deaths = observed?.Deaths,
                Migration = observed?.NetMigration,
                Sectors = sectors,
                History = series
            });
        }
        var wars = world.Security?.Disputes.Count(d => d.WarSince != null && d.PeaceOn == null &&
            (d.Chronicle?.FirstContact != null || d.WarSince <= scenario.Start &&
                ConflictHistory.UnderwayAtOpening(d.WarSince, scenario.Start, scenario.Security?.Disputes.FirstOrDefault(x => x.Id == d.Id))));
        var pressures = world.Countries.Select(c => c.Progress?.Review?.Affairs?.History.LastOrDefault()?.Score).ToArray();
        int? severe = pressures.Any(n => n.HasValue) ? pressures.Count(n => n >= 70) : null;
        if (map)
            return JsonSerializer.SerializeToUtf8Bytes(new { world.Date, world.Revision, run.BranchId, Rows = rows, Published = published, Wars = wars, Severe = severe }, JsonSerializerOptions.Web);
        // Count each regional labour force once, even when the tax authority changes.
        double workers = 0, employed = 0;
        foreach (var c in scenario.Countries)
            foreach (var r in c.Regions)
            {
                var value = regions[r.Id];
                var workforce = value.Accounts?.LaborForce ??
                    Residents(r) * (r.Opening ?? c.Opening ?? OpeningStatistics.Default).LaborForceShare;
                workers += workforce;
                employed += workforce * value.Employment;
            }
        var summary = new
        {
            Unemployment = Ratio(workers - employed, workers),
            Recessions = world.Countries.Any(c => c.EconomyReport != null)
                ? (int?)world.Countries.Count(c => c.EconomyReport?.Cycle is "Recession" or "Depression") : null,
            Wars = wars,
            Severe = severe,
            Directory = world.Countries.Where(c => c.Institutions?.HasState == true && c.Politics != null).Select(c => new
            {
                c.Id,
                Names = c.Politics!.Parties.Select(p => PoliticalViews.PartyLabel(p.Name))
                    .Concat(c.Politics.Ministers.Select(m => PoliticalViews.PartyLabel(m.Party))).Distinct()
            })
        };
        return JsonSerializer.SerializeToUtf8Bytes(new { world.Date, world.Revision, run.BranchId, Month = month, Rows = rows, Summary = summary }, JsonSerializerOptions.Web);
    }

    private static double? Ratio(double numerator, double denominator) => denominator > 0 ? numerator / denominator : null;
    private static double? Change(double current, double? previous) => previous > 0 ? current / previous - 1 : null;
}
