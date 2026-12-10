using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class AdministrationCalendar(Scenario scenario, ImmutableArray<AdministrationAgreement> agreements)
{
    private readonly Dictionary<string, string> _recognition = scenario.Countries.SelectMany(country =>
        country.Regions.Select(region => (region.Id, country.Id)))
        .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);

    public SecurityState Advance(SecurityState state, DateOnly date, IReadOnlyDictionary<string, CountryState> countries,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var due = agreements.Where(item => item.EffectiveOn == date).ToArray();
        if (due.Length == 0) return state;
        var records = (state.Administration ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        foreach (var item in due)
        {
            var recognized = _recognition[item.RegionId];
            var previous = records.GetValueOrDefault(item.RegionId);
            if ((previous?.Administrator ?? recognized) != item.From ||
                countries[item.From].Institutions?.HasState == false || countries[item.To].Institutions?.HasState == false ||
                item.DisputeId is { } dispute && !state.Disputes.Any(row => row.Id == dispute && row.PeaceOn <= date))
                continue;
            var accounting = item.TransferAccounts ? item.To : previous?.AccountingAuthority ?? recognized;
            records[item.RegionId] = new(item.RegionId, recognized, item.To, accounting, item.Id, date, item.Basis, previous?.Sovereign);
            const string type = "regional_administration_changed";
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.RegionId}"), type, date, item.To,
                item.RegionId, "Agreement changes regional administration", item.Basis, null));
        }
        return state with { Administration = [.. records.Values] };
    }
}
