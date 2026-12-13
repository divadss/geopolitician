using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private IReadOnlyDictionary<string, int>? RenewUpper(ImmutableArray<PoliticalParty> parties)
    {
        if (system.UpperSeats == 0 || !parties.Any(p => p.Admitted)) return prior?.Senate;
        var (years, portion, month) = country.Id switch
        {
            "USA" => (2, 3, 11),
            "CZE" => (2, 3, 10),
            "JPN" => (3, 2, 7),
            "AUS" => (3, 2, 10),
            "FRA" => (3, 3, 9),
            "BRA" => (4, 3, 10),
            "IND" => (2, 3, 4),
            "ARG" => (2, 3, 10),
            "CAN" or "GBR" => (1, 12, 1),
            "DEU" or "AUT" => (1, 5, 10),
            _ => (country.ElectionLaw?.TermYears is > 0 and < 10 ? country.ElectionLaw.TermYears : 4, 1, 10)
        };
        var old = prior?.Senate;
        if (old != null && (date.Month != month || (date.Year - 2000) % years != 0)) return old;
        var total = system.UpperSeats;
        var renew = old == null ? total : Math.Max(1, total / portion);
        var weights = parties.Where(p => p.Admitted).ToDictionary(p => p.Id, p => p.Official);
        if (country.Id is "DEU" or "AUT" or "IND")
            foreach (var party in parties.Where(p => p.Admitted))
                weights[party.Id] += (prior?.Regions.Count(r => r.Council == party.Name) ?? 0) * 2;
        var result = PoliticalBallots.Divide(weights, renew, 0);
        if (old != null && renew < total)
            foreach (var (id, seats) in RegionalVoting.Apportion(old.ToDictionary(x => x.Key, x => (double)x.Value), total - renew))
                if (seats > 0) result[id] = result.GetValueOrDefault(id) + (int)seats;
        Record("Upper chamber", $"{renew} seats renewed · {parties.FirstOrDefault(p => p.Id == result.MaxBy(s => s.Value).Key)?.Name}");
        return result;
    }

    private List<PartyTie> Relations(ImmutableArray<PoliticalParty> parties, IReadOnlyList<Bill> bills)
    {
        var old = Previous?.Relations.ToDictionary(r => (r.A, r.B), r => r.Trust);
        var settled = bills.Where(b => b.Decided == date && b.Division != null).ToArray();
        List<PartyTie> ties = [];
        for (int i = 0; i < parties.Length; i++)
            for (int j = i + 1; j < parties.Length; j++)
            {
                var a = parties[i];
                var b = parties[j];
                var previous = old?.GetValueOrDefault((a.Id, b.Id), 50) ?? 50;
                var allies = pact.Partners.Contains(a.Id) && pact.Partners.Contains(b.Id);
                var target = 74 - 1.28 * a.Program.Distance(b.Program) + (allies ? 9 - pact.Disputes * 7 : 0);
                if (a.Organization?.Parent == b.Id || b.Organization?.Parent == a.Id) target -= 23;
                var trust = Adjust(previous, target, .055);
                foreach (var bill in settled)
                {
                    if (!bill.Division!.TryGetValue(a.Id, out var first) || !bill.Division.TryGetValue(b.Id, out var second)) continue;
                    bool Supports(string id, int yes) => yes * 2 > state.Assembly!.Seats[id];
                    trust = Score(trust + (Supports(a.Id, first) == Supports(b.Id, second) ? 2 : allies ? -9 : -2));
                }
                ties.Add(new(a.Id, b.Id, trust));
            }
        return ties;
    }

    private AssemblyState? Floor(ref ImmutableArray<PoliticalParty> parties)
    {
        var a = state.Assembly;
        if (a is not { Provisional: false, Pending: null, Caretaker: false } ||
            state.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null }) return a;
        // Transfer sitting mandates only for a conservative list of free-mandate legislatures.
        if (date.Month == 3 && country.Id is "CZE" or "GBR" or "DEU" or "ITA" or "CAN" or "FRA" or "AUS" or "USA")
        {
            var seats = a.Seats.ToDictionary(StringComparer.Ordinal);
            var changed = false;
            for (var i = 0; i < parties.Length; i++)
            {
                var p = parties[i];
                if (p.Organization is not { Parent: { } source, Defectors: 0 } wing || wing.Since.Year != date.Year ||
                    !p.Admitted || seats.GetValueOrDefault(source) < 3 || Draw("defect" + p.Id) > .52) continue;
                var transferred = Math.Clamp((int)(seats[source] * (.03 + .13 * Draw("defectors" + p.Id))), 1, seats[source] - 1);
                changed = true;
                seats[source] -= transferred;
                seats[p.Id] = seats.GetValueOrDefault(p.Id) + transferred;
                parties = parties.SetItem(i, p with { Organization = wing with { Defectors = transferred } });
                Record("Floor crossing", $"{transferred} members joined {p.Name}.", true);
            }
            // Even without a split a dissident can join an existing caucus.
            var sourceParty = parties.Where(p => p.Admitted && seats.GetValueOrDefault(p.Id) > 2)
                .MinBy(p => p.Cohesion);
            if (!changed && sourceParty is { Cohesion: < 72 } from &&
                Draw("crossing") < (72 - from.Cohesion) * .013)
            {
                var to = parties.Where(p => p.Admitted && p != from && seats.GetValueOrDefault(p.Id) > 0 &&
                    (Previous?.Trust(from.Id, p.Id) ?? 50) > 35).MinBy(p => p.Program.Distance(from.Program));
                if (to != null && to.Program.Distance(from.Program) < 28)
                {
                    seats[from.Id]--;
                    seats[to.Id]++;
                    changed = true;
                    Record("Floor crossing", $"One member moved from {from.Name} to {to.Name}.", true);
                }
            }
            if (changed) a = a with { Seats = seats };
        }
        if (country.ElectionLaw?.FormsGovernment != true || a.Cabinet is not { Count: > 0 } members ||
            state.ElectionCycle is not { EarlyElectionCalledOn: null } || state.NextElection.DayNumber - date.DayNumber < 96 ||
            pact.Months < 4 || a.ConfidenceLostOn != null) return a;

        var majority = a.Seats.Values.Sum() / 2 + 1;
        // In flexible parliamentary terms a minority cabinet may seek a
        // stronger mandate while ahead. Fixed terms still require a failed vote.
        if (country.ElectionLaw.TermIsMaximum && date.Month == 6 && pact.Months >= 18 &&
            state.NextElection > date.AddMonths(6) && a.Election.AddMonths(18) < date && a.Confidence == null)
        {
            var held = members.Sum(id => a.Seats.GetValueOrDefault(id));
            var polling = parties.Where(p => members.Contains(p.Id)).Sum(p => p.Poll);
            // Compare like with like. Party polls exclude the nonpartisan
            // mandates that the ballot model reserves (11 of 20 on Niue).
            var contested = a.Seats.Where(x => country.Assembly?.Parties.GetValueOrDefault(x.Key)?.Unaffiliated != true)
                .Sum(x => x.Value);
            var advantage = polling - 100d * held / Math.Max(1, contested);
            if (contested >= majority && (held < majority || pact.Disputes > 0) && advantage > 3 &&
                Draw("seek mandate") < Math.Min(.5, advantage * .035))
            {
                callEarly = true;
                return a;
            }
        }
        var stress = economy.Funding?.Stress ?? 0;
        var broken = pledges.Count(g => g.Term == pact.Term && g.Agreed && g.Status is "Missed" or "Blocked" &&
            g.Reason != "External shock");
        var sponsor = members[0];
        var unrest = members.Skip(1).OrderBy(id => Previous?.Trust(sponsor, id)).FirstOrDefault();
        var friction = 8 * pact.Disputes + 6 * broken + 25 * stress + 42 - state.GovernmentSupport;
        var veto = pledges.Any(g => g.Term == pact.Term && g.Sponsor == unrest && g.Reason == "Coalition veto");
        var exitPressure = friction + (veto ? 13 : 0) + 60 - (unrest == null ? 60 : Previous?.Trust(sponsor, unrest) ?? 50);
        var exit = unrest != null && exitPressure > 10 && Draw("coalition exit") < Math.Min(.5, exitPressure / 400);
        var budget = date.Month == 12 || pact.Budget == "Provisional";
        if (!budget && !exit && !(date.Month is 3 or 9 && friction > 32)) return a;
        var partners = members.Where(id => !exit || id != unrest).ToArray();
        var allies = partners.Concat(a.Confidence?.Parties ?? []).ToHashSet();
        var votes = 0;
        foreach (var p in parties)
        {
            var seats = a.Seats.GetValueOrDefault(p.Id);
            var loyal = allies.Contains(p.Id);
            var dissent = Math.Max(0, friction + 35 * Draw("whip" + p.Id) - p.Cohesion * .6);
            var defect = dissent / 160;
            if (loyal) votes += (int)Math.Round(seats * Math.Clamp(1 - defect, .4, 1));
            else if (p.Id != unrest && budget && (Previous?.Trust(sponsor, p.Id) ?? 50) > 58 && Draw("budget deal" + p.Id) < .55)
                votes += (int)Math.Round(seats * .25);
        }
        // Independents hold real seats, especially in island parliaments.
        // Do not turn every unaffiliated legislator into a permanent no vote.
        var independents = a.Seats.Where(x => country.Assembly?.Parties.GetValueOrDefault(x.Key)?.Unaffiliated == true)
            .Sum(x => x.Value);
        votes += (int)Math.Round(independents * Math.Clamp(.28 + .005 * state.GovernmentSupport +
            .002 * (prior?.Trust ?? 50) - .2 * stress + .18 * (Draw("independents") - .5), 0, 1));
        var approved = votes >= majority;
        var confidence = exit || !budget || !approved && pact.Budget == "Provisional";
        pact = pact with
        {
            Budget = budget ? approved ? "In force" : "Provisional" : pact.Budget,
            Disputes = Math.Clamp(pact.Disputes + (approved ? -1 : 1), 0, 9),
            ConfidenceVotes = confidence ? votes : pact.ConfidenceVotes,
            Partners = partners
        };
        if (budget) Record("Budget", $"{pact.Budget} · {votes}/{a.Seats.Values.Sum()}");
        if (exit)
        {
            Record("Coalition exit", $"{unrest} left the cabinet.", true);
            a = a with { Cabinet = partners };
        }
        if (!confidence) return a;
        Record("Confidence vote", $"{votes}/{a.Seats.Values.Sum()}", true);
        if (approved) return a;
        var eligible = parties.Where(p => p.Admitted && a.Seats.GetValueOrDefault(p.Id) > 0 && p.Id != sponsor)
            .OrderByDescending(p => a.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (eligible.Length > 0 && prior != null)
        {
            var offer = PoliticalBallots.Negotiate(prior with { Parties = parties }, a, [.. eligible.Select(p => p.Id)], majority);
            if (offer.Cabinet.Concat(offer.Confidence?.Parties ?? []).Sum(id => a.Seats[id]) >= majority)
            {
                var leader = eligible.First(p => p.Id == offer.Cabinet[0]);
                var dateOfOffice = date.AddDays(offer.Delay);
                var support = offer.Confidence is { } deal ? deal with { EffectiveOn = dateOfOffice } : null;
                return a with
                {
                    ConfidenceLostOn = date,
                    Confidence = null,
                    Pending = new(dateOfOffice,
                    offer.Cabinet, new(leader.Leader.Name, leader.Id, leader.Name), support, events[^1].Id)
                };
            }
        }
        callEarly = true;
        return a with
        {
            ConfidenceLostOn = date,
            Confidence = null,
            Pending = new(date.AddDays(7), [],
            new(null, "independent-caretaker", "Independent (technocratic)"), CauseId: events[^1].Id, Caretaker: true)
        };
    }

    private bool callEarly;
}
