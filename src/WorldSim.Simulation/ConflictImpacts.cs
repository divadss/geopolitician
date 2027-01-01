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

    // These three ledgers are settled monthly. A later day may still use the
    // same arrays, while two saves with the same date can have different data.
    private sealed class PopulationChanges(ImmutableArray<RegionalMigration> migration,
        ImmutableArray<RegionalVitalBalance> vital, ImmutableArray<RefugeeGroup> refugees)
    {
        private readonly Dictionary<string, RegionalMigration> arrivals = First(migration, r => r.RegionId);
        private readonly Dictionary<string, RegionalVitalBalance> births = First(vital, r => r.RegionId);
        private readonly Dictionary<string, long> visitors = Sheltered(refugees);

        private static Dictionary<string, T> First<T>(ImmutableArray<T> rows, Func<T, string> key)
        {
            var result = new Dictionary<string, T>(rows.Length, StringComparer.Ordinal);
            foreach (var row in rows) result.TryAdd(key(row), row);
            return result;
        }

        private static Dictionary<string, long> Sheltered(ImmutableArray<RefugeeGroup> groups)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var group in groups) result[group.Shelter] = result.GetValueOrDefault(group.Shelter) + group.Away;
            return result;
        }

        internal bool Matches(ImmutableArray<RegionalMigration> moves, ImmutableArray<RegionalVitalBalance> balances,
            ImmutableArray<RefugeeGroup> groups) => migration == moves && vital == balances && refugees == groups;

        internal long Change(string region)
        {
            var moves = arrivals.GetValueOrDefault(region);
            var balance = births.GetValueOrDefault(region);
            return (moves?.TotalArrivals ?? 0) - (moves?.TotalDepartures ?? 0) +
                (balance?.TotalBirths ?? 0) - (balance?.TotalOrdinaryDeaths ?? 0);
        }

        internal long Visitors(string region) => visitors.GetValueOrDefault(region);
    }

    private volatile PopulationChanges? _changes;

    private PopulationChanges Changes(MigrationState? migration, SecurityState state)
    {
        var moves = migration?.Regions ?? [];
        var vital = state.VitalBalances ?? [];
        var refugees = migration?.Refugees ?? [];
        var cached = _changes;
        if (cached != null && cached.Matches(moves, vital, refugees)) return cached;
        return _changes = new(moves, vital, refugees);
    }

    internal static double CivilExposure(int hits, long population, double care) =>
        hits <= 0 ? 0 : Math.Sqrt(hits) * Math.Clamp(Math.Sqrt(population / 250000d), .25, 3.5) *
            (1 - .35 * Math.Clamp(care, 0, 1));

    internal static double CivilReach(FieldFront front, double area)
    {
        if (front.LimitedTheatre || area <= 0) return 1;
        var depth = 6 + 30 * front.CiviliansAtRisk + 20 * front.Damage;
        return Math.Clamp(front.WidthKm * depth / area + .25 * front.Damage, .02, 1);
    }

    internal static double GroundPressure(FieldFront line)
    {
        if (line.LimitedTheatre || line.Unopposed) return 0;
        var size = Math.Clamp((line.Left.Engaged + line.Right.Engaged - 1500) / 30000d, 0, 1);
        var persistence = Math.Clamp(line.ConsecutiveContactDays / 21d, 0, 1);
        return size * (.35 + .65 * persistence) * Math.Clamp(line.Intensity, 0, 1) *
            (.25 + .45 * line.Urban + .3 * Math.Clamp(line.Damage + line.CiviliansAtRisk, 0, 1));
    }

    public SecurityState Accumulate(SecurityState state, DateOnly date, MigrationState? migration,
        ImmutableArray<WorldEvent>.Builder events, SecurityState previousDay, IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        var days = state.BattleUpdates.Where(item => item.Intensity is > BattleIntensity.Quiet &&
            item.RegionId is { } region && _policies.ContainsKey(region)).ToLookup(item => item.RegionId!, StringComparer.Ordinal);
        var records = (state.CivilianImpacts ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        var ground = new Dictionary<string, double>(StringComparer.Ordinal);
        var fighting = new Dictionary<string, double>(StringComparer.Ordinal);
        // A plan covers only the crisis that triggered it. For tied daily maxima
        // keep the common relief, regardless of report order.
        var relief = new Dictionary<string, (double Intensity, double Rate)>(StringComparer.Ordinal);
        void Register(string region, double intensity, string? disputeId, string? opponent = null)
        {
            if (state.Intelligence == null || intensity <= 0) return;
            var prior = relief.GetValueOrDefault(region);
            if (intensity < prior.Intensity) return;
            var rate = IntelligenceCalendar.CareContinuity(state, _regions[region], date, disputeId, opponent);
            relief[region] = (intensity, intensity > prior.Intensity ? rate : Math.Min(prior.Rate, rate));
        }
        // A local clash can involve two allies far from both leading states.
        // A warning about another front does not prepare this region for it.
        var engagements = new Dictionary<string, (string War, RegionalParties? Parties)>();
        if (state.Intelligence != null && days.Count > 0)
            foreach (var war in state.Disputes)
                foreach (var battle in war.Battles)
                    engagements.TryAdd(battle.Id, (war.Id, battle.LocalParties));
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
            var fronts = group.Where(x => x.Line != null).Select(x => x.Line!).ToArray();
            if (fronts.Length > 0)
                weight = fronts.Max(f => f.Unopposed ? .04 :
                    f.Intensity * (.55 + f.CiviliansAtRisk + .25 * f.Damage + .2 * f.Mines));
            if (state.Intelligence != null)
            {
                foreach (var item in group.Where(x => x.Intensity == highest))
                {
                    var (id, parties) = engagements.GetValueOrDefault(item.BattleId);
                    var host = _regions[group.Key];
                    var opponent = parties == null ? null : parties.SideA == host ? parties.SideB :
                        parties.SideB == host ? parties.SideA : null;
                    Register(group.Key, weight, parties != null && opponent == null ? null : id, opponent);
                }
            }
            ground[group.Key] = weight;
            if (scenario.Id == "world-2000" && fronts.Length > 0)
            {
                var area = _countries[_regions[group.Key]].Regions.First(r => r.Id == group.Key).AreaKm2;
                var reach = fronts.Max(f => CivilReach(f, area));
                var pressure = fronts.Max(GroundPressure);
                fighting[group.Key] = pressure;
                ground[group.Key] *= (.5 + .5 * Math.Sqrt(reach)) * (1 + 4 * pressure);
                // Disruption extends past the cells in direct contact along supply corridors.
                weight *= Math.Min(1, reach + .4 * pressure) * (1 + pressure);
            }
            weights[group.Key] = weight;
            records[group.Key] = old with
            {
                WeightedDays = old.WeightedDays + weight,
                BattleIds = [.. old.BattleIds.Union(group.Select(item => item.BattleId))]
            };
        }
        // Only today's incidents affect new exposure. A prior cause may
        // still be the strongest in a region, even after a quieter raid.
        var history = state.StrategicHistory ?? [];
        var today = StrategicIncidentCalendar.On(history, date).ToArray();
        foreach (var group in today.Where(item =>
            (item.Mission == null || item.Mission is { Hits: > 0, Contact.Target: StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.TransportLink }) &&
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
                foreach (var air in group.Where(x => x.AirRaid is { Reached: > 0 } || x.MissileFlight is { Reached: > 0 } && x.Incident.Kind == StrategicIncidentKind.Bombardment))
                    old = old with { Reports = (old.Reports ?? []).Add(new(date, air.Incident.DisputeId, air.ConventionalStrike == MissileKind.Ballistic ? "missile" : air.MissileFlight != null && air.Incident.Flight == null ? "sea" : "air", air.EventId)) };
                records[group.Key] = old;
            }
            if (weight >= baseline && state.Intelligence != null)
                foreach (var item in group.Where(x => IncidentWeight(x) == weight))
                    Register(group.Key, weight, item.Incident.DisputeId, item.Incident.CountryId);
            if (weight <= baseline) continue;
            var previous = old.IncidentCauseId == null ? null : history.FirstOrDefault(item => item.EventId == old.IncidentCauseId);
            records[group.Key] = old with
            {
                WeightedDays = old.WeightedDays + weight - baseline,
                IncidentCauseId = previous is null || weight >= IncidentWeight(previous) ? strongest.EventId : previous.EventId
            };
            weights[group.Key] = weight;
        }
        if (state.NuclearAffairs is { } affairs)
        {
            foreach (var record in today.Where(item =>
                item.Incident.Kind == StrategicIncidentKind.NuclearUse && IncidentWeight(item) > 0))
            {
                var region = record.Incident.RegionId;
                affairs = NuclearAftermath.Register(affairs, region, _regions[region], record.EventId, date, 1);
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
                // In a mapped expedition only a confirmed raid or a field report can hurt residents.
                if (campaign.Theatre != null) continue;
                var situation = state.CivilConflicts?.FirstOrDefault(c => c.CountryId == host.Id && c.ResolvedOn == null);
                var local = situation?.Regions.ToDictionary(r => r.RegionId);
                var areas = host.Regions.Select(r => r.Id);
                if (state.Administration is { Length: > 0 } administration)
                {
                    areas = areas.Except(administration.Where(a => a.Sovereign != null && a.Sovereign != host.Id)
                        .Select(a => a.RegionId)).Union(administration.Where(a => a.Sovereign == host.Id).Select(a => a.RegionId));
                }
                var location = campaign.Destination ?? CivilDamageNews.Hub(scenario, host, _regions, false);
                foreach (var id in areas.Where(id => id == location))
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
        foreach (var (region, contact) in ground) direct[region] = Math.Max(contact, direct[region]);
        if (scenario.Id == "world-2000")
        {
            // Damage to a shared network takes the daily maximum above. People are exposed
            // locally to each confirmed impact, with diminishing overlap and shelter.
            foreach (var group in today.Where(r =>
                r.Incident.Kind == StrategicIncidentKind.Bombardment && IncidentWeight(r) > 0 &&
                (r.AirRaid != null || r.MissileFlight != null)).GroupBy(r => r.Incident.RegionId))
            {
                if (!direct.ContainsKey(group.Key)) continue;
                var hits = group.Sum(r => r.Mission?.Hits ?? r.AirRaid?.Reached ?? r.MissileFlight?.Reached ?? 0);
                var population = _population.GetValueOrDefault(group.Key);
                var care = relief.GetValueOrDefault(group.Key).Rate;
                var occupied = days[group.Key].Any(d => d.Line is { Unopposed: false });
                var region = _countries[_regions[group.Key]].Regions.First(r => r.Id == group.Key);
                var urban = region.OpeningUrban ?? Math.Clamp(Math.Log10(1 + population / Math.Max(1, region.AreaKm2)) / 3, 0, 1);
                var disruption = records.GetValueOrDefault(group.Key)?.ServiceDisruption ?? 0;
                var directStrike = CivilExposure(hits, population, care) *
                    (.8 + .4 * urban + .6 * disruption) * (1 + .2 * Math.Min(3, group.Count() - 1));
                direct[group.Key] = occupied ? Math.Max(direct[group.Key], directStrike) +
                    .5 * Math.Min(directStrike, days[group.Key].Max(d => d.Line?.Intensity ?? 0)) : directStrike;
            }
        }
        // A confirmed incident occupies a single place in the shared exposure ledger.
        // Do this after ordinary raid attribution so mixed days cannot overwrite it.
        if (state.NuclearAffairs?.Reports is { Length: > 0 } releases)
            for (var i = releases.Length - 1; i >= 0 && releases[i].On == date; i--)
            {
                var report = releases[i];
                if (report.Action is not { RegionId: { } area, Reached: > 0 } action || !_policies.ContainsKey(area)) continue;
                var weight = 8 + 22 * action.Burden;
                Exposure(area, weight, null);
                direct[area] = Math.Max(direct.GetValueOrDefault(area), weight);
                var record = records[area];
                records[area] = record with
                {
                    IncidentCauseId = report.EventId,
                    Reports = (record.Reports ?? []).Add(new(date, report.DisputeId, "nuclear", report.EventId))
                };
            }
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
        PopulationChanges? changes = null;
        foreach (var regionId in weights.Keys.Union(movements.Keys).Union(
            (state.NuclearAffairs?.Emergencies ?? []).Select(e => e.RegionId)).ToArray())
        {
            if (!_policies.TryGetValue(regionId, out var entry)) continue;
            var emergency = state.NuclearAffairs?.Emergencies.FirstOrDefault(item => item.RegionId == entry.RegionId);
            if (emergency?.Plant != null) records.TryAdd(regionId, new(regionId, 0, []));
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
            changes ??= Changes(migration, state);
            var homePopulation = _population[entry.RegionId] + changes.Change(entry.RegionId)
                - (state.ServiceDeathsByResidence?.GetValueOrDefault(entry.RegionId) ?? 0);
            var weight = direct.GetValueOrDefault(entry.RegionId);
            var ledger = movements.GetValueOrDefault(entry.RegionId);
            var casualties = losses.GetValueOrDefault(entry.RegionId);
            if (casualtiesPolicy is { } estimates && weight > 0)
            {
                casualties ??= new(entry.RegionId);
                var residents = Math.Max(0, homePopulation - casualties.Deaths - casualties.AwaitingCare - (ledger?.Away ?? 0) - 1);
                if (fighting.ContainsKey(entry.RegionId))
                    weight *= Math.Clamp(residents / Math.Max(1d, homePopulation), 0, 1);
                var acute = scenario.GlobalCalibration && emergency?.On == date ?
                    (emergency.Aftermath?.AcuteBurden ?? 0) * (1 - relief.GetValueOrDefault(entry.RegionId).Rate) : 0;
                var expectedDeaths = Math.Max(weight * estimates.DeathsPerHighIntensityDay, residents * .008 * acute) + casualties.DeathRemainder;
                var expectedInjuries = Math.Max(weight * estimates.InjuriesPerHighIntensityDay, residents * .025 * acute) + casualties.InjuryRemainder;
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
            var shelter = emergency?.Plant?.Shelter ?? 0;
            if (ledger is null && weight == 0 && shelter == 0) continue;
            ledger ??= new(entry.RegionId, policy.HostRegionId);
            // Refugees temporarily staying here already have a separate home and
            // a migration balance. Do not enrol them in another displacement.
            homePopulation -= changes.Visitors(entry.RegionId);
            var limit = (int)Math.Min(policy.ShelterCapacity,
                Math.Max(0, homePopulation - (casualties?.Deaths ?? 0) - (casualties?.AwaitingCare ?? 0) - 1));
            // Sustained fighting makes evacuation more likely than a single strike.
            weight *= 1 + 18 * fighting.GetValueOrDefault(entry.RegionId);
            if (weight > 0 && governments != null)
            {
                var authority = state.Administration?.FirstOrDefault(a => a.RegionId == entry.RegionId)?.AccountingAuthority ??
                    _regions.GetValueOrDefault(entry.RegionId);
                if (authority != null && governments.TryGetValue(authority, out var hostState) &&
                    hostState.Directives is { Safeguards: { } protection } orders && orders.Term == hostState.GovernmentTerm &&
                    protection.Evacuation > date && protection.District == entry.RegionId)
                    weight *= 1.4;
            }
            var arrivals = weight > 0 ? Math.Min(Math.Max(0, limit - ledger.Away), (int)Math.Round(weight * policy.DailyArrivalsAtHighIntensity)) : 0;
            if (scenario.GlobalCalibration && emergency?.On == date && emergency.Aftermath is { } damage)
                arrivals = Math.Max(arrivals, (int)Math.Min(Math.Max(0, limit - ledger.Away),
                    Math.Max(0, homePopulation * .065 * damage.AcuteBurden)));
            if (shelter > ledger.Away)
                arrivals = Math.Max(arrivals, (int)Math.Min(Math.Max(0, Math.Min(limit, shelter) - ledger.Away),
                    Math.Max(1, policy.DailyArrivalsAtHighIntensity)));
            // A civil exclusion applies to part of the region. Once fighting
            // stops, residents outside it can return as shelter needs fall.
            var blocked = emergency?.Burden > .65 || scenario.GlobalCalibration &&
                emergency?.Aftermath?.Contamination > .18 && (emergency.Plant == null || emergency.Aftermath.Damage > 0);
            var returning = !blocked && weight == 0 && ledger.LastActiveOn is { } last &&
                date.DayNumber - last.DayNumber >= policy.MinimumQuietDays
                ? (int)Math.Min(Math.Max(0, ledger.Away - shelter), policy.DailyReturnCapacity) : 0;
            if (returning > 0 && scenario.Id == "world-2000")
                returning = Math.Min(returning, CivilianReturns.Remaining(ledger, migration));
            movements[entry.RegionId] = ledger with
            {
                Away = ledger.Away + arrivals - returning,
                DisplacedThisMonth = ledger.DisplacedThisMonth + arrivals,
                ReturnedThisMonth = ledger.ReturnedThisMonth + returning,
                LastActiveOn = weight > 0 || arrivals > 0 ? date : ledger.LastActiveOn
            };
        }
        if (scenario.Id == "world-2000")
        {
            var strikes = today.Where(r => IncidentWeight(r) > 0)
                .ToLookup(r => r.Incident.RegionId, r => r.Incident.DisputeId, StringComparer.Ordinal);
            foreach (var (region, weight) in weights)
            {
                if (weight <= 0 || !records.TryGetValue(region, out var item)) continue;
                var reports = (item.Reports ?? []).Where(r => r.On == date).Select(r => r.DisputeId)
                    .Concat(strikes[region]).ToHashSet();
                if (reports.Count == 0 && !days.Contains(region)) continue;
                var fronts = days[region].Select(d => d.BattleId).ToHashSet();
                var wars = state.Disputes.Where(w => w.WarSince != null &&
                    (reports.Contains(w.Id) || w.Battles.Any(b => fronts.Contains(b.Id))))
                    .Select(w => w.ActiveWarId ?? w.Id).Distinct().ToArray();
                if (wars.Length == 0) continue;
                var shares = item.WarExposure ?? ImmutableDictionary<string, double>.Empty;
                foreach (var key in wars) shares = shares.SetItem(key, shares.GetValueOrDefault(key) + weight / wars.Length);
                records[region] = item with { WarExposure = shares };
            }
        }
        return state with { CivilianImpacts = [.. records.Values], Displacement = [.. movements.Values], CivilianCasualties = [.. losses.Values] };
    }

    private static double IncidentWeight(StrategicIncidentRecord record) =>
        record.Mission is { } mission ? mission.Hits > 0 && mission.Contact.Target is
            StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.TransportLink ? Math.Min(.5, mission.Hits * .04) : 0 :
        record.MissileFlight is { Reached: 0 } ? 0 : record.Incident.Kind == StrategicIncidentKind.NuclearUse ? 8 :
        record.AirRaid is { } raid ? 2d * raid.Reached / raid.Committed : 2;

    public (SecurityState State, Dictionary<string, ConflictPressure>? Pressure) Close(SecurityState state, DateOnly month, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.CivilianImpacts is not { IsEmpty: false } records) return (state, null);
        var effects = new Dictionary<string, ConflictPressure>(StringComparer.Ordinal);
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var losses = (state.CivilianCasualties ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var evacuated = (state.Displacement ?? []).ToDictionary(d => d.OriginRegionId, d => d.Away);
        var settled = records.Select(item =>
        {
            var exposure = Math.Min(1, item.WeightedDays / days);
            // Some limits persist for the next period while services reopen.
            var emergency = state.NuclearAffairs?.Emergencies.FirstOrDefault(entry => entry.RegionId == item.RegionId);
            var recentCombat = Math.Max(exposure, item.LastExposure * .35);
            var effective = Math.Max(recentCombat, .3 * (emergency?.Burden ?? 0));
            // Service pressure persists after local combat ends. Carrying it as
            // fighting would block all return permits even outside the exclusion.
            var securityExposure = emergency is { Plant.Land: > 0, Aftermath.Damage: 0 }
                ? recentCombat : effective;
            var policy = _policies[item.RegionId];
            const string type = "conflict_civilian_impacts";
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.RegionId}");
            var awaiting = losses.GetValueOrDefault(item.RegionId)?.AwaitingCare ?? 0;
            var extraCare = (int)Math.Min(int.MaxValue,
                Math.Round(policy.AdditionalCareDemand * effective, MidpointRounding.AwayFromZero) + awaiting);
            var absent = Math.Clamp(evacuated.GetValueOrDefault(item.RegionId) / Math.Max(1d, _population[item.RegionId]), 0, 1);
            var productionLoss = effective * policy.ProductionCapacityLoss;
            if (scenario.GlobalCalibration)
            {
                var disruption = Math.Clamp(item.ServiceDisruption, 0, 1);
                productionLoss += (1 - productionLoss) * Math.Min(.6, effective *
                    (.16 * exposure + .22 * disruption + .5 * absent));
            }
            var protectedShare = item.WeightedDays > 0 ? item.ProtectedCareDays / item.WeightedDays : 0;
            var treatmentLoss = (effective - exposure * protectedShare) * policy.TreatmentCapacityLoss;
            if (scenario.GlobalCalibration && emergency?.Aftermath is { } hazard)
            {
                var disruption = Math.Max(hazard.Damage, hazard.Contamination);
                productionLoss = Math.Max(productionLoss, .65 * disruption);
                treatmentLoss = Math.Max(treatmentLoss, .55 * disruption);
                extraCare = (int)Math.Min(int.MaxValue, extraCare + Math.Round((.0007 * hazard.Contamination + .0002 * (emergency.Plant?.Water ?? 0)) * _population[item.RegionId]));
            }
            var overload = awaiting / Math.Max(1d, _population.GetValueOrDefault(item.RegionId) * .003);
            var collapse = scenario.Id == "world-2000" ? Math.Clamp(.7 * item.CareCollapse +
                effective * (.2 * effective + .4 * Math.Min(1, overload)) * (1 - protectedShare), 0, .85) : 0;
            // The protected capacity is already excluded from direct loss and current
            // collapse. Do not expose it again when combining the two effects.
            treatmentLoss = Math.Clamp(treatmentLoss + (1 - effective * policy.TreatmentCapacityLoss) * collapse, 0, 1);
            var report = effective >= 0.0001 || awaiting > 0 || collapse >= .001;
            if (report)
            {
                var damage = exposure * policy.CapitalDamageSharePerMonth;
                if (scenario.GlobalCalibration && emergency?.On >= month && emergency.On < date && emergency.Aftermath != null)
                    damage = Math.Max(damage, emergency.Aftermath.CapitalLossThisMonth);
                effects.Add(item.RegionId, new(productionLoss, treatmentLoss, extraCare, id, damage));
                events.Add(new(id, type, date, _regions[item.RegionId], item.RegionId, "Conflict constrains civilian activity",
                    FormattableString.Invariant($"Production capacity fell {productionLoss:P1}, treatment capacity fell {treatmentLoss:P1} and {extraCare} additional treatments were requested. The capital stock lost {damage:P1} of its opening value."),
                    item.IncidentCauseId ?? emergency?.CauseId ?? item.LastCauseId));
            }
            return item with
            {
                CareCollapse = collapse,
                WarExposure = item.WarExposure?.Where(p => p.Value > .000000001)
                    .ToImmutableDictionary(p => p.Key, p => p.Value * .35),
                WeightedDays = 0,
                ProtectedCareDays = 0,
                ServiceDisruption = scenario.Id == "world-2000" ? Math.Clamp(.45 * productionLoss + .55 * treatmentLoss +
                    Math.Min(.25, awaiting / Math.Max(1d, _population.GetValueOrDefault(item.RegionId) * .01)), 0, 1) : 0,
                LastExposure = securityExposure >= 0.0001 ? securityExposure : 0,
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
