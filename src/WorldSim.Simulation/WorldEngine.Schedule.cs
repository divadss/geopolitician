using System.Buffers;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private readonly Lazy<Agenda> _agenda;
    private readonly InstitutionalProfile[] _openingInstitutions;

    // Immutable inputs, disjoint outputs. Callers merge national results and
    // events in catalog order. Small fixtures stay on the calling thread.
    private void ForCountries(Action<int> work, Action? independent = null)
    {
        if (_regions.Length >= 1000 && RegionalWorkers.MaxDegreeOfParallelism > 1)
        {
            if (independent == null)
                Parallel.For(0, _countryRegions.Length, RegionalWorkers, work);
            else
                Parallel.For(-1, _countryRegions.Length, RegionalWorkers, i =>
                {
                    if (i < 0) independent();
                    else work(i);
                });
        }
        else
        {
            for (int i = 0; i < _countryRegions.Length; i++) work(i);
            independent?.Invoke();
        }
    }

    private readonly struct Scratch(int count) : IDisposable
    {
        public double[] Values { get; } = Rent(count);
        private static double[] Rent(int count)
        {
            var values = ArrayPool<double>.Shared.Rent(count);
            Array.Clear(values, 0, count);
            return values;
        }
        public void Dispose() => ArrayPool<double>.Shared.Return(Values);
    }

    // Month boundaries use the full settlement path. Index fixed dates once
    // and schedule state-dependent dates again only for replaced countries.
    private sealed class Agenda
    {
        private readonly Scenario _scenario;
        private readonly ILookup<DateOnly, int> _fixed;
        private readonly SortedSet<int>[] _days = [.. Enumerable.Range(0, 32).Select(_ => new SortedSet<int>())];
        private ImmutableArray<CountryState> _last;
        private DateOnly _month;
        private readonly object _gate = new();

        public Agenda(Scenario scenario, InstitutionCalendar[] institutions, PublicSafetyModel?[] safety)
        {
            _scenario = scenario;
            _fixed = scenario.Countries.SelectMany((c, i) => Dates(c)
                .Concat(institutions[i].Dates).Concat(safety[i]?.Dates ?? [])
                .Select(d => (Date: d, Index: i))).ToLookup(p => p.Date, p => p.Index);
        }

        private static IEnumerable<DateOnly> Dates(CountryDefinition c)
        {
            if (c.Assembly?.ConvenesOn is { } convenes) yield return convenes;
            foreach (var a in c.ElectionLaw?.Amendments ?? []) yield return a.EffectiveDate;
            foreach (var a in c.ExecutiveElectionLaw?.Amendments ?? []) yield return a.EffectiveDate;
            foreach (var a in c.Leadership?.Appointments ?? []) yield return a.Date;
            foreach (var a in c.ParliamentaryProfile?.Successions ?? []) yield return a.Date;
            foreach (var a in c.Assembly?.EarlyElectionMotions ?? []) yield return a.VoteOn;
            foreach (var a in c.Assembly?.NoConfidenceMotions ?? []) yield return a.VoteOn;
            foreach (var a in c.Assembly?.ConfidenceWithdrawals ?? []) yield return a.Date;
            foreach (var a in c.Assembly?.PollReviews ?? []) yield return a.DecisionOn;
            foreach (var a in c.Assembly?.ChamberTransitions ?? [])
            {
                yield return a.SuspendedOn;
                yield return a.ConvenesOn;
            }
        }

        public int[] Due(ImmutableArray<CountryState> countries, DateOnly date)
        {
            lock (_gate)
            {
                var month = new DateOnly(date.Year, date.Month, 1);
                if (month != _month || _last.IsDefault || _last.Length != countries.Length)
                {
                    _month = month;
                    _last = default;
                    foreach (var bucket in _days) bucket.Clear();
                }
                if (_last != countries)
                {
                    for (int i = 0; i < countries.Length; i++)
                    {
                        var c = countries[i];
                        if (!_last.IsDefault && ReferenceEquals(c, _last[i])) continue;
                        void Schedule(DateOnly? on)
                        {
                            if (on is { } d && d.Month == month.Month && d.Year == month.Year) _days[d.Day].Add(i);
                        }
                        Schedule(c.ElectionCycle?.ReviewOn);
                        Schedule(c.NextElection);
                        Schedule(c.Institutions?.Government?.Presidency?.Next);
                        Schedule(c.Assembly?.Premier?.Due);
                        Schedule(c.Assembly?.Nomination?.Due);
                        if (c.ExecutiveCycle is { } cycle) Schedule(ExecutiveCalendar.NextChange(cycle));
                        if (c.ParliamentaryOffices is { } offices)
                            Schedule(ParliamentaryCalendar.NextHeadOfStateTerm(offices, _scenario.Countries[i].ParliamentaryProfile));
                        Schedule(c.Assembly?.Pending?.Date);
                        Schedule(c.Assembly?.Formation?.Due);
                        Schedule(c.Assembly?.Supplementary?.Due);
                        Schedule(c.Assembly?.Confidence?.EffectiveOn);
                        Schedule(c.Institutions?.Transition?.EffectiveOn);
                        if (c.Safety != null)
                            foreach (var issue in c.Safety.Issues) Schedule(issue.ReviewOn);
                    }
                    _last = countries;
                }
                // A rescheduled date can leave a stale candidate. The original
                // IsDue predicates still decide whether the action takes place.
                var due = _days[date.Day];
                foreach (var i in _fixed[date]) due.Add(i);
                return [.. due];
            }
        }
    }
}
