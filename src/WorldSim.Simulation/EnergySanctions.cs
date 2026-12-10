using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class EnergySanctions(Scenario scenario, ImmutableArray<EnergySanction> definitions)
{
    private readonly Dictionary<string, EnergySanction> _definitions = definitions.ToDictionary(item => item.Id, StringComparer.Ordinal);
    private readonly Dictionary<string, string> _tradeCases = (scenario.Security?.TradeCases ?? [])
        .Where(item => item.Panel?.RestrictionId is not null)
        .ToDictionary(item => item.Panel!.RestrictionId!, item => item.Id, StringComparer.Ordinal);
    private readonly (string From, string To)[] _owners = Routes(scenario);
    private readonly (string From, string To)[] _stapleOwners = StapleRoutes(scenario);

    public SecurityState Advance(SecurityState security, DateOnly date, IReadOnlyDictionary<string, CountryState>? governments,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        var records = security.Sanctions ?? [];
        foreach (var item in definitions.Where(item => item.ApprovedOn == date))
        {
            if (item.ProposalId is { } requirement &&
                security.InternationalDecisions?.Any(vote => vote.ProposalId == requirement && vote.Adopted) != true) continue;
            records = records.Add(new(item.Id, date));
            Report(events, item, date, "sanction_approved", RestrictionName(item) + " approved", item.Purpose);
        }
        return security with { Sanctions = [.. records.Select(record => Update(record, security, date, governments, events))] };
    }

    public SecurityState Settle(SecurityState security, DateOnly month, double[] flows, out string?[]? routeCauses,
        SanctionInstrument instrument = SanctionInstrument.Energy, string? excluding = null)
    {
        routeCauses = null;
        if (security.Sanctions is not { IsEmpty: false } records) return security;
        var restricted = new Dictionary<string, double>(StringComparer.Ordinal);
        var origins = new string?[flows.Length];
        var owners = instrument == SanctionInstrument.Staples ? _stapleOwners : _owners;
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var active = records.Where(item => item.Id != excluding && _definitions[item.Id].Instrument == instrument && item.ImplementedOn is { } implemented &&
            implemented.DayNumber < month.DayNumber + days && (item.EndedOn is null || item.EndedOn > month))
            .OrderBy(item => item.ImplementedOn).ThenBy(item => item.Id, StringComparer.Ordinal)
            .ToLookup(item => (_definitions[item.Id].Issuer, _definitions[item.Id].Target));
        for (var index = 0; index < owners.Length; index++)
        {
            var matches = active[owners[index]].ToArray();
            if (matches.Length == 0 || flows[index] <= 0) continue;
            var daily = flows[index] / days;
            double settled = 0;
            for (var offset = 0; offset < days; offset++)
            {
                var date = month.AddDays(offset);
                var remaining = daily;
                foreach (var item in matches.Where(item => item.ImplementedOn <= date && (item.EndedOn is null || item.EndedOn > date)))
                {
                    var lost = remaining * _definitions[item.Id].RestrictedShare;
                    if (lost <= 0) continue;
                    remaining -= lost;
                    restricted[item.Id] = restricted.GetValueOrDefault(item.Id) + lost;
                    origins[index] ??= EventId(item.ImplementedOn!.Value, "sanction_in_effect", item.Id);
                }
                settled += remaining;
            }
            flows[index] = settled;
        }
        routeCauses = origins;
        if (excluding is not null) return security;
        return security with
        {
            Sanctions = [.. records.Select(item => _definitions[item.Id].Instrument == instrument
            ? item with { LastSettledMonth = month, LastContractUnitsRestricted = restricted.GetValueOrDefault(item.Id) } : item)]
        };
    }

    private SanctionState Update(SanctionState record, SecurityState security, DateOnly date,
        IReadOnlyDictionary<string, CountryState>? governments, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (record.EndedOn is not null) return record;
        var input = _definitions[record.Id];
        var tradeCase = _tradeCases.GetValueOrDefault(input.Id);
        if (tradeCase is not null && security.TradeCases?.Any(item => item.CaseId == tradeCase && item.Panel?.ImplementedOn == date) == true)
        {
            Report(events, input, date, "sanction_ended", RestrictionName(input) + " lifted",
                "The respondent implemented the adopted trade panel finding.", TradeCaseCalendar.PanelEventId(tradeCase, "trade_panel_implemented"));
            return record with { EndedOn = date };
        }
        var settled = input.EndIfDisputeSettled is { } dispute && security.Disputes.Any(item => item.Id == dispute && item.PeaceOn is not null);
        if (record.ReviewedOn is null && input.ReviewOn == date)
        {
            record = record with { ReviewedOn = date };
            Report(events, input, date, "sanction_reviewed", RestrictionName(input) + " reviewed",
                settled ? "A peace agreement meets the condition for lifting this restriction." : "The restriction remains authorized until its scheduled end.");
        }
        if (date >= input.EndsOn || input.ReviewOn == date && settled)
        {
            Report(events, input, date, "sanction_ended", RestrictionName(input) + " ends", input.Purpose);
            return record with { EndedOn = date };
        }
        if (record.ImplementedOn is null && date >= input.BackedFrom && governments?.GetValueOrDefault(input.Issuer)?.Institutions?.HasState != false)
        {
            Report(events, input, date, "sanction_in_effect", RestrictionName(input) + " takes effect",
                "The national decision limits contracted commercial deliveries. Humanitarian food assistance remains exempt.");
            return record with { ImplementedOn = date };
        }
        return record;
    }

    private static (string From, string To)[] Routes(Scenario scenario)
    {
        var owners = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
        return [.. scenario.EnergyLinks.Select(link => (owners[link.FromRegionId], owners[link.ToRegionId]))];
    }

    private static string EventId(DateOnly date, string type, string id) => FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{id}");

    private static (string From, string To)[] StapleRoutes(Scenario scenario)
    {
        if (scenario.FoodMarket is not { } market) return [];
        var owners = ArmyFormations.RegionOwners(scenario);
        return [.. market.Links.Select(link => (owners[link.FromRegionId], owners[link.ToRegionId]))];
    }

    private static string RestrictionName(EnergySanction restriction) =>
        restriction.Instrument == SanctionInstrument.Staples ? "Commercial staple restriction" : "Energy restriction";

    private static void Report(ImmutableArray<WorldEvent>.Builder? events, EnergySanction input, DateOnly date,
        string type, string title, string reason, string? cause = null) => events?.Add(new(EventId(date, type, input.Id),
        type, date, input.Issuer, null, title, reason,
        type == "sanction_approved" ? null : cause ?? EventId(input.ApprovedOn, "sanction_approved", input.Id)));
}
