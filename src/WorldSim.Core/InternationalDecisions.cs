using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<VoteRule>))]
public enum VoteRule { Majority, TwoThirds, CouncilProcedural, CouncilSubstantive, Consensus }

[JsonConverter(typeof(JsonStringEnumConverter<VoteChoice>))]
public enum VoteChoice { For, Against, Abstain, Absent }

public sealed record OrganizationSeat(string CountryId, bool Permanent = false, DateOnly? From = null, DateOnly? Until = null)
{
    public bool IsHeld(DateOnly date) => (From is null || From <= date) && (Until is null || Until > date);
}

public sealed record VotingBody(string Id, string Name, ImmutableArray<OrganizationSeat> Seats, string Source,
    bool UseHistoricalMembership = false)
{
    public IEnumerable<OrganizationSeat> EligibleSeats(DateOnly date, IEnumerable<OrganizationMembership> memberships)
    {
        var updates = memberships.Where(item => item.BodyId == Id && item.EffectiveOn <= date)
            .GroupBy(item => item.CountryId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
        var originals = Seats.Where(item => item.IsHeld(date)).ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        foreach (var item in originals.Values)
        {
            if (!updates.TryGetValue(item.CountryId, out var updated) || updated.Status == MembershipStatus.Member)
                yield return item;
        }
        foreach (var item in updates.Values)
        {
            if (item.Status == MembershipStatus.Member && !originals.ContainsKey(item.CountryId))
                yield return new(item.CountryId, From: item.AdmittedOn);
        }
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<MembershipStatus>))]
public enum MembershipStatus { Applicant, Recommended, Member, Suspended, Withdrawn }

public sealed record MembershipChange(string Id, string BodyId, string CountryId, DateOnly EffectiveOn,
    MembershipStatus Status, string Reason, string Source, bool Historical = false, string? RequiresProposal = null);

public sealed record OrganizationMembership(string Id, string BodyId, string CountryId, DateOnly EffectiveOn,
    MembershipStatus Status, DateOnly? AdmittedOn, string Reason, string Source, bool Historical);

public sealed record InternationalProposal(string Id, string BodyId, string Sponsor, string Title,
    string DisputeId, DateOnly ProposedOn, DateOnly VoteOn, VoteRule Rule, int Version,
    string LegalEffect, double BaseSupport, bool MediationOffer = false, bool RequirePartiesToAbstain = false,
    IReadOnlyDictionary<string, double>? SupportAdjustments = null);

public sealed record InternationalVote(string CountryId, VoteChoice Choice, bool Permanent, string Reason);

public sealed record InternationalDecision(string ProposalId, DateOnly VotedOn, bool Adopted,
    int RequiredFor, ImmutableArray<InternationalVote> Votes, ImmutableArray<string> Vetoes,
    bool MediationOffered);

public sealed record FoodAidOffer(string Id, string FromRegion, string ToRegion, DateOnly PledgedOn,
    DateOnly FirstDeliveryMonth, DateOnly FinalDeliveryMonth, double PledgedUnits, double MonthlyCapacity,
    bool RecipientConsent, string Purpose, string? ProposalId = null, double? UnitValueUsd = null, string? ActiveDisputeId = null);

public sealed record FoodAidDelivery(DateOnly Month, DateOnly ReportedOn, double Units);

public sealed record FoodAidState(string Id, DateOnly PledgedOn, ImmutableArray<FoodAidDelivery> Deliveries)
{
    public double Delivered => Deliveries.Sum(item => item.Units);

    public double RecipientTrustOn(DateOnly date, double pledgedUnits) => Deliveries.Where(item => item.ReportedOn <= date).Sum(item =>
    {
        var months = (date.Year - item.ReportedOn.Year) * 12 + date.Month - item.ReportedOn.Month + (date.Day - item.ReportedOn.Day) / 31d;
        return 8 * item.Units / pledgedUnits * Math.Pow(0.5, months / 12);
    });
}

public sealed record EnergySanction(string Id, string Issuer, string Target, DateOnly ApprovedOn,
    DateOnly BackedFrom, DateOnly ReviewOn, DateOnly EndsOn, double RestrictedShare, string Purpose,
    string? ProposalId = null, string? EndIfDisputeSettled = null, SanctionInstrument Instrument = SanctionInstrument.Energy);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SanctionInstrument>))]
public enum SanctionInstrument { Energy, Staples }

public sealed record SanctionState(string Id, DateOnly ApprovedOn, DateOnly? ImplementedOn = null,
    DateOnly? ReviewedOn = null, DateOnly? EndedOn = null, DateOnly? LastSettledMonth = null,
    double LastContractUnitsRestricted = 0);
