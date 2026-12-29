using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState ReviewPackage(CountryState country, double start, double end)
    {
        var date = country.Institutions!.Government!.Reviewed.AddMonths(1);
        // Select the outcome of an existing veto draw, without fixing
        // a country, year or transition in the production simulation.
        var seed = Enumerable.Range(1, 100000).First(s =>
        {
            var roll = RandomEventCalendar.Sample(s, date, "constitution/reform veto", country.Id);
            return roll >= start && roll < end;
        });
        return ReviewOrder(country, new(), seed);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ReformReviewAllowsOneMinorityChallengeAfterPassageAndUsesCurrentJudicialChecks(string id)
    {
        var vote = CertifiedChamber(id);
        var house = vote.Assembly!;
        var parties = vote.Politics!.Parties.Where(p => p.Admitted &&
            ElectionField.ReceivedVotes(house.Ballots!, p.Id)).Take(2).ToArray();
        var sponsor = parties[0].Id;
        var challenger = parties[1].Id;
        var day = house.Election.AddMonths(1);
        var state = vote.Institutions!;
        var axes = state.Practice.Axes with { Competition = 65, ExecutiveChecks = 70, CivilLiberties = 63 };
        var order = state.Government! with
        {
            Programme = null,
            Reviewed = day,
            Cooldown = 18,
            Level = RegimeState.Electoral,
            Offset = 0,
            ElectoralBias = 9,
            Petition = null,
            Resilience = 78
        };
        var delta = new ReformDelta(-6, -6, -6, -2);
        var reform = new PendingReform(sponsor, false, delta, delta, 6, null, false);
        CountryState Chamber(int opposition) => vote with
        {
            Assembly = house with
            {
                Cabinet = [sponsor],
                Seats = new Dictionary<string, int> { [sponsor] = 100 - opposition, [challenger] = opposition }
            },
            Institutions = state with { Practice = state.Practice with { Axes = axes }, Government = order }
        };
        var country = Chamber(20);
        Assert.Null(ReformReview.Appeal(Chamber(19), order, axes, reform, day));
        Assert.Null(ReformReview.Appeal(country, order, axes, reform with { Opening = true }, day));
        Assert.Null(ReformReview.Appeal(country, order with { SuppressedParty = challenger }, axes, reform, day));
        Assert.Null(ReformReview.Appeal(country, order, axes, reform with { Bias = 0 }, day));

        var filed = Assert.IsType<PendingReform>(ReformReview.Appeal(country, order, axes, reform, day));
        var on = filed.Hearing!.Value;
        Assert.InRange(on, day.AddMonths(4), day.AddMonths(12));
        var g = order with { PendingReform = filed, Reviewed = on.AddMonths(-1) };
        Assert.False(ReformReview.Annul(country, g, axes, day, 0));
        Assert.False(ReformReview.Annul(country, g, axes with { ExecutiveChecks = 15 }, on, 0));
        Assert.False(ReformReview.Annul(country, g with { Authority = RegimeState.Junta }, axes, on, 0));
        Assert.True(ReformReview.Annul(country, g, axes, on, 0));
        Assert.False(ReformReview.Annul(country, g, axes, on, 1));
        foreach (var success in new[] { true, false })
        {
            var seed = Enumerable.Range(1, 2000).First(s =>
            {
                var roll = RandomEventCalendar.Sample(s, on, "constitution/constitutional appeal", id);
                return success ? roll < .01 : roll > .99;
            });
            var after = ReviewOrder(WithOrder(country, g), new(), seed);
            var outcome = after.Institutions!.Government!;
            Assert.Null(outcome.PendingReform);
            Assert.Equal(success ? 3 : 9, outcome.ElectoralBias, 8);
            Assert.Equal(success ? 71 : 65, after.Institutions.Practice.Axes.Competition, 8);
            Assert.Equal(house.Ballots, after.Assembly!.Ballots);
            Assert.Equal(17, outcome.Cooldown);
            Assert.False(ReformReview.Annul(after, outcome, axes, on, 0));
        }
    }

    [Theory]
    [InlineData("CZE", "Executive consolidation")]
    [InlineData("POL", "Political opening")]
    public void ReformReviewReversesOnlyTheVetoedProgrammeAndSurvivesSaving(string id, string programme)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var opening = programme == "Political opening";
        var prior = order with
        {
            Programme = programme,
            Cooldown = 0,
            ReformMonths = 0,
            ElectoralBias = 0,
            Petition = null,
            PendingReform = null
        };
        // One of the axes reaches its bound before the others.
        var rules = c.Institutions.Laws;
        var legal = rules.Axes with { Competition = opening ? 98 : 2 };
        var baseline = c.Institutions.Practice.Axes;
        var draft = c with
        {
            Institutions = c.Institutions with { Transition = null, Government = prior, Laws = rules with { Axes = legal } },
            Politics = c.Politics! with { Direction = null }
        };
        for (var month = 1; month <= 8; month++)
        {
            draft = ReviewPackage(draft, .1, 1);
            Assert.Equal(month, draft.Institutions!.Government!.ReformMonths);
        }
        var active = draft.Institutions!.Government!;
        Assert.Equal(opening ? 100 : 0, draft.Institutions.Laws.Axes.Competition);
        Assert.NotNull(active.PendingReform);
        var saved = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(active))!;
        Assert.Equal(active.PendingReform, saved.PendingReform);
        draft = WithOrder(draft, saved with { Resilience = 60, OfficerAmbition = 70 });
        var agency = draft.Institutions!.Practice;
        draft = draft with
        {
            Institutions = draft.Institutions with
            {
                Practice = agency with { Axes = agency.Axes with { CivilLiberties = agency.Axes.CivilLiberties - 1 } }
            }
        };
        var veto = ReviewPackage(draft, 0, .002);
        var final = veto.Institutions!;
        Assert.Null(final.Government!.Programme);
        Assert.Null(final.Government.PendingReform);
        Assert.Equal(0, final.Government.ReformMonths);
        Assert.Equal(0, final.Government.ElectoralBias, 8);
        Assert.Equal(legal.Competition, final.Laws.Axes.Competition, 8);
        Assert.Equal(legal.ExecutiveChecks, final.Laws.Axes.ExecutiveChecks, 8);
        Assert.Equal(baseline.Competition, final.Practice.Axes.Competition, 8);
        Assert.Equal(baseline.CivilLiberties - 1, final.Practice.Axes.CivilLiberties, 8);
        Assert.Equal(baseline.CivilianControl, final.Practice.Axes.CivilianControl, 8);
        var follow = ReviewPackage(veto, 0, .002);
        Assert.Equal(final.Practice.Axes, follow.Institutions!.Practice.Axes);
        if (!opening)
        {
            var halt = ReviewPackage(draft, .018, .021);
            Assert.Null(halt.Institutions!.Government!.Programme);
            Assert.Null(halt.Institutions.Government.PendingReform);
            Assert.Equal(draft.Institutions.Practice.Axes, halt.Institutions.Practice.Axes);
            Assert.Equal(active.ElectoralBias, halt.Institutions.Government.ElectoralBias);
        }
        var completed = ReviewPackage(WithOrder(draft, active with { ReformMonths = 18 }), .1, 1);
        Assert.Null(completed.Institutions!.Government!.Programme);
        Assert.Null(completed.Institutions.Government.PendingReform);
        Assert.NotEqual(baseline.Competition, completed.Institutions.Practice.Axes.Competition);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("GHA")]
    public void ReformReviewRespectsSeparateElectionRulingsAndDoesNotRevokeOlderRestrictions(string id)
    {
        var c = RegimeCountry(id);
        var state = c.Institutions!;
        var original = state.Government!;
        var day = original.Reviewed;
        var change = new ReformDelta(-6, -6, -6, -2);
        var package = new PendingReform(null, false, change, change, 6, "first", true);
        var order = original with
        {
            PendingReform = package,
            SuppressedParty = "other",
            ElectoralBias = 9,
            Petition = new(day, day.AddMonths(6), 3, null),
            UnlimitedTerms = true
        };
        var annulled = ReformReview.Repeal(order, package);
        Assert.Equal(3, annulled.ElectoralBias);
        Assert.Equal(order.Petition, annulled.Petition);
        Assert.False(annulled.UnlimitedTerms);
        Assert.Equal("other", annulled.SuppressedParty);

        var reduced = ElectoralSafeguards.SetBias(order, 2);
        var altered = state.Practice with
        {
            Axes = state.Practice.Axes with { Competition = state.Practice.Axes.Competition + 3.5 }
        };
        var relief = ReformReview.Relief(reduced, order, state, state with { Practice = altered });
        var rest = relief.PendingReform!;
        Assert.Equal(2, rest.Bias);
        Assert.Equal(-4, rest.Practice.Competition, 8);
        Assert.Equal(-6, rest.Law.Competition, 8);
        Assert.Equal(0, ReformReview.Repeal(relief, rest).ElectoralBias);
        Assert.Null(relief.Petition);
        Assert.Equal(9, order.ElectoralBias);
    }
}
