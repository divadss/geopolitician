using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState InitialGuarantee(WorldEngine engine)
    {
        var world = NeighbouringStates.Value;
        var forces = world.Security!.Defense.First(d => d.CountryId == "PS-B");
        var ready = forces with { Readiness = 80, ActivePersonnel = 8000 };
        world = world with { Security = world.Security with { Defense = world.Security.Defense.Replace(forces, ready) } };
        return RatifyGuarantee(engine, world, "CZ-10");
    }

    private static WorldState RatifyGuarantee(WorldEngine engine, WorldState world, string region)
    {
        var proposed = Vote(engine, world, Treaty(world, "PS-A", "guarantee") with { Region = region });
        var offer = OnlyOffer(proposed);
        Assert.Equal(region, offer.Region);
        var order = Treaty(proposed, "PS-B", "guarantee", new(offer.Id, "accept")) with { Region = region };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(proposed, order with { Region = "CZ-20" }));
        return Vote(engine, proposed, order);
    }

    private static DefensePact Guarantee(WorldState world) => Assert.Single(world.Security!.DefensePacts!.Value,
        p => p.Owes("PS-B", "PS-A"));

    [Fact]
    public void GuaranteeExtensionNeedsTwoNewConsentsAndLegalControl()
    {
        var engine = new WorldEngine(Scenario);
        var original = InitialGuarantee(engine);
        var pact = Guarantee(original);
        Assert.Equal("CZ-10", Assert.Single(pact.Regions!.Value));
        const string extra = "CZ-31";
        var request = Treaty(original, "PS-A", "guarantee") with { Region = extra };
        var lease = Administration(original, extra, "CZE", "PS-A", false);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(lease, request));
        var ceded = engine.ReviewPlayerStates(Administration(original, extra, "CZE", "PS-A", true), lease);
        Assert.DoesNotContain(extra, Guarantee(ceded).Regions!.Value);
        var pending = Vote(engine, ceded, request);
        Assert.DoesNotContain(extra, Guarantee(pending).Regions!.Value);
        var reply = Treaty(pending, "PS-B", "guarantee", new(OnlyOffer(pending).Id, "accept")) with { Region = extra };
        var uncertain = pending with { Security = pending.Security! with { ContestedControl = [new(extra, pending.Date, [])] } };
        var denied = Vote(engine, uncertain, reply);
        Assert.DoesNotContain(extra, Guarantee(denied).Regions!.Value);
        var signed = Vote(engine, pending, reply);
        Assert.Equal(pact.Id, Guarantee(signed).Id);
        Assert.Equal(["CZ-10", extra], Guarantee(signed).Regions!.Value);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, request));
        Assert.All(signed.PlayerStates!.States, p =>
        {
            var copies = p.Diplomacy!.Treaties.Where(t => t.Pact == pact.Id).ToArray();
            Assert.Equal(2, copies.Length);
            Assert.Equal(extra, copies[1].Subject);
            Assert.Equal(p.Id == "PS-A" ? "guarantee" : "provider", copies[1].Kind);
        });
    }

    [Fact]
    public void GuaranteeTracksSuspensionReturnAndDissolutionOnBothRegisters()
    {
        var engine = new WorldEngine(Scenario);
        var original = InitialGuarantee(engine);
        var pact = Guarantee(original);
        WorldState Change(WorldState previous, DefensePact next)
        {
            var security = previous.Security!;
            var list = security.DefensePacts!.Value;
            var revised = list.Replace(list.Single(p => p.Id == next.Id), next);
            return engine.ReviewPlayerStates(previous with
            {
                Date = previous.Date.AddDays(1),
                Events = [],
                Security = security with { DefensePacts = revised }
            }, previous);
        }
        var suspended = Change(original, pact with
        {
            Members = ["PS-A"],
            Review = new([], [], [new("PS-B", "PS-A", original.Date, null)])
        });
        Assert.All(suspended.PlayerStates!.States, p =>
        {
            var record = Assert.Single(p.Diplomacy!.Treaties, t => t.Pact == pact.Id);
            Assert.True(record.Suspended);
            Assert.False(p.Diplomacy.Active(record.Kind, record.Partner, suspended.Date));
            Assert.Null(record.Ended);
        });
        Assert.Null(suspended.Constitution!.Order!.Status("PS-A")!.Guarantor);
        var resumed = Change(suspended, pact);
        Assert.Equal("PS-B", resumed.Constitution!.Order!.Status("PS-A")!.Guarantor);
        Assert.True(resumed.PlayerStates!.Find("PS-A")!.Diplomacy!.Active("guarantee", "PS-B", resumed.Date));
        var dissolved = Change(resumed, pact with { DissolvedOn = resumed.Date.AddDays(1) });
        Assert.All(dissolved.PlayerStates!.States, p =>
        {
            var record = Assert.Single(p.Diplomacy!.Treaties, t => t.Pact == pact.Id);
            Assert.Equal(dissolved.Date, record.Ended);
            Assert.False(p.Diplomacy.Active(record.Kind, record.Partner, dissolved.Date));
        });
        Assert.Null(dissolved.Constitution!.Order!.Status("PS-A")!.Guarantor);
    }
}
