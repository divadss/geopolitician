using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record CabinetAction(string Key, string Area, string Action, string? Option = null,
    int Max = 0, int Min = 0, string? Target = null);

public sealed partial class WorldEngine
{
    // At 365/4 simulated days per real day these leave at least 36, 48 or 72 hours.
    public const int PersonalReview = 138;
    internal static int ResponseDays(GovernmentOffice office) =>
        office.Continuity is { } p && p.Mandate == office.Leader.Mandate ? Math.Max(PersonalReview, p.Scheme.Responses) : PersonalReview;

    public static ImmutableArray<string> Departments { get; } =
        ["finance", "economy", "interior", "defence", "foreign", "cabinet"];
    public static ImmutableArray<string> Indicators { get; } =
        ["always", "food", "power", "approval", "cash", "debt", "corruption", "loyalty", "stability",
         "fronts", "warning", "war", "killed", "cost", "duration", "exhaustion", "support", "confidence", "offers", "renewal"];
    // Explicit, closed list. There is deliberately no general-purpose order in a standing instruction.
    public static ImmutableArray<CabinetAction> StandingActions { get; } =
    [
        new("food", "economy", "emergency", "food", 5, 1),
        new("power", "economy", "emergency", "power", 5, 1),
        new("services", "interior", "emergency", "services", 5, 1),
        new("ration", "economy", "rationing", "ration", 100, 1),
        new("normalSupply", "economy", "rationing", "automatic"),
        new("growth", "economy", "strategy", "Industry"),
        new("recovery", "economy", "strategy", "Recovery"),
        new("social", "economy", "strategy", "Households"),
        new("resilience", "economy", "strategy", "Resilience"),
        new("solvency", "finance", "strategy", "Solvency"),
        new("security", "defence", "strategy", "Security"),
        new("neutral", "cabinet", "strategy", "automatic"),
        new("audit", "finance", "audit"),
        new("health", "finance", "prioritize", Target: "Healthcare"),
        new("relief", "finance", "prioritize", Target: "Emergency"),
        new("maintenance", "finance", "prioritize", Target: "Maintenance"),
        new("mobilize", "defence", "mobilization", "call", 100, 1),
        new("release", "defence", "mobilization", "release"),
        new("defend", "defence", "doctrine", "Defence in depth"),
        new("readiness", "defence", "alert", "readiness", 2, 1),
        new("standDown", "defence", "alert", "automatic"),
        new("conversion", "defence", "warEconomy", "conversion", 100, 1),
        new("stopConversion", "defence", "warEconomy", "automatic"),
        new("recruit", "defence", "recruitment", "intake", 100, 1),
        new("truce", "foreign", "peace", "truce"),
        new("talks", "foreign", "peace", "timing"),
        new("embassy", "foreign", "treaty", "embassy"),
        new("banking", "foreign", "treaty", "banking"),
        new("transit", "foreign", "treaty", "transit"),
        new("campaign", "cabinet", "campaign"),
        new("coalitionSupport", "cabinet", "coalition"),
        new("sign", "cabinet", "assent", "sign"),
        new("intelligence", "interior", "intelligence", Max: 25, Min: 10)
    ];

    // Allow time for the scheduled check and for a legally required domestic
    // vote if an "ask first" instruction ultimately submits a reply.
    internal static int OfferDays(GovernmentOffice office) => ResponseDays(office) +
        (office.Continuity?.Scheme.Ministries.Any(m => m.Area == "foreign" && m.Mode == "ask") == true ? 15 : 0);

    private static CabinetScheme EmptyScheme => new("custom",
        [.. Departments.Select(x => new MinistryInstruction(x, "manual"))], [], [], 2, PersonalReview);

    private static bool CurrentPlan(PlayerState state, CountryState country, CabinetPlan p) =>
        state.InOffice && state.HasExecutive && p.Term == country.GovernmentTerm &&
        p.Mandate == state.Office!.Leader.Mandate &&
        (p.Seat is { } seat ? state.Seats?.Any(s => s.Role == GovernmentMarket.Executive && s.Id == seat) == true :
            state.Status == "Founded" && !state.Retired);

