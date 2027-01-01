using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class IntelligenceCalendar
{
    internal const int FileLimit = 28;
    private readonly ILookup<string, string> neighbours = Borders(scenario);
    private readonly Dictionary<string, string> currenciesByCountry = scenario.Countries.ToDictionary(c => c.Id, c => c.CurrencyId);

    internal string[] MajorBudgets(IEnumerable<DefenseState> forces, ImmutableArray<CurrencyState> currencies)
    {
        // Appropriations are expressed in each treasury's currency. A large
        // face value after devaluation is not evidence of strategic reach.
        var rates = currencies.IsDefaultOrEmpty ? scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar) :
            currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        double Dollars(DefenseState force) => currenciesByCountry.TryGetValue(force.CountryId, out var unit) &&
            rates.TryGetValue(unit, out var rate) && rate > 0 ? (force.ApprovedMonthlyBudget ?? 0) / rate : 0;
        return forces.Select(f => (f.CountryId, Budget: Dollars(f))).Where(f => f.Budget > 0)
            .OrderByDescending(f => f.Budget).ThenBy(f => f.CountryId, StringComparer.Ordinal)
            .Take(5).Select(f => f.CountryId).ToArray();
    }

    private static ILookup<string, string> Borders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.Security?.FormationNetwork?.Links ?? [])
            .Where(l => !l.FleetOnly && !l.SeaCrossing && owners.ContainsKey(l.From) && owners.ContainsKey(l.To))
            .SelectMany(l => new[] { (owners[l.From], owners[l.To]), (owners[l.To], owners[l.From]) })
            .Where(edge => edge.Item1 != edge.Item2).Distinct().ToLookup(edge => edge.Item1, edge => edge.Item2);
    }

    private void UpdateAssessments(SecurityState state, IReadOnlyDictionary<string, CountryState> countries, DateOnly date,
        IntelligenceService[] services, Dictionary<string, Dictionary<string, DefensePact>> allies,
        Dictionary<string, List<IntelligenceReport>> warnings, OpinionCrisis[] fresh, ImmutableArray<CurrencyState> currencies)
    {
        var routine = date == scenario.Start || date.Day == 2 || state.Intelligence == null;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var tasks = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        var interference = new Dictionary<(string, string), RegionalRivalry>();
        var signals = new Dictionary<(string, string), DiplomaticDemand>();

        void Prioritize(string observer, string subject, double rank)
        {
            if (observer == subject || !countries.ContainsKey(observer) ||
                !countries.TryGetValue(subject, out var other) || other.Institutions?.HasState == false) return;
            if (!tasks.TryGetValue(observer, out var priorities)) tasks.Add(observer, priorities = new(StringComparer.Ordinal));
            if (priorities.GetValueOrDefault(subject) < rank) priorities[subject] = rank;
        }
        void Both(string a, string b, double rank)
        {
            Prioritize(a, b, rank);
            Prioritize(b, a, rank);
        }

        // Revisit active crises between monthly rounds. In quiet weeks do not
        // scan all possible pairs or roll fresh errors for yesterday's report.
        foreach (var crisis in fresh) Both(crisis.Country, crisis.Partner, 190);
        foreach (var dispute in state.Disputes)
        {
            if (dispute.DomesticOpposition != null || dispute.PeaceOn != null) continue;
            var pressure = dispute.Politics?.Pressure ?? 0;
            if (dispute.WarSince <= date)
            {
                Both(dispute.SideA, dispute.SideB, 200);
                foreach (var partner in dispute.Members())
                {
                    var opponent = partner.Ally == dispute.SideA ? dispute.SideB : dispute.SideA;
                    Both(partner.CountryId, opponent, 145);
                }
            }
            else if (pressure >= 40 || routine) Both(dispute.SideA, dispute.SideB, 55 + pressure);
            if (dispute.Politics?.Demand is { Status: "Pending" } demand)
            {
                Both(demand.Issuer, demand.Target, 180);
                signals[(demand.Target, demand.Issuer)] = demand;
            }
        }
        foreach (var rivalry in state.Geopolitics?.Rivalries ?? [])
        {
            if (rivalry.HybridMonths > 0) interference[(rivalry.Target, rivalry.Actor)] = rivalry;
            if (rivalry.Exposed || routine && rivalry.Pressure > 10) Both(rivalry.Actor, rivalry.Target, 72 + rivalry.Pressure);
        }
        if (routine)
        {
            // Public significance, neighbours, actual commitments and active
            // commerce determine which countries are worth following.
            var powers = MajorBudgets(forces.Values, currencies);
            foreach (var c in countries.Values)
            {
                var id = c.Id;
                foreach (var priority in IntelligenceDirectorate.Instructions(c).Priorities ?? []) Prioritize(id, priority, 165);
                foreach (var neighbour in neighbours[id]) Prioritize(id, neighbour, 66);
                foreach (var ally in allies[id].Keys) Prioritize(id, ally, 42);
                for (var i = 0; i < powers.Length; i++) Prioritize(id, powers[i], i < 2 ? 69 - i : 52 - i);
                foreach (var partner in c.Progress?.Review?.Partners ?? [])
                    Prioritize(id, partner.Country, 50 + 35 * partner.Weight);
                if (c.Development?.Interest is { } interest) Prioritize(id, interest.Partner, 86);
                foreach (var file in c.Society?.Office?.Agenda ?? [])
                    if (file.Active) Both(id, file.Partner, 92);
                foreach (var warning in warnings[id]) Prioritize(id, warning.Subject, 75 + warning.Confidence * .25);
            }
        }
        if (tasks.Count == 0) return;

        // Only fresh, first-hand observations can be exchanged. Each country
        // makes its own assessment before any ally can contribute a second view.
        var originals = new Dictionary<string, Dictionary<string, CountryAssessment>>(StringComparer.Ordinal);
        foreach (var service in services)
        {
            var id = service.CountryId;
            if (service.Quality == 0 || !tasks.TryGetValue(id, out var work)) continue;
            var priority = work.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal);
            var quota = routine ? 9 + service.Quality / 8 : 4 + service.Quality / 16;
            foreach (var (subject, rank) in priority.Take(quota))
            {
                var prior = service.Assessment(subject, date);
                if (prior != null && (prior.On == date || !routine && rank < 180 && prior.On.AddDays(6) > date)) continue;
                var ally = allies[id].ContainsKey(subject);
                var contact = rank >= 140 || neighbours[id].Contains(subject);
                var observer = countries[id];
                var collection = IntelligenceDirectorate.Collection(observer, subject, service.Quality, false);
                if (collection == 0) continue;
                var chance = Math.Clamp(.35 + .006 * collection + (ally ? .11 : 0) + (contact ? .13 : 0), .4, .98);
                if (prior != null && RandomEventCalendar.Sample(scenario.EventSeed, date, "observe", id + "/" + subject) > chance)
                    continue;
                var acuity = (collection + (observer.Bureau?.Skills?.Analysis ?? collection)) / 2;
                var file = Observe(acuity == service.Quality ? service : service with { Quality = acuity }, countries[subject], forces.GetValueOrDefault(subject), date,
                    ally, contact, interference.GetValueOrDefault((id, subject)), signals.GetValueOrDefault((id, subject)));
                if (file == null) continue;
                if (!originals.TryGetValue(id, out var list)) originals.Add(id, list = new(StringComparer.Ordinal));
                list[subject] = file;
            }
        }

        for (int i = 0; i < services.Length; i++)
        {
            var service = services[i];
            if (service.Quality == 0) continue;
            var id = service.CountryId;
            var previous = service.Assessments ?? [];
            if (!tasks.TryGetValue(id, out var watch) && !routine) continue;
            var files = new Dictionary<string, CountryAssessment>(StringComparer.Ordinal);
            foreach (var old in previous)
                if (old.ConfidenceAt(date) > 0 && countries.GetValueOrDefault(old.Subject)?.Institutions?.HasState != false &&
                    countries.ContainsKey(old.Subject)) files[old.Subject] = old;
            foreach (var (subject, rank) in watch ?? Enumerable.Empty<KeyValuePair<string, double>>())
            {
                var own = originals.GetValueOrDefault(id)?.GetValueOrDefault(subject);
                CountryAssessment? shared = null;
                if (allies[id].Count > 0 && (own != null || rank >= 70))
                    foreach (var (source, treaty) in allies[id])
                    {
                        if (source == subject || !IntelligenceDirectorate.Instructions(countries[source]).Share || originals.GetValueOrDefault(source)?.GetValueOrDefault(subject) is not { } report)
                            continue;
                        var confidence = (int)Math.Round(report.Confidence * (.64 + .003 * treaty.Credibility) *
                            (.83 + .003 * DiplomaticHistory.Trust(countries[id], source)));
                        if (confidence < 20 || shared != null && (shared.Confidence > confidence ||
                            shared.Confidence == confidence && string.CompareOrdinal(shared.SharedBy, source) <= 0)) continue;
                        shared = report with { SharedBy = source, SharedOn = date, Confidence = confidence };
                    }
                if (own == null && shared == null) continue;
                if (own == null && files.TryGetValue(subject, out var saved) &&
                    saved.ConfidenceAt(date) >= shared!.Confidence) continue;
                files[subject] = Combine(own, shared);
            }
            if (files.Count == 0 && previous.IsEmpty) continue;
            services[i] = service with
            {
                Assessments = [.. files.Values.OrderByDescending(r => watch?.GetValueOrDefault(r.Subject) ?? 0)
                    .ThenByDescending(r => r.ConfidenceAt(date)).ThenBy(r => r.Subject, StringComparer.Ordinal).Take(FileLimit)]
            };
        }
    }

    internal static CountryAssessment Combine(CountryAssessment? own, CountryAssessment? shared)
    {
        if (own == null) return shared!;
        if (shared == null) return own;
        static bool Gap(int? a, int? b, int limit) => a.HasValue && b.HasValue && Math.Abs(a.Value - b.Value) > limit;
        var readiness = Gap(own.Readiness, shared.Readiness, 15);
        var stability = Gap(own.Stability, shared.Stability, 18);
        var personnel = Gap(own.Personnel, shared.Personnel,
            Math.Max(100, (int)(.28 * Math.Max(own.Personnel ?? 0, shared.Personnel ?? 0))));
        var inconsistent = readiness || stability || personnel;
        var stronger = own.Confidence >= shared.Confidence ? own : shared;
        var other = stronger == own ? shared : own;
        var weight = stronger.Confidence / (double)Math.Max(1, stronger.Confidence + other.Confidence);
        int? CombineValue(int? main, int? auxiliary, bool disputed) => main == null || auxiliary == null || disputed
            ? main ?? auxiliary : (int)Math.Round(main.Value * weight + auxiliary.Value * (1 - weight));
        var headcount = CombineValue(stronger.Personnel, other.Personnel, personnel);
        return stronger with
        {
            Confidence = Math.Clamp(stronger.Confidence + (inconsistent ? -16 : 6), 8, 96),
            Signal = own.Signal,
            Personnel = headcount == null ? null : RoundPersonnel(headcount.Value),
            Readiness = CombineValue(stronger.Readiness, other.Readiness, readiness),
            Stability = CombineValue(stronger.Stability, other.Stability, stability),
            SharedBy = shared.SharedBy,
            SharedOn = shared.On,
            Conflicting = inconsistent,
            AlternateReadiness = readiness ? other.Readiness : null,
            AlternateStability = stability ? other.Stability : null,
            AlternatePersonnel = personnel ? other.Personnel : null
        };
    }
}
