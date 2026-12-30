using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    // Parliamentary passage precedes Guardian Council review. An unresolved
    // dispute may be referred by the supreme authority for mediation (Art. 112).
    internal static string ConstitutionalReview(Bill bill, PowerBalance power, int yes, int total,
        double review, double mediation)
    {
        var reform = bill.Title == "Electoral safeguards" && bill.Direction > 0;
        var resistance = (reform ? .55 : .13) + .002 * (power.Loyalty - power.ReformPressure);
        if (review >= Math.Clamp(resistance, .02, .88)) return "Cleared";
        var consensus = yes / (double)Math.Max(1, total);
        var referral = Math.Clamp((consensus - .5) * .9 + .002 * power.Legitimacy, 0, .7);
        return mediation < referral ? "Mediated" : "Returned";
    }

    private ImmutableArray<Minister> ReplaceMinister(ImmutableArray<Minister> ministry, PowerBalance power)
    {
        if (ministry.IsDefaultOrEmpty) return ministry;
        var index = 0;
        for (var i = 1; i < ministry.Length; i++)
            if (ministry[i].Integrity + ministry[i].Skill < ministry[index].Integrity + ministry[index].Skill)
                index = i;
        var outgoing = ministry[index];
        return ministry.SetItem(index, outgoing with
        {
            Name = "",
            Skill = Score(.7 * Experience(outgoing.Office + " replacement") + .3 * power.Legitimacy),
            Integrity = Score(86 - .45 * power.Patronage + 20 * (Draw("replacement integrity") - .5))
        });
    }

    private ImmutableArray<Minister> Ministers(ImmutableArray<PoliticalParty> parties, PowerBalance power, AssemblyState? update = null)
    {
        var ministers = Portfolio.Expand(Appoint(parties, power, update), state, country);
        var law = state.Institutions?.Government?.Charter ?? country.Charter;
        var assembly = update ?? state.Assembly;
        return law?.Sharing is { } rules && state.Institutions?.Government?.Suspended != true && assembly?.Caretaker != true
            ? PowerSharing.Distribute(rules, ministers, assembly, parties) : ministers;
    }

    internal static Minister IndependentMinister(string office, double experience, double capacity, double patronage, double draw) =>
        new(office, "Independent", "", Score(.7 * experience + .3 * capacity), Score(86 - .45 * patronage + 20 * (draw - .5)));

    private ImmutableArray<Minister> Appoint(ImmutableArray<PoliticalParty> parties, PowerBalance power, AssemblyState? update)
    {
        var chamber = update ?? state.Assembly;
        var independent = state.Institutions?.Government?.Suspended == true || chamber?.IndependentCaretaker == true;
        if (!independent && Charter.Council) return SwissInstitutions.Council(chamber, parties);
        // A signed cabinet is already staffed, even when the previous monthly
        // party report still describes its predecessor. Actual departures,
        // new elections or a new ministry continue through the usual process.
        if (NegotiatedCabinet && !independent && update == null && prior is { Ministers.Length: > 0 } &&
            prior.Term == state.GovernmentTerm) return prior.Ministers;
        if (!independent && update == null && prior != null && chamber?.OutgoingSince != null &&
            prior.Term == state.GovernmentTerm && prior.Ministers.Length >= 5)
            return prior.Ministers;
        bool SameMembership(PoliticalLife previous)
        {
            if (independent) return previous.Ministers.All(m => m.Party == "Independent");
            if (presidential != null) return previous.PresidentialPact is { } old &&
                old.President == presidential.President && old.Partners.SequenceEqual(presidential.Partners);
            if (previous.PresidentialPact != null || previous.PartiesDetail?.Pact.Partners is not { } roster) return false;
            if (chamber?.Cabinet is { Count: > 0 } coalition)
                return ReferenceEquals(roster, coalition) || roster.SequenceEqual(coalition);
            if (Incumbent != null && parties.Any(p => p.Id == Incumbent))
                return roster is [var leader] && leader == Incumbent && previous.Ministers[0].Party != "Independent";
            return roster.Count == 0 && previous.Ministers.All(m => m.Party == "Independent");
        }
        if (update == null && prior is { Ministers.Length: >= 5 } && SameMembership(prior) &&
            prior.Term == state.GovernmentTerm && power.Leader.Name == prior.Power.Leader.Name &&
            (state.Assembly?.Caretaker == true) == (prior.Agreement is "Caretaker" or "Technocratic cabinet") && power.CrisisMonths != 3)
            return prior.Ministers;
        PoliticalParty[] members = independent ? [] : parties.Where(p => presidential != null
            ? presidential.Partners.Contains(p.Id) : chamber?.Cabinet?.Contains(p.Id) == true)
            .OrderByDescending(p => chamber?.Seats.GetValueOrDefault(p.Id) ?? 0).ToArray();
        if (members.Length == 0 && !independent && Incumbent != null &&
            parties.FirstOrDefault(p => p.Id == Incumbent) is { } holder) members = [holder];
        string[] offices = ["Finance", "Social affairs", "Administration", "Education", "Foreign affairs"];
        if (members.Length == 0)
        {
            var capacity = state.Society?.Administration ?? power.Legitimacy;
            return [.. offices.Select(office => IndependentMinister(office, Experience(office + " independent"),
                capacity, power.Patronage, Draw(office)))];
        }
        var assigned = new Dictionary<string, int>();
        return [.. offices.Select(office =>
        {
            var party = members.MaxBy(p =>
            {
                var interest = office switch
                {
                    "Finance" => p.Program.Market, "Social affairs" => p.Program.Welfare,
                    "Administration" => p.Program.Devolution, "Education" => p.Program.Progress,
                    _ => p.Program.Integration
                };
                var seats = chamber?.Seats.GetValueOrDefault(p.Id) ?? 0;
                return Math.Sqrt(1 + seats) * (.65 + interest / 100) / (1 + assigned.GetValueOrDefault(p.Id));
            })!;
            assigned[party.Id] = assigned.GetValueOrDefault(party.Id) + 1;
            return new Minister(office, party.Name, "",
                Score(Experience(office + party.Id) * .7 + party.Cohesion * .3), Score(86 - .45 * power.Patronage + 20 * (Draw(office) - .5)));
        })];
    }

    private (ImmutableArray<Bill> Bills, double Services, double Transfers, double Payroll, InstitutionState Institutions)
        Legislate(ImmutableArray<PoliticalParty> parties, ImmutableArray<Minister> cabinet,
        IReadOnlyDictionary<string, int>? senate, PowerBalance power, string issue, double trust,
        FederalCongress? congress, ImmutableArray<Constituency> regions)
    {
        var bills = (prior?.Bills ?? []).ToList();
        var assembly = state.Assembly;
        var institutions = state.Institutions!;
        var services = prior?.Services ?? 0;
        var transfers = prior?.Transfers ?? 0;
        var payroll = prior?.Payroll ?? 0;
        var lead = assembly?.IndependentCaretaker == true || Incumbent == null ? null : parties.FirstOrDefault(p => p.Id == Incumbent);
        var order = institutions.Government;
        var charter = order?.Charter ?? country.Charter;
        var civic = CivicCalendar.Rules(charter, Charter.Referenda,
            Charter.Referenda && charter?.Civic == null ? regions.Sum(r => r.Eligible) : 0);
        if (assembly?.IndependentCaretaker != true && order?.Suspended != true &&
            state.ExecutiveCycle?.Officeholder.PartyId is { } ticket && charter?.Sharing?.Alliances != null)
        {
            var ally = PowerSharing.Alliance(charter, ticket);
            lead = parties.FirstOrDefault(p => p.Id == ally) ?? lead;
        }
        PoliticalParty[] partner = assembly?.IndependentCaretaker == true || order?.Suspended == true ? [] :
            parties.Where(p => Charter.Council && cabinet.Any(m => m.Party == p.Name) ||
                (presidential == null ? assembly?.Cabinet?.Contains(p.Id) == true : presidential.Partners.Contains(p.Id))).ToArray();
        var welfare = partner.Length == 0 ? lead?.Program.Welfare ?? 50 : partner.Average(p => p.Program.Welfare);
        // A temporary vacancy is not the permanent council of a system without
        // a legislature. Already enacted measures can continue to take effect.
        var mandate = order?.Suspended != true && order is not { NewConstitution: true, PartyTerms: 0 } &&
            (assembly?.Caretaker != true || CaretakerMandate.Supported(assembly, date)) && (country.Assembly == null || assembly != null) && assembly?.Provisional != true &&
            state.ElectionCycle is not ({ SuspendedOn: not null } or { ReviewOn: not null } or { RerunOrderedOn: not null });
        var council = assembly is null || !assembly.Seats.Keys.Any(id => parties.Any(p => p.Id == id));
        var authority = prior?.Regions.Average(r => r.Authority) ?? 70;
        var competition = axes.Competition;
        var liberties = axes.CivilLiberties;
        var checks = axes.ExecutiveChecks;
        for (int i = 0; i < bills.Count; i++)
        {
            var bill = bills[i];
            if (bill.Status == "Public consultation" && bill.PublicVote != null)
            {
                bills[i] = Consult(bill, parties, regions, civic);
                continue;
            }
            if (bill.Status == "Proposed")
            {
                if (!mandate || !CaretakerMandate.CanVote(assembly, date, bill.Title) ||
                    EmergencyProtocol.AwaitBriefing(order, bill, date)) continue;
                var division = new Dictionary<string, int>();
                int yes = 0, upperYes = 0;
                foreach (var p in parties)
                {
                    var interest = Position(p.Program, bill.Title);
                    if (bill.Direction < 0) interest = 100 - interest;
                    var ally = p == lead || partner.Contains(p);
                    var discipline = ally ? p.Cohesion * .38 : assembly?.Confidence?.Backs(p.Id, date) == true ? 14 : -9;
                    if (presidential != null && ally && p != lead) discipline *= 1 - .006 * presidential.Pressure;
                    var score = interest + discipline + (trust - 50) * .23 + (Draw("vote" + p.Id) - .5) * 24;
                    if (power.Interests is { } interests) score += InterestPolitics.Influence(interests, p, bill);
                    if (bill.Sponsor == p.Id) score += 36;
                    if (bill.Amendment == p.Id) score += 17;
                    var dissent = PoliticalBallots.Dissent(p.Cohesion, score - 53);
                    var fraction = score >= 53 ? 1 - dissent : dissent;
                    var seats = assembly?.Seats.GetValueOrDefault(p.Id) ?? 0;
                    if (seats > 0) yes += division[p.Id] = (int)Math.Round(fraction * seats);
                    upperYes += (int)Math.Round(fraction * (senate?.GetValueOrDefault(p.Id) ?? 0));
                }
                var total = council ? 100 : assembly!.VotingSize();
                if (!council && system.Act?.ReservedParty is { } minority && assembly!.Seats.TryGetValue(minority, out var reserved))
                {
                    yes -= division.GetValueOrDefault(minority);
                    yes += division[minority] = MembersSupporting("minority/" + bill.Title, reserved, power.Approval);
                }
                if (council) yes = (int)Math.Round(power.Loyalty);
                int? upper = senate == null || council ? null : upperYes;
                if (congress != null && !council)
                    upper = FederalPolitics.SenateVotes(congress, regions, parties, bill,
                        p => bill.Direction < 0 ? 100 - Position(p.Program, bill.Title) : Position(p.Program, bill.Title), seed);
                double? referendum = bill.Title == "Electoral safeguards" && axes.DirectParticipation > 45 && civic?.MandatoryCharter != true ?
                    Score(.6 * power.ReformPressure + .4 * power.Approval + 10 * (Draw("referendum") - .5)) : null;
                var veto = bill.Title == "Executive powers" && prior?.Direction is { Veto: true } coalition &&
                    coalition.Term == state.GovernmentTerm && coalition.Party == Incumbent;
                var passed = !veto && yes > total / 2 && (upper == null || upper > system.UpperSeats / 2) &&
                    (referendum == null || referendum > 50);
                var vote = ChamberVote(bill, power, assembly, division, yes, total, passed);
                if (Representation?.MemberVotes == true)
                    vote.Passed &= !veto && (upper == null || upper > system.UpperSeats / 2) && referendum is null or > 50;
                if (vote.Passed && charter?.Sharing is { } rules)
                {
                    if (assembly != null && PowerSharing.ObjectingGroup(rules, assembly, bill, division) is { } group)
                    {
                        vote.Passed = false;
                        bill = bill with { CommunityReview = group, Review = "Vital interest veto" };
                        Record(bill.Title, "Vital interest veto", true);
                    }
                    else if (bill.CommunityReview == null && PowerSharing.ConsultChiefs(rules, bill.Title))
                    {
                        var dissent = 100 - authority + Math.Max(0, 55 - trust);
                        var adjust = 100 * Draw("traditional council/" + bill.Title) < dissent;
                        bill = bill with
                        {
                            CommunityReview = adjust ? "Amendment recommended" : "Consulted",
                            Direction = adjust ? bill.Direction * .85 : bill.Direction
                        };
                        if (rules.Chiefs == ChiefsRole.Referral)
                        {
                            bills[i] = bill with { Yes = vote.Yes, Total = vote.Total, UpperYes = upper };
                            Record(bill.Title, "Bills referred to traditional council", true);
                            continue;
                        }
                    }
                }
                if (vote.Passed && congress != null && upper is { } upperVotes &&
                    parties.FirstOrDefault(p => p.Id == state.ExecutiveCycle?.Officeholder.PartyId) is { } presidentParty)
                {
                    var alignment = Position(presidentParty.Program, bill.Title);
                    var opposed = bill.Sponsor != presidentParty.Id && (bill.Direction < 0 ? 100 - alignment : alignment) < 40;
                    var assent = FederalPolitics.Assent(yes, total, upperVotes, congress.Senators.Count, opposed);
                    vote.Passed = assent != "Vetoed";
                    vote.Assent = !opposed;
                    bill = bill with { Review = assent };
                }
                else if (vote.Passed && charter != null && (!council || assembly != null && charter.SovereignExecutive) &&
                    charter.Procedure.Assent != AssentRule.Formal)
                {
                    var reconsidered = bill.Review == "Returned for reconsideration";
                    var head = charter.Executive == ExecutiveModel.Presidential
                        ? Incumbent : InstitutionalReview.President(state, order);
                    var review = charter.Procedure.Assent;
                    var agenda = parties.FirstOrDefault(p => p.Id == head)?.Program;
                    var weakensChecks = bill.Title == "Executive powers" && bill.Direction > 0;
                    var legalChallenge = weakensChecks && axes.ExecutiveChecks > 55 &&
                        Draw("constitutional court/" + bill.Title) < axes.ExecutiveChecks / 125;
                    var royalAssent = review == AssentRule.Absolute && charter.Crown != null && charter.SovereignExecutive;
                    var court = .6 * power.Loyalty + .4 * power.Legitimacy;
                    var against = reconsidered || (review == AssentRule.Judicial ? legalChallenge :
                        royalAssent ? Draw($"division/{bill.Title}/{bill.Proposed:yyyy-MM-dd}/assent") * 100 >=
                            Score(46 + .8 * court - (bill.Title == "Electoral safeguards" ? 22 : 0)) :
                        agenda != null ? bill.Sponsor != head &&
                            (bill.Direction < 0 ? 100 - Position(agenda, bill.Title) : Position(agenda, bill.Title)) < 36 :
                        review == AssentRule.Absolute && bill.Title == "Electoral safeguards" && bill.Direction > 0 &&
                            power.ReformPressure < 50);
                    var decision = LegislativeConsent.Assent(review, against, vote.Yes, vote.Total, upper,
                        system.UpperSeats, reconsidered);
                    if (decision == "Returned for reconsideration")
                    {
                        bills[i] = bill with { Review = decision, Assent = false, Yes = vote.Yes, Total = vote.Total, UpperYes = upper };
                        Record(bill.Title, decision, true);
                        continue;
                    }
                    vote.Assent = !against;
                    vote.Passed = decision is "Assented" or "Veto overridden";
                    if (against)
                    {
                        bill = bill with { Review = decision };
                        Record(bill.Title, decision, true);
                    }
                }
                if (vote.Passed && charter?.Procedure.GuardianReview == true)
                {
                    var review = ConstitutionalReview(bill, power, yes, total, Draw("review/" + bill.Title),
                        Draw("mediation/" + bill.Title));
                    vote.Passed = review != "Returned";
                    bill = bill with { Review = review };
                }
                (yes, total, passed) = (vote.Yes, vote.Total, vote.Passed);
                passed &= !veto && referendum is null or > 50;
                if (veto) bill = bill with { Review = "Coalition veto" };
                bills[i] = bill with
                {
                    Assent = vote.Assent,
                    DelegationsYes = vote.Delegations,
                    Division = division,
                    Yes = yes,
                    Total = total,
                    Decided = date,
                    UpperYes = upper,
                    Referendum = referendum,
                    Status = passed ? "Adopted" : "Rejected"
                };
                var neutrality = charter?.Neutrality ?? NeutralityRule.None;
                if (bill.Title == "Collective defence mandate" && neutrality != NeutralityRule.None)
                {
                    passed &= state.GovernmentSupport >= 55 &&
                        (neutrality != NeutralityRule.Qualified || 3 * yes >= 2 * total);
                    bills[i] = bills[i] with { Status = passed ? "Adopted" : "Rejected" };
                }
                if (passed && CivicCalendar.Call(civic, neutrality, bill.Title, date) is { } ballot)
                {
                    bills[i] = bills[i] with
                    {
                        Status = "Public consultation",
                        Decided = null,
                        PublicVote = ballot
                    };
                }
                if (bill.Sponsor != null && pact.Partners.Contains(bill.Sponsor))
                    pact = pact with { Disputes = Math.Max(0, pact.Disputes + (passed ? -1 : 1)) };
                Record(bill.Title, $"{bills[i].Status} · {yes}/{total} " + (council ? "council support" : "seats"));
            }
            else if (bill.Status == "Adopted")
            {
                var reform = bill.Title is "Electoral safeguards" or "Executive powers";
                if (reform && (institutions.Transition != null || order?.Suspended == true)) continue;
                var minister = cabinet[bill.Title switch { "Social insurance" or "Healthcare" or "Housing" => 1, "Public investment" or "Education" => 3, "Tax reform" or "Payroll relief" => 0, "Cooperation" or "Trade" => 4, _ => 2 }];
                var pace = order?.Influence is { } balance ? .72 + .46 * balance.Capacity : 1;
                if (order?.Legislature?.Appropriations == "Shutdown") pace *= .5;
                if (order?.Emergency?.Applies(date) == true && bill.Title is "Healthcare" or "Social insurance" or "Public investment")
                    pace *= 1.25 - .15 * (order.Influence?.Distortion ?? 0);
                var step = Math.Min(1 - bill.Implementation, pace * (prior?.Direction is { } honeymoon && honeymoon.Term == state.GovernmentTerm &&
                    honeymoon.Party == Incumbent && honeymoon.Distance > 0 && honeymoon.FirstHundred(date) ? 1 + .45 * honeymoon.Power : 1) * (.04 + minister.Skill / 650) * (.6 + (state.Society?.Administration ?? 60) / 150) * (.5 + authority / 200)
                    * (.6 + minister.Integrity / 250) * (1 - .5 * (economy.Funding?.Stress ?? 0)));
                Implement(bill, step);
                switch (bill.Title)
                {
                    case "Social insurance": transfers += .012 * step * bill.Direction; payroll += .009 * step * bill.Direction; break;
                    case "Education" or "Healthcare" or "Housing" or "Transport" or "Clean energy":
                        services += .004 * step * bill.Direction;
                        break;
                    case "Public investment": services += .008 * step; payroll += .007 * step; break;
                    case "Payroll relief": payroll -= .012 * step; services -= .005 * step; break;
                    case "Executive powers" or "Electoral safeguards":
                        var delta = step * bill.Direction * (bill.Title == "Executive powers" ? -2.8 : 2.4);
                        if (bill.Title == "Electoral safeguards" && institutions.Government is { } current)
                        {
                            var updated = ElectoralSafeguards.Implement(current, bill, step);
                            if (updated != current) institutions = institutions with { Government = updated };
                        }
                        competition = Score(competition + delta);
                        liberties = Score(liberties + delta * .75);
                        checks = Score(checks + delta * .8);
                        break;
                }
                var done = bill.Implementation + step;
                bills[i] = bill with { Implementation = done, Status = done >= 1 ? "In force" : "Adopted" };
            }
        }
        if (competition != axes.Competition || liberties != axes.CivilLiberties || checks != axes.ExecutiveChecks)
        {
            var changed = axes with { Competition = competition, CivilLiberties = liberties, ExecutiveChecks = checks };
            if (prior?.Bills.Any(b => b.Status == "Adopted" && b.Implementation == 0 &&
                b.Title is "Electoral safeguards" or "Executive powers") == true)
            {
                Record("Constitutional reform", "Implementation of new political rules has begun.", true);
                institutions = institutions with { LastChangeId = events[^1].Id, Since = date };
            }
            var legal = institutions.Laws.Axes;
            var shift = competition - axes.Competition;
            var rules = legal with
            {
                Competition = Score(legal.Competition + shift),
                CivilLiberties = Score(legal.CivilLiberties + liberties - axes.CivilLiberties),
                ExecutiveChecks = Score(legal.ExecutiveChecks + checks - axes.ExecutiveChecks)
            };
            institutions = institutions with
            {
                Practice = institutions.Practice with { Axes = changed },
                Laws = institutions.Laws with { Axes = rules }
            };
        }
        if (Attacked && mandate && assembly?.Caretaker != true && prior?.DefenseMandate != true && state.GovernmentSupport >= 55 &&
            !bills.Any(b => b.Title == "Collective defence mandate" && b.Proposed.Year >= date.Year - 2))
            bills.Add(new("Collective defence mandate", date, null, 0, 0, "Proposed", 0));
        if (civic != null && mandate && date.Month == 6 &&
            (civic.Initiative != null || civic.RepealOnly) &&
            !bills.Any(b => b.Status == "Public consultation" &&
                b.PublicVote?.Kind is "Popular initiative" or "Abrogative referendum"))
        {
            var sponsor = parties.Where(p => p.Admitted && !partner.Contains(p)).MaxBy(p => p.Support);
            var priorLaw = civic.RepealOnly && sponsor != null ? bills.LastOrDefault(b => b.Status == "In force" &&
                CivicCalendar.MayRepeal(b.Title) && b.PublicVote?.Kind != "Abrogative referendum" &&
                (Position(sponsor.Program, b.Title) - 50) * b.Direction < 0 &&
                !bills.Any(x => x.Title == b.Title && x.Proposed > b.Proposed)) : null;
            var title = priorLaw?.Title ?? (Draw("initiative") < .5 ? "Clean energy" : "Housing");
            if (sponsor != null && (priorLaw != null || !civic.RepealOnly) &&
                !bills.Any(b => b.Title == title && b.Status is "Proposed" or "Adopted" or "Public consultation"))
                bills.Add(new(title, date, null, 0, 0, "Public consultation", 0, Sponsor: sponsor.Id,
                    Direction: priorLaw != null ? -priorLaw.Direction : Position(sponsor.Program, title) >= 50 ? 1 : -1)
                {
                    PublicVote = new(civic.RepealOnly ? "Abrogative referendum" : "Popular initiative",
                        civic.RepealOnly ? date.AddDays(civic.PetitionDays) : date.AddMonths(civic.InitiativeMonths))
                    {
                        Required = civic.RepealOnly ? civic.Petition : civic.Initiative,
                        DoubleMajority = civic.DoubleMajority,
                        Quorum = civic.Quorum
                    }
                });
        }
        if (mandate && assembly is { Caretaker: true, Pending: null } && date.Month is 2 or 5 or 8 or 11 &&
            !bills.Any(b => b.Status is "Proposed" or "Adopted" && CaretakerMandate.CanVote(assembly, date, b.Title)))
        {
            // Only a supported cabinet of experts can propose a stabilisation
            // measure. The sponsoring bloc still has to win the division.
            var bloc = parties.Where(p => assembly.Confidence!.Parties.Contains(p.Id) && p.Admitted)
                .MaxBy(p => assembly.Seats.GetValueOrDefault(p.Id));
            if (bloc != null)
            {
                var debt = economy.Treasury.DebtRatio > .9 || economy.Funding?.Stress > .4;
                var bill = debt ? "Tax reform" : "Public investment";
                bills.Add(new(bill, date, null, 0, 0, "Proposed", 0, Sponsor: bloc.Id, Direction: 1));
            }
        }
        if (mandate && date.Month is 2 or 5 or 8 or 11 && assembly?.Caretaker != true && assembly?.Pending == null &&
            bills.Count(b => b.Status is "Proposed" or "Adopted") < 3)
        {
            var roll = Draw("agenda");
            var emergency = power.CrisisMonths > 1 || power.Leader.Ambition > 65 && axes.ExecutiveChecks < 55;
            var reformWindow = prior != null && institutions.Transition == null && (date.DayNumber - institutions.Since.DayNumber) >= 365;
            var dominant = lead != null && assembly != null &&
                assembly.Seats.GetValueOrDefault(lead.Id) > .67 * PoliticalBallots.Occupied(assembly);
            var pressure = lead?.Organization?.Wings is { Count: > 0 } factions ? factions[0].Share : 33;
            var proposal = reformWindow && pressure > 42 && power.ReformPressure > 40 && power.Competition < 46 && roll < .45 ? "Electoral safeguards" :
                reformWindow && (dominant || prior?.Direction?.Pressure > .35) && lead?.Program.Liberties < 42 && roll < .4 ? "Executive powers" :
                reformWindow && emergency && roll < .33 ? "Executive powers" :
                reformWindow && roll < .16 && axes.Competition < 90 &&
                    (power.ReformPressure > 48 || lead?.Program.Liberties > 59) ? "Electoral safeguards" :
                issue == "Public debt" || power.Lobby == "Business groups" && roll > .61 ? "Payroll relief" :
                welfare > 50 || power.Lobby == "Trade unions" ? "Social insurance" : "Public investment";
            var next = Proposal(parties, lead, proposal, date.Month == 5 && power.Competition > 35);
            if (!bills.Any(b => b.Title == next.Title && b.Status is "Proposed" or "Adopted" or "Public consultation")) bills.Add(next);
        }
        if (institutionalShift != 0 && institutions.Transition == null)
        {
            var law = institutions.Laws.Axes;
            var practice = institutions.Practice.Axes;
            institutions = institutions with
            {
                Laws = institutions.Laws with { Axes = law with { Decentralization = Score(law.Decentralization + institutionalShift) } },
                Practice = institutions.Practice with { Axes = practice with { Decentralization = Score(practice.Decentralization + institutionalShift) } }
            };
        }
        while (bills.Count > 10)
        {
            var archive = bills.FindIndex(b => b.Status is "Rejected" or "In force");
            if (archive < 0) break;
            bills.RemoveAt(archive);
        }
        return ([.. bills], Math.Clamp(services, -.03, .03), Math.Min(transfers, .035), Math.Clamp(payroll, -.04, .04), institutions);
    }
}
