using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FederalPolitics
{
    // One vote per sitting senator. State support and electoral distance can
    // split a state's two senators even when they share the party whip.
    internal static int SenateVotes(FederalCongress congress, ImmutableArray<Constituency> regions,
        ImmutableArray<PoliticalParty> parties, Bill bill, Func<PoliticalParty, double> position, int seed)
    {
        var states = regions.ToDictionary(r => r.Id);
        var votes = 0;
        foreach (var seat in congress.Senators)
        {
            var index = -1;
            for (var i = 0; i < parties.Length; i++)
                if (parties[i].Id == seat.Party) { index = i; break; }
            if (index < 0 || !states.TryGetValue(seat.State, out var state)) continue;
            var party = parties[index];
            var stance = position(party);
            var local = (state.Support[index] - party.Support) * (bill.Proposed.Year - seat.PollYear >= 4 ? .5 : .25);
            var whip = bill.Sponsor == party.Id ? .20 * party.Cohesion : bill.Amendment == party.Id ? 7 : -6;
            var draw = RandomEventCalendar.Sample(seed, bill.Proposed, "senate-" + bill.Title, seat.State + seat.Class);
            if (stance + local + whip + (draw - .5) * 55 >= 50) votes++;
        }
        return votes;
    }

    internal static string Assent(int house, int seats, int senate, int senators, bool opposed)
    {
        if (!opposed) return "Signed";
        return house * 3 >= 2 * seats && senate * 3 >= 2 * senators ? "Veto overridden" : "Vetoed";
    }

    internal static double Funding(FederalCongress? congress) => congress?.Appropriations switch
    {
        "Shutdown" => .88,
        "Continuing resolution" => .985,
        _ => 1
    };

    internal static FederalCongress Budget(FederalCongress congress, int house, int total, int senate,
        bool president, bool temporary)
    {
        var passed = house > total / 2 && senate > congress.Senators.Count / 2 &&
            Assent(house, total, senate, congress.Senators.Count, !president) != "Vetoed";
        return congress with
        {
            Appropriations = passed ? "Funded" : temporary ? "Continuing resolution" : "Shutdown",
            BudgetRounds = passed ? 0 : congress.BudgetRounds + 1,
            HouseBudgetVotes = house,
            SenateBudgetVotes = senate
        };
    }

    internal static FederalCongress Close(FederalCongress current, FederalCongress? prior, CountryDefinition definition,
        CountryState country, ImmutableArray<PoliticalParty> parties, ImmutableArray<Constituency> states, DateOnly date, int seed)
    {
        var result = ReferenceEquals(current, prior) ? current : current with
        {
            Appropriations = prior?.Appropriations ?? "Funded",
            BudgetRounds = prior?.BudgetRounds ?? 0,
            HouseBudgetVotes = prior?.HouseBudgetVotes,
            SenateBudgetVotes = prior?.SenateBudgetVotes,
            Primaries = prior?.Primaries,
            PrimaryMonth = prior?.PrimaryMonth
        };
        var cycle = country.ExecutiveCycle;
        if (cycle == null || country.Institutions?.Government?.Suspended == true) return result;
        if ((date.Month == (country.PublicAccounts?.Law.Start.Month ?? 10) || result.BudgetRounds > 0) && country.Assembly is { } chamber)
        {
            var executive = cycle.Officeholder.PartyId;
            var occupied = PoliticalBallots.Occupied(chamber);
            if (occupied == 0) return Budget(result, 0, 0, 0, false, false);
            var majority = chamber.Seats.Where(p => !AssemblyState.Vacant(p.Key)).MaxBy(p => p.Value).Key;
            var pressure = Math.Min(.42, result.BudgetRounds * .09);
            var stress = Math.Min(.3, (country.EconomyReport?.Funding?.Stress ?? 0) * .5);
            double Support(string party, string chamberId)
            {
                var cohesion = parties.FirstOrDefault(p => p.Id == party)?.Cohesion ?? 50;
                var loyal = party == majority ? .64 + .003 * cohesion : .32 - .002 * cohesion;
                return Math.Clamp(loyal + pressure - stress +
                    .26 * (RandomEventCalendar.Sample(seed, date, chamberId, party) - .5), 0, 1);
            }
            var house = chamber.Seats.Sum(p => AssemblyState.Vacant(p.Key) ? 0 :
                (int)Math.Round(p.Value * Support(p.Key, "appropriations-house")));
            var backing = new Dictionary<string, double>(StringComparer.Ordinal);
            var senate = 0;
            foreach (var member in current.Senators)
            {
                if (AssemblyState.Vacant(member.Party)) continue;
                if (!backing.TryGetValue(member.Party, out var support))
                    backing[member.Party] = support = Support(member.Party, "appropriations-senate");
                if (RandomEventCalendar.Sample(seed, date, "appropriations-senator",
                        member.State + member.Class) < support) senate++;
            }
            var signed = majority == executive || RandomEventCalendar.Sample(seed, date, "budget-assent", country.Id) < .48 + pressure;
            var temporary = RandomEventCalendar.Sample(seed, date, "interim-budget", country.Id) < .84 - stress + pressure / 3;
            result = Budget(result, house, occupied, senate, signed, temporary);
        }
        // The live first contest needs nominations too. Only an explicit
        // opening ballot in the reference experiment can skip this round.
        if (definition.Assembly?.Map?.Federal is not { } plan || definition.ExecutiveElectionLaw is not { } law ||
            (country.Institutions?.Government?.Charter ?? definition.Charter)?.Head != HeadSelection.Electors ||
            cycle.NextElection.Year != date.Year || date.Month is < 2 or > 6 ||
            cycle.NextElection == law.FirstElection &&
                definition.CompetitiveElections?.Presidency?.Ballots.ContainsKey(date.Year) == true ||
            result.PrimaryMonth is { } counted && counted.Year == date.Year && counted.Month >= date.Month) return result;
        var rules = law.RulesFor(cycle.NextElection, cycle.NextElection);
        List<PrimaryCandidate> candidates = [];
        for (var j = 0; j < parties.Length; j++)
        {
            var party = parties[j];
            if (!party.Admitted || party.Id == country.Institutions?.Government?.SuppressedParty) continue;
            var previous = result.Primaries?.Where(p => p.Party == party.Id).ToArray() ?? [];
            var field = previous.Where(p => p.Year == date.Year).ToList();
            if (field.Count == 0)
            {
                var incumbent = cycle.Officeholder;
                if (!incumbent.Acting && incumbent.PartyId == party.Id && incumbent.Name is { } name &&
                    rules.CanStand(cycle, name) && ExecutiveCalendar.IsLivingCandidate(cycle, name))
                    field.Add(new(date.Year, party.Id, name, "President", null, 0, 0, 1));
                var returning = previous.Where(p => p.Name != incumbent.Name && p.Office != "President" &&
                    rules.CanStand(cycle, p.Name) && cycle.DeceasedOfficeholders?.Contains(p.Name) != true)
                    .MaxBy(p => p.Delegates);
                if (returning != null && returning.Campaigns < 3)
                    field.Add(returning with { Year = date.Year, Delegates = 0, States = 0, Campaigns = returning.Campaigns + 1 });
                var homes = states.Where(r => current.Districts.ContainsKey(r.Id))
                    .OrderByDescending(r => RandomEventCalendar.Sample(seed, new(date.Year, 1, 1), party.Id, r.Id));
                foreach (var home in homes)
                {
                    if (field.Count >= 3) break;
                    var office = current.Senators.Any(s => s.Party == party.Id && s.State == home.Id) ? "Senator" : "Governor";
                    // An opaque identity is sufficient for repeat campaigns and term limits.
                    var candidate = FormattableString.Invariant($"primary/{date.Year}/{party.Id}/{home.Id}");
                    if (field.Any(p => p.Name == candidate) || candidates.Any(p => p.Name == candidate) ||
                        !rules.CanStand(cycle, candidate) || cycle.DeceasedOfficeholders?.Contains(candidate) == true) continue;
                    field.Add(new(date.Year, party.Id, candidate, office, home.Id, 0, 0, 1));
                }
            }
            if (field.Count == 0) continue;
            foreach (var region in states)
            {
                if (!current.Districts.ContainsKey(region.Id) && current.SeparateElectors?.ContainsKey(region.Id) != true) continue;
                var slot = 2 + (int)(5 * RandomEventCalendar.Sample(seed, new(date.Year, 1, 1), "primary-month", region.Id));
                if (slot != date.Month) continue;
                var support = region.Support[j] - party.Support;
                double Score(PrimaryCandidate p) => (p.Home == region.Id ? 20 : 0) + 3 * (p.Campaigns - 1) +
                    (p.Office == "President" ? 9 + .32 * (country.GovernmentSupport - 45) :
                        p.Office == "Governor" ? -.15 * support : .15 * support) +
                    34 * RandomEventCalendar.Sample(seed, date, "primary-" + p.Name, region.Id);
                var best = field.MaxBy(Score)!;
                field[field.IndexOf(best)] = best with
                {
                    States = best.States + 1,
                    Delegates = best.Delegates + plan.States[region.Id].Electors(current.Districts.GetValueOrDefault(region.Id))
                };
            }
            candidates.AddRange(field);
        }
        return result with { Primaries = candidates, PrimaryMonth = new(date.Year, date.Month, 1) };
    }
}
