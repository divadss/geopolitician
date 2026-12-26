using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CaretakerMandate
{
    internal static DateOnly? Expires(AssemblyState? seats) =>
        seats is { Caretaker: true, Confidence: { } agreement }
            ? (agreement.EffectiveOn ?? seats.ConfidenceLostOn ?? seats.Election).AddDays(180)
            : null;

    internal static bool Supported(AssemblyState? chamber, DateOnly on)
    {
        if (chamber is not { Caretaker: true, Confidence: { } agreement } ||
            agreement.EffectiveOn > on || on >= Expires(chamber))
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
        PoliticalLife previous, ImmutableArray<PoliticalParty> parties, DateOnly date, ConstitutionalRules? charter)
    {
        if (seats.Provisional || !seats.Caretaker || seats.Pending != null || Supported(seats, date) ||
            charter?.Confidence != true || country.NextElection <= date.AddDays(1) ||
            country.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null })
            return null;
        var eligible = parties.Where(p => p.Admitted && seats.Seats.GetValueOrDefault(p.Id) > 0 &&
            p.Id != country.Institutions?.Government?.SuppressedParty)
            .OrderByDescending(p => seats.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length == 0) return null;
        var majority = PoliticalBallots.Occupied(seats) / 2 + 1;
        var proposal = PoliticalBallots.Negotiate(previous with { Parties = parties }, seats,
            [.. eligible.Select(p => p.Id)], majority, country.Id, charter.Procedure.NegativeConfidence);
        var votes = proposal.Cabinet.Concat(proposal.Confidence?.Parties ?? []).Distinct(StringComparer.Ordinal)
            .Sum(id => seats.Seats.GetValueOrDefault(id));
        if (!LegislativeConsent.CanReplace(charter, votes >= majority, proposal.Tolerated)) return null;
        var assumes = date.AddDays(Math.Max(1, proposal.Delay));
        if (assumes >= country.NextElection) return null;
        var premier = eligible.First(p => p.Id == proposal.Cabinet[0]);
        return new(assumes, proposal.Cabinet, new(premier.Leader.Name, premier.Id, premier.Name),
            proposal.Confidence is { } support ? support with { EffectiveOn = assumes } : null);
    }
}
