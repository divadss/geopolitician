using WorldSim.Core;

namespace WorldSim.Cli;

// Audit-only flows cover the twelve settlements February ... January. Annual
// dictionaries are detached on close, so subsequent months cannot mutate samples.
// January checkpoints already include all closed panels and need no extra state.
internal sealed class DomainAudit(SecurityState opening, DateOnly openingDate)
{
    // previous in the daily loop is only one day old. Retain the last settlement
    // of the cumulative death ledger, including when resuming a January checkpoint.
    private IReadOnlyDictionary<string, long>? _priorDeaths = opening.ServiceDeathsByResidence;
    // The first day's fighting can occur after LastMonthDeaths was closed.
    // Compare the same two population snapshots as the worldwide identity.
    private Dictionary<string, long> _priorCivilian = CivilianTotals(opening);
    private static Dictionary<string, long> CivilianTotals(SecurityState security) =>
        (security.CivilianCasualties ?? []).ToDictionary(x => x.RegionId, x => x.Deaths);
    private static readonly string[] FuelNames = ["oil", "gas", "coal", "products"];
    private Dictionary<string, Dictionary<string, double>> _countries = [];

    private Dictionary<string, double> Get(string id)
    {
        if (!_countries.TryGetValue(id, out var row)) _countries.Add(id, row = []);
        return row;
    }

    private static void Add(Dictionary<string, double> row, string key, double value = 1) =>
        row[key] = row.GetValueOrDefault(key) + value;

    internal static bool Domestic(WorldState world, WorldEvent item) =>
        world.Security!.Disputes.Any(d => d.DomesticOpposition is not null &&
            (d.Chronicle?.FirstContact ?? d.WarSince) == world.Date &&
            item.Id.EndsWith("-" + d.Id, StringComparison.Ordinal));

    private static bool Election(WorldEvent item) =>
        item.Type is "general_election" or "executive_election" or "constitutional_poll";

    // Fiscal settlements dated 1 January close December. A takeover,
    // a court decision or a ballot dated 1 January belongs to the new year.
    // Read precisely that day's state again when resuming a January snapshot.
    internal void OpenYear(WorldState world)
    {
        if (world.Date is not { Day: 1, Month: 1 }) return;
        foreach (var e in world.Events)
            if (Election(e)) Add(Get(e.CountryId), "elections");
        foreach (var c in world.Countries)
            if (c.Institutions?.Government is { } order) PoliticalEvents(c, order, world.Date);
    }

    private void PoliticalEvents(CountryState c, RegimeState order, DateOnly on)
    {
        if (RegimeState.TookPower(c, on)) Add(Get(c.Id), "coups");
        for (var i = order.History.Length - 1; i >= 0; i--)
        {
            var change = order.History[i];
            if (change.Date != on) break;
            var key = change.Reason switch
            {
                "Coup attempt defeated" or Simulation.SecurityIntervention.Defeat => "failedCoups",
                "Revolutionary government formed" => "revolutions",
                "Central authority collapsed" => "collapses",
                _ => null
            };
            if (key != null) Add(Get(c.Id), key);
        }
    }

