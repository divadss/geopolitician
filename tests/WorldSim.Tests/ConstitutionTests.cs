using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ConstitutionTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
    private static WorldState Until(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date) state = engine.Advance(state, true);
        return state;
    }

    [Fact]
    public void RatificationTransfersResidentsAndStocksAndSurvivesAReplay()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = Until(engine, engine.Create(), new(2000, 2, 1));
        var review = engine.Advance(opening, true);
        var plans = review.Constitution!.Processes;
        Assert.Contains(plans, p => p.Id == "CAT" && p.Regions.Length == 4);
        Assert.Contains(plans, p => p.Id == "TIB" && !p.Mandates.Single().Consent);
        Assert.Contains(plans, p => p.Id == "USE" && p.Members.Length == 15);
        Assert.Contains(plans, p => p.Id == "CSK");
        var consent = plans.Where(p => p.Id is "CAT" or "TIB" or "CSK").Select(p => p with
        {
            Updated = opening.Date.AddYears(-1),
            Stage = "Ratified",
            Years = 3,
            Mandates = [.. p.Mandates.Select(v => v with { Support = 95, Consent = true, Turnout = 78 })]
        }).ToImmutableArray();
        var simulated = opening with
        {
            Constitution = new(consent, [], []),
            Countries = [.. opening.Countries.Select(c => c.Id is "CHN" or "ESP" or "CZE" or "SVK" ? Approve(c) : c)]
        };
        var world = engine.Advance(simulated, true);
        Assert.Equal(2, world.Constitution!.States.Length);
        Assert.Equal("CSK", Assert.Single(world.Constitution.Federations).Id);
        Assert.Equal(200, world.Countries.Length);
        var changed = scenario.At(world);
        Assert.Equal(4, changed.Countries.Single(c => c.Id == "CAT").Regions.Length);
        Assert.Equal("CN-XZ", changed.Countries.Single(c => c.Id == "TIB").Regions.Single().Id);
        Assert.Equal(opening.Regions.OrderBy(r => r.Id), world.Regions.OrderBy(r => r.Id));
        Assert.Equal(opening.Countries.Sum(c => c.Development?.Observation.Population), world.Countries.Sum(c => c.Development?.Observation.Population));
        foreach (var state in world.Constitution.States)
        {
            var parent = opening.Countries.Single(c => c.Id == state.Parent);
            var pair = world.Countries.Where(c => c.Id == state.Parent || c.Id == state.Id).ToArray();
            Assert.Equal(parent.Debt, pair.Sum(c => c.Debt), 5);
            var retained = pair.Single(c => c.Id == parent.Id).Progress!.Minerals;
            var released = pair.Single(c => c.Id == state.Id).InheritedMinerals;
            foreach (var (index, mine) in parent.Progress!.Minerals.Index())
            {
                Assert.Equal(mine.Reserves, retained[index].Reserves + released[index].Reserves, 1e-6);
                Assert.Equal(mine.Capacity, retained[index].Capacity + released[index].Capacity, 1e-6);
                Assert.Equal(mine.Inventory, retained[index].Inventory + released[index].Inventory, 1e-6);
                Assert.Equal(mine.Extracted, retained[index].Extracted);
                Assert.Equal(0, released[index].Exported + released[index].Extracted + released[index].Imported);
                if (mine.Deposit is { } deposit)
                    Assert.Equal(deposit.AnnualTonnes,
                        retained[index].Deposit!.AnnualTonnes + released[index].Deposit!.AnnualTonnes, 1e-6);
            }
            Assert.Equal(parent.PublicAccounts!.Taxes!.Outstanding, pair.Sum(c => c.PublicAccounts!.Taxes!.Outstanding), 6);
            Assert.Equal(parent.Debt, pair.Sum(c => c.PublicAccounts!.BeforeTransfer!.Debt), 6);
            Assert.Equal(parent.Budget!.Cash, pair.Sum(c => c.Budget!.Cash), 5);
            Assert.Equal(parent.Banking?.Balance.Deposits ?? 0, pair.Sum(c => c.Banking?.Balance.Deposits ?? 0), 5);
            Assert.Equal(parent.EconomyReport!.External.ReservesUsd,
                pair.Sum(c => c.InheritedReservesUsd ?? c.EconomyReport!.External.ReservesUsd), 6);
            Assert.All(pair, c => Assert.Equal(c.Development!.Observation.Population,
                c.Development.Ages.Children + c.Development.Ages.WorkingAge + c.Development.Ages.Seniors));
        }
        var options = ScenarioLoader.JsonOptions;
        var copy = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(world, options), options)!;
        var replay = new WorldEngine(scenario);
        Assert.True(replay.CanRestore(copy));
        Assert.True(engine.CanRestore(opening));
        var end = new DateOnly(2000, 4, 1);
        var actual = Until(engine, world, end);
        foreach (var state in world.Constitution.States)
        {
            var pair = actual.Countries.Where(c => c.Id == state.Parent || c.Id == state.Id).ToArray();
            Assert.All(pair, c => Assert.True(c.InheritedMinerals.IsDefault));
            Assert.Equal(MaterialMarket.AnnualValue(opening.Countries.Single(c => c.Id == state.Parent)),
                pair.Sum(MaterialMarket.AnnualValue), 1e-6);
            var split = pair.Select(c => c.PublicAccounts!.Months.Single(row => row.First == opening.Date)).ToArray();
            Assert.Equal(0, split.Sum(row => row.CashTransferred), 5);
            Assert.Equal(0, split.Sum(row => row.DebtTransferred), 5);
            Assert.Equal(0, split.Sum(row => row.ClaimsTransferred), 5);
            Assert.Equal(0, split.Sum(row => row.ArrearsTransferred), 5);
            Assert.Contains(split, row => row.ClaimsTransferred < 0);
            foreach (var c in pair)
            {
                var ledger = c.PublicAccounts!;
                Assert.Null(ledger.BeforeTransfer);
                Assert.Equal(0, ledger.Months[^1].DebtTransferred);
                Assert.Equal(0, ledger.Months[^1].ClaimsTransferred);
                var row = ledger.Months.Single(r => r.First == opening.Date);
                Assert.Equal(row.Debt, row.OpeningDebt + row.Borrowing - row.Redemption + row.Revaluation -
                    row.Relief - row.DebtTransferred, 5);
                Assert.Equal(row.Cash, row.OpeningCash + row.Charges.Revenue.Total - row.Paid + row.Borrowing -
                    row.Redemption - row.AssetPurchases - row.CashTransferred, 5);
            }
        }
        var restored = Until(replay, replay.RestoreSecurity(replay.RestoreElections(copy)), end);
        foreach (var id in new[] { "CAT", "TIB", "ESP", "CHN", "CZE", "SVK" })
        {
            var c = actual.Countries.Single(c => c.Id == id);
            Assert.NotNull(c.Politics);
            Assert.NotNull(c.EconomyReport);
            Assert.Equal(JsonSerializer.Serialize(c.EconomyReport, options),
                JsonSerializer.Serialize(restored.Countries.Single(r => r.Id == id).EconomyReport, options));
            Assert.Equal(JsonSerializer.Serialize(c.PublicAccounts, options),
                JsonSerializer.Serialize(restored.Countries.Single(r => r.Id == id).PublicAccounts, options));
        }
        Assert.All(actual.Countries.Where(c => c.Id is "CZE" or "SVK"),
            member => Assert.Equal("CSK", member.EconomyReport!.Customs!.Authority));
        Assert.Equal(198, scenario.Countries.Length);
    }

    [Fact]
    public void CzechSlovakTalksRemainExceptionalEvenUnderContinuousMajoritySupport()
    {
        var engine = new WorldEngine(Load());
        var plans = engine.Initiatives().ToArray();
        var csk = plans.Single(p => p.Id == "CSK");
        Assert.All(plans.Where(p => p.Id != "CSK"), p => Assert.True(p.AnnualOpening > csk.AnnualOpening));
        var admitted = 0;
        for (var seed = 0; seed < 100000; seed++)
            for (var year = 2000; year < 2025; year++)
                if (WorldEngine.ConstitutionalOpening(seed, new(year, 2, 2), csk.Id, csk.AnnualOpening))
                {
                    admitted++;
                    break;
                }
        Assert.InRange(admitted, 400, 600);
    }

    [Fact]
    public void FederationNeedsSustainedSupportAndEveryMembersVote()
    {
        var scenario = Load();
        var eu = scenario.History!.Organizations.Single(o => o.Id == "EU").Members;
        var seed = Enumerable.Range(1, 100000).First(s =>
            RandomEventCalendar.Sample(s, new(2001, 2, 2), "constitutional-opening", "USE") < .002 &&
            RandomEventCalendar.Sample(s, new(1998, 1, 1), "constitutional-mood", "USE") > .9);
        var engine = new WorldEngine(scenario with { EventSeed = seed });
        var opening = Until(engine, engine.Create(), new(2000, 2, 1));
        CountryState Mobilize(CountryState c)
        {
            if (!eu.Contains(c.Id)) return c;
            var government = Approve(c);
            var practice = government.Institutions!.Practice;
            return government with
            {
                Institutions = government.Institutions with
                {
                    Practice = practice with
                    { Axes = practice.Axes with { InternationalOpenness = 100 } }
                },
                Politics = government.Politics! with { Turnout = 80, Power = government.Politics.Power with { Stability = 95 } },
                Society = government.Society! with
                {
                    Relations = [.. eu.Where(m => m != c.Id)
                    .Select(m => new DiplomaticMemory(m, 99, 1, 0, opening.Date))]
                }
            };
        }
        var high = opening with { Countries = [.. opening.Countries.Select(Mobilize)] };
        WorldState Year(WorldState state, int year) => engine.ReviewConstitution(state with
        { Date = new(year, 2, 2), Events = [] });
        static ConstitutionalProcess Plan(WorldState w) => w.Constitution!.Processes.Single(p => p.Id == "USE");
        var first = Year(high, 2000);
        Assert.Equal("Monitoring", Plan(first).Stage);
        var talks = Year(first, 2001);
        Assert.Equal("Negotiations", Plan(talks).Stage);
        var no = Year(talks with
        {
            Countries = [.. talks.Countries.Select(c => c.Id != "FRA" ? c :
            c with { Politics = c.Politics! with { Turnout = 30 } })]
        }, 2002);
        Assert.Equal("Rejected", Plan(no).Stage);
        Assert.Equal(Plan(no), Plan(Year(no, 2003)));
        var vote = Year(talks, 2002);
        Assert.Equal("Ratified", Plan(vote).Stage);
        var union = Year(vote, 2003);
        var federal = Assert.Single(union.Constitution!.Federations, f => f.Id == "USE");
        Assert.Equal(15, federal.Members.Length);
        Assert.Equal("Federation", Plan(union).Stage);
        Assert.Contains(union.Events, e => e.CauseId == Plan(vote).EventId);
    }

    [Fact]
    public void CatalogueUsesDistinctRealMapSubsetsAndIndependentConstituencies()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var countries = scenario.Countries.ToDictionary(c => c.Id);
        var plans = engine.Initiatives().ToDictionary(p => p.Id);
        Assert.Equal(75, plans.Count);
        Assert.Equal(58, plans.Values.Count(p => p.Members.Length == 1));
        Assert.Equal(16, plans.Values.Count(p => p.Union));
        var regions = countries.Values.SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
        foreach (var p in plans.Values)
        {
            Assert.False(countries.ContainsKey(p.Id) || regions.Contains(p.Id));
            Assert.All(p.Members, m => Assert.True(countries.ContainsKey(m)));
            var parent = countries[p.Members[0]];
            Assert.True(p.Regions.Length < parent.Regions.Length);
            Assert.Equal(p.Regions.Length, parent.Regions.Count(r => p.Regions.Contains(r.Id)));
            Assert.Equal(p.Members.Length, p.Members.Distinct().Count());
        }
        var world = Until(engine, engine.Create(), new(2000, 2, 2));
        var processes = world.Constitution!.Processes.ToDictionary(p => p.Id);
        foreach (var id in new[] { "BIA", "CNY", "ZAN", "SBR" })
            Assert.Equal(plans[id].Regions, processes[id].Mandates.Select(v => v.Member));
        Assert.Equal("Recognition", processes["ABK"].Kind);
        Assert.Equal("Recognition", processes["SML"].Kind);
        Assert.Equal("Status referendum", processes["XPR"].Kind);
        Assert.Contains("Flanders", processes["WAL"].Reason);
        Assert.False(processes["CRN"].Mandates.Single().Consent);
        Assert.True(processes["XFO"].Mandates.Single().Consent);
        Assert.All(processes.Values, p => Assert.True(p.Stage is "Monitoring" or "Negotiations" or "Peace agreement" or "Suspended", p.Stage));
    }

    [Fact]
    public void SmallIslandCanSeparateWithoutAlsoJoiningTheParentsFederation()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = Until(engine, engine.Create(), new(2000, 2, 1));
        var votes = engine.Advance(opening, true).Constitution!.Processes
            .Where(p => p.Id is "XFO" or "NDF" or "ABK").Select(p => p with
            {
                Updated = opening.Date.AddYears(-1),
                Stage = "Ratified",
                Mandates = [.. p.Mandates.Select(v => v with { Support = 99 })]
            });
        var result = engine.Advance(opening with
        {
            Constitution = new([.. votes], [], []),
            Countries = [.. opening.Countries.Select(c => c.Id is "DNK" or "GEO" ? Approve(c) : c)]
        }, true);
        var change = result.Constitution!;
        Assert.Equal("XFO", Assert.Single(change.States).Id);
        Assert.Equal("Rejected", change.Processes.Single(p => p.Id == "NDF").Stage);
        Assert.Equal("Recognition", change.Processes.Single(p => p.Id == "ABK").Stage);
        Assert.Empty(change.Federations);
        var after = Until(engine, result, new(2000, 3, 1));
        var islands = after.Countries.Single(c => c.Id == "XFO");
        Assert.InRange(islands.Development!.Observation.Population, 1, 49999);
        Assert.NotNull(islands.EconomyReport);
        Assert.Single(scenario.At(after).Countries.Single(c => c.Id == "XFO").Regions);
        Assert.DoesNotContain(scenario.At(after).Countries.Single(c => c.Id == "DNK").Regions, r => r.Id == "FRO");
    }

    [Fact]
    public void IrelandNeedsSeparateMandatesAndOnlyTransfersTheNorthernRegions()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = Until(engine, engine.Create(), new(2000, 2, 1));
        var vote = engine.Advance(opening, true).Constitution!.Processes.Single(p => p.Id == "UIR");
        Assert.Equal(["NIR", "IRL"], vote.Mandates.Select(v => v.Member));
        CountryState Mobilize(CountryState c)
        {
            if (!vote.Members.Contains(c.Id)) return c;
            var government = Approve(c);
            return government with
            {
                Society = government.Society! with
                {
                    Relations = [new DiplomaticMemory(c.Id == "IRL" ? "GBR" : "IRL", 95, 1, 0, opening.Date)]
                }
            };
        }
        WorldState Decide(string? veto) => engine.Advance(opening with
        {
            Countries = [.. opening.Countries.Select(Mobilize)],
            Constitution = new([vote with
            {
                Updated = opening.Date.AddYears(-1),
                Stage = "Ratified",
                Mandates = [.. vote.Mandates.Select(v => v with { Support = v.Member == veto ? 0 : 99 })]
            }], [], [])
        }, true);
        foreach (var side in new[] { "NIR", "IRL" })
            Assert.Equal("Rejected", Decide(side).Constitution!.Processes.Single(p => p.Id == "UIR").Stage);
        var result = Decide(null);
        Assert.Empty(result.Constitution!.States);
        Assert.Empty(result.Constitution.Federations);
        Assert.Equal("Reunified", result.Constitution.Processes.Single(p => p.Id == "UIR").Stage);
        var transferred = result.Security!.Administration!.Value.Where(r => r.Sovereign == "IRL").ToArray();
        Assert.Equal(8, transferred.Length);
        Assert.All(transferred, a =>
        {
            Assert.Contains(a.RegionId, vote.Regions);
            Assert.Equal("GBR", a.RecognizedTerritory);
            Assert.Equal("IRL", a.AccountingAuthority);
        });
        var next = Until(engine, result, new(2000, 3, 1));
        Assert.Equal(8, next.Security!.Administration!.Value.Count(a => a.Sovereign == "IRL"));
        Assert.Equal("Reunified", engine.ReviewConstitution(next with { Date = new(2001, 2, 2) })
            .Constitution!.Processes.Single(p => p.Id == "UIR").Stage);
    }

    [Fact]
    public void ANewFederationHasNoInternalDutiesAndOneExternalSchedule()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var plan = engine.Initiatives().Single(p => p.Id == "ANZ");
        var union = new Federation(plan.Id, plan.Name, plan.Flag, [.. plan.Members], world.Date, "AUS", 70, .2);
        var customs = new CustomsUnion(scenario);
        var month = customs.Review(world with { Constitution = new([], [], [union]) },
            world.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        var ids = world.Countries.Select(c => c.Id).ToList();
        var a = ids.IndexOf("AUS");
        var b = ids.IndexOf("NZL");
        var supplier = ids.IndexOf("USA");
        Assert.Equal(default(IndustrialDuties), month.Quote(a, b).Rates);
        Assert.Equal("ANZ", month.Quote(b, a).Agreement);
        Assert.Equal(0, month.Primary(a, b, true));
        Assert.Equal(0, month.Primary(b, a, false));
        Assert.Equal(month.Quote(a, supplier), month.Quote(b, supplier));
        Assert.Equal(month.Primary(a, supplier, false), month.Primary(b, supplier, false));
        var original = customs.Review(world, world.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.True(original.Primary(a, b, false) > 0);
    }

    [Fact]
    public void ANewStateCanHoldARegionalVoteOnItsOwnCurrentTerritory()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = Until(engine, engine.Create(), new(2000, 2, 1));
        var review = engine.Advance(opening, true);
        var plan = review.Constitution!.Processes.Single(p => p.Id == "CAT");
        var consent = plan with
        {
            Updated = opening.Date.AddYears(-1),
            Stage = "Ratified",
            Years = 3,
            Mandates = [.. plan.Mandates.Select(v => v with { Support = 95, Consent = true, Turnout = 78 })]
        };
        var first = engine.Advance(opening with
        {
            Constitution = new([consent], [], []),
            Countries = [.. opening.Countries.Select(c => c.Id == "ESP" ? Approve(c) : c)]
        }, true);
        Assert.Single(first.Constitution!.States, s => s.Id == "CAT");
        var map = scenario.At(first);
        var child = new WorldEngine(map);
        var area = "ES-GI";
        var date = first.Date.AddYears(5);
        var movement = new RegionalMovement("REG-" + area, "CAT", area, "Girona", .7, .8, .7, .6, .5,
            90, .05, 0, 6, "Petition", null, 0, 0, 5, Transit: true);
        var ballot = new StatusBallot(area, "CAT", movement.Name, movement.Id, null, date.AddMonths(-12),
            date.AddMonths(-3), "Ratified", null, false, ["IRL", "AUT", "CHE"], [new("CAT", 1, true, 0, 0)],
            new(date.AddMonths(-6), 500_000, 0, 0, 300_000, 90_000, 6_000));
        var politics = first.Countries.Single(c => c.Id == "ESP").Politics!;
        var independent = first with
        {
            Date = date,
            Security = first.Security! with { Disputes = [], Occupations = [], Administration = [] },
            Constitution = first.Constitution with
            {
                Order = first.Constitution.Order! with { Movements = [movement], Ballots = [ballot] }
            },
            Countries = [.. first.Countries.Select(c => c.Id != "CAT" ? c : c with
            {
                Politics = politics with { Power = politics.Power with { Competition = 80, Stability = 70, Legitimacy = 70 } },
                Assembly = null
            })]
        };
        var provisional = child.ReviewStatusBallots(independent);
        Assert.Equal("Civil authorities unavailable", Assert.Single(provisional.Constitution!.Order!.Ballots!.Value).Reason);
        var civil = independent with
        {
            Countries = [.. independent.Countries.Select(c => c.Id != "CAT" ? c : c with
            {
                Institutions = c.Institutions! with
                {
                    Government = c.Institutions.Government! with { Authority = RegimeState.Civil, Level = RegimeState.Electoral }
                }
            })]
        };
        var second = child.ReviewConstitution(civil);
        Assert.Equal("Enacted", Assert.Single(second.Constitution!.Order!.Ballots!.Value).Stage);
        Assert.Equal("CAT", second.Constitution.States.Single(s => s.Id == "REG-" + area).Parent);
        var updated = scenario.At(second);
        Assert.Equal("REG-" + area, updated.Countries.Single(c => c.Regions.Any(r => r.Id == area)).Id);
        Assert.Equal(opening.Countries.Sum(c => c.Development?.Observation.Population),
            second.Countries.Sum(c => c.Development?.Observation.Population));
        Assert.Equal(opening.Regions.Length, updated.Countries.Sum(c => c.Regions.Length));
    }

    private static CountryState Approve(CountryState c) => c with
    {
        Institutions = c.Institutions! with
        {
            Practice = c.Institutions.Practice with
            { Axes = c.Institutions.Practice.Axes with { Competition = 90, CivilLiberties = 85 } }
        },
        Politics = c.Politics! with
        {
            Parties = [.. c.Politics.Parties.Select(p => p with
            { Program = p.Program with { Integration = 100 } })]
        }
    };
}
