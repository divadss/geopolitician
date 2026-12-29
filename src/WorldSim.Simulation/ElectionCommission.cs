using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Unlike a constitutional guardian, a captured registration commission
// needs both a recent disputed result and effective political control.
// A low democracy score or a long term in office alone cannot bar anyone.
internal static class ElectionCommission
{
    // A later presidential contest does not settle a complaint about
    // the sitting chamber. Only a recorded dispute in that chamber's
    // certification window can count, never one from an earlier term.
    private static bool Disputed(RegimeState g, DateOnly election, DateOnly on)
    {
        if (g.LastFraud is not { } last || last < election || last > on) return false;
        var end = election.AddMonths(2);
        if (last <= end) return true;
        for (var i = g.History.Length - 1; i >= 0; i--)
        {
            var entry = g.History[i];
            if (entry.Date < election) break;
            if (entry.Date <= end && entry.Reason == "Disputed election") return true;
        }
        return false;
    }

    internal static string? Sponsor(CountryState country, RegimeState g, PoliticalAxes axes, DateOnly on)
    {
        if (g.Suspended || g.Military || !g.PermitsElections(country) ||
            g.ElectoralBias < 8 || axes.ExecutiveChecks >= 25 || axes.Competition >= 20 ||
            axes.CivilLiberties >= 40 ||
            country.Politics is not { Power.MediaControl: >= 60 } politics ||
            country.Assembly is not
            {
                Constituent: false, Provisional: false, Caretaker: false,
                Pending: null, Ballots.Count: > 0
            } house ||
            !Disputed(g, house.Election, on) ||
            country.ElectionCycle is not { SuspendedOn: null, ReviewOn: null, RerunOrderedOn: null } cycle ||
            cycle.LastElection != house.Election || country.NextElection < on ||
            country.NextElection == DateOnly.MaxValue ||
            InstitutionalReview.Cabinet(country, g) is not { } sponsor ||
            !house.Seats.TryGetValue(sponsor, out var mandate) || mandate < house.Majority() ||
            sponsor == politics.System.Act?.ReservedParty || g.SuppressedParty == sponsor ||
            !ElectionField.ReceivedVotes(house.Ballots, sponsor)) return null;

        foreach (var party in politics.Parties)
            if (party.Id == sponsor && party.Admitted &&
                ElectionField.Alliance(g.Charter, sponsor) != g.SuppressedParty) return sponsor;
        return null;
    }

    internal static CandidateReview Screen(PoliticalLife life, RegimeState g, string sponsor,
        DateOnly on, DateOnly election, Func<string, double> draw)
    {
        var excluded = ImmutableArray.CreateBuilder<string>();
        var ruling = ElectionField.Alliance(g.Charter, sponsor);
        var pressure = Math.Clamp(.20 + .018 * (g.ElectoralBias - 8) +
            .006 * (life.Power.MediaControl - 60) - .004 * g.Organization, 0, .85);
        // All lists face the same commission, with separate rulings per
        // electoral alliance. Always leave the sponsor's ticket available.
        var common = draw("commission objections");
        foreach (var party in life.Parties)
        {
            if (!party.Admitted || party.Id == life.System.Act?.ReservedParty) continue;
            var ticket = ElectionField.Alliance(g.Charter, party.Id);
            if (ticket == null || ticket == ruling || g.SuppressedParty == ticket ||
                g.SuppressedParty == party.Id) continue;
            if (.5 * (common + draw("commission/" + ticket)) < pressure) excluded.Add(party.Id);
        }
        return new(on, election.AddMonths(2), excluded.ToImmutable()) { CommissionParty = sponsor };
    }

    // Only the election actually held under the review preserves the
    // excluded lists' standing. It gives them no votes or seats.
    internal static CandidateReview? Standing(CountryState country, RegimeState g)
    {
        if (g.Suspended || country.Assembly is not { Constituent: false, Provisional: false } house ||
            country.ElectionCycle?.LastElection != house.Election) return null;
        static bool Covers(CandidateReview? review, DateOnly election) =>
            review != null && !review.Excluded.IsDefaultOrEmpty &&
            review.On <= election && election < review.Expires;
        if (Covers(g.Vetting, house.Election)) return g.Vetting;
        return Covers(g.Registration, house.Election) ? g.Registration : null;
    }
}
