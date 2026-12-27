using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<LeadershipBasis>))]
public enum LeadershipBasis { Collective, Personal, Family }

[JsonConverter(typeof(JsonStringEnumConverter<LeadershipMotion>))]
public enum LeadershipMotion { Reform, Continuity, Removal, Successor, StateOffice, Family, Purge }

// The cabinet's political committee and the titular state office can have
// different election schedules and holders, even with one governing party.
public sealed record LeadershipRules(int Seats = 11, int CongressYears = 5, int StateYears = 5,
    int StateLimit = 0, int Retirement = 74, int? OpeningAge = null, DateOnly? LastCongress = null,
    DateOnly? StateSince = null, int StateTerms = 1, bool Separate = false, DateOnly? LeadershipSince = null,
    LeadershipBasis Basis = LeadershipBasis.Collective, double? PlanTarget = null, bool Lifetime = false)
{
    // Some constitutions vest the state office in the party leader without a
    // separate appointment. The legislature can have a shorter electoral term.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExOfficio { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CouncilMonths { get; init; }

    internal void Validate(string id)
    {
        if (Seats is < 3 or > 99 || CongressYears is < 1 or > 12 || StateYears is < 1 or > 12 ||
            ExOfficio && (Separate || Lifetime || StateLimit != 0 || StateSince != null || StateTerms != 1) ||
            CouncilMonths != 0 && CouncilMonths is < 6 or > 120 ||
            StateLimit is < 0 or > 10 || Lifetime && StateLimit != 0 || Retirement is < 50 or > 100 || OpeningAge is < 18 or > 110 ||
            StateTerms is < 1 or > 50 || StateLimit > 0 && StateTerms > StateLimit ||
            PlanTarget is <= 0 or > .25 || !Enum.IsDefined(Basis))
            throw new InvalidDataException($"Invalid leadership rules for {id}.");
    }
}

public sealed record CommitteeDivision(DateOnly Date, LeadershipMotion Motion, int Votes, int Seats)
{
    [JsonIgnore]
    public bool Passed => Votes * 2 > Seats;
}

public sealed record ExecutiveCouncil(LeadershipBasis Basis, string Party,
    DateOnly LeadershipSince, DateOnly Congress, DateOnly NextCongress, DateOnly StateSince,
    DateOnly StateElection, int StateTerms, bool JointOffice, int Seats, int ReformSeats,
    double AverageAge, double Concentration, double FamilySupport, double Surveillance,
    int Generations = 0, int Turnover = 0, int Vacancy = 0, int Purges = 0,
    DateOnly? LastPurge = null, DateOnly? LastChallenge = null, CommitteeDivision? Decision = null)
{
    [JsonIgnore]
    public int ConservativeSeats => Seats - ReformSeats;

    [JsonIgnore]
    public double Agenda => 2d * ReformSeats / Seats - 1;
}
