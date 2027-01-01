using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CreditChangesReachTheNextSettlementWithoutRewritingPreviousAccounts()
    {
        var engine = new WorldEngine(Scenario);
        var basis = February.Value;
        while (basis.Date.AddDays(1).Day != 1) basis = engine.Advance(basis, true);
        var control = engine.Advance(basis, true);
        var rules = new InterventionPolicy(true, 1, []);
        InterventionPlan Apply(WorldState state, string country, string metric, int direction) =>
            engine.Intervene(state, new(Guid.NewGuid(), Guid.NewGuid(), country, metric, 100, direction, 1), rules);
        static CountryState Country(WorldState state, string id) => state.Countries.Single(c => c.Id == id);
        static RegionState Prague(WorldState state) => state.Regions.Single(r => r.Id == "CZ-10");

        string[] scores = ["stability", "competition", "loyalty", "reform", "livingStandard", "attractiveness", "health", "waterStress"];
        var changed = basis;
        foreach (var name in scores)
        {
            changed = Apply(changed, "CZE", name, 1).World;
            changed = Apply(changed, "USA", name, -1).World;
        }
        changed = Apply(changed, "CZE", "employment", 1).World;
        changed = Apply(changed, "USA", "unemployment", 1).World;
        Assert.Equal(Prague(basis).Accounts, Prague(changed).Accounts);
        Assert.Equal(Prague(basis).Community!.Water, Prague(changed).Community!.Water);
        Assert.Equal(Prague(basis).PublicServices, Prague(changed).PublicServices);
        Assert.Equal(Country(basis, "CZE").IncomeTaxCollected, Country(changed, "CZE").IncomeTaxCollected);
        var power = Country(changed, "CZE").Politics!.Power;
        Assert.Equal(power.Loyalty, power.Blocs.Sum(b => b.Loyalty * b.Influence) / 100, 8);
        Assert.Equal(power.Competition, Country(changed, "CZE").Institutions!.Practice.Axes.Competition);

        // In very small districts 100 credits are worth less than one visit.
        // Neither the positive nor the negative direction may lose the fraction.
        changed = Apply(changed, "TUV", "health", 1).World;
        changed = Apply(changed, "PLW", "health", -1).World;
        var settled = engine.Advance(changed, true);
        foreach (var (id, sign) in new[] { ("TUV", 1), ("PLW", -1) })
        {
            var regions = Scenario.Countries.Single(c => c.Id == id).Regions.Select(r => r.Id).ToHashSet();
            foreach (var region in settled.Regions.Where(r => regions.Contains(r.Id)))
            {
                var report = region.PublicServices!.Healthcare!;
                var before = control.Regions.Single(r => r.Id == region.Id).PublicServices!.Healthcare!;
                Assert.Equal(before.ResidentTreatments, report.ResidentTreatments);
                Assert.True(sign * report.Capacity.EfficiencyRemainder > 0);
            }
        }
        foreach (var (id, sign) in new[] { ("CZE", 1), ("USA", -1) })
        {
            foreach (var name in scores.Append("employment"))
            {
                double Read(WorldState w) => Apply(w, id, name, sign).Receipt.Changes.First(x => x.Metric == name).Before;
                var baseline = Read(control);
                var actual = Read(settled);
                Assert.True(sign * (actual - baseline) > 0, $"{id}/{name} {baseline} -> {actual}");
            }
            var previous = Country(control, id);
            var revised = Country(settled, id);
            Assert.True(sign * (revised.IncomeTaxCollected - previous.IncomeTaxCollected) > 0);
            Assert.True(sign * (revised.EconomyReport!.Labour.Unemployed - previous.EconomyReport!.Labour.Unemployed) < 0);
        }
        var care = Prague(settled).PublicServices!.Healthcare!;
        Assert.InRange(care.CareProvided, 0, care.Capacity.UsableUnits);
        Assert.Equal(Prague(control).PublicServices!.Healthcare!.Capacity.StaffFte, care.Capacity.StaffFte, 6);
        // The extra care goes to districts with unmet demand. A saturated
        // district does not acquire spare capacity from a national increase.
        Assert.Equal(0, care.Capacity.EfficiencyChange);
        Assert.Contains(settled.Regions, r => r.PublicServices?.Healthcare?.Capacity.EfficiencyChange > 0);
        Assert.Contains(settled.Regions, r => r.PublicServices?.Healthcare?.Capacity.EfficiencyChange < 0);
    }

    [Theory]
    [InlineData(124, 66, 141, 71)]
    [InlineData(11, 7, 9, 7)]
    [InlineData(4320, 2746, 5093, 2597)]
    [InlineData(4500, 3500, 3000, 4000)]
    public void CoverageCreditsRoundOnceAndCarryFractionalPlacesInEitherDirection(
        int demand, int funded, int physical, int staff)
    {
        var baseline = new ServiceCapacity(demand, funded, physical, staff, 1, 150);
        const double change = 1d / 1500;
        ServiceCapacity? added = null, removed = null;
        long delivered = 0;
        for (var period = 1; period <= 120; period++)
        {
            added = PublicServiceModel.WithEfficiency(baseline, change, added);
            removed = PublicServiceModel.WithEfficiency(baseline, -change, removed);
            var extra = added.UsableUnits - baseline.UsableUnits;
            Assert.Equal(extra, baseline.UsableUnits - removed.UsableUnits);
            Assert.Equal(baseline.StaffFte, added.StaffFte);
            Assert.Equal(baseline.MonthlyAppropriation, removed.MonthlyAppropriation);
            Assert.InRange(added.EfficiencyRemainder, -.5, .5);
            delivered += extra;
            Assert.Equal(period * demand * change, delivered + added.EfficiencyRemainder, 8);
        }
        Assert.True(delivered > 0);
        Assert.Same(baseline, PublicServiceModel.WithEfficiency(baseline, 0, added));
    }

    [Fact]
    public void UnfundedOrClosedServicesCannotBuildUpCreditForFutureTreatment()
    {
        var baseline = new ServiceCapacity(100, 8, 10, 4, 2, 20);
        var previous = PublicServiceModel.WithEfficiency(baseline, .003, null);
        Assert.Equal(0.3, previous.EfficiencyRemainder, 8);
        foreach (var closed in new[] { baseline with { StaffFte = 0 }, baseline with { FundedUnits = 0 }, baseline with { PhysicalUnits = 0 } })
        {
            var frozen = PublicServiceModel.WithEfficiency(closed, .5, previous);
            Assert.Equal(0, frozen.UsableUnits);
            Assert.Equal(previous.EfficiencyRemainder, frozen.EfficiencyRemainder);
        }
        Assert.Equal(2 * baseline.UsableUnits, PublicServiceModel.WithEfficiency(baseline, 1, null).UsableUnits);
        Assert.Equal(0, PublicServiceModel.WithEfficiency(baseline, -1, null).UsableUnits);
    }

    [Fact]
    public void InterestCreditsRequireAnIndependentMonetaryMandateOnTheDecisionDate()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var rules = new InterventionPolicy(true, 1, []);
        InterventionPlan Change(WorldState state, string id) =>
            engine.Intervene(state, new(Guid.NewGuid(), Guid.NewGuid(), id, "interest", 100, 1, 1), rules);

        foreach (var id in new[] { "PLW", "TUV", "KIR", "DEU", "MCO", "VAT", "SMR", "AND", "PAN", "LIE" })
        {
            Assert.False(InterventionMarket.CanSetPolicyRate(Scenario, world, id));
            Assert.Throws<InvalidOperationException>(() => Change(world, id));
        }

        // Importing another country's banknotes differs from maintaining an
        // exchange-rate band with an independent central bank.
        foreach (var id in new[] { "CZE", "DNK", "AUS", "USA", "SAU", "CHE" })
        {
            Assert.True(InterventionMarket.CanSetPolicyRate(Scenario, world, id));
            var rate = Change(world, id).Receipt.Changes.Single(c => c.Metric == "interest");
            Assert.True(rate.After > rate.Before);
        }

        var issued = Change(world, "AUS").World;
        var australian = issued.Currencies.Single(c => c.Id == "AUD").PolicyRate;
        foreach (var id in new[] { "KIR", "TUV" })
        {
            var code = Scenario.Countries.Single(c => c.Id == id).CurrencyId;
            Assert.Equal(australian, issued.Currencies.Single(c => c.Id == code).PolicyRate);
        }
        Assert.Equal(world.Currencies.Single(c => c.Id == "NZD").PolicyRate, issued.Currencies.Single(c => c.Id == "NZD").PolicyRate);
        var offer = GovernmentMarket.Offers(Scenario, world, StatePrices.Prepare(Scenario, engine.Create()), "TUV").Single();
        var job = offer.Offices.Single(j => j.Role == GovernmentMarket.Executive);
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), offer.Country, job.Role, offer.Term, offer.Form,
            job.Party, job.Credits, 1);
        var protectedMember = engine.Appoint(world, new(order, Guid.NewGuid(), world.Date));
        Assert.False(InterventionMarket.CanSetPolicyRate(Scenario, protectedMember, "AUS"));
        Assert.Throws<InvalidOperationException>(() => Change(protectedMember, "AUS"));

        var ownRate = Change(world, "USA").World;
        var dollar = ownRate.Currencies.Single(c => c.Id == "USD");
        var balboa = ownRate.Currencies.Single(c => c.Id == "PAB");
        Assert.Equal(dollar.PolicyRate, balboa.PolicyRate);
        Assert.Equal(dollar.TransmittedRate, balboa.TransmittedRate);
        Assert.Equal(0, world.Countries.Single(c => c.Id == "PAN").EconomyReport!.External.InterventionUsd);
        Assert.Equal(0, world.Countries.Single(c => c.Id == "LIE").EconomyReport!.External.InterventionUsd);
        Assert.NotEqual(0, world.Countries.Single(c => c.Id == "CHE").EconomyReport!.External.InterventionUsd);
        // An ordinary peg alone confers no right to control the anchor rate.
        var conventional = Scenario with
        {
            Currencies = [.. Scenario.Currencies.Select(c => c.Id == "PAB" ? c with { Peg = new("USD", 1) } : c)]
        };
        Assert.True(InterventionMarket.CanSetPolicyRate(conventional, world, "PAN"));
        // A genuine union with a vote for each member has no unilateral issuer.
        var joint = Scenario with { MonetaryMandates = null };
        Assert.False(InterventionMarket.CanSetPolicyRate(joint, world, "CHE"));
        Assert.False(InterventionMarket.CanSetPolicyRate(joint, world, "LIE"));
        Assert.Equal(world.Currencies.Single(c => c.Id == "SAR").PolicyRate,
            ownRate.Currencies.Single(c => c.Id == "SAR").PolicyRate);
        var members = world.Europe!.Countries.ToDictionary();
        var adoption = world.Date.AddDays(1);
        members["GRC"] = members["GRC"] with { Euro = true, EuroSince = adoption, EuroRatio = 340.75 };
        var scheduled = world with { Europe = world.Europe with { Countries = members } };
        Assert.True(InterventionMarket.CanSetPolicyRate(Scenario, scheduled, "GRC"));
        var converted = scheduled with { Date = adoption };
        Assert.False(InterventionMarket.CanSetPolicyRate(Scenario, converted, "GRC"));
        Assert.Throws<InvalidOperationException>(() => Change(converted, "GRC"));
        var independent = converted with { Europe = world.Europe };
        Assert.True(InterventionMarket.CanSetPolicyRate(Scenario, independent, "GRC"));
    }

    [Fact]
    public void OneOffChangesToScoresDecayAtTheBoundariesOfTheIndex()
    {
        var shift = 8d;
        for (var month = 0; month < 6; month++) shift = InterventionMarket.Residual(shift, 60);
        Assert.Equal(4, shift, 8);
        Assert.Equal(0, InterventionMarket.Residual(shift, 100));
        Assert.Equal(0, InterventionMarket.Residual(-shift, 0));
        Assert.Equal(-.05, InterventionMarket.Residual(-shift, .05, 1));
    }
}
