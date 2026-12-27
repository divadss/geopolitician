using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("IRL", 42, 166)]
    [InlineData("MLT", 13, 65)]
    public void TransferableDistrictsPoolLocalBallotsAndPreserveEachOrdinaryMandate(string id, int districts, int size)
    {
        var c = RegimeCountry(id);
        var life = c.Politics!;
        var definition = life.WithParties(Scenario.Countries.Single(d => d.Id == id));
        var assembly = c.Assembly!;
        var boundaries = definition.Assembly!.Map!.Transferable!;
        var sizes = boundaries.Magnitudes.Values.SelectMany(x => x).ToArray();
        Assert.Equal(districts, sizes.Length);
        Assert.Equal(size, sizes.Sum());
        if (id == "IRL")
        {
            Assert.Equal(16, sizes.Count(n => n == 3));
            Assert.Equal(12, sizes.Count(n => n == 4));
            Assert.Equal(14, sizes.Count(n => n == 5));
        }
        else Assert.All(sizes, n => Assert.Equal(5, n));
        var (seats, ballots) = PoliticalBallots.Count(definition, assembly, life, c.NextElection, false);
        Assert.Equal(life.Regions.Length, ballots.Count);
        Assert.Equal(size, ballots.Sum(b => b.Seats?.Values.Sum() ?? 0));
        Assert.All(ballots, b =>
        {
            Assert.Equal(SeatTier.Transferable, b.Tier);
            Assert.Equal(boundaries.Magnitudes[b.DistrictRegion ?? b.RegionId], b.DistrictSizes);
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
            if (b.DistrictRegion != null)
            {
                Assert.Equal(boundaries.Within![b.RegionId], b.DistrictRegion);
                Assert.Null(b.Seats);
            }
            else Assert.Equal(boundaries.Magnitudes[b.RegionId].Sum(), b.Seats!.Values.Sum());
        });
        if (boundaries.Independent is { } local)
        {
            var votes = ballots.Sum(b => b.Votes.GetValueOrDefault(local));
            Assert.InRange(votes * 100d / ballots.Sum(b => b.Turnout), 2, 15);
            Assert.True(ballots.Select(b => b.Votes[local] * 100d / b.Turnout).Distinct().Count() > 5);
            Assert.Equal(size, seats.Values.Sum());
            Assert.Equal("IE-KK", ballots.Single(b => b.RegionId == "IE-CW").DistrictRegion);
            Assert.Equal(5, ballots.Single(b => b.RegionId == "IE-KK").Seats!.Values.Sum());
            Assert.Equal(47, ballots.Single(b => b.RegionId == "IRL-5574").Seats!.Values.Sum());
        }
        var repeat = PoliticalBallots.Count(definition, assembly, life, c.NextElection, false);
        Assert.Equal(seats, repeat.Seats);
        var silent = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 0 })] };
        var empty = PoliticalBallots.Count(definition, assembly, silent, c.NextElection, false);
        Assert.Equal(size, empty.Seats["vacant"]);
        Assert.Single(empty.Seats);
    }

    [Fact]
    public void TransferableDistrictsExpireWhenAConstituencyOrVotingActIsReplaced()
    {
        var c = RegimeCountry("IRL");
        var life = c.Politics!;
        var country = life.WithParties(Scenario.Countries.Single(d => d.Id == c.Id));
        var map = country.Assembly!.Map!;
        var plan = map.Transferable!;
        Assert.True(plan.Applies(life.System, life.Regions, 166));
        var moved = life.Regions.SetItem(0, life.Regions[0] with { Id = "new-territory" });
        Assert.False(plan.Applies(life.System, moved, 166));
        Assert.False(plan.Applies(life.System, life.Regions, 150));
        Assert.False(plan.Applies(life.System with { Method = "Plurality" }, life.Regions, 166));
        Assert.False(plan.Applies(life.System with { Act = new(Method: "Transferable vote") }, life.Regions, 166));
        var (ordinary, ballots) = PoliticalBallots.Count(country, c.Assembly!, life with { Regions = moved }, c.NextElection, false);
        Assert.Equal(166, ordinary.Values.Sum());
        Assert.All(ballots, b => Assert.Equal(SeatTier.Transferable, b.Tier));
        Assert.Contains(ballots, b => b.RegionId == "new-territory");
        var revised = life with { System = life.System with { Method = "Plurality" } };
        var replacement = PoliticalBallots.Count(country, c.Assembly!, revised, c.NextElection, false);
        Assert.All(replacement.Ballots, b =>
        {
            Assert.NotEqual(SeatTier.Transferable, b.Tier);
            Assert.Null(b.DistrictSizes);
        });
        void Invalid(TransferableDistricts invalid) =>
            Assert.Throws<InvalidDataException>(() => (map with { Transferable = invalid }).Validate(country));
        Invalid(plan with { Within = null });
        Invalid(plan with { Independent = "IE10" });
        Invalid(plan with { IndependentPercent = double.NaN });
        Invalid(plan with { Within = new Dictionary<string, string>(plan.Within!) { ["IE-CW"] = "IE-CW" } });
        Invalid(plan with { Magnitudes = new Dictionary<string, int[]>(plan.Magnitudes) { ["IE-KK"] = [5, 0] } });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TransferableBoundariesAdaptToChangedTerritoriesWithoutReservingIndependentSeats(bool annex)
    {
        var c = RegimeCountry("IRL");
        var life = c.Politics!;
        var country = life.WithParties(Scenario.Countries.Single(d => d.Id == c.Id));
        var plan = country.Assembly!.Map!.Transferable!;
        var dublin = life.Regions.Single(r => r.Id == "IRL-5574");
        var tiny = dublin with { Id = "added", Eligible = 110, Turnout = 66 };
        var geography = country.Regions.Single(r => r.Id == dublin.Id);
        country = country with { Regions = country.Regions.Add(geography with { Id = tiny.Id }) };
        life = life with { Regions = annex ? life.Regions.Add(tiny) : life.Regions.Remove(dublin) };
        var adjusted = PreferenceBoundaries.For(country, life, plan, 166)!;
        Assert.True(adjusted.Applies(life.System, life.Regions, 166));
        Assert.Equal(plan.Magnitudes.Values.SelectMany(n => n).Order(),
            adjusted.Magnitudes.Values.SelectMany(n => n).Order());
        if (annex) Assert.Equal(dublin.Id, adjusted.Within![tiny.Id]);
        else Assert.DoesNotContain(dublin.Id, adjusted.Magnitudes.Keys);
        var (seats, ballots) = PoliticalBallots.Count(country, c.Assembly!, life, c.NextElection, false);
        Assert.Equal(166, seats.Values.Sum());
        Assert.Equal(166, ballots.Sum(b => b.Seats?.Values.Sum() ?? 0));
        Assert.Equal(life.Regions.Length, ballots.Count);
        Assert.All(ballots, b =>
        {
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
            Assert.Equal(adjusted.Magnitudes[b.DistrictRegion ?? b.RegionId], b.DistrictSizes);
        });
        Assert.True(ballots.Sum(b => b.Votes.GetValueOrDefault(plan.Independent!)) > 0);
        var empty = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 0 })] };
        var silent = PoliticalBallots.Count(country, c.Assembly!, empty, c.NextElection, false);
        Assert.Equal(166, Assert.Single(silent.Seats).Value);
        Assert.True(silent.Seats.ContainsKey("vacant"));
    }

    [Fact]
    public void TransferableCandidateBuffersDoNotDuplicateSeatsOrCarryOverAResult()
    {
        var parties = PreferenceParties(5);
        var engine = new DistrictPreferences(parties, false, null, "local");
        var model = new Random(93);
        var date = new DateOnly(2002, 6, 12);
        for (var n = 0; n < 180; n++)
        {
            var sizes = Enumerable.Range(0, model.Next(1, 15)).Select(_ => model.Next(3, 6)).ToArray();
            var votes = parties.ToDictionary(p => p.Id, _ => (double)model.Next(0, 1000));
            votes["local"] = model.Next(1, 4000);
            var expected = sizes.Sum();
            var seats = engine.Count(votes, expected, "district", date, 70, 120_000, 4, sizes: sizes);
            Assert.Equal(expected, seats.Values.Sum());
            Assert.DoesNotContain("vacant", seats.Keys);
            Assert.All(seats, pair => Assert.True(pair.Value > 0 && votes[pair.Key] > 0));
            var unanimous = engine.Count(new() { ["local"] = 100 }, expected, "district", date, 60, 120_000, 4, sizes: sizes);
            Assert.Equal(expected, Assert.Single(unanimous).Value);
            Assert.Equal(seats, engine.Count(votes, expected, "district", date, 70, 120_000, 4, sizes: sizes));
        }
    }
}
