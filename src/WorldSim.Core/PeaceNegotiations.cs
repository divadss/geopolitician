using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<TerritorialTerm>))]
public enum TerritorialTerm { ReturnControl, Cede, CivilAdministration }

public sealed record PeaceOrder(string CountryId, string RegionId, long ExpectedRevision,
    TerritorialTerm? Term = null, Guid? OfferId = null);

public sealed record TerritorialOffer(Guid Id, string BattleId, string RegionId, string Proposer, string Recipient,
    TerritorialTerm Term, DateOnly ProposedOn, DateOnly? RespondedOn = null, bool? Accepted = null, DateOnly? SettledOn = null, string? ResponseEventId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? EffectiveOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TerritorialTerm? Outcome { get; init; }
    public bool CanRespond => RespondedOn is null && SettledOn is null;
    public string EventId => $"peace-offer-{Id:N}";
}
