using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void InterimElections()
        {
            var chamber = result.Assembly;
            // Do not let the fallback for a direct, periodic presidency
            // schedule a separate ballot in an interim administration.
            if (g.Indirect != null) g = g with { Indirect = null };
            var access = Quiet && !input.Rebellion && !decision && g.RivalControl < 35 &&
                result.Society is { Administration: >= 25 } &&
                chamber is { Constituent: false, Provisional: false, Pending: null };
            g = g with { CalmMonths = access ? g.CalmMonths + 1 : 0 };
            if (result.NextElection == DateOnly.MaxValue)
            {
                if (!access || g.CalmMonths < 6 || g.Cooldown > 0) return;
                // The longer the mandate has run, the stronger the pressure
                // for a fresh agreement. There is no automatic expiration.
                var age = Math.Clamp((date.DayNumber - chamber!.Election.DayNumber - 730) / 2192d, 0, 1);
                var pressure = .008 + .0002 * g.Organization + .0003 * power.ReformPressure;
                if (Draw("joint election agreement") >= age * pressure) return;
                result = result with { NextElection = date.AddMonths(3) };
                Record("Joint elections agreed", "constitutional_change");
                return;
            }
            if (date < result.NextElection) return;

            result = result with { NextElection = DateOnly.MaxValue };
            if (!access || !JointReturns(chamber!))
                Record("Joint elections postponed", "constitutional_change");
        }

        private bool JointReturns(AssemblyState council)
        {
            var system = new PoliticalSystem("Plurality", 0, 0, false);
            var life = CharterBallot.Field(result, g, system, date);
            var candidates = life.Parties.Where(p => p.Admitted).ToArray();
            if (candidates.Length == 0 || council.OrdinarySize(null) <= 0 ||
                candidates.Length == 1 && candidates[0].Support <= 50) return false;

            // Both offices go to the polls together. The national candidate
            // with the most votes can lose a majority of local constituencies.
            var (seats, ballots) = PoliticalBallots.Contest(life with { System = system },
                candidates, council.OrdinarySize(null), date);
            var winner = candidates.MaxBy(p => seats.GetValueOrDefault(p.Id))!;
            if (seats.GetValueOrDefault(winner.Id) == 0) return false;
            var president = CharterBallot.ElectPresident(candidates, plurality: true);
            var previous = g.Presidency;
            var reelected = previous != null && previous.Party == president.Id && !previous.Acting;
            var since = reelected ? previous!.Since : date;
            var terms = reelected ? previous!.Terms + 1 : 1;
            g = g with
            {
                Presidency = new(president.Id, since, DateOnly.MaxValue, terms),
                GoverningParty = president.Id,
                PartyTerms = terms,
                CalmMonths = 0
            };
            result = result with
            {
                Assembly = new(date, seats, Ballots: ballots, Chamber: council.Chamber ?? def.Assembly?.Chamber),
                LegislativeWinner = new(null, winner.Id, winner.Name),
                NationalOffice = new(null, since, president.Name),
                GovernmentTerm = result.GovernmentTerm + 1
            };
            Record("Presidential election", "constitutional_presidency");
            Record("Parliamentary election", "constitutional_poll");
            return true;
        }
    }
}
