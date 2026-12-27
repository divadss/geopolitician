using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Dated electoral returns, votes of no confidence and later constitutional
// amendments belong to the comparison data. Remove them once, before the
// agenda, electorates and public projections are built from the same world.
internal static class PoliticalOpening
{
    internal static CountryDefinition Prepare(CountryDefinition country, DateOnly start)
    {
        var assembly = country.Assembly;
        if (assembly?.Opening.Date > start)
        {
            // A chamber which has not even been elected is not a scheduled
            // opening sitting. Its formation requires a domestic transition.
            assembly = null;
        }
        else if (assembly != null)
        {
            assembly = assembly with
            {
                Results = FrozenDictionary<int, AssemblyBaseline>.Empty,
                EarlyElectionMotions = null,
                NoConfidenceMotions = null,
                ConfidenceWithdrawals = null,
                PollReviews = null,
                ChamberTransitions = null,
                Caucuses = assembly.Caucuses?.Since <= start ? assembly.Caucuses : null
            };
        }

        // A certified transfer or unfinished runoff at the start is an
        // existing mandate. Do not lose either when discarding later ballots.
        var law = country.ElectionLaw;
        var executive = country.ExecutiveElectionLaw;
        var legislature = law == null || law.PreviousElection > start ? null : law with
        {
            ObservedFollowingPolls = null,
            Amendments = Enacted(law.Amendments, start, static a => a.AdoptedOn ?? a.EffectiveDate)
        };
        return country with
        {
            Assembly = assembly,
            ElectionLaw = legislature,
            ExecutiveElectionLaw = executive == null ? null : executive with
            {
                Amendments = Enacted(executive.Amendments, start, static a => a.AdoptedOn ?? a.EffectiveDate)
            },
            CompetitiveElections = country.CompetitiveElections is { } candidates ? new(
                Opening(candidates.Legislature), Opening(candidates.Presidency)) : null,
            Leadership = country.Leadership is { Appointments: not null } office
                ? office with { Appointments = null } : country.Leadership,
            ParliamentaryProfile = country.ParliamentaryProfile is { Successions: not null } parliament
                ? parliament with { Successions = null } : country.ParliamentaryProfile
        };
    }

    private static ElectionRoster? Opening(ElectionRoster? roster) =>
        roster == null ? null : roster with { Ballots = FrozenDictionary<int, ElectionCandidate[]>.Empty };

    private static T[]? Enacted<T>(IReadOnlyList<T>? changes, DateOnly start, Func<T, DateOnly> adopted) =>
        changes?.Where(change => adopted(change) <= start).ToArray() is { Length: > 0 } known ? known : null;
}
