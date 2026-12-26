using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FloatingVotersRequireGenuineBallotChoiceAndOpenCompetition()
    {
        var field = RegimeCountry("CZE").Politics!.Parties.Where(p => p.Admitted).Take(3).ToArray();
        Assert.Equal(3, field.Length);
        static double Reach(PoliticalParty[] field, double freedom = 83, double young = .19, string method = "D’Hondt") =>
            FloatingVoters.Reach(field, [50, 30, 20], freedom, young, method);
        Assert.Equal(0, Reach(field, 28));
        Assert.Equal(0, Reach(field, method: "Appointed commission"));
        Assert.Equal(0, Reach([field[0], field[1], field[2] with { Admitted = false }]));
        var open = Reach(field);
        Assert.True(open > 0);
        Assert.True(Reach(field, young: .27) > open);
        Assert.True(Reach(field, method: "Plurality") < open);
        Assert.True(Reach([.. field.Select(p => p with { Loyalty = 95 })]) < open);
        Assert.True(Reach([.. field.Select(p => p with { Loyalty = 15 })]) > open);
    }

    [Fact]
    public void FloatingVotersRespectGeographyAndPreserveSupportAcrossOnlyEligibleParties()
    {
        (double Base, double Home, double Share)[] weights =
            [(18, 30, 64), (12, -9, 25), (16, 20, 10), (30, 24, 1), (12, -20, 0)];
        double[] contacts = [8, 5, 0, 1, 0];
        var retained = weights.ToArray();
        FloatingVoters.Distribute(weights, contacts, 0, 12, 35);
        Assert.Equal(retained, weights);
        FloatingVoters.Distribute(weights, contacts, .14, 12, 80);
        Assert.Equal(100, weights.Sum(w => w.Share), 12);
        Assert.True(weights[0].Share < 64);
        Assert.True(weights[1].Share > 25);
        Assert.Equal(retained[2], weights[2]);
        Assert.True(weights[3].Share > 1);
        Assert.Equal(retained[4], weights[4]);
        Assert.True(weights[0].Share > weights[1].Share);
        Assert.Equal(retained.Select(t => (t.Base, t.Home)), weights.Select(t => (t.Base, t.Home)));
        var undecided = retained.ToArray();
        FloatingVoters.Distribute(undecided, contacts, .14, 27, 80);
        Assert.True(undecided[0].Share < weights[0].Share);
        FloatingVoters.Distribute(weights, new double[5], .14, 27, 80);
        Assert.All(weights, w => Assert.True(double.IsFinite(w.Share)));
    }
}
