using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NationalityAndMotherTongueOpenSeparatelyAndPreserveTotals()
    {
        var world = new WorldEngine(Scenario).Create();
        var districts = world.Regions.ToDictionary(r => r.Id, r => r.Communities!);
        Assert.Equal(3470, districts.Count);
        Assert.Equal(198, world.Countries.Length);
        foreach (var country in Scenario.Countries)
        {
            var report = world.Countries.Single(c => c.Id == country.Id).Communities!;
            Assert.NotEmpty(report.Law.Official);
            var people = country.Regions.Sum(x => x.Population);
            foreach (var region in country.Regions)
            {
                var d = districts[region.Id];
                Assert.Equal(1, d.Native.Sum(g => g.Share), 8);
                Assert.Equal(1, d.Nationalities.Sum(g => g.Share), 8);
                Assert.All(d.Learned, g => Assert.InRange(d.Native.Share(g.Name) + g.Share, 0, 1.00000001));
            }
            foreach (var g in report.Native)
                Assert.Equal(g.Share, country.Regions.Sum(r => r.Population * districts[r.Id].Native.Share(g.Name)) / people, 7);
            foreach (var g in report.Nationalities)
                Assert.Equal(g.Share, country.Regions.Sum(r => r.Population * districts[r.Id].Nationalities.Share(g.Name)) / people, 7);
        }
        // Constituent territories have their own population geography, even
        // though opening political and economic accounts are consolidated.
        Assert.Equal("SRB", districts["ME-06"].Authority);
        Assert.True(districts["ME-06"].Nationalities.Share("Černohorci") > .4);
        Assert.Equal("SDN", districts["SS-JG"].Authority);
        Assert.True(districts["SS-JG"].Native.Share("nuer") > .2);
        Assert.InRange(districts["IT-BZ"].Native.Share("němčina"), .65, .73);
        var canada = world.Countries.Single(c => c.Id == "CAN").Communities!;
        Assert.Equal(.234, canada.Native.Share("francouzština"), 7);
        Assert.Equal(.19, canada.Nationalities.Share("Québečané"), 7);
        Assert.InRange(districts["CA-QC"].Native.Share("francouzština"), .78, .85);
        Assert.True(districts["GRL"].Native.Share("grónština") > .8);
        Assert.True(districts["CN-XZ"].Nationalities.Share("Tibeťané") > .8);
        Assert.Equal("Švýcaři", districts["CH-TI"].Nationalities.Leading().Name);
        Assert.Equal("italština", districts["CH-TI"].Native.Leading().Name);
        Assert.Equal("francouzština", districts["CH-GE"].Native.Leading().Name);
    }

    [Fact]
    public void NationalityAndLanguageProfilesReflectRegionalEvidence()
    {
        var world = new WorldEngine(Scenario).Create();
        var rows = world.Regions.ToDictionary(r => r.Id, r => r.Communities!);
        Assert.InRange(rows["CZ-64"].Nationalities.Share("Moravané"), .16, .19);
        Assert.True(rows["CZ-64"].Native.Share("čeština") > .9);
        Assert.InRange(rows["SK-NI"].Nationalities.Share("Maďaři"), .25, .30);
        Assert.True(rows["UA-14"].Nationalities.Share("Ukrajinci") > .5);
        Assert.InRange(rows["UA-14"].Native.Share("ruština"), .70, .80);
        Assert.InRange(rows["HKG"].Native.Share("kantonština"), .86, .92);
        Assert.InRange(rows["IN-TN"].Native.Share("tamilština"), .85, .93);
        Assert.InRange(rows["CA-NU"].Native.Share("inuktitut"), .66, .76);
        Assert.InRange(rows["CA-NU"].Nationalities.Share("Inuité"), .80, .90);
        Assert.InRange(rows["CUW"].Native.Share("papiamento"), .77, .85);
        Assert.Equal("angličtina", rows["SXM"].Native.Leading().Name);
        Assert.Equal("balijština", rows["ID-BA"].Native.Leading().Name);
        Assert.True(rows["US-CA"].Native.Share("španělština") > 5 * rows["US-ME"].Native.Share("španělština"));
        foreach (var region in rows.Values)
        {
            Assert.Equal(region.Native.Length, region.Native.Select(g => g.Name).Distinct().Count());
            Assert.Equal(region.Nationalities.Length, region.Nationalities.Select(g => g.Name).Distinct().Count());
            Assert.All(region.Native.Concat(region.Nationalities), g => Assert.InRange(g.Share, 0, 1));
        }
    }

    [Fact]
    public void NationalityMigrationCombinesStayersArrivalsAndLearnedLanguagesOnce()
    {
        var host = new CommunityDistrict([new("X", 1)], [new("A", 1)], [], "home");
        var guest = new CommunityDistrict([new("Y", 1)], [new("B", 1)], [new("A", .5)], "other");
        var pool = new CommunityPopulation.Pool();
        pool.Add(guest, 25, true);
        pool.Add(guest, 15, true);
        var mixed = pool.Settle(host, 200);
        Assert.Equal(.2, mixed.Arrivals, 9);
        Assert.Equal(.2, mixed.Nationalities.Share("Y"), 9);
        Assert.Equal(.8, mixed.Native.Share("A"), 9);
        Assert.Equal(.1, mixed.Learned.Share("A"), 9);
        var children = CommunityPopulation.Cohort(mixed.Nationalities, "X", .005);
        Assert.InRange(children.Share("Y"), .199, .19999);
        Assert.Equal(1, children.Sum(x => x.Share), 10);
        Assert.Equal(.2, mixed.Native.Share("B"), 9);
        Assert.Equal(mixed.Native, CommunityPopulation.Cohort(mixed.Native, "A", 0));
    }

    [Fact]
    public void NationalityReturnsSelectExistingGroupsAndConserveResidents()
    {
        Assert.Equal(0, MigrationMarket.HomewardDemand(100000, 30000, .07, 0));
        Assert.Equal(0, MigrationMarket.HomewardDemand(100000, 30000, -.07, 1));
        Assert.Equal(0, MigrationMarket.HomewardDemand(100000, 2000, .07, 1));
        Assert.InRange(MigrationMarket.HomewardDemand(100000, 30000, .07, 1), 400, 600);
        var host = new CommunityDistrict([new("X", .8), new("Y", .2)], [new("A", .8), new("B", .2)], [], "host");
        var home = new CommunityDistrict([new("Y", 1)], [new("B", 1)], [], "home");
        var local = new[] { host, home };
        var snapshot = February.Value with
        {
            Migration = new(February.Value.Date, [], [
                new("homeward-a-to-b", "a", "b", "host", "home", 100, 100, null),
                new("ordinary", "b", "a", "home", "host", 50, 50, null)]),
            Security = null
        };
        CommunityPopulation.Transfer(new() { ["a"] = 0, ["b"] = 1 }, local, [950, 550], [0, 1], snapshot);
        Assert.True(local[1].Native.Share("B") > .96);
        Assert.Equal(700, 950 * local[0].Nationalities.Share("Y") + 550 * local[1].Nationalities.Share("Y"), 7);
        Assert.Equal(700, 950 * local[0].Native.Share("B") + 550 * local[1].Native.Share("B"), 7);
        Assert.Equal(0, local[1].Arrivals);
        Assert.Equal(50d / 950, local[0].Arrivals, 9);
        var limited = CommunityPopulation.ReturnMix(host.Native, home.Native, 980, 1000);
        Assert.Equal(200, 980 * limited.Leaving.Share("B") + 20 * limited.Staying.Share("B"), 7);
        Assert.All(limited.Staying, x => Assert.InRange(x.Share, 0, 1));
    }

    [Theory]
    [InlineData("CAN", "CA-QC")]
    [InlineData("BEL", "BE-WHT")]
    public void LanguageProtectionAndPaidOfficesImproveAccessWithoutChangingIdentity(string country, string district)
    {
        var r = February.Value.Regions.Single(x => x.Id == district);
        var c = February.Value.Countries.Single(x => x.Id == country);
        var d = r.Communities!;
        var single = new LanguageLaw(["unfamiliar"], 0, 0, 0);
        CommunityDistrict Close(LanguageLaw law, double paid, bool forced = false, string? authority = null)
            => WorldEngine.DistrictMonth(d, c, r, law, authority ?? c.Id, forced, 80, paid, false, false);
        var denied = Close(single, 1);
        var rights = single with { Rights = 100, Schools = 95, Offices = 95 };
        var protectedDistrict = Close(rights, 1);
        Assert.True(protectedDistrict.Barrier < Close(rights, 0).Barrier);
        Assert.True(protectedDistrict.HiringPenalty < denied.HiringPenalty);
        Assert.True(protectedDistrict.Exclusion < denied.Exclusion);
        Assert.Equal(d.Nationalities, protectedDistrict.Nationalities);
        Assert.Equal(d.Native, protectedDistrict.Native);
        var conquered = Close(rights, 1, true, "new");
        var peaceful = Close(rights, 1, false, "new");
        Assert.True(conquered.Integration < peaceful.Integration);
        Assert.Equal(d.Nationalities, conquered.Nationalities);
        var next = WorldEngine.DistrictMonth(conquered, c, r, rights, "new", false, 80, 1, false, false);
        Assert.True(next.Integration > conquered.Integration);
        var localLaw = WorldEngine.LocalLaw(single, d.Native, "multiple");
        Assert.Contains("francouzština", localLaw.Official);
        Assert.Single(WorldEngine.LocalLaw(localLaw, d.Native, "single").Official);
    }

    [Fact]
    public void NationalityTiesRequireExclusionAndActualLocalGrievances()
    {
        var world = February.Value;
        var local = world.Regions.Single(r => r.Id == "SK-NI").Communities!;
        var home = world.Countries.Single(c => c.Id == "SVK");
        var neighbour = world.Countries.Single(c => c.Id == "HUN");
        var crisis = local with { Exclusion = 45, Grievance = 50 };
        Assert.True(RegionalConflictCalendar.MinorityPressure(home, neighbour, crisis) > 0);
        Assert.Equal(0, RegionalConflictCalendar.MinorityPressure(home, neighbour, crisis with { Exclusion = 0 }));
        Assert.Equal(0, RegionalConflictCalendar.MinorityPressure(home, neighbour, crisis with { Grievance = 0 }));
        Assert.Equal(0, RegionalConflictCalendar.MinorityPressure(home, neighbour,
            crisis with { Nationalities = [new(PopulationGroups.Other, 1)] }));
    }

    [Fact]
    public void NationalityMapsUseSavedDistrictValuesAndRejectUnknownFilters()
    {
        var world = February.Value;
        var r = world.Regions.Single(x => x.Id == "CA-QC");
        var profile = JsonSerializer.SerializeToElement(CommunityViews.Profile(world, r.Id));
        Assert.True(profile.GetProperty("Native").GetArrayLength() > 0);
        var layer = JsonSerializer.SerializeToElement(CommunityViews.Layer(world, true, "francouzština"));
        Assert.Equal((int)Math.Round(r.Communities!.Native.Share("francouzština") * 10000),
            layer.GetProperty("Local").GetProperty(r.Id)[1].GetInt32());
        Assert.Null(CommunityViews.Layer(world, false, "francouzština"));
        var copy = JsonSerializer.Deserialize<CommunityDistrict>(JsonSerializer.Serialize(r.Communities))!;
        Assert.Equal(r.Communities.Native.ToArray(), copy.Native.ToArray());
        var old = world with
        {
            Regions = [.. world.Regions.Select(x => x with { Communities = null })],
            Countries = [.. world.Countries.Select(x => x with { Communities = null })]
        };
        var restored = new WorldEngine(Scenario).RestoreElections(old);
        Assert.All(restored.Regions, row => Assert.NotNull(row.Communities));
        Assert.All(restored.Countries, row => Assert.NotNull(row.Communities));
    }
}

public sealed partial class FoundingTests
{
    [Fact]
    public void LanguageInstructionChangesLawOnlyAfterApprovalAndChargesOnce()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var prior = world.Countries[^1].Communities!;
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("language", "languageSchools", Amount: 101)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("language", "unknown")));
        var value = prior.Law.Schools == 0 ? 50 : 0;
        var revised = Direct(engine, world, new("language", "languageSchools", Amount: value));
        Assert.Equal(value, revised.Countries[^1].Communities!.Law.Schools);
        Assert.Equal(Office(world).Leader.Capital - 2, Office(revised).Leader.Capital);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, revised, new("language", "languageSchools", Amount: value)));
    }
}
