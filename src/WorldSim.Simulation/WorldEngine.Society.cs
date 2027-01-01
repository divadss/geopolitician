using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // One close after market settlement. All physical and financial effects use last month's stock.
    private WorldState CloseSociety(WorldState opening, WorldState world, int[][]? moved, IReadOnlySet<string>? occupied,
        ForeignFlows[]? links, HashSet<TradeContact> contacts)
    {
        if (_scenario.Id != "world-2000") return world;
        var date = world.Date;
        var countries = world.Countries.ToBuilder();
        var regions = world.Regions.ToBuilder();
        var events = world.Events.ToBuilder();
        var causes = world.Events.ToLookup(e => e.CountryId);
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var arrivals = (world.Migration?.Flows ?? []).Where(f => f.FromCountryId == f.ToCountryId)
            .GroupBy(f => f.ToRegionId).ToDictionary(g => g.Key, g => g.Sum(f => (double)f.Moved));
        var forums = ReviewForums(world with { Forums = opening.Forums }, events);
        var security = world.Security;
        var coastal = (_scenario.Security?.FormationNetwork?.Ports ?? []).ToHashSet(StringComparer.Ordinal);
        var disputes = new CooperationClimate(_scenario.Security, security, world.Date);
        var deliveries = DiplomaticFlows.Read(world, CommercialNetwork.AccountingOwners(_regionCountries, moved), _regionIndex, links, contacts, opening);
        var negotiations = new DiplomaticRound(_scenario, world, disputes, deliveries, forums, events);
        negotiations.Resolve();
        var tradePartners = RegionalTrade.Partners(_scenario, world);
        for (int i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            if (c is not { Development: { } d, EconomyReport: { } e, Institutions.HasState: true })
            {
                countries[i] = c with { Society = null };
                continue;
            }
            var prior = c.Society;
            var axes = c.Institutions.Practice.Axes;
            var previous = c.Politics?.Power;
            var baseline = _openingInstitutions[i];
            var capacity = Score(.4 * baseline.Capacity * 100 + .28 * axes.ExecutiveChecks + 22 * d.Education
                + 10 * d.Health - .18 * (previous?.Corruption ?? 30) - 14 * (e.Funding?.Stress ?? 0));
            var administration = Ease(prior?.Administration, capacity, .035);
            var ids = moved?[i] ?? _countryRegions[i].RegionIndexes;
            double urban = 0, stress = 0, pollution = 0, stock = 0, local = 0, access = 0;
            var basis = Math.Max(1, d.Observation.Population);
            var relations = CivilRelations.Close(_scenario, world, c, _countryIndex, events, tradePartners.GetValueOrDefault(c.Id));
            var conflict = relations.Select(t => t.Dispute).DefaultIfEmpty().Max();
            // A foreign deployment or a quiet border war raises national tension.
            // Only regions with actual fighting receive the full local shock.
            var wars = (world.Security?.Disputes ?? []).Where(x => x.Involves(c.Id)).ToArray();
            conflict = Math.Clamp(conflict, wars.Length > 0 ? .35 : 0, Parameters(date.AddMonths(-1)).NationalConflictPressure);
            var fronts = wars.Length == 0 ? null : wars.SelectMany(w => w.Battles)
                .Where(b => b.ActiveDays > 0 && !b.Suspended && b.ClosedOn == null && !(b.CeasefireUntil >= date))
                .Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
            double risk = 0, peak = 0, reefs = 0, reefWeight = 0, realIncome = 0;
            var grids = world.Power?.Countries.GetValueOrDefault(c.Id)?.Regions.ToDictionary(g => g.Region);
            var councils = c.Politics?.Regions.ToDictionary(x => x.Id);
            var share = EconomicHistory.Emerging(c.Id)?.Devolution ?? 0;
            var delegated = Unit(axes.Decentralization / 100) * .48;
            // The pool is in national currency. Convert grants back to local
            // units before spending, including after a jurisdiction change.
            double Exchange(int j) => opening.Currencies[_countryCurrencies[i]].UnitsPerDollar /
                opening.Currencies[_regionCurrencies[j]].UnitsPerDollar;
            double Contribution(int j)
            {
                var a = world.Regions[j].Accounts!;
                return Math.Max(0, a.Production.PublicServices - a.Expenditure.LocalServices) * delegated * share;
            }
            double Need(int j)
            {
                var r = world.Regions[j];
                return Math.Max(0, _regions[j].Population + presence.GetValueOrDefault(r.Id)) *
                    (1 + .6 * (1 - r.HealthCoverage) + .5 * (1 - r.Employment));
            }
            var pool = share > 0 ? ids.Sum(j => Contribution(j) * Exchange(j)) : 0;
            var needs = pool > 0 ? ids.Sum(Need) : 0;
            foreach (var j in ids)
            {
                var region = world.Regions[j];
                var people = Math.Max(0, _regions[j].Population + presence.GetValueOrDefault(region.Id));
                var weight = people / (double)basis;
                // Food, energy and rent already enter the hardship measure.
                // Include changes to the rest of the real basket too. A fixed
                // cash budget can purchase less even when no bill is in arrears.
                var basket = opening.Regions[j];
                if (basket.Accounts != null && basket.PurchasingPower > 0)
                    realIncome += weight * Math.Clamp(region.PurchasingPower / basket.PurchasingPower - 1, -.5, .5);
                var council = councils?.GetValueOrDefault(region.Id);
                var grid = grids?.GetValueOrDefault(region.Id);
                var gridCoverage = grid is { Demand: > 0 } ? Unit(1 - grid.Unserved / grid.Demand) : 1;
                if (world.Power?.Countries.GetValueOrDefault(c.Id)?.Restrictions != null)
                    gridCoverage = 1 - (PowerRestrictions.Allocate(1 - gridCoverage)?.Essential ?? 0);
                var front = fronts?.Contains(region.Id) == true;
                var community = CloseCommunity(_regions[j], region, opening.Regions[j].Community, date, people,
                    administration, axes.Decentralization, council, e, c, front ? 1 : conflict, coastal.Contains(region.Id),
                    _scenario.Civil?.Networks(_scenario.Countries[_regionCountries[j]].Id, region.Id), gridCoverage,
                    needs > 0 ? pool * Need(j) / needs / Exchange(j) - Contribution(j) : 0, arrivals.GetValueOrDefault(region.Id), occupied);
                var localRisk = community.Resilience!;
                risk += localRisk.Risk * weight;
                peak = Math.Max(peak, localRisk.Risk);
                var formerly = opening.Regions[j].Community?.Resilience;
                if (localRisk.Months == 1 || formerly?.Months > 0 && localRisk.Months == 0)
                    events.Add(new($"{date:yyyyMMdd}/unrest/{region.Id}", "regional_unrest", date, c.Id, region.Id,
                        localRisk.Months > 0 ? "Občanské nepokoje" : "Obnova důvěry",
                        localRisk.Months > 0 ? "Místní nepokoje omezují cestování a podnikání." :
                            "Situace se uklidnila. Návštěvnost a investice se postupně obnovují.", null));
                if (formerly != null && localRisk.Desalination > formerly.Desalination)
                    events.Add(new($"{date:yyyyMMdd}/water/{region.Id}", "water_project", date, c.Id, region.Id,
                        "Odsolování vody", "Nová kapacita snižuje tlak na zásoby vody a zvyšuje odběr elektřiny.", null));
                regions[j] = region with { Community = community };
                urban += community.Urban * weight;
                stress += community.Stress * weight;
                if (community.ReefHealth is { } health)
                {
                    reefs += health * weight;
                    reefWeight += weight;
                }
                pollution += community.Pollution * weight;
                stock += community.Resources * weight;
                access += community.Delivery * weight;
                local += community.LocalBudget * Exchange(j);
            }
            var demand = relations.Sum(t => t.Commerce *
                (world.Countries[_countryIndex[t.Partner]].EconomyReport?.AnnualGrowth ?? .025)) /
                Math.Max(.001, relations.Sum(t => t.Commerce)) - .025;
            var spillover = Math.Min(.36, .86 / Math.Sqrt(Math.Max(1, ids.Length)));
            var civic = CivicExposure.Economy(c, Unit((1 - spillover) * risk + spillover * peak), Math.Clamp(demand, -.3, .25),
                date, _scenario.EventSeed, relations);
            var living = e.Households;
            var mobility = Ease(prior?.Mobility, Unit(.42 * d.Education + .23 * administration / 100 +
                .15 * d.Health + .2 * access - .3 * living.Gini - .16 * e.Labour.YouthRate), .012);
            var standard = Score(22 * d.Health + 18 * d.Education + 20 * d.Observation.Employment + 12 * access +
                14 * (1 - living.ConsumptionPressure) + 14 * (1 - Unit(e.Housing.RentBurden)) + 6 * realIncome -
                16 * pollution - 8 * stress - 20 * d.Observation.Shortfall -
                (c.CivicAccess is { } controls ? 14 * controls.Malnutrition + 10 * controls.PowerShortage +
                    7 * controls.Exit + 8 * controls.Rationing * AccessModel.RationBurden(c) : 0));
            // JGSS measures current happiness and specific domains separately
            // from life satisfaction. Use it only after the fieldwork closed.
            var survey = _scenario.Civil?.Household(c.Id, date);
            if (survey != null) standard = .9 * standard + 5 * (survey.Nonfinancial + survey.Happiness);
            var standardShift = InterventionMarket.Residual(prior?.StandardShift, standard);
            standard += standardShift;
            var strata = Strata(c, e, standard, mobility);
            var emergency = c.Progress?.Course?.Sequence?.Stage ?? 0;
            var consumer = Ease(prior?.HouseholdConfidence, Score(50 - (emergency >= 2 ? 5 : 0) - 22 * civic.ReputationLoss + 85 * (e.AnnualWageGrowth ?? 0)
                - 65 * Math.Max(0, (e.Inflation ?? 0) - .03) - 20 * (living.ConsumptionPressure - .2)
                + .24 * (strata.Sum(g => g.Share * g.Approval) - 55)), .18);
            if (survey != null) consumer = .9 * consumer + 10 * survey.Finances;
            var firms = e.Industries.Sum(b => b.Small + b.Medium + b.Large);
            var entries = e.Industries.Sum(b => b.Opened - b.Closed) / Math.Max(1d, firms);
            var enterprise = Ease(prior?.BusinessConfidence, Score(50 - 34 * civic.ReputationLoss + 85 * ((e.AnnualGrowth ?? .025) - .025)
                + 140 * entries + .17 * (consumer - 50) - 22 * (e.Funding?.Stress ?? 0) + .1 * (administration - 55)), .14);
            var shift = prior?.GenerationShift ?? 0;
            var replacement = d.Ages.Children / (double)basis / 180;
            shift += replacement * ((d.Education - .55) * 28 + (urban - .5) * 8 - shift);

            var priority = stress > .48 ? "Water conservation" : living.Vulnerable > .4 ? "Household resilience" :
                enterprise < 43 ? "Business recovery" : administration < 48 ? "Service delivery" : d.Policy.Priority;
            var reason = priority switch
            {
                "Water conservation" => FormattableString.Invariant($"Water pressure reached {stress:P1}. Regional budgets prioritize water supply."),
                "Household resilience" => FormattableString.Invariant($"{living.Vulnerable:P0} of households have less than one month of expenses in reserve."),
                "Business recovery" => FormattableString.Invariant($"Business confidence is {enterprise:F1}/100. Firms are revising investment plans."),
                "Service delivery" => FormattableString.Invariant($"Administrative capacity is {administration:F1}/100. Implementation is constrained."),
                _ => d.Policy.Reason
            };
            var decision = prior?.DecisionId;
            if (prior?.Priority != priority)
            {
                var source = causes[c.Id].FirstOrDefault(x => x.Type is "cabinet_review" or "business_cycle" or "funding_squeeze");
                decision = FormattableString.Invariant($"{date:yyyyMMdd}/priority/{c.Id}");
                events.Add(new(decision, "national_priority", date, c.Id, null, priority, reason, source?.Id ?? d.Pressure?.CauseId));
            }
            var desk = negotiations.For(c.Id);
            var talks = desk.Summary();
            var memory = NationalPlanning.Remember(c.Id, prior?.Relations ?? [], date, world.Security, causes[c.Id], desk.Notes);
            var federation = world.Constitution?.Federations.FirstOrDefault(f => f.Members.Contains(c.Id));
            var lead = federation == null ? desk : negotiations.For(federation.Chair);
            var cooperation = Math.Min(.006, lead.Agenda.Sum(n => n is { Stage: "In force", Terms.Delay: 0 }
                ? n.Terms.Safeguard == AgreementPerformance.Verified ? .0025 : .003 : 0));
            var society = new Society(date, standard, administration, consumer, enterprise, Unit(urban), Unit(stress),
                Unit(stock), Unit(pollution), shift, mobility, local, strata, memory, talks, priority, reason,
                decision, 1 + (enterprise - 50) * .0014 + cooperation - .15 * civic.Risk +
                    .25 * civic.VentureCapital / Math.Max(.001, e.Industries.Sum(x => x.Investment)),
                1 + (consumer - 50) * .00055 - .054 * civic.Risk, civic)
            { Office = desk.Close(date), StandardShift = standardShift };
            if (reefWeight > 0) society = society with { ReefHealth = reefs / reefWeight };
            countries[i] = c with { Society = society };
        }
        security = disputes.Apply(security);
        return world with
        {
            Countries = countries.MoveToImmutable(),
            Regions = regions.MoveToImmutable(),
            Events = events.ToImmutable(),
            Forums = forums,
            Security = security
        };
    }

    private static ImmutableArray<SocialStratum> Strata(CountryState country, EconomicReport economy, double standard, double mobility)
    {
        var groups = economy.Households.Groups;
        var result = ImmutableArray.CreateBuilder<SocialStratum>(3);
        string[] names = ["Lower income", "Middle income", "Higher income"];
        for (var k = 0; k < names.Length; k++)
        {
            var start = k == 0 ? 0 : k == 1 ? 1 : 4;
            var count = k == 1 ? 3 : 1;
            double essentials = 0, buffer = 0;
            for (var j = start; j < start + count; j++)
            {
                essentials += groups[j].EssentialShare / count;
                buffer += groups[j].ReserveMonths / count;
            }
            var opportunity = Unit(mobility + (k - 1) * (1 - mobility) * .36);
            var target = Score(.56 * country.GovernmentSupport + .44 * standard + (opportunity - .5) * 10
                - 24 * Math.Max(0, essentials - .48) - 11 * Math.Max(0, 1 - buffer));
            if (country.Development?.Rural is { } access)
                target -= 22 * (1 - (k == 0 ? access.LowerCoverage : k == 1 ? access.MiddleCoverage : access.UpperCoverage));
            var approval = Ease(country.Society?.Strata[k].Approval, Score(target), .12);
            var fertility = Math.Clamp(1 + .09 * (1 - k) - .18 * Math.Max(0, essentials - .55)
                - .08 * Math.Max(0, 1 - buffer), .70, 1.25);
            result.Add(new(names[k], count / 5d, essentials, buffer, approval, opportunity, fertility));
        }
        return result.MoveToImmutable();
    }

    internal static double FamilyNeed(Community? old, double resources) =>
        resources * .012 * Math.Clamp((old?.StateBudget?.InformalWork ?? 0) + 2 * (old?.InformalHousing ?? 0), 0, 1);

    private Community CloseCommunity(RegionDefinition def, RegionState r, Community? old, DateOnly date, long residents,
        double administration, double delegation, Constituency? council, EconomicReport report, CountryState country, double conflict, bool coastal, WaterServices? networks, double gridCoverage, double transfer, double arrivals, IReadOnlySet<string>? occupied)
    {
        var a = r.Accounts!;
        var physical = _scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(def.Id);
        var surface = physical?.LandCover?.Shares;
        var waterArea = (surface?.GetValueOrDefault("Water") ?? 0) + (surface?.GetValueOrDefault("Wetland vegetation") ?? 0);
        var density = Math.Log10(1 + residents / Math.Max(1, def.AreaKm2));
        var attractionRate = Math.Clamp(.96 + .8 * (r.Employment - .86) + .4 * (r.EducationCoverage - .6)
            - .6 * Math.Max(0, report.Housing.RentBurden - .28), .2, 1.45);
        var economy = EconomicHistory.Emerging(country.Id);
        var inflow = economy == null ? 0 : Math.Clamp(arrivals / Math.Max(1, residents), 0, .03);
        var pace = (economy?.Urbanization / 12 ?? .00089) * attractionRate + .35 * inflow;
        var urban = old is null ? def.OpeningUrban ?? Unit(.07 + .22 * density)
            : Unit(old.Urban + Parameters(date.AddMonths(-1)).UrbanizationScale * pace * (1 - old.Urban));
        var industry = Unit(a.Production.Industry.ValueAdded / Math.Max(.001, a.Production.Gdp));
        var extraction = Unit(a.Production.Energy / Math.Max(.001, a.Production.Gdp));
        var focus = RegionalProfile.For(r.Id)?.Sector ?? ExporterProfile.LocalSector(r.Id) ?? (extraction > .2 ? "Energy" : industry > .32 ? "Manufacturing" :
            r.TourismOutput > .11 * r.NominalOutput ? "Tourism" : urban > .64 && r.EducationCoverage > .7 ?
                "Knowledge services" : density < 1.15 ? "Agriculture" : "Services");
        var strength = focus switch
        {
            "Energy" => extraction,
            "Manufacturing" => industry,
            "Knowledge services" => urban * r.EducationCoverage,
            "Agriculture" => 1 - urban,
            _ => 1 - industry
        };
        var cluster = Ease(old?.Cluster, Unit(.68 * strength + .32 * r.Employment), .025);
        var month = date.AddMonths(-1);
        var warming = (month.Year - _scenario.Start.Year) * .019 * (1 + Math.Abs(def.Latitude) / 160);
        var seasonal = Math.Cos((month.Month - (def.Latitude >= 0 ? 7 : 1)) * Math.PI / 6);
        var aridity = Math.Max(0, 1 - Math.Abs(Math.Abs(def.Latitude) - 26) / 15);
        var deficit = SeasonalClimate.RainDeficit(_scenario.EventSeed, _scenario.Start.Year, month, def,
            physical?.Climate?.Shares.GetValueOrDefault("Arid") ?? aridity);
        var rains = RuralProfile.Rains(country.Id, def);
        var rainfall = Math.Clamp(1 + RuralProfile.Season(rains, month.Month) + SeasonalClimate.Monsoon(_scenario.EventSeed, month, country.Id) + (RandomEventCalendar.Sample(_scenario.EventSeed, month, "rain", def.Id) - .5) * .85
            - .09 * seasonal - .045 * warming - deficit - (r.Hazard is { } h && h.Cause.Contains("/drought/", StringComparison.Ordinal) ? .55 * h.Water : 0), .22, 1.65);
        var supply = .65 + Math.Min(.28, waterArea * 4) - .23 * aridity;
        if (SouthernAfrica.Sacu(country.Id) || country.Id is "ZWE" or "ZMB" or "MOZ")
            supply *= .28 + .72 * gridCoverage;
        var island = IslandEconomy.For(country.Id);
        if (island != null)
            supply = Unit(supply - island.Atoll * (.10 + .20 * Math.Max(0, 1 - rainfall)));
        var visitors = RegionalBalance.VisitorLoad(a.Tourism, residents);
        var rent = report.Housing.RentBurden;
        var informal = economy == null ? 0 : Math.Clamp((old?.InformalHousing ?? .36 * urban * (1 - r.HealthCoverage))
            + (.5 * inflow + .45 * pace * (1 - urban)) * Unit(.65 + rent - r.Employment * .45)
            - (old?.Priority == "Housing" ? .002 : .0002) * (old?.Delivery ?? 0), 0, urban);
        var congestion = Unit(RegionalBalance.Congestion(r, residents) + .65 * informal);
        var visitorWater = visitors * (.42 + .18 * Math.Max(0, seasonal) + .25 * deficit);
        var use = .32 + .15 * industry + .12 * urban + .07 * seasonal + .04 * warming + visitorWater;
        var services = (r.HealthCoverage + r.EducationCoverage) / 2;
        // Network connections inform service access, independently of
        // rainfall and surface water. Unknown components retain the proxy.
        var drinking = country.Development?.Rural?.DrinkingWater;
        var connected = (services * 2 + (networks?.PublicSupply?.Share ?? drinking ?? services) +
            (networks?.Collection?.Share ?? services)) / 4;
        var advanced = EconomicHistory.Advanced(country.Id);
        // Equalization is already settled in public services. Show the locally
        // delegated part of the transfer without adding it to expenditure twice.
        var delegated = Unit(delegation / 100) * .48;
        var ownServices = a.Expenditure.LocalServices;
        var budget = Math.Max(0, a.Production.PublicServices - ownServices) * delegated + transfer + ownServices;
        var receipts = Math.Min(budget, ownServices + (advanced == null ? 0 : Math.Max(0, a.IncomeTax) * advanced.Devolution));
        if (advanced != null) transfer = a.ServiceEqualization * delegated;
        HomeAdministration? autonomy = null;
        if (HomeRule.Find(r.Id) is { } charter && charter.Parent == country.Id)
        {
            var grant = Math.Clamp(transfer, 0, budget);
            receipts = Math.Min(ownServices + Math.Max(0, a.IncomeTax), budget - grant);
            budget = receipts + grant;
            var blocked = residents == 0 || LocalElectionCalendar.Obstructed(occupied, r.Id,
                RegionalAuthority.Find(country.Institutions?.Government, r.Id));
            autonomy = HomeRule.Close(charter, r, country, date, old?.Autonomy, receipts, grant, budget, blocked);
        }
        StateBudget? ledger = null;
        if (country.Id == "CHE")
        {
            var own = Math.Clamp(receipts, 0, Math.Max(0, budget - transfer));
            var shared = Math.Max(0, budget - transfer - own);
            var debt = old?.StateBudget?.Debt ?? Math.Max(0, a.Production.Gdp) * 1.2;
            var interest = Math.Min(.1 * budget, debt * .0025);
            var repayment = Math.Min(.08 * budget, debt / 360);
            var borrowing = Math.Clamp((.98 - r.Employment) * budget, 0, Math.Max(0, 40 * budget - debt));
            budget = Math.Max(0, own + shared + transfer + borrowing - interest - repayment);
            ledger = new(own, shared, transfer, debt, borrowing, interest, repayment, debt + borrowing - repayment,
                budget, 0, 0, services);
            receipts = own;
        }
        if (country.Id is "BRA" or "ZAF")
        {
            // State liabilities to the federation cancel on consolidation. Debt service
            // and advances redistribute an existing appropriation inside government.
            var previous = old?.StateBudget;
            var jobs = Unit(.17 + .22 * (1 - industry) + .28 * (1 - r.Employment) +
                .14 * (1 - r.EducationCoverage) + .35 * informal - .11 * (old?.Delivery ?? .5));
            var informalWork = Ease(previous?.InformalWork, jobs, .055);
            var own = Math.Min(Math.Max(0, budget - transfer), Math.Max(0, .35 * a.IncomeTax + .45 * a.Production.ProductTaxes));
            var shared = budget - transfer - own;
            var openingDebt = previous?.Debt ?? Math.Max(0, a.Production.Gdp) * 12 * (.07 + .10 * urban);
            var interest = Math.Min(.24 * budget, openingDebt * (.005 + .25 * (report.ExportCycle?.Spread ?? 0) / 12));
            var repayment = Math.Min(openingDebt, Math.Min(.12 * budget, openingDebt / 300));
            var borrowing = Math.Min(Math.Max(0, 48 * budget - openingDebt),
                budget * Unit((1 - r.Employment) + informal + (old?.Stress ?? 0)) * .16);
            budget += borrowing - interest - repayment;
            var debt = openingDebt + borrowing - repayment;
            receipts = own;
            var coverage = Unit(.15 + .5 * services + .25 * (old?.Delivery ?? .5) - .2 * informal);
            var aid = Math.Min(a.Transfers, previous?.Coverage * FamilyNeed(old, def.MonthlyOutputMillions) ?? 0);
            informal = Math.Max(0, informal - .13 * aid / Math.Max(.001, def.MonthlyOutputMillions));
            ledger = new(own, shared, transfer, openingDebt, borrowing, interest, repayment, debt, budget,
                informalWork, aid, coverage);
        }
        var trend = advanced == null ? 0 : RegionalBalance.JobTransition(def, r, report,
            old?.EmploymentTrend ?? old?.EmploymentShift ?? 0);
        var shift = trend;
        var delivery = Ease(old?.Delivery, Unit(.48 * administration / 100 + .32 * (council?.Authority ?? 65) / 100 +
            .2 * connected - .3 * (r.District?.Movement?.ControlLoss ?? 0) - .22 * informal + .12 * transfer / Math.Max(.001, a.Production.PublicServices)), .09);
        if (RegionalAuthority.Find(country.Institutions?.Government, r.Id) is { } authority)
        {
            // The local budget is a view into the same government purchases.
            // Contested areas still have a share of services provided by the centre.
            delivery = Unit(delivery + authority.Control * (authority.Capacity - delivery));
        }
        if (ledger != null)
            delivery = Unit(delivery + .04 * ledger.Coverage - .06 * ledger.InformalWork -
                .12 * ledger.Interest / Math.Max(.001, budget));
        if (country.Id == "JPN" && RegionalProfile.For(r.Id) is { Farm: not null } profile)
        {
            var decline = Math.Clamp(1 - residents / (double)Math.Max(1, def.Population), 0, .45);
            var excess = Math.Max(0, (r.Housing?.Vacancy ?? 0) - .12);
            delivery = Unit(delivery - .012 * decline - .008 * excess);
            shift = Math.Clamp(shift + .05 * profile.AnnualPopulationTrend - .001 * decline, -.12, .12);
        }
        var operating = old == null ? 0 : delivery * Unit(old.LocalBudget / Math.Max(.001, a.Production.PublicServices));
        var waterEffort = old?.Priority == "Water" ? operating : 0;
        var drought = SeasonalClimate.NextDroughtStress(old?.DroughtStress ?? 0, rainfall, waterEffort);
        var residual = Unit((drought - .15) / .85);
        var water = Unit((old?.Water ?? supply) * .86 + .14 * (supply * rainfall - use + .43) + .055 * waterEffort - .35 * (r.Hazard?.Water ?? 0));
        var stress = Unit(Math.Max(0, (.58 - water) * 1.8) + .4 * residual + .35 * visitorWater);
        var resources = Math.Max(0, (old?.Resources ?? 1) - (.00065 * extraction + .00008 * industry));
        // Total treatment includes independent systems. Urban treatment alone
        // is a lower bound where no all-systems figure is available.
        var treated = networks?.Treated?.Share ?? networks?.UrbanTreatment?.Share ?? 0;
        var treatment = Math.Min(treated, networks?.Tertiary?.Share ?? 0);
        var urbanLoad = .22 * urban * (1 - .5 * treated - .25 * treatment);
        var resilience = CivicExposure.Region(country, r, old?.Resilience, date, _scenario.EventSeed, conflict, coastal,
            rainfall, delivery, budget, treated, old?.Stress ?? stress, gridCoverage) with
        { Congestion = congestion, VisitorWater = visitorWater };
        var pressure = Math.Clamp(((Exposure.For(country.Id).Stress ?? 0) - .2) / 1.2, 0, 1);
        stress = Unit(stress + .45 * pressure + .45 * (1 - resilience.Groundwater) -
            resilience.Recycling - resilience.Irrigation - resilience.Desalination * r.EnergyCoverage * gridCoverage);
        if (r.RuralLand is { } district)
        {
            var land = district.Land;
            var draw = Unit(land.Water / Math.Max(1, land.Area * 120));
            var loss = land.BaseWoods > 0 ? Unit(1 - land.Woods / land.BaseWoods) : 0;
            resilience = resilience with { Groundwater = Unit(resilience.Groundwater - .0015 * draw * stress) };
            stress = Unit(stress + .05 * draw + .04 * loss);
            shift -= RegionalBalance.FarmHiringLoss(district.Farm, a.LaborForce ?? 0);
        }
        var waterStressShift = InterventionMarket.Residual(old?.WaterStressShift, stress, 1);
        stress += waterStressShift;
        var pollution = Ease(old?.Pollution, Unit(industry * .68 + extraction * .36 + urbanLoad - .17 * delivery), .03);
        var priority = stress > .32 || drought > .45 ? "Water" : r.HealthCoverage < .75 ? "Health" :
            r.EducationCoverage < .8 ? "Education" : report.Housing.RentBurden > .3 ? "Housing" : "Local economy";
        var attraction = Unit(.34 * urban + .35 * r.Employment + .18 * cluster + .13 * delivery - .12 * pollution -
            .13 * stress + (old?.Priority == "Housing" ? operating * .13 : 0));
        var irrigation = IrrigationModel.Coverage(r, country.Id);
        var harvestFactor = IrrigationModel.LocalHarvest(rainfall, stress, warming, residual,
            irrigation, resilience.IrrigationShortage, resilience.Groundwater);
        // A productivity gap can close when local services and education support adoption.
        var catchUp = RegionalProfile.For(r.Id) == null ? 0 :
            Math.Clamp(1 - def.OpeningTechnology, 0, .6) * (delivery + r.EducationCoverage - 1.1) * .04;
        var connections = country.Development?.Rural?.Electricity ?? 1;
        var productivity = Math.Clamp(1 + catchUp - .006 * (1 - connections) * industry - .024 * congestion + (old?.Priority switch
        {
            "Local economy" => .007 * operating,
            "Education" => .006 * operating * (1 - r.EducationCoverage),
            "Health" => .006 * operating * (1 - r.HealthCoverage),
            _ => 0
        }) + .009 * (cluster - .5) + .008 * (delivery - .58) - .005 * pollution -
            .013 * stress - .08 * (1 - resources) * extraction, .94, 1.02);
        double? reef = null;
        if (island != null)
        {
            var health = old?.ReefHealth ?? .9;
            var heat = Math.Max(0, warming + .15 * seasonal - .18);
            reef = Unit(health + .024 * (1 - health) * delivery -
                .004 * pollution - .005 * visitors * (1 - treated) - .012 * heat);
        }
        // Only the extra pull from an intervention fades. Local employment,
        // amenities and unrest still determine the underlying destination score.
        var normal = attraction * (1 - .38 * resilience.Risk);
        var shiftInPull = InterventionMarket.Residual(old?.AttractionShift, normal, 1);
        return new(urban, focus, cluster, warming, rainfall, water, stress, resources, pollution, budget, priority,
            delivery, normal + shiftInPull, harvestFactor,
            productivity * (1 - .08 * resilience.Risk), NextDryMonths(old?.DryMonths ?? 0, rainfall), drought, resilience, reef)
        {
            StateBudget = ledger,
            Autonomy = autonomy,
            FederalTransfer = transfer,
            InformalHousing = informal,
            LocalReceipts = receipts,
            EmploymentShift = shift,
            EmploymentTrend = advanced != null && shift != trend ? trend : null,
            AttractionShift = shiftInPull,
            WaterStressShift = waterStressShift
        };
    }

    internal static int NextDryMonths(int previous, double rainfall) => rainfall < .9 ? Math.Min(12, previous + 1) : 0;

    private static double Unit(double value) => Math.Clamp(value, 0, 1);
    private static double Score(double value) => Math.Clamp(value, 0, 100);
    private static double Ease(double? prior, double target, double speed) => prior is { } p ? p + (target - p) * speed : target;
}
