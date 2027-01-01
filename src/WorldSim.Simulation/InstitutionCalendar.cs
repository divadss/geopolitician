using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class InstitutionCalendar(InstitutionalProfile baseline, InstitutionalReform[] reforms, InstitutionEvidence? evidence,
    bool modeledReforms = false, Statutes? statutes = null)
{
    private readonly Dictionary<DateOnly, InstitutionalReform> _votes = reforms.ToDictionary(reform => reform.VoteOn);

    public InstitutionState Open(DateOnly date) => new(baseline.Laws, baseline.Practice, date,
        Arrangement: Classify(baseline.Practice, null))
    { Statutes = statutes };

    public InstitutionState Restore(InstitutionState? saved, DateOnly start)
    {
        if (saved is null) return Open(start);
        if (saved.Government != null || evidence is null || saved.LastChangeId is not null || saved.Transition is not null || !saved.HasState) return saved;
        var axes = evidence.Apply(saved.Practice.Axes);
        return axes == saved.Practice.Axes ? saved : saved with { Practice = saved.Practice with { Axes = axes } };
    }

    public IEnumerable<DateOnly> Dates => _votes.Keys;

    public bool IsDue(CountryState country, DateOnly date) =>
        country.Institutions?.Transition?.EffectiveOn == date || _votes.ContainsKey(date);

    public CountryState Advance(CountryState country, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var opening = country.Institutions ?? Open(date);
        var state = opening;
        if (date.Day == 1)
        {
            if (state.Transition is { } underway && underway.EffectiveOn < date)
            {
                var capacity = baseline.Capacity;
                if (underway.ReformId.StartsWith("modeled-", StringComparison.Ordinal))
                    capacity *= country.Budget?.PaymentArrears > 0 ? 0 : Math.Clamp(country.GovernmentSupport / 60, .1, 1);
                var progress = Math.Min(1, underway.Progress + capacity / underway.TransitionMonths);
                if (progress >= 1 - 1e-10) progress = 1;
                var cause = state.LastChangeId;
                state = state with
                {
                    Practice = Interpolate(underway.StartingPractice, underway.PracticeTarget ?? underway.Target, progress),
                    Transition = progress == 1 ? null : underway with { Progress = progress },
                };
                if (progress == 1)
                {
                    var completed = Add(events, date, "institutional_transition_completed", country.Id, "Institutional transition completed",
                        "The new institutions are operating under the enacted rules.", cause);
                    state = state with { LastChangeId = completed, Since = date };
                }
            }
            state = UpdateArrangement(state, country.PublicAffairs?.Production);
        }

        var proposal = _votes.GetValueOrDefault(date) ?? ModelProposal(country, state, date);
        if (proposal is not null && state.Government?.Suspended != true)
        {
            var failure = ApprovalFailure(country, state, proposal);
            var id = Add(events, date, failure is null ? "institutional_reform_approved" : "institutional_reform_rejected",
                country.Id, failure is null ? "Institutional reform approved" : "Institutional reform rejected",
                failure ?? FormattableString.Invariant($"The new rules take effect on {proposal.EffectiveOn:dd MMM yyyy}."), null);
            if (failure is null)
            {
                var target = proposal.Target ?? WithDecentralization(state.Laws, proposal.Decentralization!.Value);
                var practiceTarget = proposal.Decentralization is { } decentralization
                    ? WithDecentralization(state.Practice, decentralization) : null;
                state = state with
                {
                    Transition = new(proposal.Id, proposal.EffectiveOn, proposal.TransitionMonths, id, target, state.Practice,
                        PracticeTarget: practiceTarget),
                };
            }
        }

        if (state.Transition is { } enacted && enacted.EffectiveOn == date)
        {
            var title = reforms.FirstOrDefault(reform => reform.Id == enacted.ReformId)?.Title ?? "Institutional reform takes effect";
            var id = Add(events, date, "institutional_reform_effective", country.Id, title,
                "The legal rules changed. Authority, ownership and financing are transitioning into practice.", enacted.VoteId);
            state = state with { Laws = enacted.Target, Since = date, LastChangeId = id };
        }

        if (!opening.HasState && state.HasState)
        {
            country = ElectionCalendar.Resume(country, date);
        }

        return ReferenceEquals(state, country.Institutions) ? country : country with { Institutions = state };
    }

    private InstitutionalReform? ModelProposal(CountryState country, InstitutionState state, DateOnly date)
    {
        if (state.ContractReform is { Stage: "Devolution" or "Minarchism" or "Referendum pending" } ||
            !modeledReforms || reforms.Length > 0 || !state.HasState || state.Transition is not null ||
            date is not { Month: 1, Day: 1, Year: < 9999 } || date.Year - state.Since.Year < 3 ||
            country.Assembly is { Caretaker: true } or { Pending: not null } || country.GovernmentSupport < 60 ||
            country.Budget is not { Revenue: > 0, PaymentArrears: <= 0 } budget ||
            state.Practice.Axes.Competition < 40 || country.Politics?.Parties.Any(p => p.Admitted &&
                p.Program.Devolution > state.Laws.Axes.Decentralization + 10) != true ||
            state.Practice.Axes.Decentralization >= 65) return null;
        var target = Math.Min(70, state.Laws.Axes.Decentralization + 7);
        if (target <= state.Laws.Axes.Decentralization) return null;
        return new($"modeled-regional-reform-{date.Year}", country.Id, date, date.AddMonths(1), 8, 60, 0.45, .002 * budget.Revenue,
            SupportingParties: country.Assembly?.Cabinet is { Count: > 0 } cabinet ? cabinet : null,
            Decentralization: target, Title: "Modeled reform of regional administration takes effect");
    }

    private static InstitutionRules WithDecentralization(InstitutionRules rules, double score) =>
        rules with { Axes = rules.Axes with { Decentralization = score } };

    private string? ApprovalFailure(CountryState country, InstitutionState state, InstitutionalReform proposal)
    {
        if (state.Transition is not null) return "A previous institutional transition is still under way.";
        if (country.GovernmentSupport < proposal.RequiredSupport)
            return "The proposal lacked the required public mandate.";
        if (baseline.Capacity < proposal.MinimumCapacity) return "The administering institutions lack implementation capacity.";
        if (proposal.RequiredFunding > (country.Budget?.Cash ?? 0)) return "The proposal lacks the required funding.";
        if (proposal.SupportingParties is { } parties)
        {
            if (country.Assembly is not { Pending: null, Provisional: false } assembly)
                return "A sitting legislature could not approve the proposal.";
            var seats = assembly.VotingSize();
            var support = parties.Sum(id => AssemblyState.Vacant(id) ? 0 : assembly.Seats.GetValueOrDefault(id));
            if (support <= seats / 2) return "The proposal failed to obtain a majority of the sitting chamber.";
            if (proposal.VetoOverrideShare is { } overrideShare && country.ExecutiveCycle is { Officeholder.PartyId: { } executive } &&
                !parties.Contains(executive, StringComparer.Ordinal) && support < Math.Ceiling(seats * overrideShare))
                return "The president vetoed the proposal and the legislature lacked the votes to override it.";
        }
        return null;
    }

    private static InstitutionState UpdateArrangement(InstitutionState state, ProductionOrder? order)
    {
        if (state.HasState && state.ContractReform?.Progress >= ContractReforms.Minimal)
            return state with { Arrangement = "Minarchism", CandidateArrangement = null, ArrangementMonths = 0 };
        var next = Classify(state.Practice, state.Arrangement, order);
        if (next == state.Arrangement)
            return state.CandidateArrangement is null ? state : state with { CandidateArrangement = null, ArrangementMonths = 0 };
        var months = next == state.CandidateArrangement ? state.ArrangementMonths + 1 : 1;
        if (next is "Anarcho-communism" or "Anarcho-capitalism" ||
            state.Arrangement is "Anarcho-communism" or "Anarcho-capitalism" || months >= 6)
        {
            return state with { Arrangement = next, CandidateArrangement = null, ArrangementMonths = 0 };
        }
        return state with
        {
            Arrangement = months >= 3 ? null : state.Arrangement,
            CandidateArrangement = next,
            ArrangementMonths = months
        };
    }

    private static string Classify(InstitutionRules rules, string? current, ProductionOrder? order = null)
    {
        if (rules.Authority == InstitutionRules.Community) return "Anarcho-communism";
        if (rules.Authority == InstitutionRules.Contract) return "Anarcho-capitalism";
        var threshold = current is "State capitalism" or "Market socialism" or "Centrally planned state socialism" ? 0.55 : 0.60;
        var publicControl = Math.Min(rules.Ownership.Industry.Public, rules.Ownership.Services.Public);
        var socialControl = Math.Min(rules.Ownership.Industry.Cooperative + rules.Ownership.Industry.Common,
            rules.Ownership.Services.Cooperative + rules.Ownership.Services.Common);
        var plan = order?.Planning ?? (1 - rules.Axes.MarketCoordination / 100);
        if (publicControl >= threshold) return plan > .45 ? "Centrally planned state socialism" : "State capitalism";
        if (order?.StrategicControl >= .65 && rules.Ownership.Industry.Public >= .4)
        {
            if (plan >= .65) return "Centrally planned state socialism";
            return plan <= .45 ? "State capitalism" : "Mixed economy";
        }
        if (socialControl >= threshold && rules.Axes.MarketCoordination >= 55) return "Market socialism";
        if (rules.Axes.Competition >= 60 && rules.Axes.Redistribution >= 60 && rules.Axes.MarketCoordination >= 55)
            return "Social democracy";
        return rules.Axes.MarketCoordination >= 55 ? "Market economy" : "Mixed economy";
    }

    private static InstitutionRules Interpolate(InstitutionRules start, InstitutionRules target, double progress)
    {
        if (progress == 1) return target;
        double Mix(double from, double to) => from + (to - from) * progress;
        OwnershipShares Share(OwnershipShares a, OwnershipShares b) =>
            new(Mix(a.Private, b.Private), Mix(a.Public, b.Public), Mix(a.Cooperative, b.Cooperative), Mix(a.Common, b.Common));
        var a = start.Axes;
        var b = target.Axes;
        return new(start.Authority,
            new(Mix(a.Competition, b.Competition), Mix(a.ExecutiveChecks, b.ExecutiveChecks), Mix(a.CivilLiberties, b.CivilLiberties),
                Mix(a.SocialProgress, b.SocialProgress), Mix(a.Decentralization, b.Decentralization),
                Mix(a.DirectParticipation, b.DirectParticipation), Mix(a.Secularity, b.Secularity),
                Mix(a.MarketCoordination, b.MarketCoordination), Mix(a.Redistribution, b.Redistribution),
                Mix(a.CivilianControl, b.CivilianControl), Mix(a.InternationalOpenness, b.InternationalOpenness),
                new(Mix(a.Economic.BusinessEntry, b.Economic.BusinessEntry), Mix(a.Economic.Contracts, b.Economic.Contracts),
                    Mix(a.Economic.Trade, b.Economic.Trade), Mix(a.Economic.PropertyRights, b.Economic.PropertyRights),
                    Mix(a.Economic.Choice, b.Economic.Choice))),
            new(Share(start.Ownership.Industry, target.Ownership.Industry), Share(start.Ownership.Services, target.Ownership.Services)),
            new(Mix(start.Financing.Tax, target.Financing.Tax), Mix(start.Financing.Fees, target.Financing.Fees),
                Mix(start.Financing.Voluntary, target.Financing.Voluntary), Mix(start.Financing.Common, target.Financing.Common)),
            Mix(start.ProviderChoice, target.ProviderChoice));
    }

    private static string Add(ImmutableArray<WorldEvent>.Builder events, DateOnly date, string type, string country,
        string title, string explanation, string? cause)
    {
        var id = ElectionCalendar.EventId(date, type, country);
        events.Add(new(id, type, date, country, null, title, explanation, cause));
        return id;
    }
}
