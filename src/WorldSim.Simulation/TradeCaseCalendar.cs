using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TradeCaseCalendar(SecurityDefinition definition)
{
    private readonly Dictionary<string, VotingBody> _bodies = (definition.VotingBodies ?? [])
        .Where(body => definition.TradeCases?.Any(item => item.BodyId == body.Id) == true)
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
            _ => throw new InvalidOperationException("Unknown trade consultation order.")
        };
        var title = command.Kind switch
        {
            "trade-request" => "Trade consultations requested",
            "trade-reply" => "Response to trade request recorded",
            "trade-talk" => "Trade consultations begin",
            "trade-agree" when result.SettledOn.HasValue => "Trade dispute settled by agreement",
            "trade-agree" => "Government confirms proposed trade settlement",
            _ => "Trade dispute panel requested"
        };
        var isRequest = command.Kind == "trade-request";
        var entry = new WorldEvent(isRequest ? RequestId(input.Id) : $"trade-order-{command.Id:N}", command.Kind, world.Date,
            order.CountryId, null, title, input.Title, isRequest ? null : RequestId(input.Id));
        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with { TradeCases = stored is null ? records.Add(result) : records.Replace(stored, result) },
            Events = [entry]
        };
    }

    private static string RequestId(string caseId) => "trade-case-" + caseId;
}
