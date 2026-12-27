namespace WorldSim.Cli;

// Count observed months, including the first one and excluding the month
// in which a different authority takes over. A state leaving the sample
// ends observation, not the mandate, and cannot complete an earlier spell.
internal sealed class AuthorityPeriods
{
    private readonly Dictionary<string, (string Authority, int Months)> active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> completed = new(StringComparer.Ordinal);

    internal int Unfinished => active.Count;
    internal int Lost { get; private set; }

    internal void Observe(string country, string? exceptional)
    {
        if (active.TryGetValue(country, out var previous))
        {
            if (previous.Authority == exceptional)
            {
                active[country] = (previous.Authority, previous.Months + 1);
                return;
            }
            if (!completed.TryGetValue(previous.Authority, out var spells))
                completed[previous.Authority] = spells = [];
            spells.Add(previous.Months);
            active.Remove(country);
        }
        if (exceptional != null) active[country] = (exceptional, 1);
    }

    internal void CloseMonth(IReadOnlySet<string> states)
    {
        // Removing the current entry while iterating is supported for
        // Dictionary in .NET. No temporary array is needed each month.
        foreach (var pair in active)
            if (!states.Contains(pair.Key))
            {
                active.Remove(pair.Key);
                Lost++;
            }
    }

    internal object Report() => completed.ToDictionary(x => x.Key, x =>
    {
        var values = x.Value;
        values.Sort();
        var n = values.Count;
        return new
        {
            n,
            meanMonths = Math.Round(values.Average(), 1),
            medianMonths = (values[(n - 1) / 2] + values[n / 2]) * .5
        };
    });
}
