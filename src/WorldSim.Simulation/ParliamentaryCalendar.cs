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
        var key = nominee ?? definition.Leadership?.NameFor(date, title, outgoing.Name) ??
            LeadershipProfile.OfficeKey(date, title, outgoing.Name);
        var incoming = new ParliamentaryOfficeholder(key, date);
        return offices is null ? state with { NationalOffice = incoming } : state with { ParliamentaryOffices = offices with { HeadOfGovernment = incoming } };
    }

    public static bool IsDue(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (date == DateOnly.MaxValue) return false;
        if (definition.Leadership?.Appointments is { } appointments)
            foreach (var appointment in appointments)
                if (appointment.Date == date) return true;
        if (state.ParliamentaryOffices is not { } offices) return false;
        if (date == NextHeadOfStateTerm(offices, definition.ParliamentaryProfile)) return true;
        if (definition.ParliamentaryProfile?.Successions is { } successions)
            foreach (var succession in successions)
                if (succession.Date == date) return true;
        return false;
    }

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
        if (definition.Leadership is { Appointments: { } appointments } leadership)
        {
            foreach (var appointment in appointments)
            {
                if (appointment.Date != date) continue;
                const string appointed = "executive_appointed";
                events?.Add(new(ElectionCalendar.EventId(date, appointed, definition.Id), appointed, date, definition.Id, null,
                    "Executive takes office", $"The {appointment.Authority} selected a new {leadership.Opening.Title}.", null));
                return state with
                {
                    NationalOffice = new(leadership.NameFor(date, leadership.Opening.Title, state.NationalOffice?.Name), date, appointment.Affiliation),
                };
            }
        }

        if (state.ParliamentaryOffices is not { } offices || definition.ParliamentaryProfile is not { } profile ||
            !IsDue(state, definition, date))
        {
            return state;
        }

        var succession = profile.Successions?.FirstOrDefault(candidate => candidate.Date == date);
        var type = succession is null ? "head_of_state_term_started" : "head_of_state_succeeded";
        events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
            succession is null ? "New head of state term" : "Head of state succeeds to office",
            succession is null ? $"A new term began for the office of {profile.HeadOfState.Title}." :
                $"{profile.HeadOfState.Title} changed through {succession.Procedure}.", null));
        return state with { ParliamentaryOffices = BeginHeadOfStateTerm(offices, definition, date) };
    }

    internal static DateOnly NextHeadOfStateTerm(ParliamentaryOffices offices, ParliamentaryProfile? profile) =>
        profile?.HeadOfStateTermYears is { } years
            ? ElectionCalendar.AddYears(offices.HeadOfState.InOfficeSince, years)
            : DateOnly.MaxValue;

    private static ParliamentaryOffices BeginHeadOfStateTerm(ParliamentaryOffices offices, CountryDefinition definition, DateOnly date)
    {
        var title = definition.ParliamentaryProfile!.HeadOfState.Title;
        var previous = offices.HeadOfState.Name;
        var key = definition.Leadership?.NameFor(date, title, previous) ?? LeadershipProfile.OfficeKey(date, title, previous);
        return offices with { HeadOfState = new(key, date) };
    }
}
