using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class OrganizationMembershipCalendar(SecurityDefinition definition)
{
    private readonly Dictionary<string, VotingBody> _bodies = (definition.VotingBodies ?? [])
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    public SecurityState Open(SecurityState state, DateOnly opening)
    {
        var changes = (definition.MembershipChanges ?? []).Where(item => item.Historical && item.EffectiveOn <= opening);
        return Apply(state, changes, null);
    }

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.Memberships is null) state = Open(state, date.AddDays(-1));
        return Apply(state, (definition.MembershipChanges ?? []).Where(item => item.EffectiveOn == date), events);
    }

    private SecurityState Apply(SecurityState state, IEnumerable<MembershipChange> changes, ImmutableArray<WorldEvent>.Builder? events)
    {
        var records = state.Memberships ?? [];
        foreach (var change in changes.OrderBy(item => item.EffectiveOn).ThenBy(item => item.Id, StringComparer.Ordinal))
        {
            if (change.RequiresProposal is { } requirement &&
                state.InternationalDecisions?.Any(item => item.ProposalId == requirement && item.Adopted) != true) continue;

            var body = _bodies[change.BodyId];
            var last = records.LastOrDefault(item => item.BodyId == change.BodyId && item.CountryId == change.CountryId);
            var seat = body.Seats.FirstOrDefault(item => item.CountryId == change.CountryId && item.IsHeld(change.EffectiveOn));
            var prior = last?.Status ?? (seat is null ? (MembershipStatus?)null : MembershipStatus.Member);
            var permitted = change.Status switch
            {
                MembershipStatus.Applicant => prior is null or MembershipStatus.Withdrawn,
                MembershipStatus.Recommended => prior == MembershipStatus.Applicant,
                MembershipStatus.Member => prior is MembershipStatus.Applicant or MembershipStatus.Recommended or MembershipStatus.Suspended,
                MembershipStatus.Suspended => prior == MembershipStatus.Member,
                MembershipStatus.Withdrawn => prior is MembershipStatus.Member or MembershipStatus.Suspended,
                _ => false
            };
            const string type = "organization_membership";
            if (!permitted)
            {
                if (!change.Historical || prior == change.Status) continue;
                throw new InvalidDataException($"The historical membership sequence has an invalid transition for {change.CountryId}.");
            }
            var admitted = change.Status == MembershipStatus.Member && prior != MembershipStatus.Suspended
                ? change.EffectiveOn : last?.AdmittedOn ?? seat?.From;
            records = records.Add(new(change.Id, change.BodyId, change.CountryId, change.EffectiveOn, change.Status,
                admitted, change.Reason, change.Source, change.Historical));
            events?.Add(new(FormattableString.Invariant($"{change.EffectiveOn:yyyy-MM-dd}-{type}-{change.Id}"),
                type, change.EffectiveOn, change.CountryId, null, $"Membership status updated in {body.Name}", change.Reason, null));
        }
        return state with { Memberships = records };
    }
}
