using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("GNB")]
    [InlineData("CZE")]
    [InlineData("PRK")]
    public void AutonomousCalendarDoesNotRecycleTermLimitedOrDeceasedHolders(string id)
    {
        var source = Scenario.Countries.Single(d => d.Id == id);
        var profile = source.Leadership!;
        var alternate = source with { Leadership = profile with { FictionalNames = ["first", "second"] } };
        var free = PoliticalOpening.Prepare(alternate, Scenario.Start);
        var office = free.Leadership!;
        Assert.Empty(office.FictionalNames);
        Assert.Equal(profile.Opening, office.Opening);
        Assert.Same(office, PoliticalOpening.Prepare(free, Scenario.Start).Leadership);
        Assert.Equal(2, alternate.Leadership!.FictionalNames.Count);
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var n = 0; n < 250; n++)
        {
            var date = Scenario.Start.AddYears(4 * (n + 1));
            var name = office.NameFor(date, "mandate");
            Assert.StartsWith("office/", name, StringComparison.Ordinal);
            Assert.Equal(LeadershipProfile.OfficeKey(date, "mandate"), name);
            Assert.NotEqual(name, office.NameFor(date, "other"));
            Assert.NotEqual(name, office.NameFor(date, "mandate", name));
            Assert.True(used.Add(name));
        }
    }

    [Fact]
    public void AutonomousCalendarCanInstallDistinctSuccessorsWithoutAnOpeningRoster()
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id) with { Leadership = null };
        var first = ParliamentaryCalendar.AppointHeadOfGovernment(c, def, Scenario.Start.AddYears(12), null, false);
        var next = ParliamentaryCalendar.AppointHeadOfGovernment(first, def, Scenario.Start.AddYears(16), null, false);
        var retained = ParliamentaryCalendar.AppointHeadOfGovernment(next, def, Scenario.Start.AddYears(20), null, true);
        Assert.NotNull(first.ParliamentaryOffices!.HeadOfGovernment.Name);
        Assert.NotEqual(first.ParliamentaryOffices.HeadOfGovernment.Name, next.ParliamentaryOffices!.HeadOfGovernment.Name);
        Assert.Same(next, retained);
    }

    [Fact]
    public void CommitteeHeirNeedsContinuingSupportEvenWithAnEstablishedDynasty()
    {
        Assert.False(ExecutiveCommittee.SupportsRelative(42.99));
        Assert.True(ExecutiveCommittee.SupportsRelative(43));
    }

    [Fact]
    public void AutonomousCalendarSeparatesAllLaterElectoralReturnsFromTheReferenceExperiment()
    {
        var input = Scenario;
        var playable = AutonomousWorld.Open(input);
        var reference = AutonomousWorld.Open(input with { ReferenceExperiment = true });
        Assert.Contains(reference.Countries, d => d.Assembly?.Results.Count > 0);
        Assert.Contains(reference.Countries, d => d.CompetitiveElections?.Presidency?.Ballots.Count > 0);
        Assert.Contains(reference.Countries, d => d.Assembly?.EarlyElectionMotions?.Count > 0);
        Assert.Contains(reference.Countries, d => d.Assembly?.NoConfidenceMotions?.Count > 0);
        Assert.Contains(reference.Countries, d => d.ElectionLaw?.ObservedFollowingPolls?.Count > 0);
        Assert.Contains(reference.Countries, d => d.ExecutiveElectionLaw?.Amendments?.Count > 0);
        Assert.Contains(reference.Countries, d => d.ElectionLaw?.Amendments?.Count > 0);
        Assert.Equal(input.Countries, reference.Countries);
        foreach (var country in playable.Countries)
        {
            var initial = input.Countries.Single(d => d.Id == country.Id);
            var house = country.Assembly;
            if (initial.Assembly?.Opening.Date <= input.Start)
                Assert.Equal(initial.Assembly.Opening, house?.Opening);
            else Assert.Null(house);
            Assert.Empty(house?.Results ?? new Dictionary<int, AssemblyBaseline>());
            Assert.Empty(house?.EarlyElectionMotions ?? []);
            Assert.Empty(house?.NoConfidenceMotions ?? []);
            Assert.Empty(house?.ChamberTransitions ?? []);
            Assert.Empty(house?.ConfidenceWithdrawals ?? []);
            Assert.Empty(house?.PollReviews ?? []);
            Assert.Empty(country.Leadership?.Appointments ?? []);
            Assert.Empty(country.Leadership?.FictionalNames ?? []);
            Assert.Empty(country.ParliamentaryProfile?.Successions ?? []);
            Assert.Empty(country.ElectionLaw?.ObservedFollowingPolls ?? []);
            Assert.All(country.ElectionLaw?.Amendments ?? [], a => Assert.True((a.AdoptedOn ?? a.EffectiveDate) <= input.Start));
            Assert.All(country.ExecutiveElectionLaw?.Amendments ?? [], a => Assert.True((a.AdoptedOn ?? a.EffectiveDate) <= input.Start));
            Assert.False(country.ElectionLaw?.PreviousElection > input.Start);
            Assert.False(country.CompetitiveElections?.Legislature?.Ballots.Count > 0);
            Assert.False(country.CompetitiveElections?.Presidency?.Ballots.Count > 0);
            Assert.Equal(initial.ExecutiveElectionLaw?.Transfer, country.ExecutiveElectionLaw?.Transfer);
            Assert.Equal(initial.ExecutiveElectionLaw?.OpeningRunoff, country.ExecutiveElectionLaw?.OpeningRunoff);
        }
    }

    [Fact]
    public void AutonomousCalendarKeepsADeferredActThatWasAlreadyAdopted()
    {
        var opening = Scenario.Start;
        var country = Scenario.Countries.Single(d => d.Id == "RUS");
        var assembly = country.ElectionLaw!;
        var presidency = country.ExecutiveElectionLaw!;
        var future = opening.AddYears(1);
        var later = opening.AddYears(3);
        var legislative = new ElectionLawAmendment(future, 6, AdoptedOn: opening.AddDays(-1));
        var presidential = new ExecutiveElectionAmendment(future, "law", "Longer term", TermYears: 7, AdoptedOn: opening);
        var current = PoliticalOpening.Prepare(country with
        {
            ElectionLaw = assembly with { Amendments = [legislative, new(later, 9)] },
            ExecutiveElectionLaw = presidency with
            {
                Amendments = [presidential, presidential with { EffectiveDate = later, AdoptedOn = future, TermYears = 9 }]
            }
        }, opening);
        Assert.Equal(legislative, Assert.Single(current.ElectionLaw!.Amendments!));
        var retained = current.ExecutiveElectionLaw!;
        Assert.Equal(presidential, Assert.Single(retained.Amendments!));
        Assert.Equal(presidency.TermYears, retained.RulesFor(opening, later).TermYears);
        Assert.Equal(7, retained.RulesFor(future, later).TermYears);
        Assert.Equal(7, retained.RulesFor(later, later).TermYears);
    }

    [Theory]
    [InlineData("FIN")]
    [InlineData("USA")]
    [InlineData("BRA")]
    [InlineData("RUS")]
    public void AutonomousCalendarPoisonedPresidentialWeightsCannotReachTheContest(string id)
    {
        var input = Scenario.Countries.Single(d => d.Id == id);
        var law = input.ExecutiveElectionLaw!;
        var roster = input.CompetitiveElections!.Presidency!;
        var forged = roster with
        {
            Ballots = new Dictionary<int, ElectionCandidate[]>
            {
                [law.FirstElection.Year] = [new("future", "future", "future", 10000)]
            }
        };
        var first = PoliticalOpening.Prepare(input, Scenario.Start);
        var alternative = PoliticalOpening.Prepare(input with
        {
            CompetitiveElections = input.CompetitiveElections with { Presidency = forged }
        }, Scenario.Start);
        var c = id == "FIN" ? new WorldEngine(Scenario).Create().Countries.Single(c => c.Id == id) : RegimeCountry(id);
        var on = c.ExecutiveCycle!.NextElection;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ExecutiveCalendar.Advance(c, first, on, events);
        Assert.NotEmpty(events);
        Assert.True(vote.ExecutiveCycle!.LastElection == on || vote.ExecutiveCycle.Runoff?.FirstRound == on ||
            vote.ExecutiveCycle.Delegation != null);
        var check = ExecutiveCalendar.Advance(c, alternative, on, null);
        Assert.Equal(JsonSerializer.Serialize(vote.ExecutiveCycle), JsonSerializer.Serialize(check.ExecutiveCycle));
        Assert.DoesNotContain("future", JsonSerializer.Serialize(vote.ExecutiveCycle));
    }

    [Theory]
    [InlineData("HRV")]
    [InlineData("DMA")]
    public void AutonomousCalendarFirstAssemblyPollIgnoresRecordedSeatsAndCabinet(string id)
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Create();
        var c = world.Countries.Single(d => d.Id == id);
        var input = Scenario.Countries.Single(d => d.Id == id);
        var definition = engine.PlayableScenario.Countries.Single(d => d.Id == id);
        var profile = input.Assembly!;
        var poison = profile.Opening with
        {
            Seats = new Dictionary<string, int> { ["future"] = 100 },
            Date = c.NextElection,
            Size = 100,
            Cabinet = ["future"]
        };
        var alternative = PoliticalOpening.Prepare(input with
        {
            Assembly = profile with { Results = new Dictionary<int, AssemblyBaseline> { [c.NextElection.Year] = poison } }
        }, world.Date);
        Assert.Null(c.Politics);
        var changed = ElectionCalendar.Advance(c, definition, c.NextElection, seed: Scenario.EventSeed);
        var check = ElectionCalendar.Advance(c, alternative, c.NextElection, seed: Scenario.EventSeed);
        Assert.Equal(c.NextElection, changed.Assembly!.Election);
        if (profile.Map?.Nonresident is { } plan)
            Assert.Equal(plan.DomesticSeats + plan.Reserved, changed.Assembly.OrdinarySize(null));
        else Assert.Equal(c.Assembly!.Seats.Values.Sum(), changed.Assembly.Seats.Values.Sum());
        Assert.Equal(JsonSerializer.Serialize(changed.Assembly), JsonSerializer.Serialize(check.Assembly));
        Assert.DoesNotContain("future", JsonSerializer.Serialize(changed.Assembly));
    }

    [Fact]
    public void AutonomousCalendarCanDecideEveryOpeningPresidentialContestWithoutRecordedReturns()
    {
        var engine = new WorldEngine(Scenario);
        var january = engine.Create();
        var dated = engine.PlayableScenario.Countries.Where(d => d.ExecutiveElectionLaw != null).ToArray();
        Assert.Equal(93, dated.Length);
        foreach (var original in dated)
        {
            var c = january.Countries.Single(x => x.Id == original.Id);
            var first = c.ExecutiveCycle!;
            if (first.PendingTransition != null)
            {
                Assert.Equal(original.ExecutiveElectionLaw!.Transfer!.Transition, first.PendingTransition);
                continue;
            }

            // Isolate election mechanics from changes in the economy and a possible
            // intervening revolution. January has no monthly party system yet.
            if (first.NextElection >= February.Value.Date) c = RegimeCountry(c.Id);
            var law = c.Politics?.WithParties(original) ?? original;
            var cycle = c.ExecutiveCycle!;
            for (var i = 0; i < 9 && cycle.PendingTransition == null; i++)
            {
                var on = ExecutiveCalendar.NextChange(cycle);
                c = ExecutiveCalendar.Advance(c, law, on);
                var next = c.ExecutiveCycle!;
                Assert.True(ExecutiveCalendar.NextChange(next) > on, $"Non-advancing vote in {c.Id} on {on}");
                cycle = next;
            }
            Assert.True(cycle.PendingTransition?.Winner is { Party.Length: > 0 }, $"Unresolved election in {c.Id}");
            Assert.True(ExecutiveCalendar.IsLivingCandidate(cycle, cycle.PendingTransition.Winner.Name), c.Id);
            if (original.Id is "FIN" or "PLW" or "HRV")
                Assert.NotEqual(first.Officeholder.Name, cycle.PendingTransition.Winner.Name);
            if (original.Id is "PLW" or "UGA")
                Assert.Equal("independent", cycle.PendingTransition.Winner.PartyId);
        }
    }

    [Fact]
    public void AutonomousCalendarRejectsInvalidPresidentialSurveyData()
    {
        var country = Scenario.Countries.Single(d => d.Id == "FIN");
        var data = country.PoliticalBaseline!.Landscape!;
        var prescribed = data.Presidency!;
        Assert.True(prescribed.RegisteredOnly);
        data.Validate(country, Scenario.Start);
        foreach (var wrong in new[]
        {
            prescribed with { AsOf = Scenario.Start.AddDays(1) },
            prescribed with { AsOf = default },
            prescribed with { Support = new Dictionary<string, double> { ["FI1"] = 20, ["future"] = 80 } },
            prescribed with { Support = new Dictionary<string, double> { ["FI1"] = double.NaN, ["FI4"] = 80 } },
            prescribed with { Support = new Dictionary<string, double> { ["FI1"] = 80, ["FI4"] = 80 } },
            prescribed with { IncumbentTicket = "not-registered" },
        })
            Assert.Throws<InvalidDataException>(() => (data with { Presidency = wrong }).Validate(country, Scenario.Start));
    }

    [Theory]
    [InlineData("RUS")]
    [InlineData("TWN")]
    [InlineData("FIN")]
    [InlineData("HRV")]
    [InlineData("UZB")]
    public void AutonomousCalendarCampaignSharesOneElectorateWithIndependentAndLateNominees(string id)
    {
        var country = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        var c = RegimeCountry(id);
        var survey = country.PoliticalBaseline!.Landscape!.Presidency!;
        var on = country.ExecutiveElectionLaw!.FirstElection;
        if (on < c.Politics!.AsOf)
        {
            // The first vote can precede the first round of monthly surveys.
            var world = new WorldEngine(Scenario).Create();
            c = world.Countries.Single(d => d.Id == id);
        }
        var nominees = ExecutiveCampaigns.Nominees(country, c, on, survey).ToArray();
        Assert.True(nominees.Length > 1);
        Assert.Equal(nominees.Length, nominees.DistinctBy(n => n.PartyId).Count());
        Assert.InRange(Math.Abs(100000 - nominees.Sum(n => n.Weight)), 0, nominees.Length);
        if (survey.RegisteredOnly) Assert.All(nominees, n => Assert.True(survey.Support.ContainsKey(n.PartyId)));
        if (!survey.Support.TryGetValue("independent", out var observed)) return;
        var candidate = Assert.Single(nominees, n => n.PartyId == "independent");
        var prior = Math.Exp(-(on.DayNumber - survey.AsOf.DayNumber) / 180d);
        var current = survey.IncumbentTicket == "independent" ? .5 * (observed + c.GovernmentSupport) : observed;
        var expected = prior * 100 * observed / survey.Support.Values.Sum() + (1 - prior) * current;
        Assert.InRange(Math.Abs(expected - candidate.Weight / 1000d), 0, .00051);
    }

    [Fact]
    public void AutonomousCalendarApprovalCountsOnceAndARejectedListCannotBoostAnIndependent()
    {
        var c = RegimeCountry("RUS") with { GovernmentSupport = 75 };
        var cycle = c.ExecutiveCycle!;
        var holder = cycle.Officeholder with { Acting = false, PartyId = "independent", Party = "Independent" };
        ElectionCandidate a = new("A", "A", "A", 30000);
        ElectionCandidate b = new("B", "B", "B", 40000);
        var two = ExecutiveCampaigns.IncludeIndependent([a, b], holder, c).ToArray();
        var one = ExecutiveCampaigns.IncludeIndependent([a], holder, c).ToArray();
        Assert.Equal(one[^1].Weight, two[^1].Weight);
        Assert.Equal(100000, one.Sum(x => x.Weight));
        Assert.InRange(two.Sum(x => x.Weight), 99999, 100001);
        var ranked = PresidentialBallots.Rank(two, cycle with { Officeholder = holder }, c.GovernmentSupport);
        Assert.All(ranked, entry => Assert.Equal(entry.Candidate.Weight, entry.Votes));
        var acting = cycle.Officeholder with { PartyId = a.PartyId, Acting = true };
        var neutral = PresidentialBallots.Rank([a, b], cycle with { Officeholder = acting }, 100);
        Assert.Equal(b, neutral[0].Candidate);
        Assert.Equal(a.Weight, neutral[1].Votes);
        var elected = acting with { Acting = false, Party = "A" };
        var mandate = PresidentialBallots.Rank([a, b], cycle with { Officeholder = elected }, 100);
        Assert.Equal(a, mandate[0].Candidate);
    }

    [Fact]
    public void AutonomousCalendarOpeningPresidentialSurveyCannotReturnAReplacedActingHolder()
    {
        var original = Scenario.Countries.Single(d => d.Id == "RUS");
        var country = PoliticalOpening.Prepare(original, Scenario.Start);
        var current = RegimeCountry(country.Id);
        var life = current.Politics!;
        var on = current.ExecutiveCycle!.NextElection;
        var gov = current.Institutions!.Government!;
        var campaign = country.PoliticalBaseline!.Landscape!.Presidency!;
        var holder = current.ExecutiveCycle.Officeholder;
        var tickets = ExecutiveCampaigns.Nominees(country, current, on, campaign).ToArray();
        Assert.True(holder.Acting);
        Assert.Equal(holder.Name, Assert.Single(tickets, t => t.PartyId == "independent").Name);
        Assert.True(tickets.Length > campaign.Support.Count);
        var replacement = current with
        {
            ExecutiveCycle = current.ExecutiveCycle with
            {
                Officeholder = holder with { TermStarted = on.AddDays(-12), Name = "acting" }
            },
            Institutions = current.Institutions with { Government = gov with { SuppressedParty = "RU2" } },
            Politics = life with { Parties = [.. life.Parties.Where(p => p.Id != "RU680")] }
        };
        var others = ExecutiveCampaigns.Nominees(country, replacement, on, campaign).ToArray();
        Assert.NotEmpty(others);
        Assert.DoesNotContain(others, x => x.PartyId is "independent" or "RU2" or "RU680" || x.Name == holder.Name);
    }

    [Fact]
    public void AutonomousCalendarScreeningOfAllListsCannotCreateANonpartisanElection()
    {
        var original = Scenario.Countries.Single(d => d.Id == "UGA");
        var country = PoliticalOpening.Prepare(original, Scenario.Start);
        var current = RegimeCountry(original.Id);
        Assert.True(ExecutiveCampaigns.Individual(country, current));
        var restricted = current with
        {
            Institutions = current.Institutions! with
            {
                Government = current.Institutions.Government! with { SuppressedParty = "blocked" }
            }
        };
        Assert.False(ExecutiveCampaigns.Individual(country, restricted));
        var on = restricted.ExecutiveCycle!.NextElection;
        var next = ExecutiveCalendar.Advance(restricted, country, on);
        Assert.Null(next.ExecutiveCycle!.PendingTransition);
        Assert.True(next.ExecutiveCycle.NextElection > on);
        Assert.Equal(current.ExecutiveCycle!.LastElection, next.ExecutiveCycle.LastElection);
    }

    [Fact]
    public void AutonomousCalendarAProhibitionBetweenRoundsReopensNominations()
    {
        var c = RegimeCountry("FRA");
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == c.Id), Scenario.Start);
        var on = c.ExecutiveCycle!.NextElection;
        var life = c.Politics!;
        var tickets = life.Parties.Where(x => x.Admitted).Take(2)
            .Select((x, i) => new ElectionCandidate("finalist" + i, x.Id, x.Name)).ToArray();
        var round = new ExecutiveRunoff(on, on.AddDays(-14), tickets[0], tickets[1], 40, 35);
        c = c with { ExecutiveCycle = c.ExecutiveCycle with { Runoff = round }, GovernmentSupport = 76 };
        Assert.NotNull(ExecutiveCalendar.Advance(c, def, on).ExecutiveCycle!.PendingTransition);
        c = c with
        {
            Institutions = c.Institutions! with
            {
                Government = c.Institutions.Government! with { SuppressedParty = tickets[0].PartyId }
            }
        };
        var vote = ExecutiveCalendar.Advance(c, def, on).ExecutiveCycle!;
        Assert.Null(vote.PendingTransition);
        Assert.Null(vote.Runoff);
        Assert.True(vote.NextElection > on);
        Assert.Equal(c.ExecutiveCycle.LastElection, vote.LastElection);
    }

    [Fact]
    public void AutonomousCalendarDisclosureUsesOnlyCurrentAffiliations()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Create();
        foreach (var id in new[] { "USA", "CZE", "FIN", "RUS", "UZB", "TWN" })
        {
            var country = engine.PlayableScenario.Countries.Single(d => d.Id == id);
            var current = world.Countries.Single(c => c.Id == id);
            var executive = id != "CZE";
            var groups = ElectionField.Groups(country, current, world.Date, executive).ToArray();
            Assert.NotEmpty(groups);
            Assert.Equal(groups.Length, groups.Select(p => p.Id).Distinct().Count());
            var survey = ElectionField.Presidency(country, current, world.Date);
            if (id is "FIN" or "UZB")
            {
                Assert.NotNull(survey);
                Assert.True(survey.RegisteredOnly);
                Assert.Equal(survey.Support.Keys.Order(), groups.Select(p => p.Id).Order());
            }
            if (id is "RUS" or "TWN") Assert.Contains(groups, p => p.Id == "independent");
            if (id != "USA") continue;
            var seats = current.Assembly!.Seats;
            Assert.Equal(435, seats.Values.Sum());
            foreach (var party in new[] { "US27", "US29", "US30", "US-NL" })
            {
                Assert.Contains(groups, p => p.Id == party);
                Assert.False(seats.ContainsKey(party));
                Assert.Contains(RegimeCountry(id).Politics!.Parties, p => p.Id == party && p.Admitted);
            }
            Assert.DoesNotContain(groups, p => p.Id == "US998-evan-mcmullin");
        }
    }

    [Fact]
    public void AutonomousCalendarDismissalAndScreeningAffectTheFieldOnlyWhileInForce()
    {
        var definition = PoliticalOpening.Prepare(Scenario.Countries.Single(x => x.Id == "IRN"), Scenario.Start);
        var c = RegimeCountry(definition.Id);
        var g = c.Institutions!.Government!;
        var on = February.Value.Date;
        var list = c.Politics!.Parties.First(p => p.Admitted).Id;
        var ends = on.AddMonths(2);
        var closed = c with { Institutions = c.Institutions with { Government = g with { Vetting = new(on, ends, [list]) } } };
        Assert.DoesNotContain(ElectionField.Groups(definition, closed, on, true), p => p.Id == list);
        Assert.Contains(ElectionField.Groups(definition, closed, ends, true), p => p.Id == list);
        Assert.False(ElectionField.Admitted(definition, closed, list, ends.AddDays(-1)));
        Assert.True(ElectionField.Admitted(definition, closed, list, ends));
    }
}
