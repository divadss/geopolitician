using WorldSim.Core;

namespace WorldSim.Data;

// The opening holder's accession, most recent mandate, last vote and
// next inauguration are distinct even when the affiliation stays the same.
internal sealed record PresidentialMandate(DateOnly PreviousPoll, DateOnly Since, int Terms, int Years,
    DateOnly FirstPoll, DateOnly Inauguration, int Limit = int.MaxValue, bool Lifetime = false, int Interval = 1,
    string? Party = null, int? RunoffDays = null, bool Acting = false, bool Nonpartisan = false,
    PresidentialRule? Voting = null, MandateTransfer? Transfer = null, MandateRunoff? Runoff = null,
    OpeningPoll? Notice = null, PollingWindow? Window = null)
{
    internal ExecutiveElectionLaw Expand(string id, LeadershipProfile leadership, AssemblyDefinition? assembly)
    {
        const string law = "https://comparativeconstitutionsproject.org/download-data/";
        const string polls = "https://yukiyanai.github.io/data_etad/";
        var opening = leadership.Opening;
        var name = opening.Title is "President" or "Acting President"
            ? opening.Holder : leadership.NameFor(Since, "President");
        string Affiliation(string party) => assembly?.Parties.GetValueOrDefault(party)?.Name
            ?? throw new InvalidDataException($"Unknown presidential affiliation {party} for {id}.");
        // Use internal identities so the incoming president and the holder of
        // another office cannot inadvertently share one person's term limit.
        ElectionCandidate Incoming(string party, DateOnly date, bool same = false) =>
            new(same ? name : FormattableString.Invariant($"mandate/{id}/{date.DayNumber}/{party}"),
                party, Affiliation(party));
        if (Nonpartisan && Party != null || Acting && Terms > 0 ||
            Transfer is { Renewed: true } handover && (handover.Party != Party || Acting))
            throw new InvalidDataException($"Inconsistent presidential incumbent for {id}.");

        var holder = new ExecutiveOfficeholder(name, Since, Terms, Party,
            Party == null ? "Independent" : Affiliation(Party), Acting);
        return new("President", Years, Limit, PreviousPoll, FirstPoll, Inauguration, FirstPoll.DayOfWeek, 1, holder,
            law, polls, polls, opening.Source, ProjectByAnniversary: true, LifetimeLimit: Lifetime,
            RunoffDelayDays: RunoffDays, Estimated: true)
        {
            Notice = Notice,
            Window = Window,
            Voting = Voting,
            Interval = Interval,
            Nonpartisan = Nonpartisan,
            Transfer = Transfer is { } transfer
                ? new(transfer.Poll, new(transfer.On, transfer.Renewed,
                    Incoming(transfer.Party, transfer.On, transfer.Renewed), Years)) : null,
            OpeningRunoff = Runoff is { } runoff
                ? new(runoff.Poll, runoff.FirstRound, Incoming(runoff.First, runoff.FirstRound),
                    Incoming(runoff.Second, runoff.FirstRound), runoff.FirstShare, runoff.SecondShare) : null,
        };
    }
}

internal sealed record MandateTransfer(DateOnly Poll, DateOnly On, string Party, bool Renewed);
internal sealed record MandateRunoff(DateOnly FirstRound, DateOnly Poll, string First, string Second,
    double FirstShare, double SecondShare);
