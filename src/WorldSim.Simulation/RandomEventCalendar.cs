using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class RandomEventCalendar
{
    private readonly Scenario _scenario;
    private readonly RegionDefinition[] _regions;
    private readonly int[][] _countryRegions;
    private readonly Target[] _countries;
    private readonly Target[] _regionalTargets;
    private readonly Dictionary<string, Target[]> _targets;
    private readonly (EventDefinition Definition, uint Hash, double Chance)[] _rules;
    private readonly Dictionary<string, EventDefinition> _definitions;
    private readonly Dictionary<(string Scope, string Id), Target> _targetIndex;
    private readonly Dictionary<string, StapleRegion> _harvest;
    private readonly HashSet<(string CountryId, DateOnly Month)> _authoredHarvests;
    private readonly Dictionary<string, int> _visitorSeason;
    private readonly Dictionary<string, RegionalServiceDefinition> _services;
    private readonly HashSet<string> _banking;
    private readonly HashSet<string> _ports;
    private readonly HashSet<string> _modeledDisputes;
    private readonly HashSet<string> _landBorders;

    internal static bool ProlongedDrought(Community? community) => community is { Water: < .5 }
        && (community.DryMonths >= 3 || community is { DryMonths: > 0, DroughtStress: >= .55 });

    public RandomEventCalendar(Scenario scenario, int[][] countryRegions)
    {
        _scenario = scenario;
        _countryRegions = countryRegions;
        _regions = [.. scenario.Countries.SelectMany(country => country.Regions)];
        _countries = [.. scenario.Countries.Select((country, index) => Target.Create(country.Id, index))];
        _regionalTargets = new Target[_regions.Length];
        for (var country = 0; country < countryRegions.Length; country++)
            foreach (var region in countryRegions[country])
                _regionalTargets[region] = Target.Create(_regions[region].Id, country, region);

        _services = (scenario.PublicServices?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var admissions = _services.Values.Where(item => item.Education is not null)
            .Select(item => item.AdmissionMonth ?? scenario.PublicServices!.AdmissionMonth).Distinct().Count();
        _rules = [.. (scenario.RandomEvents ?? []).Where(item => item.Runtime is not null &&
            !(scenario.GlobalCalibration && scenario.Security != null && item.Id == "presidential_assassination"))
            .OrderBy(item => item.Id, StringComparer.Ordinal).Select(item => (item, Hash(item.Id), MonthlyChance(item, admissions)))
            .Where(item => item.Item3 > 0)];
        _definitions = _rules.ToDictionary(item => item.Definition.Id, item => item.Definition, StringComparer.Ordinal);
        var scopes = _rules.Select(rule => TargetScope(rule.Definition)).ToHashSet(StringComparer.Ordinal);
        var countriesById = _countries.ToDictionary(target => target.Id, StringComparer.Ordinal);
        var regionsById = _regionalTargets.ToDictionary(target => target.Id, StringComparer.Ordinal);
        var links = scenario.EnergyLinks.Select(link => (link.FromRegionId, link.ToRegionId))
            .Concat((scenario.FoodMarket?.Links ?? []).Where(link => !link.EmergencyImport)
                .Select(link => (link.FromRegionId, link.ToRegionId)))
            .Concat((scenario.Tourism?.Links ?? []).Select(link => (link.FromRegionId, link.ToRegionId)))
            .Concat((scenario.PublicServices?.HealthcareLinks ?? []).Select(link => (link.ResidenceRegionId, link.ProviderRegionId)))
            .Where(link => regionsById.ContainsKey(link.Item1) && regionsById.ContainsKey(link.Item2));
        var countryLinks = links.Select(link => (_countries[regionsById[link.Item1].Country].Id,
                _countries[regionsById[link.Item2].Country].Id))
            .Concat((scenario.Security?.Disputes ?? []).Where(d => d.SideA != d.SideB).Select(dispute => (dispute.SideA, dispute.SideB)))
            .Where(link => countriesById.ContainsKey(link.Item1) && countriesById.ContainsKey(link.Item2));
        _landBorders = (scenario.Security?.FormationNetwork?.Links ?? []).Where(link => !link.SeaCrossing &&
                regionsById.ContainsKey(link.From) && regionsById.ContainsKey(link.To))
            .Select(link => BilateralDiplomacy.Key(_countries[regionsById[link.From].Country].Id,
                _countries[regionsById[link.To].Country].Id)).ToHashSet(StringComparer.Ordinal);
        _modeledDisputes = (scenario.Security?.Disputes ?? []).Where(dispute => dispute.Modeled)
            .Select(dispute => dispute.Id).ToHashSet(StringComparer.Ordinal);

        _targets = new(StringComparer.Ordinal)
        {
            ["region"] = _regionalTargets,
            ["country"] = _countries,
            ["regionPair"] = scopes.Contains("regionPair") ? Pairs(links, regionsById) : [],
            ["pair"] = scopes.Contains("pair") ? Pairs(countryLinks, countriesById) : [],
            ["diplomacy"] = scenario.Security != null && scopes.Contains("diplomacy") ? DiplomaticPairs(_countries) : [],
            ["world"] = [Target.Create("world", -1)],
        };
        _targetIndex = new(_targets.Values.Sum(items => items.Length));
        foreach (var (scope, targets) in _targets)
            foreach (var target in targets) _targetIndex.Add((scope, target.Id), target);
        _harvest = (scenario.FoodMarket?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        _authoredHarvests = (scenario.SeasonalHarvestShortfalls ?? []).Select(item => (item.CountryId, item.Month))
            .Concat((scenario.HarvestWeather?.ObservedHarvests ?? []).Select(item => (item.CountryId, item.Month))).ToHashSet();
        var destinations = (scenario.Tourism?.Links ?? []).Select(link => link.ToRegionId).ToHashSet(StringComparer.Ordinal);
        _visitorSeason = (scenario.Tourism?.Destinations ?? []).Where(item => destinations.Contains(item.RegionId))
            .ToDictionary(item => item.RegionId,
                item => Enumerable.Range(1, 12).MaxBy(month => item.SeasonWeights[month - 1]), StringComparer.Ordinal);
        _banking = (scenario.Banking ?? []).Select(item => item.CountryId).ToHashSet(StringComparer.Ordinal);
        _ports = (scenario.CivilTransport?.Terminals ?? []).Where(item => item.Mode == "port")
            .Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
    }

    private static double MonthlyChance(EventDefinition item, int admissions)
    {
        var probability = item.Runtime!.Probability ?? item.BaseProbability;
        if (item.Runtime.Effect == "school")
            return item.Scope == "world" && admissions > 1 ? 1 - Math.Pow(1 - probability, 1d / admissions) : probability;
        if (item.Runtime.Effect == "harvest" && (item.Scope is "region" or "regionPair"))
            return probability;
        var months = item.Period switch { "year" => 12, "quarter" => 3, _ => 1 };
        var calendar = (item.Runtime.Conditions ?? []).Where(condition => condition.Metric is "month" or "localSeasonMonth").ToArray();
        if (calendar.Length > 0)
            months = Math.Min(months, Enumerable.Range(1, 12).Count(month => calendar.All(condition => Matches(condition, month))));
        if (months == 0) return 0;
        return 1 - Math.Pow(1 - probability, 1d / months);
    }

    private static bool Matches(EventCondition condition, double value) =>
        (condition.AtLeast is not { } lower || value >= lower) && (condition.Below is not { } upper || value < upper);

    public RandomEventMonth Close(WorldState world, DateOnly month, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var result = new RandomEventMonth();
        var disputes = BilateralDiplomacy.IndexDisputes(world.Security?.Disputes ?? [], _modeledDisputes);
        var occurrences = new Dictionary<(string Event, string Target), RandomEventOccurrence>();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var aggregate = new Dictionary<(string Metric, int Country), double?>();
        foreach (var occurrence in world.RandomEvents ?? [])
        {
            if (!_definitions.TryGetValue(occurrence.EventId, out var item) ||
                !_targetIndex.TryGetValue((TargetScope(item), occurrence.TargetId), out var target)) continue;
            var key = (occurrence.EventId, occurrence.TargetId);
            if (occurrence.DueOn is { } due && due <= date)
            {
                Apply(item, target);
                if (occurrence.NextEligibleOn > date) occurrences.Add(key, occurrence with { DueOn = null });
            }
            else if (occurrence.DueOn is not null || occurrence.NextEligibleOn > date)
                occurrences.Add(key, occurrence);
        }

        foreach (var (item, hash, chance) in _rules)
        {
            if (item.OnsetDelayMonths > 0 && date.Year * 12 + date.Month + item.OnsetDelayMonths > 9999 * 12 + 12) continue;
            var effectMonth = month.AddMonths(item.OnsetDelayMonths);
            foreach (var target in _targets[TargetScope(item)])
            {
                // A draw is keyed by month and candidate, so a failed precondition consumes no random state.
                if (Roll(_scenario.EventSeed, month, hash, target.Hash) >= chance) continue;
                var key = (item.Id, target.Id);
                if (occurrences.ContainsKey(key)) continue;
                if (item.Period == "election" && !ElectionThisMonth(world.Countries[target.Country], month, date)) continue;
                if (item.OnsetDelayMonths == 0)
                {
                    if (!Apply(item, target)) continue;
                }
                else if (!EligibleTargets(item, target, effectMonth).Any()) continue;

                var due = item.OnsetDelayMonths == 0 ? (DateOnly?)null : date.AddMonths(item.OnsetDelayMonths);
                var cooldown = Math.Max(item.OnsetDelayMonths + 1, item.CooldownMonths);
                occurrences.Add(key, new(item.Id, target.Id, due, AddMonths(date, cooldown)));
            }
        }

        result.Occurrences = occurrences.Count == 0 ? null : [.. occurrences.Values];
        return result;

        bool Apply(EventDefinition item, Target target)
        {
            var rule = item.Runtime!;
            var effect = rule.Effect;
            var id = $"random/{date:yyyy-MM-dd}/{item.Id}/{target.Id}";
            var affected = 0;
            foreach (var selected in EligibleTargets(item, target, month))
            {
                if (effect == "relations")
                {
                    var diplomacy = Relation(selected, selected.Other!);
                    result.AddRelation(selected.Id, diplomacy.Score, diplomacy.Dispute, rule.Amount);
                    affected++;
                    continue;
                }

                if (selected.Region >= 0)
                {
                    result.Add(effect, CountryEffect(effect) ? selected.Country : selected.Region, rule.Amount, id);
                    affected++;
                }
                else if (CountryEffect(effect))
                {
                    if (effect == "presidentialSuccession" && result.Get(effect, selected.Country).Cause is not null) continue;
                    result.Add(effect, selected.Country, rule.Amount, id);
                    affected++;
                }
                else
                {
                    foreach (var index in _countryRegions[selected.Country])
                    {
                        if (!EffectAvailable(item, _regionalTargets[index], month)) continue;
                        result.Add(effect, index, rule.Amount, id);
                        affected++;
                    }
                }
            }

            if (affected == 0) return false;
            var explanation = RandomEventMonth.Describe(rule) +
                (target.Other is { } other ? $" Do stejného děje vstupuje také {TerritoryName(other)}." : "");
            if (target.Country < 0) explanation += $" Celkový počet zasažených území je {affected}.";
            if (effect == "presidentialSuccession")
                explanation = $"Zemřel prezident. {explanation}";
            events.Add(new(id, $"random_{item.Id}", date, target.Country < 0 ? "" : _countries[target.Country].Id,
                target.Region < 0 ? null : _regions[target.Region].Id, item.Name!, explanation, null,
                PartnerCountryId: effect == "relations" ? target.Other!.Id : null));
            return true;
        }

        IEnumerable<Target> EligibleTargets(EventDefinition item, Target target, DateOnly when)
        {
            var effect = item.Runtime!.Effect;
            if (target.Country < 0)
            {
                foreach (var candidate in CountryEffect(effect) ? _countries : _regionalTargets)
                    if (Eligible(item, candidate, when, null)) yield return candidate;
                yield break;
            }

            if (target.Other is not { } other)
            {
                if (Eligible(item, target, when, null)) yield return target;
                yield break;
            }

            var diplomacy = item.Scope == "pair" && world.Security is not null ? Relation(target, other) : (DiplomaticContext?)null;
            if (!Eligible(item, target, when, diplomacy) || !Eligible(item, other, when, diplomacy)) yield break;
            yield return target;
            if (effect != "relations" && (!CountryEffect(effect) || target.Country != other.Country)) yield return other;
        }

        DiplomaticContext Relation(Target target, Target other)
        {
            var first = _countries[target.Country].Id;
            var opening = BilateralDiplomacy.Opening(_scenario.Security, first, other.Id);
            var dispute = disputes.GetValueOrDefault(target.Id);
            var score = BilateralDiplomacy.Score(first, other.Id, opening, dispute, world.Security?.DiplomaticRelations);
            return new(score, dispute, _landBorders.Contains(target.Id));
        }

        bool Eligible(EventDefinition item, Target target, DateOnly when, DiplomaticContext? diplomacy)
        {
            if (item.Runtime!.Effect == "relations" && diplomacy is null || !EffectAvailable(item, target, when))
                return false;
            foreach (var condition in item.Runtime.Conditions ?? [])
            {
                var value = Metric(condition.Metric, target, when, diplomacy);
                if (value is not { } actual || !Matches(condition, actual)) return false;
            }
            return true;
        }

        bool EffectAvailable(EventDefinition item, Target target, DateOnly when)
        {
            var country = world.Countries[target.Country];
            var effect = item.Runtime!.Effect;
            if (effect == "presidentialSuccession")
                return country.Institutions?.HasState != false &&
                    _scenario.Countries[target.Country].ExecutiveElectionLaw is { } law &&
                    law.Office.Contains("president", StringComparison.OrdinalIgnoreCase) &&
                    country.ExecutiveCycle is { Officeholder: { Name: not null, Acting: false }, PendingTransition: null, Runoff: null } cycle &&
                    !ExecutiveCalendar.IsDue(cycle, law, date);
            if (effect == "approval") return country.Institutions?.HasState != false;
            if (effect == "safety") return country.Safety is not null;
            if (effect == "credit") return _banking.Contains(country.Id) && country.Institutions?.UsesMoney != false;
            if (effect == "relations") return country.Institutions?.HasState != false;
            if (target.Region < 0)
                return _countryRegions[target.Country].Any(index => EffectAvailable(item, _regionalTargets[index], when));
            return effect switch
            {
                "harvest" => _harvest.TryGetValue(_regions[target.Region].Id, out var crop) && crop.AnnualHarvest > 0 &&
                    crop.Fraction(when.Month) > 0 && !_authoredHarvests.Contains((country.Id, when)) &&
                    !(_scenario.FoodMarket?.Shortfall is { } shortfall && shortfall.RegionId == crop.RegionId && shortfall.Month == when),
                "tourism" => _visitorSeason.TryGetValue(_regions[target.Region].Id, out var season) &&
                    (item.Period != "season" || season == when.Month),
                "school" => _services.GetValueOrDefault(_regions[target.Region].Id)?.Education is not null &&
                    (_services[_regions[target.Region].Id].AdmissionMonth ?? _scenario.PublicServices!.AdmissionMonth) == when.Month,
                "care" => _services.GetValueOrDefault(_regions[target.Region].Id)?.Healthcare is not null,
                _ => item.Period != "season" || when.Month == (_regions[target.Region].Latitude >= 0 ? 6 : 12),
            };
        }

        double? Metric(string metric, Target target, DateOnly when, DiplomaticContext? diplomacy)
        {
            var country = world.Countries[target.Country];
            return metric switch
            {
                "safety" => country.Safety?.SenseOfSafety,
                "approval" => country.GovernmentSupport,
                "courtBacklog" => country.Safety?.OpenCourtCases,
                "month" => when.Month,
                "localSeasonMonth" => target.Region < 0 ? null : (when.Month - 1 + (_regions[target.Region].Latitude < 0 ? 6 : 0)) % 12 + 1,
                "badLoans" => country.Banking?.Balance.NonperformingShare * 100,
                "bankCapital" => country.Banking?.Balance.CapitalRatio * 100,
                "coalition" => country.Assembly?.Cabinet is { Count: > 1 } ? 1 : 0,
                "government" => country.Institutions?.HasState == false || country.Assembly?.Caretaker == true ? 0 : 1,
                "minorityCabinet" => country.Assembly is { Caretaker: false, Cabinet: { Count: > 0 } cabinet } assembly &&
                    cabinet.Sum(id => assembly.Seats.GetValueOrDefault(id)) < assembly.Majority() ? 1 : 0,
                "state" => country.Institutions?.HasState == false ? 0 : 1,
                "civicIssue" => country.Safety?.Issues.Any(issue => (target.Region < 0 || issue.RegionId == _regions[target.Region].Id)
                    && issue.Status != "Resolved") == true ? 1 : 0,
                "conflict" => world.Security is { } security && security.Disputes.Any(dispute => dispute.Involves(country.Id)) ? 1 : 0,
                "relation" => diplomacy is { } pair ? (pair.Score.FromFirst + pair.Score.FromSecond) / 2 : null,
                "sharedBorder" => diplomacy is { } border ? (border.SharedBorder ? 1 : 0) : null,
                "bilateralDispute" => diplomacy is { } relationship ? (HasDispute(relationship.Dispute) ? 1 : 0) : null,
                "coastal" => target.Region >= 0 ? (_ports.Contains(_regions[target.Region].Id) ? 1 : 0) :
                    (_countryRegions[target.Country].Any(index => _ports.Contains(_regions[index].Id)) ? 1 : 0),
                "recentFlood" => (world.RandomEvents ?? []).Any(occurrence => occurrence.TargetId == target.Id &&
                    occurrence.EventId is "river_flood" or "spring_snowmelt_flood" && occurrence.DueOn is null && occurrence.NextEligibleOn >= date) ? 1 : 0,
                _ => target.Region < 0 ? Aggregate(metric, target.Country) : RegionalMetric(metric, target.Region),
            };
        }

        bool HasDispute(DisputeState? dispute) => dispute is not null &&
            (!_modeledDisputes.Contains(dispute.Id) || dispute.WarSince is not null && dispute.PeaceOn is null);

        double? Aggregate(string metric, int country)
        {
            var key = (metric, country);
            if (aggregate.TryGetValue(key, out var cached)) return cached;
            double weighted = 0, total = 0;
            var opening = _scenario.Countries[country].Opening ?? OpeningStatistics.Default;
            foreach (var index in _countryRegions[country])
            {
                if (RegionalMetric(metric, index) is not { } value) continue;
                var definition = _regions[index];
                var region = world.Regions[index];
                var residents = Residents(definition);
                var weight = metric switch
                {
                    "employment" => region.Accounts?.LaborForce ?? residents * (definition.Opening ?? opening).LaborForceShare,
                    "energy" => definition.IndustrialEnergy,
                    "industrialShare" => definition.MonthlyOutputMillions,
                    "food" => region.Accounts?.Food?.Demand ?? 0,
                    "tourismOccupancy" => region.Accounts?.Tourism?.AvailableBedNights ?? 0,
                    "education" => region.PublicServices?.Education?.Capacity.Demand ?? residents,
                    "health" => region.PublicServices?.Healthcare?.Capacity.Demand ?? residents,
                    _ => residents,
                };
                weighted += value * weight;
                total += weight;
            }
            var result = metric == "population" ? total : total > 0 ? weighted / total : (double?)null;
            aggregate.Add(key, result);
            return result;
        }

        long Residents(RegionDefinition region) => Math.Max(0, region.Population + presence.GetValueOrDefault(region.Id));

        double? RegionalMetric(string metric, int index)
        {
            var region = world.Regions[index];
            var definition = _regions[index];
            return metric switch
            {
                "population" => Residents(definition),
                "latitude" => Math.Abs(definition.Latitude),
                "industrialShare" => definition.IndustrialShare * 100,
                "employment" => region.Employment * 100,
                "purchasingPower" => region.PurchasingPower,
                "satisfaction" => region.Satisfaction,
                "education" => region.EducationCoverage * 100,
                "health" => region.HealthCoverage * 100,
                "energy" => region.EnergyCoverage * 100,
                "food" => region.Accounts?.Food is { Demand: > 0 } food ? 100 * food.Consumed / food.Demand : null,
                "tourismOccupancy" => region.Accounts?.Tourism?.Occupancy * 100,
                "seismicExposure" => _scenario.SeismicRegions?.Contains(definition.Id) == true ? 1 : 0,
                "prolongedDrought" => ProlongedDrought(region.Community) ? 1 : 0,
                "volcanicExposure" => _scenario.VolcanicRegions?.Contains(definition.Id) == true ? 1 : 0,
                "ruggedness" => _scenario.History?.Terrain.GetValueOrDefault(definition.Id)?.RuggedShare * 100,
                "surfaceWater" => _scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(definition.Id)?.LandCover is { } cover
                    ? 100 * (cover.Shares.GetValueOrDefault("Water") + cover.Shares.GetValueOrDefault("Wetland vegetation")) : null,
                _ => null,
            };
        }
    }

    private string TerritoryName(Target target) => target.Region < 0
        ? _scenario.Countries[target.Country].Name : _regions[target.Region].Name;

    private static bool CountryEffect(string effect) => effect is "approval" or "safety" or "credit" or "presidentialSuccession";

    private static string TargetScope(EventDefinition item) => item.Runtime!.Effect == "relations" ? "diplomacy" : item.Scope;

    private static bool ElectionThisMonth(CountryState country, DateOnly start, DateOnly end) =>
        country.ElectionCycle?.LastElection is { } legislative && legislative >= start && legislative < end ||
        country.ExecutiveCycle?.LastElection is { } executive && executive >= start && executive < end;

    private static DateOnly AddMonths(DateOnly date, int months) =>
        date.AddMonths(Math.Min(months, (9999 - date.Year) * 12 + 12 - date.Month));

    private static Target Pair(Target first, Target second)
    {
        var key = BilateralDiplomacy.Key(first.Id, second.Id);
        return first with { Id = key, Hash = Hash(key), Other = second };
    }

    // Diplomatic events cover all unordered pairs, even without trade links.
    // Sorting the countries once preserves the original two-key event order.
    private static Target[] DiplomaticPairs(Target[] countries)
    {
        var ordered = countries.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var result = new Target[ordered.Length * (ordered.Length - 1) / 2];
        var next = 0;
        for (var i = 0; i < ordered.Length; i++)
            for (var j = i + 1; j < ordered.Length; j++) result[next++] = Pair(ordered[i], ordered[j]);
        return result;
    }

    private static Target[] Pairs(IEnumerable<(string, string)> pairs, Dictionary<string, Target> lookup)
    {
        var distinct = new HashSet<(string First, string Second)>();
        foreach (var (a, b) in pairs)
            if (a != b) distinct.Add(string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a));
        var ordered = distinct.ToArray();
        Array.Sort(ordered, static (a, b) =>
        {
            var first = string.CompareOrdinal(a.First, b.First);
            return first != 0 ? first : string.CompareOrdinal(a.Second, b.Second);
        });
        var result = new Target[ordered.Length];
        for (var i = 0; i < ordered.Length; i++)
            result[i] = Pair(lookup[ordered[i].First], lookup[ordered[i].Second]);
        return result;
    }

    internal static uint Hash(string value) => Append(2166136261u, value);

    internal static uint Append(uint hash, ReadOnlySpan<char> value)
    {
        foreach (var character in value) hash = unchecked((hash ^ character) * 16777619u);
        return hash;
    }

    // The target key for an individual draw is still "{id}/{index}".
    // Reuse the prefix within a cohort without sharing any mutable RNG state.
    internal static uint AppendIndex(uint prefix, int index)
    {
        Span<char> digits = stackalloc char[11];
        index.TryFormat(digits, out var length, provider: System.Globalization.CultureInfo.InvariantCulture);
        return Append(prefix, digits[..length]);
    }

    internal static double Sample(int seed, DateOnly month, string channel, string target) =>
        Roll(seed, month, Hash(channel), Hash(target));

    internal static double Roll(int seed, DateOnly month, uint eventHash, uint targetHash)
    {
        var bits = ((ulong)eventHash << 32) | targetHash;
        bits ^= unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (uint)month.DayNumber * 0xD6E8FEB86659FD93UL);
        bits = unchecked((bits ^ (bits >> 30)) * 0xBF58476D1CE4E5B9UL);
        bits = unchecked((bits ^ (bits >> 27)) * 0x94D049BB133111EBUL);
        return ((bits ^ (bits >> 31)) >> 11) * (1d / (1UL << 53));
    }

    private sealed record Target(string Id, uint Hash, int Country, int Region, Target? Other = null)
    {
        public static Target Create(string id, int country, int region = -1) =>
            new(id, RandomEventCalendar.Hash(id), country, region);
    }

    private readonly record struct DiplomaticContext(BilateralScore Score, DisputeState? Dispute, bool SharedBorder);
}
