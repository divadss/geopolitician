using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ProductionRisks
{
    private static double Unit(double value) => Math.Clamp(value, 0, 1);

    // Principal remains on the original donor ledger. This is the matching debtor view,
    // with the same grace periods and amortisation as ClosePartnerships.
    internal static ExternalClaim Claim(string donor, DevelopmentProgram loan)
    {
        var bank = loan.Organization == "IBRD";
        var remaining = Math.Max(1, (bank ? 180 : 120) - loan.Months);
        return new(donor, "USD", loan.OutstandingUsd, remaining,
            loan.Months < (bank ? 36 : 24) ? 0 : loan.OutstandingUsd / remaining, loan.Arrears);
    }

    internal static ProductiveLinks Close(CountryState c, IReadOnlyDictionary<string, CountryState> opening,
        DateOnly date, ImmutableArray<ExternalClaim> claims)
    {
        var old = c.Progress?.Review?.Affairs?.Production;
        var e = c.EconomyReport!;
        var d = c.Development!;
        var output = Math.Max(.001, d.Observation.NominalOutputUsd);
        var scale = Math.Max(.001, e.External.ImportsUsd);
        var interrupted = 0d;
        var imported = 0d;
        var learning = 0d;
        var agreements = ImmutableArray.CreateBuilder<InputAgreement>();
        foreach (var s in e.Suppliers)
        {
            if (!opening.TryGetValue(s.Supplier, out var from) || from.Development == null) continue;
            var previous = old?.Contracts.FirstOrDefault(x => x.Supplier == s.Supplier);
            var active = previous?.Until > date;
            var volume = active ? previous!.Volume : s.OrderedUsd;
            var delivery = Unit(s.DeliveredUsd / Math.Max(.001, volume));
            var reliability = .85 * (previous?.Reliability ?? delivery) + .15 * delivery;
            // Machinery has a qualification period. A repeated reliable order locks in capacity.
            if (volume > 0 && s.DeliveredUsd > 0)
                agreements.Add(new(s.Supplier, active ? previous!.Until :
                    date.AddMonths(previous != null && reliability > .85 ? 36 : 6), volume, reliability));
            var upstream = from.Progress?.Review?.Affairs?.Production;
            interrupted += volume * ((1 - delivery) + delivery *
                (.46 * (upstream?.Disruption ?? 0) + .24 * (upstream?.Defaults ?? 0)));
            var gap = Math.Max(0, from.Development.Education - d.Education);
            learning += s.DeliveredUsd * gap;
            imported += s.DeliveredUsd * (.3 + gap);
        }
        foreach (var contract in old?.Contracts ?? [])
            if (contract.Until > date && !e.Suppliers.Any(s => s.Supplier == contract.Supplier))
                interrupted += contract.Volume;
        var shock = Unit(interrupted / scale);
        var disruption = .65 * (old?.Disruption ?? 0) + .35 * shock;
        var education = d.Education;
        var migrants = Unit(Math.Max(0, e.Labour.SkilledMigration) / Math.Max(1, e.Labour.Workforce) * 100);
        var absorption = education * (.5 + .5 * e.Labour.SkilledShare);
        var research = absorption * (Unit(learning / scale) + migrants +
            Unit(e.External.InvestmentInUsd / output) + education * .05);
        var knowledge = Unit(.995 * (old?.KnowHow ?? 0) + .005 * research);
        var reliance = Unit(imported / scale + .25 * (1 - d.InputCoverage)) * (1 - knowledge);

        var losses = e.Industries.Sum(b => Math.Max(0, -b.Profit));
        var value = Math.Max(.001, e.Industries.Sum(b => Math.Max(0, b.ValueAdded)));
        var exits = e.Industries.Sum(b => (double)b.Closed) / Math.Max(1, e.Industries.Sum(b => (double)b.Small + b.Medium + b.Large));
        var stress = NationalPlanning.Stress(e);
        var distressed = Unit(2 * losses / value + 5 * exits + disruption * .3);
        var restructuring = Unit(.85 * (old?.Reorganization ?? 0) + .15 * distressed * (1 - stress) * education);
        var failures = Unit(.7 * (old?.Defaults ?? 0) + .3 * distressed * (.25 + .75 * stress) - .08 * restructuring);
        var housing = e.Housing;
        var boom = e.Finance.CreditBoom && housing.MortgageBurden > .22 && housing.Price > 1;
        var fallen = opening[c.Id].EconomyReport?.Housing.Price > housing.Price * 1.005 || housing.Phase == "Correction";
        var excess = Unit((old?.HousingExcess ?? 0) * (fallen ? .8 : .985) + (boom ? .035 : 0));
        var correction = Unit(.8 * (old?.Correction ?? 0) + (fallen ? .2 * (old?.HousingExcess ?? 0) : 0));
        var hidden = Unit(.94 * (old?.Hidden ?? 0) + .06 *
            (.5 * (c.Politics?.Power.Corruption ?? 30) / 100 + .5 * (1 - (c.Society?.Administration ?? 50) / 100)));
        var owners = Math.Clamp(Livelihoods.Owners(c, output, date).Values.Sum(), 0, .6);
        var poor = e.Households.Groups.FirstOrDefault();
        var barrier = Unit(.35 * (1 - education) + .35 * (1 - d.Observation.Employment)
            + .2 * Unit(1 - (poor?.ReserveMonths ?? 0) / 3) + .1 * Unit(housing.RentBurden * 3));
        var due = claims.Sum(x => x.NextPrincipal * (x.Arrears > 0 ? 2 : 1));
        var refinancing = Unit(due / Math.Max(.001, e.External.LiquidUsd + .01 * output));
        return new(disruption, knowledge, reliance, failures, restructuring, excess, correction, hidden,
            owners, barrier, refinancing, agreements.ToImmutable());
    }
}
