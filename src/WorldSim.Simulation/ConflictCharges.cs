using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct ServiceChange(string Country, string? Region, string? Campaign, int Dead, int Injured);

// Attribute each daily change once, before writing the individual episode histories.
internal sealed class ConflictCharges
{
    internal long ServiceDeaths, CivilDeaths, Injured, Displaced;
    internal double Cost;
    internal readonly HashSet<string> Participants = new(StringComparer.Ordinal);

    // Daily fraction of the variable budget. Preserve full days for ordinary two-party wars.
    internal static Dictionary<string, double> Activity(SecurityState state)
    {
        var load = new Dictionary<string, double>();
        var updates = state.BattleUpdates.IsDefaultOrEmpty ? null : state.BattleUpdates.ToDictionary(b => b.BattleId);
        foreach (var war in state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null))
        {
            var coalition = war.Members().Any();
            var duration = Math.Min(.25, (war.Chronicle?.Days ?? 0) / 720d);
            foreach (var b in war.Battles)
            {
                if (updates?.GetValueOrDefault(b.Id) is not { Calculation: not null } day) continue;
                foreach (var p in day.Participation ?? [])
                    Account(p.CountryId, Math.Sqrt(p.AllocatedShare) * (1 + duration));
            }
            foreach (var id in war.Campaign?.Engaged ?? [])
                Account(id, .35 + duration);

            void Account(string id, double share) =>
                load[id] = Math.Min(1, load.GetValueOrDefault(id) + (coalition ? share : 1));
        }
        return load;
    }

    internal static Dictionary<string, ConflictCharges> Allocate(SecurityState before, SecurityState after,
        DateOnly date, IReadOnlyDictionary<string, BattleDay> updates, Dictionary<string, DefenseState> forces,
        Func<string, double> rate, List<ServiceChange>? changes)
    {
        var charges = new Dictionary<string, ConflictCharges>();
        var personnel = new Dictionary<string, Dictionary<string, double>>();
        var regions = new Dictionary<string, Dictionary<string, double>>();
        var local = new Dictionary<(string, string), Dictionary<string, double>>();
        var campaigns = new Dictionary<(string, string), Dictionary<string, double>>();
        foreach (var d in after.Disputes.Where(d => d.WarSince != null && (d.PeaceOn == null || d.PeaceOn == date)))
        {
            var entry = charges[d.Id] = new();
            foreach (var b in d.Battles)
            {
                if (updates.GetValueOrDefault(b.Id) is not { Calculation: not null } day) continue;
                Add(regions, b.RegionId, d.Id, 1);
                foreach (var p in day.Participation ?? [])
                {
                    entry.Participants.Add(p.CountryId);
                    Add(personnel, p.CountryId, d.Id, p.AllocatedShare);
                    Add(local, (p.CountryId, b.RegionId), d.Id, p.AllocatedShare);
                }
            }
            if (d.Campaign is not { } c) continue;
            foreach (var id in c.Engaged)
            {
                entry.Participants.Add(id);
                Add(personnel, id, d.Id, 1);
                Add(campaigns, (id, c.Id), d.Id, 1);
            }
        }
        foreach (var row in after.CivilianImpacts ?? [])
            foreach (var notice in row.Reports ?? [])
                if (notice.On == date && charges.ContainsKey(notice.DisputeId))
                    Add(regions, row.RegionId, notice.DisputeId, 1);

        foreach (var (region, weights) in regions)
        {
            var prior = before.CivilianCasualties?.FirstOrDefault(c => c.RegionId == region);
            var now = after.CivilianCasualties?.FirstOrDefault(c => c.RegionId == region);
            var moved = (after.Displacement?.FirstOrDefault(x => x.OriginRegionId == region)?.Away ?? 0)
                - (before.Displacement?.FirstOrDefault(x => x.OriginRegionId == region)?.Away ?? 0);
            Split(weights, (now?.Deaths ?? 0) - (prior?.Deaths ?? 0), (c, n) => c.CivilDeaths += n);
            Split(weights, (now?.Injuries ?? 0) - (prior?.Injuries ?? 0), (c, n) => c.Injured += n);
            Split(weights, moved, (c, n) => c.Displaced += n);
        }
        var activity = Activity(after);
        foreach (var (country, weights) in personnel)
        {
            if (!forces.TryGetValue(country, out var f)) continue;
            var cost = .25 * activity.GetValueOrDefault(country, 1) * (f.ApprovedMonthlyBudget ?? 0) / rate(country) / DateTime.DaysInMonth(date.Year, date.Month);
            var total = weights.Values.Sum();
            foreach (var (id, weight) in weights) charges[id].Cost += cost * (weight / total);
        }
        if (changes is not null)
        {
            foreach (var item in changes)
            {
                var weights = item.Campaign != null ? campaigns.GetValueOrDefault((item.Country, item.Campaign))
                    : local.GetValueOrDefault((item.Country, item.Region!));
                Assign(item.Country, weights, item.Dead, item.Injured);
            }
        }
        else
        {
            // Older callers supply national changes without the region of origin.
            foreach (var row in (after.ServiceLosses ?? []).Where(l => l.LastRecordedOn == date))
            {
                var prior = before.ServiceLosses?.FirstOrDefault(p => p.CountryId == row.CountryId && p.Branch == row.Branch);
                Assign(row.CountryId, null, (row.Deaths ?? 0) - (prior?.Deaths ?? 0), (row.Injuries ?? 0) - (prior?.Injuries ?? 0));
            }
        }
        return charges;

        void Assign(string country, Dictionary<string, double>? weights, int deaths, int injuries)
        {
            weights ??= personnel.GetValueOrDefault(country);
            if (weights == null) return;
            Split(weights, deaths, (c, n) => c.ServiceDeaths += n);
            Split(weights, injuries, (c, n) => c.Injured += n);
        }

        static void Add<T>(Dictionary<T, Dictionary<string, double>> rows, T key, string id, double weight) where T : notnull
        {
            if (!rows.TryGetValue(key, out var row)) rows[key] = row = [];
            row[id] = row.GetValueOrDefault(id) + Math.Max(1e-9, weight);
        }

        void Split(Dictionary<string, double> weights, long quantity, Action<ConflictCharges, long> credit)
        {
            if (quantity <= 0) return;
            if (weights.Count == 1) { credit(charges[weights.First().Key], quantity); return; }
            var sum = weights.Values.Sum();
            var parts = weights.Select(x => (x.Key, Exact: quantity * x.Value / sum))
                .OrderByDescending(x => x.Exact % 1).ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();
            var left = quantity - parts.Sum(x => (long)x.Exact);
            foreach (var p in parts) credit(charges[p.Key], (long)p.Exact + (left-- > 0 ? 1 : 0));
        }
    }
}
