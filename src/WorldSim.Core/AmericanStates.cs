using System.Text.Json;

namespace WorldSim.Core;

public sealed record AmericanState(double Jobless, double Participation, int LaborForce, int PerCapita, int Earnings, int Rent, int Price,
    double Industry, double Tech, double Lodging, string Sector, double Concentration)
{
    public RegionalProfile Profile { get; } = new("USA", null, Jobless, Participation, Industry,
        null, null, null, null, null, Sector == "Tourism", false);

    private static readonly Dictionary<string, AmericanState> States = Load();

    public static AmericanState? For(string region) => States.GetValueOrDefault(region);

    private static Dictionary<string, AmericanState> Load()
    {
        using var stream = typeof(AmericanState).Assembly.GetManifestResourceStream("usa-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, AmericanState>>(stream, JsonSerializerOptions.Web)!;
    }
}

public sealed record SenateSeat(string State, int Class, string Party, int PollYear);
public sealed record FederalCongress(int CensusYear, IReadOnlyDictionary<string, int> Districts,
    IReadOnlyList<SenateSeat> Senators)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? SeparateElectors { get; init; }

    public int SenateTerm { get; init; } = 6;
    public string Appropriations { get; init; } = "Funded";
    public int BudgetRounds { get; init; }
    public int? HouseBudgetVotes { get; init; }
    public int? SenateBudgetVotes { get; init; }
    public IReadOnlyList<PrimaryCandidate>? Primaries { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? PrimaryMonth { get; init; }
}

public sealed record PrimaryCandidate(int Year, string Party, string Name, string Office, string? Home,
    int Delegates, int States, int Campaigns);
public sealed record StateElectors(string State, IReadOnlyDictionary<string, int> Electors,
    IReadOnlyDictionary<string, long> Votes);
public sealed record PresidentialResult(DateOnly Poll, IReadOnlyList<StateElectors> States,
    IReadOnlyDictionary<string, string> Candidates, string Winner, bool HouseDecision)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DelegationCount? Division { get; init; }
}

public sealed record DelegationCount(int Round, int States, int Present, IReadOnlyDictionary<string, string> Delegations,
    IReadOnlyDictionary<string, int> Votes)
{
    public bool Quorum => States > 0 && Present * 3 >= States * 2;
    public int Required => States / 2 + 1;
}
