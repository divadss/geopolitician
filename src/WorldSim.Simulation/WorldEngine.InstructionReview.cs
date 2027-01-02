using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // A deputy retains their original portfolio. Only an exact, harmless instruction
    // can skip personal countersignature. No new power or spending authority is granted.
    private static bool Deputized(PlayerState player, CountryState country, OfficialMotion motion, DateOnly on)
    {
        if (player.Office?.Continuity is not { Deputy: { } seat } plan || plan.DeputyUntil <= on ||
            motion.Seat != seat || !CurrentPlan(player, country, plan) || plan.Until <= on ||
            motion.Action is not ("prioritize" or "doctrine" or "strategy" or "audit") || motion.Cost > 0) return false;
        return StandingActions.Any(a => a.Action == motion.Action && a.Target == motion.Target &&
            a.Option == motion.Option && !plan.Scheme.Forbidden.Contains(a.Key) &&
            plan.Scheme.Ministries.Any(m => m.Area == a.Area && m.Mode == "auto"));
    }

    private static WorldState StorePlan(WorldState world, PlayerState player, CabinetPlan plan) =>
        ReplaceState(world, player with { Office = player.Office! with { Continuity = plan } });

    private WorldState ReviewInstructions(WorldState world, PlayerState player)
    {
        var office = player.Office!;
        var plan = office.Continuity!;
        var country = world.Countries[_countryIndex[player.Id]];
        var date = world.Date;
        if (!CurrentPlan(player, country, plan))
            return ReplaceState(world, player with { Office = office with { Continuity = null } });
        if (plan.Reviewed >= date) return world;
        var attacked = plan.Scheme.Guard && (plan.Until == null || plan.Until > date) &&
            plan.Scheme.Ministries.Any(m => m.Area == "defence" && m.Mode != "manual") &&
            !plan.Scheme.Forbidden.Contains("security") &&
            world.Security?.Disputes.Any(w => w.WarSince <= date && w.PeaceOn == null && w.DomesticOpposition == null &&
            (w.SideA == player.Id || w.SideB == player.Id) && (w.Initiator ?? w.SideA) != player.Id) == true;
        if (attacked && plan.Peace == null)
        {
            var guard = new StandingRule(CabinetId(date, _countryIndex[player.Id], 990), "security", "war", "gt", 0, 10, null, 0, null);
            plan = Logged(plan with
            {
                Peace = plan.Scheme,
                BeforeAttack = country.Directives?.Strategy,
                Scheme = plan.Scheme with { Rules = plan.Scheme.Rules.Insert(0, guard) }
            }, new(date, "security", "attacked", "active"));
        }
        else if (!attacked && plan.Peace != null)
        {
            var imposed = plan.Scheme.Rules[0];
            if (imposed.Filed != null && office.Agenda.Any(m => m.Id == imposed.Filed))
            {
                office = office with { Agenda = office.Agenda.RemoveAll(m => m.Id == imposed.Filed) };
                player = player with { Office = office };
            }
            if (imposed.Filed != null && country.Directives is { Strategy: "Security" } policy &&
                office.Minutes.LastOrDefault(m => m.Action == "strategy" && m.Result == "implemented")?.MotionId == imposed.Filed)
            {
                var restored = policy with { Strategy = plan.BeforeAttack };
                country = country with { Directives = restored == new DomesticOrders(country.GovernmentTerm) ? null : restored };
                world = world with { Countries = world.Countries.SetItem(_countryIndex[player.Id], country) };
            }
            plan = Logged(plan with
            {
                Scheme = plan.Peace with { Rules = plan.Scheme.Rules.RemoveAt(0) },
                Peace = null,
                BeforeAttack = null
            }, new(date, "security", "restored", "completed"));
        }
        if (plan.Bargaining?.Until <= date)
            plan = Logged(plan with { Bargaining = null }, new(date, "bargaining", "sunset", "expired"));
        if (plan.Until <= date)
            plan = Logged(plan with { Scheme = EmptyScheme with { Forbidden = plan.Scheme.Forbidden, Budget = plan.Scheme.Budget, Ministries = PreserveCaps(EmptyScheme, plan.Scheme) }, Until = null, Deputy = null, DeputyUntil = null },
                new(date, plan.Scheme.Name, "sunset", "expired"));
        if (plan.DeputyUntil <= date || plan.Deputy != null && player.Seats?.Any(s => s.Id == plan.Deputy) != true)
            plan = Logged(plan with { Deputy = null, DeputyUntil = null }, new(date, "deputy", "sunset", "expired"));
        if (!plan.Executions.IsEmpty)
        {
            var updated = plan.Executions;
            foreach (var item in plan.Executions)
            {
                if (item.Completed == null && (office.Minutes.Any(m => m.MotionId == item.Motion &&
                    m.Result is "implemented" or "approved" or "signed") ||
                    plan.Log.Any(m => m.Motion == item.Motion && m.Result is "completed" or "implemented")))
                    updated = updated.Replace(item, item with { Completed = date });
                else if (item.Completed is { } executed && item.Closing == null && date.DayNumber - executed.DayNumber >= 60)
                {
                    var follow = MeasureOffice(world, player.Id);
                    var closing = OutcomeValue(item.Key, follow);
                    updated = updated.Replace(item, item with { Closing = closing });
                    if (closing != item.Opening)
                        plan = Learn(plan, "outcome", item.Key, item.Key == "solvency" ? closing < item.Opening : closing > item.Opening, date);
                }
            }
            if (updated != plan.Executions) plan = plan with { Executions = updated };
        }
        if (plan.Scheme.Rules.Any(r => r.Until <= date))
        {
            foreach (var old in plan.Scheme.Rules.Where(r => r.Until <= date))
                plan = Logged(plan, new(date, old.Key, "sunset", "expired"));
            plan = plan with { Scheme = plan.Scheme with { Rules = plan.Scheme.Rules.RemoveAll(r => r.Until <= date) } };
        }
        if (plan.Opening is { } start)
        {
            if (plan.Hundred == null && date.DayNumber - start.On.DayNumber >= 100)
                plan = plan with { Hundred = MeasureOffice(world, player.Id) };
            if (date.DayNumber - (plan.Annual ?? start).On.DayNumber >= 365)
                plan = plan with { Annual = MeasureOffice(world, player.Id) };
        }
        if (plan != office.Continuity) world = StorePlan(world, player, plan);
        if (plan.Assignments.Any(x => x.Status == null && x.Review <= date && !x.Option.StartsWith("fund/", StringComparison.Ordinal)) ||
            plan.Letters.Any(x => x.Reply == null && x.Expires <= date))
        {
            world = ReviewAssignments(world, world.PlayerStates!.Find(player.Id)!);
            plan = world.PlayerStates!.Find(player.Id)!.Office!.Continuity!;
        }
        if (plan.Dilemmas.Any(x => x.Result == null && x.Due <= date) ||
            plan.Assignments.Any(x => x.Status == null && x.Option.StartsWith("fund/", StringComparison.Ordinal) && x.Review <= date))
            world = ReviewCouncil(world, player.Id);
        if (plan.Outcomes.Any(x => x.Closing == null && x.Due <= date || x.NextService <= date))
            world = ReviewOutcomes(world, world.PlayerStates!.Find(player.Id)!);
        if (!plan.Accords.IsEmpty)
            world = ReviewAccords(world, player.Id);
        plan = world.PlayerStates!.Find(player.Id)!.Office!.Continuity!;
        if (plan.Scheme.Rules.IsEmpty && plan.Remit == null || plan.Reviewed is { } previous && date.DayNumber - previous.DayNumber < 3) return world;
        var state = world.PlayerStates!.Find(player.Id)!;
        plan = plan with { Reviewed = date };
        world = StorePlan(world, state, plan);
        var snapshot = MeasureOffice(world, player.Id);
        var reserved = new HashSet<string>(StringComparer.Ordinal);
        // Conflicts are settled by priority, ties retain insertion order. Do not
        // oscillate between two valid strategies when the high-priority one is in force.
        foreach (var rule in plan.Scheme.Rules.OrderByDescending(r => r.Priority))
        {
            state = world.PlayerStates!.Find(player.Id)!;
            var current = state.Office!.Continuity!;
            var next = ApplyInstruction(world, state, current, rule, false, snapshot, reserved);
            if (next != world) world = next;
        }
        return plan.Remit != null ? ReviewRemit(world, player.Id, snapshot, reserved) : world;
    }

    private static bool Meets(StandingRule r, double value) => double.IsFinite(value) && r.Comparison switch
    {
        "lt" => value < r.Threshold,
        "gt" => value > r.Threshold,
        "eq" => Math.Abs(value - r.Threshold) < .000001,
        "le" => value <= r.Threshold,
        "ge" => value >= r.Threshold,
        _ => false
    };

    private WorldState ApplyInstruction(WorldState world, PlayerState player, CabinetPlan plan,
        StandingRule rule, bool authorized, OfficeCheckpoint? today = null, HashSet<string>? reserved = null, bool initiative = false)
    {
        var scheme = plan.Scheme;
        var action = StandingActions.First(a => a.Key == rule.Key);
        var area = scheme.Ministries.Single(m => m.Area == action.Area);
        var on = world.Date;
        WorldState Skip(string reason)
        {
            if (authorized || plan.Log.Any(x => x.Key == rule.Key && x.Reason == reason && on.DayNumber - x.On.DayNumber < 30)) return world;
            var notes = plan.Log.Length >= 96 ? plan.Log.RemoveAt(0) : plan.Log;
            var at = notes.Length;
            while (at > 0 && notes[at - 1].On == on && notes[at - 1].Motion != null) at--;
            return StorePlan(world, player, plan with { Log = notes.Insert(at, new(on, rule.Key, reason, "skipped", rule.Metric)) });
        }
        if (scheme.Forbidden.Contains(action.Key)) return Skip("forbidden");
        if (initiative && area.Mode == "ask") return Skip("personal");
        if (area.Mode == "manual") return Skip("personal");
        if (rule.Until <= on || plan.Until <= on) return world;
        var preceding = scheme.Rules.FirstOrDefault(x => x.Id == rule.After);
        var success = rule.After == null ? null :
            plan.Executions.LastOrDefault(x => x.Rule == rule.After && x.Completed != null)?.Motion;
        if (success == null && preceding?.Filed is { } previous &&
            player.Office!.Minutes.Any(m => m.MotionId == previous && m.Result is "implemented" or "approved" or "signed"))
            success = previous;
        if (rule.After != null && (success == null || success == rule.Consumed)) return Skip("predecessor");
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var office = player.Office!;
        var snapshot = today ?? MeasureOffice(world, player.Id);
        var power = country.Politics?.Power;
        var target = action.Target;
        var output = OutputOf(country);
        var budgets = country.PublicAccounts?.Law;
        var available = budgets?.Current.Spending / 12 ?? 0;
        var drafts = world.PlayerStates!.Proposals ?? [];
        bool Matches(string peer)
        {
            if (rule.Partner != null) return rule.Partner == peer;
            if (rule.Group == null) return true;
            var rival = world.Security!.AtWar(player.Id, peer, on) || AccessModel.Affinity(_scenario, world, player.Id, peer) < -25;
            var ally = world.Security!.DefensePacts?.Any(p => p.Since <= on && (p.Owes(player.Id, peer) || p.Owes(peer, player.Id))) == true;
            return rule.Group == (rival ? "rival" : ally ? "ally" : "neutral");
        }
        var offer = drafts.FirstOrDefault(p => p.Recipient.Country == player.Id && p.Expires > on &&
            p.Region == null && Matches(p.Sender.Country) &&
            p.Topic == action.Action && p.Clause == action.Option);
        var renewal = action.Action != "treaty" ? null : player.Diplomacy?.Treaties.FirstOrDefault(t => t.Kind == action.Option && t.Ended == null &&
            t.InForce(on) && t.Expires <= LimitDate(on, scheme.Responses + 34) && Matches(t.Partner) &&
            !drafts.Any(p => p.Sender.Country == player.Id && p.Recipient.Country == t.Partner && p.Clause == t.Kind));
        var active = world.Security!.Disputes.Where(w => w.Involves(player.Id) && w.WarSince <= on && w.PeaceOn == null &&
            w.DomesticOpposition == null && Matches(w.SideOf(player.Id) == w.SideA ? w.SideB : w.SideA));
        double WarValue(DisputeState w, string metric)
        {
            var member = WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, player.Id, active: true);
            return metric switch
            {
                "duration" => on.DayNumber - w.WarSince!.Value.DayNumber,
                "killed" => member?.Briefing?.Reported ?? member?.Killed ?? double.NaN,
                "cost" => member?.Entry.Output > 0 ? 100 * member.CostUsd / (12 * member.Entry.Output) : double.NaN,
                "support" => member?.Support ?? double.NaN,
                "exhaustion" => member?.Exhaustion ?? double.NaN,
                _ => double.NaN
            };
        }
        static bool PerWar(string? metric) => metric is "duration" or "killed" or "cost" or "support" or "exhaustion";
        double Observe(string metric, DisputeState? war) => metric switch
        {
            "always" => 1,
            "food" => snapshot.Food * 100,
            "power" => snapshot.Power * 100,
            "approval" => snapshot.Approval,
            "cash" => snapshot.Cash / output * 100,
            "debt" => snapshot.Debt / (output * 12) * 100,
            "corruption" => power?.Corruption ?? double.NaN,
            "loyalty" => power?.Loyalty ?? double.NaN,
            "stability" => power?.Stability ?? double.NaN,
            "warning" => office.IntelligenceStaff <= 0 || office.IntelligenceSince == null ? double.NaN :
                world.Security.Intelligence?.FirstOrDefault(s => s.CountryId == player.Id && s.Quality > 0)?.Reports
                    .Where(r => r.Concerned == player.Id && r.On >= office.IntelligenceSince && r.PreparedOn != null &&
                        r.ConfirmedOn == null && r.On <= on && on.DayNumber - r.On.DayNumber <= 30)
                    .Select(r => r.Confidence).DefaultIfEmpty().Max() ?? double.NaN,
            "fronts" => snapshot.Fronts,
            "war" => active.Count(),
            "confidence" => office.Agreement?.ConfidenceOn == null ? 0 : 1,
            "offers" => offer == null ? 0 : 1,
            "renewal" => renewal == null ? 0 : 1,
            _ => war == null ? double.NaN : WarValue(war, metric)
        };
        bool Trigger(DisputeState? candidate)
        {
            var primary = Meets(rule, Observe(rule.Metric, candidate));
            if (rule.Condition is not { } c) return primary;
            var extra = Meets(rule with { Comparison = c.Comparison, Threshold = c.Threshold }, Observe(c.Metric, candidate));
            return c.Join == "and" ? primary && extra : primary || extra;
        }
        var war = action.Action == "peace" || PerWar(rule.Metric) || PerWar(rule.Condition?.Metric) ? active.FirstOrDefault(w =>
            Trigger(w) && (action.Action != "peace" ||
             WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, player.Id)?.PeaceMode is not ("manual" or "objective") &&
             (offer == null || offer.Dispute == w.Id))) : null;
        var observed = Observe(rule.Metric, war);
        if (!double.IsFinite(observed) && rule.Condition != null) observed = Observe(rule.Condition.Metric, war);
        if (!double.IsFinite(observed)) observed = 0;
        TreatyReply? talks = null;
        if (action.Action == "peace") target = war?.Id;
        if (action.Action == "treaty") target = offer?.Sender.Country ?? renewal?.Partner ?? rule.Partner;
        if (offer != null) talks = new(offer.Id, "accept", offer.Years, offer.Share);
        else if (action.Action == "treaty" && renewal != null) talks = new(Years: 1);
        if (action.Action == "assent") target = office.Agenda.FirstOrDefault(m => m.Stage == "assent" && m.Review > on)?.Id.ToString("D");
        // Incumbents already stand through their governing party. The opposition's
        // nomination action is not available to them. Use a costed campaign meeting.
        if (action.Action == "campaign")
        {
            if (country.NextElection == DateOnly.MaxValue || country.NextElection <= on ||
                country.NextElection.DayNumber - on.DayNumber > 120 || office.Party == null ||
                country.Institutions?.Government?.PermitsElections(country) != true) return world;
            target = office.Interests.MaxBy(g => g.Influence * (100 - g.Trust))?.Id;
            if (target == null) return world;
        }
        CoalitionRequest? coalition = null;
        if (action.Action == "coalition")
        {
            if (office.Agreement is not { ConfidenceOn: not null } agreement ||
                country.Assembly is not { } chamber || country.Politics is not { } politics ||
                politics.Parties.FirstOrDefault(p => p.Id == office.Party) is not { } lead) return world;
            var members = agreement.Partners.Where(m => m.Departed == null).Select(m => m.Seat).ToList();
            var majority = chamber.Seats.Values.Sum() / 2 + 1;
            var held = chamber.Seats.GetValueOrDefault(lead.Id) + members.Sum(m => chamber.Seats.GetValueOrDefault(m.Party));
            // Preserve the coalition and ask compatible parties for outside support.
            // No new ministry, programme or foreign obligation is promised.
            foreach (var party in politics.Parties.Where(p => p.Admitted && p.Id != lead.Id &&
                chamber.Seats.GetValueOrDefault(p.Id) > 0 && !agreement.Partners.Any(m => m.Seat.Party == p.Id))
                .OrderBy(p => p.Program.Distance(lead.Program)).ThenByDescending(p => chamber.Seats[p.Id]))
            {
                if (held >= majority) break;
                members.Add(new(party.Id, Outside: true));
                held += chamber.Seats[party.Id];
            }
            if (held < majority) return world;
            coalition = new([.. members]);
        }
        var subject = coalition == null ? offer?.Id.ToString("D") ?? target : string.Join(", ", coalition.Members.Select(m => m.Party));
        WorldState Update(StandingRule next, CabinetEntry? entry = null)
        {
            if (authorized) return world;
            // A cabinet initiative is ephemeral. It was never inserted in the player's rule list.
            if (initiative) return entry == null ? world : Skip(entry.Reason);
            var changed = plan with { Scheme = scheme with { Rules = scheme.Rules.Replace(rule, next) } };
            return StorePlan(world, player, entry == null ? changed : Logged(changed, entry));
        }
        if (!Trigger(war) || action.Action is "peace" or "assent" or "treaty" && target == null)
            return rule.Asked == null && !rule.Declined ? world :
                Update(rule with { Asked = null, Subject = null, Declined = false });
        if ((rule.Declined || rule.Asked != null) && rule.Subject != subject)
            return Update(rule with { Asked = null, Subject = null, Declined = false });
        if (rule.Declined || authorized && rule.Asked is { } asked && (rule.ReplyBy ?? LimitDate(asked, scheme.Responses)) <= on)
            return world;
        var slot = action.Action == "emergency" ? action.Key : action.Action;
        if (reserved?.Contains(slot) == true) return Skip("conflict");
        if (plan.Peace != null && rule == scheme.Rules[0] && country.Directives?.Strategy == "Security" ||
            action.Action == "prioritize" && office.Policy.Priority == target ||
            action.Action == "strategy" && country.Directives?.Strategy == action.Option)
        {
            reserved?.Add(slot);
            return world;
        }
        if (rule.Last is { } date && on.DayNumber - date.DayNumber < 30 ||
            plan.Executions.Any(x => x.Key == rule.Key && x.Subject == subject && on.DayNumber - x.Filed.DayNumber < 30) ||
            office.Agenda.Any(m => m.Action == action.Action && m.Stage != "request" &&
                (m.Action != "emergency" || m.Option == action.Option))) return world;
        var spent = plan.SpentOn is { } day && day.Month == on.Month && day.Year == on.Year ? plan.Spent : 0;
        var cost = MotionCost(country, action.Action, rule.Amount);
        var costs = plan.SpentOn is { } billed && billed.Year == on.Year && billed.Month == on.Month ? plan.Costs : [];
        var used = costs.FirstOrDefault(m => m.Area == area.Area)?.Cost ?? 0;
        var over = cost > 0 && (spent + cost > available * scheme.Budget / 100 + 1e-8 ||
            used + cost > available * area.Ceiling / 100 + 1e-8);
        var deadline = LimitDate(on, scheme.Responses);
        foreach (var limit in new[] { plan.Until, rule.Until, renewal?.Expires, offer?.Expires })
            if (limit is { } sunset && sunset.DayNumber - on.DayNumber >= PersonalReview + 15 &&
                deadline.DayNumber > sunset.DayNumber - 15) deadline = sunset.AddDays(-15);
        if (initiative && over) return Skip("limit");
        if (plan.Remit is { } ceiling && ceiling.Until > on && cost > 0 &&
            DebtRatio(country) >= ceiling.DebtLimit && action.Key is not ("power" or "food" or "services"))
            return Skip("debt");
        if (!authorized && (over || area.Mode == "ask"))
        {
            if (rule.Asked == null)
                return Update(rule with { Asked = on, Subject = subject, ReplyBy = deadline }, new(on, rule.Key, over ? "limit" : "ask",
                    "waiting", rule.Metric, observed, Subject: subject));
            if (on < (rule.ReplyBy ?? LimitDate(rule.Asked.Value, scheme.Responses))) return world;
            if (over) return Update(rule with { Asked = null, Declined = true },
                new(on, rule.Key, "limit", "expired", rule.Metric, observed, Subject: subject));
        }
        if (cost > 0 && cost > FreeCash(country, office)) return Skip("reserve");
        var serial = CabinetId(on, index, 200 + scheme.Rules.IndexOf(rule));
        // A personal approval may arrive on the same day as an automatic filing
        // after another rule has been removed. Keep unrelated histories distinct.
        var sequence = 300;
        while (office.Minutes.Any(m => m.MotionId == serial) || office.Agenda.Any(m => m.Id == serial))
            serial = CabinetId(on, index, sequence++);
        var order = new PlayerOrder(serial, Guid.Empty, player.Id, office.Leader.Mandate, action.Action, target,
            action.Option, rule.Amount, Confirm: true, Talks: talks, Coalition: coalition, Seat: plan.Seat)
        { PeaceMode = rule.Key == "talks" ? "urgent" : null };
        if (action.Action == "campaign") order = order with
        {
            Action = "standing",
            Target = null,
            Cabinet = new("session", "campaignFocus", Partner: target)
        };
        var done = rule with { Asked = null, Subject = null, Last = on, ReplyBy = null, Filed = serial, Consumed = success };
        try
        {
            var submitted = Govern(world, order);
            reserved?.Add(slot);
            var revised = submitted.World with { Revision = world.Revision, Events = world.Events };
            var applied = revised.PlayerStates!.Find(player.Id)!.Office!.Continuity!;
            var updated = applied with
            {
                Scheme = initiative ? scheme : scheme with { Rules = scheme.Rules.Replace(rule, done) },
                Executions = Remember(applied, new(rule.Id, action.Action == "assent" ? Guid.Parse(target!) : serial,
                    rule.Key, on, subject, Opening: OutcomeValue(rule.Key, snapshot))),
                SpentOn = on,
                Costs = costs.RemoveAll(m => m.Area == area.Area).Add(new(area.Area, used + cost)),
                Spent = spent + cost
            };
            var recorded = Logged(updated, new(on, rule.Key, initiative ? "initiative" : authorized ? "authorized" : rule.Asked != null ? "fallback" : "condition",
                submitted.Receipt.Result, rule.Metric, observed, action.Action == "assent" ? Guid.Parse(target!) : serial, subject));
            return StorePlan(revised, revised.PlayerStates!.Find(player.Id)!, recorded);
        }
        catch (InvalidOperationException) when (!authorized)
        {
            // Legal obstacles (a caretaker, an already active directive, no reservists)
            // never suppress the daily simulation or turn into repeated manual orders.
            return Update(done with { Filed = rule.Filed, Consumed = rule.Consumed }, new(on, rule.Key, "unavailable", "skipped", rule.Metric, observed, Subject: subject));
        }
    }
}
