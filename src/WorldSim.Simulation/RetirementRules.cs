using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RetirementRules
{
    // A pension award made under the opening law is secure. Only workers
    // reaching eligibility during a transition can be asked to wait.
    internal static (double Men, double Women) Ages(PensionAge law, DateOnly month)
    {
        var men = law.Men;
        var women = law.Women;
        var start = 2000;
        foreach (var phase in law.Schedule ?? [])
        {
            if (month.Year < phase.Year)
            {
                var since = (month.Year - start) * 12 + month.Month - 1;
                var share = Math.Clamp(since / (12d * (phase.Year - start)), 0, 1);
                men += (phase.Men - men) * share;
                women += (phase.Women - women) * share;
                break;
            }
            men = phase.Men;
            women = phase.Women;
            start = phase.Year;
        }
        // Six months' notice, then a two-year phase-in. Earlier reforms
        // have finished before a new one can pass.
        var months = (double)law.AddedMonths;
        if (law.LastReform is { } date)
        {
            var elapsed = (month.Year - date.Year) * 12 + month.Month - date.Month;
            months -= law.PhasedMonths * (1 - Math.Clamp((elapsed - 6) / 24d, 0, 1));
        }
        return (men + months / 12, women + months / 12);
    }

    internal static PensionAge? Review(CountryState country, PensionAge? previous, FiscalPeriod? last,
        DateOnly date, bool emergency)
    {
        if (previous == null || emergency || last is not { Months: 12, NominalOutput: > 0 } ||
            country.Development?.Ages is not { WorkingAge: > 0 } ages ||
            country.Institutions is { HasState: false } or { UsesMoney: false } ||
            previous.LastReform?.AddYears(4) > date || previous.Schedule is { Length: > 0 } stages &&
            date.Year <= stages[^1].Year) return previous;

        var load = last.Charges.Amount(BudgetChapter.Pensions) / last.NominalOutput;
        var retired = ages.Seniors / (double)ages.WorkingAge;
        var deficit = -last.Balance / last.NominalOutput;
        var debt = last.Debt / last.NominalOutput;
        var welfare = country.Politics?.Direction?.Platform.Welfare ?? 50;
        // A cabinet needs a mandate and evidence of a sustained financing
        // problem. A lone deficit or a large retired cohort is insufficient.
        if (retired < .21 || load < .04 || deficit < .02 && debt < .80 ||
            country.GovernmentSupport < 43 + .20 * welfare) return previous;
        var agesNow = Ages(previous, date);
        var room = (int)Math.Floor(12 * (68 - Math.Max(agesNow.Men, agesNow.Women)) + 1e-8);
        var increase = Math.Min(room, deficit >= .055 && retired >= .28 ? 6 : 3);
        if (increase <= 0) return previous;
        return previous with
        {
            AddedMonths = previous.AddedMonths + increase,
            LastReform = date,
            PhasedMonths = increase
        };
    }

    // Fraction of the opening-law pension roll still eligible at the last
    // observed thresholds. Scale both the award and the headcount by this
    // fraction. Only the people actually deferred expand the labour pool.
    internal static double Eligible(CountryState country)
    {
        if (country.PublicAccounts?.Law.Retirement is not { } law ||
            country.EconomyReport?.Labour is not { } labour) return 1;
        var men = labour.RetirementMen ?? labour.RetirementAge;
        var women = labour.RetirementWomen ?? labour.RetirementAge;
        if (men == law.Men && women == law.Women) return 1;
        if (country.Development?.Ages.Bands is not { Length: 18 } bands)
            return Math.Clamp(1 - (labour.RetirementAge - law.OpeningMean) / 20, .5, 1.5);
        var original = Above(bands, law.Men) + Above(bands, law.Women);
        if (!(original > 0)) return 1;
        return Math.Clamp((Above(bands, men) + Above(bands, women)) / original, 0, 1.5);
    }

    private static double Above(ImmutableArray<double> bands, double threshold)
    {
        var total = 0d;
        for (var i = 17; i >= 0; i--)
        {
            var share = i + 1 - threshold / 5;
            if (share <= 0) break;
            total += Math.Min(1, share) * bands[i];
        }
        return total;
    }
}
