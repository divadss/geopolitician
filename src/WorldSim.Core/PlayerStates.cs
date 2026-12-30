using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// The account-to-polity link stays in the payment database. In particular a
// public country or an exported archive does not carry an account identifier.
public sealed record FoundingLedger(ImmutableArray<PlayerState> States)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<JointProposal>? Proposals { get; init; }

    public PlayerState? Find(string id)
    {
        foreach (var state in States)
            if (state.Id == id) return state;
        return null;
    }

    // Either party can impose restrictions. Removing one's own measures
    // must not lift those still in force on the other side.
    public (bool Sanctions, bool Embargo) Restrictions(string first, string second, DateOnly at)
    {
        var a = Find(first)?.Diplomacy;
        var b = Find(second)?.Diplomacy;
        return (a?.Active("sanctions", second, at) == true || b?.Active("sanctions", first, at) == true,
            a?.Active("embargo", second, at) == true || b?.Active("embargo", first, at) == true);
    }

    public bool Protected(string id) => Find(id) is { Status: "Founded", Retired: false } or { Seats.Length: > 0 };

    public bool Reserved(string parent)
    {
        foreach (var state in States)
            if (state.Status == "Preparing" && state.Parent == parent) return true;
        return false;
    }

    public bool Holds(string region)
    {
        foreach (var state in States)
            if (state.Status == "Preparing" && state.Region == region) return true;
        return false;
    }
}

// Keep the signed terms separate from the evolving party, cabinet and officeholder.
public sealed partial record PlayerState(string Id, string Parent, string Region, string Name, StateFlag Flag,
    string Route, string Form, StateCharter Charter, DateOnly Confirmed, DateOnly Effective, FoundingMandateTerms Terms)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GovernmentTransition? Transition { get; init; }

    // Account identities never enter a snapshot. All seats share the cabinet's
    // agenda, finances and legislative calendar.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Retired { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<GovernmentSeat>? Seats { get; init; }
    [JsonIgnore]
    public bool HasExecutive => Status == "Founded" && !Retired && InOffice ||
        Seats?.Any(s => s.Role == "executive") == true;

    public ConstitutionalRules? SignedRules { get; init; }

    // Until the first amendment the founding and operative charters are identical.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StateCharter? OriginalCharter { get; init; }
    // A recorded local movement or the opening regional profile can
    // indicate demand for public services in more than one language.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LanguageDemand { get; init; }
    public string? FederalPartner { get; init; }
    public string Status { get; init; } = "Preparing";
    public string? Cancellation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NameHidden { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FlagHidden { get; init; }
    public string? PreviousEvent { get; init; }
    public int Milestone { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FoundingStory? Story { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PartitionReport? Partition { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MonetaryTransition? Monetary { get; init; }
}

public sealed record GovernmentTransition(string Route, string From, string To, DateOnly On, int Term,
    string EventId, int Reviews = 0, string? Incident = null, DateOnly? IncidentOn = null);

// Dated reactions are part of the founding record. Later elections and
// changes of trading partners cannot rewrite what happened at the handover.
public sealed record FoundingReaction(DateOnly On, string Text, int Capital, string? Party = null, string? Country = null);
public sealed record WarheadWithdrawal(DateOnly On, int Dispatched, int Diverted);
public sealed record FoundingStory(FoundingReaction? Local = null, FoundingReaction? Garrison = null, FoundingReaction? Trade = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Appointment { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarheadWithdrawal? Withdrawal { get; init; }

    public int Capital => (Local?.Capital ?? 0) + (Garrison?.Capital ?? 0) + (Trade?.Capital ?? 0);
}

public sealed record MonetaryTransition(string Code, string Stage, DateOnly Reviewed, double BackingUsd = 0,
    double RequiredUsd = 0, int Settlements = 0, string? Partner = null);

public sealed record FoundingMandateTerms(double Support, double Turnout, string? Partner, double Split,
    double Compensation, int Volunteers, int Risk, bool Relocate, bool Isolated, string Port);

public sealed record PartitionReport(DateOnly On, string Currency, double Share, long Residents, double Output,
    double Debt, double Cash, double Stabilization, double ReservesUsd, double FundUsd, double Arrears,
    double Deposits, double Loans, int Army, int Defectors, int Bases, double FoodStock, double EnergyStock,
    double GridCapacity, string? Transit, string? ReplacementSeat, double FirstInstalment, double Outstanding)
{
    // One opening allocation of the last reported pension roll. Neither
    // treasury pays the already closed month a second time.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? PensionRecipients { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PensionDivision? Pensions { get; init; }
}
