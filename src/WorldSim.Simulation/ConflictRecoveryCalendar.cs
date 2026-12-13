using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictRecoveryCalendar(Scenario scenario, SecurityDefinition definition)
{
    private readonly Dictionary<string, int> _home = scenario.Countries.SelectMany((country, index) =>
        country.Regions.Select(region => (region.Id, index))).ToDictionary(item => item.Id, item => item.index);
    private readonly Dictionary<string, long> _population = scenario.Countries.SelectMany(country => country.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<HistoricalYearCalibration>> _history = scenario.Countries
        .Where(country => country.Historical is { Count: > 0 }).SelectMany(country => country.Regions.Select(region => (region.Id, History: country.Historical!)))
        .ToDictionary(item => item.Id, item => item.History, StringComparer.Ordinal);

    public SecurityState CountServiceLosses(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        MigrationState? migration)
    {
        if (definition.ServiceLosses is not { IsEmpty: false } rules || state.BattleUpdates.IsDefaultOrEmpty) return state;
        var defense = state.Defense.ToBuilder();
        var losses = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        var cohorts = state.ServiceRecovery;
        var serviceDeaths = state.ServiceDeathsByResidence;
        Dictionary<string, long>? presence = null;
        var recorded = false;
        foreach (var rule in rules)
        {
            var participation = state.BattleUpdates.Where(day => day.RegionId == rule.RegionId && day.Calculation is not null)
                .SelectMany(day => day.Participation ?? []).Where(item => item.CountryId == rule.CountryId).ToArray();
            if (participation.Length == 0) continue;
            var force = defense.FirstOrDefault(item => item.CountryId == rule.CountryId);
            if (force?.Composition is not { } composition || force.ActivePersonnel is not { } active) continue;
            var limit = rule.PersonnelPerActiveDay;
            if (scenario.Id == "world-2000" && rule.Recovery?.EstimatedFatalShare != null)
            {
                var intensity = state.BattleUpdates.Where(u => u.RegionId == rule.RegionId).Max(u => (int)(u.Intensity ?? BattleIntensity.Quiet));
                var scale = Math.Clamp(Math.Sqrt(active / 25000d), .4, 6);
                var estimate = scale * intensity * intensity * 1.6;
                limit = (int)Math.Floor(estimate + RandomEventCalendar.Sample(scenario.EventSeed, date, rule.RegionId, rule.CountryId));
            }
            var eligibleLosses = participation.All(item => item.DeployedPersonnel.HasValue)
                ? Math.Min(limit, participation.Sum(item => item.DeployedPersonnel!.Value))
                : limit;
            var groups = ArmyFormations.For(composition).ToBuilder();
            var lost = RemovePersonnel(groups, rule.Branch, rule.RegionId, eligibleLosses, includeMoving: false);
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
                var expectedDeaths = recovery.EstimatedFatalShare is { } share ? lost * share + old.FatalRemainder : recovery.DeathsPerActiveDay;
                var deaths = (int)Math.Min(residents, Math.Min(lost, Math.Floor(expectedDeaths)));
                var injured = lost - deaths;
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
                    cohorts = (cohorts ?? []).Add(new(id, rule.CountryId, residence, rule.Branch, due,
                        injured, eligible, recovery.MonthlyVeteranBenefitMillions, recovery.VeteranBenefitMonths));
                }
                account = account with
                {
                    FatalRemainder = expectedDeaths - Math.Floor(expectedDeaths),
                    ReturnRemainder = returnRemainder,
                    Deaths = (old.Deaths ?? 0) + deaths,
                    Injuries = (old.Injuries ?? 0) + injured,
                    Recovering = (old.Recovering ?? 0) + injured,
                    ReturnedToService = old.ReturnedToService ?? 0,
                    ReturnedToCivilianLife = old.ReturnedToCivilianLife ?? 0
                };
                explanation = FormattableString.Invariant($"{deaths:N0} died and {injured:N0} entered recovery.");
            }
            losses[key] = account;
            recorded = true;
            events.Add(new(id, type, date, rule.CountryId, rule.RegionId, "Military casualties recorded", explanation, null));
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
                Recovering = account.Recovering - cohort.Personnel,
                ReturnedToService = account.ReturnedToService + returning,
                ReturnedToCivilianLife = account.ReturnedToCivilianLife + discharged
            };
            events.Add(new(cohort.CauseId + "-recovered", "military_personnel_recovered", date, cohort.CountryId,
                cohort.ResidentRegionId, "Military medical recovery concludes",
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
        bool includeMoving = true, bool includeEquipmentCrews = true)
    {
        var remaining = requested;
        for (var index = groups.Count - 1; index >= 0 && remaining > 0; index--)
        {
            var group = groups[index];
            if (group.Branch != branch || group.RegionId != region || !includeMoving && group.Movement is not null ||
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
            var observed = history?.LastOrDefault(year => year.Year <= month.Year);
            var birthRate = AdjustRate(rate.AnnualBirthRate, anchor?.BirthRate, observed?.BirthRate);
            var deathRate = AdjustRate(rate.AnnualOrdinaryDeathRate, anchor?.DeathRate, observed?.DeathRate);
            if (month.Year > (history is null ? scenario.Start.Year : history[^1].Year) &&
                countries?[_home[rate.RegionId]].Development is { } development)
            {
                birthRate *= development.FertilityFactor;
                deathRate *= development.MortalityFactor;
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
            var beforeConflict=deathRate;
            var burden=scenario.Id=="world-2000"?Math.Clamp(exposure.GetValueOrDefault(rate.RegionId),0,1):0;
            birthRate*=1-.14*burden;
            deathRate*=1+.09*burden;
            var birthForecast = birthRate * population / 12 + (old?.BirthRemainder ?? 0);
            var deathForecast = deathRate * population / 12 + (old?.DeathRemainder ?? 0);
            var births = (long)Math.Floor(birthForecast);
            var deaths = Math.Min(population - 1, (long)Math.Floor(deathForecast));
            return new RegionalVitalBalance(rate.RegionId, (old?.TotalBirths ?? 0) + births,
                (old?.TotalOrdinaryDeaths ?? 0) + deaths, births, deaths,
                birthForecast - Math.Floor(birthForecast), deathForecast - Math.Floor(deathForecast), month,
                scenario.GlobalCalibration ? AdvanceBirthCohorts(old, month, births, deaths, population, scenario.Start.Year) : null,
                (old?.IndirectDeaths??0)+Math.Max(0,deaths-(long)Math.Floor(beforeConflict*population/12+(old?.DeathRemainder??0))));
        })]
        };
    }

    private static double AdjustRate(double opening, double? anchor, double? observed) =>
        anchor is > 0 && observed.HasValue ? opening * observed.Value / anchor.Value : opening;

    private static List<BirthCohort> AdvanceBirthCohorts(RegionalVitalBalance? old, DateOnly month, long births,
        long deaths, long population, int openingYear)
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
            survivors[^1] = survivors[^1] with { Children = survivors[^1].Children + births };
        else survivors.Add(new(month.Year, births));
        return survivors;
    }
}
