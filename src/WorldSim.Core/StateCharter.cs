namespace WorldSim.Core;

// Instructions describe the legal settlement, not guaranteed external
// outcomes. Joining a monetary union or an alliance still requires consent.
public sealed record StateCharter(
    string Structure = "unitary", int Chambers = 1, int Years = 4, int Terms = 0,
    string Assent = "formal", string Succession = "equal", string Autonomy = "municipal",
    string Ballots = "consultative", string Economy = "mixed", string Money = "retain",
    string Languages = "retain", string Religion = "secular", string? Capital = null,
    string Alignment = "open", string Service = "voluntary",
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Denomination = null);

public sealed record StateFlag(string Pattern, string First, string Second, string Third)
{
    public string Symbol => $"civic-1-{Pattern}-{First}-{Second}-{Third}";
}

public sealed record StateDraft(string Parent, string Region, string Route, string Form, string Name, StateFlag Flag,
    StateCharter? Charter = null, Delegation? Policy = null);

public sealed record FoundingOrder(Guid Id, Guid Branch, StateDraft Draft, int Credits, int Version,
    DateOnly Effective, string Settlement, bool FlexibleDate = false);

public sealed record FoundingReceipt(string World, FoundingOrder Order, string StateId, DateOnly Confirmed,
    string Status, string? Reason = null)
{
    // Keep Order exactly as submitted for retries and receipts written by
    // earlier clients. Effective is the date binding on the live world.
    public DateOnly Effective { get; init; } = Order.Effective;
}
