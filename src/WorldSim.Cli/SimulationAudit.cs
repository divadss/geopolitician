using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class SimulationAudit
{
    public static bool Run(Scenario scenario, WorldEngine engine, int days, TextWriter output, bool allCountries = false, TextWriter? foodReport = null,
        string calibration = "historical", AuditOptions? options = null)
    {
        foodReport?.WriteLine("month,region,opening,harvest,imports,exports,aidIn,aidOut,consumed,storageLoss,closing,demand,unavailable,unaffordable,inboundCapacity,price");

        var regions = scenario.Countries.SelectMany(country => country.Regions).ToArray();
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var openingOutput = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId]);
        var regionRates = scenario.Countries.SelectMany(c => c.Regions.Select(_ => rates[c.CurrencyId])).ToArray();
        var foodWindow = new Queue<(double Demand, double Unmet, double Unaffordable)>(12);
        var outputWindow = new Queue<double>(24);
        var tradeWindow = new Queue<(double Ordered, double Delivered, int Defaults, int Forced, double Stress)>(12);
        var currencyIndexes = scenario.Currencies.Select((currency, index) => (currency.Id, index)).ToDictionary();
        var regionCurrencies = scenario.Countries.SelectMany(c => c.Regions.Select(_ => currencyIndexes[c.CurrencyId])).ToArray();
        var openingPopulation = regions.Sum(region => region.Population);
        var regionIds = regions.Select(region => region.Id).ToHashSet(StringComparer.Ordinal);
        var sea = scenario.Id == "world-2000" ? new NavalGeography(scenario.Security?.FormationNetwork) : null;
        // An inland patrol crew can remain at its recorded river or lake base.
        // Never grant that base a sea exit or accept an inland cruise.
        var inlandStations = (scenario.Security?.Defense ?? []).SelectMany(f =>
            (f.Composition?.Presence ?? []).Where(p => p.Branch == MilitaryBranch.Navy && p.Personnel > 0)
                .Select(p => (f.CountryId, p.RegionId))).ToHashSet();
        if (sea != null)
            foreach (var c in scenario.Countries.Where(c => c.Regions.Any(r => sea.Connected(r.Id))))
                inlandStations.RemoveWhere(p => p.CountryId == c.Id);
        var world = engine.Create();
        var opening = world.Date;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var issues = new List<string>();
        var violations = new Dictionary<string, int>(StringComparer.Ordinal);
        var samples = new List<object>();
        var types = new HashSet<string>(StringComparer.Ordinal);
        var failures = 0;
        var months = 0;
        var randomEvents = 0;
        var tariffRounds = new Dictionary<string, int>();
        var activeFrontDays = 0;
        var stalemateDays = 0;
        var mandates = 0;
        var mobilizationPeak = 0;
        var episodes = 0;
        var currencyCrises = 0;
        var creditSqueezes = 0;
        // Preserve the checkpoint key. It counts every successful forced
        // takeover by state security organs, including a non-army takeover.
        var militaryTakeovers = 0;
        var countryMonths = 0L;
        var defaultEpisodes = 0;
        var lastDefault = new Dictionary<string, int>();
        var distress = new HashSet<string>();
        var renewals = 0;
        var domestic = 0;
        var crises = 0;
        var expansions = 0;
        // The local accounting unit survives changes of administration.
        var openingRates = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Rate: rates[c.CurrencyId])))
            .ToDictionary(r => r.Id, r => r.Rate);
        var geography = allCountries && scenario.Id == "world-2000" ? new ReferenceGeography(scenario) : null;
        var focus = scenario.Countries.Where(c => allCountries || c.Id is "ETH" or "FJI" or "CHN" or "USA" or "CZE")
            .ToDictionary(c => c.Id, c => (Population: c.Regions.Sum(r => r.Population),
                Statistical: c.Regions.Where(r => !PopulationScope.Separate(c.Id, r.Id)).Sum(r => r.Population),
                Real: c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId],
                Regions: c.Regions.Select(r => r.Id).ToHashSet(), Series: new Queue<CountryObservation>(),
                Households: new Queue<(double Consumption, double Income, double Jobs)>(),
                Trade: new Queue<(double Imports, double Exports, double Rate, double Generation, double? Inflation)>(),
                Civil: new Queue<(long Visitors, double Risk, double Commuters, double Farms, double Water)>(),
                Food: new Queue<(double Affordability, double Supply, double Harvest, double Imports, double Stock)>()));
        var drivers = focus.Keys.ToDictionary(k => k, _ => new AuditDrivers());
        var cutoff = opening.AddDays(days);
        if (options?.Resume != null)
        {
            var checkpoint = options.Load(cutoff);
            world = checkpoint.World;
            samples = checkpoint.Samples;
            ids = checkpoint.Ids;
            types = checkpoint.Types;
            outputWindow = checkpoint.OutputWindow;
            months = checkpoint.Months;
            randomEvents = checkpoint.RandomEvents;
            tariffRounds = checkpoint.TariffRounds;
            activeFrontDays = checkpoint.ActiveFrontDays;
            stalemateDays = checkpoint.StalemateDays;
            mandates = checkpoint.Mandates;
            mobilizationPeak = checkpoint.MobilizationPeak;
            episodes = checkpoint.Episodes;
            currencyCrises = checkpoint.CurrencyCrises;
            creditSqueezes = checkpoint.CreditSqueezes;
            militaryTakeovers = checkpoint.MilitaryTakeovers;
            countryMonths = checkpoint.CountryMonths;
            defaultEpisodes = checkpoint.DefaultEpisodes;
            lastDefault = checkpoint.LastDefault;
            distress = checkpoint.Distress;
            renewals = checkpoint.Renewals;
            domestic = checkpoint.Domestic;
            crises = checkpoint.Crises;
            expansions = checkpoint.Expansions;
            scenario = scenario.At(world);
            regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
            regionRates = scenario.Countries.SelectMany(c => c.Regions.Select(_ => rates[c.CurrencyId])).ToArray();
            regionCurrencies = scenario.Countries.SelectMany(c => c.Regions.Select(_ => currencyIndexes[c.CurrencyId])).ToArray();
        }
        var domains = allCountries && scenario.Id == "world-2000" ? new DomainAudit(world.Security!, scenario.Start) : null;
        if (world.Date > scenario.Start) domains?.OpenYear(world);
        var warAudit = domains == null ? null : new ConflictYearAudit();
        while (world.Date < cutoff)
        {
            var previous = world;
            world = engine.Advance(previous, shockEnabled: true);
            if (world.Countries.Length != previous.Countries.Length)
            {
                scenario = scenario.At(world);
                regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
                regionRates = scenario.Countries.SelectMany(c => c.Regions.Select(_ => rates[c.CurrencyId])).ToArray();
                regionCurrencies = scenario.Countries.SelectMany(c => c.Regions.Select(_ => currencyIndexes[c.CurrencyId])).ToArray();
                Check(world.Regions.Select(r => r.Id).SequenceEqual(regions.Select(r => r.Id)) &&
                    regionIds.SetEquals(regions.Select(r => r.Id)), "world", "constitutional territory");
            }
            if (world.Security is { BattleUpdates.IsDefaultOrEmpty: false } daily)
            {
                activeFrontDays += daily.BattleUpdates.Count(item => item.Calculation is not null);
                stalemateDays += daily.BattleUpdates.Count(x => x.Status == "Stalemate" && x.Calculation != null);
            }
            foreach (var item in world.Events)
            {
                Check(ids.Add(item.Id) && item.Date == world.Date, item.Id, "event identity or date");
                if (item.Type == "tariff_dispute")
                {
                    var stage = item.Title.Split(" · ")[^1];
                    tariffRounds[stage] = tariffRounds.GetValueOrDefault(stage) + 1;
                    Check(item.CauseId == null || ids.Contains(item.CauseId), item.Id, "tariff decision chain");
                }
                if (item.Type == "currency_crisis") currencyCrises++;
                if (item.Type == "funding_squeeze") creditSqueezes++;
                if (item.Type == "mandate_opened") mandates++;
                if (item.Type is "political_crisis" or "international_crisis" or "domestic_crisis") crises++;
                if (item.Type == "war_renewed") renewals++;
                if (item.Type == "crisis_spreads") expansions++;
                if (item.Type == "war_opened")
                {
                    episodes++;
                    if (DomainAudit.Domestic(world, item)) domestic++;
                }
                if (!item.Type.StartsWith("random_", StringComparison.Ordinal)) continue;
                randomEvents++;
                types.Add(item.Type);
            }
            domains?.Day(world);
            warAudit?.Day(previous, world);
            if (world.Date.Day != 1) continue;
            // New states may have opening inventory without a published report.
            // Compare against the last world close as well as each country's
            // allocation. National arithmetic alone misses duplicated transfers.
            var goodsTotals = new Dictionary<string, (double Stock, double Incoming, double Opening, double Delivered)>();
            foreach (var old in previous.Countries)
                if (old.EconomyReport?.Merchandise is { } market)
                    foreach (var p in market.Products)
                    {
                        var t = goodsTotals.GetValueOrDefault(p.Id);
                        goodsTotals[p.Id] = (t.Stock + p.Stock, t.Incoming + p.Transit, 0, 0);
                    }
            foreach (var (i, country) in world.Countries.Index())
            {
                if (country.EconomyReport?.Merchandise is not { } current) continue;
                foreach (var (k, p) in current.Products.Index())
                {
                    Check(p.Stock >= 0 && p.Transit >= 0 && p.ForeignStock >= 0 && p.ForeignStock <= p.Stock &&
                        Balanced(p.Opening + p.Output + p.Received, p.Sold + p.Stock + p.Waste + p.Used),
                        country.Id, "merchandise inventory");
                    if (!goodsTotals.TryGetValue(p.Id, out var t)) continue;
                    var delivered = p.Received + p.Transit - p.Dispatched;
                    goodsTotals[p.Id] = (t.Stock, t.Incoming, t.Opening + p.Opening, t.Delivered + delivered);
                    if (i >= previous.Countries.Length) continue;
                    var before = previous.Countries[i];
                    var priorGoods = before.InheritedMerchandise.IsDefaultOrEmpty
                        ? MerchandiseStock.From(before.EconomyReport?.Merchandise?.Products[k])
                        : before.InheritedMerchandise[k];
                    Check(Balanced(p.Opening, priorGoods.Stock) && Balanced(delivered, priorGoods.Transit),
                        country.Id, "merchandise opening and transit");
                }
            }
            foreach (var (id, t) in goodsTotals)
                Check(Balanced(t.Stock, t.Opening) && Balanced(t.Incoming, t.Delivered), id, "world merchandise carryover");
            CheckRural("nitrogen", a => a.Nitrogen, a => a.Nitrogen);
            CheckRural("feed", a => a.Feed, a => a.Feed);
            CheckRural("timber", a => a.Timber, a => a.Timber);
            void CheckRural(string name, Func<RuralReport, RuralGoods> goods, Func<RuralInventory, double> inherited)
            {
                double imports = 0, exports = 0, starts = 0, prior = 0;
                var first = true;
                var inventory = name + " inventory";
                var continuity = name + " opening stock";
                foreach (var old in previous.Countries)
                    if (old.Primary is { } report)
                    {
                        first = false;
                        prior += goods(report).Closing;
                    }
                foreach (var (i, country) in world.Countries.Index())
                {
                    if (country.Primary is not { } current || current.Date != world.Date) continue;
                    var row = goods(current);
                    imports += row.Imports;
                    exports += row.Exports;
                    starts += row.Opening;
                    Check(row.Opening >= 0 && row.Produced >= 0 && row.Imports >= 0 && row.Exports >= 0 &&
                        row.Used >= 0 && row.Used <= row.Demand && row.Closing >= 0 && row.StorageLoss >= 0 && row.Price > 0 &&
                        Balanced(row.Opening + row.Produced + row.Imports, row.Closing + row.Used + row.Exports + row.StorageLoss) &&
                        Balanced(row.Imports, row.Deliveries.Sum(d => d.Delivered)), country.Id, inventory);
                    if (i >= previous.Countries.Length) continue;
                    var before = previous.Countries[i];
                    if (before.InheritedRural is { } split)
                        Check(Balanced(row.Opening, inherited(split)), country.Id, continuity);
                    else if (before.Primary is { } last)
                        Check(Balanced(row.Opening, goods(last).Closing), country.Id, continuity);
                }
                Check(first || Balanced(prior, starts), "world", continuity);
                Check(Balanced(imports, exports), "world", name + " trade");
            }
            var takeoversToday = world.Countries.Count(c => RegimeState.TookPower(c, world.Date));
            militaryTakeovers += takeoversToday;
            months++;
            if (world.Europe?.Settlement is { } eu)
                Check(eu.Month == world.Date.AddMonths(-1) && eu.Paid <= eu.Ceiling + 1e-8 &&
                    Balanced(eu.Paid, eu.Accounts.Values.Sum(a => a.Contribution)) &&
                    Balanced(eu.Paid, eu.Accounts.Values.Sum(a => a.Received)), "EU", "European budget");
            if (world.CivilTransport?.Maritime is { Afloat: { } afloat } freight)
            {
                var inTransit = (previous.CivilTransport?.Maritime?.Afloat ?? []).ToLookup(b => b.Order.Traffic);
                var remaining = afloat.ToLookup(b => b.Order.Traffic);
                var shipped = freight.Shipments.ToLookup(s => s.Traffic);
                foreach (var traffic in inTransit.Select(g => g.Key).Concat(shipped.Select(g => g.Key))
                    .Concat(remaining.Select(g => g.Key)).Distinct())
                {
                    var sent = shipped[traffic].Sum(s => s.ValueUsd);
                    var landed = shipped[traffic].Sum(s => s.ArrivedUsd ?? s.ValueUsd);
                    Check(Balanced(inTransit[traffic].Sum(b => b.ValueUsd) + sent,
                        landed + remaining[traffic].Sum(b => b.ValueUsd)), "world", $"cargo in transit {traffic}");
                }
                // A balanced global total can still conceal deliveries to
                // the wrong warehouse. Relief is a separate, unpriced flow.
                var incomingParts = remaining["industry"].ToLookup(b => b.Order.Buyer);
                foreach (var country in world.Countries)
                    if (country.Development?.Stocks is { } parts)
                        Check(Balanced(parts.InTransitUsd, incomingParts[country.Id].Sum(b => b.ValueUsd)),
                            country.Id, "industrial cargo by consignee");
                var inbound = remaining["food"].Where(b => !b.Order.Relief).ToLookup(b => b.Order.Region);
                Check(inbound.All(g => g.Key != null && regionIds.Contains(g.Key)), "world", "food destination");
                foreach (var r in world.Regions)
                    Check(Balanced(r.Accounts?.Food?.InTransit ?? 0, inbound[r.Id].Sum(b => b.Quantity)),
                        r.Id, "commercial food in transit");
                Check(afloat.All(b => b.Quantity > 0 && b.ValueUsd > 0 && b.Sailed >= 0 && b.Sailed <= b.Days &&
                    b.WaitDays >= 0 && b.Loaded <= freight.Month && b.Passed >= 0 && b.Passed <= b.Via.Length &&
                    (b.Turn == null || b.Rerouted && b.Turn.Sailed >= 0 && b.Turn.Sailed <= b.Sailed &&
                        b.Turn.Passed >= 0 && b.Turn.Passed <= b.Passed && Math.Abs(b.Turn.Longitude) <= 180 &&
                        Math.Abs(b.Turn.Latitude) <= 90)),
                    "world", "cargo progress");
                Check(freight.Ports.All(p => p.Handled >= 0 && p.Handled <= p.Capacity + 1e-8 && p.Waiting >= 0) &&
                    Balanced(freight.Ports.Sum(p => p.Handled),
                        freight.Shipments.Sum(s => s.Slots + (s.ArrivedUsd ?? s.ValueUsd) / 10)), "world", "port handling");
                Check(freight.Passages.All(p => p.Used >= 0 && p.Used <= p.Available + 1e-8) &&
                    Balanced(freight.Passages.Sum(p => p.FeesUsd), freight.Shipments.Sum(s => s.FeesUsd)), "world", "passage reservations");
            }
            if (world.Power is { } system)
            {
                var books = system.Countries;
                var invoices = books.SelectMany(b => b.Value.Purchases.Select(f => (Buyer: b.Key, Flow: f))).ToArray();
                var credits = invoices.ToLookup(x => x.Flow.Supplier);
                var transit = invoices.SelectMany(x => (x.Flow.Via ?? []).Select(id =>
                    (Country: id, Fee: x.Flow.TransitUsd / x.Flow.Via!.Length))).ToLookup(x => x.Country);
                Check(Balanced(books.Values.Sum(b => b.Trade?.NetUsd ?? 0), 0), "world", "energy payments");
                for (int k = 0; k < 5; k++)
                {
                    var sent = invoices.Where(x => x.Flow.Carrier == k).Sum(x => x.Flow.Volume);
                    var received = books.Values.Sum(b => k == 4 ? b.Imports : b.Fuels[k].Imports);
                    var exports = books.Values.Sum(b => k == 4 ? b.Exports : b.Fuels[k].Exports);
                    if (k < 4)
                    {
                        var outstanding = books.Values.Sum(b => b.Fuels[k].InTransit);
                        received += outstanding - (previous.Power?.Countries.Values.Sum(b => b.Fuels[k].InTransit) ?? 0);
                        var cargo = world.CivilTransport?.Maritime?.Afloat ?? [];
                        var kind = PowerMarket.CargoType(k);
                        var fuel = cargo.Where(b => b.Order.Traffic == kind).ToLookup(b => b.Order.Buyer);
                        Check(fuel.All(g => books.ContainsKey(g.Key)), "world", $"unknown consignee for {kind}");
                        foreach (var (id, book) in books)
                            Check(Balanced(book.Fuels[k].InTransit, fuel[id].Sum(b => b.Quantity)),
                                id, $"fuel in transit {kind}");
                    }
                    Check(Balanced(sent, received) && Balanced(sent, exports), "world", $"physical trade {k}");
                }
                foreach (var (id, book) in books)
                {
                    Check(book.Trade is { } trade &&
                        Balanced(trade.PurchasesUsd, book.Purchases.Sum(f => f.InvoiceUsd)) &&
                        Balanced(trade.SalesUsd, credits[id].Sum(x => x.Flow.InvoiceUsd - x.Flow.TransitUsd)) &&
                        Balanced(trade.TransitUsd, transit[id].Sum(x => x.Fee)), id, "energy invoices");
                    Check(Balanced(book.AtSea, book.Fuels[1].InTransit) &&
                        book.Purchases.Where(p => p.Mode == "LNG").Sum(p => p.Volume) <= book.LngImportCapacity + 1e-8 && book.LngSent <= book.LngExportCapacity + 1e-8 &&
                        (book.Lines ?? []).All(l => l.Used >= 0 && l.Used <= l.Capacity + 1e-8 &&
                            l.ConstructionMonths >= 0 && l.PendingCapacity >= 0 &&
                            (l.PendingCapacity == 0 || l.Capacity == 0 && l.ConstructionMonths > 0)) &&
                        book.Purchases.All(f => f.Volume > 0 && f.Volume <= f.Capacity + 1e-8 && f.InvoiceUsd > 0 &&
                            f.Supplier != id && f.TransitUsd >= 0 && f.TransitUsd < f.InvoiceUsd), id, "energy capacity");
                    Check(book.Terminal is not { } site || site.Capacity > 0 && site.FundedMonths >= 0 &&
                        site.FundedMonths < site.Duration && book.Regions.Any(g => g.Region == site.Region),
                        id, "gas terminal construction");
                    Check(book.Regions.All(g => g.Tie == null || g.Tie.CapacityMw >= 0 &&
                        g.Tie.BuildingMw >= 0 && g.Tie.FundedMonths >= 0 && g.Tie.FundedMonths < DomesticTie.Duration &&
                        book.Regions.Any(r => r.Region == g.Tie.Peer)), id, "domestic grid intertie");
                    Check(book.Fuels.Take(3).All(f => f.Deposit >= 0 && f.Capacity >= 0 &&
                        f.Production <= f.Capacity + 1e-8 && (f.Wells is not { } wells ||
                            wells.Capacity > 0 && wells.FundedMonths > 0 && wells.FundedMonths < wells.Duration)),
                        id, "extraction and development");
                    Check(book.Fuels.All(f => f.Closing >= 0 && Balanced(f.Opening + f.Production + f.Imports,
                        f.Used + f.Exports + f.Closing)) && Balanced(book.Generation + book.Imports + book.Storage.Sum(s => s.Discharge),
                        book.Used + book.Lost + book.Spill + book.Exports + book.Storage.Sum(s => s.Charge)), id, "energy stocks");
                }
            }
            var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
            domains?.Month(scenario, previous, world, presence);
            var population = openingPopulation + presence.Values.Sum();
            var births = (world.Security?.VitalBalances ?? []).Sum(item => item.TotalBirths);
            var ordinaryDeaths = (world.Security?.VitalBalances ?? []).Sum(item => item.TotalOrdinaryDeaths);
            var conflictDeaths = (world.Security?.CivilianCasualties ?? []).Sum(item => item.Deaths)
                + (world.Security?.ServiceDeathsByResidence?.Values.Sum() ?? 0);
            Check(presence.Keys.All(regionIds.Contains) &&
                population == openingPopulation + births - ordinaryDeaths - conflictDeaths, "world", "population balance");
            if (world.Security is { } security)
            {
                foreach (var service in security.Intelligence ?? [])
                {
                    var files = service.Assessments ?? [];
                    Check(files.Length <= IntelligenceCalendar.FileLimit && (service.Quality > 0 || files.IsEmpty) &&
                        files.DistinctBy(r => r.Subject).Count() == files.Length &&
                        files.All(r => r.Subject != service.CountryId && r.On <= world.Date && r.Confidence is > 0 and <= 100 &&
                            r.Personnel is not < 0 && r.Readiness is null or >= 0 and <= 100 &&
                            r.Stability is null or >= 0 and <= 100 && r.SharedBy != service.CountryId && r.SharedBy != r.Subject &&
                            !(r.SharedOn > world.Date) && r.Conflicting == (r.AlternatePersonnel != null ||
                                r.AlternateReadiness != null || r.AlternateStability != null)), service.CountryId, "intelligence assessments");
                }
                if (security.Stations is { } registry)
                {
                    Check(registry.Sites.DistinctBy(s => s.Id).Count() == registry.Sites.Length &&
                        registry.Sites.All(s => s.Id == StationCalendar.SiteId(s.Country, s.Region, s.Branch)), "world", "station identity");
                    Check(registry.Sites.All(s => s.Capacity > 0 && s.Permanent >= 0 && s.Permanent <= s.Capacity && s.Temporary >= 0 &&
                        s.Condition is >= 0 and <= 1 && s.History[^1].Date <= world.Date), "world", "station capacity");
                    Check(Balanced(security.Defense.Sum(f => f.Burden?.HostFeesUsd ?? 0), 0) &&
                        Balanced(security.Defense.Sum(f => f.Burden?.ReparationsUsd ?? 0), 0) &&
                        Balanced(security.Defense.Sum(f => f.Burden?.AidUsd ?? 0), 0), "world", "conflict payments");
                    Check(security.Disputes.All(d => d.Chronicle is not { } h || h.Days == h.Timeline.Sum(m => m.Days) &&
                        h.FrontDays == h.Timeline.Sum(m => m.FrontDays) && h.ServiceDeaths >= 0 && h.CivilDeaths >= 0 &&
                        (h.FirstContact != null) == (h.Days > 0)), "world", "conflict timeline");
                }
                mobilizationPeak = Math.Max(mobilizationPeak, security.Defense.Sum(f => f.MobilizedPersonnel));
                foreach (var force in security.Defense)
                {
                    Check(force.Readiness is >= 0 and <= 100 && force.ActivePersonnel is not < 0 && force.Reserves is not < 0 &&
                        force.MobilizedPersonnel == (force.ReserveCohorts ?? []).Sum(c => c.Personnel), force.CountryId, "defense accounts");
                    if (sea != null && force.Navy != null && force.Composition is { } units)
                    {
                        var naval = ArmyFormations.For(units).Where(g => g.Branch == MilitaryBranch.Navy).ToArray();
                        Check(naval.All(g => g.Home == g.RegionId && g.Movement == null && g.Mission == null &&
                            inlandStations.Contains((force.CountryId, g.Home)) || sea.Connected(g.Home) && sea.Connected(g.RegionId) &&
                            (g.Movement?.Purpose != MarchPurpose.Cruise ||
                                sea.Exits(g.Home).Any(s => s.Id == g.Movement.DestinationRegionId))),
                            force.CountryId, "naval geography");
                    }
                    if (force.Service is not { } service || force.Composition is not { } composition) continue;
                    Check(service.Weariness is >= 0 and <= 100 && service.RecoveryBurden is >= 0 and <= 100 &&
                        service.Regulars >= 0 && composition.Services.Sum(row => row.Plan.Personnel) == force.ActivePersonnel &&
                        composition.Services.Sum(row => row.Plan.Reserves) == force.Reserves &&
                        composition.UnassignedPersonnel + composition.Presence.Sum(row => row.Personnel) == force.ActivePersonnel,
                        force.CountryId, "service ledger");
                }
            }
            var migration = world.Migration;
            if (migration is not null)
            {
                var moves = migration.Flows.Sum(item => (long)item.Moved);
                Check(moves == migration.Regions.Sum(item => item.Arrivals) && moves == migration.Regions.Sum(item => item.Departures)
                    && migration.Regions.Sum(item => item.TotalArrivals) == migration.Regions.Sum(item => item.TotalDepartures),
                    "world", "migration");
            }

            var capacities = foodReport == null ? null : world.FoodMarket?.Flows
                .GroupBy(f => f.ToRegionId).ToDictionary(g => g.Key, g => g.Sum(f => f.Capacity));
            double foodDemand = 0, unmet = 0, unaffordable = 0, stock = 0, foodIn = 0, foodOut = 0, aidIn = 0, aidOut = 0;
            for (var index = 0; index < regions.Length; index++)
            {
                var source = regions[index];
                var before = previous.Regions[index];
                var region = world.Regions[index];
                var accounts = region.Accounts!;
                var id = region.Id;
                Check(source.Population + presence.GetValueOrDefault(id) > 0, id, "population");
                Check(region.Employment is >= 0 and <= 1.000000001 && region.PriceIndex > 0 && double.IsFinite(region.PriceIndex)
                    && region.Satisfaction is >= 0 and <= 100, id, $"employment={region.Employment}, price={region.PriceIndex}, satisfaction={region.Satisfaction}");
                Check(Balanced(accounts.Production.Gdp, accounts.Expenditure.Gdp)
                    && double.IsFinite(region.RealOutput) && region.RealOutput >= 0, id, "GDP");
                Check(accounts.IndustryInventory >= -1e-8 && accounts.ProductiveCapital >= 0 && accounts.HouseholdSavings >= 0,
                    id, "inventories, capital or household savings");
                Check(region.EnergyStock >= -1e-8 && accounts.EnergyHouseholdUse >= 0 && accounts.EnergyIndustrialUse >= 0
                    && Balanced(before.EnergyStock + source.EnergyProduction + region.EnergyImports,
                        region.EnergyExports + accounts.EnergyHouseholdUse + accounts.EnergyIndustrialUse + region.EnergyStock), id, "energy");
                if (!accounts.QuintileExpenses.IsDefault)
                    Check(accounts.QuintileExpenses.Length == 5 && accounts.QuintileExpenses.All(v => v >= -1e-8)
                        && Balanced(accounts.QuintileExpenses.Sum(), accounts.Expenditure.HouseholdConsumption),
                        id, "quintile purchases");
                if (before.Accounts is { } earlier && (earlier.PendingCapital != null || accounts.PendingCapital != null))
                {
                    var spending = accounts.Expenditure;
                    var delivered = (spending.PrivateInvestment - spending.PrivateInvestmentServices +
                        accounts.CapitalRenewal) / earlier.NextPrices.Industry
                        + spending.PrivateInvestmentServices / earlier.NextPrices.Services;
                    Check(Balanced(earlier.ProductiveCapital + (earlier.PendingCapital?.Total ?? 0) + delivered + accounts.DirectCapital,
                        accounts.ProductiveCapital + (accounts.PendingCapital?.Total ?? 0) + accounts.Depreciation +
                        accounts.ConflictCapitalLoss + accounts.DisasterCapitalLoss), id, "installed and pending capital");
                    Check(accounts.DirectCapital >= 0 && double.IsFinite(accounts.DirectInvestment) &&
                        accounts.DirectCapital * Math.Max(.001, accounts.NextPrices.Industry) <= accounts.DirectInvestment + 1e-8,
                        id, "direct capital cost");
                }
                if (accounts.Food is { } food)
                {
                    foodDemand += food.Demand;
                    unmet += food.UnmetDemand;
                    // Closing inventory was physically present but left unpurchased.
                    var pricedOut = Math.Min(food.UnmetDemand, Math.Max(0, food.ClosingStock + food.StorageLoss));
                    unaffordable += pricedOut;
                    foodReport?.WriteLine(FormattableString.Invariant(
                        $"{world.Date.AddMonths(-1):yyyy-MM},{id},{before.FoodStock:R},{food.Harvest:R},{food.Imports:R},{food.Exports:R},{food.AidReceived:R},{food.AidSent:R},{food.Consumed:R},{food.StorageLoss:R},{food.ClosingStock:R},{food.Demand:R},{food.UnmetDemand - pricedOut:R},{pricedOut:R},{capacities?.GetValueOrDefault(id) ?? 0:R},{food.UnitPrice:R}"));
                    stock += food.ClosingStock;
                    foodIn += food.Imports;
                    foodOut += food.Exports;
                    aidIn += food.AidReceived;
                    aidOut += food.AidSent;
                    // Goods that arrive this month can spoil if they exceed warehouse space.
                    var stored = before.FoodStock + food.Harvest + food.Imports + food.AidReceived
                        - food.Exports - food.AidSent - food.Consumed;
                    // Only opening stock can age. Aid consumed on arrival uses none of it.
                    var circulated = Math.Max(0, food.Consumed - food.AidReceived) + food.Exports + food.AidSent;
                    var lossFloor = 0d;
                    var lossLimit = FoodMarket.StorageLoss(before.FoodStock, food.Demand, circulated);
                    if (before.RuralLand is { Farm: var store } && world.Date.AddMonths(-1).Year > scenario.Start.Year)
                    {
                        // Only the closing pantry is published, after precautionary purchases.
                        // Bound the loss with both extremes of household protection at storage.
                        double Loss(double pantry) => FoodMarket.WarehouseLoss(before.FoodStock, food.Demand,
                            circulated, stored, store.Storage, store.StorageQuality, pantry);
                        lossFloor = Loss(food.Demand);
                        lossLimit = Loss(0);
                    }
                    Check(food.StorageLoss >= 0 && food.StorageLoss + 1e-8 >= lossFloor &&
                        food.StorageLoss <= Math.Min(stored, lossLimit) + 1e-8 &&
                        food.ImportedStock >= 0 && food.ImportedStock <= food.ClosingStock + 1e-8 &&
                        food.FarmIncome >= 0 && double.IsFinite(food.FarmIncome), id, "farm accounts");
                    Check(food.Cultivation is >= .10 and <= 1.50 && region.FoodStock >= -1e-8 && food.Consumed >= 0 && food.Consumed <= food.Demand + 1e-8 &&
                        Balanced(before.FoodStock + food.Harvest + food.Imports + food.AidReceived,
                            food.Exports + food.AidSent + food.Consumed + food.StorageLoss + region.FoodStock + (region.Hazard?.FoodLost ?? 0)), id, "food");
                }
                if (region.Community is { Resilience: { } local } community)
                    Check(local.Groundwater is >= 0 and <= 1 && local.Unrest is >= 0 and <= 1 &&
                        local.WaterInvestment >= 0 && local.WaterInvestment <= community.LocalBudget + 1e-8 &&
                        local.Construction is >= 0 and < 1 && local.ElectricityShare >= 0, id, "regional services");
                if (accounts.Tourism is { } tourism)
                    Check(tourism.BedNights >= 0 && tourism.BedNights <= tourism.AvailableBedNights, id, "bed capacity");
                if (region.PublicServices?.Healthcare is { } care)
                    Check(care.UnusedCapacity >= 0 && care.UnmetDemand >= 0, id, "healthcare");
                if (region.PublicServices?.Education is { } school)
                    Check(school.UnmetDemand >= 0 && school.Admitted <= school.Capacity.UsableUnits, id, "school intake");
            }

            if (foodWindow.Count == 12) foodWindow.Dequeue();
            foodWindow.Enqueue((foodDemand, unmet, unaffordable));
            if (world.FoodMarket is { } staples)
            {
                var shipped = staples.Flows.Sum(f => f.Delivered);
                static double FoodCargo(WorldState state, bool relief = false) => (state.CivilTransport?.Maritime?.Afloat ?? [])
                    .Where(b => b.Order.Traffic == "food" && b.Order.Relief == relief).Sum(b => b.Quantity);
                Check(Balanced(aidIn + FoodCargo(world, true), aidOut + FoodCargo(previous, true)), "world", "food donations");
                Check(Balanced(foodIn + FoodCargo(world), shipped + FoodCargo(previous)) && Balanced(foodOut, shipped) &&
                    staples.Flows.All(f => f.Delivered >= -1e-8 && f.Delivered <= f.Capacity + 1e-8),
                    "world", "food shipments");
            }
            var assignments = (previous.Security?.Administration ?? []).ToDictionary(r => r.RegionId, r => r.AccountingAuthority);
            var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Owner: assignments.GetValueOrDefault(r.Id, c.Id))))
                .ToDictionary(r => r.Id, r => r.Owner);
            var households = new Dictionary<string, (double Consumption, double Income, double Jobs)>();
            foreach (var region in world.Regions)
            {
                if (region.Accounts is not { } ledger) continue;
                var owner = owners[region.Id];
                geography?.Observe(region, owner, presence.GetValueOrDefault(region.Id), openingRates[region.Id]);
                var totals = households.GetValueOrDefault(owner);
                totals.Consumption += ledger.Expenditure.HouseholdConsumption / region.PriceIndex / openingRates[region.Id];
                totals.Income += ledger.HouseholdIncome / region.PriceIndex / openingRates[region.Id];
                totals.Jobs += ledger.EmployedPeople;
                households[owner] = totals;
            }
            geography?.Close(world.Power);
            var visitors = (world.Tourism?.Flows ?? []).Where(f => owners[f.FromRegionId] != owners[f.ToRegionId])
                .ToLookup(f => owners[f.ToRegionId]);
            var foodByOwner = scenario.Countries.SelectMany(c => c.Regions.Select(r => assignments.GetValueOrDefault(r.Id, c.Id)))
                .Zip(world.Regions, (owner, region) => (owner, region.Accounts?.Food))
                .ToLookup(item => item.owner, item => item.Food);
            var newDefaults = 0;
            foreach (var terminal in world.CivilTransport?.Terminals ?? [])
                Check(terminal.Handled.Food <= terminal.Available.Food + 1e-8 &&
                    terminal.Handled.Passengers <= terminal.Available.Passengers + 1e-8 &&
                    terminal.Handled.Energy <= terminal.Available.Energy + 1e-8, terminal.TerminalId, "terminal capacity");
            for (var index = 0; index < world.Countries.Length; index++)
            {
                var country = world.Countries[index];
                var prior = previous.Countries[index];
                foreach (var order in country.EconomyReport?.Suppliers ?? [])
                    if (order.InlandTransit is { } delivery)
                        Check(delivery.Via != order.Supplier && delivery.Via != country.Id && delivery.ValueUsd > 0 &&
                            delivery.ValueUsd <= order.DeliveredUsd + order.ExportDiscountUsd + 1e-8, country.Id, "inland transit");
                if (country.Development is { } d)
                {
                    if (d.Stocks is { } inputs)
                    {
                        var lastInputs = prior.Development?.Stocks;
                        Check(Balanced(inputs.OpeningUsd + inputs.ArrivedUsd + inputs.AdaptedUsd, inputs.UsedUsd + inputs.ClosingUsd) &&
                            Balanced(inputs.AdaptedUsd, lastInputs?.AdaptingUsd ?? 0) &&
                            inputs.AdaptingUsd >= 0 && inputs.AdaptingUsd <= (country.EconomyReport?.External.Other?.Inputs ?? 0) + 1e-8 &&
                            (lastInputs == null || Balanced(inputs.OpeningUsd, lastInputs.ClosingUsd)) &&
                            inputs.ClosingUsd >= 0 && inputs.StrategicUsd >= 0 && inputs.StrategicUsd <= inputs.ClosingUsd &&
                            inputs.Pressure is >= 0 and <= 1 && inputs.Reliability is >= 0 and <= 1, country.Id, "input stocks");
                        Check(Balanced((lastInputs?.InTransitUsd ?? 0) + inputs.DispatchedUsd, inputs.ArrivedUsd + inputs.InTransitUsd),
                            country.Id, "input shipments");
                    }
                    if (focus.TryGetValue(country.Id, out var record))
                    {
                        if (world.Date.Month == 2) drivers[country.Id] = new();
                        drivers[country.Id].Add(country);
                        if (record.Series.Count == 12) record.Series.Dequeue();
                        record.Series.Enqueue(d.Observation);
                        if (record.Households.Count == 12) record.Households.Dequeue();
                        record.Households.Enqueue(households.GetValueOrDefault(country.Id));
                        if (record.Trade.Count == 12) record.Trade.Dequeue();
                        var accounts = country.EconomyReport;
                        record.Trade.Enqueue((accounts?.External.ImportsUsd ?? 0, accounts?.External.ExportsUsd ?? 0,
                            world.Currencies[currencyIndexes[scenario.Countries[index].CurrencyId]].UnitsPerDollar,
                            world.Power?.Countries.GetValueOrDefault(country.Id)?.Generation ?? 0, accounts?.Inflation));
                        if (d.Ages.YearCohorts is { } cohorts && d.Ages.Bands is { } bands)
                            Check(cohorts.Length == 102 && cohorts.All(v => double.IsFinite(v) && v >= 0) &&
                                Balanced(cohorts.Sum() + bands[^1], d.Observation.Population), country.Id, "age cohorts");
                        if (country.Progress?.Course?.Changes is { } delta)
                            Check(Balanced(delta.Employment + delta.Productivity, delta.Output), country.Id, "output contributions");
                        if (record.Civil.Count == 12) record.Civil.Dequeue();
                        record.Civil.Enqueue((visitors[country.Id].Sum(f => f.OvernightTrips + f.DayTrips),
                            country.Society?.Civic?.Risk ?? 0, country.EconomyReport?.Labour.Mobility?.IncomingCommuters ?? 0,
                            country.EconomyReport?.Industries.FirstOrDefault(b => b.Name == "Agriculture")?.Workers ?? 0,
                            country.Society?.WaterStress ?? 0));
                        // Weight each month's gaps by regional demand, exactly as
                        // in the national observation. Track net imports and stocks separately.
                        double demand = 0, missing = 0, priceGap = 0, harvest = 0, imports = 0, closing = 0;
                        foreach (var entry in foodByOwner[country.Id])
                        {
                            if (entry is not { } food) continue;
                            demand += food.Demand;
                            missing += food.UnmetDemand;
                            priceGap += Math.Min(food.UnmetDemand, Math.Max(0, food.ClosingStock + food.StorageLoss));
                            harvest += food.Harvest;
                            imports += food.Imports - food.Exports;
                            closing += food.ClosingStock;
                        }
                        Check(Balanced(d.Observation.Shortfall, demand == 0 ? 0 : missing / demand), country.Id, "food gap");
                        if (record.Food.Count == 12) record.Food.Dequeue();
                        record.Food.Enqueue(demand == 0 ? default : (priceGap / demand, (missing - priceGap) / demand,
                            harvest / demand, imports / demand, closing / demand));
                    }
                    Check(d.Ages.Children + d.Ages.WorkingAge + d.Ages.Seniors == d.Observation.Population
                        && d.Observation.Published == world.Date && d.InputCoverage is >= 0 and <= 1
                        && d.Trend > 0 && double.IsFinite(d.Trend), country.Id, "development accounts");
                }
                if (country.Society is { } society)
                {
                    Check(society.Published == world.Date && Balanced(society.Strata.Sum(s => s.Share), 1)
                        && society.Strata.All(s => s.Opportunity is >= 0 and <= 1 && s.Approval is >= 0 and <= 100)
                        && society.Administration is >= 0 and <= 100 && society.LocalBudget >= 0
                        && society.WaterStress is >= 0 and <= 1 && society.Resources is >= 0 and <= 1
                        && society.Relations.All(m => m.Partner != country.Id && m.Trust is >= 0 and <= 100)
                        && (society.Talks == null || society.Talks.Updated <= world.Date), country.Id, "society and cooperation");
                    if (society.Office is { } office)
                    {
                        Check(office.Reliability is >= 0 and <= 100 && office.Reneged >= 0 && office.Honoured >= 0 &&
                            office.Agenda.Where(f => f.Active).GroupBy(f => (f.Topic, f.Partner)).All(g => g.Count() == 1) &&
                            office.Agenda.All(f => f.Partner != country.Id && f.Opened <= f.Updated && f.Updated <= world.Date &&
                                !(f.Review?.ObservedOn > f.Opened || f.Terms?.PreviousOffer?.On > f.Updated) &&
                                (!f.Confidential || f.EventId.Length == 0) && (!f.Active || f.Terms != null) &&
                                (f.Terms is not { } t || t.Reference > 0 && double.IsFinite(t.Reference) && t.Duration > 0 &&
                                    !(t.SignedOn > world.Date || t.SettledOn > world.Date || t.DisclosedOn > world.Date ||
                                        t.ReviewedOn > world.Date) && t.Due >= 0 && t.Received >= 0 && t.Received <= t.Due + 1e-8 &&
                                    t.Months >= t.Excused && t.Excused is >= 0 and <= 3)), country.Id, "agreement performance");
                        Check(society.Relations.Length <= DiplomaticHistory.Partners &&
                            society.Relations.All(m => m.LastContact <= world.Date && (m.Experiences is not { } list ||
                                list.Length <= DiplomaticHistory.Episodes && list.All(e =>
                                    e.On <= world.Date && e.HalfLife > 0 && double.IsFinite(e.Points)))),
                            country.Id, "diplomatic memory");
                    }
                }
                if (country.Politics is { } politics)
                {
                    var parties = politics.Parties;
                    Check(politics.AsOf == world.Date && parties.DistinctBy(p => p.Id).Count() == parties.Length &&
                        Balanced(parties.Sum(p => p.Support), 100) && Balanced(parties.Sum(p => p.Poll), 100)
                        && Balanced(parties.Sum(p => p.Official), parties.Any(p => p.Admitted) ? 100 : 0)
                        && politics.Regions.All(r => r.Support.Length == parties.Length && Balanced(r.Support.Sum(), 100)
                            && r.Eligible >= 0 && r.Turnout is >= 0 and <= 100)
                        && Balanced(politics.Groups.Sum(g => g.Share), 100), country.Id, "political representation");
                    Check(Balanced(politics.Power.Blocs.Sum(b => b.Influence), 100)
                        && politics.Power.Stability is >= 0 and <= 100 && politics.Power.Declared >= politics.Power.Approval
                        && politics.Bills.All(b => b.Yes <= b.Total && b.Implementation is >= 0 and <= 1)
                        && (politics.Senate is null || politics.Senate.Values.Sum() == politics.System.UpperSeats)
                        && (country.Assembly?.Ballots?.All(b => b.Turnout <= b.Eligible && b.Votes.Values.Sum() == b.Turnout) ?? true),
                        country.Id, "political institutions");
                    if (politics.PartiesDetail is { } partyState)
                    {
                        Check(partyState.Samples.Count is >= 1 and <= 60 && partyState.Samples[^1].Date == politics.AsOf &&
                            partyState.Relations.Count == parties.Length * (parties.Length - 1) / 2 &&
                            partyState.Relations.All(t => t.Trust is >= 0 and <= 100) &&
                            partyState.Policies.Values.All(x => x is >= -1 and <= 1) &&
                            partyState.Flows.All(f => f.Points > 0 && f.From != f.To) &&
                            politics.Groups.All(g => g.Participation is >= 0 and <= 100 && g.Undecided is >= 0 and <= 100) &&
                            parties.All(p => p.Organization is { Members: >= 0, Cash: >= 0, Debt: >= 0 } a &&
                                a.Activists >= 0 && a.Activists <= a.Members && Balanced(a.Wings.Sum(w => w.Share), 100) &&
                                Balanced(partyState.Samples[^1].Support.GetValueOrDefault(p.Id), p.Support)) &&
                            politics.Bills.All(b => b.Division is not { Count: > 0 } || b.Yes == b.Division.Values.Sum()),
                            country.Id, "party organizations and surveys");
                    }
                }
                if (country.EconomyReport is { } report)
                {
                    if (country.Society?.Civic is { } civic)
                        Check(civic.ReputationLoss >= civic.Risk && civic.ReputationLoss <= 1 &&
                            civic.Relations.All(t => t.Partner != country.Id && t.Border is >= 0 and <= 1 &&
                                t.Contact is >= 0 and <= 1 && t.Commerce is >= 0 and <= 1) &&
                            civic.VentureCapital >= 0 && civic.VentureCapital <= report.Industries.Sum(b => b.Investment) + 1e-8 &&
                            report.DigitalExportsUsd + report.RoyaltiesUsd <= report.External.ExportsUsd + 1e-8,
                            country.Id, "civil economy");
                    var fiscal = report.Treasury;
                    Check(report.Funding is
                    {
                        Stress: >= 0 and <= 1, PartnerStress: >= 0 and <= 1,
                        Vulnerability: >= 0 and <= 1, TransferShare: >= 0 and <= .17
                    }, country.Id, "funding cycle");
                    // Revalue the opening principal before taking the ratio, just as
                    // the treasury does. Adding 1 after division loses a ULP on large
                    // foreign liabilities. Retirements can only lower this upper bound.
                    var openingBonds = prior.EconomyReport?.Treasury;
                    var principal = openingBonds == null ? 0 :
                        openingBonds.ShortBonds + openingBonds.MediumBonds + openingBonds.LongBonds;
                    var revalued = principal + Math.Max(0, country.ForeignPrincipal?.Revaluation ?? 0);
                    // Shares of debt can change outside the monthly close.
                    // Validate the amount against the opening reconciled cohorts.
                    var schedule = BondMaturities.Reconcile(prior.Maturities, openingBonds);
                    var due = (schedule?.ShortTerm[0] ?? 0) *
                        (principal > 0 ? revalued / principal : 0);
                    Check(fiscal.Refinanced >= -1e-8, country.Id, "negative refinancing");
                    if (!(fiscal.ForcedExtension >= 0 && fiscal.ForcedExtension <= due + 1e-8))
                        Check(false, country.Id, $"extension {fiscal.ForcedExtension:R} exceeds due {due:R}, debt {prior.Debt:R} short {openingBonds?.ShortBonds:R} slots {prior.Maturities?.ShortTerm.Sum():R} prior {prior.Id} report {report.Month}");
                    if (country.Maturities is { } bonds)
                    {
                        CheckTerm(bonds.ShortTerm, fiscal.ShortBonds, "short");
                        CheckTerm(bonds.MediumTerm, fiscal.MediumBonds, "medium");
                        CheckTerm(bonds.LongTerm, fiscal.LongBonds, "long");

                        void CheckTerm(IEnumerable<double> slots, double balance, string term)
                        {
                            var total = slots.Sum();
                            if (!Balanced(total, balance) || !slots.All(x => x >= 0))
                                Check(false, country.Id, $"{term} bonds {total:R}, treasury {balance:R}, smallest payment {slots.Min():R}");
                        }
                    }
                    countryMonths++;
                    if (fiscal.Rating == "D")
                    {
                        if (prior.EconomyReport?.Treasury.Rating != "D") newDefaults++;
                        // A return to D within a year belongs to the same restructuring.
                        if (!lastDefault.TryGetValue(country.Id, out var seen) || months - seen > 12)
                            defaultEpisodes++;
                        lastDefault[country.Id] = months;
                        distress.Add(country.Id);
                    }
                    if (country.Progress?.Review is { } review)
                    {
                        Check(Balanced(review.Industries.Sum(s => s.Inflow), report.External.InvestmentInUsd) &&
                            review.Industries.All(s => s.Inflow >= 0 && s.RelocatedIn >= 0 && s.RelocatedIn <= s.Inflow &&
                                s.RelocatedOut >= 0 && double.IsFinite(s.Efficiency)), country.Id, "sector investment");
                        if (review.Affairs is { } affairs)
                        {
                            Check(affairs.History is { Length: > 0 and <= 12 } &&
                                affairs.History.All(p => p.On <= world.Date && p.Score is >= 0 and <= 100 &&
                                    Math.Abs(p.Score - p.Factors.Sum(f => f.Points)) < .0001), country.Id, "crisis score");
                            Check(affairs.Claims.All(p => p.RemainingMonths > 0 && p.NextPrincipal >= 0 &&
                                p.NextPrincipal <= p.Outstanding && p.Creditor != country.Id), country.Id, "external claims");
                            Check(affairs.Production.Contracts.All(p => p.Until > world.Date &&
                                p.Reliability is >= 0 and <= 1 && p.Supplier != country.Id), country.Id, "input contracts");
                        }
                        Check(review.Annual == null || review.Annual.Months == 12 && review.Annual.Year < world.Date.Year,
                            country.Id, "annual publication");
                    }
                    Check(report.Suppliers.All(contract => contract.DeliveredUsd >= 0 &&
                        contract.DeliveredUsd <= contract.OrderedUsd + 1e-8), country.Id, "industrial orders");
                    if (report.Customs is { } customs)
                    {
                        var collected = fiscal.Receipts.Customs / previous.Currencies[currencyIndexes[scenario.Countries[index].CurrencyId]].UnitsPerDollar;
                        var assessed = customs.IndustrialDutyUsd + customs.EnergyDutyUsd + customs.FoodDutyUsd + customs.OtherDutyUsd;
                        Check(double.IsFinite(customs.OtherDutyUsd) && customs.OtherDutyUsd >= 0 && collected >= 0 && collected <= assessed + .000001 &&
                            Balanced(customs.IndustrialDutyUsd, report.Suppliers.Sum(s => s.DeliveredUsd * s.Tariff)) &&
                            report.Suppliers.All(s => s.Tariff is >= 0 and <= 1 && s.RedirectedUsd >= 0 &&
                                s.RedirectedUsd <= s.DeliveredUsd + 1e-8 && s.Duties?.Average == s.Tariff) &&
                            customs.Disputes.All(d => d.Updated <= world.Date && d.Initiator != d.Respondent &&
                                d.Surcharge is >= 0 and <= .5 && d.CounterDuty is >= 0 and <= .5), country.Id, "customs accounts");
                    }
                    var bankLoans = report.Finance;
                    var payments = report.External;
                    Check(report.Month.AddMonths(1) == world.Date && report.History.Length <= 13 &&
                        report.History.All(p => p.Month < world.Date), country.Id, "economic publication date");
                    Check(Balanced(fiscal.ShortBonds + fiscal.MediumBonds + fiscal.LongBonds, country.Debt) &&
                        fiscal.FundBalance <= country.Debt + 1e-6, country.Id, "sovereign maturities");
                    if (report.Crisis is { } crisis)
                    {
                        Check(crisis.BankingStress is >= 0 and <= 1 && crisis.CurrencyStress is >= 0 and <= 1 &&
                            crisis.ParallelPremium >= 0 && double.IsFinite(crisis.ParallelRate) && crisis.ParallelRate > 0 &&
                            crisis.Hyperinflation == (crisis.MonthlyInflation >= .5) &&
                            Balanced(crisis.DebtRelief, country.Budget?.DebtRelief ?? 0) &&
                            Balanced(crisis.Rescheduled, fiscal.Restructured), country.Id, "financial crisis settlement");
                    }
                    Check(Balanced(bankLoans.BusinessLoans + bankLoans.Mortgages + bankLoans.ConsumerLoans,
                        country.Banking?.Balance.Loans ?? 0), country.Id, "loan portfolios");
                    if (payments.Other is { Orders: { } order } residual)
                        Check(order.RequestedUsd >= order.FundedUsd && order.FundedUsd >= order.ApprovedUsd &&
                            order.ApprovedUsd + 1e-8 * Math.Max(1, order.ApprovedUsd) >= order.MatchedUsd &&
                            order.MatchedUsd + 1e-8 * Math.Max(1, order.MatchedUsd) >= residual.Purchases &&
                            residual.Purchases >= 0, country.Id, "residual orders");
                    if (report.Links is { } links)
                    {
                        var fx = links.Fx;
                        Check(Balanced(fx.Weights.Sum(w => w.Invoices), 1) &&
                            Balanced(fx.Weights.Sum(w => w.Reserves), 1), country.Id, "currency weights");
                        Check(Balanced(fx.ReceiptsUsd + payments.InterventionUsd, fx.PaymentsUsd) &&
                            Balanced(fx.LiquidUsd + fx.FrozenUsd + fx.PledgedUsd, payments.ReservesUsd) &&
                            Balanced(fx.OpeningUsd - payments.InterventionUsd, payments.ReservesUsd) &&
                            fx.LiquidUsd >= 0 && fx.PledgedUsd >= 0, country.Id, "foreign currency ledger");
                        Check(links.Producers.All(p => p.Inputs >= 0 && p.Installed >= p.Operable &&
                            p.Used <= p.Operable && p.Cash >= 0 && p.Backlog >= 0 &&
                            Balanced(p.Delivered + p.Backlog, p.Orders)) &&
                            Balanced(links.Producers.Sum(p => p.Payable), links.Producers.Sum(p => p.Receivable)),
                            country.Id, "intermediate deliveries and bills");
                        Check(Balanced(links.Banks.Sum(b => b.InterbankAssets), links.Banks.Sum(b => b.InterbankDebt)) &&
                            Balanced(links.Banks.Sum(b => b.Business + b.Consumer + b.Mortgages),
                                country.Banking?.Balance.Loans ?? 0), country.Id, "bank groups");
                        Check(links.Baskets.Length == 5 && links.Baskets.All(b => b.PriceIndex > 0 &&
                            double.IsFinite(b.RealIncome) && Balanced(b.Essential + b.Regular + b.Luxury, 1)) &&
                            Balanced(links.Baskets.Sum(b => b.Deposits + b.Securities), report.Households.Groups.Sum(g => g.Savings)),
                            country.Id, "household portfolios");
                        Check(links.Series[^1].Month == report.Month && (links.Growth.IsEmpty ||
                            Balanced(links.Growth.Sum(g => g.Points), links.Series[^1].Output / links.Series[^2].Output - 1)),
                            country.Id, "monthly growth accounting");
                    }
                    if (payments.TradeCredit is { } credit)
                        Check(credit.DrawUsd >= 0 && credit.RepaidUsd >= 0 && credit.OutstandingUsd >= 0 &&
                            Balanced((prior.EconomyReport?.External.TradeCredit?.OutstandingUsd ?? 0) +
                                credit.DrawUsd, credit.OutstandingUsd + credit.RepaidUsd), country.Id, "trade credit");
                    if (country.Progress?.Review?.Network is { } network)
                    {
                        var mix = network.Mix;
                        Check(Balanced(1, mix.Farm + mix.Industry + mix.Resources + mix.Technology + mix.Services + mix.Finance) &&
                            network.Sectors.Length == report.Industries.Length && network.Sectors.All(row =>
                                row.Utilization is >= 0 and <= 1 && row.InputCoverage is >= 0 and <= 1 &&
                                row.Cash >= 0 && row.CashUsed >= 0 && row.CashSaved >= 0 &&
                                double.IsFinite(row.Potential)), country.Id, "production network");
                    }
                    Check(payments.DrawingRightsUsd >= 0 && payments.DrawingRightsUsd <= payments.ReservesUsd + 1e-8,
                        country.Id, "drawing rights included in official reserves");
                    Check(payments.ReservesUsd >= 0 && Balanced(payments.CurrentUsd + payments.InvestmentInUsd +
                        payments.PortfolioUsd + payments.InterventionUsd + (country.Progress?.Finance.NetBorrowingUsd ?? 0), payments.InvestmentOutUsd), country.Id, "balance of payments");
                    Check(report.Households.Gini is >= 0 and <= 1 && report.Households.Groups.All(group =>
                        group.Savings >= 0 && group.Debt >= 0 && group.Income >= 0) && report.Housing.Vacancy is >= 0 and <= 1,
                        country.Id, "distribution and housing");
                    if (report.History.Length > 1 && report.History[^2].Real > 0)
                        Check(Balanced(report.Contributions.Sum(row => row.Points), 100 * (report.History[^1].Real /
                            report.History[^2].Real - 1)), country.Id, "growth contributions");
                }
                Check(country.GovernmentSupport is >= 0 and <= 100, country.Id, "government support");
                if (country.Banking is { Balance: var bank })
                    Check(Balanced(bank.Assets, bank.LiabilitiesAndEquity), country.Id, "bank balance");
                if (country.Budget is { } budget && prior.Institutions?.HasState != false)
                {
                    // Development aid is signed. Regional and in-kind grants never enter national cash.
                    // Yesterday's cash and debt already reflect any transfer of sovereignty.
                    // The statement below starts before the transfer and reconciles it separately.
                    var period = country.PublicAccounts?.Months.LastOrDefault();
                    if (period?.Last != world.Date.AddDays(-1)) period = null;
                    var sources = (prior.Budget?.Cash ?? 0) + budget.Revenue + budget.CustomsSettlement + budget.CompactGrants +
                        budget.CompactProjects + budget.DevelopmentAid + budget.EuropeanGrants + budget.NewBorrowing +
                        budget.PaymentArrears;
                    var uses = budget.PublicConsumption + budget.PublicInvestment + budget.CompactContribution + budget.ExternalGrantsPaid +
                        budget.EuropeanContribution + budget.Transfers + budget.Interest + budget.BankEquityPurchase + budget.PrincipalRepaid +
                        budget.ForeignFundPurchase + budget.Cash + (prior.Budget?.PaymentArrears ?? 0);
                    Check(budget.ForeignFundUsd >= 0 && budget.StabilizationFund >= 0 && budget.StabilizationFund <= budget.Cash, country.Id, "stabilization fund");
                    Check(Balanced(sources, uses), country.Id, "treasury cash");
                    Check(Balanced(prior.Debt + budget.NewBorrowing + (country.ForeignPrincipal?.Revaluation ?? 0),
                        country.Debt + budget.PrincipalRepaid + budget.DebtRelief),
                        country.Id, "treasury debt");
                    if (period != null)
                    {
                        Check(period.MatchesBalance(budget.Balance) && Balanced(period.Cash, budget.Cash) &&
                            Balanced(period.Debt, country.Debt) && Reconciles(period), country.Id, "monthly statement");
                        if (country.PublicAccounts!.Archive.LastOrDefault()?.Accounts is { } year && year.Last == period.Last)
                            Check(Reconciles(year), country.Id, "annual statement");
                    }
                }
            }

            var reports = world.Countries.Select(c => c.EconomyReport).OfType<EconomicReport>().ToArray();
            var deliveredUsd = reports.Sum(r => r.Suppliers.Sum(s => s.DeliveredUsd));
            if (tradeWindow.Count == 12) tradeWindow.Dequeue();
            var stress = reports.Sum(r => r.History[^1].Real * (r.Funding?.Stress ?? 0)) /
                Math.Max(1, reports.Sum(r => r.History[^1].Real));
            tradeWindow.Enqueue((reports.Sum(r => r.Suppliers.Sum(s => s.OrderedUsd)), deliveredUsd, newDefaults,
                reports.Count(r => r.Treasury.ForcedExtension > 0), stress));
            if (scenario.GlobalCalibration)
            {
                double imports = 0, exports = 0;
                for (var i = 0; i < regions.Length; i++)
                {
                    var quote = previous.Currencies[regionCurrencies[i]].UnitsPerDollar;
                    imports += world.Regions[i].Accounts!.IndustrialImports / quote;
                    exports += world.Regions[i].Accounts!.IndustrialExports / quote;
                }
                Check(Balanced(deliveredUsd, imports) && Balanced(deliveredUsd, exports), "world", "industrial invoices");
                Check(Balanced(reports.Sum(r => r.External.ExportsUsd), reports.Sum(r => r.External.ImportsUsd)), "world", "external trade");
                Check(Balanced(reports.Sum(r => r.Finance.InterbankAssetsUsd), reports.Sum(r => r.Finance.InterbankFundingUsd)), "world", "interbank exposures");
                var movements = world.Countries.Select(c => c.Progress?.Mobility).OfType<MigrationProfile>().ToArray();
                var zero = new Movement(0, 0, 0, 0, 0);
                Check(movements.Aggregate(zero, (total, x) => total + x.Arrivals) ==
                    movements.Aggregate(zero, (total, x) => total + x.Departures), "world", "migration composition");
                var projects = world.Countries.SelectMany(c => c.Progress?.Review?.Industries ?? []).ToArray();
                Check(Balanced(projects.Sum(s => s.RelocatedIn), projects.Sum(s => s.RelocatedOut)),
                    "world", "relocated capacity");
                Check(Balanced(reports.Sum(r => r.External.InvestmentInUsd), reports.Sum(r => r.External.InvestmentOutUsd)),
                    "world", "foreign investment");
                Check(world.Currencies.All(c => c.UnitsPerDollar > 0 && double.IsFinite(c.UnitsPerDollar)), "world", "exchange rates");
                Check(world.Commodities is { } market && market.Markets.All(m => m.Price > 0 && m.Stock >= -1e-6), "world", "commodities");
            }
            double realOutput = 0;
            var offset = 0;
            foreach (var country in scenario.Countries)
            {
                double grid = 0;
                foreach (var _ in country.Regions)
                {
                    var current = world.Regions[offset];
                    grid += current.Accounts!.DomesticEnergyNet;
                    realOutput += current.RealOutput / regionRates[offset++];
                }
                Check(Balanced(grid, 0), country.Id, "domestic energy transfers");
            }
            Check(Balanced(world.Regions.Sum(r => r.EnergyImports - Math.Max(0, r.Accounts!.DomesticEnergyNet)),
                world.EnergyFlows.Sum()), "world", "energy imports and routes");
            Check(Balanced(world.Regions.Sum(r => r.EnergyExports - Math.Max(0, -r.Accounts!.DomesticEnergyNet)),
                world.EnergyFlows.Sum()), "world", "energy exports and routes");
            if (scenario.GlobalCalibration)
                Check(Balanced(realOutput, world.Countries.Sum(c => c.Development?.Observation.RealOutputUsd ?? 0)),
                    "world", "regional and published real output");
            if (outputWindow.Count == 24) outputWindow.Dequeue();
            outputWindow.Enqueue(realOutput);
            Check(ReferenceEquals(world, engine.RestoreStapleStocks(world)), "world", "stock changed on restore");
            foreach (var force in world.Security?.Defense ?? [])
                if (force.Stores is { } stores)
                    Check(stores.Closing >= 0 && stores.Availability is >= 0 and <= 1 &&
                        Balanced(stores.Opening + stores.Produced, stores.Used + stores.Closing) &&
                        stores.AdministrationSpending <= (force.LastMonthlySpending ?? 0) + 1e-6,
                        force.CountryId, "campaign stores and administration");
            var sampleDue = months == 1 || world.Date.Month == 1 || world.Date.Month == cutoff.Month && world.Date.Year == cutoff.Year;
            var annualFoodGap = sampleDue && foodWindow.Count == 12 && foodWindow.Sum(f => f.Demand) > 0
                ? foodWindow.Sum(f => f.Unmet) / foodWindow.Sum(f => f.Demand) : (double?)null;
            var medianDebt = sampleDue && reports.Length > 0
                ? reports.Select(r => r.Treasury.DebtRatio).Order().Skip((reports.Length - 1) / 2)
                    .Take(2 - reports.Length % 2).Average() : (double?)null;
            if (days > 3650 && world.Date.Month == 1)
                Console.Error.WriteLine(FormattableString.Invariant(
                    $"Closed {world.Date.Year - 1}, {failures} violations. Population {population}, median debt {medianDebt:P2}, unmet food {annualFoodGap:P2}."));
            if (sampleDue)
                samples.Add(new
                {
                    world.Date,
                    strategy = new
                    {
                        countries = world.Countries.Count(c => c.Progress?.Review?.Affairs != null),
                        movements = world.Regions.Count(r => r.District?.Movement != null),
                        contested = world.Regions.Count(r => r.District?.Movement?.ControlLoss > .25),
                        proxy = world.Security?.Disputes.Count(d => d.PeaceOn == null && d.Politics?.Backing != null),
                        ultimatums = world.Security?.Disputes.Count(d => d.Politics?.Demand?.Status == "Pending"),
                        accessions = world.Security?.Memberships?.Count(m => !m.Historical && m.Status == MembershipStatus.Member),
                        contracts = world.Countries.Sum(c => c.Progress?.Review?.Affairs?.Production.Contracts.Length ?? 0),
                        restructuring = world.Countries.Count(c => c.Progress?.Review?.Affairs?.Production.Reorganization > .05)
                    },
                    withoutTerritory = focus.Keys.Where(id => !owners.ContainsValue(id) &&
                        !world.Countries.Any(c => c.Id == id && c.Development != null)).ToArray(),
                    domains = world.Date.Month == 1 ? domains?.CloseYear(world) : null,
                    conflicts = world.Date.Month == 1 ? warAudit?.CloseYear() : null,
                    population,
                    energyTrade = world.Power?.Countries.Values is { } powerBooks ? new
                    {
                        millionUsd = powerBooks.Sum(b => b.Trade?.PurchasesUsd ?? 0),
                        transitUsd = powerBooks.Sum(b => b.TransitRevenue),
                        exportsTwh = Enumerable.Range(0, 5).Select(k => powerBooks.Sum(b => k == 4 ? b.Exports : b.Fuels[k].Exports)),
                        unservedTwh = powerBooks.Sum(b => b.Unserved),
                        gasShortfallTwh = powerBooks.Sum(b => b.Fuels[1].Demand - b.Fuels[1].Used)
                    } : null,
                    realOutputRatio = openingOutput > 0 ? realOutput / openingOutput : (double?)null,
                    annualRealOutputRatio = outputWindow.Count >= 12 && openingOutput > 0
                        ? outputWindow.TakeLast(12).Average() / openingOutput : (double?)null,
                    annualRealGrowth = outputWindow.Count == 24 && outputWindow.Take(12).Sum() > 0
                        ? outputWindow.TakeLast(12).Sum() / outputWindow.Take(12).Sum() - 1 : (double?)null,
                    society = new
                    {
                        reporting = world.Countries.Count(c => c.Society != null),
                        standard = world.Countries.Average(c => c.Society?.LivingStandard),
                        confidence = world.Countries.Average(c => c.Society?.BusinessConfidence),
                        waterStress = world.Countries.Average(c => c.Society?.WaterStress),
                        urban = world.Countries.Sum(c => (c.Society?.Urban ?? 0) * (c.Development?.Observation.Population ?? 0)) / Math.Max(1, population),
                        independent = world.Constitution?.States.Select(s => s.Id),
                        successors = world.Constitution?.States.Select(s => new { s.Id, s.Parent, s.Since }),
                        federations = world.Constitution?.Federations.Select(f => f.Id),
                        constitutionalProcesses = world.Constitution?.Processes.Select(p => new
                        {
                            p.Id,
                            p.Stage,
                            support = p.Mandates.Min(m => m.Support),
                            consent = p.Mandates.All(m => m.Consent)
                        }),
                        forums = world.Forums?.Length,
                        agreements = world.Countries.Sum(c => c.Society?.Office?.Agenda.Count(f =>
                            !f.Confidential && f.Stage == "In force") ?? (c.Society?.Talks?.Stage == "In force" ? 1 : 0))
                    },
                    politics = new
                    {
                        countries = world.Countries.Count(c => c.Politics != null),
                        parties = world.Countries.Sum(c => c.Politics?.Parties.Length ?? 0),
                        crises = world.Countries.Count(c => c.Politics?.Power.CrisisMonths > 0),
                        turnout = world.Countries.Average(c => c.Politics?.Turnout),
                        stability = world.Countries.Average(c => c.Politics?.Power.Stability),
                        reforms = world.Countries.Count(c => c.Politics?.Bills.Any(b => b.Status == "In force") == true),
                        regimes = world.Countries.Where(c => c.Politics != null).GroupBy(c => c.Institutions?.Government?.Level ?? c.Politics!.Power.Regime)
                            .ToDictionary(g => g.Key, g => g.Count())
                    },
                    milestones = world.Countries.Sum(c => c.Development?.Milestones.Length ?? 0),
                    totalBirths = births,
                    totalOrdinaryDeaths = ordinaryDeaths,
                    totalConflictDeaths = conflictDeaths,
                    focus = world.Countries.Where(c => focus.ContainsKey(c.Id) && c.Development != null).Select(c =>
                    {
                        var openingCountry = focus[c.Id];
                        var year = openingCountry.Series;
                        var force = world.Security?.Defense.FirstOrDefault(f => f.CountryId == c.Id);
                        return new
                        {
                            c.Id,
                            referenceArea = geography?.Read(c.Id, openingCountry.Real),
                            peers = EconomicPeers.Group(c.Id),
                            drivers = drivers[c.Id].Summary(c),
                            technologyTransfer = c.Progress?.Review?.Industries.Sum(s => s.Transfer),
                            skilledBalance = c.Progress?.Review?.Period.SkilledBalance,
                            lifeExpectancy = c.Progress?.LifeExpectancy,
                            liquidityStress = c.EconomyReport?.Funding?.Stress,
                            annualRealConsumption = openingCountry.Households.Sum(t => t.Consumption),
                            annualRealHouseholdIncome = openingCountry.Households.Sum(t => t.Income),
                            annualEmployment = openingCountry.Households.Average(t => t.Jobs),
                            annualPrices = year.Average(t => t.PriceIndex),
                            annualImportsUsd = openingCountry.Trade.Sum(t => t.Imports),
                            annualExportsUsd = openingCountry.Trade.Sum(t => t.Exports),
                            annualGenerationTwh = openingCountry.Trade.Sum(t => t.Generation),
                            annualInflation = openingCountry.Trade.All(t => t.Inflation.HasValue) ? openingCountry.Trade.Average(t => t.Inflation) : null,
                            annualQuote = openingCountry.Trade.Average(t => t.Rate),
                            currency = scenario.Countries.First(def => def.Id == c.Id).CurrencyId,
                            euroSince = world.Europe?.Countries.GetValueOrDefault(c.Id)?.EuroSince,
                            convergenceMonths = world.Europe?.Countries.GetValueOrDefault(c.Id)?.ConvergenceMonths,
                            closingReservesUsd = c.EconomyReport?.External.ReservesUsd,
                            openingPopulation = openingCountry.Population,
                            openingStatisticalPopulation = openingCountry.Statistical,
                            statisticalPopulation = year.Last().Population - scenario.Countries.First(def => def.Id == c.Id).Regions
                                .Where(r => PopulationScope.Separate(c.Id, r.Id)).Sum(r => r.Population + presence.GetValueOrDefault(r.Id)),
                            internationalVisits = openingCountry.Civil.Sum(t => t.Visitors),
                            incomingCommuters = openingCountry.Civil.Average(t => t.Commuters),
                            disruption = openingCountry.Civil.Average(t => t.Risk),
                            farmWorkers = openingCountry.Civil.Average(t => t.Farms),
                            waterStress = openingCountry.Civil.Average(t => t.Water),
                            year.Last().Population,
                            births = year.Sum(r => r.Births),
                            deaths = year.Sum(r => r.Deaths),
                            netMigration = year.Sum(r => r.NetMigration),
                            realRatio = year.Average(r => r.RealOutputUsd) / Math.Max(1e-8, openingCountry.Real),
                            employment = year.Average(r => r.Employment),
                            support = year.Average(r => r.Support),
                            energyCoverage = year.Average(r => r.EnergyCoverage),
                            regime = c.Institutions?.Government?.Level ?? c.Politics?.Power.Regime,
                            stability = c.Politics?.Power.Stability,
                            yearEndGridShortfall = world.Power?.Countries.GetValueOrDefault(c.Id) is { Demand: > 0 } grid
                                ? grid.Unserved / grid.Demand : (double?)null,
                            foodGap = year.Average(r => r.Shortfall),
                            foodUnaffordable = openingCountry.Food.Average(f => f.Affordability),
                            foodUnavailable = openingCountry.Food.Average(f => f.Supply),
                            foodHarvestShare = openingCountry.Food.Average(f => f.Harvest),
                            foodNetImportShare = openingCountry.Food.Average(f => f.Imports),
                            foodStockMonths = openingCountry.Food.Last().Stock,
                            c.EconomyReport?.Treasury.DebtRatio,
                            c.EconomyReport?.Inflation,
                            c.Budget?.PaymentArrears,
                            force?.ActivePersonnel,
                            force?.MobilizedPersonnel,
                            trauma = force?.Burden?.Trauma,
                            activeSites = world.Security?.Stations?.Sites.Count(s => s.Country == c.Id && s.Permanent > 0),
                            serviceDeaths = world.Security?.ServiceLosses?.Where(x => x.CountryId == c.Id).Sum(x => x.Deaths ?? 0),
                            civilianDeaths = world.Security?.CivilianCasualties?.Where(x => openingCountry.Regions.Contains(x.RegionId)).Sum(x => x.Deaths),
                            refugeesAbroad = world.Migration?.Refugees?.Where(g => openingCountry.Regions.Contains(g.Origin)).Sum(g => (long)g.Away)
                        };
                    }).ToArray(),
                    resolvedWithoutContact = world.Security?.Disputes.Count(d => d.Chronicle is { Days: 0 } && d.PeaceOn != null),
                    activeFrontDays,
                    stalemateDays,
                    mandates,
                    confirmedOngoing = world.Security?.Disputes.Count(d => d.Chronicle?.FirstContact != null && d.PeaceOn == null),
                    frozen = world.Security?.Disputes.Count(d => d.Chronicle?.Phase == "Frozen"),
                    militaryDeaths = world.Security?.ServiceLosses?.Sum(x => x.Deaths ?? 0),
                    civilianDeaths = world.Security?.CivilianCasualties?.Sum(x => x.Deaths),
                    indirectDeaths = world.Security?.VitalBalances?.Sum(x => x.IndirectDeaths),
                    refugeesAbroad = world.Migration?.Refugees?.Sum(x => x.Away),
                    episodes,
                    currencyCrises,
                    creditSqueezes,
                    // Checkpoints preserve the full count including 1 January.
                    // Annual comparisons stop at the end of 31 December.
                    militaryTakeovers = world.Date.Month == 1 ? militaryTakeovers - takeoversToday : militaryTakeovers,
                    countryMonths,
                    defaultEpisodes,
                    countriesDefaulted = distress.Count,
                    domestic,
                    renewals,
                    crises,
                    expansions,
                    mobilizationPeak,
                    ongoing = world.Security?.Disputes.Count(d => d.WarSince.HasValue && !d.PeaceOn.HasValue),
                    crossBorderMoves = migration?.Flows.Where(item => item.FromCountryId != item.ToCountryId).Sum(item => (long)item.Moved),
                    regionsWithUnmetFoodDemand = world.Regions.Count(item => item.Accounts?.Food?.UnmetDemand > 1e-6),
                    foodStockMonths = foodDemand > 0 ? stock / foodDemand : (double?)null,
                    annualUnmetFoodShare = annualFoodGap,
                    annualUnaffordableFoodShare = foodWindow.Count == 12 && foodWindow.Sum(f => f.Demand) > 0
                        ? foodWindow.Sum(f => f.Unaffordable) / foodWindow.Sum(f => f.Demand) : (double?)null,
                    countriesWithoutDebt = world.Countries.Count(c => c.EconomyReport is not null && c.Debt <= 1e-8),
                    medianDebtRatio = medianDebt,
                    tariffDecisions = new Dictionary<string, int>(tariffRounds),
                    redirectedUsd = reports.Sum(r => r.Customs?.RedirectedUsd ?? 0),
                    industrialDutyUsd = reports.Sum(r => r.Customs?.IndustrialDutyUsd ?? 0),
                    industrialContracts = reports.Sum(r => r.Suppliers.Length),
                    industrialTradeUsd = deliveredUsd,
                    annualIndustrialOrdersUsd = tradeWindow.Count == 12 ? tradeWindow.Sum(m => m.Ordered) : (double?)null,
                    annualIndustrialTradeUsd = tradeWindow.Count == 12 ? tradeWindow.Sum(m => m.Delivered) : (double?)null,
                    annualDefaultEntries = tradeWindow.Count == 12 ? tradeWindow.Sum(m => m.Defaults) : (int?)null,
                    annualPeakFundingStress = tradeWindow.Count == 12 ? tradeWindow.Max(m => m.Stress) : (double?)null,
                    annualForcedExtensionCountryMonths = tradeWindow.Count == 12 ? tradeWindow.Sum(m => m.Forced) : (int?)null,
                    countriesWithDebtOver40Percent = reports.Count(r => r.Treasury.DebtRatio > .4),
                    defaults = reports.Count(r => r.Treasury.Rating == "D"),
                    recessions = reports.Count(r => r.Cycle is "Recession" or "Depression"),
                    highInflation = reports.Count(r => r.Inflation > .15),
                    exchangeCrises = reports.Count(r => r.External.FloatingAfterCrisis),
                    governmentsInArrears = world.Countries.Count(item => item.Budget?.PaymentArrears > 1e-6),
                    banksWithNegativeEquity = world.Countries.Count(item => item.Banking?.Balance.Equity < 0),
                });
        }

        if (options?.Save != null && failures == 0)
            options.Write(new(options.Prefix(world.Date.Year), world, samples, ids, types, outputWindow, months,
                randomEvents, tariffRounds, activeFrontDays, stalemateDays, mandates, mobilizationPeak,
                episodes, currencyCrises, creditSqueezes, militaryTakeovers, countryMonths, defaultEpisodes,
                lastDefault, distress, renewals, domestic, crises, expansions));

        output.WriteLine(JsonSerializer.Serialize(new
        {
            scenario.Id,
            calibration,
            scenario.EventSeed,
            opening,
            openingPopulation,
            world.Date,
            days,
            months,
            countries = world.Countries.Length,
            sovereignStates = TerritorialLaw.SovereignCount(scenario, world),
            regions = regions.Length,
            events = ids.Count,
            randomEvents,
            randomEventTypes = types.Count,
            samples,
            failures,
            issues,
            violations,
            passed = failures == 0,
        }, ScenarioLoader.JsonOptions));
        return failures == 0;

        void Check(bool ok, string id, string account)
        {
            if (ok) return;
            failures++;
            violations[account] = violations.GetValueOrDefault(account) + 1;
            if (violations[account] == 1 || issues.Count < 20)
            {
                issues.Add(FormattableString.Invariant($"{world.Date:yyyy-MM-dd} {id} {account}"));
                if (days > 3650) Console.Error.WriteLine(issues[^1]);
            }
        }
    }

    private static bool Reconciles(FiscalPeriod period) =>
        Balanced(period.Paid + period.AssetPurchases + period.Redemption + period.Cash + period.CashTransferred,
            period.OpeningCash + period.Charges.Revenue.Total + period.Borrowing) &&
        Balanced(period.OpeningDebt + period.Borrowing + period.Revaluation,
            period.Debt + period.Redemption + period.Relief + period.DebtTransferred) &&
        (period.Fund is not { } fund || Balanced(fund.ClosingUsd + fund.TransferredUsd,
            fund.OpeningUsd + fund.InvestmentUsd + fund.ReturnUsd));

    private static bool Balanced(double left, double right) => double.IsFinite(left) && double.IsFinite(right) &&
        Math.Abs(left - right) <= 1e-8 * Math.Max(1, Math.Max(Math.Abs(left), Math.Abs(right)));
}
