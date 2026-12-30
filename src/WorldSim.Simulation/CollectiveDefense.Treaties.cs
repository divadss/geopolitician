using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class CollectiveDefense
{
    private TreatyProcedure? Procedure(DefensePact pact) => _rules.FirstOrDefault(r => r.Source == pact.Id)?.Procedure;

    // A treaty may limit invitations to a geographical area. Use the
    // applicant's current territory, including newly constituted states,
    // instead of a list of present or future applicants.
    internal static bool WithinArea(CountryDefinition country, double[][]? area)
    {
        if (area == null) return true;
        long total = 0, inside = 0;
        foreach (var region in country.Regions)
        {
            total += region.Population;
            var within = false;
            var previous = area[^1];
            foreach (var point in area)
            {
                if ((point[1] > region.Latitude) != (previous[1] > region.Latitude) &&
                    region.Longitude < (previous[0] - point[0]) * (region.Latitude - point[1]) /
                        (previous[1] - point[1]) + point[0]) within = !within;
                previous = point;
            }
            if (within) inside += region.Population;
        }
        return inside > total / 2;
    }

    private void ReviewTreaties(ImmutableArray<DefensePact>.Builder pacts,
        ImmutableArray<DisputeState>.Builder disputes, Dictionary<string, CountryState> countries, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, Func<string, string, double> affinity,
        ConstitutionalState? constitution, bool annual)
    {
        var wars = disputes.Where(d => d.WarSince <= date && d.PeaceOn == null).ToArray();
        var atWar = wars.SelectMany(d => d.Members().Where(m => m.On <= date).Select(m => m.CountryId)
            .Append(d.SideA).Append(d.SideB)).ToHashSet();
        var changed = new HashSet<string>();
        var joint = constitution?.Federations.SelectMany(f => f.Members).ToHashSet() ?? [];
        bool Unavailable(string id) => atWar.Contains(id) || changed.Contains(id) || joint.Contains(id) ||
            constitution?.Order?.Status(id)?.Lost == true;
        for (var index = 0; index < pacts.Count; index++)
        {
            var pact = pacts[index];
            if (pact.DissolvedOn != null || pact.Since > date) continue;
            var law = Procedure(pact);
            var review = pact.Review ?? PactReview.Empty;
            var invoked = wars.Any(d => d.Councils?.Any(c => c.Treaty == pact.Name && c.Activated) == true);
            void Publish(string id, string action, string title, string? peer = null)
            {
                events.Add(new($"{date:yyyyMMdd}/pact/{pact.Id}/{id}/{action}",
                    action == "dissolved" ? "defense_dissolved" : "defense_membership", date, id, null,
                    title, pact.Name, null, PartnerCountryId: peer));
            }

            // Mediation is still available within the pact. An actual attack
            // freezes operational access, not membership or existing votes.
            foreach (var war in wars)
            {
                if (war.DomesticOpposition != null || war.Initiator is not { } attacker ||
                    war.Chronicle?.FirstContact is not { } contact || contact > date ||
                    !pact.Members.Contains(attacker) || pact.Since > war.WarSince ||
                    attacker != war.SideA && attacker != war.SideB) continue;
                var defender = attacker == war.SideA ? war.SideB : war.SideA;
                var internalAttack = pact.Party(defender);
                if (review.Suspensions.Any(s => s.Country == attacker)) continue;
                if (!internalAttack)
                {
                    if (!WarAccountability.Severe(war)) continue;
                    // Outside the treaty area, require an actual majority willing to cut ties.
                    var peers = pact.Members.Where(id => id != attacker).ToArray();
                    var votes = peers.Count(id => war.Responsibility!.Coalition.Contains(id) &&
                        !war.Opposes(id, defender, date) && affinity(id, attacker) < affinity(id, defender) + 35);
                    if (votes * 2 <= peers.Length) continue;
                }
                review = review with { Suspensions = review.Suspensions.Add(new(attacker, defender, date, null)) };
                pact = pact with
                {
                    Members = pact.Members.Remove(attacker),
                    Credibility = Math.Max(0, pact.Credibility - 18),
                    Review = review
                };
                changed.Add(attacker);
                Publish(attacker, "frozen", internalAttack ? "Military cooperation suspended after an attack on an ally" :
                    "Military cooperation suspended after external aggression", defender);
            }
            if (date.Day != 1)
            {
                pacts[index] = pact;
                continue;
            }

            // Apply legal notices independently of annual policy reviews.
            // A completed exit cannot reappear through a later restoration.
            foreach (var notice in review.Notices)
                if (notice.On.AddMonths(notice.Months) <= date && (!notice.SettleCommitments || !invoked))
                    Leave(notice.Country);

            if (pact.DissolvedOn == null)
            {
                foreach (var hold in review.Suspensions)
                {
                    var id = hold.Country;
                    if (review.Notices.Any(n => n.Country == id)) continue;
                    bool fighting = wars.Any(w => pact.Members.Any(m => w.Opposes(id, m, date)) ||
                        w.Opposes(id, hold.Defender, date));
                    DateOnly? quiet = fighting ? null : hold.QuietSince ?? date;
                    if (quiet != hold.QuietSince)
                        review = review with { Suspensions = review.Suspensions.Replace(hold, hold with { QuietSince = quiet }) };
                    if (quiet?.AddMonths(6) <= date && countries.TryGetValue(id, out var c) && CanCommit(c, _neutral.GetValueOrDefault(id)) &&
                        pact.Members.Length > 0 && pact.Members.All(m => affinity(m, id) > -25 && affinity(id, m) > -25))
                    {
                        review = review with { Suspensions = [.. review.Suspensions.Where(s => s.Country != id)] };
                        pact = pact with { Members = pact.Members.Add(id), Credibility = Math.Min(100, pact.Credibility + 4) };
                        changed.Add(id);
                        Publish(id, "restored", "Military cooperation restored", hold.Defender);
                    }
                    else if (annual && hold.Since.AddMonths(18) <= date &&
                        (fighting || pact.Credibility < 40 || affinity(id, hold.Defender) < -30)) Withdraw(id);
                    if (pact.DissolvedOn != null) break;
                }
            }

            if (annual && pact.DissolvedOn == null)
            {
                foreach (var id in pact.Members.Concat(review.Suspensions.Select(h => h.Country)).ToArray())
                    if (constitution?.Order?.Status(id)?.Status == "Dissolved" && pact.DissolvedOn == null) Leave(id);
                if (pact.Members.Length >= 2 && !invoked)
                {
                    var trust = pact.Members.ToDictionary(id => id, id =>
                        pact.Members.Where(m => m != id).Average(m => affinity(id, m)));
                    var reliability = pact.Members.Average(id => countries.TryGetValue(id, out var member)
                        ? DiplomaticHistory.Reliability(member) : 0);
                    var target = Math.Clamp(35 + .52 * trust.Values.Average() + .42 * reliability -
                        12 * review.Suspensions.Length, 0, 100);
                    pact = pact with { Credibility = .89 * pact.Credibility + .11 * target };
                    foreach (var id in pact.Members)
                    {
                        if (Recent(id) || Unavailable(id) || !countries.TryGetValue(id, out var member) ||
                            member.Institutions?.HasState == false || review.Notices.Any(n => n.Country == id)) continue;
                        var isolation = member.Politics?.Direction?.Isolation ?? 0;
                        if ((trust[id] < -10 + 35 * isolation || pact.Credibility < 40 && trust[id] < 25) && Draw(id) < .15)
                        {
                            Withdraw(id);
                            break;
                        }
                    }
                }
            }

            var ready = pact.DissolvedOn == null && pact.Expandable && pact.Credibility >= 55 &&
                pact.Members.Length >= 2 && !invoked && review.Suspensions.IsEmpty && review.Notices.IsEmpty;
            if (review.Pending is { } application)
            {
                var id = application.Applicant;
                var all = pact.Members.Append(id).Order(StringComparer.Ordinal).ToArray();
                var changedTerms = !all.SequenceEqual(application.Decisions.Select(d => d.Country)) ||
                    application.Decisions.Any(d => !countries.TryGetValue(d.Country, out var c) || c.GovernmentTerm != d.Term);
                var reason = !ready || changedTerms ? "Mandate changed" : !Eligible(id) ? "Accession conditions no longer met" : null;
                if (reason != null || application.Opened.AddMonths(6) <= date)
                {
                    var decisions = reason == null ? Ballots(id, true) : application.Decisions;
                    if (decisions.Any(d => !d.Approved)) reason ??= "Ratification refused";
                    var result = application with
                    {
                        Decisions = decisions,
                        Reviewed = date,
                        Stage = reason == null ? "Accepted" : "Declined",
                        Reason = reason
                    };
                    review = review with { Applications = review.Applications.SetItem(review.Applications.Length - 1, result) };
                    if (reason == null) Join(id);
                    else Publish(id, "declined", "Defense pact invitation lapses");
                }
            }
            else if (annual && ready && !pact.Members.Any(changed.Contains))
            {
                foreach (var id in countries.Keys.Where(id => !pact.Members.Contains(id) && Draw(id) < (law == null ? .025 : .08))
                    .OrderBy(Draw).ThenBy(id => id, StringComparer.Ordinal))
                {
                    if (!Eligible(id) || Recent(id) || review.Applications.Any(a => a.Applicant == id && a.Reviewed.AddYears(3) > date))
                        continue;
                    if (law == null)
                    {
                        Join(id);
                        break;
                    }
                    var ballots = Ballots(id, false);
                    if (ballots.Any(d => !d.Approved)) continue;
                    review = review with { Applications = [.. review.Applications.TakeLast(7), new(id, date, date, "Invited", ballots)] };
                    changed.Add(id);
                    Publish(id, "invited", "Invitation to join defense pact");
                    break;
                }
            }
            pacts[index] = ReferenceEquals(pact.Review, review) || pact.Review == null && review == PactReview.Empty
                ? pact : pact with { Review = review };

            bool Recent(string id) => pact.Changes.Any(c => c.CountryId == id && c.On.AddYears(5) > date);
            double Draw(string id) => RandomEventCalendar.Sample(scenario.EventSeed, date, "treaty-review", pact.Id + "/" + id);

            bool Eligible(string id)
            {
                if (Unavailable(id) || pact.Members.Contains(id) || !countries.TryGetValue(id, out var c) ||
                    c.Institutions?.HasState != true || c.GovernmentSupport < 50 || c.Politics?.Direction?.Isolation > .55 ||
                    !CanCommit(c, _neutral.GetValueOrDefault(id))) return false;
                if (law?.AccessionArea != null && (scenario.Countries.FirstOrDefault(c => c.Id == id) is not { } country ||
                    !WithinArea(country, law.AccessionArea))) return false;
                foreach (var other in pacts)
                {
                    if (other.Id == pact.Id || other.DissolvedOn != null || other.Since > date) continue;
                    if (other.Review?.Pending?.Applicant == id ||
                        other.Party(id) && other.Expandable && (law?.Exclusive == true || Procedure(other)?.Exclusive == true)) return false;
                }
                return pact.Members.All(m => countries.TryGetValue(m, out var state) && state.Institutions?.HasState == true &&
                    affinity(m, id) >= 0 && CivilRelations.Link(state, id)?.Recognized != false &&
                    CivilRelations.Link(c, m)?.Recognized != false) &&
                    pact.Members.Average(m => affinity(id, m)) >= (law == null ? 35 : 15);
            }

            ImmutableArray<TreatyDecision> Ballots(string applicant, bool binding)
            {
                var decisions = ImmutableArray.CreateBuilder<TreatyDecision>();
                foreach (var id in pact.Members.Append(applicant).Order(StringComparer.Ordinal))
                {
                    var c = countries[id];
                    var support = id == applicant ? pact.Members.Average(m => affinity(id, m)) : affinity(id, applicant);
                    var benefit = .3 * c.GovernmentSupport + .3 * pact.Credibility + .25 * (50 + .5 * support) +
                        .15 * DiplomaticHistory.Reliability(c) - 25 * (c.Politics?.Direction?.Isolation ?? 0);
                    var willing = benefit >= 47 && CanCommit(c, _neutral.GetValueOrDefault(id)) &&
                        c.Assembly is not ({ Caretaker: true } or { ConfidenceLostOn: not null } or { Constituent: true });
                    decisions.Add(TreatyBallots.Decide(c, date, "Defense", benefit, willing, binding));
                }
                return decisions.ToImmutable();
            }

            void Join(string id)
            {
                pact = pact with { Members = pact.Members.Add(id), Changes = pact.Changes.Add(new(date, id, true)) };
                changed.Add(id);
                Publish(id, "admitted", "Joined defense pact");
            }

            void Withdraw(string id)
            {
                if (law is not { WithdrawalMonths: > 0 })
                {
                    Leave(id);
                    return;
                }
                review = review with { Notices = review.Notices.Add(new(id, date, law.WithdrawalMonths, law.SettleCommitments)) };
                changed.Add(id);
                Publish(id, "notice", "Withdrawal from defense pact announced");
            }

            void Leave(string id)
            {
                if (pact.DissolvedOn != null) return;
                review = review with
                {
                    Notices = [.. review.Notices.Where(n => n.Country != id)],
                    Suspensions = [.. review.Suspensions.Where(h => h.Country != id)]
                };
                var remaining = pact.Members.Remove(id);
                var parties = remaining.Concat(review.Suspensions.Select(s => s.Country)).ToArray();
                var dissolve = parties.Length < 2;
                var changes = pact.Changes.Add(new(date, id, false));
                changed.Add(id);
                Publish(id, "withdrawn", "Left defense pact");
                if (dissolve)
                {
                    foreach (var other in parties)
                    {
                        changed.Add(other);
                        changes = changes.Add(new(date, other, false));
                    }
                    review = review with { Suspensions = [], Notices = [] };
                    Publish(parties.FirstOrDefault() ?? id, "dissolved", "Defense pact dissolved");
                }
                pact = pact with { Members = dissolve ? [] : remaining, Changes = changes, DissolvedOn = dissolve ? date : null };
            }
        }
        if (annual) Found(pacts, countries, date, events, affinity, Unavailable);
    }
}
