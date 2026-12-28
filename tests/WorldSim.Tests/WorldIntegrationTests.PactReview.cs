using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState PactGovernment(string id) =>
        February.Value.Countries.Single(c => c.Id == id) with { Politics = null, GovernmentSupport = 90, Assembly = null };

    [Theory]
    [InlineData("CZE", "DEU", "POL", "natoTreaty")]
    [InlineData("ARM", "BLR", "KAZ", "tashkentTreaty")]
    public void InternalAttackFreezesOperationalAccessAndPeaceCanRestoreIt(string a, string b, string c, string id)
    {
        var world = RegionalWars(a, b, c);
        var countries = new[] { a, b, c }.ToDictionary(x => x, PactGovernment);
        var service = new CollectiveDefense(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var pact = service.Open().Single(p => p.Id == id) with { Members = [a, b, c] };
        var war = world.Security!.Disputes[0];
        var state = world.Security with { DefensePacts = [pact], Disputes = [war] };
        var declared = service.Review(state, countries, new(), world.Date, events);
        Assert.True(declared.DefensePacts!.Value.Single().Owes(b, a));
        var hostilities = declared.Disputes[0] with
        {
            Chronicle = new(world.Date, world.Date, "Open conflict", 1, 1, 1, 0, 0, 0, 0, [], [])
        };
        var combat = service.Review(declared with { Disputes = [hostilities] }, countries, new(), world.Date.AddDays(1), events);
        var frozen = combat.DefensePacts!.Value.Single();
        Assert.True(frozen.Party(a));
        Assert.False(frozen.Owes(b, a));
        Assert.False(frozen.Owes(a, b));
        Assert.True(frozen.Owes(b, c));
        Assert.Single(frozen.Review!.Suspensions);
        var map = JsonSerializer.SerializeToElement(RegionalAgreementViews.Map(Scenario, world with { Security = combat, Date = world.Date.AddDays(1) }, a));
        Assert.Empty(map.GetProperty("Defense").EnumerateArray());
        Assert.Equal(2, map.GetProperty("Frozen").GetArrayLength());
        var previous = JsonSerializer.SerializeToElement(RegionalAgreementViews.Pact(frozen, a, world.Date));
        Assert.Empty(previous.GetProperty("Suspensions").EnumerateArray());
        Assert.True(frozen.Credibility < pact.Credibility);
        var again = service.Review(combat, countries, new(), world.Date.AddMonths(1), events);
        Assert.Single(again.DefensePacts!.Value.Single().Review!.Suspensions);
        Assert.Single(events, e => e.Title == "Military cooperation suspended after an attack on an ally");
        var peace = world.Date.AddMonths(2);
        var ended = service.Review(again with
        {
            Disputes = [hostilities with { PeaceOn = peace }],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                .Add(BilateralDiplomacy.Key(a, b), new(65, 65)).Add(BilateralDiplomacy.Key(a, c), new(65, 65))
        }, countries, new(), peace, events);
        var saved = JsonSerializer.Deserialize<DefensePact>(JsonSerializer.Serialize(ended.DefensePacts!.Value.Single()))!;
        Assert.False(saved.Owes(b, a));
        // While a dispute is on file, its two attitudes supersede the
        // general relationship ledger, even after a peace agreement.
        var hostile = service.Review(ended with { DefensePacts = [saved] }, countries, new(), peace.AddMonths(6), events);
        Assert.False(hostile.DefensePacts!.Value.Single().Owes(b, a));
        var improved = ended with
        {
            DefensePacts = [saved],
            Disputes = [ended.Disputes[0] with { AttitudeA = 35, AttitudeB = 35 }]
        };
        var early = service.Review(improved, countries, new(), peace.AddMonths(5), events);
        Assert.False(early.DefensePacts!.Value.Single().Owes(b, a));
        var restored = service.Review(improved, countries, new(), peace.AddMonths(6), events);
        Assert.True(restored.DefensePacts!.Value.Single().Owes(b, a));
        Assert.Empty(restored.DefensePacts.Value.Single().Review!.Suspensions);
    }

    [Fact]
    public void DefenseInvitationsFollowGeographyAndCurrentPoliticalConsent()
    {
        var date = new DateOnly(2002, 1, 1);
        var template = new CollectiveDefense(Scenario).Open().Single(p => p.Id == "natoTreaty");
        var pact = template with { Members = ["CZE", "DEU"] };
        var area = Scenario.History!.Assurances.Single(t => t.Source == pact.Id).Procedure!.AccessionArea;
        var origin = Scenario.Countries.Single(c => c.Id == "SVK");
        var island = Scenario.Countries.Single(c => c.Id == "FJI");
        Assert.True(CollectiveDefense.WithinArea(origin with { Id = "NEW" }, area));
        Assert.False(CollectiveDefense.WithinArea(origin with { Regions = island.Regions }, area));
        var seed = Enumerable.Range(0, 100000).First(i =>
            RandomEventCalendar.Sample(i, date, "treaty-review", pact.Id + "/SVK") < .08);
        var service = new CollectiveDefense(Scenario with { EventSeed = seed });
        var countries = pact.Members.Append(origin.Id).ToDictionary(x => x, PactGovernment);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var security = February.Value.Security! with
        {
            Disputes = [],
            DefensePacts = [pact],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                .Add("CZE+DEU", new(80, 80)).Add("CZE+SVK", new(80, 80)).Add("DEU+SVK", new(80, 80))
        };
        var proposed = service.Review(security, countries, new(), date, events);
        var invitation = proposed.DefensePacts!.Value.Single(p => p.Id == pact.Id);
        Assert.Equal("SVK", invitation.Review!.Pending!.Applicant);
        Assert.False(invitation.Party("SVK"));
        var summary = JsonSerializer.SerializeToElement(RegionalAgreementViews.Pact(invitation, "SVK", date));
        var discussion = Assert.Single(summary.GetProperty("Applications").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, discussion.GetProperty("Votes").ValueKind);
        var unrelated = JsonSerializer.SerializeToElement(RegionalAgreementViews.Pact(invitation, "FJI", date));
        Assert.Empty(unrelated.GetProperty("Applications").EnumerateArray());
        var changed = countries.ToDictionary();
        changed["DEU"] = changed["DEU"] with { GovernmentTerm = changed["DEU"].GovernmentTerm + 1 };
        var veto = service.Review(proposed, changed, new(), date.AddMonths(6), events);
        Assert.False(veto.DefensePacts!.Value.Single(p => p.Id == pact.Id).Party("SVK"));
        var ratified = service.Review(proposed, countries, new(), date.AddMonths(6), events);
        Assert.True(ratified.DefensePacts!.Value.Single(p => p.Id == pact.Id).Owes("DEU", "SVK"));
        var other = service.Open().Single(p => p.Id == "tashkentTreaty") with { Members = ["SVK", "DEU"] };
        var neutral = service.Review(security with { DefensePacts = [pact, other] }, countries, new(), date, events);
        Assert.Null(neutral.DefensePacts!.Value.Single(p => p.Id == pact.Id).Review?.Pending);
    }

    [Theory]
    [InlineData("natoTreaty", "DEU", "POL", 12)]
    [InlineData("tashkentTreaty", "BLR", "KAZ", 6)]
    public void WithdrawalNoticePreservesMembershipUntilTheTreatyConditionsAreMet(string id, string a, string b, int months)
    {
        var date = new DateOnly(2002, 1, 1);
        var seed = Enumerable.Range(0, 100000).First(i =>
            RandomEventCalendar.Sample(i, date, "treaty-review", id + "/" + a) < .15);
        var service = new CollectiveDefense(Scenario with { EventSeed = seed });
        var pact = service.Open().Single(p => p.Id == id) with { Members = [a, b] };
        var countries = new[] { a, b }.ToDictionary(x => x, PactGovernment);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var state = February.Value.Security! with
        {
            DefensePacts = [pact],
            Disputes = [],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                .Add(BilateralDiplomacy.Key(a, b), new(-90, -90))
        };
        var notice = service.Review(state, countries, new(), date, events);
        var pending = notice.DefensePacts!.Value.Single();
        Assert.True(pending.Withdrawing(a));
        Assert.True(pending.Owes(b, a));
        Assert.Equal(months, Assert.Single(pending.Review!.Notices).Months);
        var before = service.Review(notice, countries, new(), date.AddMonths(months - 1), events);
        Assert.True(before.DefensePacts!.Value.Single().Owes(a, b));
        if (pending.Review.Notices[0].SettleCommitments)
        {
            var active = RegionalWars().Security!.Disputes[0] with
            {
                Councils = [new(pact.Name, date, b, true, [])]
            };
            var extended = service.Review(before with { Disputes = [active] }, countries, new(), date.AddMonths(months), events);
            Assert.True(extended.DefensePacts!.Value.Single().Withdrawing(a));
        }
        var ended = service.Review(before, countries, new(), date.AddMonths(months), events);
        Assert.Equal(date.AddMonths(months), ended.DefensePacts!.Value.Single().DissolvedOn);
        Assert.Empty(ended.DefensePacts.Value.Single().Members);
    }
}
