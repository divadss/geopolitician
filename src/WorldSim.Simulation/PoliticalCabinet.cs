using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private ImmutableArray<Minister> Ministers(ImmutableArray<PoliticalParty> parties, PowerBalance power)
    {
        if (prior is not null && prior.Term == state.GovernmentTerm && power.Leader.Name == prior.Power.Leader.Name &&
            (state.Assembly?.Caretaker == true) == (prior.Agreement == "Caretaker") && power.CrisisMonths != 3)
            return prior.Ministers;
        var members = parties.Where(p => state.Assembly?.Cabinet?.Contains(p.Id) == true).OrderByDescending(
            p => state.Assembly!.Seats.GetValueOrDefault(p.Id)).ToArray();
        if (members.Length == 0) members = [parties.FirstOrDefault(p => p.Id == Incumbent) ?? parties.MaxBy(p => p.Support)!];
        string[] offices = ["Finance", "Social affairs", "Administration", "Education", "Foreign affairs"];
        return [.. offices.Select((office, index) =>
        {
            var party = members[index % members.Length];
            var person = Person(office + party.Id);
            return new Minister(office, state.Assembly?.Caretaker == true ? "Independent" : party.Name, person.Name,
                Score(person.Experience * .7 + party.Cohesion * .3), Score(86 - .45 * power.Patronage + 20 * (Draw(office) - .5)));
        })];
    }

    private (ImmutableArray<Bill> Bills, double Services, double Transfers, double Payroll, InstitutionState Institutions)
        Legislate(ImmutableArray<PoliticalParty> parties, ImmutableArray<Minister> cabinet,
        IReadOnlyDictionary<string, int>? senate, PowerBalance power, string issue, double trust)
    {
        var bills = (prior?.Bills ?? []).ToList();
        var assembly = state.Assembly;
        var institutions = state.Institutions!;
        var services = prior?.Services ?? 0;
        var transfers = prior?.Transfers ?? 0;
        var payroll = prior?.Payroll ?? 0;
        var lead = parties.FirstOrDefault(p => p.Id == Incumbent) ?? parties.MaxBy(p => p.Support)!;
        var partner = parties.Where(p => assembly?.Cabinet?.Contains(p.Id) == true).ToArray();
        var welfare = partner.Length == 0 ? lead.Program.Welfare : partner.Average(p => p.Program.Welfare);
        // A temporary vacancy is not the permanent council of a system without
        // a legislature. Already enacted measures can continue to take effect.
        var mandate = (country.Assembly == null || assembly != null) && assembly?.Provisional != true &&
            state.ElectionCycle is not ({ SuspendedOn: not null } or { ReviewOn: not null } or { RerunOrderedOn: not null });
        var council = assembly is null || !assembly.Seats.Keys.Any(id => parties.Any(p => p.Id == id));
        var authority = prior?.Regions.Average(r => r.Authority) ?? 70;
        var competition = axes.Competition;
        var liberties = axes.CivilLiberties;
        var checks = axes.ExecutiveChecks;
        for (int i = 0; i < bills.Count; i++)
        {
            var bill = bills[i];
            if (bill.Status == "Proposed")
            {
                if (!mandate) continue;
                bool Supports(PoliticalParty p)
                {
                    var interest = bill.Title switch
                    {
                        "Social insurance" => p.Program.Welfare,
                        "Payroll relief" => 100 - p.Program.Taxes,
                        "Public investment" => (p.Program.Environment + p.Program.Welfare) / 2,
                        "Executive powers" => 100 - p.Program.Liberties,
                        _ => p.Program.Liberties
                    };
                    var ally = p == lead || partner.Contains(p);
                    var discipline = ally ? p.Cohesion * .38 : assembly?.Confidence?.Parties.Contains(p.Id) == true ? 14 : -9;
                    return interest + discipline + (trust - 50) * .23 + (Draw("vote" + p.Id) - .5) * 24 >= 53;
                }
                var support = parties.Where(Supports).Select(p => p.Id).ToHashSet();
                var total = council ? 100 : assembly!.Seats.Values.Sum();
                var yes = council ? (int)Math.Round(power.Loyalty) : support.Sum(id => assembly!.Seats.GetValueOrDefault(id));
                int? upper = senate == null ? null : support.Sum(id => senate.GetValueOrDefault(id));
                double? referendum = bill.Title == "Electoral safeguards" && (axes.DirectParticipation > 45 || country.Id == "CHE") ?
                    Score(.6 * power.ReformPressure + .4 * power.Approval + 10 * (Draw("referendum") - .5)) : null;
                var passed = yes > total / 2 && (upper == null || upper > system.UpperSeats / 2) &&
                    (referendum == null || referendum > 50);
                bills[i] = bill with
                {
                    Yes = yes,
                    Total = total,
                    Decided = date,
                    UpperYes = upper,
                    Referendum = referendum,
                    Status = passed ? "Adopted" : "Rejected"
                };
                Record(bill.Title, $"{bills[i].Status} · {yes}/{total} " + (council ? "council support" : "seats"));
            }
            else if (bill.Status == "Adopted")
            {
                var reform = bill.Title is "Electoral safeguards" or "Executive powers";
                if (reform && institutions.Transition != null) continue;
                var minister = cabinet[bill.Title switch { "Social insurance" => 1, "Public investment" => 3, "Payroll relief" => 0, _ => 2 }];
                var step = Math.Min(1 - bill.Implementation, (.04 + minister.Skill / 650) * (.6 + (state.Society?.Administration ?? 60) / 150) * (.5 + authority / 200)
                    * (.6 + minister.Integrity / 250) * (1 - .5 * (economy.Funding?.Stress ?? 0)));
                switch (bill.Title)
                {
                    case "Social insurance": transfers += .012 * step; payroll += .009 * step; break;
                    case "Public investment": services += .008 * step; payroll += .007 * step; break;
                    case "Payroll relief": payroll -= .012 * step; services -= .005 * step; break;
                    default:
                        var delta = step * (bill.Title == "Executive powers" ? -2.8 : 2.4);
                        competition = Score(competition + delta);
                        liberties = Score(liberties + delta * .75);
                        checks = Score(checks + delta * .8);
                        break;
                }
                var done = bill.Implementation + step;
                bills[i] = bill with { Implementation = done, Status = done >= 1 ? "In force" : "Adopted" };
            }
        }
        if (competition != axes.Competition)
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
        if (mandate && date.Month is 2 or 8 && assembly?.Caretaker != true && assembly?.Pending == null &&
            bills.Count(b => b.Status is "Proposed" or "Adopted") < 3)
        {
            var roll = Draw("agenda");
            var emergency = power.CrisisMonths > 1 || power.Leader.Ambition > 65 && axes.ExecutiveChecks < 55;
            var reformWindow = prior != null && institutions.Transition == null && (date.DayNumber - institutions.Since.DayNumber) >= 365;
            var proposal = reformWindow && emergency && roll < .33 ? "Executive powers" :
                reformWindow && roll < .16 && axes.Competition < 90 &&
                    (power.ReformPressure > 48 || lead.Program.Liberties > 59) ? "Electoral safeguards" :
                issue == "Public debt" || power.Lobby == "Business groups" && roll > .61 ? "Payroll relief" :
                welfare > 50 || power.Lobby == "Trade unions" ? "Social insurance" : "Public investment";
            bills.Add(new(proposal, date, null, 0, 0, "Proposed", 0));
        }
        while (bills.Count > 10) bills.RemoveAt(bills.FindIndex(b => b.Status is "Rejected" or "In force"));
        return ([.. bills], Math.Clamp(services, -.03, .03), Math.Min(transfers, .035), Math.Clamp(payroll, -.04, .04), institutions);
    }
}
