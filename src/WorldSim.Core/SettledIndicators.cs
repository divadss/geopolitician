namespace WorldSim.Core;

// The observer and the annual audit share membership, dates, currency
// conversion and completeness rules. A missing year is not a zero balance.
public sealed class ConflictIndicators(SecurityState security, DateOnly date)
{
    private readonly ILookup<string, string> _wars = security.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null)
        .SelectMany(w => w.Members().Where(p => p.On <= date).Select(p => p.CountryId)
            .Append(w.SideA).Append(w.SideB).Distinct().Select(id => (Country: id, w.Id)))
        .ToLookup(x => x.Country, x => x.Id);

    private readonly Dictionary<string, double>? _pressure = security.Network is { } network && network.Reviewed <= date
        ? network.Exposures.GroupBy(e => e.Country).ToDictionary(g => g.Key, g => g.Max(e => e.Pressure))
        : null;

    public (int? Count, double? Pressure) For(System.Collections.Immutable.ImmutableArray<string> members)
    {
        if (members.Length == 1) return (_wars[members[0]].Count(), _pressure?.GetValueOrDefault(members[0]));
        return (members.SelectMany(m => _wars[m]).Distinct().Count(), _pressure == null ? null :
            members.Select(m => _pressure.GetValueOrDefault(m)).DefaultIfEmpty().Max());
    }
}

public static class FiscalIndicators
{
    public static DateOnly ComparableSince(WorldState world, IReadOnlyCollection<string> members, DateOnly formed)
    {
        var changes = world.Constitution?.States ?? [];
        var split = changes.Where(s => members.Contains(s.Parent) || members.Contains(s.Id))
                .Select(s => s.Since).DefaultIfEmpty().Max();
        var border = (world.Security?.Administration ?? []).Where(a => a.AccountingAuthority != a.RecognizedTerritory &&
                (members.Contains(a.RecognizedTerritory) || members.Contains(a.AccountingAuthority)))
                .Select(a => a.EffectiveOn).DefaultIfEmpty().Max();
        return new[] { split, border, formed }.Max();
    }

    // Only closed periods are comparable. Weight federated budgets using
    // the same exchange rates for the numerator and its GDP denominator.
    public static (double? MonthlyBalance, double? FiscalBalance, double? PublicRevenue, double? OverdueBills)
        Measure(IReadOnlyList<string> members, Dictionary<string, CountryState> countries,
            Dictionary<string, double> rates, DateOnly since, DateOnly month)
    {
        double receipts = 0, balance = 0, output = 0, last = 0, current = 0, late = 0;
        var full = true;
        foreach (var id in members)
        {
            var c = countries[id];
            if (c.Institutions is { HasState: false } or { UsesMoney: false } ||
                c.PublicAccounts?.Months is not { Length: > 0 } periods ||
                periods[^1].Last.AddDays(1) != month || periods[^1].Last < since) return default;
            var quote = rates[id];
            var end = periods[^1];
            last += end.Balance / quote;
            current += end.NominalOutput / quote;
            late += (end.Overdue?.Sum() ?? 0) / quote;
            full &= periods.Length == 12 && periods[0].First >= since && periods[0].First == month.AddYears(-1);
            if (!full) continue;
            foreach (var p in periods)
            {
                balance += p.Balance / quote;
                receipts += p.Charges.Revenue.Total / quote;
                output += p.NominalOutput / quote;
            }
        }
        return (Ratio(last, current), full ? Ratio(balance, output) : null,
            full ? Ratio(receipts, output) : null, Ratio(late, current));
    }

    private static double? Ratio(double numerator, double denominator) => denominator > 0 ? numerator / denominator : null;
}
