using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record EuropeanOpening(IReadOnlyDictionary<string, int> CouncilVotes,
    IReadOnlyDictionary<string, int> ParliamentSeats, string[] Negotiating, string[] Invited,
    string[] Candidates, string[] EeaPartners, string[] Schengen, string[] EuroOptOut,
    string[] EuropeAgreements, string[] CustomsPartners, EuropeanBudgetReference? Budget = null);

public sealed record EuropeanBudgetReference(double CeilingRate, double AverageContributionRate,
    double AgricultureShare, double StructuralShare, double ResearchShare, double PreAccessionShare,
    IReadOnlyDictionary<string, EuropeanCountryFunding> Countries);

// Contributions are expressed per unit of national income. Programme weights use domestic output.
public sealed record EuropeanCountryFunding(double IncomePerOutput, double? ContributionRate = null,
    double UkCorrectionRate = 0, double AgriculturePerOutput = 0, double StructuralPerOutput = 0,
    double ResearchPerOutput = 0, double PreAccessionPerOutput = 0);

[JsonConverter(typeof(JsonStringEnumConverter<EuropeanStage>))]
public enum EuropeanStage
{
    Partner, Candidate, Invited, Negotiating, Suspended, Ratification, Member, ExitVote, Withdrawing, Former
}

// All dates record completed decisions. Ledger currencies survive a monetary conversion.
public sealed record EuropeanParticipation(EuropeanStage Stage, DateOnly Since, int CouncilVotes, int ParliamentSeats,
    bool Schengen, bool Euro, bool EeaPartner = false, int Alignment = 0, double? Support = null,
    int DissentYears = 0, int ConvergenceMonths = 0, double? Parity = null, DateOnly? EuroSince = null,
    double? EuroRatio = null, double? DelegationSupport = null, EuropeanDecision? Decision = null,
    DateOnly? Admitted = null, ImmutableArray<string>? TreatyPartners = null, bool ExitAgreement = false)
{
    [JsonIgnore] public bool Member => Stage is EuropeanStage.Member or EuropeanStage.ExitVote or EuropeanStage.Withdrawing;
    [JsonIgnore] public bool SingleMarket => Member || EeaPartner;
    [JsonIgnore]
    public bool Applicant => Stage is EuropeanStage.Candidate or EuropeanStage.Invited or
        EuropeanStage.Negotiating or EuropeanStage.Suspended or EuropeanStage.Ratification;
}

public sealed record EuropeanDecision(DateOnly On, string Outcome, int CouncilYes, int CouncilTotal,
    int ParliamentYes, int ParliamentTotal, ImmutableArray<string> Objections, int Ratified = 0, int RatificationTotal = 0);

// Monthly payments in millions of USD at opening exchange rates.
public sealed record EuropeanFunds(double Contribution, double Agriculture, double Regional, double Research,
    double Disaster, double PreAccession, double Eligible)
{
    public double Received => Agriculture + Regional + Research + Disaster + PreAccession;
    public double Net => Received - Contribution;
}

public sealed record EuropeanSettlement(DateOnly Month, double Ceiling, double Paid,
    IReadOnlyDictionary<string, EuropeanFunds> Accounts);

public sealed record EuropeanUnion(IReadOnlyDictionary<string, EuropeanParticipation> Countries, double Cohesion,
    int FractureYears = 0, DateOnly? Dissolved = null, EuropeanSettlement? Settlement = null,
    DateOnly? ParliamentElected = null, EuropeanDecision? TradeVote = null)
{
    public bool LabourAccess(string from, string to) => Countries.GetValueOrDefault(from)?.SingleMarket == true &&
        Countries.GetValueOrDefault(to)?.SingleMarket == true;
    public bool OpenBorder(string from, string to) => Countries.GetValueOrDefault(from)?.Schengen == true &&
        Countries.GetValueOrDefault(to)?.Schengen == true;

    public static CurrencyPeg? Conversion(HistoricalWorld? history, WorldState world, string id)
    {
        if (world.Europe?.Countries.GetValueOrDefault(id) is { } participant)
            return participant is { EuroRatio: { } ratio, EuroSince: { } since } && since <= world.Date
                ? new("EUR", ratio) : null;
        return history?.MonetaryCalendar?.Countries.GetValueOrDefault(id)?
            .LastOrDefault(change => change.On <= history.Date && change.Peg != null)?.Peg;
    }

    public EconomicBloc Bloc() => new("EU",
        [.. Countries.Where(p => p.Value.Member).Select(p => p.Key)],
        [.. Countries.Where(p => p.Value.Stage == EuropeanStage.Former).Select(p => p.Key)],
        Cohesion, FractureYears, Dissolved);
}
