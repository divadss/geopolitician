using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static PoliticalParty[] PreferenceParties(int count)
    {
        var first = RegimeCountry("FRA").Politics!.Parties[0];
        return Enumerable.Range(0, count).Select(i =>
        {
            var x = i == 0 ? 8 : 92;
            return first with
            {
                Id = $"List-{i}",
                Admitted = true,
                Organization = first.Organization! with { ListPartner = null, Bloc = null },
                Program = new(x, 100 - x, 100 - x, x, x, x, x, x, x, x, x, x)
            };
        }).ToArray();
    }

    [Fact]
    public void DistrictRunoffUsesRegisteredElectorsAndCanQualifySeveralLists()
    {
        var law = Scenario.Countries.Single(c => c.Id == "FRA").Charter!.Representation!.Runoff!;
        Assert.False(law.Decisive(50, 100, 95));
        Assert.False(law.Decisive(60, 100, 40));
        Assert.True(law.Decisive(62.5, 100, 40));
        var parties = PreferenceParties(4);
        var count = new DistrictPreferences(parties, false, law);
        double[] votes = [40, 30, 18, 12];
        Assert.Equal(0, count.Winner(votes, 80));
        Assert.Equal(1, count.Winner(votes, 50));
        // A first-round qualifier is not eliminated again in a runoff.
        // On a ranked ballot, the same voter may use a third preference.
        Assert.Equal(1, new DistrictPreferences(parties, false, null).Winner(votes, 80));
        Assert.Equal([40d, 30d, 18d, 12d], votes);
    }

    [Fact]
    public void DistrictRunoffHonoursInclusiveThresholdOnlyUnderTheEnactingLaw()
    {
        var law = Scenario.Countries.Single(c => c.Id == "IRN").Charter!.Representation!.Runoff!;
        var parties = PreferenceParties(5);
        var count = new DistrictPreferences(parties, false, law);
        Assert.Equal(0, count.Winner([25, 24, 21, 17, 13], 75));
        Assert.Equal(1, count.Winner([24.9, 24.1, 21, 17, 13], 75));
        Assert.Equal(1, new DistrictPreferences(parties, false, new()).Winner([25, 24, 21, 17, 13], 75));
        var charter = Scenario.Countries.Single(c => c.Id == "IRN").Charter!;
        var incompatible = charter with { Representation = charter.Representation! with { Method = "Plurality" } };
        Assert.Throws<InvalidDataException>(() => incompatible.Representation!.Validate("TEMP", incompatible));
    }

    [Fact]
    public void DistrictPreferencesReuseBuffersWithoutCarryingOverPreferencesOrSeats()
    {
        var parties = PreferenceParties(4);
        var count = new DistrictPreferences(parties, false, null);
        var weights = parties.ToDictionary(p => p.Id, _ => 25d);
        var now = new DateOnly(2155, 5, 15);
        var one = count.Count(weights, 25, "island", now, 70, 70_000, 5);
        Assert.Equal(25, one.Values.Sum());
        Assert.True(one.Count >= 2);
        Assert.Equal(25, count.Count(weights, 25, "island", now, 0, 0, 5)["vacant"]);
        var fresh = count.Count(new() { [parties[1].Id] = 100 }, 8, "capital", now, 80, 48_000, 4);
        Assert.Equal(8, Assert.Single(fresh).Value);
        Assert.Equal(one, count.Count(weights, 25, "island", now, 70, 70_000, 5));
        Assert.All(weights.Values, w => Assert.Equal(25, w));
    }

    [Fact]
    public void RegionalVotingApportionmentPreservesRemaindersAndBreaksTiesByIdentifier()
    {
        var equal = new Dictionary<string, double> { ["Z"] = 1, ["A"] = 1, ["B"] = 1 };
        Assert.Equal(new Dictionary<string, long> { ["Z"] = 3, ["A"] = 4, ["B"] = 4 },
            RegionalVoting.Apportion(equal, 11));
        Assert.Empty(RegionalVoting.Apportion(equal, 0));
        Assert.Empty(RegionalVoting.Apportion(new() { ["A"] = 0 }, 81));
        var random = new Random(87);
        foreach (var size in new[] { 1, 2, 8, 41, 126 })
        {
            var votes = Enumerable.Range(0, size).ToDictionary(i => $"List-{i}", _ => (double)random.Next(1, 1000));
            foreach (var total in new[] { 1L, 3, 151, 2_500_000, 7_000_000_000 })
            {
                var sum = votes.Values.Sum();
                var ideal = votes.ToDictionary(v => v.Key, v => total * v.Value / sum);
                var expected = ideal.ToDictionary(v => v.Key, v => (long)Math.Floor(v.Value));
                var left = (int)(total - expected.Values.Sum());
                foreach (var v in ideal.OrderByDescending(x => x.Value % 1).ThenBy(x => x.Key, StringComparer.Ordinal).Take(left))
                    expected[v.Key]++;
                var result = RegionalVoting.Apportion(votes, total);
                Assert.Equal(total, result.Values.Sum());
                Assert.Equal(expected.Where(x => x.Value > 0).ToDictionary(), result);
                Assert.Equal(result, RegionalVoting.Apportion(votes.Reverse().ToDictionary(), total));
            }
        }
    }

    [Fact]
    public void CorrectiveSeatsProtectOnlyAQualifiedWinnerAndExpireAtTheNextElection()
    {
        var seats = new Dictionary<string, int> { ["A"] = 31, ["B"] = 34 };
        PoliticalBallots.CorrectMajority(new() { ["A"] = 49, ["B"] = 49, ["C"] = 2 }, seats);
        Assert.Equal(31, seats["A"]);
        PoliticalBallots.CorrectMajority(new() { ["A"] = 49, ["B"] = 48, ["C"] = 3 }, seats);
        Assert.Equal(35, seats["A"]);
        Assert.Equal(34, seats["B"]);
        var house = new AssemblyState(new(2090, 1, 1), seats) { CorrectiveSeats = 4 };
        Assert.Equal(69, PoliticalBallots.Occupied(house));
        Assert.Equal(65, PoliticalBallots.OrdinarySize(house, null));
        Assert.Equal(85, PoliticalBallots.OrdinarySize(house, new(Seats: 85)));
        var multi = new Dictionary<string, int> { ["A"] = 29, ["B"] = 30, ["C"] = 6 };
        PoliticalBallots.CorrectMajority(new() { ["A"] = 49, ["B"] = 48, ["C"] = 3 }, multi);
        Assert.Equal(29, multi["A"]);
        PoliticalBallots.CorrectMajority(new() { ["A"] = 51, ["B"] = 46, ["C"] = 3 }, multi);
        Assert.Equal(37, multi["A"]);
        Assert.True(Scenario.Countries.Single(c => c.Id == "MLT").Charter!.Representation!.MajorityCorrection);
        Assert.False(Scenario.Countries.Single(c => c.Id == "IRL").Charter!.Representation!.MajorityCorrection);
    }
}
