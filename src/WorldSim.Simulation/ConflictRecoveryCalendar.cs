using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictRecoveryCalendar(Scenario scenario, SecurityDefinition definition)
{
    private readonly Dictionary<string, long> _population = scenario.Countries.SelectMany(country => country.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);

    public SecurityState CountServiceLosses(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (definition.ServiceLosses is not { IsEmpty: false } rules || state.BattleUpdates.IsDefaultOrEmpty) return state;
        var defense = state.Defense.ToBuilder();
        var losses = (state.ServiceLosses ?? []).ToDictionary(item => (item.CountryId, item.Branch));
        foreach (var rule in rules)
        {
            if (!state.BattleUpdates.Any(day => day.RegionId == rule.RegionId && day.Calculation is not null &&
                day.Participation?.Any(item => item.CountryId == rule.CountryId) == true)) continue;
            var force = defense.FirstOrDefault(item => item.CountryId == rule.CountryId);
            if (force?.Composition is not { } composition || force.ActivePersonnel is not { } active) continue;
            var groups = ArmyFormations.For(composition).ToBuilder();
            var lost = RemovePersonnel(groups, rule.Branch, rule.RegionId, rule.PersonnelPerActiveDay, includeMoving: false);
            if (lost == 0) continue;
            var stationed = ArmyFormations.Apply(composition, groups, date);
            var services = stationed.Services.Select(service =>
            {
                var plan = service.Plan;
                if (plan.Branch != rule.Branch || plan.Personnel is not { } personnel) return service;
                var remaining = Math.Max(0, personnel - lost);
                return service with
                {
                    Plan = plan with
                    {
                        Personnel = remaining,
                        Infantry = plan.Infantry is { } infantry ? Math.Min(infantry, remaining) : null,
                        SubmarinePersonnel = plan.SubmarinePersonnel is { } submarine ? Math.Min(submarine, remaining) : null
                    }
                };
            }).ToImmutableArray();
            defense[defense.IndexOf(force)] = force with { ActivePersonnel = active - lost, Composition = stationed with { Services = services } };
            var key = (rule.CountryId, rule.Branch);
            losses[key] = new(rule.CountryId, rule.Branch, (losses.GetValueOrDefault(key)?.PersonnelUnavailable ?? 0) + lost, date);
            const string type = "military_casualties_recorded";
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{rule.CountryId}-{rule.RegionId}-{rule.Branch}"),
                type, date, rule.CountryId, rule.RegionId, "Military casualties recorded",
                FormattableString.Invariant($"{lost:N0} personnel became unavailable for active duty."), null));
        }
        return state with { Defense = defense.ToImmutable(), ServiceLosses = [.. losses.Values] };
    }

    internal static int RemovePersonnel(ImmutableArray<ArmyFormation>.Builder groups, MilitaryBranch branch, string region, int requested,
        bool includeMoving = true)
    {
        var remaining = requested;
        for (var index = groups.Count - 1; index >= 0 && remaining > 0; index--)
        {
            var group = groups[index];
            if (group.Branch != branch || group.RegionId != region || !includeMoving && group.Movement is not null) continue;
            var removed = Math.Min(remaining, group.Personnel);
            if (removed == group.Personnel) groups.RemoveAt(index);
            else groups[index] = group with { Personnel = group.Personnel - removed };
            remaining -= removed;
        }
        return requested - remaining;
    }

    public SecurityState SettleVitalBalances(SecurityState state, DateOnly month, MigrationState? migration)
    {
        if (definition.VitalRates is not { IsEmpty: false } rates) return state;
        var previous = (state.VitalBalances ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var changes = DisplacementLedger.PresenceChanges(state, migration);
        return state with { VitalBalances = [.. rates.Select(rate =>
        {
            var old = previous.GetValueOrDefault(rate.RegionId);
            var population = Math.Max(1, _population[rate.RegionId] + changes.GetValueOrDefault(rate.RegionId));
            var birthForecast = rate.AnnualBirthRate * population / 12 + (old?.BirthRemainder ?? 0);
            var deathForecast = rate.AnnualOrdinaryDeathRate * population / 12 + (old?.DeathRemainder ?? 0);
            var births = (long)Math.Floor(birthForecast);
            var deaths = Math.Min(population - 1, (long)Math.Floor(deathForecast));
            return new RegionalVitalBalance(rate.RegionId, (old?.TotalBirths ?? 0) + births,
                (old?.TotalOrdinaryDeaths ?? 0) + deaths, births, deaths,
                birthForecast - Math.Floor(birthForecast), deathForecast - Math.Floor(deathForecast), month);
        })] };
    }
}
