using WorldSim.Core;

namespace WorldSim.Data;

internal static class ParliamentaryEventsData
{
    public static void Validate(CountryDefinition country, AssemblyDefinition assembly, DateOnly start)
    {
        var dates = new HashSet<DateOnly>();
        bool Schedule(DateOnly date) => date > start && date.Year < 9999 && dates.Add(date);
        bool Party(string id) => !string.IsNullOrWhiteSpace(id) && assembly.Parties.ContainsKey(id);
        bool DistinctParties(IReadOnlyList<string> parties) => parties.Count > 0 &&
            parties.Distinct(StringComparer.Ordinal).Count() == parties.Count && parties.All(Party);
        void Check(bool condition)
        {
            if (!condition) throw new InvalidDataException($"Invalid exceptional parliamentary event for {country.Id}.");
        }

        foreach (var motion in assembly.NoConfidenceMotions ?? [])
            Check(country.ElectionLaw is { FormsGovernment: true } && Schedule(motion.VoteOn) &&
                motion.AssemblyElectedOn >= assembly.Opening.Date && motion.AssemblyElectedOn < motion.VoteOn &&
                motion.AppointmentOn >= motion.VoteOn && motion.AppointmentOn.Year < 9999 && Party(motion.GoverningParty) &&
                motion.VotesByParty is { Count: > 0 } votes && votes.All(pair => Party(pair.Key) && pair.Value is null or > 0) &&
                Uri.TryCreate(motion.Source, UriKind.Absolute, out var source) && source.Scheme is "http" or "https");

        foreach (var withdrawal in assembly.ConfidenceWithdrawals ?? [])
            Check(Schedule(withdrawal.Date) && withdrawal.AssemblyElectedOn >= assembly.Opening.Date &&
                withdrawal.AssemblyElectedOn < withdrawal.Date && DistinctParties(withdrawal.Parties));

        var polls = new HashSet<DateOnly>();
        foreach (var review in assembly.PollReviews ?? [])
            Check(country.ElectionLaw is not null && review.PollOn > start && polls.Add(review.PollOn) &&
                review.PollOn < review.DecisionOn && Schedule(review.DecisionOn) &&
                review.DecisionOn < review.RerunOn && review.RerunOn.Year < 9999 && !string.IsNullOrWhiteSpace(review.Reason));

        var previous = assembly.ConvenesOn ?? start;
        foreach (var change in assembly.ChamberTransitions ?? [])
        {
            Check(Schedule(change.SuspendedOn) && Schedule(change.ConvenesOn) && change.SuspendedOn > previous &&
                change.SuspendedOn < change.ConvenesOn && !string.IsNullOrWhiteSpace(change.ReplacementChamber) &&
                change.Seats is { Count: > 0 } seats && seats.Values.Sum(value => (long)value) is >= 2 and <= 10000 &&
                seats.All(pair => pair.Value > 0 && Party(pair.Key)) &&
                (change.Cabinet is null || DistinctParties(change.Cabinet) && change.Cabinet.All(seats.ContainsKey)));
            previous = change.ConvenesOn;
        }

        if (assembly.Constituencies is { } rule)
            Check(country.ElectionLaw is not null && rule.Allocation is "plurality" or "regionalProportional" &&
                rule.Threshold is >= 0 and < 1 && rule.MinimumSeats is >= 1 and <= 10000);
    }
}
