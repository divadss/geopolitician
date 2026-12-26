using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CaretakerMandate
{
    internal static AssemblyState Continue(AssemblyState chamber, DateOnly since)
    {
        if (chamber.Provisional || chamber.Constituent || chamber.IndependentCaretaker ||
            chamber.Cabinet is not { Count: > 0 }) return chamber;
        return chamber with { Caretaker = true, Confidence = null, OutgoingSince = chamber.OutgoingSince ?? since };
    }

    internal static AssemblyState AfterElection(AssemblyState chamber, AssemblyState? former, DateOnly poll,
        ConstitutionalRules? rules)
    {
        if (former == null || chamber.Provisional || rules is { Confidence: false } ||
            chamber.Pending is not { } incoming) return chamber;
        // A re-elected government under a convention can stay in office
        // without resigning and without a separate confirmation vote.
        if (!chamber.Caretaker && chamber.Cabinet is { Count: > 0 } && !former.Caretaker &&
            !incoming.Caretaker && rules?.Procedure.Investiture.RequiresVote() == false &&
            former.Cabinet is { } cabinet && cabinet.Count == incoming.Parties.Count && cabinet.Count > 0 &&
            cabinet[0] == incoming.Parties[0] && cabinet.All(member => incoming.Parties.Contains(member)))
            return chamber;
        if (former.IndependentCaretaker || former.Cabinet is not { Count: > 0 })
            return chamber with { Caretaker = true, Cabinet = [], OutgoingSince = null };
        return Continue(chamber with
        {
            Cabinet = former.Cabinet,
            Caretaker = former.Caretaker,
            OutgoingSince = former.OutgoingSince
        }, poll);
    }

    internal static CabinetAppointment Appointment(DateOnly date, string? cause = null, ConfidenceAgreement? mandate = null) =>
        new(date, [], new(null, "independent-caretaker", "Independent (technocratic)"), mandate, cause, true);

    internal static DateOnly? Expires(AssemblyState? seats) =>
        seats is { Caretaker: true, Confidence: { } agreement }
            ? (agreement.EffectiveOn ?? seats.ConfidenceLostOn ?? seats.Election).AddDays(180)
            : null;

    internal static bool Supported(AssemblyState? chamber, DateOnly on)
    {
        if (chamber is not { Caretaker: true, Confidence: { } agreement } ||
            agreement.AbstainOnly || !agreement.Active(on) || on >= Expires(chamber))
            return false;
        var votes = 0;
        foreach (var member in agreement.Parties.Distinct(StringComparer.Ordinal))
            votes += chamber.Seats.GetValueOrDefault(member);
        return votes > PoliticalBallots.Occupied(chamber) / 2;
    }

    internal static bool CanVote(AssemblyState? seats, DateOnly on, string bill) =>
        seats?.Caretaker != true || Supported(seats, on) && bill is
            "Public investment" or "Social insurance" or "Payroll relief" or "Tax reform" or "Healthcare";

    internal static CabinetAppointment? SeekConfidence(CountryState country, AssemblyState seats,
        PoliticalLife previous, ImmutableArray<PoliticalParty> parties, DateOnly date, ConstitutionalRules? charter,
        int independents = 0)
    {
        if (seats.Provisional || !seats.Caretaker || seats.Pending != null || Supported(seats, date) ||
            charter?.Confidence != true || charter.Representation?.Premier != null || country.NextElection <= date.AddDays(1) ||
            country.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null })
            return null;
        var eligible = parties.Where(p => p.Admitted && seats.Seats.GetValueOrDefault(p.Id) > 0 &&
            p.Id != country.Institutions?.Government?.SuppressedParty)
            .OrderByDescending(p => seats.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length == 0) return null;
        var majority = PoliticalBallots.Occupied(seats) / 2 + 1;
        var proposal = PoliticalBallots.Negotiate(previous with { Parties = parties }, seats,
            [.. eligible.Select(p => p.Id)], majority, charter.Procedure.Investiture, independents);
        if (!proposal.Supported(majority, charter)) return null;
        var assumes = date.AddDays(Math.Max(1, proposal.Delay));
        if (assumes >= country.NextElection) return null;
        var premier = eligible.First(p => p.Id == proposal.Cabinet[0]);
        return new(assumes, proposal.Cabinet, new(premier.Leader.Name, premier.Id, premier.Name),
            proposal.Confidence is { } support ? support with { EffectiveOn = assumes } : null)
        { Negotiated = true, Division = proposal.Ballot(assumes) };
    }
}
