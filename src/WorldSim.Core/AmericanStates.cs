using System.Text.Json;

namespace WorldSim.Core;

public sealed record AmericanState(int Seats, IReadOnlyDictionary<int, string> Senate, double Democratic,
    double Jobless, double Participation, int LaborForce, int PerCapita, int Earnings, int Rent, int Price,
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
    public string Appropriations { get; init; } = "Funded";
    public int BudgetRounds { get; init; }
    public int? HouseBudgetVotes { get; init; }
    public int? SenateBudgetVotes { get; init; }
    public IReadOnlyList<PrimaryCandidate>? Primaries { get; init; }
}

public sealed record PrimaryCandidate(int Year, string Party, string Name, string Office, string? Home,
    int Delegates, int States, int Campaigns);
public sealed record StateElectors(string State, IReadOnlyDictionary<string, int> Electors,
    IReadOnlyDictionary<string, long> Votes);
public sealed record PresidentialResult(DateOnly Poll, IReadOnlyList<StateElectors> States,
    IReadOnlyDictionary<string, string> Candidates, string Winner, bool HouseDecision);
