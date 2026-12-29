using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private IReadOnlyDictionary<string, int>? RenewUpper(ImmutableArray<PoliticalParty> parties)
    {
        if (system.UpperSeats == 0) return null;
        var government = state.Institutions?.Government;
        var replacement = government is { NewConstitution: true };
        var schedule = Representation?.Renewal;
        var old = prior?.Senate;
        if (replacement && schedule == null)
        {
            if (state.Assembly is not { Provisional: false, Constituent: false } house ||
                house.Election < state.ElectionCycle?.LastElection) return null;
            if (old?.Values.Sum() == system.UpperSeats) return old;
            // A survey is not a substitute for missing election returns.
            return CharterBallot.RecoverSenate(state, government!, date);
        }
        if (replacement && government!.PartyTerms == 0 && state.Assembly?.Pending?.Presidential == null)
            return null;
        if (!parties.Any(p => p.Admitted)) return old?.Values.Sum() == system.UpperSeats ? old : null;
        var years = schedule?.Years ?? (country.ElectionLaw?.TermYears is > 0 and < 10 ? country.ElectionLaw.TermYears : 4);
        var portion = schedule?.Portion ?? 1;
        var renewalDue = (schedule?.Concurrent ?? replacement) && state.Assembly is { } sitting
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
        if (a?.Premier != null || a?.Nomination != null || a?.Formation != null) return a;
        if (prior != null && a != null &&
            state.Institutions?.Government?.Charter?.Articles?.Ministry is { } ministry)
            return PresidentialMinistry.Review(state, country, a, prior, parties, ministry, date, seed, events, out callEarly);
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
            if (rules?.Articles?.Formation is { } process)
                return state.ElectionCycle is { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null } &&
                    date.DayNumber + process.IntervalDays < state.NextElection.DayNumber
                    ? CabinetFormation.Begin(a, process, date, null) : a;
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
            state.ElectionCycle is not { EarlyElectionCalledOn: null } || a.ConfidenceLostOn != null) return a;

        var occupied = PoliticalBallots.Occupied(a);
        var votingSize = a.StatutoryMajority ? a.VotingSize() : occupied;
        var majority = votingSize / 2 + 1;
        var danger = state.Society?.Civic?.Risk ?? 0;
        var suppressed = state.Institutions?.Government?.SuppressedParty;
        var seatsHeld = 0;
        string? unrest = null;
        for (var i = 0; i < members.Count; i++)
        {
            var id = members[i];
            var held = a.Seats.GetValueOrDefault(id);
            if (held <= 0 || id == suppressed || CabinetSurvival.Member(parties, id) is not { Admitted: true })
            {
                if (i > 0) unrest ??= id;
                continue;
            }
            seatsHeld += held;
        }
        // The grace period deters voluntary exits. It cannot confer seats,
        // authorize a prohibited party or extend the appropriation year.
        var protectedPeriod = pact.Months < 4 || state.NextElection.DayNumber - date.DayNumber < 96;
        if (protectedPeriod && unrest == null && date.Month != (state.PublicAccounts?.Law.Start.Month ?? 12) && pact.Budget != "Provisional") return a;
        if (!protectedPeriod && unrest == null && danger > .48 && seatsHeld < majority * 1.35 && Draw("unity") < danger * .4)
        {
            var ally = CabinetSurvival.UnityPartner(a, parties, Previous, pact.Term, date, suppressed, danger);
            if (ally != null)
            {
                var joint = members.Append(ally.Id).ToArray();
                pact = pact with { Partners = joint };
                Record("National unity", $"{ally.Name} joined the government during a national crisis.", true);
                return a with { Cabinet = joint, Confidence = a.Confidence?.Without(ally.Id) };
            }
        }
        if (!protectedPeriod && unrest == null && LegislativeConsent.MayVoteOnTerm(state, date) &&
            TermVote(a, parties, members, occupied, seatsHeld) is { } motion)
        {
            Record("Vote on early elections", motion.Approved
                ? "Parliament voted to shorten its term." : "Parliament rejected early elections.", true);
            a = a with { EarlyVote = motion };
            if (motion.Approved)
            {
                callEarly = true;
                earlyMotionId = events[^1].Id;
                return a;
            }
        }
        // In flexible parliamentary terms a minority cabinet may seek a
        // stronger mandate while ahead. Fixed terms still require a failed vote.
        if (!protectedPeriod && unrest == null && a.EarlyVote?.On != date && pact.Months >= 14 && LegislativeConsent.MayDissolve(state, date, false, cabinet: true) &&
            state.NextElection > date.AddMonths(5) && a.Election.AddMonths(14) < date &&
            (a.Election.Month == date.Month || date.Month == (Representation?.SecondWindow ?? (a.Election.Month + 5) % 12 + 1) ||
                pact.Disputes >= 2 && date.Month is 3 or 9))
        {
            var held = seatsHeld;
            var competing = occupied;
            // Compare like with like. Party polls exclude the nonpartisan
            // mandates that the ballot model reserves (11 of 20 on Niue).
            var contested = competing - PoliticalBallots.IndependentSeats(country.Assembly, a);
            var advantage = CabinetSurvival.PollingGain(a, members, parties, contested, held, country.Assembly);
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
        var friction = 8 * pact.Disputes + 6 * broken + 25 * stress + 42 - state.GovernmentSupport;
        if (state.PublicAccounts is { } publicAccounts)
            friction += 20 * publicAccounts.PromiseGap + Math.Min(8, publicAccounts.MonthsLate);
        var largestExcess = 0d;
        if (!protectedPeriod && unrest == null && members.Count > 1 && CabinetSurvival.Member(parties, sponsor) is { } sponsorParty)
        {
            for (var i = 1; i < members.Count; i++)
            {
                var id = members[i];
                var months = CabinetSurvival.MembershipMonths(Previous, pact, id, date);
                if (months < 4) continue;
                var junior = CabinetSurvival.Member(parties, id)!;
                var seats = a.Seats.GetValueOrDefault(id);
                var trust = Previous?.Trust(sponsor, id) ?? 50;
                var veto = false;
                var missed = false;
                foreach (var goal in pledges)
                {
                    if (goal.Term != pact.Term || goal.Sponsor != id) continue;
                    veto |= goal.Reason == "Coalition veto";
                    missed |= goal.Agreed && goal.Status is "Missed" or "Blocked" && goal.Reason != "External shock";
                }
                var division = Math.Max(0, Math.Abs(sponsorParty.Program.Secularism - junior.Program.Secularism) - 25);
                var pivotal = seatsHeld >= majority && seatsHeld - seats < majority;
                var leverage = (missed ? pivotal ? 26 : 15 : 0) + .31 * division;
                var pressure = friction + leverage + (veto ? 13 : 0) + 60 - trust;
                var risk = CabinetSurvival.Withdrawal(junior, sponsorParty, seats, occupied, trust, pressure,
                    months, state.NextElection.DayNumber - date.DayNumber, pivotal);
                var distance = risk - Draw("coalition exit" + id);
                if (distance > largestExcess) { largestExcess = distance; unrest = id; }
            }
        }
        var exit = unrest != null;
        var budget = date.Month == (state.PublicAccounts?.Law.Start.Month ?? 12) || pact.Budget == "Provisional";
        var charter = state.Institutions!.Government?.Charter ?? country.Charter;
        var procedure = charter?.Procedure;
        var direct = charter?.Representation?.Premier;
        var negative = procedure?.NegativeConfidence == true || direct != null;
        var supplyByVotesCast = ParliamentarySupport.SupplyByVotesCast(procedure, direct != null);
        var agreement = a.Confidence?.Active(date) == true ? a.Confidence : null;
        var collapse = state.GovernmentSupport < 25 && seatsHeld < majority && agreement == null;
        if (!budget && !exit && !collapse && !(date.Month is 3 or 9 && friction > 32)) return a;
        var partners = exit ? members.Where(id => id != unrest).ToArray() : members;
        var votes = 0;
        var budgetVotes = 0;
        var abstentions = 0;
        var tolerance = 0;
        foreach (var p in parties)
        {
            var seats = a.Seats.GetValueOrDefault(p.Id);
            if (seats <= 0 || !p.Admitted || p.Id == suppressed) continue;
            var loyal = partners.Contains(p.Id) || agreement?.Backs(p.Id, date) == true;
            if (loyal)
            {
                var concession = budget && state.PublicAccounts?.Talks is { } talks && talks.Partners.Contains(p.Id)
                    ? Math.Min(9, talks.Rounds * 3) : 0;
                var dissent = Math.Max(0, friction + 35 * Draw("whip" + p.Id) - p.Cohesion * .6 - concession);
                votes += (int)Math.Round(seats * Math.Clamp(1 - dissent / 160, .4, 1));
                continue;
            }
            if (p.Id == unrest) continue;
            var trust = Previous?.Trust(sponsor, p.Id) ?? 50;
            if (agreement is { AbstainOnly: true } && agreement.Parties.Contains(p.Id) ||
                negative && trust >= 44 && friction < 55 ||
                procedure?.Investiture == InvestitureRule.NoInitialVote && trust >= 48 && friction < 42 &&
                Draw("abstain on censure" + p.Id) < Math.Clamp(.65 + .016 * (trust - 50) - .006 * friction, 0, .95))
                tolerance += seats;
            if (!budget) continue;
            if (trust > 58 && Draw("budget deal" + p.Id) < .55) budgetVotes += (int)Math.Round(seats * .25);
            else if (supplyByVotesCast && trust >= 48 && friction < 42 &&
                Draw("abstain on supply" + p.Id) < Math.Clamp(.48 + (trust - 50) * .014 - .003 * friction, 0, .94))
                abstentions += seats;
        }
        // Independents hold real seats, especially in island parliaments.
        // Do not turn every unaffiliated legislator into a permanent no vote.
        var independents = PoliticalBallots.IndependentSeats(country.Assembly, a);
        votes += (int)Math.Round(independents * Math.Clamp(.28 + .005 * state.GovernmentSupport +
            .002 * (prior?.Trust ?? 50) - .2 * stress + .18 * (Draw("independents") - .5), 0, 1));
        var support = new ParliamentarySupport(occupied, votes, tolerance, budgetVotes, abstentions, votingSize - occupied);
        var funded = support.Funds(supplyByVotesCast);
        var budgetExpired = !funded && pact.Budget == "Provisional" &&
            (direct == null || date.Month == direct.BudgetMonths);
        var confidence = exit || !budget || budgetExpired;
        var censure = direct == null && support.NeedsCensure(procedure) ||
            direct != null && !budget;
        var survives = censure ? support.Survives(procedure) : budget ? funded : votes >= majority;
        var approved = (!budget || funded) && (!confidence || survives);
        pact = pact with
        {
            Budget = budget ? funded ? "In force" : "Provisional" : pact.Budget,
            Supply = budget ? new(date, support.FundingVotes,
                (supplyByVotesCast ? occupied - abstentions : votingSize) / 2 + 1, occupied, funded) : pact.Supply,
            Disputes = Math.Clamp(pact.Disputes + (approved ? -1 : 1), 0, 9),
            ConfidenceVotes = confidence ? budget && !censure ? support.FundingVotes : votes : pact.ConfidenceVotes,
            Partners = partners
        };
        if (budget) Record("Budget", $"{pact.Budget} · {support.FundingVotes}/{occupied}");
        if (exit)
        {
            var departing = unrest;
            var label = parties.FirstOrDefault(p => p.Id == departing)?.Name ?? "Coalition partner";
            Record("Coalition exit", $"{label} left the cabinet.", true);
            a = a with { Cabinet = partners };
        }
        if (!confidence) return a;
        if (censure)
            Record(survives ? "No-confidence motion rejected" : "No-confidence motion carried",
                $"{support.CensureVotes}/{occupied}", true);
        else Record("Confidence vote", $"{pact.ConfidenceVotes}/{occupied}", true);
        if (survives) return a;
        if (direct != null)
        {
            // A no-confidence majority or expiry of the supply period ends
            // both mandates. MPs cannot substitute their own premier.
            // The expiry of supply does not postpone an imminent regular poll.
            callEarly = LegislativeConsent.ElectionDate(date, charter) < state.NextElection;
            return CaretakerMandate.Continue(a, date) with { ConfidenceLostOn = date };
        }
        if (charter?.Articles?.Formation is { Ranked: true } ranked && !charter.Procedure.Constructive)
            return CabinetFormation.Begin(a with { ConfidenceLostOn = date }, ranked, date, events[^1].Id);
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
                var negotiatedSupport = offer.Confidence is { } deal ? deal with { EffectiveOn = dateOfOffice } : null;
                // A constructive motion only removes the cabinet when
                // the successor is elected. An ordinary defeat is immediate.
                if (procedure?.Constructive != true) a = CaretakerMandate.Continue(a, date);
                return a with
                {
                    ConfidenceLostOn = date,
                    Confidence = null,
                    Pending = new(dateOfOffice,
                    offer.Cabinet, new(leader.Leader.Name, leader.Id, leader.Name), negotiatedSupport, events[^1].Id)
                    { Negotiated = true, Division = offer.Ballot(dateOfOffice) }
                };
            }
        }
        if (charter?.Procedure.Constructive == true)
        {
            Record("Confidence vote", "No majority elected a successor. The cabinet remains in office.", true);
            return a;
        }
        var backing = parties.Where(p => p.Admitted && p.Id != suppressed && a.Seats.GetValueOrDefault(p.Id) > 0 && p.Program.Liberties >= 42 &&
            p.Cohesion >= 40).Select(p => p.Id).ToArray();
        var mandate = (economy.Treasury.DebtRatio > .9 || economy.Funding?.Stress > .4 || economy.AnnualGrowth < -.025) &&
            backing.Sum(id => a.Seats[id]) >= majority && state.NextElection > date.AddMonths(6);
        if (!mandate && charter?.Articles?.Formation is { } procedureAfterLoss)
            return CabinetFormation.Begin(a with { ConfidenceLostOn = date }, procedureAfterLoss, date, events[^1].Id);
        callEarly = !mandate && LegislativeConsent.MayDissolve(state, date, true);
        if (state.NextElection <= date.AddDays(7))
            return CaretakerMandate.Continue(a, date) with { ConfidenceLostOn = date, Confidence = null };
        var supportPact = mandate ? new ConfidenceAgreement(backing, "Temporary reform mandate", date.AddDays(7)) : null;
        if (mandate) Record("Confidence vote", "A parliamentary majority supports a temporary government of experts.", true);
        return CaretakerMandate.Continue(a, date) with
        {
            ConfidenceLostOn = date,
            Confidence = null,
            Pending = CaretakerMandate.Appointment(date.AddDays(7), events[^1].Id, supportPact)
        };
    }

    private string? earlyMotionId;
    private bool callEarly;
}
