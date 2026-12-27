using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct ServiceChange(string Country, string? Region, string? Campaign, int Dead, int Injured,
    string? Dispute = null, MilitaryBranch Branch = MilitaryBranch.Land, int Sunk = 0, int Damaged = 0, int Aircraft = 0, string? Cause = null,
    string? Battle = null, int Minor = 0, int Critical = 0, int Missing = 0, int Captured = 0,
    int CrewCases = 0, int ShellingDeaths = 0, int CrewDeaths = 0);

// Attribute each daily change once, before writing the individual episode histories.
internal sealed class ConflictCharges
{
    internal readonly Dictionary<string, long> Deaths = new(), Wounds = new(), Residents = new();
    internal readonly Dictionary<string, double> Expenses = new();
    internal readonly Dictionary<string, long> NavyDeaths = new(), AirDeaths = new();
    internal readonly Dictionary<string, long> OccupationDeaths = new(), MarchDeaths = new(), TransportDeaths = new(), BaseDeaths = new(), NonCombatDeaths = new();
    internal readonly Dictionary<string, int> Sunk = new(), Damaged = new(), Aircraft = new();
    internal long ServiceDeaths, CivilDeaths, Injured, Displaced;
    internal double Cost;
    internal readonly HashSet<string> Participants = new(StringComparer.Ordinal);
    internal HashSet<string>? Ground;

    internal ContactKind Strikes;
    internal bool Bombarded => Strikes != ContactKind.None;

    // National air activity is a fraction of a full combat day, including
    // defensive sorties. Do not assign a day per mission or per war.
    private static IEnumerable<(string War, string Country, double Share, ContactKind Kind)> Sorties(SecurityState state, DateOnly date)
    {
        if (state.StrategicHistory is not { IsEmpty: false } history) yield break;
        Dictionary<string, DefenseState>? forces = null;
        for (var i = history.Length - 1; i >= 0 && history[i].Incident.On == date; i--)
        {
            var raid = history[i];
            var flight = raid.AirRaid ?? raid.MissileFlight;
            if (flight is { Committed: <= 0 }) continue;
            var kind = raid.MissileFlight != null || raid.Incident.Flight != null ? ContactKind.Missile : ContactKind.Air;
            if (raid.NavalLaunch) kind |= ContactKind.Naval;
            if (flight == null)
            {
                yield return (raid.Incident.DisputeId, raid.Incident.CountryId, 0, kind);
                continue;
            }
            forces ??= state.Defense.ToDictionary(f => f.CountryId);
            double Share(string country, int sorties)
            {
                var strength = forces.GetValueOrDefault(country)?.Composition?.Services.Sum(x => x.Plan.Aircraft ?? 0) ?? 0;
                return Math.Min(.35, sorties / Math.Max(20d, strength));
            }
            var actor = raid.Incident.CountryId;
            var war = raid.Incident.DisputeId;
            yield return (war, actor, Share(actor, flight.Committed + (raid.Mission?.Escort ?? 0)), kind);
            if (raid.Mission?.Contact.Enemy is not { } target) continue;
            var cover = flight.Engagements?.Where(e => e.Source == InterceptionSource.Fighters).Sum(e => e.Attempts) ?? 0;
            if (cover > 0) yield return (war, target, Share(target, cover), kind);
        }
    }

