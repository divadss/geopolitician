using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    internal static (string Regime, string Pillar) Profile(CountryDefinition country) =>
        country.Authority is { } observed ? (observed.Regime, observed.Pillar) : country.Regime switch
        {
            "Closed autocracy" => ("Personalist rule", "Executive circle"),
            "Electoral autocracy" => ("Electoral autocracy", "Governing alliance"),
            "Unspecified" => ("Hybrid government", "Public institutions"),
            _ => (country.Regime, "Elected government")
        };

    private bool CanChallenge(string challenger, RegimeState? government)
    {
        if (government is { Cooldown: > 0 } or { Authority: RegimeState.Occupation or RegimeState.Collapse }) return false;
        return challenger switch
        {
            "Senior officers" => ActiveArmy,
            "Security services" => government?.Suspended != true && state.Safety is { PoliceFte: >= 1 },
            _ => government?.Suspended != true
        };
    }

    private PowerBalance Balance(double memory, out bool succession)
    {
        var old = prior?.Power;
        var (opening, pillar) = Profile(country);
        if (state.NationalOffice?.Affiliation == CivilTransition.Civilian)
            opening = pillar = CivilTransition.Civilian;
        var competition = axes.Competition;
        var original = country.InstitutionEvidence?.Competition?.Estimate * 100 ?? InstitutionProfiles.Opening(country).Practice.Axes.Competition;
        var regime = opening;
        if (Math.Abs(competition - original) > 6)
            regime = competition >= 80 && axes.CivilLiberties >= 75 && axes.ExecutiveChecks >= 75 ? "Liberal democracy" :
                competition >= 68 && axes.CivilLiberties >= 55 ? "Electoral democracy" :
                competition >= 50 ? "Hybrid government" : competition >= 28 ? "Electoral autocracy" :
                opening is "Electoral democracy" or "Liberal democracy" ? "Personalist rule" : opening;
        if (competition >= original && opening == "Liberal democracy") regime = opening;
        var interim = state.NationalOffice?.Affiliation == CivilTransition.Interim ||
            state.ParliamentaryOffices?.HeadOfGovernment.Affiliation == CivilTransition.Interim ||
            state.ExecutiveCycle?.Officeholder.Acting == true && old?.Pillar == CivilTransition.Interim;
        var royal = Charter.RoyalInitiative && state.Institutions?.Government?.NewConstitution != true && state.NationalOffice?.Affiliation != CivilTransition.Civilian && !interim;
        if (royal) regime = old?.CharterAdopted == null ? opening : "Constitutional monarchy";
        if (interim) regime = "Transitional government";

        if (regime != opening) pillar = competition >= 60 ? "Elected government" : "Executive circle";
        if (royal) pillar = "Royal court";
        if (interim) pillar = CivilTransition.Interim;
        if (state.Institutions?.Government is { } order && !interim && !royal)
        {
            regime = order.Authority;
            if (order.NewConstitution || regime != opening) pillar = old?.Pillar ?? regime;
        }
        var stress = society.Pressure?.Severity ?? 0;
        var capture = economy.Industries.IsDefaultOrEmpty ? 0 : economy.Industries.Average(b => b.Concentration) * 100;
        var patronage = Adjust(old?.Patronage ?? 85 - .7 * axes.ExecutiveChecks,
            68 - .65 * axes.ExecutiveChecks + .22 * capture - 14 * (economy.Funding?.Stress ?? 0), .06);
        var control = Adjust(old?.MediaControl ?? 100 - axes.CivilLiberties,
            100 - .7 * axes.CivilLiberties - .3 * competition + stress * 8, .12);
        var access = state.Access ?? (state.DomesticAccess is { Censorship: > 0 } ? state.DomesticAccess : null);
        control = AccessModel.MediaControl(state, control);
        var cult = regime is "Dynastic personalism" or "Personalist rule" ?
            (state.Access?.Censorship ?? control / 100) * (1 - competition / 100) : 0;
        var scandal = Draw("disclosure") < (.001 + (old?.Corruption ?? 20) / 4000) * (1 - control / 125);
        var interests = InterestPolitics.Close(economy, state.Institutions!, prior, scandal);
        if (interests.Oligarchic != (old?.Interests?.Oligarchic == true))
            Record("Economic influence", interests.Oligarchic
                ? "Concentrated private interests gained sustained influence over public decisions."
                : "Oversight and competition reduced concentrated private influence.", true);
        var corruption = Adjust(old?.Corruption ?? patronage, .64 * patronage + .36 * (100 - axes.ExecutiveChecks) +
            16 * interests.Capture * interests.Capture, .05);
        if (scandal)
        {
            corruption = Score(corruption + 12);
            Record("Public inquiry", "A procurement inquiry damaged cabinet credibility.", true);
        }
        var persuasion = access == null ? 0 : (6 + 5 * cult) * access.Censorship *
            (1 - .55 * society.Education) * (1 - access.Grievance);
        var approval = Score(.48 * memory + .32 * state.GovernmentSupport + .2 * (state.Society?.LivingStandard ?? memory)
            + persuasion - (state.Exposure?.ConfidenceLoss ?? 0) - 16 * (access?.Grievance ?? 0) - (scandal ? 11 : 0));
        if (economy.Labour.Residents is { } residents && regime == opening && ExporterProfile.For(country.Id) != null)
        {
            var arrears = (state.Budget?.PaymentArrears ?? 0) / Math.Max(1, state.Budget?.Revenue ?? 0);
            var citizens = ResidentWorkforce.CitizenApproval(residents, approval, arrears);
            // Residents affect living conditions and unrest. Formal political influence
            // in these systems is concentrated among citizens.
            approval = Score(.75 * citizens + .25 * approval);
        }
        var legitimacy = Adjust(old?.Legitimacy ?? memory, .6 * approval + .2 * axes.CivilLiberties +
            .2 * (100 - corruption) - stress * 20, .12);
        if (regime == "Single-party state" && state.Progress?.Council is { } council)
        {
            legitimacy = Score(legitimacy + 1.2 * (council.Performance - 1));
            patronage = Score(patronage + .8 * (council.Planners - council.Reformers));
            approval = Score(approval + 6 * (council.Social - .3));
        }
        var declared = approval + (100 - approval) * Math.Min(.995,
            control * (100 - competition) / 11500 + .13 * (access?.Fear ?? 0) + .09 * cult);
        var controlled = competition < 30 && axes.CivilLiberties < 52;
        var stateShare = state.Institutions!.Practice.Ownership.Industry.Public;
        var labourStress = Math.Clamp(economy.Households.Poverty + economy.Labour.YouthRate, 0, 1);
        string[] names = controlled
            ? [pillar, "Security services", "Regional administrations",
                stateShare > .45 ? "State enterprises" : "Business groups",
                regime is "Dynastic personalism" or "Military government" ? "Senior officers" : "State unions",
                regime is "Single-party state" or "Dynastic personalism" ? "Party officials" : "Civil service"]
            : [pillar, "Civil service", "Regional administrations", "Business groups",
                "Trade unions", axes.Secularity < 45 ? "Faith communities" : "Civic associations"];
        var concentration = regime switch
        {
            "Absolute monarchy" or "Dynastic personalism" => 1.55,
            "Federal monarchy" or "Hereditary monarchy" => 1.35,
            "Single-party state" or "Theocracy" or "Military government" => 1.25,
            "Transitional government" => .7,
            _ => 1
        };
        double[] weights = [(105 - competition * .78) * concentration,
            controlled ? 23 + .20 * control : 14 + .14 * axes.ExecutiveChecks,
            11 + axes.Decentralization * .4,
            9 + (stateShare > .45 && controlled ? 35 * stateShare : .36 * capture + .08 * patronage),
            names[4] == "Senior officers" ? 52 - .26 * axes.CivilianControl :
                controlled ? 6 + 12 * labourStress : 5 + axes.CivilLiberties * (.13 + .45 * labourStress),
            names[5] == "Party officials" ? 28 + .25 * patronage : 7 + axes.CivilLiberties * .25];
        if (names[3] == "Business groups") weights[3] += 18 * interests.Capture;
        if (names[4] == "Trade unions") weights[4] += 3 * interests.Labour;
        if (regime == opening && state.Institutions.Government?.NewConstitution != true)
        {
            LocalBlocs(names, weights, competition);
        }
        if (royal)
        {
            (names[1], weights[1]) = ("Council of Ministers", 22 + .2 * axes.ExecutiveChecks);
            (names[2], weights[2]) = ("Local representatives", 25 + .4 * axes.Decentralization);
            (names[4], weights[4]) = ("Monastic community", 16 - .1 * competition);
            if (old?.CharterAdopted != null) weights[0] *= .35;
        }
        var lobby = names[Enumerable.Range(1, names.Length - 1).MaxBy(i => weights[i] *
            (.65 + (old?.Blocs.FirstOrDefault(b => b.Name == names[i])?.Cohesion ?? 65) / 180))];
        var sum = weights.Sum();
        var blocs = names.Select((name, i) =>
        {
            var previous = old?.Blocs.FirstOrDefault(b => b.Name == name);
            var ambition = previous?.Ambition ?? 25 + Draw(name) * 60;
            var cohesion = Adjust(previous?.Cohesion ?? 65, 75 - 30 * stress + (i == 0 ? 8 : -8), .08);
            var ally = names[i switch { 0 => 1, 1 => 0, 2 => 3, 3 => 2, 4 => 5, _ => 4 }];
            var loyalty = Adjust(previous?.Loyalty ?? 62, 25 + .55 * legitimacy + (i < 4 ? .33 : -.14) * patronage
                - ambition * .13 - 20 * stress + .12 * ((old?.Blocs.FirstOrDefault(b => b.Name == ally)?.Loyalty ?? 50) - 50), .1);
            return new PowerBloc(name, weights[i] * 100 / sum, loyalty, cohesion, ambition, ally);
        }).ToImmutableArray();
        var ruling = Incumbent == null ? null : prior?.Parties.FirstOrDefault(p => p.Id == Incumbent);
        var wings = ruling?.Organization?.Wings ?? [];
        // Patronage works in both directions. A strong caucus can reward a
        // patron or draw support away from institutions backing its rivals.
        if (wings.Count > 0 && competition < 55)
        {
            var weight = blocs.Select(b => b.Influence + .09 * wings.Where(w => w.Patron == b.Name).Sum(w => w.Share)).ToArray();
            var aggregate = weight.Sum();
            blocs = [.. blocs.Select((b, i) => b with
            {
                Influence = 100 * weight[i] / aggregate,
                Loyalty = Score(b.Loyalty + .018 * wings.Where(w => w.Patron == b.Name)
                    .Sum(w => (w.Loyalty - 50) * w.Share / 100))
            })];
        }
        var support = blocs.Sum(b => b.Influence * b.Loyalty) / 100;
        var authority = prior?.Regions.Average(r => r.Authority) ?? 70;
        var stability = Score(.39 * legitimacy + .41 * support + .2 * authority - stress * 20 +
            6 * (access?.Fear ?? 0) - 24 * (access?.Grievance ?? 0));
        var stabilityShift = InterventionMarket.Residual(old?.StabilityShift, stability);
        stability += stabilityShift;
        var crisis = stability < 34 || support < 30 || state.Assembly?.ConfidenceLostOn is not null
            ? (old?.CrisisMonths ?? 0) + 1 : 0;
        if (crisis == 1) Record("Leadership crisis", $"Support for {pillar} is under strain.", true);
        if (crisis == 0 && old?.CrisisMonths > 0) Record("Crisis resolved", "Institutional support recovered.");
        var holder = state.NationalOffice?.Name ?? (country.Leadership?.SeparateOffice == true ? country.Leadership.Opening.Holder :
            state.ParliamentaryOffices?.HeadOfGovernment.Name ?? state.ExecutiveCycle?.Officeholder.Name ?? country.Leadership?.Opening.Holder);
        if (Charter.Council) holder = state.NationalOffice?.Affiliation ?? country.Affiliations?.Leader ?? "Federal Council";
        if (state.Institutions?.Government is { NewConstitution: true } || Representation?.Presidency != null)
            holder = state.NationalOffice?.Name ?? state.NationalOffice?.Affiliation;
        var government = state.Institutions?.Government;
        var constitution = government?.Charter ?? (government?.NewConstitution == true ? null : country.Charter);
        var sovereign = constitution?.SovereignExecutive == true && government?.Suspended != true && !interim;
        var committee = ExecutiveCommittee.Governs(constitution, government, axes);
        if (committee && old != null) holder = old.Leader.Name;
        if (sovereign) holder = government?.Crown is { Regency: not Regency.None } ? "Regency council" : "Crown";
        var newMandate = Representation?.Presidency != null && state.NationalOffice?.InOfficeSince > prior?.AsOf;
        var leader = old is null || newMandate || holder != null && holder != old.Leader.Name
            ? Person(pillar, holder) : Age(old.Leader);
        if (sovereign) leader = leader with
        {
            Age = government?.Crown?.Age ?? constitution!.Crown!.Age,
            Health = government?.Crown?.Health ?? leader.Health
        };
        // A dormant or disqualified bloc cannot crowd out another eligible
        // challenger. Only screen the field when a challenge could open.
        static double Strength(PowerBloc b) => b.Influence * b.Ambition * b.Cohesion * (100 - b.Loyalty);
        var rival = blocs[1];
        var screening = crisis >= 6 && crisis % 6 == 0;
        var strongest = !screening || CanChallenge(rival.Name, government) ? Strength(rival) : -1;
        for (var i = 2; i < blocs.Length; i++)
        {
            var strength = Strength(blocs[i]);
            if (strength <= strongest || screening && !CanChallenge(blocs[i].Name, government)) continue;
            strongest = strength;
            rival = blocs[i];
        }
        var internalOffice = country.Leadership?.SeparateOffice == true ||
            state.ExecutiveCycle is null && state.ParliamentaryOffices is null && country.ElectionLaw?.FormsGovernment != true;
        var retirement = regime == "Single-party state" ? 76 : 84;
        // A succession contest needs a credible coalition, not just low popular approval.
        // Health and retirement can still force a handover immediately after a crisis.
        var incumbent = blocs[0];
        var rest = state.NationalOffice is { } office && date.DayNumber - office.InOfficeSince.DayNumber < 730;
        var challenge = rival.Influence * (rival.Ambition + rival.Cohesion - rival.Loyalty) >
            incumbent.Influence * incumbent.Loyalty * .75 && strongest >= 0;
        succession = internalOffice && (leader.Health < 23 || leader.Age >= retirement ||
            !rest && crisis >= 6 && crisis % 6 == 0 && challenge && rival.Ambition > support);
        if (Charter.Council) succession = false;
        if (state.Institutions?.Government is { NewConstitution: true } successor)
        {
            internalOffice = !successor.Suspended && !successor.PermitsElections(state);
            succession = internalOffice && (leader.Health < 23 || leader.Age >= retirement ||
                !rest && crisis >= 6 && crisis % 6 == 0 && challenge);
        }
        if (sovereign || committee || Representation?.Presidency != null || constitution?.Executive == ExecutiveModel.AssemblyPresident &&
            !interim && government?.PermitsElections(state) != false)
            succession = internalOffice = false;
        var contest = sovereign || committee ? null : old?.Contest;
        if (contest?.Winner != null && date.DayNumber - contest.Opened.DayNumber > 365) contest = null;
        if (!royal && internalOffice && competition < 55 && (succession || contest is { Winner: null }))
        {
            if (contest is not { Winner: null })
            {
                contest = new(pillar, rival.Name, Score(.28 * rival.Ambition + .25 * rival.Cohesion +
                    .25 * (100 - support) + .22 * (50 + rival.Influence - incumbent.Influence)), date)
                {
                    Forced = leader.Health >= 23 && leader.Age < retirement && challenge
                };
                Record("Succession contest", $"Leadership contest between {rival.Name} and {pillar}.", true);
            }
            // Retirement or incapacity during a challenge changes the
            // nature of the handover. Never record a routine vacancy as a coup.
            if (contest.Forced && (leader.Health < 23 || leader.Age >= retirement))
                contest = contest with { Forced = false };
            var backing = blocs.FirstOrDefault(b => b.Name == contest.Challenger);
            var lostBacking = backing == null || crisis == 0 || !CanChallenge(contest.Challenger, government);
            var backingScore = backing == null ? 0 : Score(contest.ChallengerSupport + .10 * (backing.Ambition - support) +
                .07 * (backing.Cohesion - backing.Loyalty) + 10 * (Draw("succession vote") - .5));
            contest = contest with { ChallengerSupport = backingScore };
            stability = Score(stability - 7);
            succession = leader.Health < 8 || date.AddMonths(-3) >= contest.Opened;
            // A failed challenge leaves the incumbent in office. Choosing
            // a new leader from the incumbent bloc would also reset tenure.
            if (contest.Forced && (lostBacking || succession && (backingScore < 50 || contest.Challenger == pillar)))
            {
                contest = contest with { Winner = pillar };
                succession = false;
                Record("Leadership challenge defeated", pillar, true);
            }
        }
        else if (contest is { Winner: null }) contest = null;
        if (succession)
        {
            var winner = constitution?.Executive == ExecutiveModel.AssemblyPresident ? pillar :
                contest is { Winner: null, ChallengerSupport: >= 50 } ? contest.Challenger : pillar;
            if (contest != null) contest = contest with { Winner = winner };
            var nominee = wings.Where(w => w.Rank >= 2 && w.Candidate != leader.Name)
                .MaxBy(w => w.Share + .25 * w.Loyalty + (w.Patron == winner ? 12 : 0));
            // A committee has its own investiture vote. Outside a committee
            // the ruling family needs the continued backing of its patronage
            // network. The spelling of a nominee's name carries no authority.
            var heir = regime == "Dynastic personalism" && winner == pillar && government?.Suspended != true &&
                ExecutiveCommittee.SupportsRelative((incumbent.Loyalty + patronage) / 2);
            var incoming = Person(winner, regime == "Single-party state" ? nominee?.Candidate : null, leader.Name);
            stability = Score(stability - cult * (heir ? 7 : 16));
            Record("Succession", winner, true);
            leader = incoming;
            if (winner != pillar)
            {
                legitimacy = Score(legitimacy - 5);
                blocs = [.. blocs.Select(b => b with { Loyalty = Score(b.Loyalty + (b.Name == winner ? 12 : -3)) })];
            }
        }
        var reform = Score(.32 * society.Education * 100 + .35 * (100 - legitimacy) + .23 * competition +
            .1 * (100 - control) + 25 * stress +
            (competition < 55 ? .32 * ((wings.Count > 0 ? wings[0].Share : 33) - 33) : 0));
        var reformShift = InterventionMarket.Residual(old?.ReformShift, reform);
        reform += reformShift;
        return new(regime, pillar, legitimacy, support, stability, control, patronage, corruption, approval,
            declared, competition, blocs, lobby, leader, crisis, reform, contest)
        {
            StabilityShift = stabilityShift,
            ReformShift = reformShift,
            Interests = interests,
            CharterMonths = old?.CharterMonths ?? 0,
            CharterAdopted = old?.CharterAdopted
        };
    }
}
