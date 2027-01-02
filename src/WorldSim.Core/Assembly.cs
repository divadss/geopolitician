namespace WorldSim.Core;

public sealed record AssemblyDefinition(IReadOnlyDictionary<string, AssemblyParty> Parties, AssemblyBaseline Opening,
    IReadOnlyDictionary<int, AssemblyBaseline> Results, string? Chamber = null, DateOnly? ConvenesOn = null,
    string? ConveningSource = null, IReadOnlyList<EarlyElectionMotion>? EarlyElectionMotions = null,
    IReadOnlyList<NoConfidenceMotion>? NoConfidenceMotions = null, IReadOnlyList<PollReview>? PollReviews = null,
    IReadOnlyList<ChamberTransition>? ChamberTransitions = null, ConstituencyRule? Constituencies = null,
    IReadOnlyList<ConfidenceWithdrawal>? ConfidenceWithdrawals = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ParliamentaryGroups? Caucuses { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DistrictPlan? Map { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StatutoryMajority { get; init; }

    // A conference of delegates may meet under a transitional charter even
    // while elections are suspended. It cannot confer a governing mandate.
    public bool CanConstitute(CountryState state) =>
        state.Assembly == null && ConvenesOn != null && Opening.Cabinet == null &&
        state.Institutions?.Government is
        {
            Authority: RegimeState.Collapse or RegimeState.Interim,
            Charter.Executive: ExecutiveModel.Transitional, LastConvention: null,
            RivalControl: < 65, PartyTerms: 0
        };
}

public sealed record AssemblyParty(string Name, int? Family = null, bool Unaffiliated = false,
    PartyPlatformPeriod? Platform = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Wings { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Appointed { get; init; }
}

public sealed record AssemblyBaseline(DateOnly Date, int Size, IReadOnlyDictionary<string, int> Seats,
    IReadOnlyList<string>? Cabinet = null, DateOnly? Appointed = null, bool Estimated = false, string? Source = null,
    ConfidenceAgreement? Confidence = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ExecutiveCaucus? ExecutiveCaucus { get; init; }
}

// The executive's group in the opening chamber. A presidential ticket
// may have a different id from its joint legislative list. This does not
// imply a coalition, a majority, or confidence from other members.
public sealed record ExecutiveCaucus(string List, string? Ticket = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Allies { get; init; }

    internal static string? Current(CountryState c, RegimeState? g)
    {
        if (c.Assembly is not
            {
                OpeningExecutive: { } group, Caretaker: false, Constituent: false,
                Provisional: false, Cabinet: null
            } chamber || c.GovernmentTerm != 1 ||
            g is { NewConstitution: true } or { Suspended: true } or { GoverningParty: not null } or
            { Presidency: not null } or { Indirect: not null } ||
            c.ExecutiveCycle?.Officeholder.Acting == true ||
            c.ExecutiveCycle?.Officeholder.PartyId != group.Ticket ||
            chamber.Seats.GetValueOrDefault(group.List) <= 0) return null;
        return group.List;
    }

    public void Validate(CountryDefinition country, AssemblyDefinition assembly)
    {
        bool Seated(string id) => !string.IsNullOrWhiteSpace(id) && assembly.Opening.Seats.GetValueOrDefault(id) > 0 &&
            assembly.Parties.GetValueOrDefault(id) is { Unaffiliated: false } &&
            (assembly.Caucuses == null || assembly.Caucuses.Seats.GetValueOrDefault(id) > 0);
        if (assembly.ConvenesOn != null || assembly.Opening.Cabinet != null || assembly.Caucuses?.Cabinet != null ||
            !Seated(List) || Allies != null && (Allies.Count == 0 || Allies.Contains(List) ||
                Allies.Distinct(StringComparer.Ordinal).Count() != Allies.Count || !Allies.All(Seated)) ||
            Ticket != (country.ExecutiveElectionLaw?.OpeningOfficeholder.PartyId ??
                country.CompetitiveElections?.Presidency?.OpeningPartyId) ||
            country.ExecutiveElectionLaw?.OpeningOfficeholder.Acting == true)
            throw new InvalidDataException($"Invalid opening executive group for {country.Id}.");
    }
}

public sealed record ConfidenceAgreement(IReadOnlyList<string> Parties, string Source, DateOnly? EffectiveOn = null)
{
    // A tolerance pact restrains a motion of no confidence. It grants no
    // cabinet seats, supply votes, or legislative and military majority.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AbstainOnly { get; init; }

    public bool Active(DateOnly on) => !(EffectiveOn > on);
    public bool Backs(string party, DateOnly on) => !AbstainOnly && Active(on) && Parties.Contains(party);

    public ConfidenceAgreement? Without(string party)
    {
        if (!Parties.Contains(party)) return this;
        return Parties.Count == 1 ? null : this with { Parties = Parties.Where(p => p != party).ToArray() };
    }
}

public sealed record EarlyElectionMotion(DateOnly AssemblyElectedOn, DateOnly VoteOn, DateOnly PollOn,
    string Sponsor, IReadOnlyList<string> SupportingParties, int SupportNumerator, int SupportDenominator, string Source);

public sealed record NoConfidenceMotion(DateOnly AssemblyElectedOn, DateOnly VoteOn, DateOnly AppointmentOn,
    string GoverningParty, IReadOnlyDictionary<string, int?> VotesByParty, string Source);

public sealed record ConfidenceWithdrawal(DateOnly AssemblyElectedOn, DateOnly Date, IReadOnlyList<string> Parties);

public sealed record PollReview(DateOnly PollOn, DateOnly DecisionOn, DateOnly RerunOn, string Reason);

public sealed record ChamberTransition(DateOnly SuspendedOn, DateOnly ConvenesOn, string ReplacementChamber,
    IReadOnlyDictionary<string, int> Seats, IReadOnlyList<string>? Cabinet = null);

public sealed record ConstituencyRule(string Allocation, double Threshold = 0, int MinimumSeats = 1);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SeatTier>))]
public enum SeatTier { Standard, NationalList, RegionalList, Adjustment, ParallelNational, SingleVote, TerritorialCompensation, Transferable, SingleChoice }

