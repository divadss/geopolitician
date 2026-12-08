using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ParliamentaryCalendar
{
    public static ParliamentaryOffices? Initialize(ParliamentaryProfile? profile) =>
        profile is null ? null : new(new(profile.HeadOfGovernment.Holder, profile.HeadOfGovernment.InOfficeSince),
            new(profile.HeadOfState.Holder, profile.HeadOfState.InOfficeSince));

    public static CountryState AppointHeadOfGovernment(CountryState state, CountryDefinition definition, DateOnly date,
        string? nominee, bool retained)
    {
        var offices = state.ParliamentaryOffices;
        var outgoing = offices?.HeadOfGovernment ?? state.NationalOffice;
        if (outgoing is null || (retained && (nominee is null || nominee == outgoing.Name))) return state;

        var title = definition.ParliamentaryProfile?.HeadOfGovernment.Title ?? definition.Leadership?.Opening.Title ?? "Head of government";
        var incoming = new ParliamentaryOfficeholder(nominee ?? definition.Leadership?.NameFor(date, title, outgoing.Name), date);
        return offices is null ? state with { NationalOffice = incoming } : state with { ParliamentaryOffices = offices with { HeadOfGovernment = incoming } };
    }

    public static bool IsDue(CountryState state, CountryDefinition definition, DateOnly date) =>
        state.ParliamentaryOffices is { } offices && date < DateOnly.MaxValue &&
        date == NextHeadOfStateTerm(offices, definition.ParliamentaryProfile);

    public static CountryState RestoreHeadOfState(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (state.ParliamentaryOffices is not { } offices) return state;

        var profile = definition.ParliamentaryProfile;
        if (definition.Leadership is { } leadership && profile is not null)
        {
            if (offices.HeadOfGovernment.Name is null)
            {
                var government = offices.HeadOfGovernment;
                offices = offices with
                {
                    HeadOfGovernment = government with { Name = leadership.NameFor(government.InOfficeSince, profile.HeadOfGovernment.Title) },
                };
            }
            if (offices.HeadOfState.Name is null)
            {
                var headOfState = offices.HeadOfState;
                offices = offices with
                {
                    HeadOfState = headOfState with { Name = leadership.NameFor(headOfState.InOfficeSince, profile.HeadOfState.Title) },
                };
            }
        }

        var term = NextHeadOfStateTerm(offices, profile);
        while (term <= date && term < DateOnly.MaxValue)
        {
            offices = BeginHeadOfStateTerm(offices, definition, term);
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
        return state with { ParliamentaryOffices = BeginHeadOfStateTerm(offices, definition, date) };
    }

    private static DateOnly NextHeadOfStateTerm(ParliamentaryOffices offices, ParliamentaryProfile? profile) =>
        profile?.HeadOfStateTermYears is { } years
            ? ElectionCalendar.AddYears(offices.HeadOfState.InOfficeSince, years)
            : DateOnly.MaxValue;

    private static ParliamentaryOffices BeginHeadOfStateTerm(ParliamentaryOffices offices, CountryDefinition definition, DateOnly date) =>
        offices with
        {
            HeadOfState = new(definition.Leadership?.NameFor(date, definition.ParliamentaryProfile!.HeadOfState.Title, offices.HeadOfState.Name), date),
        };
}
