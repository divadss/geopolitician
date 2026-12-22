using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EuropeanUnionTests
{
    private static readonly Lazy<Scenario> Earth = new(() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));

    private static JsonElement Profile(WorldState world, string id) =>
        JsonSerializer.SerializeToElement(HistoricalViews.Find(Earth.Value, world, id));

    [Fact]
    public void OrganizationProfileSeparatesOpeningTiesFromCurrentParticipation()
    {
        static JsonElement Organization(WorldState world, string country, string id) =>
            Profile(world, country).GetProperty("Organizations").EnumerateArray().Single(o => o.GetProperty("Id").GetString() == id);

        var opening = new WorldEngine(Earth.Value).Create();
        Assert.Equal("Permanent", Organization(opening, "FRA", "UN").GetProperty("CouncilSeat").GetString());
        Assert.Equal("Elected", Organization(opening, "CAN", "UN").GetProperty("CouncilSeat").GetString());
        Assert.Equal(JsonValueKind.Null, Organization(opening, "CZE", "UN").GetProperty("CouncilSeat").ValueKind);
        Assert.Equal(JsonValueKind.Null, Organization(opening, "CUB", "OAS").GetProperty("OpeningTies").ValueKind);
        Assert.False(Organization(opening, "CZE", "OECD").GetProperty("Active").GetBoolean());
        Assert.DoesNotContain(opening.Blocs!.Value, b => !OrganizationPolicy.Active(b.Id));

        var blocs = opening.Blocs!.Value;
        var efta = blocs.Single(b => b.Id == "EFTA");
        var after = opening with
        {
            Blocs = blocs.Replace(efta, efta with { Members = efta.Members.Remove("CHE"), Former = ["CHE"], Cohesion = 52 })
        };
        var former = Organization(after, "CHE", "EFTA");
        Assert.Equal("Former member", former.GetProperty("ParticipationStatus").GetString());
        Assert.Equal(JsonValueKind.Null, former.GetProperty("BlocCohesion").ValueKind);
        Assert.Equal(14, former.GetProperty("OpeningTies").GetProperty("Weight").GetInt32());
        Assert.Equal(52, Organization(after, "NOR", "EFTA").GetProperty("BlocCohesion").GetDouble());
        Assert.Equal(3, Organization(after, "NOR", "EFTA").GetProperty("MemberCount").GetInt32());
        Assert.Equal(4, Organization(opening, "NOR", "EFTA").GetProperty("MemberCount").GetInt32());
    }

    [Fact]
    public void MonthlyCloseFundsProgrammesOnceAndPreservesTheOpeningProfile()
    {
        var engine = new WorldEngine(Earth.Value);
        var opening = engine.Create();
        var eu = Assert.IsType<EuropeanUnion>(opening.Europe);
        Assert.Equal(15, eu.Bloc().Members.Length);
        Assert.Equal(11, eu.Countries.Values.Count(c => c.Euro));
        Assert.Equal(87, eu.Countries.Values.Sum(c => c.CouncilVotes));
        Assert.Equal(626, eu.Countries.Values.Sum(c => c.ParliamentSeats));
        Assert.Equal(EuropeanStage.Negotiating, eu.Countries["CZE"].Stage);
        Assert.Equal(EuropeanStage.Invited, eu.Countries["SVK"].Stage);
        Assert.Equal(EuropeanStage.Candidate, eu.Countries["TUR"].Stage);
        Assert.True(eu.LabourAccess("NOR", "DEU"));
        Assert.False(eu.OpenBorder("NOR", "DEU"));
        Assert.True(eu.OpenBorder("DEU", "FRA"));
        Assert.False(eu.LabourAccess("CZE", "DEU"));
        Assert.Equal(JsonValueKind.Null, Profile(opening, "JPN").GetProperty("Europe").ValueKind);
        Assert.Equal(JsonValueKind.Null, Profile(opening, "CZE").GetProperty("Europe").GetProperty("Funds").ValueKind);
        var next = opening;
        do next = engine.Advance(next, true); while (next.Date.Day != 1);
        var settlement = Assert.IsType<EuropeanSettlement>(next.Europe!.Settlement);
        Assert.Equal(opening.Date, settlement.Month);
        Assert.InRange(settlement.Paid, 1, settlement.Ceiling);
        Assert.Equal(settlement.Paid, settlement.Accounts.Values.Sum(a => a.Contribution), 7);
        Assert.Equal(0, settlement.Accounts.Values.Sum(a => a.Net), 7);
        AssertFundingWeights(opening, settlement, true);
        Assert.True(settlement.Accounts["CZE"].PreAccession > 0);
        Assert.Equal(0, settlement.Accounts["CZE"].Contribution);
        Assert.True(settlement.Accounts["FRA"].Agriculture > 0);
        Assert.False(settlement.Accounts.ContainsKey("JPN"));
        foreach (var (id, account) in settlement.Accounts)
        {
            var currency = Earth.Value.Countries.Single(c => c.Id == id).CurrencyId;
            var quote = opening.Currencies.Single(c => c.Id == currency).UnitsPerDollar;
            var budget = next.Countries.Single(c => c.Id == id).Budget!;
            Assert.Equal(account.Received * quote, budget.EuropeanGrants, 7);
            Assert.Equal(account.Contribution * quote, budget.EuropeanContribution, 7);
            Assert.InRange(account.Received, 0, account.Eligible);
        }
        var restored = JsonSerializer.Deserialize<EuropeanUnion>(JsonSerializer.Serialize(next.Europe));
        Assert.Equal(JsonSerializer.Serialize(next.Europe), JsonSerializer.Serialize(restored));
        Assert.Null(opening.Europe!.Settlement);
    }

    private static void AssertFundingWeights(WorldState opening, EuropeanSettlement settlement, bool ukParticipates)
    {
        var budget = Assert.IsType<EuropeanBudgetReference>(Earth.Value.History!.Europe!.Budget);
        Assert.Equal(27, budget.Countries.Count);
        Assert.Equal(.0112, budget.CeilingRate);
        Assert.Equal(40_505.86926404 / 83_450.01164949, budget.AgricultureShare, 9);
        Assert.Equal(27_590.7889014 / 83_450.01164949, budget.StructuralShare, 9);
        Assert.Equal(3_408.93168632 / 83_450.01164949, budget.ResearchShare, 9);
        Assert.Equal(1_203.73134107 / 83_450.01164949, budget.PreAccessionShare, 9);
        Assert.True(budget.Countries["GBR"].UkCorrectionRate < 0);
        Assert.True(budget.Countries["DEU"].UkCorrectionRate > 0);
        var members = opening.Europe!.Bloc().Members;
        var countries = Earth.Value.Countries.ToDictionary(c => c.Id);
        var quotes = opening.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var regions = opening.Regions.ToDictionary(r => r.Id, r => r.NominalOutput);
        double Output(string id) => countries[id].Regions.Sum(r => regions[r.Id]) / quotes[countries[id].CurrencyId];
        double Income(string id) => Output(id) * budget.Countries[id].IncomePerOutput;
        double Call(string id) => Income(id) * (budget.Countries[id].ContributionRate!.Value +
            (ukParticipates ? budget.Countries[id].UkCorrectionRate : 0));
        Assert.Equal(.0112 * members.Sum(Income), settlement.Ceiling, 6);
        var total = members.Sum(Call);
        foreach (var id in members)
            Assert.Equal(settlement.Paid * Call(id) / total, settlement.Accounts[id].Contribution, 6);
        // The same utilisation rate applies to regional and research grants in each country.
        var france = settlement.Accounts["FRA"];
        var reference = budget.Countries["FRA"];
        var research = members.Sum(id => Output(id) * budget.Countries[id].ResearchPerOutput);
        var regional = members.Sum(id => Output(id) * budget.Countries[id].StructuralPerOutput);
        Assert.Equal(budget.ResearchShare * reference.ResearchPerOutput / research /
            (budget.StructuralShare * reference.StructuralPerOutput / regional), france.Research / france.Regional, 7);
    }

    [Fact]
    public void LeavingTheUnionRemovesTheBritishCorrectionAndItsFinancingTogether()
    {
        var engine = new WorldEngine(Earth.Value);
        var initial = engine.Create();
        var union = initial.Europe!;
        var revised = union with
        {
            Countries = union.Countries.ToDictionary(p => p.Key,
            p => p.Key == "GBR" ? p.Value with { Stage = EuropeanStage.Former } : p.Value)
        };
        var blocs = initial.Blocs!.Value;
        var opening = initial with { Europe = revised, Blocs = blocs.Replace(blocs.Single(b => b.Id == "EU"), revised.Bloc()) };
        var next = opening;
        do next = engine.Advance(next, true); while (next.Date.Day != 1);
        var settlement = Assert.IsType<EuropeanSettlement>(next.Europe!.Settlement);
        Assert.False(settlement.Accounts.ContainsKey("GBR"));
        Assert.Equal(0, settlement.Accounts.Values.Sum(a => a.Net), 7);
        AssertFundingWeights(opening, settlement, false);
    }

    [Fact]
    public void AccessionRequiresConsentAndRatificationThenChangesTheRosterAndDuties()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var eu = opening.Europe!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var members = eu.Bloc().Members;
        var applicants = eu.Countries.ToDictionary(p => p.Key, p => p.Value with { DelegationSupport = 75, Support = 70 });
        applicants["CZE"] = applicants["CZE"] with { Alignment = 100 };
        var ready = eu with { Countries = applicants };
        static CountryState SetSupport(CountryState country, double value)
        {
            var institutions = country.Institutions!;
            var rules = institutions.Practice;
            return country with
            {
                Institutions = institutions with
                {
                    Practice = rules with
                    {
                        Axes = rules.Axes with
                        {
                            Competition = 80,
                            CivilLiberties = 80,
                            ExecutiveChecks = 80,
                            InternationalOpenness = value,
                            Economic = new(80, 80, 80, 80, 80)
                        }
                    }
                }
            };
        }
        var friendly = opening with
        {
            Countries = [.. opening.Countries.Select(c => members.Contains(c.Id) || c.Id == "CZE" ? SetSupport(c, 80) : c)]
        };
        var opposed = friendly with { Countries = [.. friendly.Countries.Select(c => c.Id == "FRA" ? SetSupport(c, 5) : c)] };
        EuropeanUnion Review(EuropeanUnion previous, WorldState world, int year) =>
            EuropeanIntegration.Close(previous, scenario, world, new(year, 1, 1), null, null, events);
        var blocked = Review(ready, opposed, 2004);
        Assert.Equal(EuropeanStage.Negotiating, blocked.Countries["CZE"].Stage);
        Assert.Contains("FRA", blocked.Countries["CZE"].Decision!.Objections);
        var noConsent = Review(ready with
        {
            Countries = applicants.ToDictionary(p => p.Key,
            p => p.Value with { DelegationSupport = 0 })
        }, friendly, 2004);
        var rejection = noConsent.Countries["CZE"].Decision!;
        Assert.Equal(626, rejection.ParliamentTotal);
        Assert.Equal(0, rejection.CouncilTotal);
        var treaty = Review(ready, friendly, 2004);
        Assert.Equal(EuropeanStage.Ratification, treaty.Countries["CZE"].Stage);
        Assert.False(treaty.Countries["CZE"].SingleMarket);
        var pending = Review(treaty, opposed, 2005).Countries["CZE"];
        Assert.Equal(EuropeanStage.Ratification, pending.Stage);
        Assert.Equal(15, pending.Decision!.Ratified);
        Assert.Equal(16, pending.Decision.RatificationTotal);
        Assert.Equal(0, pending.Decision.CouncilTotal);
        // January publishes the decision, but settles the December accounts under the old terms.
        var january = engine.Advance(friendly with { Date = new(2004, 12, 31), Europe = treaty }, true);
        Assert.True(january.Europe!.Countries["CZE"].Member);
        var december = january.Europe.Settlement!.Accounts["CZE"];
        Assert.True(december.PreAccession > 0);
        Assert.Equal(0, december.Contribution);
        var february = january;
        do february = engine.Advance(february, true); while (february.Date.Day != 1);
        var firstMonth = february.Europe!.Settlement!.Accounts["CZE"];
        Assert.True(firstMonth.Contribution > 0);
        Assert.Equal(0, firstMonth.PreAccession);
        Assert.Equal("EU", february.Countries.Single(c => c.Id == "CZE").EconomyReport!.Customs!.Authority);
        var admitted = Review(treaty, friendly, 2005);
        var row = admitted.Countries["CZE"];
        Assert.True(row.Member);
        Assert.False(row.Euro);
        Assert.False(row.Schengen);
        var joined = friendly with { Date = new(2005, 1, 1), Europe = admitted, Blocs = [admitted.Bloc()] };
        var organization = Profile(joined, "CZE").GetProperty("Organizations").EnumerateArray()
            .Single(o => o.GetProperty("Id").GetString() == "EU");
        Assert.Equal(admitted.Bloc().Members.Length, organization.GetProperty("MemberCount").GetInt32());
        Assert.Equal("2005-01-01", organization.GetProperty("MemberSince").GetString());
        var customs = new CustomsUnion(scenario);
        int Index(string country) => scenario.Countries.IndexOf(scenario.Countries.Single(c => c.Id == country));
        var after = customs.Review(joined, joined.Date.AddMonths(1), events);
        Assert.Equal("EU", after.Reports[Index("CZE")].Authority);
        Assert.Equal(0, after.Quote(Index("CZE"), Index("DEU")).Rates.Average);
        Assert.Equal(after.Quote(Index("FRA"), Index("USA")), after.Quote(Index("CZE"), Index("USA")));
        var before = customs.Review(opening, opening.Date.AddMonths(1), events);
        Assert.Equal("CZ-SK", before.Reports[Index("CZE")].Authority);
        Assert.Equal("Europe Agreement", before.Quote(Index("CZE"), Index("DEU")).Agreement);
        Assert.DoesNotContain("CZE", eu.Bloc().Members);

        var departing = admitted with
        {
            Countries = admitted.Countries.ToDictionary(p => p.Key,
            p => p.Key == "CZE" ? p.Value with { Stage = EuropeanStage.Withdrawing } : p.Value)
        };
        var agreed = Review(departing, friendly, 2006);
        var refused = Review(departing, friendly with
        {
            Countries = friendly.Countries.SetItem(Index("CZE"), SetSupport(friendly.Countries[Index("CZE")], 5))
        }, 2006);
        CustomsMonth AfterExit(EuropeanUnion result) => customs.Review(joined with { Europe = result, Blocs = [result.Bloc()] },
            new(2006, 2, 1), events);
        var agreement = AfterExit(agreed);
        var independent = AfterExit(refused);
        Assert.Equal("EU trade agreement", agreement.Quote(Index("CZE"), Index("DEU")).Agreement);
        Assert.Null(independent.Quote(Index("CZE"), Index("DEU")).Agreement);
        Assert.Equal("CZE", independent.Reports[Index("CZE")].Authority);
        Assert.Null(independent.Quote(Index("CZE"), Index("SVK")).Agreement);
        Assert.True(agreement.Quote(Index("CZE"), Index("DEU")).Rates.Average <
            independent.Quote(Index("CZE"), Index("DEU")).Rates.Average);
    }

    [Fact]
    public void WithdrawalRequiresRepeatedDiscontentAndChangesBothTradeAndDiplomacy()
    {
        var scenario = Earth.Value;
        var world = new WorldEngine(scenario).Create();
        var eu = world.Europe!;
        var index = scenario.Countries.IndexOf(scenario.Countries.Single(c => c.Id == "GBR"));
        var country = world.Countries[index];
        var institutions = country.Institutions!;
        var rules = institutions.Practice;
        var hostile = country with
        {
            GovernmentSupport = 0,
            Institutions = institutions with { Practice = rules with { Axes = rules.Axes with { InternationalOpenness = 0 } } }
        };
        world = world with { Countries = world.Countries.SetItem(index, hostile) };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        foreach (var stage in new[] { EuropeanStage.Member, EuropeanStage.ExitVote, EuropeanStage.Withdrawing, EuropeanStage.Former })
        {
            var date = world.Date.AddYears(1);
            eu = EuropeanIntegration.Close(eu, scenario, world, date, null, null, events);
            world = world with { Europe = eu, Blocs = [eu.Bloc()], Date = date };
            Assert.Equal(stage, eu.Countries["GBR"].Stage);
        }
        Assert.DoesNotContain(Profile(world, "GBR").GetProperty("Organizations").EnumerateArray(),
            item => item.GetProperty("Id").GetString() == "EU");
        Assert.Contains("GBR", eu.Bloc().Former);
        Assert.False(eu.LabourAccess("GBR", "FRA"));
        var customs = new CustomsUnion(scenario).Review(world, world.Date.AddMonths(1), events);
        Assert.Equal("GBR", customs.Reports[index].Authority);
    }

    [Fact]
    public void LabourAndSchengenRightsChangeRealFlowsEvenWithoutCountryAccessProfiles()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create() with { Date = new(2000, 1, 31) };
        var eu = opening.Europe!;
        var countries = eu.Countries.ToDictionary(p => p.Key, p => p.Value);
        Assert.Null(opening.Countries.Single(c => c.Id == "CZE").Access);
        Assert.Null(opening.Countries.Single(c => c.Id == "DEU").Access);
        var baseline = engine.Advance(opening, true);
        countries["CZE"] = countries["CZE"] with { EeaPartner = true, Schengen = true };
        var mobile = engine.Advance(opening with { Europe = eu with { Countries = countries } }, true);
        static MigrationCommunity InGermany(WorldState state) => state.Countries.Single(c => c.Id == "CZE")
            .Progress!.Diaspora.Single(d => d.Host == "DEU");
        Assert.True(InGermany(baseline).TemporaryWorkers > 0);
        Assert.Equal(0, InGermany(mobile).TemporaryWorkers);
        Assert.True(InGermany(mobile).Residents > 0);
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToDictionary();
        double Requests(WorldState state) => state.Tourism!.Flows.Where(f => owners[f.FromRegionId] == "CZE" &&
            eu.Countries.GetValueOrDefault(owners[f.ToRegionId])?.Schengen == true).Sum(f => f.RequestedTrips);
        Assert.True(Requests(baseline) > 0);
        Assert.Equal(1.04 * Requests(baseline), Requests(mobile), 6);
        Assert.All(mobile.Tourism!.Flows, f => Assert.True(f.OvernightTrips + f.DayTrips <= f.PassengerCapacity));
    }

    [Fact]
    public void UpgradingAWorldRetainsEarlierWithdrawalsAndConversionWithoutInventingPayments()
    {
        var engine = new WorldEngine(Earth.Value with { ReferenceExperiment = true });
        var opening = engine.Create();
        var prior = opening.Blocs!.Value.Single(b => b.Id == "EU");
        var legacy = opening with
        {
            Date = new(2002, 1, 1),
            Europe = null,
            Blocs = opening.Blocs.Value.Replace(prior, prior with { Members = prior.Members.Remove("GBR"), Former = ["GBR"] })
        };
        var saved = engine.RestoreElections(legacy);
        var union = Assert.IsType<EuropeanUnion>(saved.Europe);
        Assert.Null(union.Settlement);
        Assert.Equal(EuropeanStage.Former, union.Countries["GBR"].Stage);
        Assert.Equal(14, union.Bloc().Members.Length);
        Assert.True(union.Countries["GRC"].Euro);
        Assert.Equal(340.75, union.Countries["GRC"].EuroRatio);
        Assert.Same(union, engine.RestoreElections(saved).Europe);
        Assert.False(opening.Europe!.Countries["GRC"].Euro);
        var live = new WorldEngine(Earth.Value).RestoreElections(legacy);
        Assert.False(live.Europe!.Countries["GRC"].Euro);
        Assert.Equal(EuropeanStage.Former, live.Europe.Countries["GBR"].Stage);
    }

    [Fact]
    public void GreeceDoesNotAdoptTheEuroByCalendarAlone()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var index = scenario.Countries.IndexOf(scenario.Countries.Single(c => c.Id == "GRC"));
        var country = world.Countries[index];
        var institutions = country.Institutions!;
        var rules = institutions.Practice;
        var opposed = country with
        {
            GovernmentSupport = 0,
            Institutions = institutions with { Practice = rules with { Axes = rules.Axes with { InternationalOpenness = 0 } } }
        };
        var before = world with { Countries = world.Countries.SetItem(index, opposed), Date = new(2000, 12, 31) };
        var result = engine.Advance(before, true);
        Assert.False(result.Europe!.Countries["GRC"].Euro);
        var profile = Profile(result with { Date = new(2002, 5, 1) }, "GRC").GetProperty("Currency");
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("Peg").ValueKind);
        Assert.Equal("GRD", profile.GetProperty("Cash")[0].GetString());
        Assert.Equal(11, Profile(result, "FRA").GetProperty("Currency").GetProperty("Members").GetArrayLength());
    }
}
