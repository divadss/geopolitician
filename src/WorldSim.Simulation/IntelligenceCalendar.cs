using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class IntelligenceCalendar(Scenario scenario)
{
    // Security snapshots can change repeatedly within a day while the service
    // roster stays the same. A new roster (including a declaration) gets a new index.
    private static readonly ConditionalWeakTable<IntelligenceService[], Dictionary<string, IntelligenceService>> Rosters = new();

    internal static IntelligenceService? Service(SecurityState state, string country)
    {
        if (state.Intelligence is not { IsDefaultOrEmpty: false } services) return null;
        if (services.Length < 16)
        {
            foreach (var service in services)
                if (service.CountryId == country) return service;
            return null;
        }

        return Rosters.GetValue(ImmutableCollectionsMarshal.AsArray(services)!, static roster =>
        {
            var index = new Dictionary<string, IntelligenceService>(roster.Length, StringComparer.Ordinal);
            foreach (var service in roster) index.TryAdd(service.CountryId, service);
            return index;
        }).GetValueOrDefault(country);
    }

    private readonly Dictionary<string, (double Output, long Population)> _opening = scenario.Countries.ToDictionary(c => c.Id,
        c => (c.Regions.Sum(r => r.MonthlyOutputMillions) /
            scenario.Currencies.First(x => x.Id == c.CurrencyId).UnitsPerDollar, c.Regions.Sum(r => r.Population)));

    // Game index, not an estimate of real agencies or a separate budget appropriation.
    private int Quality(CountryState country)
    {
        if (country.Institutions?.HasState == false || country.IntelligencePosts == 0) return 0;
        var d = country.Development;
        var opening = _opening.GetValueOrDefault(country.Id);
        var annual = (d?.Observation.RealOutputUsd ?? opening.Output) * 12e6;
        var income = annual / Math.Max(1, d?.Observation.Population ?? opening.Population);
        var scale = Math.Clamp(Math.Log10(Math.Max(1, annual) / 1e8) / 5, 0, 1);
        var resources = Math.Clamp(Math.Log10(Math.Max(1, income) / 100) / 3, 0, 1);
        var administration = country.Society?.Administration ?? 20 + 70 * resources;
        var capability = Math.Clamp(.45 * administration + 25 * (d?.Education ?? resources)
            + 15 * (resources + scale), 5, 95);
        if (country.IntelligencePosts is > 0 and { } staff)
            capability *= .34 + .66 * Math.Clamp(Math.Log10(1 + staff) / 3.5, 0, 1);
        return (int)Math.Round(capability);
    }

    public ImmutableArray<IntelligenceService> Open(IEnumerable<CountryState> countries, DateOnly date) =>
        [.. countries.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => new IntelligenceService(c.Id, Quality(c), date, []))];

    // Opinion changes can open a conflict between daily steps. Update the status of
    // existing reports immediately, without drawing a second assessment that day.
    public static SecurityState OnDeclaration(SecurityState state, DateOnly date)
    {
        if (state.Intelligence is not { } services) return state;
        var wars = new WarOpposition(state, date);
        return state with
        {
            Intelligence = [.. services.Select(s => s.Reports.IsEmpty ? s :
            s with { Reports = Current(s, wars, date) })]
        };
    }

    private static ImmutableArray<IntelligenceReport> Current(IntelligenceService service,
        WarOpposition wars, DateOnly date)
    {
        var kept = ImmutableArray.CreateBuilder<IntelligenceReport>();
        foreach (var r in service.Reports)
        {
            if (wars.Since(service.CountryId, r.Concerned) != null) continue;
            if (wars.Since(r.Subject, r.Concerned) is { } start)
            {
                if (r.ActivityMonth is { } month)
                {
                    if (r.On >= start && date < month.AddMonths(2).AddDays(1)) kept.Add(r);
                }
                // A same-day refresh must not erase a warning received before the crisis escalated.
                else if (r.FirstOn < start && r.On <= start && start.DayNumber - r.On.DayNumber < 21 &&
                    date.DayNumber - start.DayNumber < 30 && (r.ConfirmedOn == null || r.ConfirmedOn == start))
                    kept.Add(r with { ConfirmedOn = start });
            }
            else if (r.ActivityMonth == null && r.ConfirmedOn == null && date.DayNumber - r.On.DayNumber < 21)
                kept.Add(r);
        }
        return kept.ToImmutable();
    }

    public SecurityState Advance(SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder? events, ImmutableArray<CurrencyState> currencies = default)
    {
        var weekly = state.Intelligence == null || (date.DayNumber - scenario.Start.DayNumber) % 7 == 3;
        var fresh = (state.OpinionCrises ?? []).Where(c => c.Since == date.AddDays(-1)).ToArray();
        var inspect = weekly || state.Defense.Any(f => f.Assembly != null) &&
            (date.DayNumber - scenario.Start.DayNumber) % 3 == 0;
        var review = weekly || date.Day == 2 || fresh.Length != 0 || inspect;
        var wars = new WarOpposition(state, date);
        bool AtWar(string a, string b) => wars.Since(a, b) != null;
        var services = countries.Values.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c =>
        {
            var old = Service(state, c.Id);
            var quality = review || old == null || c.Institutions?.HasState == false || c.IntelligencePosts == 0
                ? Quality(c) : old.Quality;
            if (!review && old != null && quality == old.Quality && old.Reports.IsEmpty &&
                (quality > 0 || old.Assessments == null)) return old;
            var reports = quality == 0 || old == null || old.Reports.IsEmpty ? [] :
                Current(old, wars, date).RemoveAll(r => !countries.ContainsKey(r.Subject) || !countries.ContainsKey(r.Concerned));
            if (!review && old != null && quality > 0 && reports.AsSpan().SequenceEqual(old.Reports.AsSpan())) return old;
            return new IntelligenceService(c.Id, quality, review || old == null ? date : old.ReviewedOn, reports)
            {
                MilitaryQuality = quality == 0 ? 0 : c.Bureau?.Skills?.Military,
                Assessments = quality > 0 ? old?.Assessments : null
            };
        }).ToArray();
        if (!review)
        {
            // Confidence ages on read. Quiet days need neither a new roster
            // nor a fresh country index as long as all reports are unchanged.
            if (state.Intelligence is { } roster && services.AsSpan().SequenceEqual(roster.AsSpan())) return state;
            return state with { Intelligence = ImmutableCollectionsMarshal.AsImmutableArray(services) };
        }

        var levels = services.ToDictionary(s => s.CountryId, s => s.Quality);
        var files = services.ToDictionary(s => s.CountryId, s => s.Reports.ToList());
        var partners = services.ToDictionary(s => s.CountryId, _ => new Dictionary<string, DefensePact>());
        foreach (var pact in (state.DefensePacts ?? []).Where(p => p.Since <= date && p.DissolvedOn == null && p.Credibility > 0)
            .OrderByDescending(p => p.Credibility).ThenBy(p => p.Id, StringComparer.Ordinal))
        {
            var members = pact.Members.Where(m => levels.GetValueOrDefault(m) > 0).ToArray();
            foreach (var a in members)
                foreach (var b in members)
                    if (a != b && !AtWar(a, b)) partners[a].TryAdd(b, pact);
        }

        // Only the last closed monthly national account is available for activity briefs.
        var activity = state.Defense.Where(f => f.Travel?.LastMonth.Total > 0).Select(f => f.CountryId).ToHashSet();
        var protests = new List<(string Observer, string Actor)>();
        var assessed = new HashSet<(string Subject, string Concerned, DateOnly? Month)>();
        if (inspect)
            foreach (var signal in Concentrations(state, date, weekly))
                if (!AtWar(signal.Actor, signal.Concerned))
                    Assess(signal.Actor, signal.Concerned, null, signal);
        foreach (var crisis in fresh)
            if (!AtWar(crisis.Country, crisis.Partner))
                Assess(crisis.Country, crisis.Partner, null);
        var pairs = BilateralDiplomacy.IndexDisputes(state.Disputes, new HashSet<string>());
        foreach (var d in pairs.Values)
        {
            if (wars.Since(d.SideA, d.SideB) is { } start) Activity(d.SideA, d.SideB, start);
            else if (weekly && (d.PeaceOn == null || d.Politics?.Pressure >= 40 && d.PeaceOn < date))
            {
                Consider(d.SideA, d.SideB, d.AttitudeA, d.Politics?.Pressure ?? 0);
                Consider(d.SideB, d.SideA, d.AttitudeB, d.Politics?.Pressure ?? 0);
            }
        }
        if (date.Day == 2 && activity.Count > 0)
            foreach (var war in state.Disputes)
            {
                if (war.DomesticOpposition != null || war.WarSince == null || war.PeaceOn != null) continue;
                foreach (var battle in war.Battles)
                    if (battle.ClosedOn == null && battle.LocalParties is { } pair &&
                        wars.Since(pair.SideA, pair.SideB) is { } joined)
                        Activity(pair.SideA, pair.SideB, joined);
            }
        if (weekly && state.DiplomaticRelations != null)
            foreach (var (key, score) in state.DiplomaticRelations
                .Where(x => Math.Min(x.Value.FromFirst, x.Value.FromSecond) <= -70)
                .OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (pairs.ContainsKey(key)) continue;
                if (key.Split('+') is not [var a, var b] || AtWar(a, b)) continue;
                Consider(a, b, score.FromFirst, 0);
                Consider(b, a, score.FromSecond, 0);
            }
        if (weekly || date.Day == 2 || fresh.Length != 0)
            UpdateAssessments(state, countries, date, services, partners, files, fresh, currencies);
        foreach (var (observer, actor) in protests)
            state = Protest(state, observer, actor);
        return state with
        {
            Intelligence = [.. services.Select(s => s with
        {
            Reports = [.. files[s.CountryId].OrderByDescending(r => r.On)
                .ThenBy(r => r.Concerned, StringComparer.Ordinal).ThenBy(r => r.Subject, StringComparer.Ordinal)
                .ThenBy(r => r.Kind, StringComparer.Ordinal)]
        })]
        };

        void Activity(string a, string b, DateOnly since)
        {
            if (date.Day != 2 || since >= date.AddDays(-1)) return;
            var month = date.AddDays(-1).AddMonths(-1);
            if (activity.Contains(a)) Assess(a, b, month);
            if (activity.Contains(b)) Assess(b, a, month);
        }

        void Consider(string subject, string concerned, double attitude, double pressure)
        {
            if (attitude <= -70 || pressure >= 40 && attitude <= -15) Assess(subject, concerned, null);
        }

        void Assess(string subject, string concerned, DateOnly? month, Signal? signal = null)
        {
            if (subject == concerned || !countries.ContainsKey(subject) || levels.GetValueOrDefault(concerned) == 0) return;
            if (!assessed.Add((subject, concerned, month))) return;
            var kind = month == null ? "warning" : "activity";
            var audience = partners[concerned].Keys.Where(a => a != subject && !partners[a].ContainsKey(subject))
                .Prepend(concerned).Order(StringComparer.Ordinal).ToArray();
            var originals = new List<IntelligenceReport>();
            foreach (var source in audience)
            {
                var key = $"{source}/{subject}/{concerned}";
                var quality = IntelligenceDirectorate.Collection(countries[source], subject, levels[source], true);
                if (quality == 0) continue;
                var chance = .08 + .0085 * quality;
                if (signal != null) chance *= .35 + .9 * signal.Visibility;
                if (RandomEventCalendar.Sample(scenario.EventSeed, date, kind, key) >= Math.Min(.97, chance)) continue;
                var analysis = countries[source].Bureau?.Skills?.Analysis ?? quality;
                var confidence = (int)Math.Round(24 + .36 * quality + .26 * analysis +
                    15 * RandomEventCalendar.Sample(scenario.EventSeed, date, "confidence-" + kind, key));
                BorderObservation? observation = null;
                if (signal != null)
                {
                    confidence = Math.Min(98, confidence + (int)(signal.Visibility * 16));
                    observation = Interpret(signal.Region, signal.Troops, signal.Equipment, signal.Supply,
                        signal.Defensive, signal.Routine, analysis / 100d,
                        RandomEventCalendar.Sample(scenario.EventSeed, date, "classification", key), signal.Transfer);
                }
                originals.Add(new(subject, concerned, kind, date, date, confidence, source, null, ActivityMonth: month)
                { Observation = observation });
            }

            // Select from originals only. A copy cannot be passed to another alliance.
            foreach (var recipient in audience)
            {
                IntelligenceReport? best = null;
                foreach (var original in originals)
                {
                    var candidate = original;
                    if (recipient != original.Source)
                    {
                        if (!partners[recipient].TryGetValue(original.Source, out var pact) ||
                            !IntelligenceDirectorate.Instructions(countries[original.Source]).Share) continue;
                        var confidence = (int)Math.Round(original.Confidence * (.7 + .003 * pact.Credibility));
                        candidate = original with { Treaty = pact.Name, Confidence = confidence };
                    }
                    if (best == null || candidate.Confidence > best.Confidence ||
                        candidate.Confidence == best.Confidence && candidate.Source == recipient) best = candidate;
                }
                if (best == null) continue;
                var list = files[recipient];
                if (best.Observation?.Activity is "Exercise" or "Routine transfer" or "Defensive deployment") best = best with { Kind = "observation" };
                var previous = list.Find(r => r.Subject == subject && r.Concerned == concerned && r.Kind == best.Kind);
                if (previous?.Observation != null && best.Observation == null &&
                    date.DayNumber - previous.On.DayNumber < 14) continue;
                if (previous != null) list.Remove(previous);
                var prepare = recipient == concerned && best.Kind != "observation" && best.Confidence >= 55;
                if (recipient == concerned && best.Observation is { Activity: "Concentration" } observation &&
                    best.Confidence >= 72 && previous?.Observation == null)
                {
                    protests.Add((concerned, subject));
                    events?.Add(new($"{date:yyyyMMdd}/protest/{concerned}/{subject}", "diplomatic_protest", date,
                        concerned, observation.Region, "Diplomatic protest", "Military concentration detected",
                        null, PartnerCountryId: subject));
                }
                best = best with
                {
                    FirstOn = previous?.FirstOn ?? date,
                    PreparedOn = previous?.PreparedOn ?? (prepare ? date : null)
                };
                list.Add(best);
                if (recipient == concerned && prepare && previous?.PreparedOn == null && month == null)
                    events?.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-intelligence-{concerned}-{subject}"),
                        "intelligence_warning", date, concerned, null, "Civil healthcare contingency plans activated",
                        $"An assessment from {best.Source} reported heightened tensions with {subject}.", null,
                        PartnerCountryId: subject));
            }
        }
    }

    public static double CareContinuity(SecurityState state, string country, DateOnly date, string? disputeId,
        string? opponent = null)
    {
        if (disputeId == null) return 0;
        var dispute = state.Disputes.FirstOrDefault(d => d.Id == disputeId);
        if (dispute == null) return 0;
        var other = opponent ?? (dispute.SideA == country ? dispute.SideB : dispute.SideB == country ? dispute.SideA : null);
        if (other == null || opponent != null && !dispute.Opposes(country, other)) return 0;
        var reports = Service(state, country)?.Reports ?? [];
        return reports.Where(r => r.Concerned == country && r.Subject == other && r.PreparedOn < date)
            .Select(r => r.PreparedOn < r.ConfirmedOn ? .25 : r.ActivityMonth != null ? .10 : 0)
            .DefaultIfEmpty().Max();
    }
}
