using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictRecoveryCalendar(Scenario scenario, SecurityDefinition definition, Func<DateOnly, CalibrationParameters>? tuning = null)
{
    private readonly RegionalServicePolicies _regional = new(scenario, definition);
    private readonly Dictionary<string, int> _home = scenario.Countries.SelectMany((country, index) =>
        country.Regions.Select(region => (region.Id, index))).ToDictionary(item => item.Id, item => item.index);
    private readonly Dictionary<string, long> _population = scenario.Countries.SelectMany(country => country.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<HistoricalYearCalibration>> _history = scenario.Countries
        .Where(country => country.Historical is { Count: > 0 }).SelectMany(country => country.Regions.Select(region => (region.Id, History: country.Historical!)))
        .ToDictionary(item => item.Id, item => item.History, StringComparer.Ordinal);

    public SecurityState CountServiceLosses(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        MigrationState? migration, List<ServiceChange>? changes = null)
    {
        var rules = definition.ServiceLosses ?? [];
        var overseas = state.Disputes.Where(d => d.PeaceOn == null && d.Campaign is { Engaged.Length: > 0 })
            .SelectMany(d => d.Campaign!.Engaged.Select(id => (Country: id, Campaign: d.Campaign.Id)))
            .ToDictionary(x => x.Country, x => x.Campaign);
        if (state.BattleUpdates.IsDefaultOrEmpty && overseas.Count == 0) return state;
        var additional = _regional.Additional(state).Concat(overseas.Keys.Select(country => _regional.Fallback(country, "")));
        var defense = state.Defense.ToBuilder();
        var losses = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        var cohorts = state.ServiceRecovery;
        var serviceDeaths = state.ServiceDeathsByResidence;
        Dictionary<string, long>? presence = null;
        var recorded = false;
        foreach (var rule in rules.Concat(additional))
        {
            var remote = rule.RegionId.Length == 0;
            var participation = remote ? [] : state.BattleUpdates.Where(day => day.RegionId == rule.RegionId && day.Calculation is not null)
                .SelectMany(day => day.Participation ?? []).Where(item => item.CountryId == rule.CountryId).ToArray();
            if (!remote && participation.Length == 0) continue;
            var force = defense.FirstOrDefault(item => item.CountryId == rule.CountryId);
            if (force?.Composition is not { } composition || force.ActivePersonnel is not { } active) continue;
            var groups = ArmyFormations.For(composition).ToBuilder();
            var limit = rule.PersonnelPerActiveDay;
            if (remote)
            {
                var exposed = groups.Where(g => g.Mission?.BattleId == overseas[rule.CountryId] &&
                    g.Mission.Lift?.Arrived == true).Sum(g => g.Personnel);
                limit = (int)Math.Floor(Math.Sqrt(exposed / 2500d) + RandomEventCalendar.Sample(scenario.EventSeed,
                    date, "overseas-recovery", rule.CountryId));
            }
            else if (scenario.Id == "world-2000" && rule.Recovery?.EstimatedFatalShare != null)
            {
                var intensity = state.BattleUpdates.Where(u => u.RegionId == rule.RegionId).Max(u => (int)(u.Intensity ?? BattleIntensity.Quiet));
                var scale = Math.Clamp(Math.Sqrt(active / 25000d), .4, 6);
                var estimate = scale * intensity * intensity * 1.6;
                limit = (int)Math.Floor(estimate + RandomEventCalendar.Sample(scenario.EventSeed, date, rule.RegionId, rule.CountryId));
            }
            var eligibleLosses = !remote && participation.All(item => item.DeployedPersonnel.HasValue)
                ? Math.Min(limit, participation.Sum(item => item.DeployedPersonnel!.Value))
                : limit;
            var lost = RemovePersonnel(groups, rule.Branch, rule.RegionId, eligibleLosses, includeMoving: false,
                campaign: remote ? overseas[rule.CountryId] : null);
            if (lost == 0) continue;
            var stationed = ArmyFormations.Apply(composition, groups, date);
            defense[defense.IndexOf(force)] = force with
            {
                ActivePersonnel = active - lost,
                Composition = ChangeServicePersonnel(stationed, rule.Branch, -lost)
            };
            var key = (rule.CountryId, rule.Branch);
            var old = losses.GetValueOrDefault(key) ?? new(rule.CountryId, rule.Branch, 0, date);
            var account = old with { PersonnelUnavailable = old.PersonnelUnavailable + lost, LastRecordedOn = date };
            const string type = "military_casualties_recorded";
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{rule.CountryId}-{rule.RegionId}-{rule.Branch}");
            var explanation = FormattableString.Invariant($"{lost:N0} personnel became unavailable for active duty.");
            if (rule.Recovery is { } recovery)
            {
                presence ??= DisplacementLedger.PresenceChanges(state, migration);
                var residence = recovery.ResidentRegionId;
                var residents = Math.Max(0, _population[residence] + presence.GetValueOrDefault(residence) - 1);
                var expectedDeaths = recovery.EstimatedFatalShare is { } share ? lost * Math.Min(1, share * CalibrationParameters.AtClose(tuning, date, scenario.Start).FatalityScale) + old.FatalRemainder : recovery.DeathsPerActiveDay;
                var deaths = (int)Math.Min(residents, Math.Min(lost, Math.Floor(expectedDeaths)));
                // Mutually exclusive cases. Existing saves have only medical cohorts.
                var survivors = lost - deaths;
                var missing = 0;
                var captive = 0;
                if (scenario.GlobalCalibration)
                {
                    for (var n = 0; n < survivors; n++)
                    {
                        var status = RandomEventCalendar.Sample(scenario.EventSeed, date, "service-status", $"{id}/{n}");
                        if (status < .025) missing++;
                        else if (status < .045) captive++;
                    }
                    Register("missing", missing, 30);
                    Register("captive", captive, 180);
                }
                var injured = survivors - missing - captive;
                void Register(string status, int count, int delay)
                {
                    if (count == 0) return;
                    var due = date.AddDays(Math.Min(delay, DateOnly.MaxValue.DayNumber - date.DayNumber));
                    cohorts = (cohorts ?? []).Add(new(id, rule.CountryId, residence, rule.Branch, due,
                        count, count, 0, 0, status));
                }
                changes?.Add(new(rule.CountryId, rule.RegionId, remote ? overseas[rule.CountryId] : null, deaths, injured));
                if (deaths > 0)
                {
                    serviceDeaths ??= ImmutableDictionary<string, long>.Empty;
                    serviceDeaths = serviceDeaths.SetItem(residence, serviceDeaths.GetValueOrDefault(residence) + deaths);
                    presence[residence] = presence.GetValueOrDefault(residence) - deaths;
                }
                var returnCredit = injured * recovery.ReturnToServiceShare + old.ReturnRemainder;
                var returnRemainder = old.ReturnRemainder;
                if (injured > 0)
                {
                    var eligible = recovery.EstimatedFatalShare.HasValue
                        ? (int)Math.Floor(returnCredit)
                        : (int)Math.Round(returnCredit, MidpointRounding.AwayFromZero);
                    if (recovery.EstimatedFatalShare.HasValue) returnRemainder = returnCredit - eligible;
                    var due = date.AddDays(Math.Min(recovery.RecoveryDays, DateOnly.MaxValue.DayNumber - date.DayNumber));
                    var disability = 0;
                    if (scenario.GlobalCalibration)
                    {
                        var probability = Math.Clamp(.1 + recovery.RecoveryDays / 450d, .1, .6);
                        for (var n = eligible; n < injured; n++)
                            if (RandomEventCalendar.Sample(scenario.EventSeed, date, "service-disability", $"{id}/{n}") < probability)
                                disability++;
                    }
                    cohorts = (cohorts ?? []).Add(new(id, rule.CountryId, residence, rule.Branch, due,
                        injured, eligible, recovery.MonthlyVeteranBenefitMillions, recovery.VeteranBenefitMonths,
                        DisabilityCases: disability));
                }
                account = account with
                {
                    Missing = old.Missing + missing,
                    Captive = old.Captive + captive,
                    FatalRemainder = expectedDeaths - Math.Floor(expectedDeaths),
                    ReturnRemainder = returnRemainder,
                    Deaths = (old.Deaths ?? 0) + deaths,
                    Injuries = (old.Injuries ?? 0) + injured,
                    Recovering = (old.Recovering ?? 0) + injured,
                    ReturnedToService = old.ReturnedToService ?? 0,
                    ReturnedToCivilianLife = old.ReturnedToCivilianLife ?? 0
                };
                explanation = FormattableString.Invariant($"{deaths:N0} died and {injured:N0} entered recovery.");
                if (missing + captive > 0) explanation += FormattableString.Invariant($" Missing {missing:N0}, captive {captive:N0}.");
            }
            losses[key] = account;
            recorded = true;
            events.Add(new(id, type, date, rule.CountryId, remote ? null : rule.RegionId,
                "Military casualties recorded", explanation, null));
        }
        return recorded ? state with
        {
            Defense = defense.ToImmutable(),
            ServiceLosses = [.. losses.Values],
            ServiceRecovery = cohorts,
            ServiceDeathsByResidence = serviceDeaths
        } : state;
    }

    public static SecurityState AdvanceServiceRecovery(SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.ServiceRecovery is not { IsEmpty: false } cohorts || !cohorts.Any(item => item.DueOn <= date)) return state;
        var forces = state.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var accounts = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        var remaining = ImmutableArray.CreateBuilder<ServiceRecoveryCohort>();
        var benefits = state.VeteranBenefits;
        foreach (var cohort in cohorts)
        {
            if (cohort.DueOn > date)
            {
                remaining.Add(cohort);
                continue;
            }
            var force = forces[cohort.CountryId];
            var returning = 0;
            if (countries[cohort.CountryId].Institutions?.HasState != false &&
                force.Composition is { } composition && force.ActivePersonnel is { } active)
            {
                returning = Math.Min(cohort.EligibleForService, int.MaxValue - active);
                if (returning > 0)
                    forces[cohort.CountryId] = force with
                    {
                        ActivePersonnel = active + returning,
                        Composition = ChangeServicePersonnel(composition, cohort.Branch, returning) with
                        {
                            UnassignedPersonnel = composition.UnassignedPersonnel + returning
                        }
                    };
            }
            var discharged = cohort.Personnel - returning;
            if (discharged > 0 && cohort is { MonthlyBenefitMillions: > 0, BenefitMonths: > 0 } && date.Year < 9999)
            {
                var first = new DateOnly(date.Year, date.Month, 1).AddMonths(1);
                var lastMonth = Math.Min(cohort.BenefitMonths, (9999 - first.Year) * 12 + 12 - first.Month);
                if (lastMonth > 0)
                    benefits = (benefits ?? []).Add(new(cohort.CountryId, first, first.AddMonths(lastMonth),
                        discharged, cohort.MonthlyBenefitMillions));
            }
            var key = (cohort.CountryId, cohort.Branch);
            var account = accounts[key];
            accounts[key] = account with
            {
                Recovering = account.Recovering - (cohort.Status == "recovery" ? cohort.Personnel : 0),
                Missing = account.Missing - (cohort.Status == "missing" ? cohort.Personnel : 0),
                Captive = account.Captive - (cohort.Status == "captive" ? cohort.Personnel : 0),
                Released = account.Released + (cohort.Status == "captive" ? cohort.Personnel : 0),
                Located = account.Located + (cohort.Status == "missing" ? cohort.Personnel : 0),
                Disabled = account.Disabled + Math.Min(discharged, cohort.DisabilityCases),
                ReturnedToService = account.ReturnedToService + returning,
                ReturnedToCivilianLife = account.ReturnedToCivilianLife + discharged
            };
            var (suffix, type, title) = cohort.Status switch
            {
                "missing" => ("-located", "personnel_located", "Missing personnel located"),
                "captive" => ("-released", "personnel_released", "Captives released"),
                _ => ("-recovered", "military_personnel_recovered", "Military medical recovery concludes")
            };
            events.Add(new(cohort.CauseId + suffix, type, date, cohort.CountryId,
                cohort.ResidentRegionId, title,
                FormattableString.Invariant($"{returning:N0} returned to military service and {discharged:N0} returned to civilian life."),
                cohort.CauseId));
        }
        return state with
        {
            Defense = [.. state.Defense.Select(item => forces[item.CountryId])],
            ServiceLosses = [.. accounts.Values],
            ServiceRecovery = remaining.ToImmutable(),
            VeteranBenefits = benefits
        };
    }

    private static MilitaryCompositionState ChangeServicePersonnel(MilitaryCompositionState composition, MilitaryBranch branch, int delta) =>
        composition with
        {
            Services = [.. composition.Services.Select(service =>
            {
                if (service.Plan.Branch != branch || service.Plan.Personnel is not { } personnel) return service;
                var count = Math.Max(0, personnel + delta);
                return service with
                {
                    Plan = service.Plan with
                    {
                        Personnel = count,
                        Infantry = service.Plan.Infantry is { } infantry ? Math.Min(infantry, count) : null,
                        SubmarinePersonnel = service.Plan.SubmarinePersonnel is { } submarine ? Math.Min(submarine, count) : null
                    }
                };
            })]
        };

    internal static int RemovePersonnel(ImmutableArray<ArmyFormation>.Builder groups, MilitaryBranch branch, string region, int requested,
        bool includeMoving = true, bool includeEquipmentCrews = true, string? campaign = null)
    {
        var remaining = requested;
        for (var index = groups.Count - 1; index >= 0 && remaining > 0; index--)
        {
            var group = groups[index];
            if (campaign != null ? group.Mission?.BattleId != campaign || group.Mission.Lift?.Arrived != true :
                group.RegionId != region || group.Mission?.Lift != null && !includeMoving) continue;
            if (group.Branch != branch || !includeMoving && group.Movement is not null ||
                !includeEquipmentCrews && group.EquipmentPurchaseId is not null) continue;
            var removed = Math.Min(remaining, group.Personnel);
            if (removed == group.Personnel) groups.RemoveAt(index);
            else groups[index] = group with { Personnel = group.Personnel - removed };
            remaining -= removed;
        }
        return requested - remaining;
    }

    public SecurityState SettleVitalBalances(SecurityState state, DateOnly month, MigrationState? migration, IReadOnlyList<CountryState>? countries = null, IReadOnlyDictionary<string, DistrictProfile>? districts = null)
    {
        if (definition.VitalRates is not { IsEmpty: false } rates) return state;
        var exposure = (state.CivilianImpacts ?? []).ToDictionary(x => x.RegionId, x => x.LastExposure);
        var disruptions = state.Disputes.Where(d => d.PeaceOn == null && d.Campaign != null && d.Chronicle?.FirstContact != null)
            .SelectMany(d => new[] { d.SideA, d.SideB }.Select(id => (id, d.Chronicle!.Days)))
            .GroupBy(x => x.id).ToDictionary(g => g.Key, g => Math.Min(.06, g.Sum(x => x.Days) * .001));
        var previous = (state.VitalBalances ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var changes = DisplacementLedger.PresenceChanges(state, migration);
        return state with
        {
            VitalBalances = [.. rates.Select(rate =>
        {
            var old = previous.GetValueOrDefault(rate.RegionId);
            var population = Math.Max(1, _population[rate.RegionId] + changes.GetValueOrDefault(rate.RegionId));
            var history = _history.GetValueOrDefault(rate.RegionId);
            var anchor = history?.FirstOrDefault(year => year.Year == scenario.Start.Year);
            // Inflation and migration may have longer series than vital statistics.
            var born = history?.LastOrDefault(year => year.Year <= month.Year && year.BirthRate.HasValue);
            var died = history?.LastOrDefault(year => year.Year <= month.Year && year.DeathRate.HasValue);
            var birthRate = AdjustRate(rate.AnnualBirthRate, anchor?.BirthRate, born?.BirthRate);
            var deathRate = AdjustRate(rate.AnnualOrdinaryDeathRate, anchor?.DeathRate, died?.DeathRate);
            if (countries?[_home[rate.RegionId]].Development is { } development)
            {
                // Phase in modelled factors over three years to avoid a January jump
                // when only the initial year was available for calibration.
                double Blend(int? last, double factor)
                {
                    var gap = 12 * (month.Year - (last ?? scenario.Start.Year) - 1) + month.Month;
                    return 1 + (factor - 1) * Math.Clamp(gap / 36d, 0, 1);
                }
                // Historical rates already reflect contemporary family policy.
                var owner = countries[_home[rate.RegionId]].Id;
                var policy = DevelopmentPlanning.ChildLimit(owner, month);
                var observed = DevelopmentPlanning.ChildLimit(owner, new DateOnly(born?.Year ?? scenario.Start.Year, 1, 1));
                var change = DevelopmentPlanning.BirthWeight(rate.RegionId, policy, .5) /
                    DevelopmentPlanning.BirthWeight(rate.RegionId, observed, .5);
                birthRate *= Blend(born?.Year, development.FertilityFactor * change);
                deathRate *= Blend(died?.Year, development.MortalityFactor);
                if (scenario.GlobalCalibration && month.Year > 2025)
                {
                    var cohort = PopulationDynamics.CohortRates(development);
                    var nation = countries[_home[rate.RegionId]];
                    var affordability = (nation.EconomyReport?.Housing.RentBurden ?? .26) - .26;
                    var income = development.Observation.RealOutputUsd * 12e6 / Math.Max(1L, development.Observation.Population);
                    var means = Math.Clamp(Math.Log(1 + income / 3000) / 3, 0, 1);
                    var life = nation.Progress?.LifeExpectancy ?? 70;
                    var families = Math.Clamp(1 - .30 * affordability + .035 * (means - .4) +
                        .025 * NationalReviewModel.Policy(nation, "Households"), .85, 1.08);
                    var survival = Math.Clamp(1 - .006 * (life - 70) - .03 * (means - .4), .86, 1.18);
                    var birthWeight = PopulationDynamics.CohortWeight(month, born?.Year ?? scenario.Start.Year);
                    var deathWeight = PopulationDynamics.CohortWeight(month, died?.Year ?? scenario.Start.Year);
                    // Retain local differences without multiplying the new age distribution
                    // by the old fertility and mortality adjustment a second time.
                    var localBirths = anchor?.BirthRate is > 0 ? rate.AnnualBirthRate / anchor.BirthRate.Value : 1;
                    var localDeaths = anchor?.DeathRate is > 0 ? rate.AnnualOrdinaryDeathRate / anchor.DeathRate.Value : 1;
                    birthRate += birthWeight * (cohort.Births * families * localBirths * DevelopmentPlanning.BirthWeight(rate.RegionId, policy, .5) - birthRate);
                    deathRate += deathWeight * (cohort.Deaths * survival * localDeaths - deathRate);
                }
            }
            if (state.PlayerEffects?.GetValueOrDefault(rate.RegionId) is { } effect)
            {
                birthRate *= effect.Births;
                deathRate *= effect.Deaths;
            }
            if (state.NuclearAffairs?.Emergencies is { Length: > 0 } emergencies &&
                emergencies.FirstOrDefault(item => item.RegionId == rate.RegionId) is { } crisis)
            {
                birthRate *= 1 - .16 * crisis.Burden;
                deathRate *= 1 + .08 * crisis.Burden;
            }
            if ((rate.Evidence?.Regional != true || month.Year > scenario.Start.Year) &&
                districts?.GetValueOrDefault(rate.RegionId) is { } local)
            {
                birthRate *= local.Fertility;
                deathRate *= local.Mortality;
            }
            // Lost family income and uncertainty defer births even without local physical damage.
            var countryId = scenario.Countries[_home[rate.RegionId]].Id;
            var calibration = tuning?.Invoke(month) ?? CalibrationParameters.Default;
            birthRate *= calibration.BirthScale;
            deathRate *= calibration.MortalityScale;
            var beforeConflict = deathRate;
            var burden = scenario.Id == "world-2000" ? Math.Clamp(exposure.GetValueOrDefault(rate.RegionId), 0, 1) : 0;
            birthRate *= 1 - Math.Max(disruptions.GetValueOrDefault(countryId), .14 * burden);
            deathRate *= 1 + .09 * burden;
            var birthForecast = birthRate * population / 12 + (old?.BirthRemainder ?? 0);
            var deathForecast = deathRate * population / 12 + (old?.DeathRemainder ?? 0);
            var births = (long)Math.Floor(birthForecast);
            var deaths = Math.Min(population - 1, (long)Math.Floor(deathForecast));
            return new RegionalVitalBalance(rate.RegionId, (old?.TotalBirths ?? 0) + births,
                (old?.TotalOrdinaryDeaths ?? 0) + deaths, births, deaths,
                birthForecast - Math.Floor(birthForecast), deathForecast - Math.Floor(deathForecast), month,
                scenario.GlobalCalibration ? AdvanceBirthCohorts(old, month, births, deaths, population, scenario.Start.Year,
                    rate.AnnualBirthRate > 0 ? birthRate / rate.AnnualBirthRate : 1) : null,
                (old?.IndirectDeaths??0)+Math.Max(0,deaths-(long)Math.Floor(beforeConflict*population/12+(old?.DeathRemainder??0))));
        })]
        };
    }

    private static double AdjustRate(double opening, double? anchor, double? observed) =>
        anchor is > 0 && observed.HasValue ? opening * observed.Value / anchor.Value : opening;

    private static List<BirthCohort> AdvanceBirthCohorts(RegionalVitalBalance? old, DateOnly month, long births,
        long deaths, long population, int openingYear, double rateRatio)
    {
        var firstYear = Math.Max(openingYear, month.Year - 14);
        var cohorts = old?.BirthCohorts;
        if (cohorts is null && old is { TotalBirths: > 0 })
        {
            var span = old.Month.Year - openingYear + 1;
            if (span > 0)
                cohorts = [.. Enumerable.Range(firstYear, Math.Max(0, old.Month.Year - firstYear + 1))
                    .Select(year => new BirthCohort(year, old.TotalBirths / span))];
        }

        var survivors = (cohorts ?? []).Where(item => item.Year >= firstYear && item.Year <= month.Year)
            .Select(item => item with { Children = item.Children - (long)Math.Round((double)item.Children / population * deaths) }).ToList();
        if (survivors.Count > 0 && survivors[^1].Year == month.Year)
        {
            var prior = survivors[^1];
            survivors[^1] = prior with
            {
                Children = prior.Children + births,
                RelativeBirthRate = ((prior.RelativeBirthRate ?? 1) * (month.Month - 1) + rateRatio) / month.Month
            };
        }
        else survivors.Add(new(month.Year, births, rateRatio, (old?.TotalBirths ?? 0) - (old?.TotalOrdinaryDeaths ?? 0)));
        return survivors;
    }
}
