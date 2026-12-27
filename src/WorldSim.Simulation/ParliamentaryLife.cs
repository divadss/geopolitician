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
        var schedule = Representation?.Renewal;
        var years = schedule?.Years ?? (country.ElectionLaw?.TermYears is > 0 and < 10 ? country.ElectionLaw.TermYears : 4);
        var portion = schedule?.Portion ?? 1;
        var old = prior?.Senate;
        var renewalDue = (replacement || schedule?.Concurrent == true) && state.Assembly is { } sitting
            ? sitting.Election > date.AddMonths(-1) && sitting.Election <= date
            : date.Month == (schedule?.Month ?? 10) && (date.Year - (schedule?.FirstYear ?? 2000)) % years == 0;
        if (old != null && old.Values.Sum() == system.UpperSeats && !renewalDue) return old;
        var total = system.UpperSeats;
        var renew = old == null ? total : Math.Max(1, total / portion);
        var weights = parties.Where(p => p.Admitted).ToDictionary(p => p.Id, p => p.Official);
        if (!replacement && schedule?.Regional == true)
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

    private AssemblyState TransferMandates(AssemblyState chamber, ref ImmutableArray<PoliticalParty> parties)
    {
        Dictionary<string, int>? changed = null;
        // A merger transfers only seats held by the absorbed party. It
        // does not trigger an extra review of unrelated parliamentary groups.
        foreach (var (former, partner) in mergers)
        {
            if (!chamber.Seats.ContainsKey(former)) continue;
            changed ??= chamber.Seats.ToDictionary(StringComparer.Ordinal);
            if (changed.Remove(former, out var transfer))
                changed[partner] = changed.GetValueOrDefault(partner) + transfer;
        }
        if (date.Month == 3)
        {
            PoliticalParty? weakest = null;
            for (var i = 0; i < parties.Length; i++)
            {
                var p = parties[i];
                if (!p.Admitted) continue;
                var seats = changed ?? chamber.Seats;
                if (seats.GetValueOrDefault(p.Id) > 2 && (weakest == null || p.Cohesion < weakest.Cohesion))
                    weakest = p;
                if (p.Organization is not { Parent: { } source, Defectors: 0 } wing || wing.Since.Year != date.Year ||
                    seats.GetValueOrDefault(source) < 3 || Draw("defect" + p.Id) > .52) continue;
                var transferred = Math.Clamp((int)(seats[source] * (.03 + .13 * Draw("defectors" + p.Id))), 1, seats[source] - 1);
                changed ??= chamber.Seats.ToDictionary(StringComparer.Ordinal);
                changed[source] -= transferred;
                changed[p.Id] = changed.GetValueOrDefault(p.Id) + transferred;
                parties = parties.SetItem(i, p with { Organization = wing with { Defectors = transferred } });
                Record("Floor crossing", $"{transferred} members joined {p.Name}.", true);
            }
            if (changed == null && weakest is { Cohesion: < 72 } from &&
                Draw("crossing") < (72 - from.Cohesion) * .013)
            {
                var to = parties.Where(p => p.Admitted && p != from && chamber.Seats.GetValueOrDefault(p.Id) > 0 &&
                    (Previous?.Trust(from.Id, p.Id) ?? 50) > 35).MinBy(p => p.Program.Distance(from.Program));
                if (to != null && to.Program.Distance(from.Program) < 28)
                {
                    changed = chamber.Seats.ToDictionary(StringComparer.Ordinal);
                    changed[from.Id]--;
                    changed[to.Id]++;
                    Record("Floor crossing", $"One member moved from {from.Name} to {to.Name}.", true);
                }
            }
        }
        return changed == null ? chamber : chamber with { Seats = changed };
    }

    private AssemblyState? Floor(ref ImmutableArray<PoliticalParty> parties)
    {
        var a = state.Assembly;
        if (a?.Premier != null || a?.Nomination != null) return a;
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
            var replacementPact = CaretakerMandate.SeekConfidence(state, a, prior, parties, date, rules,
                PoliticalBallots.IndependentSeats(country.Assembly, a));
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
        if (a is not { Provisional: false, Constituent: false, Pending: null, Caretaker: false } ||
            state.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null }) return a;
        if (Charter.FreeMandate && (date.Month == 3 || mergers.Count > 0))
            a = TransferMandates(a, ref parties);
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
                return a with { Cabinet = joint, Confidence = a.Confidence?.Without(ally.Id) };
            }
        }
        // In flexible parliamentary terms a minority cabinet may seek a
        // stronger mandate while ahead. Fixed terms still require a failed vote.
        if (LegislativeConsent.MayDissolve(state, date, false) && pact.Months >= 14 &&
            state.NextElection > date.AddMonths(5) && a.Election.AddMonths(14) < date &&
            (a.Election.Month == date.Month || date.Month == (Representation?.SecondWindow ?? (a.Election.Month + 5) % 12 + 1) ||
                pact.Disputes >= 2 && date.Month is 3 or 9))
        {
            var held = seatsHeld;
            var competing = PoliticalBallots.Occupied(a);
            // Compare like with like. Party polls exclude the nonpartisan
            // mandates that the ballot model reserves (11 of 20 on Niue).
            var contested = competing - PoliticalBallots.IndependentSeats(country.Assembly, a);
            var advantage = CabinetSurvival.PollingGain(a, members, parties, contested, held);
            // The cabinet needs a plausible seat benefit. Party support
            // outside government is a reason to wait, not a binding veto.
            var fragile = held < majority || held - majority < .08 * majority || pact.Disputes > 0;
            var risk = (fragile ? .22 : .07) + .052 * Math.Max(0, advantage - 1) +
                Math.Min(.18, .045 * pact.Disputes);
            // A fragile ministry can also risk a snap election from a tied
            // position. A comfortable majority needs a clearer gain.
            if (contested >= majority && advantage > (fragile ? -.25 : 2) &&
                Draw("seek mandate") < Math.Min(.70, risk * (a.Confidence == null ? 1 : .78)))
            {
                callEarly = true;
                return a;
            }
        }
        var stress = economy.Funding?.Stress ?? 0;
        var broken = pledges.Count(g => g.Term == pact.Term && g.Agreed && g.Status is "Missed" or "Blocked" &&
            g.Reason != "External shock");
        var sponsor = members[0];
        var caucus = members.Count > 1 ? parties.ToDictionary(p => p.Id) : null;
        double Leverage(string id)
        {
            var pivotal = seatsHeld >= majority && seatsHeld - a.Seats.GetValueOrDefault(id) < majority;
            var missed = pledges.Any(g => g.Term == pact.Term && g.Agreed && g.Sponsor == id &&
                g.Status is "Missed" or "Blocked" && g.Reason != "External shock");
            var division = caucus != null && caucus.TryGetValue(id, out var small) && caucus.TryGetValue(sponsor, out var lead)
                ? Math.Max(0, Math.Abs(lead.Program.Secularism - small.Program.Secularism) - 25) : 0;
            return (missed ? pivotal ? 26 : 15 : 0) + .31 * division;
        }
        var friction = 8 * pact.Disputes + 6 * broken + 25 * stress + 42 - state.GovernmentSupport;
        string? unrest = null;
        var largestExcess = 0d;
        if (caucus != null && caucus.TryGetValue(sponsor, out var sponsorParty))
        {
            var total = PoliticalBallots.Occupied(a);
            for (var i = 1; i < members.Count; i++)
            {
                var id = members[i];
                if (!caucus.TryGetValue(id, out var junior)) { unrest = id; break; }
                var seats = a.Seats.GetValueOrDefault(id);
                var trust = Previous?.Trust(sponsor, id) ?? 50;
                var veto = pledges.Any(g => g.Term == pact.Term && g.Sponsor == id && g.Reason == "Coalition veto");
                var pressure = friction + Leverage(id) + (veto ? 13 : 0) + 60 - trust;
                var risk = CabinetSurvival.Withdrawal(junior, sponsorParty, seats, total, trust, pressure,
                    pact.Months, state.NextElection.DayNumber - date.DayNumber, seatsHeld - seats < majority);
                var distance = risk - Draw("coalition exit" + id);
                if (distance > largestExcess) { largestExcess = distance; unrest = id; }
            }
        }
        var exit = unrest != null;
        var budget = date.Month == 12 || pact.Budget == "Provisional";
        var charter = state.Institutions!.Government?.Charter ?? country.Charter;
        var procedure = charter?.Procedure;
        var negative = procedure?.NegativeConfidence == true || charter?.Representation?.Premier != null;
        var supplyByVotesCast = negative || procedure?.Investiture is InvestitureRule.Cast
            or InvestitureRule.Convention or InvestitureRule.SecondBallot;
        var agreement = a.Confidence?.Active(date) == true ? a.Confidence : null;
        var collapse = state.GovernmentSupport < 25 && seatsHeld < majority && agreement == null;
        if (!budget && !exit && !collapse && !(date.Month is 3 or 9 && friction > 32)) return a;
        var partners = members.Where(id => !exit || id != unrest).ToArray();
        var votes = 0;
        var abstentions = 0;
        var tolerance = 0;
        foreach (var p in parties)
        {
            var seats = a.Seats.GetValueOrDefault(p.Id);
            if (seats == 0) continue;
            var loyal = partners.Contains(p.Id) || agreement?.Backs(p.Id, date) == true;
            if (!loyal && agreement is { AbstainOnly: true } && agreement.Parties.Contains(p.Id) &&
                p.Admitted && p.Id != unrest && p.Id != state.Institutions!.Government?.SuppressedParty)
            {
                tolerance += seats;
                if (!budget) continue;
            }
            var dissent = Math.Max(0, friction + 35 * Draw("whip" + p.Id) - p.Cohesion * .6);
            var defect = dissent / 160;
            if (!loyal && !budget && negative && p.Id != unrest &&
                (Previous?.Trust(sponsor, p.Id) ?? 50) >= 44 && friction < 55)
                abstentions += seats;
            if (loyal) votes += (int)Math.Round(seats * Math.Clamp(1 - defect, .4, 1));
            else if (p.Id != unrest && budget && seats > 0 && p.Admitted)
            {
                var trust = Previous?.Trust(sponsor, p.Id) ?? 50;
                if (trust > 58 && Draw("budget deal" + p.Id) < .55) votes += (int)Math.Round(seats * .25);
                else if (supplyByVotesCast && trust >= 48 && friction < 42 &&
                    Draw("abstain on supply" + p.Id) < Math.Clamp(.48 + (trust - 50) * .014 - .003 * friction, 0, .94))
                    abstentions += seats;
            }
        }
        // Independents hold real seats, especially in island parliaments.
        // Do not turn every unaffiliated legislator into a permanent no vote.
        var independents = PoliticalBallots.IndependentSeats(country.Assembly, a);
        votes += (int)Math.Round(independents * Math.Clamp(.28 + .005 * state.GovernmentSupport +
            .002 * (prior?.Trust ?? 50) - .2 * stress + .18 * (Draw("independents") - .5), 0, 1));
        var opposed = PoliticalBallots.Occupied(a) - votes - abstentions;
        var approved = !budget && (negative || tolerance > 0) ? opposed - tolerance < majority :
            budget && supplyByVotesCast ? votes > opposed : votes >= majority;
        var direct = charter?.Representation?.Premier;
        var budgetExpired = !approved && pact.Budget == "Provisional" &&
            (direct == null || date.Month == direct.BudgetMonths);
        var confidence = exit || !budget || budgetExpired;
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
            var departing = unrest;
            var label = parties.FirstOrDefault(p => p.Id == departing)?.Name ?? "Coalition partner";
            Record("Coalition exit", $"{label} left the cabinet.", true);
            a = a with { Cabinet = partners };
        }
        if (!confidence) return a;
        Record("Confidence vote", $"{votes}/{PoliticalBallots.Occupied(a)}", true);
        if (approved) return a;
        // A failed appropriation is not proof of a majority for dismissal.
        // Tolerating MPs make no budget pledge. In a separate confidence
        // motion only the cabinet and their promised abstentions are safe.
        if (budget && tolerance > 0 && direct == null &&
            PoliticalBallots.Occupied(a) - partners.Sum(id => a.Seats.GetValueOrDefault(id)) - tolerance < majority)
            return a;
        if (direct != null)
        {
            // A no-confidence majority or expiry of the supply period ends
            // both mandates. MPs cannot substitute their own premier.
            callEarly = true;
            return CaretakerMandate.Continue(a, date) with { ConfidenceLostOn = date };
        }
        var eligible = parties.Where(p => p.Admitted && a.Seats.GetValueOrDefault(p.Id) > 0 && p.Id != sponsor &&
                p.Id != state.Institutions?.Government?.SuppressedParty)
            .OrderByDescending(p => a.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length > 0 && prior != null)
        {
            var offer = PoliticalBallots.Negotiate(prior with { Parties = parties }, a, [.. eligible.Select(p => p.Id)], majority,
                procedure is { Constructive: false } rule ? rule.Investiture : InvestitureRule.Absolute, independents);
            if (offer.Supported(majority, charter, replacing: true) && date.AddDays(offer.Delay) < state.NextElection)
            {
                var leader = eligible.First(p => p.Id == offer.Cabinet[0]);
                var dateOfOffice = date.AddDays(offer.Delay);
                var support = offer.Confidence is { } deal ? deal with { EffectiveOn = dateOfOffice } : null;
                // A constructive motion only removes the cabinet when
                // the successor is elected. An ordinary defeat is immediate.
                if (procedure?.Constructive != true) a = CaretakerMandate.Continue(a, date);
                return a with
                {
                    ConfidenceLostOn = date,
                    Confidence = null,
                    Pending = new(dateOfOffice,
                    offer.Cabinet, new(leader.Leader.Name, leader.Id, leader.Name), support, events[^1].Id)
                    { Negotiated = true, Division = offer.Ballot(dateOfOffice) }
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
        return CaretakerMandate.Continue(a, date) with
        {
            ConfidenceLostOn = date,
            Confidence = null,
            Pending = CaretakerMandate.Appointment(date.AddDays(7), events[^1].Id, supportPact)
        };
    }

    private bool callEarly;
}