    internal void Day(WorldState world)
    {
        foreach (var e in world.Events)
        {
            var key = e.Type switch
            {
                _ when Election(e) && world.Date is not { Day: 1, Month: 1 } => "elections",
                "war_opened" => Domestic(world, e) ? "civilStarts" : "warStarts",
                "war_renewed" => "renewals",
                "tariff_dispute" => "tariffActions",
                "hybrid_exposed" => "hybridExposed",
                "pandemic" => "pandemic",
                "travel_controls" => "travel_controls",
                "diplomatic_severed" => "diplomatic_severed",
                "diplomatic_restored" => "diplomatic_restored",
                "assets_frozen" => "assets_frozen",
                "payment_controls" => "payment_controls",
                "chip_shortage" => "chip_shortage",
                "digital_failure" => "digital_failure",
                "utility_failure" => "utility_failure",
                "cable_failure" => "cable_failure",
                "mission_escort" => "mission_escort",
                "mission_peace" => "mission_peace",
                "mission_coalition" => "mission_coalition",
                "network_branch" => "network_branch",
                "international_attack" => "international_attack",
                "proclaimed_state" => "proclaimed_state",
                "sea_raid" => "sea_raid",
                "foreign_withdrawal" => "foreign_withdrawal",
                "border_deal" => "border_deal",
                "water_treaty" => "water_treaty",
                "river_crisis" => "river_crisis",
                "payment_area" => "payment_area",
                "disaster_damage" => "disasters",
                "health_crisis" => "healthCrises",
                "currency_crisis" => "currencyCrises",
                "funding_squeeze" => "creditSqueezes",
                _ => null
            };
            if (key != null) Add(Get(e.CountryId), key);
        }
        if (world.Security is not { } security) return;
        foreach (var d in security.Disputes)
        {
            if (d.PeaceOn != world.Date || d.Chronicle?.FirstContact is not { } since || !d.WarStartKnown) continue;
            // Opening wars can have contact before the first simulated day.
            if (d.WarSince is { } start && start <= openingDate) since = start;
            // Each completed war has exactly one reporting side.
            var row = Get(d.Initiator ?? d.SideA);
            Add(row, "completedWars");
            Add(row, "durationDays", 1 + world.Date.DayNumber - since.DayNumber);
            if (d.Chronicle?.Agreement != null) Add(row, "treaties");
        }
        foreach (var result in NuclearOutcome.On(security, world.Date))
        {
            var row = Get(result.Actor);
            Add(row, result.Confirmed ? "nuclearUse" : "nuclearStopped");
            if (result.Confirmed && result.Stopped > 0) Add(row, "nuclearPartial");
            if (result.Breach) Add(row, "nuclearBreaches");
        }
        foreach (var force in security.Defense)
            if (force.Sustainment is { LostToday.Tons: > 0 } book && book.On == world.Date)
                Add(Get(force.CountryId), "ammunitionLost", book.LostToday.Tons);
        foreach (var record in security.StrategicHistory ?? [])
        {
            if (record.Incident.On != world.Date || record.Incident.Kind == StrategicIncidentKind.NuclearUse) continue;
            var row = Get(record.Incident.CountryId);
            Add(row, "bombardments");
            if (record.AirRaid is { } air)
            {
                Add(row, "airCommitted", air.Committed);
                Add(row, "airIntercepted", air.Intercepted);
            }
        }
    }

