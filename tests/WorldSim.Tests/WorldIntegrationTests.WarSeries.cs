using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void WarSeriesSubdivisionPreservesControlPersonnelAndPockets()
    {
        ImmutableArray<ContactSector> sectors =
        [
            new(.1, .7, .4, .4) { EngagedA = 1, EngagedB = 253, PocketA = 4 },
            new(.6, .2, .5, .2) { EngagedA = 113, EngagedB = 44 }
        ];
        var divided = FieldOperations.Subdivide(sectors);
        Assert.Equal(4, divided.Length);
        Assert.Equal(sectors.Sum(x => x.EngagedA), divided.Sum(x => x.EngagedA));
        Assert.Equal(sectors.Sum(x => x.EngagedB), divided.Sum(x => x.EngagedB));
        Assert.Equal(sectors.Average(x => x.A), divided.Average(x => x.A), 9);
        Assert.Equal(sectors.Average(x => x.B), divided.Average(x => x.B), 9);
        Assert.All(divided.Take(2), x => Assert.Equal(4, x.PocketA));
    }

    [Fact]
    public void WarSeriesOnlyAnActualCeasefireCanFreezeAnExpedition()
    {
        var world = February.Value;
        var state = world.Security!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = world.Date.AddDays(185);
        var war = new CampaignViability(Scenario).Advance([Claim("FJI", "CZE", "CZ-10", world.Date)],
            state, world.Countries.ToDictionary(c => c.Id), state.Defense.ToDictionary(f => f.CountryId), date, events).Single();
        var history = war.Chronicle! with { QuietDays = 184 };
        Assert.NotNull(history.Operation);
        var council = history.Strategy!;
        WarStrategy Bargain(ConflictHistory h, WarStrategy strategy) =>
            WarStrategyCalendar.Bargain(war, h, strategy, date, events);
        Assert.Null(Bargain(history, council).FrozenSince);
        Assert.Null(Bargain(history, council with { FrozenSince = date.AddDays(-1) }).FrozenSince);
        Assert.Equal(date, Bargain(history with { FirstContact = world.Date, LastContact = world.Date }, council).FrozenSince);
    }

    [Fact]
    public void WarSeriesCompactsRequireCurrentConsentAndDoNotMergePeace()
    {
        var world = February.Value;
        var date = world.Date.AddMonths(1);
        string[] ids = ["CAN", "GBR", "AUS"];
        var countries = world.Countries.ToDictionary(c => c.Id, c => c with { GovernmentSupport = 75 });
        var state = world.Security! with { DefensePacts = [new("pact", "Pact", Scenario.Start, false, [.. ids], 90, [])] };
        var forces = state.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null });
        var calendar = new CampaignViability(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        string[] goals = ["US-MI", "US-ME", "US-CA"];
        var wars = ids.Select((id, i) => Claim(id, "USA", goals[i], world.Date)).ToImmutableArray();
        var joined = calendar.Advance(wars, state, countries, forces, date, events);
        Assert.All(joined, w => Assert.Equal(2, CampaignViability.Partners(w, w.Initiator!).Count()));
        Assert.Single(joined.Select(w => w.Chronicle!.Operation!.Command!.Leader).Distinct());
        countries["GBR"] = countries["GBR"] with { GovernmentSupport = 0 };
        var left = calendar.Advance(joined, state, countries, forces, date.AddDays(1), events);
        Assert.Empty(CampaignViability.Partners(left[1], "GBR"));
        Assert.Equal("AUS", Assert.Single(CampaignViability.Partners(left[0], "CAN")));
        Assert.All(left, w => Assert.Null(w.PeaceOn));
        var op = left[0].Chronicle!.Operation!;
        var target = left[0].Chronicle!.Strategy!.Members[0].Primary;
        double Outlook(int idle) => CampaignCommand.Outlook(target, 70, op with { IdleDays = idle }, forces["CAN"], false);
        Assert.Equal(Outlook(1), Outlook(13));
        Assert.True(Outlook(90) < Outlook(30));
        Assert.Equal("Defence", CampaignCommand.Stage(op with { StandDown = null, Posture = "Mobilize" }, null, true));
    }
}
