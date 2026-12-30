using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void OfflineTemplateReopensForItsDurationAndCannotRaiseEitherLimit()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "weekend"));
        world = Direct(engine, world, new("save", "A"));
        world = Direct(engine, world, new("limits", Amount: 0, Days: 138));
        world = Direct(engine, world, new("ceiling", "economy", Amount: 1));
        world = Direct(engine, Calendar(engine, world, 4), new("load", "A"));
        var plan = Office(world).Continuity!;
        Assert.Equal(0, plan.Scheme.Budget);
        Assert.Equal(1, plan.Scheme.Ministries.Single(m => m.Area == "economy").Ceiling);
        Assert.Equal(world.Date.AddDays(276), plan.Until);
        Assert.All(plan.Scheme.Rules, r => Assert.Null(r.Asked));
        var manual = Direct(engine, world, new("preset", "manual"));
        Assert.Equal(plan.Scheme.Rules, Office(Direct(engine, manual, new("undo"))).Continuity!.Scheme.Rules);
        Assert.Empty(Office(Calendar(engine, world, 276)).Continuity!.Scheme.Rules);
    }

    [Fact]
    public void OfflineRenewalRequiresThePartnerAndExtendsTheSameTreatyFromItsExpiry()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var offer = Vote(engine, world, Treaty(world, "PS-A", "banking", new(Years: 1)));
        var signed = Vote(engine, offer, Treaty(offer, "PS-B", "banking", new(OnlyOffer(offer).Id, "accept", 1)));
        var first = Assert.Single(signed.PlayerStates!.Find("PS-A")!.Diplomacy!.Treaties, x => x.Kind == "banking");
        var plan = Negotiate(engine, signed, "PS-A", new("preset", "weekend"));
        plan = Negotiate(engine, plan, "PS-A", new("ministry", Area: "foreign", Mode: "rules"));
        var filed = Calendar(engine, plan, 65);
        var proposal = Calendar(engine, filed, 14);
        var renewal = OnlyOffer(proposal);
        Assert.True(proposal.Date < first.Expires);
        Assert.Contains(first, proposal.PlayerStates!.Find("PS-A")!.Diplomacy!.Treaties);
        var renewed = Vote(engine, proposal, Treaty(proposal, "PS-B", "banking", new(renewal.Id, "accept", 1)));
        Assert.All(renewed.PlayerStates!.States, state =>
        {
            var contract = Assert.Single(state.Diplomacy!.Treaties, x => x.Kind == "banking");
            Assert.Equal(first.Expires!.Value.AddYears(1), contract.Expires);
        });
    }

    [Fact]
    public void OfflineWeekendCanRespondBeforeExpiryAndPreservesPersonalReview()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "weekend"));
        world = Direct(engine, world, new("ministry", Area: "finance", Mode: "ask"));
        world = Direct(engine, world, new("add", "health", Metric: "always", Comparison: "eq", Threshold: 1));
        // Reaffirming the incumbent healthcare priority must not generate a redundant request.
        Assert.Null(Office(Calendar(engine, world)).Continuity!.Scheme.Rules.Single(x => x.Key == "health").ReplyBy);
        world = ChangeOffice(world, Office(world) with { Policy = Office(world).Policy with { Priority = "Education" } });
        var request = Calendar(engine, world);
        var rule = Office(request).Continuity!.Scheme.Rules.Single(x => x.Key == "health");
        Assert.InRange(rule.ReplyBy!.Value.DayNumber - request.Date.DayNumber, 138, 261);
        var submitted = Calendar(engine, request, 262);
        Assert.Contains(Office(submitted).Continuity!.Log, e => e.Key == "health" && e.Reason == "fallback");
    }

    [Fact]
    public void OfflineCombinedConditionsAndDependencyNeedAnImplementedMotion()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "finance", Mode: "rules"));
        world = Direct(engine, world, new("add", "maintenance", Metric: "always", Comparison: "eq", Threshold: 1,
            Condition: new("and", "war", "lt", 0), Priority: 10));
        world = Direct(engine, world, new("add", "relief", Metric: "war", Comparison: "lt", Threshold: 0,
            Condition: new("or", "always", "eq", 1), Days: 14));
        var source = Office(world).Continuity!.Scheme.Rules[^1];
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("add", "health", Metric: "always",
            Comparison: "eq", Threshold: 1, Condition: new("or", "invented", "eq", 1))));
        world = Direct(engine, world, new("add", "audit", Metric: "always", Comparison: "eq", Threshold: 1, After: source.Id));
        var filed = Calendar(engine, world);
        Assert.Contains(Office(filed).Agenda, m => m.Target == "Emergency");
        Assert.DoesNotContain(Office(filed).Agenda, m => m.Action == "audit");
        var done = Calendar(engine, filed);
        Assert.Equal("Emergency", Office(done).Policy.Priority);
        // A successful predecessor cannot waive a cash reserve. The dependency
        // is not consumed by a blocked attempt and can be retried after funding.
        var blocked = Calendar(engine, done, 3);
        Assert.DoesNotContain(Office(blocked).Agenda, m => m.Target == "Maintenance");
        Assert.Contains(Office(blocked).Continuity!.Log, e => e.Key == "audit" && e.Reason == "reserve");
        Assert.Null(Office(blocked).Continuity!.Scheme.Rules.Single(x => x.Key == "audit").Consumed);
        var country = blocked.Countries[^1];
        var funded = blocked with
        {
            Countries = blocked.Countries.Replace(country, country with
            { Budget = country.Budget! with { Cash = country.Budget.StabilizationFund + country.PublicAccounts!.Law.Current.Spending } })
        };
        var chained = Office(Calendar(engine, funded, 3));
        var dependency = chained.Continuity!.Scheme.Rules.Single(x => x.Key == "audit");
        Assert.Equal(Assert.Single(Office(filed).Agenda, m => m.Target == "Emergency").Id, dependency.Consumed);
        Assert.Contains(chained.Agenda, m => m.Id == dependency.Filed && m.Action == "audit");
    }

    [Fact]
    public void OfflineDefensiveSwitchEndsWhenTheAttackingCountryMakesPeace()
    {
        var engine = new WorldEngine(Scenario);
        var opening = BorderWar.Value;
        var bilateral = opening with { Security = opening.Security! with { Disputes = [CurrentWar(opening)] } };
        var world = Negotiate(engine, bilateral, "PS-A", new("preset", "peace"));
        world = Negotiate(engine, world, "PS-B", new("preset", "peace"));
        var guarded = Calendar(engine, world);
        var dispute = CurrentWar(guarded);
        var attacker = dispute.Initiator ?? dispute.SideA;
        var defender = attacker == "PS-A" ? "PS-B" : "PS-A";
        Assert.Null(guarded.PlayerStates!.Find(attacker)!.Office!.Continuity!.Peace);
        var plan = guarded.PlayerStates!.Find(defender)!.Office!.Continuity!;
        Assert.NotNull(plan.Peace);
        guarded = Negotiate(engine, guarded, defender, new("ceiling", "finance", Amount: 0));
        var amended = guarded.PlayerStates!.Find(defender)!.Office!.Continuity!;
        Assert.Equal(plan.Scheme.Rules[0], amended.Scheme.Rules[0]);
        Assert.Equal(plan.BeforeAttack, amended.BeforeAttack);
        var closed = Calendar(engine, guarded with
        {
            Security = guarded.Security! with
            { Disputes = guarded.Security.Disputes.Replace(dispute, dispute with { PeaceOn = guarded.Date }) }
        });
        Assert.Null(closed.PlayerStates!.Find(defender)!.Office!.Continuity!.Peace);
    }

    [Fact]
    public void OfflineThreeCrisesRemainIndependentAndDoNotAuthorizeEscalation()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "vacation"));
        var cabinet = Office(world);
        var plan = cabinet.Continuity!;
        var start = world.Date;
        var due = start.AddDays(276);
        plan = plan with
        {
            Dilemmas = [new(Guid.NewGuid(), "warCouncil", null, start, due),
            new(Guid.NewGuid(), "recession", null, start, due), new(Guid.NewGuid(), "faction", null, start, due)]
        };
        world = ChangeOffice(world, cabinet with { Continuity = plan });
        var open = Calendar(engine, world, 184);
        Assert.Equal(3, Office(open).Continuity!.Dilemmas.Count(x => x.Result == null));
        var expired = Calendar(engine, open, 92);
        Assert.All(Office(expired).Continuity!.Dilemmas, d => Assert.Equal("expired", d.Result));
        Assert.DoesNotContain(Office(expired).Agenda, m => m.Action is "war" or "nuclear" or "cede");
    }

    [Fact]
    public void OfflineBankruptcyStopsConstructionBeforeChargingAnotherStage()
    {
        var engine = new WorldEngine(Scenario);
        var opening = Presidential.Value;
        var region = opening.PlayerStates!.States[0].Region;
        var work = Direct(engine, opening, new("measure", "industry", Partner: region, Mode: "cash", Amount: 2, Days: 4));
        var c = work.Countries[^1];
        var frozen = Calendar(engine, work with
        {
            Countries = work.Countries.Replace(c, c with
            { Budget = c.Budget! with { PaymentArrears = 100, Cash = 0 } })
        }, 14);
        var stage = Assert.Single(Office(frozen).Continuity!.Assignments);
        Assert.Equal("fiscalHold", stage.Hold);
        Assert.Equal(0, stage.Paid);
        Assert.Null(stage.Status);
        Assert.Equal(4, stage.Stages);
    }

    [Fact]
    public void OfflineInvestmentIsNationalAfterRatificationAndDefaultsFollowTheMissingContribution()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        WorldState Cash(WorldState w, string id, double value)
        {
            var c = w.Countries.Single(x => x.Id == id);
            return w with { Countries = w.Countries.Replace(c, c with { Budget = c.Budget! with { Cash = value } }) };
        }
        world = Cash(Cash(world, "PS-A", 1000000), "PS-B", 1000000);
        world = Negotiate(engine, world, "PS-A", new("accord", "investment", Partner: "PS-B", Amount: 2, Days: 6,
            Terms: new(Penalty: 10, Arbitration: true)));
        world = Negotiate(engine, world, "PS-B", new("answer", Mode: "accept", Item: Contract(world).Id));
        world = Calendar(engine, world, 7);
        var first = Contract(world);
        Assert.Equal("active", first.Status);
        Assert.Equal(first, Assert.Single(world.PlayerStates!.Find("PS-B")!.Obligations));
        var old = world.Countries.First(c => c.Id == "PS-A");
        world = world with { Countries = world.Countries.Replace(old, old with { GovernmentTerm = old.GovernmentTerm + 1 }) };
        world = Calendar(engine, world, 31);
        var second = Contract(world, "PS-B");
        Assert.Equal(first.Region, second.Region);
        Assert.Equal(2, second.Delivered);
        Assert.Equal(first.PaidUsd * 2, second.PaidUsd, 7);
        for (var n = 0; n < 3; n++) world = Calendar(engine, Cash(world, "PS-B", 0), 31);
        var end = Contract(world, "PS-B");
        Assert.Equal("breached", end.Status);
        Assert.Equal("PS-B", end.Fault);
        Assert.Equal(0, end.BuyerMisses);
        Assert.True(world.PlayerStates!.Find("PS-A")!.Obligations.IsDefaultOrEmpty);
        Assert.True(world.PlayerStates!.Find("PS-A")!.Reliability.IsDefaultOrEmpty);
        Assert.True(Assert.Single(world.PlayerStates!.Find("PS-B")!.Reliability).Change < 0);
    }

    [Fact]
    public void OfflineProgrammeRequiresAtLeastThreeDistinctVerifiableGoals()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("manifesto", Days: 365, Message: "power=100,food=100")));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("manifesto", Days: 365, Message: "power=100,food=100,food=100")));
        var adopted = Direct(engine, world, new("manifesto", Days: 365, Message: "power=100,food=100,approval=100"));
        Assert.Equal(3, Office(adopted).Continuity!.Politics.Promises.Length);
        Assert.Contains(adopted.Events, e => e.Type == "cabinet_review");
    }

    [Fact]
    public void ProcessingConstrainedExportsDependOnTheLabourPoolAndTheInvestmentPhase()
    {
        Assert.Equal(1, WorldEngine.ProcessingCapacity(.9, .65, .6, 0));
        Assert.Equal(1, WorldEngine.ProcessingCapacity(.3, .65, .6, 1));
        Assert.Equal(1, WorldEngine.ProcessingCapacity(.9, .1, .6, 1));
        Assert.InRange(WorldEngine.ProcessingCapacity(.9, .65, .6, 1), .75, .90);
        Assert.InRange(WorldEngine.ProcessingCapacity(.65, .55, .4, .75), .90, .99);
    }

    // Long deterministic runs are selected separately from the short CI suite.
    [Theory(Explicit = true)]
    [InlineData(0, 276)]
    [InlineData(20, 276)]
    [InlineData(2, 640)]
    public void CabinetWorldCalibration(int players, int days)
    {
        var engine = new WorldEngine(Scenario);
        // The first institutional close installs governments and their charters.
        var world = players == 2 ? BorderWar.Value : February.Value;
        if (players == 20)
        {
            var n = 0;
            foreach (var offer in GovernmentMarket.Offers(Scenario, world, Prices.Value)
                .Where(o => o.Offices.Any(s => s.Role == GovernmentMarket.Executive && !s.Occupied)).Take(20))
            {
                var job = offer.Offices.Single(o => o.Role == GovernmentMarket.Executive);
                var token = new Guid(++n, 0, 0, new byte[8]);
                var purchase = new SeatOrder(token, token, offer.Country, job.Role, offer.Term, offer.Form, job.Party, job.Credits, 1);
                world = engine.Appoint(world, new(purchase, token, world.Date));
                var state = world.PlayerStates!.Find(offer.Country)!;
                var edit = new PlayerOrder(token, token, state.Id, state.Office!.Leader.Mandate, "standing", Confirm: true, Seat: token)
                { Cabinet = new("preset", n % 2 == 0 ? "weekend" : "vacation") };
                world = engine.Govern(world, edit).World;
            }
            Assert.Equal(20, n);
            Assert.All(world.PlayerStates!.States, s => Assert.True(s.HasExecutive));
        }
        if (players == 2)
        {
            foreach (var id in new[] { "PS-A", "PS-B" })
                world = Negotiate(engine, world, id, new("preset", "vacation"));
        }
        var start = world.Date;
        var reports = new List<object>();
        for (var day = 1; day <= days; day++)
        {
            world = engine.Advance(world, true);
            if (day != days && day is not (92 or 184 or 276)) continue;
            var cabinets = world.PlayerStates?.States ?? [];
            var rules = cabinets.SelectMany(s => s.Office?.Continuity?.Log ?? []).ToArray();
            Assert.All(world.Countries, c => Assert.True(double.IsFinite(c.Debt)));
            Assert.All(cabinets, s =>
            {
                Assert.DoesNotContain(s.Office?.Agenda ?? [], m => rules.Any(r => r.Motion == m.Id) &&
                    m.Action is "war" or "nuclear" or "cede" or "resign" or "withdraw" or "reform");
                Assert.InRange(s.Office?.Continuity?.Log.Length ?? 0, 0, 96);
            });
            reports.Add(new
            {
                day,
                world.Date,
                Countries = world.Countries.Length,
                Players = cabinets.Length,
                Active = cabinets.Count(s => s.InOffice && s.HasExecutive),
                Population = world.Countries.Sum(c => c.Development?.Ages is { } ages ? ages.Children + ages.WorkingAge + ages.Seniors : 0),
                OutputUsd = world.Countries.Sum(c => c.Development?.Observation.NominalOutputUsd ?? 0),
                Actions = rules.Count(r => r.Motion != null),
                Crises = cabinets.Sum(s => s.Office?.Continuity?.Dilemmas.Length ?? 0),
                Wars = world.Security!.Disputes.Count(d => d.WarSince <= world.Date && d.PeaceOn == null)
            });
        }
        Assert.Equal(start.AddDays(days), world.Date);
        if (Environment.GetEnvironmentVariable("WORLDSIM_TEST_TMP") is { } path)
            File.WriteAllText(Path.Combine(path, $"cabinet-{players}.json"), JsonSerializer.Serialize(reports));
    }
}
