using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<LocalRule>))]
public enum LocalRule { Council, Rival, Foreign }

/// <summary>Local civil authority is distinct from recognition, title and military occupation.
/// Control and operating capacity are fractions in [0, 1].</summary>
public sealed record LocalGovernment(string Region, LocalRule Rule, string Authority, DateOnly Since,
    double Control, double Capacity, double Recognition);

// Endorsements by councils represent their constituencies. These are not
// votes cast by the inhabitants in a national referendum.
public sealed record CouncilAgreement(int Regions, int Approving, long Eligible, long Represented)
{
    [JsonIgnore]
    public bool Passed => Approving > Regions / 2 && Represented > Eligible / 2;
}

/// <summary>Services paid from local tax collections within the consolidated budget.
/// Monetary values use the reporting country's currency, including in transferred regions.</summary>
public sealed record LocalAppropriation(string Region, LocalRule Rule, string Authority,
    double TaxBase, double Services, double Retained)
{
    [JsonIgnore]
    public double Unfunded => Math.Max(0, Services - Retained);
}

public sealed record TerritorialAccounts(DateOnly Month, ImmutableArray<LocalAppropriation> Regions)
{
    [JsonIgnore]
    public double Revenue => Regions.Sum(r => r.Retained);
    [JsonIgnore]
    public double Services => Regions.Sum(r => r.Retained);
}
