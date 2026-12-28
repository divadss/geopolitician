using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState RegionalEconomies(string[] ids, int calm = 24, int trade = 0xfff)
    {
        var world = February.Value;
        var relations = ImmutableDictionary.CreateBuilder<string, BilateralScore>();
        var economies = ImmutableArray.CreateBuilder<CountryState>();
        foreach (var id in ids)
        {
            var c = world.Countries.Single(x => x.Id == id);
            var partners = ids.Where(x => x != id).ToArray();
            foreach (var other in partners) relations[BilateralDiplomacy.Key(id, other)] = new(95, 95);
            var civic = new CivicEconomy(0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                [.. partners.Select(x => new CivilRelation(x, true, 1, 1, 0, 1, true, 0, 0, calm) { DeliveryMonths = trade })]);
            economies.Add(c with
            {
                Assembly = null,
                GovernmentSupport = 95,
                Budget = null,
                Politics = null,
                Society = c.Society! with { Civic = civic },
                EconomyReport = c.EconomyReport! with
                {
                    Suppliers = [.. partners.Select(x => new SupplyContract(x, 100, 100, 0, 0, 0, false, world.Date))],
                    Customs = new(id, .12, .09, null, null, 0, []),
                    Funding = null
                }
            });
        }
        return world with
        {
            Date = new(2002, 1, 1),
            Countries = economies.ToImmutable(),
            Blocs = [],
            Security = world.Security! with { Disputes = [], DiplomaticRelations = relations.ToImmutable(), Sanctions = [] }
        };
    }

    [Fact]
    public void OriginalFreeTradeAgreementsFollowTheLiveCustomsAreaAndDoNotCountTalksAsVotes()
    {
        var world = new WorldEngine(Scenario).Create();
        var customs = new CustomsUnion(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var cefta = world.Blocs!.Value.Single(b => b.Id == "CEFTA");
        var nafta = world.Blocs.Value.Single(b => b.Id == "NAFTA");
        Assert.Equal(7, cefta.Members.Length);
        Assert.Equal(3, nafta.Members.Length);
        var upgraded = new WorldEngine(Scenario).RestoreElections(world with
        {
            Date = world.Date.AddMonths(2),
            Blocs = world.Blocs.Value.Remove(nafta).Remove(cefta)
        });
        Assert.Equal(cefta.Members.ToArray(), upgraded.Blocs!.Value.Single(b => b.Id == cefta.Id).Members.ToArray());
        Assert.Equal(nafta.Members.ToArray(), upgraded.Blocs.Value.Single(b => b.Id == nafta.Id).Members.ToArray());
        var month = customs.Review(world, world.Date.AddMonths(1), events);
        int Index(string id) => world.Countries.IndexOf(world.Countries.Single(c => c.Id == id));
        Assert.Equal("CEFTA", month.Quote(Index("CZE"), Index("HUN")).Agreement);
        Assert.Equal("CEFTA", month.Quote(Index("SVK"), Index("HUN")).Agreement);
        Assert.Equal(0, month.Quote(Index("CZE"), Index("SVK")).Rates.Average);
        var removed = cefta with { Members = cefta.Members.Remove("CZE"), Former = ["CZE"] };
        var without = world with { Blocs = world.Blocs.Value.Replace(cefta, removed) };
        var revised = customs.Review(without, world.Date.AddMonths(1), events);
        Assert.Null(revised.Quote(Index("CZE"), Index("HUN")).Agreement);
        Assert.Null(revised.Quote(Index("SVK"), Index("HUN")).Agreement);
        Assert.Equal("CEFTA", revised.Quote(Index("BGR"), Index("HUN")).Agreement);
        var ended = nafta with { Members = [], Former = nafta.Members, Dissolved = world.Date };
        var tariffs = customs.Review(world with { Blocs = world.Blocs.Value.Replace(nafta, ended) }, world.Date, events);
        Assert.Null(tariffs.Quote(Index("USA"), Index("CAN")).Agreement);

        var date = world.Date.AddMonths(3);
        var europe = world.Europe!;
        var roster = europe.Countries.ToDictionary();
        roster["HUN"] = roster["HUN"] with { Stage = EuropeanStage.Member, Since = date };
        var next = world with { Date = date, Europe = europe with { Countries = roster } };
        var changes = new WorldEngine(Scenario).ReviewBlocs(world, next, events);
        Assert.Contains("HUN", changes.Single(b => b.Id == "CEFTA").Former);
        Assert.Contains("HUN", changes.Single(b => b.Id == "EU").Members);
        Assert.Equal(events.Count, events.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("CHL", "BOL", "PER")]
    [InlineData("MAR", "DZA", "TUN")]
    public void RegionalTradeNeedsLastingTradeConsentAndRatificationBeforeItAffectsPrices(string a, string b, string c)
    {
        string[] ids = [a, b, c];
        var world = RegionalEconomies(ids);
        var key = string.Join('/', ids.Order(StringComparer.Ordinal));
        var seed = Enumerable.Range(0, 10000).First(i => RandomEventCalendar.Sample(i, world.Date, "trade-founding", key) < .02);
        var scenario = Scenario with { EventSeed = seed };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        ImmutableArray<EconomicBloc> Review(WorldState w, params EconomicBloc[] current) =>
            new RegionalTrade(scenario, w, events).Review([.. current]);
        Assert.Empty(Review(RegionalEconomies(ids, calm: 1)));
        Assert.Empty(Review(RegionalEconomies(ids, trade: 1)));
        var draft = Assert.Single(Review(world));
        Assert.Empty(draft.Members);
        Assert.Equal("Consultation", draft.Treaty!.Pending!.Stage);
        var invited = world with { Blocs = [draft] };
        var briefing = JsonSerializer.SerializeToElement(RegionalAgreementViews.For(scenario, invited, a));
        Assert.Equal(JsonValueKind.Null, briefing[0].GetProperty("Sessions")[0].GetProperty("Votes").ValueKind);
        var map = JsonSerializer.SerializeToElement(RegionalAgreementViews.Map(scenario, invited, a));
        Assert.Equal(2, map.GetProperty("Talks").GetArrayLength());
        Assert.Empty(map.GetProperty("Economy").EnumerateArray());
        Assert.Empty(RegionalAgreementViews.For(scenario, invited, "OTHER"));
        Assert.Empty(RegionalAgreementViews.For(scenario, invited with { Date = world.Date.AddDays(-1) }, a));
        var first = world with { Date = world.Date.AddMonths(3) };
        var approved = Assert.Single(Review(first, draft));
        Assert.Equal("Ratification", approved.Treaty!.Pending!.Stage);
        Assert.Empty(approved.Members);
        var next = world with { Date = world.Date.AddMonths(6) };
        var replacement = next with
        {
            Countries = next.Countries.SetItem(0, next.Countries[0] with
            { GovernmentTerm = next.Countries[0].GovernmentTerm + 1 })
        };
        var invalid = Assert.Single(Review(replacement, approved));
        Assert.Empty(invalid.Members);
        Assert.Equal("Mandate changed", invalid.Treaty!.Sessions.Single().Reason);
        var severed = next with
        {
            Countries = [.. next.Countries.Select(x => x with
            { EconomyReport = x.EconomyReport! with { Suppliers = [] } })]
        };
        Assert.Empty(Assert.Single(Review(severed, approved)).Members);
        var restored = JsonSerializer.Deserialize<EconomicBloc>(JsonSerializer.Serialize(approved))!;
        var signed = Assert.Single(Review(next, restored));
        Assert.Equal(ids.Order(StringComparer.Ordinal), signed.Members);
        Assert.Null(signed.Treaty!.Pending);
        Assert.Equal(next.Date, signed.Treaty.SignedOn);
        var full = February.Value with { Date = next.Date, Blocs = [signed] };
        Assert.True(OrganizationPolicy.Roster(scenario, full, signed.Id).SetEquals(ids));
        var coverage = JsonSerializer.SerializeToElement(RegionalAgreementViews.Map(scenario, full, a));
        Assert.Equal(2, coverage.GetProperty("Economy").GetArrayLength());
        Assert.Empty(coverage.GetProperty("Talks").EnumerateArray());
        var policy = new OrganizationPolicy([], [new(signed.Id, b, full.Date, "Rights suspended")], null, null, null);
        var freeze = full with { Organizations = policy };
        Assert.DoesNotContain(b, OrganizationPolicy.Roster(scenario, freeze, signed.Id));
        var customs = new CustomsUnion(scenario);
        var buyer = full.Countries.IndexOf(full.Countries.Single(x => x.Id == a));
        var seller = full.Countries.IndexOf(full.Countries.Single(x => x.Id == b));
        var ordinary = customs.Review(full with { Blocs = [approved] }, next.Date, events).Quote(buyer, seller);
        var treaty = customs.Review(full, next.Date, events).Quote(buyer, seller);
        Assert.Equal(signed.Label, treaty.Agreement);
        Assert.Equal(.8 * ordinary.Rates.Machinery, treaty.Rates.Machinery, 7);
        var fighting = full with { Security = RegionalWars(a, b, c).Security };
        var suspended = customs.Review(fighting, next.Date, events).Quote(buyer, seller);
        Assert.Equal(ordinary, suspended);
        Assert.Equal(ordinary, customs.Review(freeze, next.Date, events).Quote(buyer, seller));
        var movement = signed with { Treaty = signed.Treaty with { LabourAccess = true } };
        Assert.True(OrganizationPolicy.LabourAccess(full with { Blocs = [movement] }, a, b));
        Assert.False(OrganizationPolicy.LabourAccess(fighting with { Blocs = [movement] }, a, b));
        var collapsed = new RegionalTrade(scenario, full with { Date = new(2003, 1, 1) }, events)
            .Membership(signed with { Cohesion = 0, FractureYears = 2 }, 3);
        Assert.Empty(collapsed.Members);
        Assert.Empty(OrganizationPolicy.Roster(scenario, full with { Blocs = [collapsed] }, signed.Id));
        Assert.Equal(ordinary, customs.Review(full with { Blocs = [collapsed] }, next.Date, events).Quote(buyer, seller));
    }
}
