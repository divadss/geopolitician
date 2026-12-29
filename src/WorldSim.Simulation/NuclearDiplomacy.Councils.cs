using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    private sealed record Question(DisputeState War, string Country, string Opponent, double Occupied,
        bool Collapse, NuclearCrisisReport? Answer, int Round);

    private sealed record Resolution(int Index, Question Question, DefenseState Force, double Priority);

    // One political decision per uninterrupted critical episode, not another
    // independent lottery every morning. A declaration has a strong but finite
    // effect. These are game weights, not estimates of real state behaviour.
    internal static double Risk(NuclearPosition position, double threat, bool answer, bool consultations,
        bool mutual, double checks)
    {
        if (position.Doctrine is not { Available: > 0 } policy) return 0;
        var restraint = .30 * checks + .18 * position.AssuranceConfidence + .16 * position.Concern / 100 +
            .13 * position.DisarmamentSupport / 100 + .18 * policy.Memory;
        var choice = (answer ? .48 : .12 * Math.Clamp(threat, 0, 1)) * (1 - Math.Clamp(restraint, 0, .92));
        if (mutual && !answer) choice *= .48;
        if (consultations || position.Posture == "Seek agreements") choice *= .4;
        if (!answer && policy.Pledged) choice *= 1 - .985 * Math.Clamp(policy.Credibility, 0, 1);
        return choice;
    }

    internal static bool Paused(SecurityState state, DisputeState war, DateOnly on)
    {
        if (war.Surrender?.SignedOn != null || war.Chronicle?.Strategy?.Accepted == true) return true;
        if ((state.CeasefireOffers ?? []).Any(o => o.IsFor(war) && o.RegionId == null &&
            o.Accepted == true && o.RespondedOn <= on && o.VoidedOn == null && (o.EndsOn == null || on < o.EndsOn))) return true;
        var paused = false;
        foreach (var b in war.Battles)
        {
            if (b.ClosedOn != null) continue;
            if (!b.Suspended && !(b.CeasefireUntil > on)) return false;
            paused = true;
        }
        return paused;
    }

    // Only the directly affected parties can be considered. A renewed war does
    // not inherit a previous response, occupation, warning or unresolved rumour.
    private IEnumerable<Question> Questions(SecurityState state, NuclearAffairs affairs, DateOnly date,
        IReadOnlyDictionary<string, CountryState> governments)
    {
        var occupied = (state.Occupations ?? []).Where(o => o.Since <= date && o.CessionOn == null &&
            o.WithdrawalOn == null && affairs.Countries.GetValueOrDefault(o.Sovereign)?.Doctrine is { Available: > 0 })
            .ToLookup(o => (o.DisputeId, o.WarId));
        var reports = affairs.Reports ?? [];
        if (occupied.Count == 0 && !reports.Any(r => r.Action != null && date.DayNumber - r.On.DayNumber <= 21)) yield break;
        foreach (var war in state.Disputes)
        {
            if (war.DomesticOpposition != null || war.SideA == war.SideB || war.PeaceOn != null ||
                war.WarSince is not { } since || since > date) continue;
            var claims = occupied[(war.Id, war.ActiveWarId ?? war.Id)];
            var last = reports.LastOrDefault(r => (r.UsedBy != null || r.Action != null) &&
                r.DisputeId == war.Id && r.WarSince == since && r.On <= date);
            if (last == null && !claims.Any() || Paused(state, war, date)) continue;
            if (last != null)
            {
                // Older saves lack a confirmed physical outcome. Do not invent
                // one on restore. Interception and mediation can end an exchange.
                if (last.Action is not { Reached: > 0 } action || last.ReplyDecidedOn != null || last.On >= date ||
                    date.DayNumber - last.On.DayNumber > 21) continue;
                var respondent = action.Actor == war.SideA ? war.SideB : war.SideA;
                var rounds = reports.Count(r => r.Action != null && r.DisputeId == war.Id && r.WarSince == since);
                if (rounds < 4 && affairs.Countries.GetValueOrDefault(respondent)?.Doctrine is { Available: > 0 })
                    yield return new(war, respondent, action.Actor, 0, false, last, rounds + 1);
                continue;
            }

            foreach (var group in claims.Where(o => o.Since >= since &&
                (o.Sovereign == war.SideA && o.Controller == war.SideB ||
                    o.Sovereign == war.SideB && o.Controller == war.SideA)).GroupBy(o => o.Sovereign))
            {
                var country = group.Key;
                if (!governments.TryGetValue(country, out var govt)) continue;
                // Opening weights keep flight and evacuation from erasing a loss
                // of control. Count only regions under today's sovereignty.
                var held = group.Select(x => x.RegionId).ToHashSet(StringComparer.Ordinal);
                long total = 0, lost = 0;
                foreach (var region in _countries[country].Regions)
                {
                    if ((state.SovereignAt(region.Id, date) ?? country) != country) continue;
                    total += region.Population;
                    if (held.Contains(region.Id)) lost += region.Population;
                }
                foreach (var transfer in state.Administration ?? [])
                {
                    if (transfer.Sovereign != country || transfer.EffectiveOn > date ||
                        _countries[country].Regions.Any(r => r.Id == transfer.RegionId) ||
                        !ScenarioIndex.For(scenario).Regions.TryGetValue(transfer.RegionId, out var region)) continue;
                    total += region.Population;
                    if (held.Contains(region.Id)) lost += region.Population;
                }
                if (lost > 0 && total > 0)
                    yield return new(war, country, country == war.SideA ? war.SideB : war.SideA, lost / (double)total,
                        CivicContinuity.AuthorityAtRisk(govt), null, 1);
            }
        }
    }

    internal SecurityState Advance(SecurityState state, IReadOnlyDictionary<string, CountryState> governments,
        DateOnly date, CrisisDiplomacy diplomacy, ImmutableArray<WorldEvent>.Builder events)
    {
        var affairs = state.NuclearAffairs ?? Open(governments);
        if (!scenario.GlobalCalibration || affairs.ReviewedOn >= date)
            return state.NuclearAffairs == null ? state with { NuclearAffairs = affairs } : state;
        affairs = ReviewPolicies(EnsurePolicies(affairs, governments), state, date, governments.Values, events, changeOnly: true);
        var previous = affairs.Councils ?? [];
        // Daily work is sparse. Routine consultations still use the monthly path.
        if (previous.IsEmpty && !(state.Occupations ?? []).Any(o =>
            o.WithdrawalOn == null && o.CessionOn == null && affairs.Countries.GetValueOrDefault(o.Sovereign)?.Doctrine != null) &&
            (affairs.Reports is not { Length: > 0 } notes || date.DayNumber - notes[^1].On.DayNumber > 21))
            return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };

        var decisions = ImmutableArray.CreateBuilder<NuclearCouncil>();
        var candidates = new List<Resolution>();
        var minutes = affairs.Minutes;
        var crises = affairs.Crises;
        var reports = affairs.Reports;

        void Minute(NuclearCouncil row, string decision, string reason, string? cause)
        {
            minutes = Record(minutes, new(row.EventId, date, row.Country, row.Opponent, row.DisputeId, decision, reason));
            events.Add(new(row.EventId, "nuclear_council", date, row.Country, null, decision, reason,
                cause, PartnerCountryId: row.Opponent));
        }

        string Key(string war, string country) => FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_council/{war}/{country}");

        foreach (var q in Questions(state, affairs, date, governments))
        {
            var war = q.War;
            var force = state.Defense.FirstOrDefault(f => f.CountryId == q.Country);
            var position = affairs.Countries[q.Country];
            var prior = previous.FirstOrDefault(c => c.DisputeId == war.Id && c.WarSince == war.WarSince &&
                c.Country == q.Country && c.AnswerTo == q.Answer?.EventId);
            if (!governments.TryGetValue(q.Country, out var govt) || govt.Institutions is not { HasState: true } institutions ||
                force?.Composition == null || force.ActivePersonnel is not > 0) continue;
            var response = q.Answer != null;
            var threat = response ? 1 : Math.Clamp(q.Occupied + (q.Collapse ? .55 : 0), 0, 1);
            var talks = war.MediationOfferedOn is { } offered && offered >= war.WarSince && date.DayNumber - offered.DayNumber <= 14 ||
                (state.CeasefireOffers ?? []).Any(o => o.IsFor(war) && o.CanRespond(date));
            var authority = force.Governance?.CanAuthorize != false && govt.Assembly?.Caretaker != true &&
                institutions.Government?.Authority is not (RegimeState.Occupation or RegimeState.Collapse);
            var alert = force.Sustainment?.Alert ?? 0;
            var level = !authority || war.Surrender != null ? 1 : alert < 3 || threat < .35 ? 2 : 3;
            var reason = !authority ? "Civil authority unavailable" : war.Surrender != null ? "Settlement in progress" :
                response ? "Confirmed use by the other party" : q.Collapse ? "Government continuity at risk" : "Loss of territorial control";
            var row = prior;
            if (row == null || row.Level != level || !row.Decided && row.Reason != reason ||
                position.Doctrine?.RegimeChangedOn > row.Since)
            {
                row = new(q.Country, q.Opponent, war.Id, war.WarSince!.Value, date, level, reason,
                    Key(war.Id, q.Country), q.Answer?.EventId);
                var decision = level switch
                {
                    1 => "Authorization suspended",
                    2 => "Emergency consultations",
                    _ => "Critical review"
                };
                Minute(row, decision, reason, prior?.EventId ?? q.Answer?.EventId);
                if (!crises.Any(c => c.DisputeId == war.Id && c.ResolvedOn == null))
                {
                    crises = crises.RemoveAll(c => c.DisputeId == war.Id)
                        .Add(new(war.Id, row.EventId, date, "Emergency international session"));
                }
            }
            if (level == 3 && !row.Decided && govt.DeploymentMandate == null && date.DayNumber - row.Since.DayNumber >= 3)
            {
                // Standing down after restraint reduces the alert. Neither
                // that change nor the end of a truce creates a fresh attack.
                if (q.Answer is { } source && reports is { } entries)
                    reports = entries.Replace(source, source with { ReplyDecidedOn = date });
                var checks = (institutions.Practice.Axes.CivilianControl + institutions.Practice.Axes.ExecutiveChecks) / 200;
                var mutual = affairs.Countries.GetValueOrDefault(q.Opponent)?.Doctrine is { Available: > 0 };
                var chance = Risk(position, threat, response, talks, mutual, checks);
                var draw = Roll(row.EventId, "council", date);
                if (draw < chance)
                    candidates.Add(new(decisions.Count, q, force, Roll(row.EventId, "mandate", date)));
                else
                {
                    var explanation = talks ? "Ceasefire negotiations" : position.Doctrine!.Pledged && !response ?
                        "No first use" : mutual ? "Risk of retaliation" : "Humanitarian consequences";
                    row = row with { Decided = true, Reason = explanation, EventId = Key(war.Id, q.Country) };
                    Minute(row, "Restraint", explanation, prior?.EventId);
                }
            }
            decisions.Add(row);
        }
        foreach (var former in previous)
            if (!decisions.Any(c => c.DisputeId == former.DisputeId && c.Country == former.Country))
                Minute(former with { EventId = Key(former.DisputeId, former.Country) },
                    "Review concluded", "Conditions changed", former.EventId);

        affairs = affairs with { Minutes = minutes, Crises = crises, Reports = reports, ReviewedOn = date };
        // Both cabinets consider the *same* opening facts. One state cannot
        // commit its national reserve to multiple wars at once. Exact ties defer.
        foreach (var item in candidates.OrderByDescending(c => c.Priority))
        {
            var q = item.Question;
            var row = decisions[item.Index];
            if (candidates.Any(other => other.Index != item.Index && other.Priority >= item.Priority &&
                (other.Question.War.Id == q.War.Id || other.Question.Country == q.Country)))
            {
                decisions[item.Index] = row with { Decided = true, Reason = "Decision deferred" };
                continue;
            }
            (state, affairs, var ruling) = Resolve(state, affairs, q, row, item.Force, date, diplomacy, events);
            decisions[item.Index] = row with { Decided = true, Reason = ruling };
        }

        // A government may also be the recipient in a simultaneous crisis.
        // Settle all commitments before applying new damage to remaining stock.
        if (affairs.Reports is { } settled)
            for (var i = reports?.Length ?? 0; i < settled.Length; i++)
            {
                var report = settled[i];
                if (report.Action is not { Reached: > 0, RegionId: { } region } action) continue;
                var recipient = report.CountryA == action.Actor ? report.CountryB : report.CountryA;
                affairs = RecordDamage(affairs, recipient, region, date, report.EventId, action.Actor, report.DisputeId, events, true);
            }
        return state with { NuclearAffairs = affairs with { Councils = decisions.Count > 0 ? decisions.ToImmutable() : null } };
    }
}
