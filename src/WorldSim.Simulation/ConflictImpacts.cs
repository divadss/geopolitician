using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct ConflictPressure(double ProductionLoss, double TreatmentLoss, int ExtraCareDemand,
    string? CauseId, double CapitalDamageShare);

internal sealed class ConflictImpacts(Scenario scenario, ImmutableArray<ConflictImpactPolicy> definitions)
{
    private readonly Dictionary<string, ConflictImpactPolicy> _policies = definitions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
    private readonly Dictionary<string, string> _regions = scenario.Countries.SelectMany(country => country.Regions
        .Select(region => (Region: region.Id, Country: country.Id))).ToDictionary(item => item.Region, item => item.Country, StringComparer.Ordinal);
    private readonly Dictionary<string, long> _population = scenario.Countries.SelectMany(country => country.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);

    private readonly CivilDamageNews _news = new(scenario);
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(c => c.Id);

    public SecurityState Accumulate(SecurityState state, DateOnly date, MigrationState? migration,
        ImmutableArray<WorldEvent>.Builder events, SecurityState previousDay)
    {
        var days = state.BattleUpdates.Where(item => item.Intensity is > BattleIntensity.Quiet &&
            item.RegionId is { } region && _policies.ContainsKey(region)).ToLookup(item => item.RegionId!, StringComparer.Ordinal);
        var records = (state.CivilianImpacts ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        // A plan covers only the crisis that triggered it. For tied daily maxima
        // keep the common relief, regardless of report order.
        var relief = new Dictionary<string, (double Intensity, double Rate)>(StringComparer.Ordinal);
        void Register(string region, double intensity, string? disputeId)
        {
            if (state.Intelligence == null || intensity <= 0) return;
            var prior = relief.GetValueOrDefault(region);
            if (intensity < prior.Intensity) return;
            var rate = IntelligenceCalendar.CareContinuity(state, _regions[region], date, disputeId);
            relief[region] = (intensity, intensity > prior.Intensity ? rate : Math.Min(prior.Rate, rate));
        }
        foreach (var group in days)
        {
            var old = records.GetValueOrDefault(group.Key) ?? new(group.Key, 0, []);
            var highest = group.Max(item => item.Intensity);
            var weight = highest switch
            {
                BattleIntensity.High => 1,
                BattleIntensity.Medium => 0.6,
                _ => 0.25
            };
            if (state.Intelligence != null)
            {
                foreach (var item in group.Where(x => x.Intensity == highest))
                {
                    var id = state.Disputes.FirstOrDefault(d => d.Battles.Any(b => b.Id == item.BattleId))?.Id;
                    Register(group.Key, weight, id);
                }
            }
            weights[group.Key] = weight;
            records[group.Key] = old with
            {
                WeightedDays = old.WeightedDays + weight,
                BattleIds = [.. old.BattleIds.Union(group.Select(item => item.BattleId))]
            };
        }
        foreach (var group in (state.StrategicHistory ?? []).Where(item => item.Incident.On == date &&
            _policies.ContainsKey(item.Incident.RegionId)).GroupBy(item => item.Incident.RegionId))
        {
            // The annual chronicle can be filtered by either society.
            foreach (var record in group)
            {
                for (var i = events.Count - 1; i >= 0; i--)
                {
                    if (events[i].Id != record.EventId) continue;
                    events[i] = events[i] with { PartnerCountryId = events[i].PartnerCountryId ?? _regions[group.Key] };
                    break;
                }
            }
            var strongest = group.MaxBy(IncidentWeight)!;
            var weight = IncidentWeight(strongest);
            var baseline = weights.GetValueOrDefault(group.Key);
            var old = records.GetValueOrDefault(group.Key) ?? new(group.Key, 0, []);
            if (scenario.GlobalCalibration)
            {
                foreach (var air in group.Where(x => x.AirRaid is { Reached: > 0 }))
                    old = old with { Reports = (old.Reports ?? []).Add(new(date, air.Incident.DisputeId, "air", air.EventId)) };
                records[group.Key] = old;
            }
            if (weight >= baseline && state.Intelligence != null)
                foreach (var item in group.Where(x => IncidentWeight(x) == weight))
                    Register(group.Key, weight, item.Incident.DisputeId);
            if (weight <= baseline) continue;
            var previous = (state.StrategicHistory ?? []).FirstOrDefault(item => item.EventId == old.IncidentCauseId);
            records[group.Key] = old with
            {
                WeightedDays = old.WeightedDays + weight - baseline,
                IncidentCauseId = previous is null || weight >= IncidentWeight(previous) ? strongest.EventId : previous.EventId
            };
            weights[group.Key] = weight;
        }
        if (state.NuclearAffairs is { } affairs)
        {
            foreach (var record in (state.StrategicHistory ?? []).Where(item => item.Incident.On == date &&
                item.Incident.Kind == StrategicIncidentKind.NuclearUse && IncidentWeight(item) > 0))
            {
                var region = record.Incident.RegionId;
                var emergencies = affairs.Emergencies.RemoveAll(item => item.RegionId == region);
                affairs = affairs with { Emergencies = emergencies.Add(new(region, _regions[region], record.EventId, date, 1)) };
            }
            state = state with { NuclearAffairs = affairs };
        }
        // A regional civil burden is separate from the military ledger. Use one maximum
        // per region/day even if several governments share the same overseas campaign.
        if (scenario.Id == "world-2000")
        {
            foreach (var war in state.Disputes)
            {
                if (war.PeaceOn != null || war.Campaign is not { Engaged.IsEmpty: false } campaign ||
                    !campaign.Engaged.Contains(campaign.Defender) || !_countries.TryGetValue(campaign.Defender, out var host)) continue;
                var previous = previousDay.Disputes.FirstOrDefault(d => d.Id == war.Id)?.Campaign;
                if (campaign.Operation == "Maritime" || campaign.MaritimeDays > (previous?.MaritimeDays ?? 0)) continue;
                // Mapped land combat is already accounted for by battle reports.
                if (campaign.Destination != null && campaign.AirDays <= (previous?.AirDays ?? 0)) continue;
                var situation = state.CivilConflicts?.FirstOrDefault(c => c.CountryId == host.Id && c.ResolvedOn == null);
                var local = situation?.Regions.ToDictionary(r => r.RegionId);
                var areas = host.Regions.Select(r => r.Id);
                if (state.Administration is { Length: > 0 } administration)
                {
                    areas = areas.Except(administration.Where(a => a.Sovereign != null && a.Sovereign != host.Id)
                        .Select(a => a.RegionId)).Union(administration.Where(a => a.Sovereign == host.Id).Select(a => a.RegionId));
                }
                if (campaign.Destination != null) areas = areas.Where(id => id == campaign.Destination);
                foreach (var id in areas)
                {
                    var area = local?.GetValueOrDefault(id);
                    var burden = area == null ? .12 : .08 + .002 * area.Intensity + .001 * (100 - area.Administration);
                    Exposure(id, burden, war);
                }
            }
            foreach (var civil in state.CivilConflicts ?? [])
                if (civil.ResolvedOn == null && civil.Phase is CivilTransition.CivilWar or CivilTransition.Uprising)
                    foreach (var r in civil.Regions)
                        if (r.Intensity >= 15 && !((state.Administration ?? []).Any(a => a.RegionId == r.RegionId &&
                            a.Sovereign != null && a.Sovereign != civil.CountryId)))
                            Exposure(r.RegionId, .001 * r.Intensity, null);
        }

        void Exposure(string region, double weight, DisputeState? war)
        {
            if (!_policies.ContainsKey(region)) return;
            var old = records.GetValueOrDefault(region) ?? new(region, 0, []);
            var prior = weights.GetValueOrDefault(region);
            var cause = war?.ActiveWarId ?? war?.Id;
            Register(region, weight, war?.Id);
            records[region] = old with
            {
                WeightedDays = old.WeightedDays + Math.Max(0, weight - prior),
                IncidentCauseId = weight > prior ? cause ?? old.IncidentCauseId : old.IncidentCauseId,
                Reports = war == null ? old.Reports : (old.Reports ?? []).Add(new(date, war.Id, "civil", cause!))
            };
            weights[region] = Math.Max(prior, weight);
        }

        // The largest interruption per region and day wins. Background bulletins can
        // displace residents, but carry no estimate of direct casualties.
        var direct = new Dictionary<string, double>(weights);
        var published = new HashSet<string>();
        foreach (var (region, notice) in _news.Read(state, previousDay, date, events))
        {
            if (!_policies.ContainsKey(region)) continue;
            if (published.Add(notice.EventId))
            {
                var message = events.Last(e => e.Id == notice.EventId);
                state = state with
                {
                    CivilBulletins = (state.CivilBulletins ?? []).Add(
                    new(notice, message.CountryId, message.RegionId))
                };
            }
            var old = records.GetValueOrDefault(region) ?? new(region, 0, []);
            var baseline = weights.GetValueOrDefault(region);
            Register(region, 1.5, notice.DisputeId);
            var weight = Math.Max(baseline, 1.5);
            records[region] = old with
            {
                Reports = (old.Reports ?? []).Add(notice),
                WeightedDays = old.WeightedDays + weight - baseline,
                IncidentCauseId = weight > baseline ? notice.EventId : old.IncidentCauseId
            };
            weights[region] = weight;
        }
        // Credit continuity only on affected days after the civil response began.
        if (state.Intelligence != null || state.Geopolitics is { Protection.Length: > 0 })
            foreach (var (region, intensity) in weights)
            {
                var continuity = relief.GetValueOrDefault(region).Rate;
                var aid = state.Geopolitics?.Protection.FirstOrDefault(p => p.Region == region)?.ReliefUsd ?? 0;
                // Emergency care complements local capacity, capped at the unmet fraction.
                continuity += (1 - continuity) * Math.Min(.25, aid * .1);
                if (continuity <= 0) continue;
                var entry = records[region];
                records[region] = entry with { ProtectedCareDays = entry.ProtectedCareDays + intensity * continuity };
            }
        var movements = (state.Displacement ?? []).ToDictionary(item => item.OriginRegionId, StringComparer.Ordinal);
        var losses = (state.CivilianCasualties ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        foreach (var regionId in weights.Keys.Union(movements.Keys).Union(
            (state.NuclearAffairs?.Emergencies ?? []).Select(e => e.RegionId)).ToArray())
        {
            if (!_policies.TryGetValue(regionId, out var entry)) continue;
            var emergency = state.NuclearAffairs?.Emergencies.FirstOrDefault(item => item.RegionId == entry.RegionId);
            var casualtiesPolicy = entry.Casualties;
            var displacementPolicy = entry.Displacement;
            // Where a fixture lacks local rates, use fictional relief caseloads only on the confirmed emergency day.
            if (!scenario.GlobalCalibration && emergency?.On == date) casualtiesPolicy ??= new(5, 25);
            if (!scenario.GlobalCalibration && emergency is not null && displacementPolicy is null)
            {
                var host = _regions.FirstOrDefault(item => item.Key != entry.RegionId && item.Value == emergency.CountryId).Key;
                if (host is not null) displacementPolicy = new(host, emergency.On == date ? 250 : 0, 20, 2000, 30);
            }
            if (casualtiesPolicy is null && displacementPolicy is null) continue;
            var migrationBalance = migration?.Regions.FirstOrDefault(item => item.RegionId == entry.RegionId);
            var vitalBalance = state.VitalBalances?.FirstOrDefault(item => item.RegionId == entry.RegionId);
            var homePopulation = _population[entry.RegionId] + (migrationBalance?.TotalArrivals ?? 0)
                - (migrationBalance?.TotalDepartures ?? 0) + (vitalBalance?.TotalBirths ?? 0) - (vitalBalance?.TotalOrdinaryDeaths ?? 0)
                - (state.ServiceDeathsByResidence?.GetValueOrDefault(entry.RegionId) ?? 0);
            var weight = direct.GetValueOrDefault(entry.RegionId);
            var ledger = movements.GetValueOrDefault(entry.RegionId);
            var casualties = losses.GetValueOrDefault(entry.RegionId);
            if (casualtiesPolicy is { } estimates && weight > 0)
            {
                casualties ??= new(entry.RegionId);
                var residents = Math.Max(0, homePopulation - casualties.Deaths - casualties.AwaitingCare - (ledger?.Away ?? 0) - 1);
                var expectedDeaths = weight * estimates.DeathsPerHighIntensityDay + casualties.DeathRemainder;
                var expectedInjuries = weight * estimates.InjuriesPerHighIntensityDay + casualties.InjuryRemainder;
                var deaths = Math.Min(residents, (long)Math.Floor(expectedDeaths));
                var injuries = Math.Min(Math.Max(0, residents - deaths), (long)Math.Floor(expectedInjuries));
                casualties = casualties with
                {
                    Deaths = casualties.Deaths + deaths,
                    Injuries = casualties.Injuries + injuries,
                    AwaitingCare = casualties.AwaitingCare + injuries,
                    DeathsThisMonth = casualties.DeathsThisMonth + deaths,
                    InjuriesThisMonth = casualties.InjuriesThisMonth + injuries,
                    DeathRemainder = expectedDeaths - Math.Floor(expectedDeaths),
                    InjuryRemainder = expectedInjuries - Math.Floor(expectedInjuries)
                };
                losses[entry.RegionId] = casualties;
            }
            if (displacementPolicy is not { } policy) continue;
            weight = weights.GetValueOrDefault(entry.RegionId);
            if (ledger is null && weight == 0) continue;
            ledger ??= new(entry.RegionId, policy.HostRegionId);
            // Refugees temporarily staying here already have a separate home and
            // a migration balance. Do not enrol them in another displacement.
            foreach (var camp in migration?.Refugees ?? [])
                if (camp.Shelter == entry.RegionId) homePopulation -= camp.Away;
            var limit = (int)Math.Min(policy.ShelterCapacity,
                Math.Max(0, homePopulation - (casualties?.Deaths ?? 0) - (casualties?.AwaitingCare ?? 0) - 1));
            var arrivals = weight > 0 ? Math.Min(Math.Max(0, limit - ledger.Away), (int)Math.Round(weight * policy.DailyArrivalsAtHighIntensity)) : 0;
            var returning = !(emergency?.Burden > .65) && weight == 0 && ledger.LastActiveOn is { } last && date.DayNumber - last.DayNumber >= policy.MinimumQuietDays
                ? Math.Min(ledger.Away, policy.DailyReturnCapacity) : 0;
            if (returning > 0 && scenario.Id == "world-2000")
                returning = Math.Min(returning, CivilianReturns.Remaining(ledger, migration));
            movements[entry.RegionId] = ledger with
            {
                Away = ledger.Away + arrivals - returning,
                DisplacedThisMonth = ledger.DisplacedThisMonth + arrivals,
                ReturnedThisMonth = ledger.ReturnedThisMonth + returning,
                LastActiveOn = weight > 0 ? date : ledger.LastActiveOn
            };
        }
        return state with { CivilianImpacts = [.. records.Values], Displacement = [.. movements.Values], CivilianCasualties = [.. losses.Values] };
    }

    private static double IncidentWeight(StrategicIncidentRecord record) =>
        record.MissileFlight is { Reached: 0 } ? 0 : record.Incident.Kind == StrategicIncidentKind.NuclearUse ? 8 :
        record.AirRaid is { } raid ? 2d * raid.Reached / raid.Committed : 2;

    public (SecurityState State, Dictionary<string, ConflictPressure>? Pressure) Close(SecurityState state, DateOnly month, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.CivilianImpacts is not { IsEmpty: false } records) return (state, null);
        var effects = new Dictionary<string, ConflictPressure>(StringComparer.Ordinal);
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var losses = (state.CivilianCasualties ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var settled = records.Select(item =>
        {
            var exposure = Math.Min(1, item.WeightedDays / days);
            // Some limits persist for the next period while services reopen.
            var emergency = state.NuclearAffairs?.Emergencies.FirstOrDefault(entry => entry.RegionId == item.RegionId);
            var effective = Math.Max(Math.Max(exposure, item.LastExposure * 0.35), .3 * (emergency?.Burden ?? 0));
            var policy = _policies[item.RegionId];
            const string type = "conflict_civilian_impacts";
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.RegionId}");
            var awaiting = losses.GetValueOrDefault(item.RegionId)?.AwaitingCare ?? 0;
            var extraCare = (int)Math.Min(int.MaxValue,
                Math.Round(policy.AdditionalCareDemand * effective, MidpointRounding.AwayFromZero) + awaiting);
            var productionLoss = effective * policy.ProductionCapacityLoss;
            var protectedShare = item.WeightedDays > 0 ? item.ProtectedCareDays / item.WeightedDays : 0;
            var treatmentLoss = (effective - exposure * protectedShare) * policy.TreatmentCapacityLoss;
            var report = effective >= 0.0001 || awaiting > 0;
            if (report)
            {
                var damage = exposure * policy.CapitalDamageSharePerMonth;
                effects.Add(item.RegionId, new(productionLoss, treatmentLoss, extraCare, id, damage));
                events.Add(new(id, type, date, _regions[item.RegionId], item.RegionId, "Conflict constrains civilian activity",
                    FormattableString.Invariant($"Production capacity fell {productionLoss:P1}, treatment capacity fell {treatmentLoss:P1} and {extraCare} additional treatments were requested. The capital stock lost {damage:P1} of its opening value."),
                    item.IncidentCauseId ?? emergency?.CauseId ?? item.LastCauseId));
            }
            return item with
            {
                WeightedDays = 0,
                ProtectedCareDays = 0,
                LastExposure = effective >= 0.0001 ? effective : 0,
                LastSettledMonth = month,
                LastCauseId = report ? id : null,
                Reports = null,
                IncidentCauseId = null
            };
        }).ToImmutableArray();
        var movement = (state.Displacement ?? []).Select(item =>
        {
            if (item.DisplacedThisMonth > 0 || item.ReturnedThisMonth > 0)
            {
                const string type = "conflict_displacement";
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.OriginRegionId}"), type, date,
                    _regions[item.OriginRegionId], item.OriginRegionId, "Displacement and return recorded",
                    FormattableString.Invariant($"{item.DisplacedThisMonth:N0} residents moved to a host region and {item.ReturnedThisMonth:N0} returned home."),
                    effects.GetValueOrDefault(item.OriginRegionId).CauseId));
            }
            return item with
            {
                LastMonthDisplaced = item.DisplacedThisMonth,
                LastMonthReturned = item.ReturnedThisMonth,
                DisplacedThisMonth = 0,
                ReturnedThisMonth = 0
            };
        }).ToImmutableArray();
        var closedLosses = losses.Values.Select(item =>
        {
            if (item.DeathsThisMonth > 0 || item.InjuriesThisMonth > 0)
            {
                const string type = "conflict_civilian_casualties";
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.RegionId}"), type, date, _regions[item.RegionId],
                    item.RegionId, "Civilian casualties recorded",
                    FormattableString.Invariant($"The scenario records {item.DeathsThisMonth:N0} deaths and {item.InjuriesThisMonth:N0} injuries this month."),
                    effects.GetValueOrDefault(item.RegionId).CauseId));
            }
            return item with
            {
                DeathsThisMonth = 0,
                InjuriesThisMonth = 0,
                LastMonthDeaths = item.DeathsThisMonth,
                LastMonthInjuries = item.InjuriesThisMonth,
                LastMonthTreated = 0
            };
        }).ToImmutableArray();
        return (state with { CivilianImpacts = settled, Displacement = movement, CivilianCasualties = closedLosses }, effects);
    }

    public static SecurityState SettleTreatment(SecurityState state, RegionalPublicServices?[] reports, Dictionary<string, int> indexes)
    {
        if (state.CivilianCasualties is not { IsEmpty: false } losses) return state;
        return state with
        {
            CivilianCasualties = [.. losses.Select(item =>
        {
            var care = reports[indexes[item.RegionId]]?.Healthcare;
            if (care is null || item.AwaitingCare == 0 || care.Capacity.Demand <= 0) return item;
            var share = Math.Min(1, (double)item.AwaitingCare / care.Capacity.Demand);
            var completed = Math.Min(item.AwaitingCare, (long)Math.Floor(care.ResidentTreatments * share));
            return item with { AwaitingCare = item.AwaitingCare - completed, LastMonthTreated = completed };
        })]
        };
    }
}
