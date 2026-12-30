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
        if (plan.Until <= date)
            plan = Logged(plan with { Scheme = EmptyScheme with { Forbidden = plan.Scheme.Forbidden, Budget = plan.Scheme.Budget }, Until = null, Deputy = null, DeputyUntil = null },
                new(date, plan.Scheme.Name, "sunset", "expired"));
        if (plan.DeputyUntil <= date || plan.Deputy != null && player.Seats?.Any(s => s.Id == plan.Deputy) != true)
            plan = Logged(plan with { Deputy = null, DeputyUntil = null }, new(date, "deputy", "sunset", "expired"));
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
        if (!plan.Accords.IsEmpty)
            world = ReviewAccords(world, player.Id);
        plan = world.PlayerStates!.Find(player.Id)!.Office!.Continuity!;
        if (plan.Scheme.Rules.IsEmpty || plan.Reviewed is { } previous && date.DayNumber - previous.DayNumber < 3) return world;
        var state = world.PlayerStates!.Find(player.Id)!;
        plan = plan with { Reviewed = date };
        world = StorePlan(world, state, plan);
        var snapshot = MeasureOffice(world, player.Id);
        var reserved = new HashSet<string>(StringComparer.Ordinal);
        // Conflicts are settled by priority, ties retain insertion order. Do not
        // oscillate between two valid strategies when the high-priority one is in force.
        foreach (var rule in plan.Scheme.Rules.OrderByDescending(r => r.Priority))
        {
            var action = StandingActions.Single(a => a.Key == rule.Key);
            if (plan.Scheme.Forbidden.Contains(rule.Key) || reserved.Contains(action.Action) ||
                plan.Scheme.Ministries.Any(m => m.Area == action.Area && m.Mode == "manual")) continue;
            state = world.PlayerStates!.Find(player.Id)!;
            var current = state.Office!.Continuity!;
            var next = ApplyInstruction(world, state, current, rule, false, snapshot, reserved);
            if (next != world) world = next;
        }
        return world;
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
        StandingRule rule, bool authorized, OfficeCheckpoint? today = null, HashSet<string>? reserved = null)
    {
        var scheme = plan.Scheme;
        var action = StandingActions.First(a => a.Key == rule.Key);
        var area = scheme.Ministries.Single(m => m.Area == action.Area);
        var on = world.Date;
        if (scheme.Forbidden.Contains(action.Key) || area.Mode == "manual" || rule.Until <= on || plan.Until <= on) return world;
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
        var offer = drafts.FirstOrDefault(p => p.Recipient.Country == player.Id && p.Expires > on &&
            p.Region == null && (rule.Partner == null || rule.Partner == p.Sender.Country) &&
            p.Topic == action.Action && p.Clause == action.Option);
        var renewal = action.Action != "treaty" ? null : player.Diplomacy?.Treaties.FirstOrDefault(t => t.Kind == action.Option && t.Ended == null &&
            t.Expires <= on && t.Expires?.DayNumber >= on.DayNumber - 30 &&
            (rule.Partner == null || t.Partner == rule.Partner) && !player.Diplomacy.Active(t.Kind, t.Partner, on));
        var active = world.Security!.Disputes.Where(w => w.Involves(player.Id) && w.WarSince <= on && w.PeaceOn == null &&
            w.DomesticOpposition == null && (rule.Partner == null || w.Involves(rule.Partner)));
        double WarValue(DisputeState w)
        {
            var member = WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, player.Id, active: true);
            return rule.Metric switch
            {
                "duration" => on.DayNumber - w.WarSince!.Value.DayNumber,
                "killed" => member?.Killed ?? double.NaN,
                "cost" => member?.Entry.Output > 0 ? 100 * member.CostUsd / member.Entry.Output : double.NaN,
                "support" => member?.Support ?? double.NaN,
                "exhaustion" => member?.Exhaustion ?? double.NaN,
                _ => double.NaN
            };
        }
        var perWar = rule.Metric is "duration" or "killed" or "cost" or "support" or "exhaustion";
        var war = action.Action == "peace" || perWar ? active.FirstOrDefault(w =>
            (!perWar || Meets(rule, WarValue(w))) && (action.Action != "peace" ||
             WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, player.Id)?.PeaceMode is not ("manual" or "objective") &&
             (offer == null || offer.Dispute == w.Id))) : null;
        double observed = rule.Metric switch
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
            _ => war == null ? double.NaN : WarValue(war)
        };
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
            var changed = plan with { Scheme = scheme with { Rules = scheme.Rules.Replace(rule, next) } };
            return StorePlan(world, player, entry == null ? changed : Logged(changed, entry));
        }
        if (!Meets(rule, observed) || action.Action is "peace" or "assent" or "treaty" && target == null)
            return rule.Asked == null && !rule.Declined ? world :
                Update(rule with { Asked = null, Subject = null, Declined = false });
        if ((rule.Declined || rule.Asked != null) && rule.Subject != subject)
            return Update(rule with { Asked = null, Subject = null, Declined = false });
        if (rule.Declined || authorized && rule.Asked is { } asked && (rule.ReplyBy ?? LimitDate(asked, scheme.Responses)) <= on)
            return world;
        reserved?.Add(action.Action);
        if (!authorized && rule.Last is { } date && on.DayNumber - date.DayNumber < 30 ||
            office.Agenda.Any(m => m.Action == action.Action && m.Stage != "request")) return world;
        var spent = plan.SpentOn is { } day && day.Month == on.Month && day.Year == on.Year ? plan.Spent : 0;
        var cost = MotionCost(country, action.Action, rule.Amount);
        var over = cost > 0 && spent + cost > available * scheme.Budget / 100 + 1e-8;
        if (!authorized && (over || area.Mode == "ask"))
        {
            if (rule.Asked == null)
                return Update(rule with { Asked = on, Subject = subject, ReplyBy = LimitDate(on, scheme.Responses) }, new(on, rule.Key, over ? "limit" : "ask",
                    "waiting", rule.Metric, observed, Subject: subject));
            if (on < (rule.ReplyBy ?? LimitDate(rule.Asked.Value, scheme.Responses))) return world;
            if (over) return Update(rule with { Asked = null, Declined = true },
                new(on, rule.Key, "limit", "expired", rule.Metric, observed, Subject: subject));
        }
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
        var done = rule with { Asked = null, Subject = null, Last = on, ReplyBy = null };
        try
        {
            var submitted = Govern(world, order);
            var revised = submitted.World with { Revision = world.Revision, Events = world.Events };
            var applied = revised.PlayerStates!.Find(player.Id)!.Office!.Continuity!;
            var updated = applied with
            {
                Scheme = scheme with { Rules = scheme.Rules.Replace(rule, done) },
                SpentOn = on,
                Spent = spent + cost
            };
            var recorded = Logged(updated, new(on, rule.Key, authorized ? "authorized" : rule.Asked != null ? "fallback" : "condition",
                submitted.Receipt.Result, rule.Metric, observed, action.Action == "assent" ? Guid.Parse(target!) : serial, subject));
            return StorePlan(revised, revised.PlayerStates!.Find(player.Id)!, recorded);
        }
        catch (InvalidOperationException) when (!authorized)
        {
            // Legal obstacles (a caretaker, an already active directive, no reservists)
            // never suppress the daily simulation or turn into repeated manual orders.
            return Update(done, new(on, rule.Key, "unavailable", "skipped", rule.Metric, observed, Subject: subject));
        }
    }
}
