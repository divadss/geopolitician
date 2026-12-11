using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TradeCaseDefinition(string Id, string Title, string BodyId, string Complainant, string Respondent,
    DateOnly AvailableOn, bool HistoricalRequest = false, string? Source = null, TradePanelDefinition? Panel = null);

public sealed record TradePanelDefinition(int EstablishmentDays, int ReportDays, int AdoptionDays, string Finding,
    string? RestrictionId = null, int? ImplementationDays = null, double? ReplacementPremium = null,
    TradeAppealDefinition? Appeal = null, TradeComplianceDefinition? Compliance = null)
{
    public bool RequiresChange => RestrictionId is not null;
}

public sealed record TradeAppealDefinition(int ReportDays, int AdoptionDays, string Finding, bool OverturnsRemedy = false);

public sealed record TradeComplianceDefinition(int ReviewDays, int FilingDays);

public sealed record TradeAppealState(DateOnly FiledOn, string FiledBy, string OrderEventId,
    DateOnly? ReportedOn = null, string? Finding = null);

public sealed record TradeComplianceReview(DateOnly FiledOn, string OrderEventId,
    DateOnly? ReportedOn = null, bool? Compliant = null);

public sealed record TradePanelState(DateOnly EstablishedOn, DateOnly? ReportedOn = null, string? Finding = null,
    DateOnly? AdoptedOn = null, DateOnly? ImplementationDueOn = null, DateOnly? ImplementationOrderedOn = null,
    DateOnly? ImplementedOn = null, DateOnly? ClosedOn = null, TradeAppealState? Appeal = null,
    ImmutableArray<TradeComplianceReview>? Reviews = null);

public sealed record TradeImpact(string CaseId, DateOnly Month, double Capacity, double Delivered,
    double CapacityWithoutRestriction, double DeliveredWithoutRestriction, double LostExportReceiptsUsd,
    double ExtraReplacementCostUsd);

public sealed record TradeMilestone(DateOnly On, string Title, string Source, string? Detail = null);

public sealed record HistoricalTradeCase(string Id, string Title, string Complainant, string Respondent,
    DateOnly RequestedOn, ImmutableArray<string> CountryIds, ImmutableArray<TradeMilestone> Milestones)
{
    public bool IsVisible(string countryId, DateOnly date) => RequestedOn <= date && CountryIds.Contains(countryId);

    public IEnumerable<TradeMilestone> Through(DateOnly date) =>
        Milestones.Where(item => item.On <= date).OrderBy(item => item.On);
}

public sealed record TradeOrder(string CountryId, string CaseId, long ExpectedRevision, string? RespondentId = null);

public static class ModeledTradeCase
{
    public const string Forum = "WTO";

    public static string Id(string complainant, string respondent) => $"modeled-wto-{complainant}-{respondent}";

    public static TradeCaseDefinition Open(string complainant, string respondent, DateOnly date) =>
        new(Id(complainant, respondent), "Modeled trade consultations", Forum, complainant, respondent, date,
            Panel: new(30, 180, 60, "The panel could not establish grounds for a remedy in this modeled dispute.",
                Appeal: new(90, 30, "The review confirms the finding.")));
}

public sealed record TradeCaseState(string CaseId, DateOnly RequestedOn, DateOnly? RepliedOn = null,
    DateOnly? TalksOn = null, DateOnly? ComplainantAgreedOn = null, DateOnly? RespondentAgreedOn = null,
    DateOnly? PanelRequestedOn = null, TradePanelState? Panel = null)
{
    public DateOnly? SettledOn => ComplainantAgreedOn is { } complainant && RespondentAgreedOn is { } respondent
        ? (complainant >= respondent ? complainant : respondent) : null;

    public static TradeCaseState? On(TradeCaseDefinition definition, SecurityState security, DateOnly date) =>
        (security.TradeCases ?? []).FirstOrDefault(item => item.CaseId == definition.Id)
        ?? (definition.HistoricalRequest && definition.AvailableOn <= date ? new(definition.Id, definition.AvailableOn) : null);

    public DateOnly PanelEligibleOn
    {
        get
        {
            var days = RepliedOn is null || RepliedOn.Value.DayNumber - RequestedOn.DayNumber > 10 ? 11
                : TalksOn is null || TalksOn.Value.DayNumber - RequestedOn.DayNumber > 30 ? 31 : 60;
            return DateOnly.FromDayNumber(Math.Min(RequestedOn.DayNumber + days, DateOnly.MaxValue.DayNumber));
        }
    }

    public static bool Allows(string kind, TradeCaseDefinition definition, TradeCaseState? progress, string country, DateOnly date)
    {
        if (definition.AvailableOn > date || (country != definition.Complainant && country != definition.Respondent) ||
            progress is { SettledOn: not null })
            return false;
        var complainant = country == definition.Complainant;
        var panel = progress?.Panel;
        if (kind == "trade-appeal")
            return definition.Panel?.Appeal is not null && panel is { ReportedOn: not null, Appeal: null, AdoptedOn: null };
        if (kind == "trade-implement")
            return !complainant && panel is { ImplementationDueOn: not null, ImplementationOrderedOn: null, ClosedOn: null };
        if (kind == "trade-review")
        {
            if (!complainant || definition.Panel?.Compliance is null ||
                panel is not { ImplementationDueOn: { } due, ClosedOn: null }) return false;
            var latest = (panel.Reviews ?? []).LastOrDefault();
            return (latest is null && (due < date || panel.ImplementedOn is not null)) ||
                (latest is { Compliant: false } && panel.ImplementedOn is not null);
        }
        if (progress?.PanelRequestedOn is not null) return false;
        return kind switch
        {
            "trade-request" => complainant && progress is null,
            "trade-reply" => !complainant && progress is { RepliedOn: null },
            "trade-talk" => progress is { RepliedOn: not null, TalksOn: null },
            "trade-agree" => progress is { TalksOn: not null } &&
                (complainant ? progress.ComplainantAgreedOn : progress.RespondentAgreedOn) is null,
            "trade-panel" => complainant && progress is not null && date >= progress.PanelEligibleOn,
            _ => false
        };
    }

    public static bool HaveStanding(VotingBody body, SecurityState security, TradeCaseDefinition definition,
        DateOnly date, IEnumerable<CountryState> countries)
    {
        var eligible = body.EligibleSeats(date, security.Memberships ?? []).Select(seat => seat.CountryId).ToHashSet(StringComparer.Ordinal);
        return eligible.Contains(definition.Complainant) && eligible.Contains(definition.Respondent) &&
            countries.Count(item => (item.Id == definition.Complainant || item.Id == definition.Respondent) &&
                item.Institutions?.HasState != false) == 2;
    }
}
