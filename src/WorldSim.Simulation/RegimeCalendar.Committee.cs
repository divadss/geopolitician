using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void Committee()
        {
            if (g.Committee == null && g.Charter?.Executive != ExecutiveModel.Party &&
                g.Level != RegimeState.Closed) return;
            var life = result.Politics!;
            var balance = life.Power;
            var office = g.Committee;
            var governing = office?.Party ?? InstitutionalReview.Cabinet(result, g);
            var party = PoliticalMonth.StrongestOrganization(life.Parties, result.Assembly, governing, current: true);
            if (g.Level == RegimeState.Closed && !replaced && !decision && g.Cooldown == 0 &&
                ExecutiveCommittee.CanMonopolize(g, Axes, party, balance, Draw("party monopoly")))
            {
                Monopoly(party!);
                office = null;
                life = result.Politics!;
            }

            if (!ExecutiveCommittee.Governs(g.Charter, g, Axes) || party == null)
            {
                if (office != null) g = g with { Committee = null };
                return;
            }
            var partyRule = g.Charter!.Executive == ExecutiveModel.Party;
            var rules = g.Charter.Leadership ?? (partyRule ? ExecutiveCommittee.Collective : ExecutiveCommittee.Personal);
            var since = result.NationalOffice?.InOfficeSince ?? g.Since;
            var committee = office ?? ExecutiveCommittee.Opening(rules, party.Id, since, date, balance, party.ReformWing);
            var leader = balance.Leader;
            if (office == null && !g.NewConstitution && rules.OpeningAge is { } initialAge)
                leader = leader with { Age = initialAge };
            var information = ExecutiveCommittee.Monitoring(input.Intelligence, g.SecurityLoyalty, Axes.CivilLiberties);
            var style = .35 * balance.MediaControl + .28 * balance.Patronage + .22 * (100 - Axes.ExecutiveChecks) +
                .15 * leader.Ambition + (partyRule ? -18 : 8) + (committee.Basis == LeadershipBasis.Family ? 15 : 0);
            var tenure = Math.Max(0, date.DayNumber - committee.LeadershipSince.DayNumber) / 365.25;
            var patronage = .45 * committee.Concentration + .20 * balance.Patronage +
                .15 * g.SecurityLoyalty + Math.Min(20, tenure);
            var dynasty = committee.Basis == LeadershipBasis.Family;
            var family = dynasty ? patronage : committee.Concentration >= 68 && tenure >= 8
                ? Math.Max(0, patronage - 10) : 14;
            committee = committee with
            {
                Party = party.Id,
                AverageAge = committee.AverageAge + (office == null ? 0 : 1d / 12),
                Concentration = Move(committee.Concentration, style, .018),
                Surveillance = information,
                FamilySupport = Move(committee.FamilySupport, family, .023)
            };

            var emergency = leader.Health <= 10 || leader.Age >= 100 ||
                Draw("leadership incapacity") < .00004 * Math.Pow(1.09, Math.Max(0, leader.Age - 39));
            var congress = committee.NextCongress <= date;
            var vacated = committee.Vacancy > 0;
            var removed = false;
            var mustRetire = leader.Health < 23 || !rules.Lifetime && leader.Age >= rules.Retirement &&
                (congress || !partyRule || leader.Age >= rules.Retirement + 5);
            CommitteeDivision Vote(LeadershipMotion motion, double threshold)
            {
                var vote = ExecutiveCommittee.Vote(committee, motion, date, threshold, Draw);
                committee = committee with { Decision = vote };
                return vote;
            }

            // A personal ruler can repeatedly put off a congress. The
            // pressure to meet grows with each missed year and a contested
            // succession prevents indefinite postponement.
            if (congress && !vacated && !emergency && !mustRetire &&
                committee.Basis != LeadershipBasis.Collective && committee.Concentration > 60)
            {
                var late = Math.Max(0, date.Year - committee.Congress.Year - rules.CongressYears);
                if (Draw("postpone congress") < Math.Clamp(.008 * committee.Concentration -
                    .003 * balance.ReformPressure - .015 * late, 0, .85))
                {
                    committee = committee with { NextCongress = date.AddYears(1) };
                    congress = false;
                    Record("Leadership congress postponed", "leadership_council");
                }
            }

            if (congress && !vacated)
            {
                var appeal = .40 * party.ReformWing + .34 * balance.ReformPressure +
                    .26 * (100 - balance.Approval) + (result.Progress?.Council is { } plan ?
                    14 * (1 - plan.Performance) : 0);
                committee = ExecutiveCommittee.Renew(committee, rules, date, appeal, Draw("turnover"));
                var vote = Vote(LeadershipMotion.Reform, appeal);
                committee = committee with { Concentration = Clamp(committee.Concentration + (vote.Passed ? -4 : 2)) };
                party = party with { ReformWing = Move(party.ReformWing, vote.Passed ? 72 : 30, .24) };
                if (vote.Passed && g.Programme != "Executive consolidation")
                    Shift(.75, .9, .8);
                else if (!vote.Passed && g.Programme != "Political opening")
                    Shift(-.35, -.45, -.25);
                Record(vote.Passed ? "Reform caucus secured a majority" : "Continuity caucus secured a majority",
                    "leadership_council");
                if (!emergency && !mustRetire && tenure > 2)
                    removed = !Vote(LeadershipMotion.Continuity, .45 * balance.Loyalty + .28 * balance.Approval +
                        .27 * party.Cohesion + (committee.Concentration - 35) / 4).Passed;
            }

            // Civilian insiders rely on a caucus vote, not control of military units.
            // Detection can prevent a bid, while repeated purges erode competence.
            var challenge = !vacated && !removed && !mustRetire && !emergency && !decision && !replaced &&
                !(committee.LastChallenge > date.AddMonths(-12)) && tenure > 1 &&
                (balance.CrisisMonths >= 3 || g.Protest > 50 || balance.Loyalty < 38);
            var palace = false;
            if (challenge && Draw("leadership challenge") < Math.Clamp((75 - balance.Stability + g.Protest) / 2600, 0, .08))
            {
                committee = committee with { LastChallenge = date };
                if (Draw("detect challengers") * 100 < information)
                {
                    Record("Internal leadership challenge detected", "leadership_council");
                    g = g with { SecurityLoyalty = Clamp(g.SecurityLoyalty + 3) };
                }
                else
                {
                    palace = Vote(LeadershipMotion.Removal, 80 - .45 * balance.Loyalty -
                        .20 * committee.Concentration - .18 * g.SecurityLoyalty + .20 * g.Protest).Passed;
                    removed = palace;
                    if (!palace) Record("Civilian leadership challenge defeated", "leadership_council");
                }
            }

            if (!emergency && !vacated && !removed && !mustRetire)
            {
                var ambition = Math.Max(0, committee.Concentration - 56);
                var purge = committee.LastChallenge == date || ambition > 0 && balance.Loyalty < 54 &&
                    Draw("bureau purge") < .00023 * ambition;
                if (purge && !(committee.LastPurge > date.AddMonths(-18)) &&
                    Vote(LeadershipMotion.Purge, .55 * committee.Concentration + .30 * information + .15 * g.SecurityLoyalty).Passed)
                {
                    var purgeCount = Math.Max(1, committee.Seats / 7);
                    committee = committee with
                    {
                        Purges = committee.Purges + 1,
                        LastPurge = date,
                        ReformSeats = Math.Max(0, committee.ReformSeats - purgeCount),
                        Concentration = Clamp(committee.Concentration + 7),
                        AverageAge = Math.Max(38, committee.AverageAge - 2)
                    };
                    g = g with { Resilience = Clamp(g.Resilience - 5), Protest = Clamp(g.Protest + 3) };
                    balance = balance with
                    {
                        Loyalty = Clamp(balance.Loyalty + 7),
                        Corruption = Clamp(balance.Corruption + 6),
                        Stability = Clamp(balance.Stability - 4)
                    };
                    party = party with { Cohesion = Clamp(party.Cohesion - 6) };
                    Shift(-.5, -1.2, -1);
                    Record("Leadership purge", "leadership_council");
                }
                if (!dynasty && tenure >= 10 && committee.FamilySupport >= 60 && committee.Concentration >= 70 &&
                    Draw("kin nomination") < .018 &&
                    Vote(LeadershipMotion.Family, committee.FamilySupport).Passed)
                {
                    committee = committee with { Basis = LeadershipBasis.Family };
                    g = g with { Authority = "Dynastic personalism" };
                    dynasty = true;
                    Record("Ruling family secured succession rights", "leadership_council");
                }
                else if (!dynasty && congress)
                {
                    if (committee.Concentration >= 76 && committee.Basis == LeadershipBasis.Collective)
                    {
                        committee = committee with { Basis = LeadershipBasis.Personal };
                        Record("Party leadership centralized", "leadership_council");
                    }
                    else if (committee.Concentration <= 45 && committee.Basis == LeadershipBasis.Personal)
                    {
                        committee = committee with { Basis = LeadershipBasis.Collective };
                        Record("Collective leadership restored", "leadership_council");
                    }
                }
            }

            var handover = emergency || vacated || mustRetire || removed;
            if (handover)
            {
                var relative = dynasty && !palace && ExecutiveCommittee.SupportsRelative(committee.FamilySupport);
                var mandate = .43 * party.Cohesion + .28 * balance.Loyalty + .19 * g.SecurityLoyalty +
                    .10 * (relative ? committee.FamilySupport : 56) + 7 * committee.Vacancy -
                    (emergency && !vacated ? 10 : 0);
                // A failed vote leaves a temporary council. With rival groups
                // entrenched it can end in a real break in constitutional order.
                if (!palace && !Vote(LeadershipMotion.Successor, mandate).Passed)
                {
                    committee = committee with { Vacancy = committee.Vacancy + 1, JointOffice = false };
                    if (!vacated) Record("Leadership succession deadlocked", "leadership_council");
                    balance = balance with { Stability = Clamp(balance.Stability - 6) };
                    g = g with { Protest = Clamp(g.Protest + 3), OfficerAmbition = Clamp(g.OfficerAmbition + 2) };
                    if (committee.Vacancy >= 4 && (committee.Vacancy >= 7 || balance.Stability < 25 || g.Protest > 65))
                    {
                        Replace(RegimeState.Interim, RegimeState.Restricted, "Succession government collapsed", false);
                        return;
                    }
                    handover = false;
                }
                else
                {
                    var age = (relative ? 25 : 39) + (int)(Draw("successor age") * 22);
                    leader = new("Committee", age, 75 + 23 * Draw("successor health"),
                        12 + .72 * age, 27 + 62 * Draw("successor ambition"), 34 + 47 * Draw("successor approval"));
                    if (dynasty && !relative)
                    {
                        g = g with { Authority = partyRule ? "Single-party state" : "Personalist rule" };
                        Record("Dynastic control ended", "leadership_council");
                    }
                    committee = committee with
                    {
                        LeadershipSince = date,
                        JointOffice = false,
                        Vacancy = 0,
                        Generations = committee.Generations + 1,
                        Basis = relative ? LeadershipBasis.Family :
                            partyRule ? LeadershipBasis.Collective : LeadershipBasis.Personal,
                        FamilySupport = relative ? committee.FamilySupport * .94 : 10,
                        Concentration = relative ? committee.Concentration : .77 * committee.Concentration
                    };
                    balance = balance with
                    {
                        Legitimacy = Move(balance.Legitimacy, leader.Appeal, .18),
                        Stability = Clamp(balance.Stability - (palace ? 9 : 2))
                    };
                    party = party with { Leader = leader, Loyalty = Move(party.Loyalty, 60, .4) };
                    result = result with { GovernmentTerm = result.GovernmentTerm + 1 };
                    Record(palace ? "Palace coup" : relative ? "Dynastic handover" : "Committee elected a successor",
                        palace ? "palace_coup" : "leadership_council");
                }
            }

            // A party congress may also determine the state office. Other
            // constitutions permit the outgoing head to retain party leadership.
            var due = date >= committee.StateElection || !partyRule && !rules.Separate && handover;
            if (rules.ExOfficio && (handover || committee.Vacancy > 0))
            {
                if (committee.Vacancy > 0)
                {
                    if (!vacated)
                    {
                        result = result with { NationalOffice = new(null, date) };
                        Record("Council chair assumed interim authority", "executive_appointed");
                    }
                }
                else
                {
                    committee = committee with { JointOffice = true, StateSince = date, StateTerms = 1 };
                    result = result with { NationalOffice = new(null, date, party.Name) };
                    Record("State office transferred", "executive_appointed");
                }
            }
            else if (!rules.ExOfficio && due && committee.Vacancy == 0 && result.ExecutiveCycle == null &&
                g.Presidency == null && g.Elections == null)
            {
                var eligible = rules.StateLimit == 0 || committee.StateTerms < rules.StateLimit || g.UnlimitedTerms;
                var renew = !handover && eligible &&
                    Vote(LeadershipMotion.StateOffice, .45 * party.Cohesion + .3 * balance.Loyalty +
                        .25 * balance.Approval).Passed;
                if (renew && g.Charter.Head == HeadSelection.Plebiscite)
                {
                    var reported = balance.Declared + (Draw("plebiscite") - .5) * 12;
                    renew = reported > 50;
                    Record(renew ? "State mandate confirmed by referendum" : "State mandate rejected by referendum",
                        "leadership_council");
                }
                var sinceState = renew ? committee.StateSince : date;
                committee = committee with
                {
                    StateSince = sinceState,
                    StateTerms = renew ? committee.StateTerms + 1 : 1,
                    StateElection = rules.Lifetime ? DateOnly.MaxValue : date.AddYears(rules.StateYears),
                    JointOffice = renew ? committee.JointOffice :
                        !rules.Separate && (!committee.JointOffice || handover)
                };
                var label = !g.NewConstitution ? def.Affiliations?.Leader ?? party.Name : party.Name;
                result = result with { NationalOffice = new(null, sinceState, label) };
                Record(renew ? "State mandate renewed" : "State office transferred", "executive_appointed");
            }
            if (partyRule) g = g with { GoverningParty = party.Id };
            g = g with { Committee = committee };
            var members = life.Parties;
            for (var i = 0; i < members.Length; i++)
            {
                var current = members[i];
                var updated = current.Id == party.Id ? party : current;
                if (partyRule && (current.Admitted != (current.Id == party.Id) ||
                    current.Official != (current.Id == party.Id ? 100 : 0)))
                    updated = updated with { Admitted = current.Id == party.Id, Official = current.Id == party.Id ? 100 : 0 };
                if (!ReferenceEquals(current, updated)) members = members.SetItem(i, updated);
            }
            result = result with
            {
                Politics = life with { Parties = members, Power = balance with { Leader = leader, Contest = null } }
            };
            if (rules.CouncilMonths > 0 && committee.Vacancy == 0 && result.ElectionCycle == null &&
                result.Assembly is { Constituent: false, Provisional: false } chamber &&
                (chamber.Election <= date.AddMonths(-rules.CouncilMonths) || chamber.Election < committee.Congress))
                RenewCouncil(chamber, party);
        }

        private void RenewCouncil(AssemblyState chamber, PoliticalParty governing)
        {
            // Under a single-movement franchise only the aggregate list is
            // modelled. The council election cannot replace the executive.
            var size = chamber.OrdinarySize(null);
            var life = result.Politics!;
            if (size == 0 || input.Fighting || input.Occupied >= .1 || g.RivalControl >= 35 ||
                life.Regions.All(r => Math.Round(r.Eligible * r.Turnout / 100) <= 0))
                return;
            var electorate = life with { System = new("Plurality", 0, 0, false) };
            var (seats, ballots) = PoliticalBallots.Contest(electorate, [governing], size, date);
            if (seats.GetValueOrDefault(governing.Id) == 0) return;
            result = result with
            {
                Assembly = new(date, seats, chamber.Cabinet, Ballots: ballots, Chamber: chamber.Chamber ?? def.Assembly?.Chamber)
            };
            Record("Legislative council renewed", "constitutional_poll");
        }

        private void Monopoly(PoliticalParty party)
        {
            var charter = new ConstitutionalRules(ExecutiveModel.Party, HeadSelection.PartyCongress,
                60, g.Charter!.Structure)
            { Leadership = ExecutiveCommittee.Collective };
            g = g with
            {
                Charter = charter,
                NewConstitution = true,
                Authority = "Single-party state",
                Since = date,
                Form = charter.Form,
                System = charter.System,
                GoverningParty = party.Id,
                PartyTerms = 1,
                Committee = null,
                Elections = null,
                Petition = null,
                Presidency = null,
                Indirect = null,
                Legislature = null,
                College = null,
                Vetting = null,
                Registration = null,
                Programme = null,
                PendingReform = null,
                ReformMonths = 0,
                SuppressedParty = null,
                UnlimitedTerms = false
            };
            result = result with
            {
                NextElection = DateOnly.MaxValue,
                ExecutiveCycle = null,
                ElectionCycle = null,
                GovernmentTerm = result.GovernmentTerm + 1,
                LegislativeWinner = null,
                ParliamentaryOffices = null,
                NationalOffice = new(null, date, party.Name),
                Assembly = result.Assembly is { } a ? a with
                {
                    Election = date,
                    Provisional = false,
                    Pending = null,
                    Premier = null,
                    Investiture = null,
                    EarlyVote = null,
                    Censure = null,
                    UpperInvestiture = null,
                    PriorCensure = false,
                    AppointedOn = null,
                    Formation = null,
                    Nomination = null,
                    PresidentialResult = null,
                    Confidence = null,
                    ConfidenceLostOn = null,
                    Cabinet = [party.Id],
                    Ballots = null,
                    LastConfidenceWithdrawal = null,
                    Seats = new Dictionary<string, int> { [party.Id] = Math.Max(1, PoliticalBallots.Occupied(a)) },
                    Caretaker = false,
                    OutgoingSince = null
                } : null,
                Politics = result.Politics! with { PresidentialPact = null, Senate = null, Agreement = "Single-party government" }
            };
            Record("One-party constitution adopted", "constitutional_change");
        }
    }
}