    internal void Month(Scenario scenario, WorldState previous, WorldState world, IReadOnlyDictionary<string, long> presence)
    {
        var security = world.Security!;
        var forces = security.Defense.ToDictionary(f => f.CountryId);
        var quotes = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var prior = previous.Countries.ToDictionary(c => c.Id);
        var yearEnd = world.Date.Month == 1;
        var regions = yearEnd ? world.Regions.ToDictionary(r => r.Id) : null;
        var conflicts = yearEnd ? new ConflictIndicators(security, world.Date) : null;
        var governments = yearEnd ? world.Countries.ToDictionary(c => c.Id) : null;
        var rates = yearEnd ? scenario.Countries.ToDictionary(c => c.Id, c => quotes[c.CurrencyId]) : null;
        var research = world.Technology?.Countries.ToDictionary(x => x.CountryId);
        long Losses(string region) => (security.ServiceDeathsByResidence?.GetValueOrDefault(region) ?? 0)
            - (_priorDeaths?.GetValueOrDefault(region) ?? 0);
        var victims = CivilianTotals(security);
        foreach (var (index, c) in world.Countries.Index())
        {
            if (c.Development is not { } d) continue;
            var def = scenario.Countries[index];
            var r = Get(c.Id);
            var o = d.Observation;
            Add(r, "months");
            Add(r, "externalGrants", (c.Budget?.ExternalGrantsPaid ?? 0) / quotes[def.CurrencyId]);
            Add(r, "nominalGdp", o.NominalOutputUsd);
            Add(r, "realGdp", o.RealOutputUsd);
            Add(r, "personMonths", o.Population);
            Add(r, "civilianLosses", def.Regions.Sum(x =>
                victims.GetValueOrDefault(x.Id) - _priorCivilian.GetValueOrDefault(x.Id)));
            Add(r, "militaryLosses", def.Regions.Sum(x => Losses(x.Id)));
            if (c.Safety?.Months.LastOrDefault() is { } safety && safety.Published == world.Date &&
                safety.IntentionalHomicideVictims is { } homicides)
            {
                Add(r, "homicides", homicides);
                Add(r, "crimeMonths");
            }
            if (c.Institutions?.Government is { } order)
            {
                if (order.Suspended && (c.NextElection != DateOnly.MaxValue || c.ExecutiveCycle != null))
                    throw new InvalidDataException($"Election during suspension {c.Id} {world.Date}");
                if (!yearEnd) PoliticalEvents(c, order, world.Date);
                if (order.Authority == RegimeState.Junta) Add(r, "juntaMonths");
                if (order.Authority == RegimeState.Interim) Add(r, "interimMonths");
                if (order.StrikeMonths > 0) Add(r, "strikeMonths");
                if (prior.GetValueOrDefault(c.Id)?.Institutions?.Government is { } old && old.Level != order.Level)
                    Add(r, "regimeChanges");
                if (world.Date.Month == 12)
                {
                    var level = order.Level switch
                    {
                        RegimeState.Closed => 0,
                        RegimeState.Restricted => 1,
                        RegimeState.Electoral => 2,
                        RegimeState.Liberal => 3,
                        _ => -1
                    };
                    if (level >= 0) r["politicalRights"] = level;
                }
            }
            if (world.Power?.Countries.GetValueOrDefault(c.Id) is { } p)
            {
                Add(r, "gridMonths");
                Add(r, "powerImports", p.Imports);
                Add(r, "powerExports", p.Exports);
                Add(r, "powerUsed", p.Used);
                Add(r, "powerDemand", p.Demand);
                Add(r, "powerUnserved", p.Unserved);
                Add(r, "cleanTwh", p.Plants.Skip(3).Sum(g => g.Output));
                foreach (var (fuel, name) in p.Fuels.Zip(FuelNames))
                {
                    Add(r, name + "Production", fuel.Production);
                    Add(r, name + "Imports", fuel.Imports);
                    Add(r, name + "Exports", fuel.Exports);
                    Add(r, name + "Shortage", fuel.Demand - fuel.Used);
                }
                r["powerPrice"] = p.Price;
                r["energyPoverty"] = p.Poverty;
                r["independence"] = p.Independence;
            }
            if (forces.TryGetValue(c.Id, out var force))
            {
                var rate = quotes[def.CurrencyId];
                if (force.LastMonthlySpending is { } spending)
                {
                    Add(r, "militarySpending", spending / rate);
                    Add(r, "defenseMonths");
                }
                Add(r, "movementSpending", (force.Travel?.LastMonth.Total ?? 0) / rate);
                Add(r, "logisticsSpending", (force.DeploymentSupply?.LastMonthSpending ?? 0) / rate);
                var air = force.Composition?.Services.FirstOrDefault(b => b.Plan.Branch == MilitaryBranch.Air);
                if (air?.Spent is { } spent) Add(r, "airSpending", spent / rate);
                if (force.Composition?.Services.FirstOrDefault(b => b.Plan.Branch == MilitaryBranch.Navy)?.Spent is { } navy)
                    Add(r, "navalSpending", navy / rate);
                if (yearEnd)
                {
                    r["readiness"] = force.Readiness;
                    if (air?.Plan.Personnel is { } staff) r["airPersonnel"] = staff;
                    var fleet = EquipmentRoster.DetailedAt(scenario.Security!, force.CountryId, world.Date, force)
                        .Concat(EquipmentRoster.PurchasesAt(force, world.Date))
                        .Where(x => x.Category == EquipmentCategory.Aircraft && x.Count.HasValue).ToArray();
                    if (fleet.Length > 0) r["aircraft"] = fleet.Sum(x => x.Count!.Value);
                    else if (air?.Plan.Aircraft is { } aircraft) r["aircraft"] = aircraft;
                    r["movingFormations"] = force.Composition?.Formations?.Count(f => f.Movement != null) ?? 0;
                    r["fleets"] = force.Navy?.Fleets.Length ?? 0;
                }
            }
            if (!yearEnd) continue;
            r["gdp"] = 12 * o.NominalOutputUsd;
            r["area"] = def.Regions.Sum(x => (double)x.AreaKm2);
            r["investment"] = d.InvestmentShare;
            r["education"] = d.Education;
            r["health"] = d.Health;
            r["innovation"] = d.Innovation;
            if (world.International?.Chips is { } plants)
                r["chipCapacity"] = 100 * (plants.FirstOrDefault(p => p.Country == c.Id)?.Share ?? 0);
            if (research?.GetValueOrDefault(c.Id) is { } technology)
            {
                r["researchShare"] = 100 * technology.LastResearchShare;
                r["industryKnowledge"] = technology.Knowledge.Industry;
                r["servicesKnowledge"] = technology.Knowledge.Services;
            }
            r["milestones"] = d.Milestones.Length;
            r["debtUsd"] = o.DebtUsd;
            System.Collections.Immutable.ImmutableArray<string> members = [c.Id];
            var since = FiscalIndicators.ComparableSince(world, members, default);
            var budget = FiscalIndicators.Measure(members, governments!, rates!, since, world.Date);
            if (budget.MonthlyBalance is { } monthly) r["monthlyBalance"] = 100 * monthly;
            if (budget.FiscalBalance is { } annual) r["fiscalBalance"] = 100 * annual;
            if (budget.PublicRevenue is { } receipts) r["publicRevenue"] = 100 * receipts;
            if (budget.OverdueBills is { } overdue) r["overdueBills"] = 100 * overdue;
            var (wars, borderPressure) = conflicts!.For(members);
            if (wars.HasValue) r["warCount"] = wars.Value;
            if (borderPressure.HasValue) r["borderPressure"] = borderPressure.Value;
            if (d.Rural is { } rural)
            {
                if (rural.Electricity is { } electricity) r["electricityAccess"] = electricity;
                if (rural.DrinkingWater is { } water) r["drinkingWater"] = water;
            }
            if (c.Society is { } social)
            {
                r["urban"] = social.Urban;
                r["pollution"] = social.Pollution;
                r["livingStandard"] = social.LivingStandard;
                r["businessConfidence"] = social.BusinessConfidence;
                r["administration"] = social.Administration;
            }
            if (c.PublicAffairs?.Recreation is { } recreation)
            {
                r["cultureAccess"] = recreation.Culture;
                r["sportStrength"] = recreation.SportStrength;
                r["sportParticipation"] = recreation.Participation;
                r["softPower"] = recreation.SoftPower;
            }
            if (c.EconomyReport is { } economy) r["inequality"] = economy.Households.Gini;
            if (c.Progress?.Review?.Affairs?.History.LastOrDefault() is { } pressure) r["crisisPressure"] = pressure.Score;
            if (c.Politics is { } politics)
            {
                r["corruption"] = politics.Power.Corruption;
                r["turnout"] = politics.Turnout;
                r["parties"] = politics.Parties.Length;
                r["admitted"] = politics.Parties.Count(x => x.Admitted);
                r["legitimacy"] = politics.Power.Legitimacy;
            }
            if (security.Intelligence?.FirstOrDefault(x => x.CountryId == c.Id) is { } service)
                r["intelligence"] = service.Quality;
            r["pacts"] = (security.DefensePacts ?? []).Count(x => x.DissolvedOn == null && x.Members.Contains(c.Id));
            var relations = security.Disputes.Where(x => x.DomesticOpposition == null &&
                (x.SideA == c.Id || x.SideB == c.Id)).ToArray();
            r["hostilePairs"] = relations.Count(x => Math.Min(x.AttitudeA, x.AttitudeB) <= -35);
            r["activeMandates"] = relations.Count(x => x.WarSince != null && x.PeaceOn == null);
            r["activeWars"] = relations.Count(x => x.PeaceOn == null && (x.Chronicle?.FirstContact != null ||
                x.WarSince <= openingDate && ConflictHistory.UnderwayAtOpening(x.WarSince, openingDate,
                    scenario.Security?.Disputes.FirstOrDefault(d => d.Id == x.Id))));
            r["sanctions"] = (security.Measures ?? []).Count(x => x.Restriction.Target == c.Id &&
                x.Restriction.BackedFrom <= world.Date && x.Restriction.EndsOn > world.Date);
            Regions(def, regions!, presence, r);
        }
        _priorDeaths = security.ServiceDeathsByResidence;
        _priorCivilian = victims;
    }

