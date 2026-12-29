using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("GHA")]
    [InlineData("POL")]
    public void RolloverExposureExcludesOfficialAndAlreadyRetiredExternalClaims(string id)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        var report = c.EconomyReport!;
        var book = report.Treasury with
        {
            ShortBonds = 50,
            MediumBonds = 60,
            LongBonds = 0,
            ForeignHeld = 90,
            FundBalance = 10
        };
        var loans = BondMaturities.Close(null, book, 1) with { Official = new(0, 60, 0) };
        var payer = c with { EconomyReport = report with { Treasury = book }, Maturities = loans };
        Assert.Equal(20, FundingCycle.ExternalRollover(payer), 9);
        var retired = payer with { EconomyReport = report with { Treasury = book with { ForeignHeld = 70 } } };
        Assert.Equal(0, FundingCycle.ExternalRollover(retired));

        var bonds = book with { ShortBonds = 0, MediumBonds = 0, LongBonds = 120, FundBalance = 0, ForeignHeld = 60 };
        var deferred = BondMaturities.Close(null, bonds, 1) with
        {
            LongTerm = ImmutableArray.CreateRange(Enumerable.Repeat(0d, 180)).SetItem(12, 120)
        };
        var later = payer with { EconomyReport = report with { Treasury = bonds }, Maturities = deferred };
        Assert.Equal(0, FundingCycle.ExternalRollover(later));
        var proposed = deferred.LongTerm.SetItem(12, 60).SetItem(11, 60);
        var near = later with { Maturities = deferred with { LongTerm = proposed } };
        Assert.Equal(30, FundingCycle.ExternalRollover(near), 9);
        Assert.Equal(0, FundingCycle.ExternalRollover(later));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("NPL")]
    public void ACommonSqueezeReachesExposedBanksAndLeavesUnexposedBorrowersAlone(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var report = c.EconomyReport!;
        var institutions = c.Institutions!;
        var practice = institutions.Practice;
        var borrower = c with
        {
            EconomyReport = report with
            {
                Treasury = report.Treasury with { ForeignHeld = 0, FundBalance = 0 },
                Funding = new(.8, 0, 0, 0)
            },
            Institutions = institutions with
            {
                Practice = practice with { Axes = practice.Axes with { InternationalOpenness = 0 } }
            }
        };
        FundingConditions Close(double funding, bool shock, double partner = 0) =>
            FundingCycle.Close(borrower, 100, partner, shock, 1, annualNominal: 1200, interbank: funding);
        var calm = Close(0, false);
        Assert.Equal(calm, Close(0, true));
        Assert.Equal(calm, Close(100, false));
        var partial = Close(25, true);
        var full = Close(100, true);
        Assert.True(calm.Stress < partial.Stress && partial.Stress < full.Stress);
        Assert.True(calm.Vulnerability > partial.Vulnerability && partial.Vulnerability > full.Vulnerability);
        Assert.Equal(full, Close(1000, true));
        Assert.Equal(calm, Close(0, true));
        Assert.Equal(.4, Close(0, false, .4).PartnerStress);
    }
}
