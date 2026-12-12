using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class SimulationAudit
{
    public static bool Run(Scenario scenario, WorldEngine engine, int days, TextWriter output)
    {
        var regions = scenario.Countries.SelectMany(country => country.Regions).ToArray();
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var openingOutput = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId]);
        var regionRates = scenario.Countries.SelectMany(c => c.Regions.Select(_ => rates[c.CurrencyId])).ToArray();
        var outputWindow = new Queue<double>(24);
        var openingPopulation = regions.Sum(region => region.Population);
        var regionIds = regions.Select(region => region.Id).ToHashSet(StringComparer.Ordinal);
        var world = engine.Create();
        var opening = world.Date;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var issues = new List<string>();
        var samples = new List<object>();
        var types = new HashSet<string>(StringComparer.Ordinal);
        var failures = 0;
        var months = 0;
        var randomEvents = 0;
        var activeFrontDays = 0;
        var mobilizationPeak = 0;
        var episodes = 0;
        var renewals = 0;
        var domestic = 0;
        var crises = 0;
        var expansions = 0;
        var cutoff = opening.AddDays(days);
        while (world.Date < cutoff)
        {
            var previous = world;
            world = engine.Advance(previous, shockEnabled: true);
            if (world.Security is { BattleUpdates.IsDefaultOrEmpty: false } daily)
                activeFrontDays += daily.BattleUpdates.Count(item => item.Calculation is not null);
            foreach (var item in world.Events)
            {
                Check(ids.Add(item.Id) && item.Date == world.Date, item.Id, "event identity or date");
                if (item.Type == "political_crisis") crises++;
                if (item.Type == "war_renewed") renewals++;
                if (item.Type == "crisis_spreads") expansions++;
                if (item.Type == "war_opened")
                {
                    episodes++;
                    if (world.Security!.Disputes.Any(d => d.DomesticOpposition is not null && d.WarSince == world.Date &&
                        item.Id.EndsWith("-" + d.Id, StringComparison.Ordinal))) domestic++;
                }
                if (!item.Type.StartsWith("random_", StringComparison.Ordinal)) continue;
                randomEvents++;
                types.Add(item.Type);
            }
            if (world.Date.Day != 1) continue;
            months++;
            var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
            var population = openingPopulation + presence.Values.Sum();
            var births = (world.Security?.VitalBalances ?? []).Sum(item => item.TotalBirths);
            var ordinaryDeaths = (world.Security?.VitalBalances ?? []).Sum(item => item.TotalOrdinaryDeaths);
            var conflictDeaths = (world.Security?.CivilianCasualties ?? []).Sum(item => item.Deaths)
                + (world.Security?.ServiceDeathsByResidence?.Values.Sum() ?? 0);
            Check(presence.Keys.All(regionIds.Contains) &&
                population == openingPopulation + births - ordinaryDeaths - conflictDeaths, "world", "population balance");
            if (world.Security is { } security)
            {
                mobilizationPeak = Math.Max(mobilizationPeak, security.Defense.Sum(f => f.MobilizedPersonnel));
                foreach (var force in security.Defense)
                {
                    Check(force.Readiness is >= 0 and <= 100 && force.ActivePersonnel is not < 0 && force.Reserves is not < 0 &&
                        force.MobilizedPersonnel == (force.ReserveCohorts ?? []).Sum(c => c.Personnel), force.CountryId, "defense accounts");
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

            for (var index = 0; index < regions.Length; index++)
            {
                var source = regions[index];
                var before = previous.Regions[index];
                var region = world.Regions[index];
                var accounts = region.Accounts!;
                var id = region.Id;
                Check(source.Population + presence.GetValueOrDefault(id) > 0, id, "population");
                Check(region.Employment is >= 0 and <= 1.000000001 && region.PriceIndex > 0 && double.IsFinite(region.PriceIndex)
                    && region.Satisfaction is >= 0 and <= 100, id, "labor, prices or satisfaction");
                Check(Balanced(accounts.Production.Gdp, accounts.Expenditure.Gdp)
                    && double.IsFinite(region.RealOutput) && region.RealOutput >= 0, id, "GDP");
                Check(accounts.IndustryInventory >= -1e-8 && accounts.ProductiveCapital >= 0 && accounts.HouseholdSavings >= 0,
                    id, "inventories, capital or household savings");
                Check(region.EnergyStock >= -1e-8 && accounts.EnergyHouseholdUse >= 0 && accounts.EnergyIndustrialUse >= 0
                    && Balanced(before.EnergyStock + source.EnergyProduction + region.EnergyImports,
                        region.EnergyExports + accounts.EnergyHouseholdUse + accounts.EnergyIndustrialUse + region.EnergyStock), id, "energy");
                if (accounts.Food is { } food)
                    Check(region.FoodStock >= -1e-8 && food.Consumed >= 0 && food.Consumed <= food.Demand + 1e-8 &&
                        Balanced(before.FoodStock + food.Harvest + food.Imports + food.AidReceived,
                            food.Exports + food.AidSent + food.Consumed + region.FoodStock), id, "food");
                if (accounts.Tourism is { } tourism)
                    Check(tourism.BedNights >= 0 && tourism.BedNights <= tourism.AvailableBedNights, id, "bed capacity");
                if (region.PublicServices?.Healthcare is { } care)
                    Check(care.UnusedCapacity >= 0 && care.UnmetDemand >= 0, id, "healthcare");
                if (region.PublicServices?.Education is { } school)
                    Check(school.UnmetDemand >= 0 && school.Admitted <= school.Capacity.UsableUnits, id, "school intake");
            }

            foreach (var terminal in world.CivilTransport?.Terminals ?? [])
                Check(terminal.Handled.Food <= terminal.Available.Food + 1e-8 &&
                    terminal.Handled.Passengers <= terminal.Available.Passengers + 1e-8 &&
                    terminal.Handled.Energy <= terminal.Available.Energy + 1e-8, terminal.TerminalId, "terminal capacity");
            for (var index = 0; index < world.Countries.Length; index++)
            {
                var country = world.Countries[index];
                var prior = previous.Countries[index];
                if (country.Development is { } d)
                {
                    Check(d.Ages.Children + d.Ages.WorkingAge + d.Ages.Seniors == d.Observation.Population
                        && d.Observation.Published == world.Date && d.InputCoverage is >= 0 and <= 1
                        && d.Trend > 0 && double.IsFinite(d.Trend), country.Id, "development accounts");
                }
                Check(country.GovernmentSupport is >= 0 and <= 100, country.Id, "government support");
                if (country.Banking is { Balance: var bank })
                    Check(Balanced(bank.Assets, bank.LiabilitiesAndEquity), country.Id, "bank balance");
                if (country.Budget is { } budget && prior.Institutions?.HasState != false)
                {
                    var sources = (prior.Budget?.Cash ?? 0) + budget.Revenue + budget.NewBorrowing + budget.PaymentArrears;
                    var uses = budget.PublicConsumption + budget.PublicInvestment + budget.Transfers + budget.Interest +
                        budget.BankEquityPurchase + budget.PrincipalRepaid + budget.Cash + (prior.Budget?.PaymentArrears ?? 0);
                    Check(Balanced(sources, uses) && Balanced(prior.Debt + budget.NewBorrowing, country.Debt + budget.PrincipalRepaid),
                        country.Id, "treasury cash or debt");
                }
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
            if (months == 1 || world.Date.Month == 1 || world.Date.Month == cutoff.Month && world.Date.Year == cutoff.Year)
                samples.Add(new
                {
                    world.Date,
                    population,
                    realOutputRatio = openingOutput > 0 ? realOutput / openingOutput : (double?)null,
                    annualRealOutputRatio = outputWindow.Count >= 12 && openingOutput > 0
                        ? outputWindow.TakeLast(12).Average() / openingOutput : (double?)null,
                    annualRealGrowth = outputWindow.Count == 24 && outputWindow.Take(12).Sum() > 0
                        ? outputWindow.TakeLast(12).Sum() / outputWindow.Take(12).Sum() - 1 : (double?)null,
                    milestones = world.Countries.Sum(c => c.Development?.Milestones.Length ?? 0),
                    totalBirths = births,
                    totalOrdinaryDeaths = ordinaryDeaths,
                    totalConflictDeaths = conflictDeaths,
                    activeFrontDays,
                    episodes,
                    domestic,
                    renewals,
                    crises,
                    expansions,
                    mobilizationPeak,
                    ongoing = world.Security?.Disputes.Count(d => d.WarSince.HasValue && !d.PeaceOn.HasValue),
                    crossBorderMoves = migration?.Flows.Where(item => item.FromCountryId != item.ToCountryId).Sum(item => (long)item.Moved),
                    regionsWithUnmetFoodDemand = world.Regions.Count(item => item.Accounts?.Food?.UnmetDemand > 1e-6),
                    governmentsInArrears = world.Countries.Count(item => item.Budget?.PaymentArrears > 1e-6),
                    banksWithNegativeEquity = world.Countries.Count(item => item.Banking?.Balance.Equity < 0),
                });
        }

        output.WriteLine(JsonSerializer.Serialize(new
        {
            scenario.Id,
            scenario.EventSeed,
            opening,
            openingPopulation,
            world.Date,
            days,
            months,
            countries = world.Countries.Length,
            regions = regions.Length,
            events = ids.Count,
            randomEvents,
            randomEventTypes = types.Count,
            samples,
            failures,
            issues,
            passed = failures == 0,
        }, ScenarioLoader.JsonOptions));
        return failures == 0;

        void Check(bool ok, string id, string account)
        {
            if (ok) return;
            failures++;
            if (issues.Count < 20) issues.Add(FormattableString.Invariant($"{world.Date:yyyy-MM-dd} {id} {account}"));
        }
    }

    private static bool Balanced(double left, double right) => double.IsFinite(left) && double.IsFinite(right) &&
        Math.Abs(left - right) <= 1e-8 * Math.Max(1, Math.Max(Math.Abs(left), Math.Abs(right)));
}
