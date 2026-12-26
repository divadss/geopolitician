using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("ITA", "IT670", "IT-DS", 170)]
    [InlineData("JPN", "JP22", "JP13", 267)]
    public void OpeningPartiesDoNotRetrospectivelyChangeElectionReturns(string country, string former, string lead, int held)
    {
        var definition = Scenario.Countries.Single(d => d.Id == country);
        var chamber = definition.Assembly!;
        var sitting = Assert.IsType<ParliamentaryGroups>(chamber.Caucuses);
        var elected = AssemblyCalendar.Initialize(chamber, chamber.Opening.Date)!;
        var active = AssemblyCalendar.Initialize(chamber, sitting.Since)!;
        Assert.Contains(former, elected.Seats.Keys);
        Assert.DoesNotContain(former, active.Seats.Keys);
        Assert.Equal(held, active.Seats[lead]);
        Assert.Equal(lead, active.Cabinet![0]);
        Assert.Equal(elected.Election, active.Election);
        Assert.Equal(chamber.Opening.Size, active.Seats.Values.Sum());
        var later = active with { Seats = new Dictionary<string, int> { ["third"] = chamber.Opening.Size } };
        var current = RegimeCountry(country) with { Assembly = later };
        Assert.Same(later, AssemblyCalendar.Restore(current, definition, sitting.Since.AddYears(12)));
        Assert.Same(elected.Seats, AssemblyCalendar.Initialize(chamber with { Caucuses = null }, sitting.Since)!.Seats);
    }

    [Fact]
    public void OpeningPartiesDoNotRestoreThePreElectionSlateWhenAListWithdraws()
    {
        var c = RegimeCountry("VEN");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var initial = def.PoliticalBaseline!.Landscape!.Campaign!;
        Assert.True(initial.Replace);
        Assert.Equal(100d, initial.Support.Values.Sum());
        var life = c.Politics!;
        var protectedPartner = life.PartiesDetail?.Pact.Partners is { Count: > 0 } partners ? partners[0] : null;
        var withdrawn = life.Parties.First(p => !c.Assembly!.Seats.ContainsKey(p.Id) && p.Id != life.Power.Pillar &&
            p.Id != c.ExecutiveCycle?.Officeholder.PartyId && p.Id != protectedPartner);
        var index = life.Parties.IndexOf(withdrawn);
        var month = life with
        {
            Parties = life.Parties.RemoveAt(index),
            Regions = [.. life.Regions.Select(r => r with { Support = [.. r.Support.Where((_, i) => i != index)] })]
        };
        var later = ClosePoliticalMonth(c with { Politics = month }, def, life.AsOf.AddMonths(1));
        Assert.DoesNotContain(later.Politics!.Parties, p => p.Id == withdrawn.Id || p.Id == "VE602");
        Assert.Equal(50, later.Assembly!.Seats["VE602"]);
        Assert.Same(initial, def.PoliticalBaseline.Landscape.Campaign);
    }

    [Fact]
    public void OpeningPartiesAllowNoDuplicateEndorsementAndRequireARealConstituency()
    {
        var def = Scenario.Countries.Single(d => d.Id == "IND");
        var profile = def.PoliticalBaseline!.Landscape!;
        var example = def with { Id = "TST" };
        profile.Validate(example);
        var bloc = Assert.Single(profile.Blocs!);
        var member = bloc.Members[0];
        var both = profile with { Blocs = [bloc, bloc with { Name = "Alternative" }] };
        Assert.Throws<InvalidDataException>(() => both.Validate(example));
        var inactive = profile with { Blocs = [new("Alternative", [member, "unknown"])] };
        Assert.Throws<InvalidDataException>(() => inactive.Validate(example));
        var duplicate = profile with { Blocs = [new("Alternative", [member, member])] };
        Assert.Throws<InvalidDataException>(() => duplicate.Validate(example));
        var unknown = profile with
        {
            Bases = new Dictionary<string, PartyBase>
            {
                [member] = new(new Dictionary<string, double> { ["absent"] = 1 })
            }
        };
        Assert.Throws<InvalidDataException>(() => unknown.Validate(example));
        var partial = new OpeningCampaign(new Dictionary<string, double> { [member] = 45 });
        Assert.Throws<InvalidDataException>(() => (profile with { Campaign = partial }).Validate(example));
        Assert.Throws<InvalidDataException>(() => (profile with { Campaign = partial with { Replace = true } }).Validate(example));
        var complete = new OpeningCampaign(new Dictionary<string, double> { [member] = 100 }, true);
        (profile with { Campaign = complete }).Validate(example);
        var parties = RegimeCountry(def.Id).Politics!.Parties.ToList();
        ElectoralAlliances.Endorse(parties, null, [bloc]);
        Assert.True(parties.Count(p => p.Organization?.Bloc == bloc.Name) >= 2);
        foreach (var i in Enumerable.Range(0, parties.Count))
            if (bloc.Members.Contains(parties[i].Id)) parties[i] = parties[i] with { Admitted = false };
        ElectoralAlliances.Endorse(parties, null, [bloc]);
        Assert.DoesNotContain(parties, p => p.Organization?.Bloc == bloc.Name);
    }
}