    // Daily fraction of the variable budget. Preserve full days for ordinary two-party wars.
    internal static Dictionary<string, double> Activity(SecurityState state, DateOnly? date)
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
                    if (b.Line is { LimitedTheatre: true } line)
                        Account(p.CountryId, p.AllocatedShare * (1 + line.Intensity) * (1 + duration), true);
                    else Account(p.CountryId, Math.Sqrt(p.AllocatedShare) * (1 + duration));
            }
            foreach (var id in war.Campaign?.Engaged ?? [])
                Account(id, .35 + duration);

            void Account(string id, double share, bool limited = false) =>
                load[id] = Math.Min(1, load.GetValueOrDefault(id) + (coalition || limited ? share : 1));
        }
        if (date == null) return load;
        foreach (var (_, country, share, _) in Sorties(state, date.Value))
            load[country] = Math.Min(1, load.GetValueOrDefault(country) + share);
        return load;
    }

    internal static Dictionary<string, ConflictCharges> Allocate(SecurityState before, SecurityState after,
        DateOnly date, IReadOnlyDictionary<string, BattleDay> updates, Dictionary<string, DefenseState> forces,
        Func<string, double> rate, List<ServiceChange>? changes, IReadOnlyDictionary<string, string>? owners = null)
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
                if (d.Chronicle?.Strategy != null && b.Line is { LimitedTheatre: false } line)
                    GroundCampaign.Include(d, b, line, entry.Ground ??= new(StringComparer.Ordinal));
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
            Split(weights, (now?.Deaths ?? 0) - (prior?.Deaths ?? 0), (c, n) =>
            {
                c.CivilDeaths += n;
                if (owners?.GetValueOrDefault(region) is { } home) c.Residents[home] = c.Residents.GetValueOrDefault(home) + n;
            });
            Split(weights, (now?.Injuries ?? 0) - (prior?.Injuries ?? 0), (c, n) => c.Injured += n);
            Split(weights, moved, (c, n) => c.Displaced += n);
        }
        foreach (var (war, country, share, kind) in Sorties(after, date))
        {
            if (!charges.TryGetValue(war, out var charge)) continue;
            charge.Strikes |= kind;
            charge.Participants.Add(country);
            Add(personnel, country, war, share);
        }
        var activity = Activity(after, date);
        foreach (var (country, weights) in personnel)
        {
            if (!forces.TryGetValue(country, out var f)) continue;
            var cost = .25 * activity.GetValueOrDefault(country, 1) * (f.ApprovedMonthlyBudget ?? 0) / rate(country) / DateTime.DaysInMonth(date.Year, date.Month);
            var total = weights.Values.Sum();
            foreach (var (id, weight) in weights)
            {
                charges[id].Expenses[country] = cost * (weight / total);
                charges[id].Cost += charges[id].Expenses[country];
            }
        }
        if (changes is not null)
        {
            foreach (var item in changes)
            {
                if (item.Dispute != null && charges.TryGetValue(item.Dispute, out var direct))
                {
                    var id = item.Country;
                    direct.Participants.Add(id);
                    direct.Deaths[id] = direct.Deaths.GetValueOrDefault(id) + item.Dead;
                    direct.Wounds[id] = direct.Wounds.GetValueOrDefault(id) + item.Injured;
                    direct.ServiceDeaths += item.Dead;
                    direct.Injured += item.Injured;
                    if (item.Branch == MilitaryBranch.Navy) direct.NavyDeaths[id] = direct.NavyDeaths.GetValueOrDefault(id) + item.Dead;
                    if (item.Branch == MilitaryBranch.Air) direct.AirDeaths[id] = direct.AirDeaths.GetValueOrDefault(id) + item.Dead;
                    var category = item.Cause switch
                    {
                        "transport" => direct.TransportDeaths,
                        "base" => direct.BaseDeaths,
                        "attrition" => direct.NonCombatDeaths,
                        "occupation" => direct.OccupationDeaths,
                        "march" => direct.MarchDeaths,
                        _ => null
                    };
                    if (category != null) category[id] = category.GetValueOrDefault(id) + item.Dead;
                    direct.Sunk[id] = direct.Sunk.GetValueOrDefault(id) + item.Sunk;
                    direct.Damaged[id] = direct.Damaged.GetValueOrDefault(id) + item.Damaged;
                    direct.Aircraft[id] = direct.Aircraft.GetValueOrDefault(id) + item.Aircraft;
                    continue;
                }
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
            Split(weights, deaths, (c, n) => { c.ServiceDeaths += n; c.Deaths[country] = c.Deaths.GetValueOrDefault(country) + n; });
            Split(weights, injuries, (c, n) => { c.Injured += n; c.Wounds[country] = c.Wounds.GetValueOrDefault(country) + n; });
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