    private CabinetPlan InstructionsFor(WorldState world, PlayerState player, CountryState country)
    {
        if (player.Office!.Continuity is { } existing && CurrentPlan(player, country, existing)) return existing;
        return new(player.Office.Leader.Mandate, player.Seats?.FirstOrDefault(s => s.Role == GovernmentMarket.Executive)?.Id,
            country.GovernmentTerm, EmptyScheme with { Name = "legacy" }, [], [], [], [])
        { Opening = MeasureOffice(world, player.Id), Accords = player.Obligations.IsDefault ? [] : player.Obligations };
    }

    private static CabinetPlan Logged(CabinetPlan plan, CabinetEntry entry) => plan with
    {
        Log = (plan.Log.Length >= 96 ? plan.Log.RemoveAt(0) : plan.Log).Add(entry)
    };

    private static Guid CabinetId(DateOnly on, int country, int serial) =>
        new(on.DayNumber, (short)country, (short)serial, 112, 111, 108, 105, 99, 121, 1, 0);

    private static CabinetScheme Preset(string key, DateOnly on, int country)
    {
        var scheme = EmptyScheme;
        var rules = ImmutableArray.CreateBuilder<StandingRule>();
        void Add(string action, string metric, string test, int level, int priority, int amount = 0) =>
            rules.Add(new(CabinetId(on, country, 100 + rules.Count), action, metric, test, level, priority, null, amount, null));
        Add("food", "food", "lt", 85, 10, 2);
        Add("power", "power", "lt", 80, 9, 2);
        Add("audit", "corruption", "gt", 65, 4);
        Add("defend", "war", "gt", 0, 9);
        if (key == "war")
        {
            Add("mobilize", "war", "gt", 0, 10, 25);
            Add("release", "war", "eq", 0, 8);
            Add("conversion", "fronts", "gt", 0, 6, 15);
            Add("stopConversion", "war", "eq", 0, 6);
            Add("truce", "exhaustion", "gt", 80, 7);
        }
        else if (key == "recession")
        {
            Add("solvency", "debt", "gt", 95, 8);
            Add("recovery", "debt", "le", 95, 7);
            Add("health", "approval", "lt", 35, 5);
        }
        else if (key == "peace") Add("growth", "war", "eq", 0, 3);
        if (key is "weekend" or "vacation")
        {
            Add("embassy", "offers", "gt", 0, 4);
            Add("banking", "renewal", "gt", 0, 3);
            Add("campaign", "always", "eq", 1, 2);
            Add("coalitionSupport", "confidence", "eq", 1, 7);
        }
        return scheme with
        {
            Name = key,
            Duration = key switch { "weekend" => 276, "vacation" => 730, _ => 0 },
            Guard = key is "peace" or "weekend" or "vacation",
            Rules = rules.ToImmutable(),
            Responses = key is "weekend" or "vacation" ? 276 : 138,
            Ministries = [.. scheme.Ministries.Select(m => m with { Mode = m.Area == "foreign" && key != "war" ? "ask" : "rules" })]
        };
    }

    private static double OutcomeValue(string key, OfficeCheckpoint state) => key switch
    {
        "food" => state.Food * 100,
        "power" => state.Power * 100,
        "solvency" => state.Debt,
        "growth" or "recovery" => state.Output,
        "security" or "mobilize" or "readiness" => state.Personnel,
        _ => state.Approval
    };

    private static ImmutableArray<StandingReceipt> Remember(CabinetPlan plan, StandingReceipt item)
    {
        var entries = plan.Executions;
        if (entries.Length >= 160)
        {
            var pinned = plan.Scheme.Rules.Where(r => r.After != null).Select(r =>
                entries.LastOrDefault(e => e.Rule == r.After && e.Completed != null)?.Motion).ToHashSet();
            entries = entries.Remove(entries.First(e => !pinned.Contains(e.Motion)));
        }
        return entries.Add(item);
    }

    private static StandingRule CleanRule(StandingRule r) => r with
    { Asked = null, Declined = false, Subject = null, ReplyBy = null, Last = null, Filed = null, Consumed = null };

    private static ImmutableArray<MinistryInstruction> PreserveCaps(CabinetScheme incoming, CabinetScheme current) =>
        [.. incoming.Ministries.Select(m => m with { Ceiling = Math.Min(m.Ceiling, current.Ministries.Single(x => x.Area == m.Area).Ceiling) })];

