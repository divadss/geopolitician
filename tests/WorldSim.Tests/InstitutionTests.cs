using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class InstitutionTests
{
    [Fact]
    public void TheHistoricalEvidenceCalibratesPracticeWithoutReplacingLawsOrFillingDataGaps()
    {
        var czechia = Historical("CZE").Countries[0];
        var baseline = czechia.Institutions!;
        var modeled = InstitutionProfiles.Opening(czechia with { Institutions = null, InstitutionEvidence = null });
        Assert.Equal(modeled.Laws, baseline.Laws);
        Assert.Equal(87.8, baseline.Practice.Axes.Competition, 8);
        Assert.Equal(90.45, baseline.Practice.Axes.ExecutiveChecks, 8);
        Assert.Equal(95.7, baseline.Practice.Axes.CivilLiberties, 8);
        Assert.Equal(1.3, baseline.Practice.Axes.DirectParticipation, 8);
        Assert.Equal(0.838, czechia.InstitutionEvidence!.Competition!.Lower);
        Assert.Equal(0.923, czechia.InstitutionEvidence!.Competition!.Upper);

        var kosovo = Historical("KOS").Countries[0];
        Assert.Equal(21.9, kosovo.Institutions!.Practice.Axes.Competition, 8);
        Assert.Equal(0, kosovo.Institutions!.Practice.Axes.DirectParticipation);
        var timor = Historical("TLS").Countries[0];
        Assert.NotNull(timor.InstitutionEvidence!.JudicialChecks);
        Assert.Null(timor.InstitutionEvidence!.LegislativeChecks);
        var timorDefaults = InstitutionProfiles.Opening(timor with { Institutions = null, InstitutionEvidence = null });
        Assert.Equal(timorDefaults.Practice.Axes.ExecutiveChecks, timor.Institutions!.Practice.Axes.ExecutiveChecks);
        var niue = Historical("NIU").Countries[0];
        Assert.Null(niue.InstitutionEvidence);
        Assert.Equal(InstitutionProfiles.Opening(niue with { Institutions = null }), niue.Institutions);
    }

    [Fact]
    public void RestoringAnOldRunUpgradesOnlyItsUnreformedInstitutionalBaseline()
    {
        var scenario = Historical("CZE");
        var definition = scenario.Countries[0];
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var country = Get(opening);
        var calibrated = country.Institutions!;
        var modeled = InstitutionProfiles.Opening(definition with { Institutions = null, InstitutionEvidence = null });
        var old = calibrated with { Practice = modeled.Practice };
        var saved = opening with { Countries = [country with { Institutions = old }] };
        var restored = Get(engine.RestoreElections(saved));
        Assert.Equal(calibrated, restored.Institutions);
        Assert.Equal(country.Debt, restored.Debt);
        Assert.Equal(country.NextElection, restored.NextElection);

        var reformed = old with { LastChangeId = "institutional_reform_effective" };
        var alternate = saved with { Countries = [country with { Institutions = reformed }] };
        Assert.Same(reformed, Get(engine.RestoreElections(alternate)).Institutions);
    }

    [Fact]
    public void TheRegionalGovernmentActPreservesUnrelatedHistoricalPracticeScores()
    {
        var engine = new WorldEngine(Historical("CZE") with { ReferenceExperiment = true });
        var opening = engine.Create();
        var initial = Get(opening).Institutions!;
        var finished = Get(Advance(engine, opening, new(2001, 2, 1))).Institutions!;
        Assert.Null(finished.Transition);
        Assert.Equal(67, finished.Laws.Axes.Decentralization);
        Assert.Equal(67, finished.Practice.Axes.Decentralization);
        Assert.Equal(initial.Practice.Axes with { Decentralization = 67 }, finished.Practice.Axes);
    }

    [Fact]
    public void ReformsSeparateLawFromPracticeAndRestoreAStateAfterBothStatelessArrangements()
    {
        var scenario = Fixture();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var effective = Advance(engine, opening, new(2001, 5, 1));
        var transition = effective.Countries[0].Institutions!;
        Assert.Equal(InstitutionRules.Community, transition.Laws.Authority);
        Assert.Equal(InstitutionRules.State, transition.Practice.Authority);
        Assert.Contains(effective.Events, item => item.Type == "institutional_reform_effective" && item.CauseId is not null);
        var interim = Advance(engine, effective, new(2001, 6, 1));
        Assert.Equal(0.5, interim.Countries[0].Institutions!.Transition!.Progress);
        Assert.Equal(1, interim.Countries[0].Institutions!.Practice.Ownership.Industry.Total, 8);

        var community = Advance(engine, interim, new(2001, 7, 1));
        Assert.Equal("Anarcho-communism", community.Countries[0].Institutions!.Arrangement);
        Assert.False(community.Countries[0].Institutions!.UsesMoney);
        var saved = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(community))!;
        Assert.Equal(community.Countries[0].Institutions, engine.RestoreElections(saved).Countries[0].Institutions);
        var communityMonth = Advance(engine, saved, new(2001, 8, 1));
        Assert.Equal(community.Countries[0].Debt, communityMonth.Countries[0].Debt);
        Assert.Equal(0, communityMonth.Countries[0].IncomeTaxCollected);
        Assert.Equal(0, communityMonth.Countries[0].SalesTaxCollected);
        Assert.All(communityMonth.Regions, region => Assert.InRange(region.Accounts!.StapleCoverage!.Value, 0, 1));

        var contracts = Advance(engine, communityMonth, new(2001, 12, 1));
        var market = contracts.Countries[0].Institutions!;
        Assert.True(market.UsesMoney);
        Assert.False(market.HasState);
        Assert.Equal("Anarcho-capitalism", market.Arrangement);
        Assert.Equal(0, contracts.Countries[0].IncomeTaxCollected);
        var restored = Advance(engine, contracts, new(2002, 5, 1));
        Assert.True(restored.Countries[0].Institutions!.HasState);
        Assert.Equal(opening.Countries[0].Institutions!.Practice, restored.Countries[0].Institutions!.Practice);
        Assert.True(restored.Countries[0].IncomeTaxCollected > 0);
        Assert.Equal(opening.Regions.Select(region => region.Id), restored.Regions.Select(region => region.Id));

        var rejected = Advance(engine, restored, new(2002, 5, 4));
        Assert.Contains(rejected.Events, item => item.Type == "institutional_reform_rejected");
        Assert.Equal(restored.Countries[0].Institutions, rejected.Countries[0].Institutions);
    }

    [Fact]
    public void VotesConserveSeatsAndAContestedPollCanBeRerunBeforeTheChamberIsReplaced()
    {
        var engine = new WorldEngine(Fixture());
        var opening = engine.Create();
        var withdrawn = Advance(engine, opening, new(2000, 2, 2));
        Assert.Contains(withdrawn.Events, item => item.Type == "confidence_withdrawn");
        Assert.Null(engine.RestoreElections(withdrawn).Countries[0].Assembly!.Confidence);
        Assert.Equal(opening.Countries[0].NextElection, withdrawn.Countries[0].NextElection);

        var provisional = Advance(engine, withdrawn, new(2000, 9, 10));
        var chamber = provisional.Countries[0].Assembly!;
        Assert.True(chamber.Provisional);
        Assert.Null(chamber.Pending);
        Assert.Equal(120, chamber.Seats.Values.Sum());
        Assert.Equal(provisional.Regions.Length, chamber.Ballots!.Count);
        Assert.All(chamber.Ballots!, ballot =>
        {
            Assert.Equal(ballot.Turnout, ballot.Votes.Values.Sum());
            Assert.InRange(ballot.Turnout, 1, ballot.Eligible);
        });
        var decision = Advance(engine, provisional, new(2000, 9, 15));
        var order = Assert.Single(decision.Events, item => item.Type == "poll_annulled");
        Assert.Equal(new DateOnly(2000, 10, 8), decision.Countries[0].NextElection);
        var rerun = Advance(engine, decision, new(2000, 10, 8));
        Assert.Equal(order.Id, Assert.Single(rerun.Events, item => item.Type == "general_election").CauseId);
        Assert.False(rerun.Countries[0].Assembly!.Provisional);
        Assert.NotNull(rerun.Countries[0].Assembly!.Pending);
        Assert.Equal(opening.Countries[0].Institutions, rerun.Countries[0].Institutions);

        var suspended = Advance(engine, rerun, new(2001, 2, 1));
        Assert.Contains(suspended.Events, item => item.Type == "legislature_suspended");
        Assert.Null(engine.RestoreElections(suspended).Countries[0].Assembly);
        var replacement = Advance(engine, suspended, new(2001, 3, 1));
        Assert.Equal("Constitutional Assembly", replacement.Countries[0].Assembly!.Chamber);
        Assert.Equal(100, replacement.Countries[0].Assembly!.Seats.Values.Sum());
    }

    [Theory]
    [InlineData(71, true)]
    [InlineData(70, false)]
    public void CzechConfidenceMotionCanTransferTheCabinetWithoutChangingTheMandate(int opposition, bool approved)
    {
        var scenario = Historical("CZE") with { ReferenceExperiment = true };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var authority = opening.Countries[0];
        var motion = scenario.Countries[0].Assembly!.NoConfidenceMotions!.Single();
        var poll = motion.AssemblyElectedOn;
        var chamber = new AssemblyState(poll, new Dictionary<string, int>
        {
            ["CZ2"] = opposition,
            ["CZ1"] = 26,
            ["CZ5"] = 155 - opposition,
            ["CZ8"] = 6,
            ["CZ23"] = 13,
        }, ["CZ5"]);
        var country = authority with { Assembly = chamber, ElectionCycle = new(poll, 4), NextElection = new(2010, 5, 29) };
        var vote = engine.Advance(opening with { Date = motion.VoteOn.AddDays(-1), Countries = [country] }, true);
        var result = Get(vote);
        Assert.Equal(approved, result.Assembly!.Pending?.Caretaker == true);
        Assert.Equal(country.NextElection, result.NextElection);
        if (!approved)
        {
            Assert.Contains(vote.Events, item => item.Type == "no_confidence_rejected");
            return;
        }

        var appointment = engine.Advance(vote with { Date = motion.AppointmentOn.AddDays(-1) }, true);
        var appointed = Get(appointment);
        Assert.True(appointed.Assembly!.Caretaker);
        Assert.Same(chamber.Seats, appointed.Assembly.Seats);
        Assert.Equal(country.ElectionCycle, appointed.ElectionCycle);
        Assert.Equal(country.Debt, appointed.Debt);
        Assert.Equal(country.Institutions, appointed.Institutions);
        Assert.Equal(country.NextElection, appointed.NextElection);
    }

    [Fact]
    public void FrenchRunoffAndBritishAccessionUseDistinctOfficeTimelines()
    {
        var france = Historical("FRA") with { ReferenceExperiment = true };
        var presidential = new WorldEngine(france);
        var opening = presidential.Create();
        var poll = france.Countries[0].ExecutiveElectionLaw!.FirstElection;
        var first = presidential.Advance(opening with { Date = poll.AddDays(-1) }, true);
        var runoff = Assert.IsType<ExecutiveRunoff>(Get(first).ExecutiveCycle!.Runoff);
        Assert.Equal(poll.AddDays(14), runoff.Poll);
        Assert.Null(Get(first).ExecutiveCycle!.PendingTransition);
        var finale = presidential.Advance(first with { Date = runoff.Poll.AddDays(-1) }, true);
        Assert.Equal(new DateOnly(2002, 5, 17), Get(finale).ExecutiveCycle!.PendingTransition!.Inauguration);
        Assert.Contains(finale.Events, item => item.Type == "executive_election" && item.CauseId?.Contains("first_round", StringComparison.Ordinal) == true);

        var britain = Historical("GBR") with { ReferenceExperiment = true };
        var definition = britain.Countries[0];
        var profile = definition.ParliamentaryProfile!;
        Assert.Empty(profile.Successions ?? []);
        // Only a custom fixture may prescribe a future handover. The full
        // world elects or inherits heads of state from the live crown state.
        var succession = new HeadOfStateSuccession(britain.Start.AddMonths(8).AddDays(2),
            "dynastic succession", profile.CabinetSource);
        britain = britain with { Countries = [definition with { ParliamentaryProfile = profile with { Successions = [succession] } }] };
        var parliamentary = new WorldEngine(britain);
        var previous = parliamentary.Create() with { Date = succession.Date.AddDays(-1) };
        var acceded = parliamentary.Advance(previous, true);
        Assert.Equal(succession.Date, Get(acceded).ParliamentaryOffices!.HeadOfState.InOfficeSince);
        Assert.Equal(Get(previous).ParliamentaryOffices!.HeadOfGovernment, Get(acceded).ParliamentaryOffices!.HeadOfGovernment);
        Assert.Contains(acceded.Events, item => item.Type == "head_of_state_succeeded");
    }

    [Theory]
    [InlineData(65, false)]
    [InlineData(80, true)]
    public void ASeparatePresidentCanVetoAReformUntilTheLegislatureOverrides(int backing, bool overrides)
    {
        var fixture = Fixture();
        var profile = fixture.Countries[0];
        var constitutionalLaw = Historical("FRA").Countries[0].ExecutiveElectionLaw!;
        var proposal = fixture.InstitutionalReforms![0] with
        {
            VoteOn = new(2000, 1, 15),
            EffectiveOn = new(2000, 1, 16),
            SupportingParties = ["Labour"],
            VetoOverrideShare = 2.0 / 3,
        };
        var engine = new WorldEngine(fixture with
        {
            Countries = [profile with { ExecutiveElectionLaw = constitutionalLaw }],
            InstitutionalReforms = [proposal],
        });
        var world = engine.Create();
        var country = Get(world);
        var presidential = country.ExecutiveCycle!;
        country = country with
        {
            ExecutiveCycle = presidential with { Officeholder = presidential.Officeholder with { PartyId = "Civic" } },
            Assembly = country.Assembly! with
            {
                Seats = new Dictionary<string, int>
                {
                    ["Civic"] = 110 - backing,
                    ["Labour"] = backing,
                    ["Local"] = 10,
                }
            },
        };
        var vote = engine.Advance(world with { Date = proposal.VoteOn.AddDays(-1), Countries = [country] }, true);
        Assert.Equal(overrides, Get(vote).Institutions!.Transition is not null);
        if (!overrides)
            Assert.Contains(vote.Events, item => item.Type == "institutional_reform_rejected" && item.Explanation.Contains("vetoed", StringComparison.Ordinal));
    }

    [Fact]
    public void TheChineseLegislatureSelectsAPresidentWithoutAPopularElection()
    {
        var scenario = Historical("CHN") with { ReferenceExperiment = true };
        var definition = scenario.Countries[0];
        var profile = definition.Leadership!;
        Assert.Empty(profile.Appointments ?? []);
        // Scenarios can still specify an appointment explicitly. The world
        // campaign derives the date and outcome from the current rules.
        var selection = new LeadershipAppointment(scenario.Start.AddYears(2).AddDays(48),
            "Legislature", definition.Affiliations!.Leader!, profile.Opening.Source);
        scenario = scenario with { Countries = [definition with { Leadership = profile with { Appointments = [selection] } }] };
        var engine = new WorldEngine(scenario);
        var prior = engine.Create();
        var world = engine.Advance(prior with { Date = selection.Date.AddDays(-1) }, true);
        var country = Get(world);
        Assert.Equal(selection.Date, country.NationalOffice!.InOfficeSince);
        Assert.Equal("Communist Party of China", country.NationalOffice.Affiliation);
        Assert.Null(country.ExecutiveCycle);
        Assert.Equal(Get(prior).GovernmentTerm, country.GovernmentTerm);
        Assert.Contains(world.Events, item => item.Type == "executive_appointed");
    }

    private static CountryState Get(WorldState state) => Assert.Single(state.Countries);

    private static WorldState Advance(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date) state = engine.Advance(state, true);
        return state;
    }

    private static Scenario Fixture() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "m2-institutions.json"));

    private static Scenario Historical(string id)
    {
        var scenario = WorldTestData.Opening;
        return scenario with
        {
            Countries = [scenario.Countries.Single(country => country.Id == id)],
            EnergyLinks = [],
            Shock = null,
            FoodMarket = null,
            Tourism = null,
            PublicServices = null,
            CivilTransport = null,
            SecurityCatalog = null,
            Security = null,
        };
    }
}
