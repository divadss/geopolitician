using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TradeCaseCalendar(SecurityDefinition definition)
{
    private readonly Dictionary<string, VotingBody> _bodies = (definition.VotingBodies ?? [])
        .Where(body => definition.TradeCases?.Any(item => item.BodyId == body.Id) == true)
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    private readonly Dictionary<string, EnergySanction> _restrictions = (definition.Sanctions ?? [])
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var records = state.TradeCases ?? [];
        foreach (var item in definition.TradeCases ?? [])
        {
            if (!item.HistoricalRequest || item.AvailableOn > date || records.Any(record => record.CaseId == item.Id)) continue;
            records = records.Add(new(item.Id, item.AvailableOn));
            events.Add(new(RequestId(item.Id), "trade-request", item.AvailableOn, item.Complainant, null,
                "Historical request for trade consultations", item.Title, null));
        }
        foreach (var item in (definition.TradeCases ?? []).Where(item => item.Panel is not null))
        {
            var progress = records.FirstOrDefault(record => record.CaseId == item.Id);
            if (progress?.PanelRequestedOn is null || progress.Panel?.ClosedOn is not null) continue;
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
            if (date.DayNumber - panel.ReportedOn.Value.DayNumber < policy.AdoptionDays) return progress;
            var due = restriction is not null && !expired
                ? DateOnly.FromDayNumber(Math.Min(date.DayNumber + policy.ImplementationDays!.Value, DateOnly.MaxValue.DayNumber))
                : (DateOnly?)null;
            var detail = due is { } deadline
                ? FormattableString.Invariant($"The respondent must change the measure by {deadline:yyyy-MM-dd}.")
                : expired ? "The measure expired before adoption." : "The report calls for no change.";
            return Publish(panel with { AdoptedOn = date, ImplementationDueOn = due, ClosedOn = due is null ? date : null },
                "trade_panel_adopted", "Trade panel report adopted", detail, PanelEventId(input.Id, "trade_panel_reported"));
        }

        if (expired)
            return Publish(panel with { ClosedOn = date }, "trade_panel_expired", "Trade case closed after the measure expired",
                input.Title, adoptedId);
        if (panel.ImplementationOrderedOn < date)
            return Publish(panel with { ImplementedOn = date, ClosedOn = date },
                "trade_panel_implemented", "Trade panel finding implemented", input.Title, adoptedId);
        if (date.DayNumber - panel.ImplementationDueOn!.Value.DayNumber == 1)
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
        var input = (definition.TradeCases ?? []).FirstOrDefault(item => item.Id == order.CaseId);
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
        var result = command.Kind switch
        {
            "trade-request" => new TradeCaseState(input.Id, world.Date),
            "trade-reply" => progress! with { RepliedOn = world.Date },
            "trade-talk" => progress! with { TalksOn = world.Date },
            "trade-agree" when order.CountryId == input.Complainant => progress! with { ComplainantAgreedOn = world.Date },
            "trade-agree" => progress! with { RespondentAgreedOn = world.Date },
            "trade-panel" => progress! with { PanelRequestedOn = world.Date },
            "trade-implement" => progress! with { Panel = progress.Panel! with { ImplementationOrderedOn = world.Date } },
            _ => throw new InvalidOperationException("Unknown trade consultation order.")
        };
        var title = command.Kind switch
        {
            "trade-request" => "Trade consultations requested",
            "trade-reply" => "Response to trade request recorded",
            "trade-talk" => "Trade consultations begin",
            "trade-agree" when result.SettledOn.HasValue => "Trade dispute settled by agreement",
            "trade-agree" => "Government confirms proposed trade settlement",
            "trade-implement" => "Respondent orders implementation of the panel finding",
            _ => "Trade dispute panel requested"
        };
        var isRequest = command.Kind == "trade-request";
        var cause = command.Kind == "trade-implement" ? PanelEventId(input.Id, "trade_panel_adopted") :
            isRequest ? null : RequestId(input.Id);
        var entry = new WorldEvent(isRequest ? RequestId(input.Id) : $"trade-order-{command.Id:N}", command.Kind, world.Date,
            order.CountryId, null, title, input.Title, cause);
        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with { TradeCases = stored is null ? records.Add(result) : records.Replace(stored, result) },
            Events = [entry]
        };
    }

    internal static string PanelEventId(string caseId, string type) => $"{type}-{caseId}";

    private static string RequestId(string caseId) => "trade-case-" + caseId;
}
