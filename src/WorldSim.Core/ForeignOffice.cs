using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record Society
{
    // One authoritative copy at the requesting government. Talks remains the
    // latest public summary, including for worlds saved before the office existed.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForeignOffice? Office { get; init; }
}

public sealed record ForeignOffice(ImmutableArray<Negotiation> Agenda, string Cabinet, string Regime,
    DateOnly? ReviewedOn, double Reliability, int Honoured, int Reneged, double PublicChange)
{
    // Both the general record and the recipient's own experience matter.
    // A treaty with no initial backing cannot gain any through reputation.
    public static double Guarantee(double initial, double reliability, double trust) =>
        Math.Clamp(initial * Math.Clamp(1 + .009 * (reliability - 50) +
            .006 * (trust - 50), .25, 1.12), 0, 1);
}

public sealed partial record Negotiation
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AgreementTerms? Terms { get; init; }

    // Internal to the initiating government, separate from the proposed
    // terms. A later report cannot rewrite the basis for the opening offer.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfferReview? Review { get; init; }

    [JsonIgnore] public bool Confidential => Terms is { Private: true, DisclosedOn: null };
    [JsonIgnore] public bool Active => Stage is "Proposal" or "Counteroffer" or "In force";
}

public sealed record OfferReview(DateOnly? ObservedOn, int? Confidence, int? Stability, bool Conflicting,
    double Trust, double Reliability, string Reason);

// A floor is a monthly quantity in one specific carrier (TWh), food units,
// industrial invoices / development funding (USD millions), or an exchange month.
// The offer is a fraction of the reference quantity. Only closed months accrue.
public sealed record AgreementTerms(double Reference, int? Carrier, int Duration, string Safeguard,
    string ProposedBy, bool Private, DateOnly? SignedOn = null, DateOnly? DisclosedOn = null,
    DateOnly? ReviewedOn = null, int Months = 0, double Due = 0, double Received = 0,
    double LastDelivery = 0, int Delay = 0, int Excused = 0, string? Outcome = null,
    DateOnly? SettledOn = null, DateOnly? AmendedOn = null, double? OriginalMinimum = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AgreementOffer? PreviousOffer { get; init; }
}

public sealed record AgreementOffer(DateOnly On, string ProposedBy, double Minimum, int Duration, string Safeguard);

public sealed partial record DiplomaticMemory
{
    // Trust is a snapshot for existing consumers. Never decay the snapshot
    // again when restoring a save. The dated contributions are authoritative.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Baseline { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DiplomaticExperience>? Experiences { get; init; }
}

public sealed record DiplomaticExperience(string Kind, string Topic, DateOnly On, double Points,
    int HalfLife, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EventId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Confidential = false)
{
    public double Effect(DateOnly date)
    {
        if (date < On) return 0;
        var months = (date.Year - On.Year) * 12 + date.Month - On.Month;
        return Points * Math.Pow(.5, months / (double)Math.Max(1, HalfLife));
    }
}
