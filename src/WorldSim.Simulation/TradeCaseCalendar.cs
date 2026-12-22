using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TradeCaseCalendar(SecurityDefinition definition, bool allowModeledCases = false)
{
    private readonly Dictionary<string, VotingBody> _bodies = (definition.VotingBodies ?? [])
        .Where(body => definition.TradeCases?.Any(item => item.BodyId == body.Id) == true ||
            allowModeledCases && body.Id == ModeledTradeCase.Forum)
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    private readonly Dictionary<string, EnergySanction> _restrictions = (definition.Sanctions ?? [])
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events, IEnumerable<CountryState>? countries = null)
    {
        var records = state.TradeCases ?? [];
        foreach (var item in definition.TradeCases ?? [])
        {
            if (item.AvailableOn > date || records.Any(record => record.CaseId == item.Id)) continue;
            if (item.Id.StartsWith("review-", StringComparison.Ordinal))
            {
                var sanction = state.Sanctions?.FirstOrDefault(s => s.Id == item.Panel?.RestrictionId);
                var injury = state.TradeImpacts?.FirstOrDefault(i => i.CaseId == item.Id);
                // Consult informally until a settled month documents harm above the filing cost.
                if (sanction?.EndedOn != null || sanction?.ImplementedOn == null || injury == null ||
                    injury.Month < sanction.ImplementedOn.Value.AddDays(1 - sanction.ImplementedOn.Value.Day) ||
                    injury.ExtraReplacementCostUsd <= Math.Max(.001, .01 * injury.LostExportReceiptsUsd) ||
                    !_bodies.TryGetValue(item.BodyId, out var forum) ||
                    !TradeCaseState.HaveStanding(forum, state, item, date, countries ?? [])) continue;
                records = records.Add(new(item.Id, date));
                events.Add(new(RequestId(item.Id), "trade-request", date, item.Complainant, null,
                    "Trade consultations requested", item.Title, null, PartnerCountryId: item.Respondent));
                continue;
            }
            if (!item.HistoricalRequest) continue;
            records = records.Add(new(item.Id, item.AvailableOn));
            events.Add(new(RequestId(item.Id), "trade-request", item.AvailableOn, item.Complainant, null,
                "Historical request for trade consultations", item.Title, null));
        }
        foreach (var item in (definition.TradeCases ?? []).Concat(state.ModeledTradeCases ?? []).Where(item => item.Panel is not null))
        {
            var progress = records.FirstOrDefault(record => record.CaseId == item.Id);
            if (progress == null || progress.Panel?.ClosedOn != null) continue;
            if (item.Id.StartsWith("review-", StringComparison.Ordinal) && progress.SettledOn == null)
            {
                var response = TradePolicy.Respond(item, progress, date, events);
                if (response != progress) records = records.Replace(progress, response);
                progress = response;
            }
            if (progress.PanelRequestedOn == null) continue;
            var revised = AdvancePanel(item, progress, state, date, events);
            if (revised != progress) records = records.Replace(progress, revised);
        }
        foreach (var body in _bodies.Values.Where(item => item.UseHistoricalMembership))
        {
            foreach (var seat in body.Seats.Where(item => item.From == date))
            {
                const string type = "organization_admission";
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{body.Id}-{seat.CountryId}"),
                    type, date, seat.CountryId, null, $"Admitted to {body.Name}", "Member participation is now available.", null));
            }
        }
        return state with { TradeCases = records };
    }

    private TradeCaseState AdvancePanel(TradeCaseDefinition input, TradeCaseState progress, SecurityState security,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var policy = input.Panel!;
        var panel = progress.Panel;
        if (panel is null)
        {
            if (date.DayNumber - progress.PanelRequestedOn!.Value.DayNumber < policy.EstablishmentDays) return progress;
            return Publish(new(date), "trade_panel_established", "Trade panel established", input.Title, RequestId(input.Id));
        }
        if (panel.ReportedOn is null)
        {
            if (date.DayNumber - panel.EstablishedOn.DayNumber < policy.ReportDays) return progress;
            return Publish(panel with { ReportedOn = date, Finding = policy.Finding },
                "trade_panel_reported", "Trade panel report circulated", policy.Finding, PanelEventId(input.Id, "trade_panel_established"));
        }

        var adoptedId = PanelEventId(input.Id, "trade_panel_adopted");
        var restriction = policy.RestrictionId is { } id ? _restrictions[id] : null;
        var expired = restriction is not null && (restriction.EndsOn <= date ||
            security.Sanctions?.Any(item => item.Id == restriction.Id && item.EndedOn <= date) == true);
        if (panel.AdoptedOn is null)
        {
            var reportDate = panel.ReportedOn.Value;
            var adoptionDays = policy.AdoptionDays;
            var reportType = "trade_panel_reported";
            var requiresChange = policy.RequiresChange;
            if (panel.Appeal is { } appeal && policy.Appeal is { } appellate)
            {
                if (appeal.ReportedOn is null)
                {
                    if (date.DayNumber - appeal.FiledOn.DayNumber < appellate.ReportDays) return progress;
                    return Publish(panel with { Appeal = appeal with { ReportedOn = date, Finding = appellate.Finding } },
                        "trade_appeal_reported", "Appeal report circulated", appellate.Finding, appeal.OrderEventId);
                }

                reportDate = appeal.ReportedOn.Value;
                adoptionDays = appellate.AdoptionDays;
                reportType = "trade_appeal_reported";
                requiresChange &= !appellate.OverturnsRemedy;
            }

            if (date.DayNumber - reportDate.DayNumber < adoptionDays) return progress;
            var due = requiresChange && !expired
                ? DateOnly.FromDayNumber(Math.Min(date.DayNumber + policy.ImplementationDays!.Value, DateOnly.MaxValue.DayNumber))
                : (DateOnly?)null;
            var detail = due is { } deadline
                ? FormattableString.Invariant($"The respondent must change the measure by {deadline:yyyy-MM-dd}.")
                : requiresChange && expired ? "The measure expired before adoption." : "The adopted finding calls for no change.";
            return Publish(panel with { AdoptedOn = date, ImplementationDueOn = due, ClosedOn = due is null ? date : null },
                "trade_panel_adopted", panel.Appeal is null ? "Trade panel report adopted" : "Appeal report adopted",
                detail, PanelEventId(input.Id, reportType));
        }

        if (panel.ImplementedOn is null && !expired && panel.ImplementationOrderedOn < date)
        {
            panel = panel with { ImplementedOn = date, ClosedOn = policy.Compliance is null ? date : null };
            progress = Publish(panel, "trade_panel_implemented", "Trade panel finding implemented", input.Title, adoptedId);
            if (panel.ClosedOn is not null) return progress;
        }

        var reviews = panel.Reviews ?? [];
        if (reviews.LastOrDefault() is { ReportedOn: null } review && policy.Compliance is { } compliance)
        {
            if (date.DayNumber - review.FiledOn.DayNumber >= compliance.ReviewDays)
            {
                var compliant = panel.ImplementedOn is not null || expired;
                var finding = compliant ? "The contested measure is no longer in force." : "The contested measure remains in force.";
                var next = panel with
                {
                    Reviews = reviews.Replace(review, review with { ReportedOn = date, Compliant = compliant }),
                    ClosedOn = compliant ? date : null
                };
                events.Add(new($"{review.OrderEventId}-report", "trade_compliance_reported", date,
                    input.Complainant, null, "Compliance report circulated", finding, review.OrderEventId));
                return progress with { Panel = next };
            }
        }
        else if (panel.ImplementedOn is { } implemented)
        {
            if (policy.Compliance is { } reviewPolicy && date.DayNumber - implemented.DayNumber >= reviewPolicy.FilingDays)
                return Publish(panel with { ClosedOn = date }, "trade_panel_closed", "Implementation review window closed",
                    input.Title, PanelEventId(input.Id, "trade_panel_implemented"));
        }
        else if (expired)
            return Publish(panel with { ClosedOn = date }, "trade_panel_expired", "Trade case closed after the measure expired",
                input.Title, adoptedId);

        if (panel.ImplementedOn is null && !expired && date.DayNumber - panel.ImplementationDueOn!.Value.DayNumber == 1)
            events.Add(new(PanelEventId(input.Id, "trade_panel_overdue"), "trade_panel_overdue", date,
                input.Respondent, null, "Trade panel implementation overdue", input.Title, adoptedId));
        return progress;

        TradeCaseState Publish(TradePanelState next, string type, string title, string detail, string cause)
        {
            events.Add(new(PanelEventId(input.Id, type), type, date, input.Respondent, null, title, detail, cause));
            return progress with { Panel = next };
        }
    }

    public WorldState Order(WorldState world, WorldCommand command)
    {
        if (world.Security is not { } security || command.Trade is not { } order)
            throw new InvalidOperationException("Trade consultations are unavailable.");
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world has changed. Review the current trade case.");
        var modeled = security.ModeledTradeCases ?? [];
        var input = (definition.TradeCases ?? []).Concat(modeled).FirstOrDefault(item => item.Id == order.CaseId);
        var openingModeledCase = input is null && allowModeledCases && command.Kind == "trade-request" &&
            order.RespondentId is { } respondent && respondent != order.CountryId &&
            world.Countries.Any(item => item.Id == respondent) && _bodies.ContainsKey(ModeledTradeCase.Forum) &&
            ModeledTradeCase.Id(order.CountryId, respondent) == order.CaseId;
        if (openingModeledCase) input = ModeledTradeCase.Open(order.CountryId, order.RespondentId!, world.Date);
        if (input is null || input.AvailableOn > world.Date ||
            (order.CountryId != input.Complainant && order.CountryId != input.Respondent))
            throw new InvalidOperationException("Choose a trade case involving this government.");
        if (!TradeCaseState.HaveStanding(_bodies[input.BodyId], security, input, world.Date, world.Countries))
            throw new InvalidOperationException("Both governments need current membership in the trade forum.");
        var records = security.TradeCases ?? [];
        var stored = records.FirstOrDefault(item => item.CaseId == order.CaseId);
        var progress = TradeCaseState.On(input, security, world.Date);
        if (!TradeCaseState.Allows(command.Kind, input, progress, order.CountryId, world.Date))
            throw new InvalidOperationException("That step is not available for this government at the current stage.");
        var orderEventId = $"trade-order-{command.Id:N}";
        var result = command.Kind switch
        {
            "trade-request" => new TradeCaseState(input.Id, world.Date),
            "trade-reply" => progress! with { RepliedOn = world.Date },
            "trade-talk" => progress! with { TalksOn = world.Date },
            "trade-agree" when order.CountryId == input.Complainant => progress! with { ComplainantAgreedOn = world.Date },
            "trade-agree" => progress! with { RespondentAgreedOn = world.Date },
            "trade-panel" => progress! with { PanelRequestedOn = world.Date },
            "trade-appeal" => progress! with { Panel = progress.Panel! with { Appeal = new(world.Date, order.CountryId, orderEventId) } },
            "trade-implement" => progress! with { Panel = progress.Panel! with { ImplementationOrderedOn = world.Date } },
            "trade-review" => progress! with
            {
                Panel = progress.Panel! with
                { Reviews = (progress.Panel.Reviews ?? []).Add(new(world.Date, orderEventId)) }
            },
            _ => throw new InvalidOperationException("Unknown trade consultation order.")
        };
        var title = command.Kind switch
        {
            "trade-request" => "Trade consultations requested",
            "trade-reply" => "Response to trade request recorded",
            "trade-talk" => "Trade consultations begin",
            "trade-agree" when result.SettledOn.HasValue => "Trade dispute settled by agreement",
            "trade-agree" => "Government confirms proposed trade settlement",
            "trade-appeal" => "Appeal filed against the trade panel report",
            "trade-implement" => "Respondent orders implementation of the trade finding",
            "trade-review" => "Complainant requests a compliance review",
            _ => "Trade dispute panel requested"
        };
        var isRequest = command.Kind == "trade-request";
        var cause = command.Kind switch
        {
            "trade-appeal" => PanelEventId(input.Id, "trade_panel_reported"),
            "trade-implement" or "trade-review" => PanelEventId(input.Id, "trade_panel_adopted"),
            "trade-request" => null,
            _ => RequestId(input.Id)
        };
        var entry = new WorldEvent(isRequest ? RequestId(input.Id) : orderEventId, command.Kind, world.Date,
            order.CountryId, null, title, input.Title, cause);
        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with
            {
                TradeCases = stored is null ? records.Add(result) : records.Replace(stored, result),
                ModeledTradeCases = openingModeledCase ? modeled.Add(input) : security.ModeledTradeCases
            },
            Events = [entry]
        };
    }

    internal static string PanelEventId(string caseId, string type) => $"{type}-{caseId}";

    private static string RequestId(string caseId) => "trade-case-" + caseId;
}