public sealed record RegionalBallot(string RegionId, long Eligible, long Turnout, IReadOnlyDictionary<string, long> Votes,
    IReadOnlyDictionary<string, int>? Seats = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, long>? ListVotes { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DistrictRegion { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? DistrictSizes { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public SeatTier Tier { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? ListSeats { get; init; }
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PremierStage>))]
public enum PremierStage { Poll, Runoff, Formation }

// Party IDs only. Officeholders need no personal identity in the public record.
public sealed record PremierContest(DateOnly Due, PremierStage Stage, string Cause,
    string? First = null, string? Second = null, string? Failed = null, int Failures = 0);

public sealed record AssemblyState(DateOnly Election, IReadOnlyDictionary<string, int> Seats,
    IReadOnlyList<string>? Cabinet = null, CabinetAppointment? Pending = null, ConfidenceAgreement? Confidence = null,
    DateOnly? ConfidenceLostOn = null, bool Caretaker = false, IReadOnlyList<RegionalBallot>? Ballots = null,
    bool Provisional = false, string? Chamber = null, DateOnly? LastConfidenceWithdrawal = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Constituent { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? PreviousSeats { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ExecutiveCaucus? OpeningExecutive { get; init; }

    // Majority corrections and overhang seats expire at the next election.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int CorrectiveSeats { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NonresidentTally? Nonresident { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SupplementaryPoll? Supplementary { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SupplementaryResult? LastSupplementary { get; init; }

    public int OrdinarySize(ElectoralAct? act) => act?.Seats ?? Math.Max(0,
        Seats.Values.Sum() - CorrectiveSeats - (Nonresident is { ByTurnout: true } external ? external.Seats : 0));

    // A cabinet can retain its parties, portfolios and premier while
    // restricted to current business. A new technocratic cabinet cannot.
    [global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? OutgoingSince { get; init; }

    [global::System.Text.Json.Serialization.JsonIgnore]
    public bool IndependentCaretaker => Caretaker && OutgoingSince == null;

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PremierContest? Premier { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NominationBallot? Nomination { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LinkedResult? PresidentialResult { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public InvestitureResult? Investiture { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EarlyElectionVote? EarlyVote { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FormationRound? Formation { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MinistryDivision? Censure { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? AppointedOn { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public InvestitureResult? UpperInvestiture { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PriorCensure { get; init; }

    // An absolute majority can be fixed by the constitution even while
    // individual seats are vacant. No vacancy may cast a vote.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StatutoryMajority { get; init; }

    public int Occupied()
    {
        var occupied = 0;
        foreach (var (id, seats) in Seats)
            if (!Vacant(id)) occupied += seats;
        return occupied;
    }

    public int VotingSize() => StatutoryMajority ? Seats.Values.Sum() : Occupied();

    public int Majority() => VotingSize() / 2 + 1;

    public ConfidenceDivision Division(int yes, int abstentions = 0, int absent = 0)
    {
        var members = Occupied();
        var total = StatutoryMajority ? Seats.Values.Sum() : members;
        return new(total, yes, abstentions, absent) { Vacancies = total - members };
    }

    public static bool Vacant(string id) => id is "vacant" or "vacant-seats" or "unallocated-seats" or "undecided";
}

public sealed record CabinetAppointment(DateOnly Date, IReadOnlyList<string> Parties, ElectionCandidate Nominee,
    ConfidenceAgreement? Confidence = null, string? CauseId = null, bool Caretaker = false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LeadershipChange { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public InvestitureResult? Division { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Negotiated { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FormationRound? PreviousRound { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PresidentialNomination? Presidential { get; init; }
}
