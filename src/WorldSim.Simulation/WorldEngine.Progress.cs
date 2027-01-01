using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState CloseProgress(WorldState opening, WorldState world, int[][]? moved, ForeignFlows[] links, CommunitySettlement communities)
    {
        var countries = world.Countries.ToBuilder();
        var regions = world.Regions.ToBuilder();
        var events = world.Events.ToBuilder();
        var minerals = MaterialMarket.Clear(world, _scenario);
        var mineDamage = minerals.SelectMany(rows => rows).Where(m => !m.Sites.IsDefaultOrEmpty)
            .SelectMany(m => m.Sites).GroupBy(s => s.Region).ToDictionary(g => g.Key, g => Math.Min(.32, g.Sum(s => .16 * s.Pollution)));
        var personnel = (world.Security?.Defense ?? []).ToDictionary(x => x.CountryId, x => x.Burden);
        var jobs = (world.Security?.Stations?.Sites ?? []).ToLookup(x => x.Region);
        var autonomyTerms = (world.Security?.Disputes ?? []).Where(x => x.Chronicle?.Agreement?.Autonomy == true)
            .SelectMany(x => x.Battles).Select(x => x.RegionId).ToHashSet();
        var partners = world.Countries.ToDictionary(c => c.Id);
        var networks = communities.Links;
        var skills = communities.Skills;
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var population = _regions.Select(r => Math.Max(0, r.Population + presence.GetValueOrDefault(r.Id))).ToArray();
        var travel = new double[regions.Count];
        foreach (var f in world.Tourism?.Flows ?? [])
        {
            var a = _regionIndex[f.FromRegionId];
            var b = _regionIndex[f.ToRegionId];
            var trips = f.DayTrips + f.OvernightTrips;
            // Visitor stays expose only a fraction of a resident-month.
            var duration = Math.Min(trips, (f.BedNights + .5 * f.DayTrips) / 30d);
            travel[a] += duration * (opening.Regions[b].District?.HealthBurden ?? 0);
            travel[b] += duration * (opening.Regions[a].District?.HealthBurden ?? 0);
        }
        var arrivals = new long[regions.Count];
        var departures = new long[regions.Count];
        foreach (var f in world.Migration?.Flows ?? [])
        {
            var from = _regionIndex[f.FromRegionId];
            var to = _regionIndex[f.ToRegionId];
            travel[to] += f.Moved * (opening.Regions[from].District?.HealthBurden ?? 0);
            if (f.FromCountryId != f.ToCountryId) continue;
            arrivals[to] += f.Moved;
            departures[from] += f.Moved;
        }
        var shocks = world.Events.Where(e => e.Date == world.Date && e.RegionId != null)
            .ToLookup(e => e.RegionId!);
        var autonomy = Initiatives().Where(p => !p.Union).SelectMany(p => p.Regions.Select(id => (id, p.Base)))
            .GroupBy(p => p.id).ToDictionary(g => g.Key, g => g.Max(p => p.Base));
        var repairs = new RepairFunding(world.Security, events, world.Date);
        var programs = links.SelectMany(x => x.Programs).ToLookup(p => p.Recipient);
        var blocs = ReviewBlocs(opening, world, events);
        var europe = world.Europe;
        if (europe != null && blocs.FirstOrDefault(b => b.Id == "EFTA") is { Former.IsEmpty: false } efta &&
            efta.Former.Any(id => europe.Countries.GetValueOrDefault(id)?.EeaPartner == true))
            europe = europe with
            {
                Countries = europe.Countries.ToDictionary(p => p.Key,
                p => efta.Former.Contains(p.Key) ? p.Value with { EeaPartner = false } : p.Value)
            };
        var records = (opening.Records ?? []).ToDictionary(r => r.Metric);

        foreach (var (i, c) in world.Countries.Index())
        {
            if (c.Development is not { } d || c.EconomyReport is not { } e)
            {
                countries[i] = c with { Progress = null };
                continue;
            }
            var o = d.Observation;
            var baseline = EconomicHistory.Development(c.Id);
            var emerging = EconomicHistory.Emerging(c.Id);
            var advanced = EconomicHistory.Advanced(c.Id);
            var ids = moved?[i] ?? _countryRegions[i].RegionIndexes;
            var integration = c.Society?.Civic?.IntegrationLoad ?? 0;
            // Approximate local composition with relative income. Normalize below to preserve national births.
            var strata = c.Society?.Strata;
            var prior = c.Progress;
            var care = SouthernAfrica.Care(c, world.Date.AddMonths(-1));
            var people = Math.Max(1L, o.Population);
            var chains = MaterialMarket.Chains(c, minerals[i], partners,
                _scenario.Id == "world-2000" ? IndustrialAccounts.Survey(c.Id) : null, world.Power?.Countries.GetValueOrDefault(c.Id));
            var help = programs[c.Id];
            // These are transfers already settled in the external accounts. Use the
            // humanitarian share first, then the earmarked part of development aid.
            var worksFunding = help.Where(p => p.Purpose == "Infrastructure" && p.Organization != "Development partnership").Sum(p => p.DisbursedUsd + p.GrantUsd);
            var relief = help.Where(p => p.Purpose is "Humanitarian aid" or "Reconstruction").Sum(p => p.GrantUsd);
            var grants = help.Where(p => p.Organization == null).Sum(p => p.GrantUsd);
            var humanitarian = Math.Max(0, personnel.GetValueOrDefault(c.Id)?.AidUsd ?? 0);
            var reimbursed = repairs.Pay(c.Id, ids, regions, Math.Max(0, grants) + humanitarian + relief,
                j => world.Currencies[_regionCurrencies[j]].UnitsPerDollar);
            var emergencySpent = Math.Min(relief, Math.Max(0, reimbursed - .25 * humanitarian));
            var earmarked = Math.Max(0, reimbursed - .25 * humanitarian - emergencySpent);
            var health = help.Where(p => p.Purpose == "Healthcare" && p.Organization == null).Sum(p => p.GrantUsd)
                * (grants > 0 ? 1 - earmarked / grants : 0);
            var school = Math.Max(0, grants - earmarked - health) + help.Where(p => p.Purpose == "Education").Sum(p => p.DisbursedUsd);
            health += help.Where(p => p.Purpose == "Healthcare").Sum(p => p.DisbursedUsd + (p.Organization == null ? 0 : p.GrantUsd)) + (relief - emergencySpent);
            var income = Math.Max(.001, o.NominalOutputUsd);
            var eu = world.Europe?.Settlement?.Accounts.GetValueOrDefault(c.Id);
            // Cohesion and pre-accession projects favour less productive districts. Match them
            // against local delivery capacity, without booking the same grant a second time.
            double Need(int j) => population[j] * Math.Clamp(1 - (opening.Regions[j].District?.Divergence ?? 0), .25, 2);
            var needs = eu == null && worksFunding == 0 ? 0 : ids.Sum(Need);
            var finance = Math.Clamp(help.Where(p => p.Organization == null || p.Purpose == "Reconstruction").Sum(p => p.DisbursedUsd) / income, 0, .05);
            var council = DevelopmentPlanning.Review(c, world.Date.AddMonths(-1), _scenario.Countries[i].Charter);
            double Appeal(int j)
            {
                var region = regions[j];
                var urban = region.Community?.Urban ?? _regions[j].OpeningUrban ?? .5;
                var zone = region.Id == _scenario.Countries[i].Access?.Zone ? 1.8 : 1;
                return Math.Max(0, region.NominalOutput) * zone *
                    (.2 + urban + _regions[j].IndustrialShare + region.EducationCoverage) *
                    Math.Clamp(region.EnergyCoverage, .2, 1);
            }
            var appeal = ids.Sum(Appeal);
            var disasterPenalty = 0d;
            var priorCapital = ids.Sum(j => opening.Regions[j].District?.Market?.CapitalUsd ?? 0);
            var retained = Math.Max(0, links[i].CapitalUsd - e.External.InvestmentInUsd);
            double Weighted(Func<DistrictProfile, double> read) =>
                ids.Sum(j => read(regions[j].District!) * population[j]) / people;

            foreach (var j in ids)
            {
                var r = regions[j];
                var before = opening.Regions[j].District;
                var def = _regions[j];
                var usd = _scenario.Currencies[_regionCurrencies[j]].UnitsPerDollar;
                var local = r.RealOutput / usd * 12e6 / Math.Max(1, population[j]);
                var ratio = Math.Clamp(local * people / Math.Max(1, o.RealOutputUsd * 12e6), .2, 4);
                var urban = r.Community?.Urban ?? def.OpeningUrban ?? .5;
                var concentration = Math.Min(.1, jobs[r.Id].Sum(s => (double)s.CivilJobs) / Math.Max(1, population[j]));
                var strain = personnel.GetValueOrDefault(c.Id);
                var rent = (r.Housing?.RentBurden ?? .23) + .4 * concentration;
                var clean = Math.Max(0, 1 - (r.Community?.Pollution ?? .1) - mineDamage.GetValueOrDefault(r.Id));
                var gap = Math.Clamp(.96 * (before?.Divergence ?? 0) + .04 * Math.Log(ratio), -1, 1);
                var identityBase = autonomy.TryGetValue(r.Id, out var movement) ? 42 + .48 * movement : 24;
                var identity = Math.Clamp(.985 * (before?.Identity ?? identityBase) + .015 *
                    (identityBase + 5 * Math.Clamp(o.NetMigration / (double)Math.Max(1, o.Population) * 120, -.5, .5)
                    + 6 * (.75 - r.EducationCoverage) - (autonomyTerms.Contains(r.Id) ? 12 : 0) + 12 * Math.Abs(gap) + .2 * (60 - r.Satisfaction) - .08 *
                    ((c.Institutions?.Practice.Axes.Decentralization ?? 50) - 50)), 0, 100);
                var openingSize = PopulationDynamics.HouseholdSize(def, c, usd);
                var size = before?.HouseholdSize ?? openingSize;
                var target = openingSize + .55 * (d.Ages.Children / (double)people -
                    d.Ages.InitialChildShare) + .3 * (rent - .23) - .3 * (urban - (def.OpeningUrban ?? urban));
                size = Math.Clamp(size + .006 * (target - size), 1.6, Math.Max(7, openingSize));
                var shock = shocks[r.Id].MaxBy(x => Damage(x.Type));
                var catalogueLoss = _scenario.GlobalCalibration
                    ? shocks[r.Id].Where(x => x.Type == "random_inland_windstorm").Sum(x => Damage(x.Type))
                    : shocks[r.Id].Sum(x => Damage(x.Type));
                var delivery = r.Community?.Delivery ?? .5;
                var priorDamage = before?.Damage ?? 0;
                var loss = Math.Min(.5, (opening.Regions[j].Hazard?.Damage ?? 0) +
                    catalogueLoss * (1.2 - .4 * delivery) * (1 - .5 * (before?.Insurance?.Protection ?? delivery)));
                var policy = c.Directives?.Term == c.GovernmentTerm ? c.Directives : null;
                var insurance = CivilProtection.Settle(before?.Insurance, r.Accounts?.HouseholdSavings ?? 0,
                    r.NominalOutput, loss, d.InvestmentShare, delivery, r.Accounts?.BusinessCash ?? 0,
                    c.Budget is { PaymentArrears: <= 0, Cash: > 0 } ? policy?.Prevention : null);
                disasterPenalty += 95 * loss * (1 - delivery) * population[j] / people;
                var districtAid = needs > 0 ? ((eu?.Regional ?? 0) + (eu?.PreAccession ?? 0) + worksFunding) * Need(j) / needs : 0;
                var localOutput = Math.Max(.001, r.NominalOutput / world.Currencies[_regionCurrencies[j]].UnitsPerDollar);
                var share = appeal > 0 ? Appeal(j) / appeal : 1d / ids.Length;
                var investment = share * e.External.InvestmentInUsd;
                var capital = investment + retained * (priorCapital > 0 ? (before?.Market?.CapitalUsd ?? 0) / priorCapital : share);
                var foreign = Math.Clamp(capital / (12 * localOutput), 0, 1);
                var nonlocal = DevelopmentPlanning.Nonlocal(c, opening.Regions[j], population[j], arrivals[j], departures[j], urban);
                var excluded = (nonlocal ?? 0) * (c.CivicAccess?.Residence ?? 0) / Math.Max(1, population[j]);
                var works = Math.Min(.04, districtAid / localOutput) * delivery;
                var rebuilt = Math.Min(priorDamage, (.00045 + .0013 * d.InvestmentShare
                    + Math.Min(.012, .15 * (before?.Insurance?.Paid ?? 0) / Math.Max(.001, r.NominalOutput)) + .0007 * d.Health +
                    .025 * finance + (eu?.Disaster ?? 0) / income * delivery) * Math.Clamp(r.EnergyCoverage, .2, 1) *
                    Math.Clamp(.5 * delivery + .5 * r.Employment, .25, 1) * (1 - InfrastructureLedger.Transport(r)));
                var damage = Math.Min(.5, priorDamage - rebuilt + loss);
                var isolation = baseline == null ? 0 : 1 - (_scenario.History?.Terrain.GetValueOrDefault(r.Id)?.SurfaceCapacity ?? 1);
                var capacity = Math.Clamp(r.HealthCoverage * (1 - .5 * excluded - .35 * isolation * (1 - urban)
                    - .25 * (r.Community?.InformalHousing ?? 0))
                    + 2 * health / income, 0, 1);
                var onset = RandomEventCalendar.Sample(_scenario.EventSeed, world.Date, "health-pressure", r.Id) <
                    .0004 + .0008 * (1 - capacity);
                var calibration = Parameters(world.Date.AddMonths(-1));
                var burden = Math.Clamp(.22 * integration + (before?.HealthBurden ?? 0) * (calibration.HealthBurdenPersistence - .32 * capacity)
                    + Math.Min(.18, travel[j] / Math.Max(1, population[j])) + (opening.Regions[j].Hazard?.Disease ?? 0) + (onset ? .32 : 0) + .18 * (c.Exposure?.Illness ?? 0), 0, 1);
                if (onset || loss > 0 || (priorDamage > 0 && damage <= 0))
                {
                    var type = onset ? "health_crisis" : loss > 0 ? "disaster_damage" : "restoration_complete";
                    events.Add(new($"{world.Date:yyyyMMdd}/{type}/{r.Id}", type, world.Date, c.Id, r.Id,
                        onset ? "Regional epidemic" : loss > 0 ? "Reconstruction begins" : "Reconstruction completed",
                        onset ? "Illness has reduced local activity and strained healthcare." :
                        loss > 0 ? "Housing, production and transport sustained damage." : "Local capacity has recovered.",
                        loss > 0 ? opening.Regions[j].Hazard?.Cause ?? shock?.Id : null));
                }
                var life = Math.Clamp(43 + 20 * capacity + 9 * local / (local + 4000) + 6 * clean +
                    4 * r.EducationCoverage - 7 * o.Shortfall - 8 * burden - 4 * damage, 38, 90);
                if (e.Petroleum != null && PetroleumEconomy.Profile(c.Id) is { } field)
                {
                    var years = Math.Max(0, (world.Date.AddMonths(-1).DayNumber - _scenario.Start.DayNumber) / 365.25 - .46);
                    var openingCare = _scenario.Countries[i].Opening?.HealthCoverage ?? d.Health;
                    var gains = field.LifeGain * (Math.Min(5, years) + 10 * (1 - Math.Exp(-Math.Max(0, years - 5) / 10)));
                    life = Math.Clamp(field.Life + gains + 3 * (capacity - openingCare) + 1.3 * gap -
                        7 * o.Shortfall - 8 * burden - 4 * damage - 2 * (1 - e.Petroleum.Medicine), 30, 90);
                }
                else if (baseline != null || emerging != null)
                {
                    var years = Math.Clamp((world.Date.AddMonths(-1).DayNumber - _scenario.Start.DayNumber) / 365.25 - .46, 0, 4);
                    var access = Math.Clamp(.55 + .55 * capacity + .23 * clean, .45, 1.08);
                    var lifeChange = (baseline?.AnnualChange ?? emerging!.AnnualChange) * years;
                    life = Math.Clamp((baseline?.Life ?? emerging!.Life) + Math.Min(lifeChange, lifeChange * access) + 5 * (capacity - d.Health)
                        + 1.3 * gap - 7 * o.Shortfall - 8 * burden - 4 * damage, 30, 90);
                }
                if (advanced != null)
                {
                    var years = Math.Max(0, (world.Date.AddMonths(-1).DayNumber - _scenario.Start.DayNumber) / 365.25 - .46);
                    // A second historical slope covers 2004–2010. Let subsequent
                    // gains taper with age instead of freezing the final value.
                    var later = Math.Max(0, years - 4);
                    var gains = advanced.AnnualChange * Math.Min(4, years) + advanced.LaterChange *
                        (Math.Min(6, later) + 10 * (1 - Math.Exp(-Math.Max(0, later - 6) / 10)));
                    // Access includes privately provided care. Keep regional health shocks and
                    // differences from the opening service level even after the initial window.
                    var openingCare = _scenario.Countries[i].Opening?.HealthCoverage ?? d.Health;
                    var access = Math.Clamp(.58 * capacity + .23 * delivery + .19 * clean, 0, 1);
                    var quality = r.PublicServices?.Healthcare?.CareQuality ?? .90;
                    life = Math.Clamp(advanced.Life + gains * Math.Min(1, access / .72) + 3 * (quality - .90)
                        + 4 * (capacity - openingCare) + 1.6 * gap + .8 * (delivery - .65)
                        - 7 * o.Shortfall - 8 * burden - 4 * damage, 30, 90);
                }
                if (care != null)
                {
                    life = Math.Clamp(care.Life + 3 * (capacity - d.Health) + 1.3 * gap
                        - 7 * o.Shortfall - 8 * burden - 4 * damage, 30, 90);
                }
                if (calibration.CareImpact != 1)
                    life = Math.Clamp(life + (calibration.CareImpact - 1) * (4 * (capacity - .7) - 8 * burden), 30, 90);
                var mix = strata is { Length: 3 } groups
                    ? Math.Clamp(Math.Log(ratio), -1, 1) * (groups[2].RelativeFertility - groups[0].RelativeFertility) * .5 : 0;
                var fertility = Math.Clamp(1 + mix + calibration.UrbanFertilityGap * (.56 - urban) + .20 * (.7 - r.EducationCoverage)
                    + .08 * (size - 3) - .24 * (rent - .23) - .06 * gap, .65, 1.4);
                // National family policy is applied once in the vital balance.
                if (r.Id.StartsWith("JP-", StringComparison.Ordinal) && RegionalProfile.For(r.Id) is { Farm: not null } prefecture)
                {
                    var workload = Math.Clamp(((def.Labor?.MonthlyHoursPerJob ?? 155) - 155) / 155, -.15, .15);
                    fertility *= 1 - .25 * workload - .32 * Math.Max(0, rent - .22) +
                        Math.Clamp(prefecture.AnnualPopulationTrend * 3, -.04, .04);
                }
                var assistance = Math.Clamp(.985 * (before?.Assistance ?? 0) + .25 * school / income, 0, .08);
                var knowhow = Math.Clamp(calibration.SkillRetention * (before?.Skills ?? 0) + skills[i] / people + assistance * .003 +
                    .08 * (eu?.Research ?? 0) / income * delivery, -.12, .12);
                var output = Math.Clamp(1 + .15 * concentration - .10 * (strain?.Informality ?? 0) - .025 * (strain?.Trauma ?? 0) + .016 * gap + .022 * foreign + .22 * finance +
                    .2 * knowhow + .35 * works - .20 * burden - .55 * damage, .60, 1.09);
                var network = r.Transport;
                if (network != null && (loss > 0 || rebuilt > 0 || works > 0))
                {
                    double Repair(double quality) => quality <= 0 ? 0 : Math.Clamp(quality + (rebuilt - loss) * 55 + 3 * works, 1, 100);
                    network = network with { MotorwayQuality = Repair(network.MotorwayQuality), RailQuality = Repair(network.RailQuality) };
                }
                regions[j] = r with
                {
                    Transport = network,
                    Community = eu is { Agriculture: > 0 } && r.Community is { } community ? community with
                    {
                        HarvestFactor = community.HarvestFactor * (1 + Math.Min(.025, eu.Agriculture / income * delivery))
                    } : r.Community,
                    District = new(size, life, fertility, 1, burden, damage, rebuilt,
                    identity, gap, output, knowhow, assistance)
                    {
                        Movement = StrategicReview.Organize(c, r, before, identity, gap, damage),
                        Insurance = insurance,
                        Treasury = c.Id,
                        Residents = population[j],
                        Market = new(investment, capital, nonlocal)
                    }
                };
            }
            var expectancy = Weighted(r => r.LifeExpectancy);
            var mean = Weighted(r => r.Fertility);
            // Preserve observed national birth levels while varying regional rates.
            foreach (var j in ids)
            {
                var local = regions[j].District!;
                regions[j] = regions[j] with
                {
                    District = local with
                    {
                        Fertility = local.Fertility / Math.Max(.5, mean),
                        Mortality = (care?.Mortality ?? 1) * Math.Clamp(1 + (expectancy - local.LifeExpectancy) * .016 + .25 * local.HealthBurden +
                        .1 * local.Damage - Math.Clamp(12 * (RegionalProfile.For(regions[j].Id)?.AnnualPopulationTrend ?? 0), -.14, .14), .65, 1.6)
                    }
                };
            }
            var shockMemory = Math.Clamp(.985 * (prior?.CrisisMemory ?? 0) + Math.Max(0, -(e.AnnualGrowth ?? 0)) * .34 +
                .08 * o.Shortfall + .05 * (e.Funding?.Stress ?? 0) + (e.Treasury.Rating == "D" ? .04 : 0), 0, 1);
            var reputation = prior?.Reputation ?? 50;
            var change = c.Society?.Office?.PublicChange ?? 0;
            var seizures = minerals[i].Where(m => !m.Sites.IsDefaultOrEmpty).SelectMany(m => m.Sites).Count(s => s.Nationalised)
                - (prior?.Minerals ?? []).Where(m => !m.Sites.IsDefaultOrEmpty).SelectMany(m => m.Sites).Count(s => s.Nationalised);
            change -= Math.Min(3, Math.Max(0, seizures) * .65);
            reputation = Math.Clamp(reputation + change + .003 * (50 - reputation) +
                Math.Min(.08, links[i].Programs.Sum(p => p.GrantUsd) / income * 100) - .1 * help.Count(p => p.Arrears > 0), 0, 100);
            var moves = (long)Math.Round(people * .8 * e.Households.Mobility);
            var privateUsd = ids.Sum(j => Math.Max(0, (regions[j].Accounts?.Expenditure.PrivateInvestment ?? 0) -
                (regions[j].Accounts?.CapitalRecovery?.SettledSpending ?? 0)) /
                opening.Currencies[_regionCurrencies[j]].UnitsPerDollar);
            var power = world.Power?.Countries.GetValueOrDefault(c.Id);
            var industry = IndustrialProjects.Settle(c, world.Date.AddMonths(-1), _scenario, privateUsd,
                power, chains.First(s => s.Sector == "Construction").Capacity);
            var streak = e.AnnualGrowth > 0 ? (prior?.GrowthMonths ?? 0) + 1 : 0;
            countries[i] = c with
            {
                GovernmentSupport = Math.Max(0, c.GovernmentSupport - disasterPenalty),
                InheritedMinerals = default,
                MineralPolicy = MaterialMarket.AfterClose(c, world),
                Progress = new(world.Date, networks[i], minerals[i], chains, links[i], reputation,
                shockMemory, skills[i], Weighted(r => Math.Abs(r.Divergence)), expectancy, Weighted(r => r.HouseholdSize),
                Weighted(r => r.HealthBurden), Weighted(r => r.Damage), moves, moves, streak, industry)
                {
                    ControlLoss = Weighted(r => r.Movement?.ControlLoss ?? 0),
                    Mobilization = ids.Max(j => regions[j].District?.Movement?.Organization ?? 0),
                    Mobility = communities.Profiles[i],
                    Review = prior?.Review,
                    History = prior?.History,
                    Course = prior?.Course,
                    Council = council,
                    Care = care,
                    FarmDisruption = SouthernAfrica.Disruption(c)
                }
            };
            if (o.Population > 0) Record("Population", o.Population);
            if (e.AnnualGrowth is { } growth)
            {
                if (growth > 0) Record("Annual growth", growth);
                if (growth < 0) Record("Annual contraction", -growth);
                if (streak > 0) Record("Growth streak", streak);
            }
            if (e.Inflation is > 0) Record("Annual inflation", e.Inflation.Value);
            if (opening.Countries[i].Society is { } last && c.Society is { } now && now.Urban > last.Urban)
                Record("Monthly urbanization", now.Urban - last.Urban);
            void Record(string metric, double value)
            {
                if (!records.TryGetValue(metric, out var previous) || value > previous.Value)
                    records[metric] = new(metric, c.Id, value, world.Date);
            }
        }
        return world with
        {
            Countries = countries.ToImmutable(),
            Regions = regions.ToImmutable(),
            Events = events.ToImmutable(),
            Security = repairs.Settle(),
            Blocs = blocs,
            Europe = europe,
            Records = [.. records.Values.OrderBy(r => r.Metric, StringComparer.Ordinal)]
        };
    }

    private static double Damage(string? type) => type switch
    {
        "random_major_quake" => .12,
        "random_river_flood" => .055,
        "random_tropical_storm_disruption" => .075,
        "random_mountain_landslide" or "random_inland_windstorm" or "random_ice_storm_breaks" => .035,
        _ => 0
    };
}
