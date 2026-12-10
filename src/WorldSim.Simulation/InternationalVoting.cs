using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class InternationalVoting(SecurityDefinition definition)
{
    private readonly Dictionary<string, VotingBody> _bodies = (definition.VotingBodies ?? [])
        .ToDictionary(item => item.Id, StringComparer.Ordinal);

    public (ImmutableArray<DisputeState> Disputes, ImmutableArray<InternationalDecision>? Decisions) Advance(
        ImmutableArray<DisputeState> disputes, ImmutableArray<InternationalDecision>? decisions, ImmutableArray<OrganizationMembership>? memberships,
        IReadOnlyDictionary<string, CountryState> countries, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (definition.Proposals is not { IsEmpty: false } proposals) return (disputes, decisions);
        var previous = decisions ?? [];
        var due = proposals.Where(item => item.VoteOn == date && !previous.Any(result => result.ProposalId == item.Id));
        foreach (var proposal in due.OrderBy(item => item.VoteOn).ThenBy(item => item.Id, StringComparer.Ordinal))
        {
            var dispute = disputes.First(item => item.Id == proposal.DisputeId);
            var body = _bodies[proposal.BodyId];
            var eligible = body.EligibleSeats(date, memberships ?? []).ToArray();
            if (!eligible.Any(seat => seat.CountryId == proposal.Sponsor)) continue;
            var votes = eligible
                .OrderBy(item => item.CountryId, StringComparer.Ordinal)
                .Select(item => Cast(proposal, dispute, item, countries[item.CountryId])).ToImmutableArray();
            var approve = votes.Count(item => item.Choice == VoteChoice.For);
            var reject = votes.Count(item => item.Choice == VoteChoice.Against);
            var vetoes = proposal.Rule == VoteRule.CouncilSubstantive
                ? votes.Where(item => item.Permanent && item.Choice == VoteChoice.Against).Select(item => item.CountryId).ToImmutableArray()
                : [];
            var required = proposal.Rule switch
            {
                VoteRule.CouncilProcedural or VoteRule.CouncilSubstantive => 9,
                VoteRule.TwoThirds => Math.Max(1, (int)Math.Ceiling((approve + reject) * 2d / 3)),
                VoteRule.Consensus => 1,
                _ => (approve + reject) / 2 + 1
            };
            var adopted = approve >= required && vetoes.IsEmpty && (proposal.Rule != VoteRule.Consensus || reject == 0);
            var offer = adopted && proposal.MediationOffer && dispute.PeaceOn is null;
            previous = previous.Add(new(proposal.Id, date, adopted, required, votes, vetoes, offer));
            const string type = "international_vote";
            var eventId = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{proposal.Id}");
            var explanation = FormattableString.Invariant($"{body.Name}: {approve} for, {reject} against, {votes.Count(item => item.Choice == VoteChoice.Abstain)} abstentions. {proposal.LegalEffect}");
            events.Add(new(eventId, type, date, proposal.Sponsor, null, adopted ? "International proposal adopted" : "International proposal rejected",
                $"{proposal.Title}. {explanation}", null));
            if (offer)
            {
                disputes = disputes.Replace(dispute, dispute with
                {
                    MediationOfferedOn = date,
                    AttitudeA = Math.Min(100, dispute.AttitudeA + 4),
                    AttitudeB = Math.Min(100, dispute.AttitudeB + 4),
                    Decision = $"Mediation offered by {body.Name}"
                });
                events.Add(new(eventId + "-mediation", "mediation_offered", date, proposal.Sponsor, null,
                    "International mediation offered", dispute.Name, eventId));
            }
        }
        return (disputes, previous);
    }

    private static InternationalVote Cast(InternationalProposal proposal, DisputeState dispute, OrganizationSeat seat, CountryState country)
    {
        if (country.Institutions?.HasState == false)
            return new(seat.CountryId, VoteChoice.Absent, seat.Permanent, "No effective voting authority");
        if (proposal.RequirePartiesToAbstain && (seat.CountryId == dispute.SideA || seat.CountryId == dispute.SideB))
            return new(seat.CountryId, VoteChoice.Abstain, seat.Permanent, "Required abstention as a party to the dispute");
        var openness = country.Institutions?.Practice.Axes.InternationalOpenness ?? 50;
        var adjustment = proposal.SupportAdjustments?.GetValueOrDefault(seat.CountryId) ?? 0;
        var score = proposal.BaseSupport + (openness - 50) * 0.3 + (country.GovernmentSupport - 50) * 0.15 + adjustment;
        var choice = score >= 10 ? VoteChoice.For : score <= -10 ? VoteChoice.Against : VoteChoice.Abstain;
        var reason = FormattableString.Invariant($"Government support assessment {score:+0.0;-0.0;0.0}, including mandate, openness and proposal preferences");
        return new(seat.CountryId, choice, seat.Permanent, reason);
    }
}
