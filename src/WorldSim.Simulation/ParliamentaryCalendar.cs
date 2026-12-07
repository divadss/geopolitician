using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ParliamentaryCalendar
{
    public static ParliamentaryOffices? Initialize(ParliamentaryProfile? profile) =>
        profile is null ? null : new(new(profile.HeadOfGovernment.Holder, profile.HeadOfGovernment.InOfficeSince),
            new(profile.HeadOfState.Holder, profile.HeadOfState.InOfficeSince));

    public static bool IsDue(CountryState state, CountryDefinition definition, DateOnly date) =>
        state.ParliamentaryOffices is { } offices && date < DateOnly.MaxValue &&
        date == NextHeadOfStateTerm(offices, definition.ParliamentaryProfile);

    public static CountryState RestoreHeadOfState(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (state.ParliamentaryOffices is not { } offices) return state;

        var term = NextHeadOfStateTerm(offices, definition.ParliamentaryProfile);
        while (term <= date && term < DateOnly.MaxValue)
        {
            offices = BeginHeadOfStateTerm(offices, term);
            term = NextHeadOfStateTerm(offices, definition.ParliamentaryProfile);
        }

        return ReferenceEquals(state.ParliamentaryOffices, offices) ? state : state with { ParliamentaryOffices = offices };
    }

    public static CountryState AdvanceHeadOfState(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (state.ParliamentaryOffices is not { } offices || definition.ParliamentaryProfile is not { } profile ||
            !IsDue(state, definition, date))
        {
            return state;
        }

        const string type = "head_of_state_term_started";
        events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
            "New head of state term", $"A new term began for the office of {profile.HeadOfState.Title}.", null));
        return state with { ParliamentaryOffices = BeginHeadOfStateTerm(offices, date) };
    }

    private static DateOnly NextHeadOfStateTerm(ParliamentaryOffices offices, ParliamentaryProfile? profile) =>
        profile?.HeadOfStateTermYears is { } years
            ? ElectionCalendar.AddYears(offices.HeadOfState.InOfficeSince, years)
            : DateOnly.MaxValue;

    private static ParliamentaryOffices BeginHeadOfStateTerm(ParliamentaryOffices offices, DateOnly date) =>
        offices with { HeadOfState = new(null, date) };
}
