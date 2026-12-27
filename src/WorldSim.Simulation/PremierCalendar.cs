using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A directly elected premier has a personal mandate, but still needs a
// workable chamber. A party congress cannot confer or transfer that mandate.
internal static class PremierCalendar
{
    internal static DirectPremierLaw? Law(CountryState country, CountryDefinition definition)
    {
        var g = country.Institutions?.Government;
        if (g is { Suspended: true } or { Level: RegimeState.Closed } ||
            country.ElectionCycle?.SuspendedOn != null) return null;
        var charter = g?.Charter ?? (g?.NewConstitution == true ? null : definition.Charter);
        return charter?.Executive == ExecutiveModel.Parliamentary ? charter.Representation?.Premier : null;
    }

    private static DateOnly After(DateOnly date, int days) =>
        date.DayNumber + days >= DateOnly.MaxValue.DayNumber ? DateOnly.MaxValue : date.AddDays(days);

    internal static DateOnly SpecialDate(DateOnly cause, DirectPremierLaw law)
    {
        var last = After(cause, law.SpecialDays - 1);
        if (last == DateOnly.MaxValue) return last;
        return last.AddDays(-((int)last.DayOfWeek - (int)law.Day + 7) % 7);
    }

    internal static AssemblyState Concurrent(CountryState state, AssemblyState chamber, DateOnly poll, string cause) =>
        chamber with
        {
            Premier = new(poll, PremierStage.Poll, ElectionCalendar.EventId(poll, cause, state.Id),
                Failed: state.Assembly?.Premier?.Failed, Failures: state.Assembly?.Premier?.Failures ?? 0),
            Pending = null
        };

