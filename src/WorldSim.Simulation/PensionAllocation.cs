using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record PensionAllocation(AgeStructure Remaining, AgeStructure Transferred, PensionDivision? Rights,
    PensionShares? Shares)
{
    internal static (AgeStructure Remaining, AgeStructure Transferred) SplitAges(AgeStructure ages,
        long residents, double relativeBirths, double relativeDeaths)
    {
        var population = ages.WorkingAge + ages.Children + ages.Seniors;
        var share = residents / (double)Math.Max(1L, population);
        // Birth and ordinary death intensities also reflect health and
        // fertility. Shrink the geographic signal and conserve each band.
        var seniors = Math.Clamp((long)Math.Round(ages.Seniors * share * Math.Clamp(1 + .55 * (relativeDeaths - 1) -
            .18 * (relativeBirths - 1), .65, 1.4)), Math.Max(0, residents - ages.WorkingAge - ages.Children),
            Math.Min(residents, ages.Seniors));
        var children = Math.Clamp((long)Math.Round(ages.Children * share * Math.Clamp(1 + .55 * (relativeBirths - 1), .65, 1.4)),
            Math.Max(0, residents - seniors - ages.WorkingAge), Math.Min(residents - seniors, ages.Children));
        var working = residents - seniors - children;
        double Ratio(long local, long all) => all > 0 ? (double)local / all : share;
        var young = Ratio(children, ages.Children);
        var active = Ratio(working, ages.WorkingAge);
        var old = Ratio(seniors, ages.Seniors);
        AgeStructure Part(bool local)
        {
            double Keep(double ratio) => local ? ratio : 1 - ratio;
            double Portion(int band) => Keep(band < 3 ? young : band < 13 ? active : old);
            // The new entitlement schedule already accounts for a more
            // elderly district. Rebase the demographic multiplier once.
            var seniorFactor = Keep(share) > 0 ? Keep(old) / Keep(share) : 1;
            return ages with
            {
                Children = local ? children : ages.Children - children,
                WorkingAge = local ? working : ages.WorkingAge - working,
                Seniors = local ? seniors : ages.Seniors - seniors,
                Bands = ages.Bands is { } bands ? [.. bands.Select((n, i) => n * Portion(i))] : null,
                YearCohorts = ages.YearCohorts is { } years ? [.. years.Select((n, i) => n * Portion(i / 6))] : null,
                Turned15 = ages.Turned15 * Keep(young),
                Turned65 = ages.Turned65 * Keep(active),
                ChildRemainder = ages.ChildRemainder * Keep(young),
                SeniorRemainder = ages.SeniorRemainder * Keep(old),
                InitialSeniorShare = Math.Clamp(ages.InitialSeniorShare * seniorFactor, .000001, 1)
            };
        }
        return (Part(false), Part(true));
    }

    internal static PensionAllocation Divide(AgeStructure ages, long people, double births, double deaths,
        PensionAccounts? closed, double retirement, double localCoverage, double otherCoverage,
        double inward, double outward)
    {
        var (remaining, local) = SplitAges(ages, people, births, deaths);
        if (closed is not { Beneficiaries: > 0 }) return new(remaining, local, null, null);
        var total = ages.Children + ages.Seniors + ages.WorkingAge;
        double[] Pool(AgeStructure population)
        {
            var early = population.WorkingAge * .06;
            var older = population.Seniors * .35;
            if (population.Bands is { Length: 18 } bands)
            {
                early = 0;
                for (var i = 9; i < 13; i++)
                    early += bands[i] * Math.Clamp(i + 1 - retirement / 5, 0, 1);
                older = Math.Min(population.Seniors, bands[15] + bands[16] + bands[17]);
            }
            // Survivors and early disability awards can precede retirement.
            return [early + .014 * population.WorkingAge, population.Seniors - older, older];
        }
        var here = Pool(local);
        var there = Pool(remaining);
        var combined = here.Sum() + there.Sum();
        var fraction = combined > 0 ? here.Sum() / combined : people / (double)Math.Max(1, total);
        var roll = closed.Beneficiaries;
        var recipients = Math.Clamp((long)Math.Round(roll * fraction), Math.Max(0, roll - Math.Max(0, total - people)),
            Math.Min(roll, Math.Max(people, roll - total + people)));
        static (long ShortService, long Standard, long Extended, double Years) Insurance(long n, double coverage, int band)
        {
            // Three contribution histories, centred on 10, 23 and 38 years.
            // Short careers include disability and periods out of employment.
            var density = Math.Clamp(coverage - (band == 0 ? .12 : band == 2 ? .05 : 0), .1, .97);
            var first = (long)Math.Round(n * Math.Pow(1 - density, 2));
            var last = Math.Min(n - first, (long)Math.Round(n * density * density));
            var middle = n - first - last;
            return (first, middle, last, first * 10d + middle * 23d + last * 38d);
        }
        static ImmutableArray<PensionCohort> Cohorts(double[] pool, long count, double density, double away)
        {
            var people = 0L;
            var sum = pool.Sum();
            var parts = ImmutableArray.CreateBuilder<PensionCohort>(3);
            double cumulative = 0;
            for (int i = 0; i < 3; i++)
            {
                cumulative += pool[i];
                var through = i == 2 ? count : sum > 0 ? (long)Math.Round(count * cumulative / sum) : 0;
                var n = through - people;
                people = through;
                var (brief, medium, extended, years) = Insurance(n, density, i);
                // The residence-based floor is independent of credited years.
                var cost = .35 * n + .65 * years / 38;
                parts.Add(new(i switch { 0 => "early", 1 => "regular", _ => "older" }, brief, medium, extended,
                    years, years * Math.Clamp(away, 0, 1), cost));
            }
            return parts.MoveToImmutable();
        }
        var incoming = Cohorts(here, recipients, localCoverage, inward);
        var retained = Cohorts(there, roll - recipients, otherCoverage, outward);
        var expense = incoming.Sum(c => c.Monthly) + retained.Sum(c => c.Monthly);
        var units = closed.Payments / expense;
        var claims = incoming.Select(c => c with { Monthly = c.Monthly * units }).ToImmutableArray();
        var transfer = new PensionDivision(claims, roll - recipients, closed.Payments,
            Math.Max(0, closed.Payments - claims.Sum(c => c.Monthly)),
            incoming.Sum(c => c.YearsElsewhere) * .65 / 38 * units,
            retained.Sum(c => c.YearsElsewhere) * .65 / 38 * units);
        return new(remaining, local, transfer, new((double)recipients / roll, incoming.Sum(c => c.Monthly) / expense));
    }
}