    private static void Regions(CountryDefinition country, Dictionary<string, RegionState> states,
        IReadOnlyDictionary<string, long> presence, Dictionary<string, double> row)
    {
        var areas = country.Regions.Select(d => (State: states[d.Id],
            Population: Math.Max(0d, d.Population + presence.GetValueOrDefault(d.Id)))).Where(a => a.Population > 0).ToArray();
        if (areas.Length == 0) return;
        var total = areas.Sum(a => a.Population);
        row["satisfaction"] = areas.Sum(a => a.State.Satisfaction * a.Population) / total;
        row["regions"] = areas.Length;
        if (areas.Length < 2) return;
        foreach (var (key, values) in new Dictionary<string, double[]>
        {
            ["regionOutput"] = areas.Select(a => a.State.RealOutput / a.Population).ToArray(),
            ["regionHealth"] = areas.Select(a => a.State.HealthCoverage).ToArray(),
            ["regionEducation"] = areas.Select(a => a.State.EducationCoverage).ToArray(),
            ["regionJobs"] = areas.Select(a => a.State.Employment).ToArray()
        })
        {
            var mean = areas.Select((a, i) => a.Population * values[i]).Sum() / total;
            if (mean > 0) row[key] = Math.Sqrt(areas.Select((a, i) =>
                a.Population * Math.Pow(values[i] - mean, 2)).Sum() / total) / mean;
        }
    }

    internal Dictionary<string, Dictionary<string, double>> CloseYear(WorldState january)
    {
        var completed = _countries;
        _countries = [];
        OpenYear(january);
        return completed;
    }
}
