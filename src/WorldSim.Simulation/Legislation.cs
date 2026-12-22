using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class Legislation
{
    internal static Statutes Current(InstitutionState? state) =>
        state?.Government is { Suspended: true } ? new() : state?.Statutes ?? new();

    // Re-evaluate the mandate, capacity and available money at the vote, including after a change of cabinet.
    internal static InstitutionState Review(CountryState country, InstitutionState state, PowerBalance power,
        DateOnly date, int seed, Action<string> announce)
    {
        if (!state.HasState || state.Government?.Suspended == true || country.Development == null) return state;
        var law = Current(state);
        if (law.PendingBallot is { EffectiveFrom: { } due } amendment && date >= due)
        {
            law = law with { Ballot = amendment, PendingBallot = null };
            state = state with { Statutes = law };
        }
        var axes = state.Practice.Axes;
        var ages = country.Development.Ages;
        var agePressure = ages.Seniors > .70 * ages.Children || ages.Children < .27 * ages.WorkingAge;
        var debt = country.EconomyReport?.Treasury.DebtRatio ?? 0;
        var assembly = country.Assembly;
        var support = .40 * country.GovernmentSupport + .35 * power.Legitimacy + .25 * power.Approval;
        var groups = StrategicReview.Last(country)?.Interests;
        if (groups != null && law.Proposal != null)
            support += law.Proposal switch
            {
                "Family allowance" => 4 * (groups.Faith + groups.Labour - groups.Business),
                "Expenditure ceiling" => 5 * (groups.Business - groups.Labour),
                "Popular initiative" => 4 * (groups.Regional - groups.Defence),
                _ => 0
            };
        var budget = country.Budget;
        var funded = budget is { PaymentArrears: <= 0, Revenue: > 0 } && budget.Cash >= .001 * budget.Revenue;
        if (law.Proposal == null)
        {
            if (date.Month != 1 || law.LastVote?.AddYears(3) > date || support < 42) return state;
            var options = new List<string>();
            if (agePressure && law.ChildLimit != null) options.Add("Family limits");
            if (agePressure && law.ChildLimit == null && law.FamilySupport == 0 && debt < .75) options.Add("Family allowance");
            if (law.DeficitLimit == null && debt is > .45 and < 1.25 && axes.ExecutiveChecks > 55) options.Add("Expenditure ceiling");
            if (law.RoyalInitiative == false && power.Pillar == "Royal court" && power.ReformPressure > 55 && assembly != null)
                options.Add("Constitutional convention");
            if (assembly != null && axes.Competition > 55)
            {
                if (!law.Referenda && axes.DirectParticipation >= 65) options.Add("Popular initiative");
                if (!law.Council && axes.Decentralization > 65 && axes.ExecutiveChecks > 72 &&
                    assembly.Cabinet?.Count >= 3 && country.ElectionCycle != null) options.Add("Collegial government");
                if (law.Council && !law.Rotation) options.Add("Rotating chair");
                if (power.ReformPressure > 55 && country.Politics?.Bills.Any(b => b.Title == "Electoral safeguards" &&
                    b.Status == "In force") == true) options.Add("Electoral reform");
            }
            // A coalition can trade a spending limit for a funded family benefit.
            if (options.Contains("Family allowance") && options.Contains("Expenditure ceiling") &&
                assembly?.Cabinet is { Count: >= 2 } cabinet && country.Politics is { } politics)
            {
                var parties = politics.Parties.Where(p => cabinet.Contains(p.Id)).ToArray();
                if (parties.Any(p => p.Program.Welfare >= 55) && parties.Any(p => p.Program.Market >= 55))
                    options.Insert(0, "Family and budget agreement");
            }
            var choice = options.FirstOrDefault(option => RandomEventCalendar.Sample(seed, date, option, country.Id) <
                (option == "Family limits" ? .55 : option == "Collegial government" ? .035 : .16));
            if (choice == null) return state;
            announce(choice + " proposed");
            return state with { Statutes = law with { Proposal = choice, Introduced = date } };
        }
        if (law.Introduced?.AddMonths(6) > date) return state;
        var majority = assembly?.Cabinet is not { Count: > 0 } coalition ||
            coalition.Sum(id => assembly.Seats.GetValueOrDefault(id)) > assembly.Seats.Values.Sum() / 2;
        var bargain = law.Proposal != "Family and budget agreement" ||
            assembly?.Cabinet is { Count: >= 2 } && debt < .8 && law.FamilySupport == 0 && law.DeficitLimit == null;
        var approved = bargain && funded && support >= (law.Referenda ? 50 : 46) && power.Stability >= 35 &&
            assembly is not { Caretaker: true } and not { Pending: not null } && (majority || support >= 60);
        var next = law with { Proposal = null, Introduced = null, LastVote = date };
        if (approved)
        {
            var ballot = law.Ballot ?? new();
            next = law.Proposal switch
            {
                "Constitutional convention" => next with { RoyalInitiative = true },
                "Family limits" => next with { ChildLimit = law.ChildLimit == 1 ? 2 : null },
                "Family and budget agreement" => next with { FamilySupport = .01, DeficitLimit = .02 },
                "Family allowance" => next with { FamilySupport = .02 },
                "Expenditure ceiling" => next with { DeficitLimit = debt > .75 ? .005 : .015 },
                "Popular initiative" => next with { Referenda = true },
                "Collegial government" => next with { Council = true },
                "Rotating chair" => next with { Rotation = true },
                "Electoral reform" => next with
                {
                    PendingBallot = ballot with
                    {
                        EffectiveFrom = date.AddMonths(6),
                        Threshold = Math.Clamp((ballot.Threshold ??
                        country.Politics?.System.Threshold ?? 0) - 1, 0, 5)
                    }
                },
                _ => next
            };
        }
        announce(law.Proposal + (approved ? " approved" : " rejected"));
        return state with { Statutes = next };
    }

    internal static bool Ceiling(CountryState state) => Current(state.Institutions).DeficitLimit != null &&
        state.EconomyReport?.AnnualGrowth is not < -.035 && state.Politics?.Power.CrisisMonths is not > 0 &&
        state.EconomyReport?.Crisis?.BankingStress is not > .55;
}
