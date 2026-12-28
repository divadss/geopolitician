using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState RegionalWars(string common = "CZE", string first = "DEU", string second = "POL",
        string? partner = null)
    {
        var world = February.Value;
        var since = world.Date.AddDays(-30);
        DisputeState War(string a, string b, string id)
        {
            var region = Scenario.Countries.Single(c => c.Id == b).Regions[0].Id;
            return new(id, "War", a, b, "Negotiation", "Negotiation", -40, -40, since, null, null, "",
                [new(id, region, b, since, 0, 10, 0, 0, [])], Initiator: a);
        }
        var east = War(common, first, "first");
        if (partner != null)
            east = east with { Partners = [new(partner, first, first, since, "Alliance", true)] };
        var security = world.Security! with
        {
            Disputes = [east, War(second, common, "second")],
            CeasefireOffers = null,
            Network = null,
            WarRelations = null
        };
        return world with { Security = security with { Network = new ConflictConnections(Scenario).Review(security, world.Date) } };
    }

    private static WorldState ConferenceOrder(WorldState world, string country, string action, long? revision = null) =>
        CeasefireNegotiations.Order(world, new(Guid.NewGuid(), "conference-" + action, null, Ceasefire:
            new(country, "first", revision ?? world.Revision,
                OfferId: action == "propose" ? null : world.Security!.Network!.Conferences.Single().Id)));

    private static SecurityState NextConference(WorldState world, int days, bool review = true)
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var date = world.Date.AddDays(days);
        var security = RegionalConferences.Advance(world.Security!, date, review, governments, [], events);
        var (wars, offers) = CeasefireNegotiations.Advance(security.Disputes, security.CeasefireOffers, governments, date, events);
        return security with { Disputes = wars, CeasefireOffers = offers };
    }

    [Theory]
    [InlineData("CZE", "DEU", "POL", "FRA")]
    [InlineData("MEX", "USA", "GTM", "CAN")]
    public void LinkedWarsRequireEverySignatureAndStartTogether(string host, string first, string second, string ally)
    {
        var original = RegionalWars(host, first, second, ally);
        var security = original.Security!;
        var network = security.Network!;
        var agenda = Assert.Single(network.Agendas);
        Assert.True(RegionalConferences.CanConvene(original, agenda));
        Assert.Contains(ally, agenda.Parties);
        Assert.Equal(host, Assert.Single(Assert.Single(network.Connections).Belligerents));
        Assert.True(RegionalConferences.Pressure(network, security.Disputes[0], host, .3) >
            RegionalConferences.Pressure(network, security.Disputes[0], first, .3));
        Assert.Throws<InvalidOperationException>(() => ConferenceOrder(original, first, "propose"));
        var proposed = ConferenceOrder(original, host, "propose");
        Assert.False(RegionalConferences.CanConvene(proposed, agenda));
        Assert.Throws<InvalidOperationException>(() => ConferenceOrder(proposed, first, "accept", original.Revision));
        Assert.Throws<InvalidOperationException>(() => ConferenceOrder(proposed, host, "accept"));
        Assert.Throws<InvalidOperationException>(() => ConferenceOrder(proposed, "ISL", "accept"));
        var endorsed = ConferenceOrder(ConferenceOrder(proposed, first, "accept"), second, "accept");
        Assert.Empty(NextConference(endorsed, 1).CeasefireOffers ?? []);
        Assert.True(RegionalConferences.CanVote(endorsed, endorsed.Security!.Network!.Conferences[0], ally));
        var signed = ConferenceOrder(endorsed, ally, "accept");
        Assert.Empty(NextConference(signed, 0).CeasefireOffers ?? []);
        var effective = NextConference(signed, 1, false);
        Assert.Equal("Monitoring", Assert.Single(effective.Network!.Conferences).Phase);
        Assert.Equal(2, effective.CeasefireOffers!.Value.Length);
        Assert.All(effective.Disputes, war =>
        {
            Assert.True(CeasefireNegotiations.General(war, effective.CeasefireOffers, signed.Date.AddDays(1)));
            Assert.False(CeasefireNegotiations.General(war, effective.CeasefireOffers, signed.Date.AddDays(31)));
            Assert.Equal(signed.Date.AddDays(31), war.Battles.Single().CeasefireUntil);
        });
        var replay = NextConference(signed, 1, false);
        Assert.Equal(effective.CeasefireOffers.Value.ToArray(), replay.CeasefireOffers!.Value.ToArray());
        var previous = effective.Disputes[0];
        var closed = effective with { Disputes = effective.Disputes.SetItem(0, previous with { PeaceOn = signed.Date.AddDays(3) }) };
        var separate = RegionalConferences.Resolve(closed, signed.Date.AddDays(3), ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal("Separate", Assert.Single(separate.Network!.Conferences).Phase);
        Assert.True(CeasefireNegotiations.General(separate.Disputes[1], separate.CeasefireOffers, signed.Date.AddDays(5)));
        var refreshed = new ConflictConnections(Scenario).Review(separate, signed.Date.AddDays(5));
        Assert.Empty(refreshed.Connections);
        Assert.Empty(refreshed.Agendas);
        Assert.Equal(0, RegionalConferences.Pressure(refreshed, separate.Disputes[1], host, .3));
    }

    [Fact]
    public void LinkedWarsDoNotReuseStaleMandatesOrOverwriteLocalCeasefires()
    {
        var world = ConferenceOrder(RegionalWars(), "CZE", "propose");
        var approved = ConferenceOrder(world, "DEU", "accept");
        var declined = ConferenceOrder(approved, "POL", "decline");
        Assert.Equal("Declined", declined.Security!.Network!.Conferences.Single().Phase);
        Assert.Empty(NextConference(declined, 1).CeasefireOffers ?? []);
        Assert.Equal("Expired", NextConference(approved, 21).Network!.Conferences.Single().Phase);
        var signed = ConferenceOrder(approved, "POL", "accept");
        var state = signed.Security!;
        var war = state.Disputes[0];
        var cabinet = signed.Countries.Single(c => c.Id == "CZE");
        var replaced = signed.Countries.Replace(cabinet, cabinet with { GovernmentTerm = cabinet.GovernmentTerm + 1 });
        Assert.Throws<InvalidOperationException>(() => ConferenceOrder(approved with { Countries = replaced }, "POL", "accept"));
        foreach (var changed in new[]
        {
            signed with { Countries = replaced },
            signed with { Security = state with { Disputes = state.Disputes.SetItem(0, war with { WarSince = world.Date }) } },
            signed with { Security = state with { Disputes = state.Disputes.SetItem(0, war with
                { Partners = [new("BEL", "DEU", "DEU", world.Date, "Defense", true)] }) } }
        })
        {
            var after = NextConference(changed, 1);
            Assert.Equal("Suspended", after.Network!.Conferences.Single().Phase);
            Assert.Empty(after.CeasefireOffers ?? []);
        }
        var local = new CeasefireOffer(Guid.NewGuid(), war.Id, war.WarSince!.Value, "CZE", "DEU", 14,
            world.Date, world.Date.AddDays(10), world.Date, true, world.Date.AddDays(1), world.Date.AddDays(15),
            RegionId: war.Battles[0].RegionId);
        var onlyOne = NextConference(signed with { Security = state with { CeasefireOffers = [local] } }, 1);
        Assert.Equal(local.Id, Assert.Single(onlyOne.CeasefireOffers!.Value).Id);
        Assert.Equal(local.EndsOn, onlyOne.Disputes[0].Battles[0].CeasefireUntil);
        Assert.Null(onlyOne.Disputes[1].Battles[0].CeasefireUntil);
        Assert.Equal("Suspended", onlyOne.Network!.Conferences.Single().Phase);
    }

    [Fact]
    public void LinkedWarsSeparateAnArmsSupplierFromASignatoryAndRecallOpposedMissionsOnce()
    {
        var world = RegionalWars();
        var state = world.Security!;
        var date = world.Date.AddDays(2);
        var first = state.Disputes[0];
        var second = state.Disputes[1] with { SideB = "UKR" };
        var client = state.Defense.Single(f => f.CountryId == "CZE");
        var donor = state.Defense.Single(f => f.CountryId == "FRA");
        var book = WarProduction.Start(donor, Scenario.Security!, date) with { Stock = default };
        var mission = new SupportMission(first.Id, donor.CountryId, client.CountryId, date.AddDays(-12), date.AddDays(7),
            date.AddDays(90), new(100, 10, 0, 0, 0), 200, 0, 0, .75, true, true);
        var abroad = state with
        {
            Defense = state.Defense.Replace(donor, donor with { Sustainment = book }),
            Disputes = [first, second],
            WarRelations = new([mission, mission with { War = second.Id, Recipient = "UKR" }], [], [])
        };
        var network = new ConflictConnections(Scenario).Review(abroad, date);
        var connection = Assert.Single(network.Connections);
        Assert.Equal("FRA", Assert.Single(connection.Suppliers));
        Assert.Empty(connection.Belligerents);
        Assert.Empty(network.Agendas);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var hostile = second with { SideA = "FRA", SideB = "CZE" };
        var crisis = abroad with { Disputes = [first, hostile], WarRelations = new([mission], [], []) };
        WarReadiness Ledger(SecurityState s) => s.Defense.Single(f => f.CountryId == "FRA").Sustainment!;
        var recalled = WartimeDiplomacy.Advance(Scenario, crisis, [first, hostile], date, events);
        Assert.Empty(recalled.WarRelations!.Missions);
        Assert.Equal(100, Ledger(recalled).Stock.Shells);
        var repeated = WartimeDiplomacy.Advance(Scenario, recalled, [first, hostile], date, events);
        Assert.Equal(100, Ledger(repeated).Stock.Shells);
        Assert.Single(events, e => e.Type == "mission_recalled");
        var delivered = crisis with { WarRelations = new([mission with { Delivered = true }], [], []) };
        var retained = WartimeDiplomacy.Advance(Scenario, delivered, [first, hostile], date, events);
        Assert.Equal(0, Ledger(retained).Stock.Shells);
        Assert.True(WartimeDiplomacy.Need(first, client.CountryId, null, 2) >
            WartimeDiplomacy.Need(first, client.CountryId, null, 1));
    }

    [Fact]
    public void LinkedWarsRequireAnActiveLandFrontAndRecentIncidentForBorderEscalation()
    {
        var world = RegionalWars();
        var date = world.Date;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var link = Scenario.Security!.FormationNetwork!.Links.First(l => !l.FleetOnly && !l.SeaCrossing &&
            owners.GetValueOrDefault(l.From) == "DEU" && owners.GetValueOrDefault(l.To) is not (null or "CZE" or "DEU"));
        var neighbor = owners[link.To];
        var war = world.Security!.Disputes[0];
        var battle = war.Battles[0] with { RegionId = link.From };
        war = war with { Battles = [battle] };
        var state = world.Security with { Disputes = [war], Network = null };
        var index = new ConflictConnections(Scenario);
        SecurityState Assess(SecurityState current, DateOnly on) => current with { Network = index.Review(current, on) };
        FrontierExposure? Pressure(SecurityState current, DateOnly on) =>
            new BilateralIssues(Scenario.Security!, current, on).Frontier(neighbor, "CZE");
        Assert.Null(Pressure(Assess(state, date), date));
        var active = Assess(state with { WarRelations = new([], [], [new(neighbor, "CZE", date, 2)]) }, date);
        var threat = Pressure(active, date);
        Assert.NotNull(threat);
        Assert.Equal(2, threat.Incidents);
        Assert.Equal(threat, Pressure(Assess(active, date), date));
        Assert.Null(Pressure(Assess(active, date.AddDays(181)), date.AddDays(181)));
        var paused = active with { Disputes = [war with { Battles = [battle with { CeasefireUntil = date.AddDays(14) }] }] };
        Assert.Null(Pressure(Assess(paused, date), date));
    }

    [Fact]
    public void LinkedWarsObserveEveryArmisticeAndDoNotRatifyAroundAVeto()
    {
        var world = RegionalWars();
        foreach (var id in new[] { "CZE", "DEU", "POL" })
            world = ConferenceOrder(world, id, id == "CZE" ? "propose" : "accept");
        var effective = NextConference(world, 1, false);
        var quiet = new ConflictHistory(world.Date.AddDays(-20), world.Date, "Talks", 90, 60, 0,
            2, 65, 75, 0, [], [], QuietDays: 30);
        var first = effective.Disputes[0] with { Chronicle = quiet };
        var second = effective.Disputes[1] with { Chronicle = quiet };
        var agreed = world with { Security = effective with { Disputes = [first, second] } };
        var veto = world with
        {
            Security = effective with { Disputes = [first, second with { Chronicle = quiet with { ConsentB = 20 } }] }
        };
        Assert.False(RegionalConferences.Ratified(NextConference(agreed, 27), first));
        var denied = NextConference(veto, 29);
        Assert.False(RegionalConferences.Ratified(denied, first));
        var ready = NextConference(agreed, 29);
        Assert.True(RegionalConferences.Ratified(ready, first));
        Assert.True(RegionalConferences.Ratified(ready, second));
        var on = world.Date.AddDays(29);
        var done = ready with { Disputes = [first with { PeaceOn = on }, second with { PeaceOn = on }] };
        var result = RegionalConferences.Resolve(done, on, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal("Settled", result.Network!.Conferences.Single().Phase);
    }

    [Fact]
    public void LinkedWarsProjectionShowsOnlyDatedFactsAndLiveActions()
    {
        var world = RegionalWars();
        var original = Assert.IsType<ConflictIndicators>(ConflictViews.Indicators(world));
        Assert.Equal(2, original.For(["CZE"]).Count);
        Assert.Equal(2, original.For(["CZE", "POL"]).Count);
        Assert.Equal(0, original.For(["NOR"]).Count);
        JsonElement View(WorldState state, string id, bool live) => JsonSerializer.SerializeToElement(
            ConflictViews.Network(state, id, live, []), JsonSerializerOptions.Web);
        Assert.Equal("first", View(world, "CZE", true).GetProperty("invite").GetProperty("dispute").GetString());
        Assert.Equal(JsonValueKind.Null, View(world, "CZE", false).GetProperty("invite").ValueKind);
        var invited = ConferenceOrder(world, "CZE", "propose");
        Assert.True(View(invited, "POL", true).GetProperty("conferences")[0].GetProperty("canVote").GetBoolean());
        Assert.False(View(invited, "POL", false).GetProperty("conferences")[0].GetProperty("canVote").GetBoolean());
        Assert.Equal(JsonValueKind.Null, View(invited, "ISL", true).ValueKind);
        var network = invited.Security!.Network!;
        var restored = JsonSerializer.Deserialize<ConflictNetwork>(JsonSerializer.Serialize(network))!;
        var reloaded = invited with { Security = invited.Security with { Network = restored } };
        Assert.Equal(2, ConferenceOrder(reloaded, "DEU", "accept").Security!.Network!.Conferences[0].Signatures.Length);
        Assert.Equal(JsonValueKind.Null, View(invited with { Date = invited.Date.AddDays(-1) }, "POL", true).ValueKind);
    }
}
