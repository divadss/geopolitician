namespace WorldSim.Core;

// Discretionary instructions lapse with the government that issued them.
// Staff still determine feasibility, preparation, assignments and delivery.
public sealed record DefenceOrders(int Term, int? ReservePercent = null, string? Service = null,
    string? Doctrine = null, string? Front = null, int? Alert = null, int? Recruitment = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? DoctrineOrderedOn { get; init; }
}

public sealed record DomesticOrders(int Term, string? Strategy = null, int? Entry = null,
    int? Exit = null, int? Residence = null, int? Rationing = null, int? Censorship = null,
    string? Emergency = null, int? Conversion = null, int? Messaging = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Prevention { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DisasterResponse { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PassageOrder[]? Channels { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? UnrestStrategy { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? UnrestOnce { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Curfew { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SettlementLimits? Settlement { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CabinetSafeguards? Safeguards { get; init; }
}

public sealed record CabinetSafeguards(DateOnly? Food = null, DateOnly? Power = null,
    DateOnly? Exchange = null, DateOnly? Evacuation = null, string? District = null);

// The ceiling is a percentage of the signatory's own pre-war output.
public sealed record SettlementLimits(int Reparations, bool Observers);
