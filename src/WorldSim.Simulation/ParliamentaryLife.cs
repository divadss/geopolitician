using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private IReadOnlyDictionary<string, int>? RenewUpper(ImmutableArray<PoliticalParty> parties)
    {
        if (system.UpperSeats == 0 || state.Institutions?.Government is { NewConstitution: true, PartyTerms: 0 })
            return null;
        if (!parties.Any(p => p.Admitted)) return prior?.Senate?.Values.Sum() == system.UpperSeats ? prior.Senate : null;
        var replacement = state.Institutions?.Government is { NewConstitution: true };
        var (years, portion, month) = replacement ? (state.ElectionCycle?.TermYears ?? 4, 1, date.Month) : country.Id switch
        {
            "USA" => (2, 3, 11),
            "CZE" => (2, 3, 10),
            "JPN" => (3, 2, 7),
            "AUS" => (3, 2, 10),
            "FRA" => (3, 3, 9),
            "BRA" => (4, 3, 10),
            "IND" => (2, 3, 4),
            "ARG" => (2, 3, 10),
            "CAN" or "GBR" => (1, 12, 1),
            "DEU" or "AUT" => (1, 5, 10),
            _ => (country.ElectionLaw?.TermYears is > 0 and < 10 ? country.ElectionLaw.TermYears : 4, 1, 10)
        };
        var old = prior?.Senate;
        // Both Italian chambers are elected together, including early elections.
        var renewalDue = (replacement || country.Id == "ITA") && state.Assembly is { } sitting
            ? sitting.Election > date.AddMonths(-1) && sitting.Election <= date
            : date.Month == month && (date.Year - (country.Id == "JPN" ? 2001 : 2000)) % years == 0;
        if (old != null && old.Values.Sum() == system.UpperSeats && !renewalDue) return old;
        var total = system.UpperSeats;
        var renew = old == null ? total : Math.Max(1, total / portion);
        var weights = parties.Where(p => p.Admitted).ToDictionary(p => p.Id, p => p.Official);
        if (!replacement && country.Id is "DEU" or "AUT" or "IND")
            foreach (var party in parties.Where(p => p.Admitted))
                weights[party.Id] += (prior?.Regions.Count(r => r.Council == party.Name) ?? 0) * 2;
        var result = PoliticalBallots.Divide(weights, renew, 0);
        if (old != null && renew < total)
            foreach (var (id, seats) in RegionalVoting.Apportion(old.ToDictionary(x => x.Key, x => (double)x.Value), total - renew))
                if (seats > 0) result[id] = result.GetValueOrDefault(id) + (int)seats;
        Record("Upper chamber", $"{renew} seats renewed · {parties.FirstOrDefault(p => p.Id == result.MaxBy(s => s.Value).Key)?.Name}");
        return result;
    }

    private List<PartyTie> Relations(ImmutableArray<PoliticalParty> parties, IReadOnlyList<Bill> bills)
    {
        var old = Previous?.Relations.ToDictionary(r => (r.A, r.B), r => r);
        // Attribute the division to the legislature that actually voted. A later
        // referendum may be settled after an intervening parliamentary election.
        var settled = bills.Where(b => b.Division != null && (b.PublicVote is null ? b.Decided == date :
            b.Status == "Public consultation" && !((prior?.Bills ?? []).Any(old =>
                old.Proposed == b.Proposed && old.Title == b.Title && old.PublicVote != null)))).ToArray();
        List<PartyTie> ties = [];
        for (int i = 0; i < parties.Length; i++)
            for (int j = i + 1; j < parties.Length; j++)
            {
                var a = parties[i];
                var b = parties[j];
                var previousTie = old?.GetValueOrDefault((a.Id, b.Id)) ?? old?.GetValueOrDefault((b.Id, a.Id));
                var previous = previousTie?.Trust ?? 50;
                var rivals = a.Organization?.Bloc is { } blocA && b.Organization?.Bloc is { } blocB && blocA != blocB;
                var rivalry = previousTie?.Rivalry ?? (rivals ? 65 : 0);
                var allies = pact.Partners.Contains(a.Id) && pact.Partners.Contains(b.Id);
                var target = 74 - 1.28 * a.Program.Distance(b.Program) + (allies ? 9 - pact.Disputes * 7 : 0);
                if (a.Organization?.Parent == b.Id || b.Organization?.Parent == a.Id) target -= 23;
                var trust = Adjust(previous, target, .055);
                rivalry = Adjust(rivalry, rivals ? 82 : allies || ElectoralAlliances.Allied(a, b) ? 0 :
                    Math.Max(0, 40 - trust), .019);
                foreach (var bill in settled)
                {
                    if (!bill.Division!.TryGetValue(a.Id, out var first) || !bill.Division.TryGetValue(b.Id, out var second)) continue;
                    bool Supports(string id, int yes) => state.Assembly?.Seats.TryGetValue(id, out var seats) == true && yes * 2 > seats;
                    var together = Supports(a.Id, first) == Supports(b.Id, second);
                    trust = Score(trust + (together ? 2 : allies ? -9 : -2));
                    rivalry = Score(rivalry + (together ? -1 : allies ? 6 : 1));
                }
                ties.Add(new(a.Id, b.Id, trust, rivalry));
            }
        return ties;
    }

    private AssemblyState? Floor(ref ImmutableArray<PoliticalParty> parties)
    {
        var a = state.Assembly;
        if (a is { Caretaker: true, Pending: null, Provisional: false } && prior != null)
        {
            if (CaretakerMandate.Supported(a, date)) return a;
            if (a.Confidence != null)
            {
                Record("Confidence vote", date >= CaretakerMandate.Expires(a)
                    ? "The temporary reform mandate expired." : "Parliament withdrew support from the interim cabinet.", true);
                a = a with { Confidence = null, ConfidenceLostOn = a.ConfidenceLostOn ?? date };
            }
            if (a.ConfidenceLostOn == null || state.ElectionCycle?.EarlyElectionCalledOn != null) return a;
            var rules = state.Institutions?.Government?.Charter ?? country.Charter;
            var replacementPact = CaretakerMandate.SeekConfidence(state, a, prior, parties, date, rules);
            if (replacementPact != null)
            {
                Record("Confidence vote", "A parliamentary majority or confidence agreement permits a return to party government.", true);
                return a with { Pending = replacementPact with { CauseId = events[^1].Id } };
            }
            if (rules?.Confidence == true && state.ElectionCycle is
                { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null })
                callEarly = LegislativeConsent.MayDissolve(state, date, true);
            return a;
        }
        if (a is not { Provisional: false, Pending: null, Caretaker: false } ||
            state.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null }) return a;
        if (Charter.FreeMandate && (date.Month == 3 || mergers.Count > 0))
        {
            var seats = a.Seats.ToDictionary(StringComparer.Ordinal);
            var changed = false;
            foreach (var (former, partner) in mergers)
                if (seats.Remove(former, out var transfer))
                {
                    seats[partner] = seats.GetValueOrDefault(partner) + transfer;
                    changed = true;
                }
            for (var i = 0; i < parties.Length; i++)
            {
                var p = parties[i];
                if (p.Organization is not { Parent: { } source, Defectors: 0 } wing || wing.Since.Year != date.Year ||
                    !p.Admitted || seats.GetValueOrDefault(source) < 3 || Draw("defect" + p.Id) > .52) continue;
                var transferred = Math.Clamp((int)(seats[source] * (.03 + .13 * Draw("defectors" + p.Id))), 1, seats[source] - 1);
                changed = true;
                seats[source] -= transferred;
                seats[p.Id] = seats.GetValueOrDefault(p.Id) + transferred;
                parties = parties.SetItem(i, p with { Organization = wing with { Defectors = transferred } });
                Record("Floor crossing", $"{transferred} members joined {p.Name}.", true);
            }
            // Even without a split a dissident can join an existing caucus.
            var sourceParty = parties.Where(p => p.Admitted && seats.GetValueOrDefault(p.Id) > 2)
                .MinBy(p => p.Cohesion);
            if (!changed && sourceParty is { Cohesion: < 72 } from &&
                Draw("crossing") < (72 - from.Cohesion) * .013)
            {
                var to = parties.Where(p => p.Admitted && p != from && seats.GetValueOrDefault(p.Id) > 0 &&
                    (Previous?.Trust(from.Id, p.Id) ?? 50) > 35).MinBy(p => p.Program.Distance(from.Program));
                if (to != null && to.Program.Distance(from.Program) < 28)
                {
                    seats[from.Id]--;
                    seats[to.Id]++;
                    changed = true;
                    Record("Floor crossing", $"One member moved from {from.Name} to {to.Name}.", true);
                }
            }
            if (changed) a = a with { Seats = seats };
        }
        var replacement = state.Institutions?.Government is { NewConstitution: true };
        var needsConfidence = replacement ? state.Institutions!.Government!.Charter?.Confidence ??
            state.Institutions.Government.System == RegimeState.Parliamentary : country.ElectionLaw?.FormsGovernment == true;
        if (!needsConfidence || a.Cabinet is not { Count: > 0 } members ||
            state.ElectionCycle is not { EarlyElectionCalledOn: null } || state.NextElection.DayNumber - date.DayNumber < 96 ||
            pact.Months < 4 || a.ConfidenceLostOn != null) return a;

        var majority = PoliticalBallots.Occupied(a) / 2 + 1;
        var danger = state.Society?.Civic?.Risk ?? 0;
        var seatsHeld = members.Sum(id => a.Seats.GetValueOrDefault(id));
        if (danger > .48 && seatsHeld < majority * 1.35 && Draw("unity") < danger * .4)
        {
            var ally = parties.Where(p => p.Admitted && !members.Contains(p.Id) && a.Seats.GetValueOrDefault(p.Id) > 0)
                .MaxBy(p => a.Seats[p.Id] * (1 + p.Cohesion / 100));
            if (ally != null)
            {
                var joint = members.Append(ally.Id).ToArray();
                pact = pact with { Partners = joint };
                Record("National unity", $"{ally.Name} joined the government during a national crisis.", true);
                return a with { Cabinet = joint };
            }
        }
        // In flexible parliamentary terms a minority cabinet may seek a
        // stronger mandate while ahead. Fixed terms still require a failed vote.
        if (LegislativeConsent.MayDissolve(state, date, false) &&
            (replacement || country.ElectionLaw?.TermIsMaximum == true || country.Id == "JPN") && (date.Month == 6 || country.Id == "JPN" && date.Month == 9) && pact.Months >= 18 &&
            state.NextElection > date.AddMonths(6) && a.Election.AddMonths(18) < date && a.Confidence == null)
        {
            var held = members.Sum(id => a.Seats.GetValueOrDefault(id));
            var polling = parties.Where(p => members.Contains(p.Id)).Sum(p => p.Poll);
            // Compare like with like. Party polls exclude the nonpartisan
            // mandates that the ballot model reserves (11 of 20 on Niue).
            var contested = a.Seats.Where(x => country.Assembly?.Parties.GetValueOrDefault(x.Key)?.Unaffiliated != true)
                .Sum(x => x.Value);
            var advantage = polling - 100d * held / Math.Max(1, contested);
            if (contested >= majority && (held < majority || pact.Disputes > 0 || country.Id == "JPN") && advantage > 3 &&
                Draw("seek mandate") < Math.Min(.5, advantage * .035))
            {
                callEarly = true;
                return a;
            }
        }
        var stress = economy.Funding?.Stress ?? 0;
        var broken = pledges.Count(g => g.Term == pact.Term && g.Agreed && g.Status is "Missed" or "Blocked" &&
            g.Reason != "External shock");
        var sponsor = members[0];
        var manifestos = parties.ToDictionary(p => p.Id, p => p.Program);
        double Leverage(string id)
        {
            var pivotal = seatsHeld >= majority && seatsHeld - a.Seats.GetValueOrDefault(id) < majority;
            var missed = pledges.Any(g => g.Term == pact.Term && g.Agreed && g.Sponsor == id &&
                g.Status is "Missed" or "Blocked" && g.Reason != "External shock");
            var division = manifestos.TryGetValue(id, out var small) && manifestos.TryGetValue(sponsor, out var lead)
                ? Math.Max(0, Math.Abs(lead.Secularism - small.Secularism) - 25) : 0;
            return (missed ? pivotal ? 26 : 15 : 0) + .31 * division;
        }
        var unrest = members.Skip(1).OrderBy(id => (Previous?.Trust(sponsor, id) ?? 50) - Leverage(id)).FirstOrDefault();
        var friction = 8 * pact.Disputes + 6 * broken + 25 * stress + 42 - state.GovernmentSupport;
        var veto = pledges.Any(g => g.Term == pact.Term && g.Sponsor == unrest && g.Reason == "Coalition veto");
        var exitPressure = friction + (unrest == null ? 0 : Leverage(unrest)) + (veto ? 13 : 0) + 60 - (unrest == null ? 60 : Previous?.Trust(sponsor, unrest) ?? 50);
        var exit = unrest != null && exitPressure > 10 && Draw("coalition exit") < Math.Min(.5, exitPressure / 400);
        var budget = date.Month == 12 || pact.Budget == "Provisional";
        var charter = state.Institutions!.Government?.Charter ?? country.Charter;
        var negative = charter?.Procedure.NegativeConfidence ?? Folketing.Negative(country.Id);
        if (!budget && !exit && !(date.Month is 3 or 9 && friction > 32)) return a;
        var partners = members.Where(id => !exit || id != unrest).ToArray();
        var allies = partners.Concat(a.Confidence?.Parties ?? []).ToHashSet();
        var votes = 0;
        var abstentions = 0;
        foreach (var p in parties)
        {
            var seats = a.Seats.GetValueOrDefault(p.Id);
            var loyal = allies.Contains(p.Id);
            var dissent = Math.Max(0, friction + 35 * Draw("whip" + p.Id) - p.Cohesion * .6);
            var defect = dissent / 160;
            if (!loyal && !budget && negative && p.Id != unrest &&
                (Previous?.Trust(sponsor, p.Id) ?? 50) >= 44 && friction < 55)
                abstentions += seats;
            if (loyal) votes += (int)Math.Round(seats * Math.Clamp(1 - defect, .4, 1));
            else if (p.Id != unrest && budget && (Previous?.Trust(sponsor, p.Id) ?? 50) > 58 && Draw("budget deal" + p.Id) < .55)
                votes += (int)Math.Round(seats * .25);
        }
        // Independents hold real seats, especially in island parliaments.
        // Do not turn every unaffiliated legislator into a permanent no vote.
        var independents = a.Seats.Where(x => !PoliticalBallots.Vacant(x.Key) && country.Assembly?.Parties.GetValueOrDefault(x.Key)?.Unaffiliated == true)
            .Sum(x => x.Value);
        votes += (int)Math.Round(independents * Math.Clamp(.28 + .005 * state.GovernmentSupport +
            .002 * (prior?.Trust ?? 50) - .2 * stress + .18 * (Draw("independents") - .5), 0, 1));
        var approved = !budget && negative
            ? PoliticalBallots.Occupied(a) - votes - abstentions < majority
            : votes >= majority;
        var confidence = exit || !budget || !approved && pact.Budget == "Provisional";
        pact = pact with
        {
            Budget = budget ? approved ? "In force" : "Provisional" : pact.Budget,
            Disputes = Math.Clamp(pact.Disputes + (approved ? -1 : 1), 0, 9),
            ConfidenceVotes = confidence ? votes : pact.ConfidenceVotes,
            Partners = partners
        };
        if (budget) Record("Budget", $"{pact.Budget} · {votes}/{PoliticalBallots.Occupied(a)}");
        if (exit)
        {
            Record("Coalition exit", $"{unrest} left the cabinet.", true);
            a = a with { Cabinet = partners };
        }
        if (!confidence) return a;
        Record("Confidence vote", $"{votes}/{PoliticalBallots.Occupied(a)}", true);
        if (approved) return a;
        var eligible = parties.Where(p => p.Admitted && a.Seats.GetValueOrDefault(p.Id) > 0 && p.Id != sponsor)
            .OrderByDescending(p => a.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length > 0 && prior != null)
        {
            var offer = PoliticalBallots.Negotiate(prior with { Parties = parties }, a, [.. eligible.Select(p => p.Id)], majority, country.Id, negative);
            var alternative = offer.Cabinet.Concat(offer.Confidence?.Parties ?? []).Distinct()
                .Sum(id => a.Seats.GetValueOrDefault(id));
            if (LegislativeConsent.CanReplace(charter, alternative >= majority, offer.Tolerated))
            {
                var leader = eligible.First(p => p.Id == offer.Cabinet[0]);
                var dateOfOffice = date.AddDays(offer.Delay);
                var support = offer.Confidence is { } deal ? deal with { EffectiveOn = dateOfOffice } : null;
                return a with
                {
                    ConfidenceLostOn = date,
                    Confidence = null,
                    Pending = new(dateOfOffice,
                    offer.Cabinet, new(leader.Leader.Name, leader.Id, leader.Name), support, events[^1].Id)
                };
            }
        }
        if (charter?.Procedure.Constructive == true)
        {
            Record("Confidence vote", "No majority elected a successor. The cabinet remains in office.", true);
            return a;
        }
        var backing = parties.Where(p => p.Admitted && a.Seats.ContainsKey(p.Id) && p.Program.Liberties >= 42 &&
            p.Cohesion >= 40).Select(p => p.Id).ToArray();
        var mandate = (economy.Treasury.DebtRatio > .9 || economy.Funding?.Stress > .4 || economy.AnnualGrowth < -.025) &&
            backing.Sum(id => a.Seats[id]) >= PoliticalBallots.Occupied(a) / 2 + 1 && state.NextElection > date.AddMonths(6);
        callEarly = !mandate && LegislativeConsent.MayDissolve(state, date, true);
        var supportPact = mandate ? new ConfidenceAgreement(backing, "Temporary reform mandate", date.AddDays(7)) : null;
        if (mandate) Record("Confidence vote", "A parliamentary majority supports a temporary government of experts.", true);
        return a with
        {
            ConfidenceLostOn = date,
            Confidence = null,
            Pending = new(date.AddDays(7), [],
            new(null, "independent-caretaker", "Independent (technocratic)"), supportPact, CauseId: events[^1].Id, Caretaker: true)
        };
    }

    private bool callEarly;
}
