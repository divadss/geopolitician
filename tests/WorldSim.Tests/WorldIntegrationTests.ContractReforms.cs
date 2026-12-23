using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState ContractCabinet(string id, bool stateless = true)
    {
        var c = RegimeCountry(id);
        var life = c.Politics!;
        var institutions = c.Institutions!;
        var lead = life.Parties.First(p => p.Admitted);
        var platform = ContractReforms.Platform(lead.Program, stateless);
        return c with
        {
            Assembly = new(February.Value.Date, new Dictionary<string, int> { [lead.Id] = c.Assembly!.Seats.Values.Sum() }, [lead.Id]),
            Institutions = institutions with
            {
                Transition = null,
                Government = institutions.Government! with { GoverningParty = lead.Id, Programme = null }
            },
            GovernmentSupport = 88,
            Politics = life with
            {
                Parties = [.. life.Parties.Select(p => p with
                {
                    Program = p == lead ? platform : p.Program,
                    Support = p == lead ? 80 : 20d / (life.Parties.Length - 1)
                })],
                Power = life.Power with { Patronage = 10, Lobby = "Business groups" },
                Senate = life.Senate is { Count: > 0 } upper ? new Dictionary<string, int> { [lead.Id] = upper.Values.Sum() } : null,
                Trust = 80
            },
            Society = c.Society! with { Administration = 90 },
            Budget = new(100, 25, 10, 0, 0, 0, 50)
        };
    }

    private static CountryState ContractMonths(CountryState c, int months, ImmutableArray<WorldEvent>.Builder events)
    {
        var start = c.Institutions!.ContractReform?.Reviewed ?? February.Value.Date;
        for (var month = 1; month <= months; month++)
            c = ContractReforms.Review(c, start.AddMonths(month), 12, events);
        return c;
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IND")]
    public void ContractReformRequiresSeparateAuthorityForTheFinalTransfer(string id)
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = ContractCabinet(id, false);
        var limited = ContractMonths(c, 80, events);
        Assert.True(limited.Institutions!.HasState);
        Assert.Equal("Minarchism", limited.Institutions.Arrangement);
        Assert.Equal(ContractReforms.Minimal, limited.Institutions.ContractReform!.Progress);
        Assert.InRange(limited.IncomeTaxRate, .001, c.IncomeTaxRate);
        Assert.DoesNotContain(events, e => e.Title.Contains("referendum"));
        var next = ContractCabinet(id);
        var converted = ContractMonths(limited with { Politics = next.Politics }, 30, events);
        Assert.False(converted.Institutions!.HasState);
        Assert.True(converted.Institutions.UsesMoney);
        Assert.Null(converted.Institutions.SuspendedPractice);
        Assert.Null(converted.Politics);
        Assert.Null(converted.Assembly);
        Assert.Equal(0, converted.IncomeTaxRate);
        var poll = Assert.Single(events, e => e.Title == "Contract referendum scheduled");
        Assert.Equal(poll.Date.AddMonths(3), Assert.Single(events, e => e.Title == "Contract referendum approved").Date);
        foreach (var rules in new[] { converted.Institutions.Laws, converted.Institutions.Practice })
        {
            Assert.Equal(InstitutionRules.Contract, rules.Authority);
            Assert.Equal(0, rules.Financing.Tax);
            Assert.Equal(1, rules.Financing.Total, 8);
            Assert.Equal(1, rules.Ownership.Services.Total, 8);
            Assert.True(rules.Ownership.Services.Private >= .6);
            Assert.True(rules.ProviderChoice >= 60);
        }
        Assert.False(CivicContinuity.Authority(converted, poll.Date.AddYears(2), events).Institutions!.HasState);
    }

    [Fact]
    public void ContractReformStopsOnLossOfMandateOrOppositionAndCanLoseTheVote()
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = ContractCabinet("CZE");
        var first = ContractMonths(c, 8, events);
        var initial = first.Institutions!.ContractReform!;
        var caretaker = ContractMonths(first with { Assembly = c.Assembly! with { Caretaker = true } }, 1, events);
        Assert.Equal("Reform suspended", caretaker.Institutions!.ContractReform!.Stage);
        Assert.Equal(initial.Progress, caretaker.Institutions.ContractReform.Progress);
        var blocked = ContractMonths(first with
        {
            Politics = first.Politics! with
            {
                Power = first.Politics.Power with { Lobby = "Trade unions", Patronage = 100 }
            },
            Institutions = first.Institutions with
            {
                Government = first.Institutions.Government! with { StrikeMonths = 4, Protest = 80 }
            }
        }, 1, events);
        Assert.Equal(initial.Progress, blocked.Institutions!.ContractReform!.Progress);
        var minority = c with
        {
            Assembly = c.Assembly! with
            {
                Seats = new Dictionary<string, int> { [c.Assembly.Cabinet![0]] = 40, ["opposition"] = 60 }
            }
        };
        Assert.Null(ContractMonths(minority, 1, events).Institutions!.ContractReform);
        var upperVeto = c with { Politics = c.Politics! with { Senate = new Dictionary<string, int> { ["opposition"] = 81 } } };
        Assert.Null(ContractMonths(upperVeto, 1, events).Institutions!.ContractReform);
        var weak = first with
        {
            Politics = first.Politics! with
            {
                Parties = [.. first.Politics.Parties.Select(p => p with { Support = p.Program.StateScope == 0 ? 8 : p.Support })]
            }
        };
        var rejected = ContractMonths(weak, 42, events);
        var result = rejected.Institutions!.ContractReform!;
        Assert.True(result.Yes < 50);
        Assert.Equal("Contract referendum rejected", result.Stage);
        Assert.True(rejected.Institutions.HasState);
        Assert.Equal(result, JsonSerializer.Deserialize<ContractReform>(JsonSerializer.Serialize(result)));
        Assert.True(rejected.IncomeTaxRate > 0);
        Assert.Single(events, e => e.Title == "Contract referendum rejected");
    }

    [Fact]
    public void ContractReformCanDelegateOneRegionWithoutChangingTheNationalGovernment()
    {
        var c = ContractCabinet("CZE");
        var life = c.Politics!;
        var index = life.Parties.IndexOf(life.Parties.First(p => p.Program.StateScope == 0));
        var first = life.Regions[0] with
        {
            Council = life.Parties[index].Name,
            Authority = 85,
            Support = [.. life.Parties.Select(p => p.Program.StateScope == 0 ? 90d : 0d)]
        };
        var institutions = c.Institutions!;
        c = c with
        {
            Assembly = c.Assembly! with { Seats = new Dictionary<string, int> { [life.Parties[index].Id] = 20, ["others"] = 80 } },
            Institutions = institutions with
            {
                Practice = institutions.Practice with
                {
                    Axes = institutions.Practice.Axes with { Decentralization = 85 }
                }
            },
            Politics = life with { Regions = [first, .. life.Regions.Skip(1).Select(r => r with { Council = null })] }
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var result = ContractMonths(c, 60, events);
        Assert.True(result.Institutions!.HasState);
        Assert.Null(result.Institutions.ContractReform);
        Assert.Equal(c.IncomeTaxRate, result.IncomeTaxRate);
        Assert.Equal(1, ContractReforms.Share(result, first.Id));
        Assert.Equal(0, ContractReforms.Share(result, life.Regions[1].Id));
        Assert.Equal(first.Id, Assert.Single(events, e => e.Title == "Contract referendum approved").RegionId);
    }

    [Fact]
    public void ContractReformRespectsCommonOwnershipAndActualFeeCollections()
    {
        var c = ContractCabinet("CZE");
        var rules = c.Institutions!.Practice;
        var protectedServices = new OwnershipShares(.15, .15, .2, .5);
        var practice = rules with { Ownership = rules.Ownership with { Services = protectedServices } };
        c = c with { Institutions = c.Institutions with { Practice = practice } };
        var result = ContractMonths(c, 80, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.True(result.Institutions!.HasState);
        Assert.Equal(ContractReforms.Minimal, result.Institutions.ContractReform!.Progress);
        Assert.Equal(.5, result.Institutions.Practice.Ownership.Services.Common);
        Assert.Equal(.2, result.Institutions.Practice.Ownership.Services.Cooperative);
        var account = February.Value.Regions.First(r => r.Accounts != null).Accounts!;
        Assert.Equal(1, PublicServiceModel.ServiceCoverage(1, account));
        var order = account with { ContractOrders = 100, ContractServices = 0 };
        Assert.Equal(0, PublicServiceModel.ServiceCoverage(1, order));
        Assert.Equal(.5, PublicServiceModel.ServiceCoverage(.5, order));
        Assert.Equal(.75, PublicServiceModel.ServiceCoverage(.5, order with { ContractServices = 50 }));
    }

    [Fact]
    public void ContractReformBeginsAtTheFullWorldMonthlyClose()
    {
        var world = February.Value;
        var c = RegimeCountry("CZE");
        var country = ContractCabinet(c.Id);
        var engine = new WorldEngine(Scenario);
        world = world with { Countries = world.Countries.Replace(c, country) };
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var updated = world.Countries.Single(x => x.Id == c.Id);
        Assert.True(updated.Institutions!.HasState);
        var lead = PoliticalMonth.IncumbentId(updated);
        var senate = updated.Politics!.Senate;
        var cabinet = updated.Assembly!;
        Assert.True(updated.Institutions.ContractReform != null,
            $"Lead {lead}, seats {cabinet.Seats.GetValueOrDefault(lead!)}, senators {senate?.GetValueOrDefault(lead!)}, " +
            $"caretaker {cabinet.Caretaker}, approval {updated.GovernmentSupport}, arrears {updated.Budget?.PaymentArrears}, " +
            $"programme {updated.Institutions.Government?.Programme}, scope {updated.Politics.Parties.FirstOrDefault(p => p.Id == lead)?.Program.StateScope}");
        Assert.InRange(updated.Institutions.ContractReform.Progress, .0001, .05);
        Assert.True(updated.IncomeTaxRate < country.IncomeTaxRate);
        Assert.True(engine.CanRestore(world));
    }

    [Fact]
    public void ContractReformSettlesTheFirstStatelessMonthInTheFullWorld()
    {
        var world = February.Value;
        var c = RegimeCountry("CZE");
        var converted = ContractMonths(ContractCabinet(c.Id), 75, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.False(converted.Institutions!.HasState);
        var charter = converted.Institutions.ContractReform!;
        var country = converted with
        {
            Institutions = converted.Institutions with
            {
                Since = world.Date,
                ContractReform = charter with
                {
                    Started = world.Date.AddYears(-5),
                    Reviewed = world.Date,
                    MinimalSince = world.Date.AddYears(-1)
                }
            }
        };
        var engine = new WorldEngine(Scenario);
        world = world with { Countries = world.Countries.Replace(c, country) };
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var settled = world.Countries.Single(x => x.Id == c.Id);
        Assert.False(settled.Institutions!.HasState);
        Assert.Equal(0, settled.IncomeTaxCollected);
        Assert.Equal(0, settled.SalesTaxCollected);
        var ids = Scenario.Countries.Single(x => x.Id == c.Id).Regions.Select(r => r.Id).ToHashSet();
        foreach (var region in world.Regions.Where(r => ids.Contains(r.Id)))
        {
            var a = region.Accounts!;
            Assert.True(a.ContractServices > 0);
            Assert.True(a.ContractOrders >= a.ContractServices);
            Assert.Equal(0, a.IncomeTax + a.PayrollContributions + a.Production.ProductTaxes);
            Assert.Equal(a.Production.Gdp, a.Expenditure.Gdp, 5);
        }
        Assert.True(engine.CanRestore(world));
    }
}
