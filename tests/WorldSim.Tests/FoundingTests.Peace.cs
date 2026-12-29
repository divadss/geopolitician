using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static readonly Lazy<WorldState> BorderWar = new(() =>
    {
        var world = NeighbouringStates!.Value;
        var engine = new WorldEngine(Scenario);
        var order = Treaty(world, "PS-B", "territory") with { Action = "war", Region = "CZ-10" };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Region = "CZ-20" }));
        return Vote(engine, world, order);
    });

    private static DisputeState CurrentWar(WorldState world) => Assert.Single(world.Security!.Disputes,
        d => d.Opposes("PS-A", "PS-B"));

    [Fact]
    public void ADeclarationAndPeaceUpdateBothGovernmentsBeforeTheNextMonthlyClose()
    {
        var world = BorderWar.Value;
        var conflict = CurrentWar(world);
        var peace = new WorldEngine(Scenario).ReviewPlayerStates(world with
        {
            Date = world.Date.AddDays(1),
            Security = world.Security! with
            {
                Disputes = world.Security.Disputes.Replace(conflict, conflict with { PeaceOn = world.Date.AddDays(1) })
            }
        }, world);
        foreach (var (a, b) in new[] { ("PS-A", "PS-B"), ("PS-B", "PS-A") })
        {
            var position = world.PlayerStates!.Find(a)!.Diplomacy!.Positions.Single(p => p.Country == b);
            Assert.Equal("war", position.Basis);
            Assert.False(position.Transit || position.Recognition || position.Embassy || position.Credit);
            Assert.False(StateFrontier.Read(Scenario, world, a).With(b)!.Passage);
            Assert.True(StateFrontier.Read(Scenario, peace, a).With(b) is { Passage: true, AtWar: false });
            Assert.NotEqual("war", peace.PlayerStates!.Find(a)!.Diplomacy!.Positions.Single(p => p.Country == b).Basis);
        }
    }

    private static WorldState HeldDistrict()
    {
        var world = BorderWar.Value;
        var war = CurrentWar(world);
        var front = war.Battles.First(b => b.RegionId == "CZ-10");
        var area = new RegionalOccupation(front.RegionId, "PS-A", "PS-B", war.Id, war.ActiveWarId!, front.Id, world.Date);
        var closed = front with { ClosedOn = world.Date, Score = war.SideA == "PS-B" ? 100 : -100 };
        var current = war with { Battles = war.Battles.Replace(front, closed) };
        return world with
        {
            Security = world.Security! with
            {
                Disputes = world.Security.Disputes.Replace(war, current),
                Occupations = (world.Security.Occupations ?? []).Add(area)
            }
        };
    }

    private static PlayerOrder Discuss(WorldState world, string from, string option, Guid? id = null, string reply = "accept") =>
        Treaty(world, from, option, id == null ? null : new(id, reply)) with
        {
            Action = "peace",
            Target = CurrentWar(world).Id,
            Region = option is "cede" or "civil" or "return" ? "CZ-10" : null
        };

    [Theory]
    [InlineData("cede", "PS-B", "PS-B", "PS-B")]
    [InlineData("return", "PS-A", "PS-A", "PS-A")]
    [InlineData("civil", "PS-A", "PS-B", "PS-A")]
    public void RatifiedPeaceUsesTheSameDistrictAndOnlyChangesTitleAndTaxesOnTheEffectiveDay(
        string clause, string sovereign, string administrator, string treasury)
    {
        var engine = new WorldEngine(Scenario);
        var occupied = HeldDistrict();
        var war = CurrentWar(occupied);
        var aim = war.Chronicle!.Strategy!.Members.Single(m => m.Country == "PS-B").Primary;
        Assert.Equal("Territorial control", aim.Goal);
        Assert.Equal("CZ-10", aim.Region);
        var propose = Discuss(occupied, "PS-B", clause);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(occupied, propose with { Region = "CZ-20" }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(occupied, propose with { Confirm = false }));
        var pending = Vote(engine, occupied, propose);
        var offer = OnlyOffer(pending);
        Assert.DoesNotContain(pending.Security!.TerritorialOffers ?? [], t => t.RegionId == "CZ-10");
        var sign = Discuss(pending, "PS-A", clause, offer.Id);
        var signed = Vote(engine, pending, sign);
        Assert.Null(signed.PlayerStates!.Proposals);
        var security = signed.Security!;
        var treaty = Assert.Single(security.TerritorialOffers ?? [], t => t.RegionId == "CZ-10");
        Assert.True(treaty.Accepted);
        Assert.Null(treaty.SettledOn);
        var date = signed.Date.AddDays(1);
        var restored = JsonSerializer.Deserialize<TerritorialOffer>(JsonSerializer.SerializeToUtf8Bytes(treaty))!;
        var current = CurrentWar(signed);
        var stated = security with
        {
            Disputes = security.Disputes.Replace(current, current with { PeaceOn = date }),
            TerritorialOffers = [restored]
        };
        var map = Scenario.At(signed);
        var control = new TerritorialControl(ScenarioIndex.For(map).Owners, map.Security!.Disputes.ToDictionary(d => d.Id));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var atPeace = control.Advance(stated, date, events, signed.Countries.ToDictionary(c => c.Id));
        var approved = Assert.Single(atPeace.TerritorialOffers!.Value);
        Assert.Equal(date, approved.SettledOn);
        Assert.Equal(approved.Term, approved.Outcome);
        var effective = clause == "cede" ? new DateOnly(date.Year, date.Month, 1).AddMonths(1) : date;
        Assert.Equal(effective, approved.EffectiveOn);
        if (clause == "cede")
        {
            Assert.Null(atPeace.SovereignAt("CZ-10", date));
            Assert.Contains(atPeace.Occupations ?? [], o => o.RegionId == "CZ-10" && o.CessionOn == effective);
        }
        var result = signed with { Date = effective, Security = control.Advance(atPeace, effective, events) };
        var district = StateFrontier.Read(map, result, sovereign).Districts.Single(d => d.Region == "CZ-10");
        Assert.Equal(sovereign, district.Sovereign);
        Assert.Equal(administrator, district.Administrator);
        Assert.Equal(treasury, district.Treasury);
        Assert.True(PlayerProtection.Territory(map, result, district.Region));
    }

    [Fact]
    public void ACounterproposalCannotBeAppliedToADifferentBattle()
    {
        var engine = new WorldEngine(Scenario);
        var world = HeldDistrict();
        var first = Vote(engine, world, Discuss(world, "PS-B", "cede"));
        var next = Vote(engine, first, Discuss(first, "PS-A", "civil", OnlyOffer(first).Id, "counter"));
        var draft = OnlyOffer(next);
        Assert.Equal("civil", draft.Clause);
        var order = Discuss(next, "PS-B", "civil", draft.Id);
        var changed = next with { Security = next.Security! with { Occupations = [] } };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(changed, order));
        Assert.Null(Calendar(engine, changed).PlayerStates!.Proposals);
        var agreed = Vote(engine, next, order);
        Assert.Contains(agreed.Security!.TerritorialOffers ?? [], x => x.Accepted == true && x.Term == TerritorialTerm.CivilAdministration);
    }

    [Fact]
    public void CompetingTruceCancelsAnUnratifiedOfferAndItsPendingVote()
    {
        var engine = new WorldEngine(Scenario);
        var world = BorderWar.Value;
        var offered = Vote(engine, world, Discuss(world, "PS-A", "truce"));
        var draft = OnlyOffer(offered);
        var order = Discuss(offered, "PS-B", "truce", draft.Id);
        var voting = engine.Govern(offered, order).World;
        var alternative = engine.NegotiateCeasefire(voting, new(Guid.NewGuid(), "ceasefire-propose", null,
            Ceasefire: new("PS-B", CurrentWar(voting).Id, voting.Revision, 7)));
        var next = Calendar(engine, alternative);
        Assert.Null(next.PlayerStates!.Proposals);
        Assert.DoesNotContain(next.PlayerStates.Find("PS-B")!.Office!.Agenda, a => a.Talks?.Offer == draft.Id);
        Assert.Equal("cancelled", next.PlayerStates.Find("PS-A")!.Office!.Minutes.Last(m => m.MotionId == draft.Id).Result);
        Assert.Equal("cancelled", next.PlayerStates.Find("PS-B")!.Office!.Minutes.Last(m => m.MotionId == order.Id).Result);
        Assert.Null(Assert.Single(next.Security!.CeasefireOffers ?? [], t => t.DisputeId == draft.Dispute).Accepted);
    }

    [Fact]
    public void LostControlEndsTheCessionTalksButThePartiesCanStillArrangeWithdrawal()
    {
        var engine = new WorldEngine(Scenario);
        var occupied = HeldDistrict();
        var offered = Vote(engine, occupied, Discuss(occupied, "PS-B", "cede"));
        var draft = OnlyOffer(offered);
        var security = offered.Security!;
        var control = Assert.Single(security.Occupations ?? [], o => o.BattleId == draft.Battle);
        var disrupted = offered with
        {
            Security = security with { Occupations = security.Occupations!.Value.Replace(control, control with { Disrupted = true }) }
        };
        var next = Calendar(engine, disrupted);
        Assert.Null(next.PlayerStates!.Proposals);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(next, Discuss(next, "PS-A", "cede", draft.Id)));
        var returning = Vote(engine, next, Discuss(next, "PS-A", "return"));
        var approved = Vote(engine, returning, Discuss(returning, "PS-B", "return", OnlyOffer(returning).Id));
        Assert.Contains(approved.Security!.TerritorialOffers ?? [], t => t.BattleId == control.BattleId &&
            t.Accepted == true && t.Term == TerritorialTerm.ReturnControl);
    }

    [Fact]
    public void GovernmentTruceWaitsForBothVotesAndAppliesOnTheNextDay()
    {
        var engine = new WorldEngine(Scenario);
        var world = BorderWar.Value;
        var offered = Vote(engine, world, Discuss(world, "PS-A", "truce"));
        var counter = Vote(engine, offered, Discuss(offered, "PS-B", "fortnight", OnlyOffer(offered).Id, "counter"));
        Assert.DoesNotContain(counter.Security!.CeasefireOffers ?? [], o => o.DisputeId == CurrentWar(world).Id);
        var signed = Vote(engine, counter, Discuss(counter, "PS-A", "fortnight", OnlyOffer(counter).Id));
        var agreement = Assert.Single(signed.Security!.CeasefireOffers ?? [], o => o.DisputeId == CurrentWar(world).Id);
        Assert.True(agreement.Accepted);
        Assert.Equal(14, agreement.Days);
        Assert.Equal(signed.Date.AddDays(1), agreement.StartsOn);
        var next = engine.Advance(signed, true);
        Assert.True(CeasefireNegotiations.General(CurrentWar(next), next.Security!.CeasefireOffers, next.Date));
    }

    [Fact]
    public void NPCPeaceCounterofferAlsoRequiresAnExplicitVoteByThePlayer()
    {
        var engine = new WorldEngine(Scenario);
        var world = HeldDistrict();
        var peer = world.Countries[^2] with { Assembly = null };
        world = world with
        {
            PlayerStates = new([world.PlayerStates!.States.Single(p => p.Id == "PS-A")]),
            Countries = world.Countries.SetItem(world.Countries.Length - 2, peer)
        };
        var first = Vote(engine, world, Discuss(world, "PS-A", "return"));
        var draft = OnlyOffer(first);
        Assert.Equal("PS-B", draft.Sender.Country);
        Assert.Equal(0, draft.Sender.Mandate);
        Assert.NotEqual("return", draft.Clause);
        Assert.Empty(first.Security!.TerritorialOffers ?? []);
        Assert.Equal(2, draft.Round);
        var repeated = first;
        foreach (var round in new[] { 4, 6 })
        {
            repeated = Vote(engine, repeated, Discuss(repeated, "PS-A", "return", draft.Id, "counter"));
            draft = OnlyOffer(repeated);
            Assert.Equal(round, draft.Round);
        }
        var last = Discuss(repeated, "PS-A", "return", draft.Id, "counter");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(repeated, last));
        var accepted = Vote(engine, repeated, Discuss(repeated, "PS-A", draft.Clause, draft.Id));
        Assert.True(Assert.Single(accepted.Security!.TerritorialOffers ?? []).Accepted);
        Assert.Null(accepted.PlayerStates!.Proposals);
    }

    [Fact]
    public void HomeGuardAndTerritorialDefenceAuthorizeDifferentOperationsAndAreReviewedAfterAChange()
    {
        var world = NeighbouringStates!.Value;
        foreach (var id in new[] { "PS-A", "PS-B" })
        {
            var country = world.Countries.First(c => c.Id == id);
            var held = country with { DeploymentMandate = "guard" };
            var home = country with { DeploymentMandate = "territorial" };
            var defence = DeploymentAuthorization.Decide(held, null, world.Date, DeploymentMission.Defence)!;
            Assert.True(defence.Permitted);
            Assert.Equal(ConsentBasis.DomesticGuard, defence.Basis);
            Assert.True(DeploymentAuthorization.Due(home, defence, world.Date.AddDays(1)));
            Assert.False(DeploymentAuthorization.Due(held, defence, world.Date.AddDays(1)));
            Assert.Equal(ConsentBasis.SelfDefence,
                DeploymentAuthorization.Decide(home, null, world.Date, DeploymentMission.Defence)!.Basis);
            Assert.False(DeploymentAuthorization.Decide(home, null, world.Date, DeploymentMission.CollectiveDefence)!.Permitted);
        }
    }
}