    private static bool PermitsFallback(PlayerState state, OfficialMotion motion, WorldState world)
    {
        if (motion.Action == "armistice" && world.Security?.Disputes.FirstOrDefault(d => d.Id == motion.Target) is { } war &&
            WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, state.Id)?.PeaceMode is "manual" or "objective") return false;
        // A plan replaces the legacy catch-all delegation. Fallbacks go through the same
        // rule queue and budget as proactive decisions, never a second spending path.
        return state.Office?.Continuity is null or { Scheme.Name: "legacy" };
    }

    private static InvalidOperationException BadInstruction() =>
        new("Tento pokyn není pro současný mandát nebo vybranou situaci dostupný.");

    private (WorldState World, StateReceipt Receipt) InstructCabinet(WorldState world, PlayerState player,
        CountryState country, PlayerOrder order, bool minister)
    {
        var command = order.Cabinet!;
        var office = player.Office!;
        if (!order.Confirm || !player.InOffice || !player.HasExecutive || minister || order.Lobby ||
            order.Policy != null || order.Option != null || order.Target != null || order.Value != 0 ||
            command.Kind == null || command.Kind.Length > 20 || command.Partner?.Length > 128 ||
            command.Message?.Length > 500 || command.Key?.Length > 60 || command.Area?.Length > 32 ||
            command.Metric?.Length > 32 || command.Mode?.Length > 32 || command.Comparison?.Length > 4)
            throw BadInstruction();
        var plan = InstructionsFor(world, player, country);
        // Keep current response and execution records when editing a guarded plan.
        var scheme = plan.Peace is { } peace ? peace with { Rules = plan.Scheme.Rules.RemoveAt(0) } : plan.Scheme;
        if (command.Kind is not ("preset" or "save" or "load" or "ministry" or "limits" or "ceiling" or "guard" or "hold" or
            "forbid" or "permit" or "add" or "remove" or "undo")) scheme = plan.Scheme;
        var key = command.Key ?? "";
        var rule = scheme.Rules.FirstOrDefault(r => r.Id == command.Item);
        var on = world.Date;
        var id = _countryIndex[player.Id];
        var result = "completed";
        switch (command.Kind)
        {
            case "preset" when key is "peace" or "war" or "recession" or "weekend" or "vacation" or "manual":
                scheme = (key == "manual" ? EmptyScheme : Preset(key, on, id)) with
                {
                    Forbidden = scheme.Forbidden,
                    Budget = Math.Min(2, scheme.Budget),
                    Ministries = PreserveCaps(key == "manual" ? EmptyScheme : Preset(key, on, id), scheme)
                };
                plan = plan with { Until = scheme.Duration > 0 ? LimitDate(on, scheme.Duration) : null };
                break;
            case "save" when key is "A" or "B" or "C" or "D":
                plan = plan with { Templates = plan.Templates.RemoveAll(t => t.Name == key).Add(scheme with { Name = key, Rules = [.. scheme.Rules.Select(CleanRule)] }) };
                break;
            case "undo" when !plan.History.IsEmpty:
                var previous = plan.History[^1];
                scheme = previous.Scheme;
                if (previous.Until <= on) throw BadInstruction();
                plan = plan with { History = plan.History.RemoveAt(plan.History.Length - 1), Until = previous.Until };
                scheme = scheme with { Rules = [.. scheme.Rules.Where(r => r.Until == null || r.Until > on).Select(CleanRule)] };
                break;
            case "ceiling" when command.Amount is >= 0 and <= 10 && Departments.Contains(key):
                var department = scheme.Ministries.Single(m => m.Area == key);
                scheme = scheme with { Ministries = scheme.Ministries.Replace(department, department with { Ceiling = command.Amount }) };
                break;
            case "guard" when command.Mode is "on" or "off":
                scheme = scheme with { Guard = command.Mode == "on" };
                break;
            case "hold" when command.Mode is "on" or "off":
                scheme = scheme with { PauseWorks = command.Mode == "on" };
                break;
            case "load" when plan.Templates.FirstOrDefault(t => t.Name == key) is { } template:
                scheme = template with
                {
                    Forbidden = [.. template.Forbidden.Union(scheme.Forbidden)],
                    Ministries = PreserveCaps(template, scheme),
                    Budget = Math.Min(template.Budget, scheme.Budget),
                    Rules = [.. template.Rules.Where(r => r.Until == null || r.Until > on)
                    .Select(CleanRule)]
                };
                plan = plan with { Until = scheme.Duration == 0 ? null : LimitDate(on, scheme.Duration) };
                break;
            case "ministry" when command.Area != null && Departments.Contains(command.Area) && command.Mode is "manual" or "ask" or "rules" or "auto":
                var area = scheme.Ministries.Single(m => m.Area == command.Area);
                scheme = scheme with { Ministries = scheme.Ministries.Replace(area, area with { Mode = command.Mode }) };
                if (command.Mode == "auto")
                {
                    var automatic = Preset("weekend", on, id).Rules;
                    foreach (var item in automatic)
                        if (StandingActions.Any(a => a.Key == item.Key && a.Area == command.Area) &&
                            !scheme.Rules.Any(r => r.Key == item.Key || r.Id == item.Id) && scheme.Rules.Length < 32)
                            scheme = scheme with { Rules = scheme.Rules.Add(item) };
                }
                break;
            case "limits" when command.Amount is >= 0 and <= 10 && command.Days is 138 or 184 or 276:
                scheme = scheme with { Budget = command.Amount, Responses = command.Days };
                break;
            case "forbid" or "permit" when StandingActions.Any(a => a.Key == key):
                scheme = scheme with
                {
                    Forbidden = command.Kind == "permit" ? scheme.Forbidden.Remove(key) :
                    scheme.Forbidden.Contains(key) ? scheme.Forbidden : scheme.Forbidden.Add(key)
                };
                break;
            case "add" when scheme.Rules.Length < 32 && StandingActions.FirstOrDefault(a => a.Key == key) is { } action &&
                command.Metric != null && Indicators.Contains(command.Metric) && command.Comparison is "lt" or "gt" or "eq" or "le" or "ge" &&
                command.Threshold is >= 0 and <= 100000000 && command.Priority is >= 1 and <= 10 &&
                command.Days is >= 0 and <= 3650 && command.Amount >= action.Min && command.Amount <= action.Max &&
                (key != "intelligence" || command.Amount is 10 or 25) &&
                (command.Partner == null || command.Partner != player.Id && _countryIndex.ContainsKey(command.Partner) && action.Area == "foreign") &&
                (command.Group == null || command.Group is "ally" or "neutral" or "rival" && action.Area == "foreign" && command.Partner == null) &&
                (command.Condition == null || command.Condition is
                {
                    Join: "and" or "or", Comparison: "lt" or "gt" or "eq" or "le" or "ge",
                    Threshold: >= 0 and <= 100000000
                } test && Indicators.Contains(test.Metric)) &&
                (command.After == null || scheme.Rules.Any(r => r.Id == command.After)) &&
                !scheme.Rules.Any(r => r.Id == order.Id):
                scheme = scheme with
                {
                    Rules = scheme.Rules.Add(new(order.Id, key, command.Metric, command.Comparison,
                    command.Threshold, command.Priority, command.Days == 0 ? null : LimitDate(on, command.Days), command.Amount, command.Partner,
                    Condition: command.Condition, After: command.After, Group: command.Group))
                };
                break;
            case "remove" when rule != null && !scheme.Rules.Any(r => r.After == rule.Id):
                scheme = scheme with { Rules = scheme.Rules.Remove(rule) };
                break;
            case "decline" when rule?.Asked != null:
                scheme = scheme with { Rules = scheme.Rules.Replace(rule, rule with { Asked = null, Declined = true }) };
                break;
            case "authorize" when rule?.Asked != null:
                var acted = ApplyInstruction(world, player, plan, rule, true);
                if (acted == world) throw BadInstruction();
                return (acted with { Revision = world.Revision + 1, Events = [] },
                    new(order.Id, player.Id, "standing", on, "filed", rule.Key, order.Mandate));
            case "settlement" when command.Amount is >= 0 and <= 25 && command.Mode is "none" or "observe" or "limit":
                var powers = PlayerAuthority.Powers(world, player, country, _scenario);
                if (country.Assembly?.Caretaker == true || !powers.Any(a => a.Id == "peace" && a.Obstacle == null))
                    throw BadInstruction();
                var orders = country.Directives?.Term == country.GovernmentTerm ? country.Directives : new DomesticOrders(country.GovernmentTerm);
                orders = orders with { Settlement = command.Mode == "none" ? null : new(command.Amount, command.Mode == "observe") };
                country = country with { Directives = orders == new DomesticOrders(country.GovernmentTerm) ? null : orders };
                world = world with { Countries = world.Countries.SetItem(id, country) };
                key = "settlement";
                break;
            case "deputy" when command.Item == null || command.Days is >= 1 and <= 730 &&
                player.Seats?.Any(s => s.Id == command.Item && s.Role != GovernmentMarket.Executive) == true:
                plan = plan with { Deputy = command.Item, DeputyUntil = command.Item == null ? null : LimitDate(on, command.Days) };
                break;
            case "bargaining":
                plan = plan with { Bargaining = ReadBargaining(world, player.Id, command) };
                key = "bargaining";
                break;
            case "language":
                return LanguageInstruction(world, player, country, plan, order);
            case "faith":
                return FaithInstruction(world, player, country, plan, order);
            case "rural":
                return RuralInstruction(world, player, country, plan, order);
            case "commerce":
                return CommerceInstruction(world, player, country, plan, order);
            case "mineral":
                return MineralInstruction(world, player, country, plan, order);
            case "production":
                return ProductionInstruction(world, player, country, plan, order);
            case "recreation":
                return RecreationInstruction(world, player, country, plan, order);
            case "initiative":
                return ProposeInitiative(world, player, country, plan, order);
            case "backchannel":
                return Backchannel(world, player, country, plan, order);
            case "conference" or "ballot":
                return ConferenceOrder(world, player, order, plan);
            case "remit":
                plan = plan with { Remit = ReadRemit(command, on, plan.Remit) };
                break;
            case "civic":
                return CivicOrder(world, player, order, plan, country);
            case "manifesto" or "bargain":
                return PoliticalOrder(world, player, order, plan);
            case "accord" or "answer" or "reliefPolicy":
                return NegotiateAccord(world, player, order, plan);
            case "council" or "measure":
                return CouncilOrder(world, player, order, plan);
            default:
                return CabinetSession(world, player, country, order, plan);
        }
        var prior = office.Continuity ?? InstructionsFor(world, player, country);
        var editing = command.Kind is "preset" or "load" or "ministry" or "limits" or "ceiling" or "guard" or "hold" or "forbid" or "permit" or "add" or "remove" or "undo";
        if (editing)
        {
            if (command.Kind != "undo")
                plan = plan with
                {
                    History = (plan.History.Length < 8 ? plan.History : plan.History.RemoveAt(0))
                    .Add(new(on, prior.Peace ?? prior.Scheme, prior.Until))
                };
        }
        else if (command.Kind == "save") scheme = plan.Scheme;
        if (scheme != plan.Scheme)
        {
            if (scheme.Name == "legacy" && command.Kind is "ministry" or "add" or "forbid")
                scheme = scheme with { Name = "custom" };
            // Personal response periods already running can only be extended.
            if (scheme.Responses > ResponseDays(office))
            {
                scheme = scheme with
                {
                    Rules = [.. scheme.Rules.Select(r => r.Asked is { } asked &&
                    r.ReplyBy < LimitDate(asked, scheme.Responses) ? r with { ReplyBy = LimitDate(asked, scheme.Responses) } : r)]
                };
                (world, plan) = ExtendCabinetReplies(world, player.Id, plan, scheme.Responses);
                office = office with
                {
                    Agenda = [.. office.Agenda.Select(m => m.Stage is "request" or "assent" or "clearance" or "signature" &&
                    m.Review < LimitDate(m.Filed, scheme.Responses) ? m with { Review = LimitDate(m.Filed, scheme.Responses) } : m)]
                };
            }
            if (command.Kind is "ministry" or "forbid")
                scheme = scheme with
                {
                    Rules = [.. scheme.Rules.Select(r =>
                    r.Asked != null && (scheme.Forbidden.Contains(r.Key) || scheme.Ministries.Any(m => m.Mode == "manual" &&
                        StandingActions.Any(a => a.Key == r.Key && a.Area == m.Area))) ?
                        r with { Asked = null, Subject = null } : r)]
                };
            // The temporary defence instruction is not part of a template or an
            // undo snapshot. A change to another ministry must not reset its origin.
            if (editing && prior.Peace != null)
            {
                plan = plan with { Peace = scheme };
                scheme = scheme with { Rules = scheme.Rules.Insert(0, prior.Scheme.Rules[0]) };
            }
            plan = plan with { Scheme = scheme };
        }
        plan = Logged(plan, new(on, key, command.Kind, result, Subject: command.Area));
        return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] },
            player with { Office = office with { Continuity = plan } }),
            new(order.Id, player.Id, order.Action, on, result, command.Kind, order.Mandate));
    }
}