    internal static CountryState Review(CountryState c, CountryDefinition definition, DateOnly date, double draw,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Assembly is not
            {
                Premier: null, Provisional: false, Pending: null, Caretaker: false,
                Constituent: false, Cabinet.Count: > 0
            } a || c.Politics is not { } life ||
            c.ElectionCycle is not { EarlyElectionCalledOn: null, RerunOrderedOn: null, ReviewOn: null } ||
            c.NextElection <= date || Law(c, definition) is not { } law) return c;
        var lead = a.Cabinet[0];
        var vacancy = a.Seats.GetValueOrDefault(lead) == 0 || life.Power.Leader.Health < 8;
        var stress = life.PartiesDetail?.Pact.Disputes ?? 0;
        var backing = 0;
        foreach (var (id, count) in a.Seats)
            if (a.Cabinet.Contains(id) || a.Confidence?.Backs(id, date) == true) backing += count;
        if (!vacancy && (c.GovernmentSupport >= 35 || stress < 2 ||
            backing * 2 > PoliticalBallots.Occupied(a) ||
            draw >= Math.Min(.45, .012 * (35 - c.GovernmentSupport) + .022 * stress))) return c;
        return Call(c, date, events, law, vacancy ? "Vacancy in the premiership" : "Prime minister resigns");
    }

    internal static CountryState FailedNomination(CountryState c, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events, string cause, string? failed)
    {
        if (c.NextElection <= date || Law(c, definition) is not { } law) return c;
        return Call(c, date, events, law, "Repeat election of the prime minister", cause, failed, 1);
    }

    private static CountryState Call(CountryState c, DateOnly date, ImmutableArray<WorldEvent>.Builder? events,
        DirectPremierLaw law, string reason, string? cause = null, string? failed = null, int failures = 0)
    {
        var due = SpecialDate(date, law);
        var ordinary = c.NextElection;
        if (ordinary < due) due = ordinary;
        var distance = (ordinary.Year - due.Year) * 12 + ordinary.Month - due.Month;
        var jointly = distance < law.ConcurrentMonths || distance == law.ConcurrentMonths &&
            ordinary <= due.AddMonths(distance);
        var key = jointly ? "early_election_called" : "premier_election_called";
        var id = ElectionCalendar.EventId(date, key, c.Id);
        events?.Add(new(id, key, date, c.Id, null, reason, jointly ?
            "The legislature and prime minister will be elected together." :
            "The legislature retains its mandate pending a separate vote for prime minister.", cause));
        return c with
        {
            Assembly = c.Assembly! with
            {
                Premier = new(due, PremierStage.Poll, id, Failed: failed, Failures: failures),
                Caretaker = true,
                Confidence = null,
                Pending = null
            },
            NextElection = jointly ? due : ordinary,
            ElectionCycle = jointly && c.ElectionCycle != null ? c.ElectionCycle.Call(date, c.NextElection, c.Institutions?.Government?.Charter) : c.ElectionCycle
        };
    }

    internal static CountryState Advance(CountryState c, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Assembly is not { Premier: { } race } house || date != race.Due || date == DateOnly.MaxValue) return c;
        if (house.Provisional || c.Politics == null || Law(c, definition) is not { } law)
            return c with { Assembly = house with { Premier = null } };
        if (race.Stage == PremierStage.Formation)
        {
            var failures = race.Failed == race.First && race.Failures == 1 ? 2 : 1;
            var id = ElectionCalendar.EventId(date, "premier_formation_failed", c.Id);
            events?.Add(new(id, "premier_formation_failed", date, c.Id, null, "Government formation failed",
                "The premier-elect could not present a cabinet within the constitutional period.", race.Cause));
            if (failures == 2 && Repeal(c, date, id, events) is { } amended) return amended;
            return Call(c, date, events, law, "Repeat election of the prime minister", id, race.First, failures);
        }

        var life = c.Politics;
        var incumbent = house.Cabinet is { Count: > 0 } cabinet ? cabinet[0] : null;
        var voters = house.Ballots?.Sum(b => (double)b.Eligible) ?? life.Regions.Sum(x => (double)x.Eligible);
        var qualified = life.Parties.Where(p => p.Admitted && house.Seats.GetValueOrDefault(p.Id) > 0 &&
            p.Id != c.Institutions?.Government?.SuppressedParty).ToArray();
        // Representatives or a citizen petition can put an alternative on the ballot.
        // Assume one in five declared supporters signs a nomination.
        bool Eligible(PoliticalParty p) => house.Seats[p.Id] >= law.Sponsors ||
            voters * p.Support / 500 >= law.Signatures;
        var runoff = race.Stage == PremierStage.Runoff;
        var candidates = qualified.Where(p => runoff ? p.Id == race.First || p.Id == race.Second :
            Eligible(p) || p.Id == incumbent).ToArray();
        if (candidates.Length == 0) return Call(c, date, events, law, "No eligible nomination", race.Cause);
        var isIncumbent = candidates.Any(p => p.Id == incumbent);
        double Weight(PoliticalParty p)
        {
            // A second consecutive failure bars that nominee for one ballot,
            // not the entire party. A fresh nominee receives no personal bonus.
            var replacement = race.Failures == 2 && p.Id == race.Failed;
            var appeal = replacement ? 50 : p.Leader.Appeal;
            var confidence = p.Id == incumbent && !replacement ? c.GovernmentSupport :
                isIncumbent ? 100 - c.GovernmentSupport : p.Credibility;
            var standing = .55 * p.Poll + .45 * p.Support;
            return Math.Max(.001, standing) * (.8 + .004 * appeal) * (.25 + .015 * confidence);
        }
        var shares = candidates.Select(Weight).ToArray();
        foreach (var voter in qualified)
        {
            if (candidates.Contains(voter)) continue;
            var nearest = 0;
            var best = double.MaxValue;
            for (var i = 0; i < candidates.Length; i++)
            {
                var distance = voter.Program.Distance(candidates[i].Program);
                if (distance < best) { best = distance; nearest = i; }
            }
            shares[nearest] += (.55 * voter.Poll + .45 * voter.Support) * Math.Clamp(.9 - best / 100, .25, .9);
        }
        var order = Enumerable.Range(0, shares.Length).OrderByDescending(i => shares[i])
            .ThenBy(i => candidates[i].Id, StringComparer.Ordinal).ToArray();
        var winner = candidates[order[0]];
        var percent = candidates.Length == 1
            ? .65 * (winner.Id == incumbent ? c.GovernmentSupport : winner.Credibility) + .35 * life.Trust
            : shares[order[0]] * 100 / shares.Sum();
        if (candidates.Length == 1 && percent <= 50)
            return Call(c, date, events, law, "Voters rejected the sole nominee", race.Cause);
        if (candidates.Length > 1 && percent <= 50 && !runoff)
        {
            var id = ElectionCalendar.EventId(date, "premier_runoff", c.Id);
            var first = After(date, law.RunoffDays + 1);
            var due = After(first, ((int)law.Day - (int)first.DayOfWeek + 7) % 7);
            events?.Add(new(id, "premier_runoff", date, c.Id, null, "Prime ministerial runoff",
                "No candidate secured an absolute majority.", race.Cause));
            return c with
            {
                Assembly = house with
                {
                    Premier = race with
                    {
                        Cause = id,
                        Due = due,
                        Stage = PremierStage.Runoff,
                        First = winner.Id,
                        Second = candidates[order[1]].Id
                    }
                }
            };
        }

        var elected = ElectionCalendar.EventId(date, "premier_election", c.Id);
        var fresh = race.Failures == 2 && race.Failed == winner.Id;
        var nominee = new ElectionCandidate(fresh ? null : winner.Leader.Name, winner.Id, winner.Name);
        events?.Add(new(elected, "premier_election", date, c.Id, null, "Direct election of the prime minister",
            FormattableString.Invariant($"{winner.Name} · {percent:F1}%"), race.Cause, nominee));
        var majority = PoliticalBallots.Occupied(house) / 2 + 1;
        var ranked = qualified.OrderByDescending(p => house.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal);
        var charter = c.Institutions?.Government?.Charter ?? definition.Charter;
        var proposal = PoliticalBallots.Negotiate(life, house, [.. ranked.Select(p => p.Id)], majority,
            charter?.Procedure.Investiture ?? InvestitureRule.Absolute, PoliticalBallots.IndependentSeats(definition.Assembly, house), winner.Id);
        if (!proposal.Supported(majority, charter) || proposal.Delay > law.FormationDays)
            return c with
            {
                Assembly = house with
                {
                    Caretaker = true,
                    Premier = race with
                    {
                        Cause = elected,
                        Stage = PremierStage.Formation,
                        First = winner.Id,
                        Second = null,
                        Due = After(date, law.FormationDays)
                    }
                }
            };
        var appointment = After(date, proposal.Delay);
        return c with
        {
            Assembly = house with
            {
                Premier = null,
                Pending = new(appointment, proposal.Cabinet, nominee,
                    proposal.Confidence is { } deal ? deal with { EffectiveOn = appointment } : null, elected)
                { Negotiated = true, Division = proposal.Ballot(appointment) }
            }
        };
    }

    private static CountryState? Repeal(CountryState c, DateOnly date, string cause, ImmutableArray<WorldEvent>.Builder? events)
    {
        var g = c.Institutions?.Government;
        if (g?.Charter is not { Representation.Premier: not null } rules ||
            g.Emergency?.Applies(date) == true || c.Assembly is not { } a || c.Politics is not { } life) return null;
        var yes = life.Parties.Where(p => p.Admitted && p.Id != a.Premier?.First &&
            p.Program.Liberties >= 42 && p.Cohesion >= 45).Sum(p => a.Seats.GetValueOrDefault(p.Id));
        if (yes * 2 <= PoliticalBallots.Occupied(a)) return null;
        var amended = rules with { Representation = rules.Representation with { Premier = null } };
        events?.Add(new(ElectionCalendar.EventId(date, "premier_law_changed", c.Id), "premier_law_changed", date, c.Id, null,
            "Parliament restores indirect cabinet selection", "A majority repealed direct election after repeated failed formations.", cause));
        return c with
        {
            Assembly = a with { Premier = null, ConfidenceLostOn = date, Caretaker = true },
            Institutions = c.Institutions! with { Government = g with { Charter = amended } }
        };
    }
}
