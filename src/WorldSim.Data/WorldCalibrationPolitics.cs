using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private static SafetyCalibration Safety(Nation nation)
    {
        var institution = nation.Country.Institutions ?? InstitutionProfiles.Opening(nation.Country);
        var courts = Math.Clamp(institution.Practice.Axes.Economic.Contracts / 100, 0, 1);
        var resources = nation.Prosperity;
        var property = 1_650 + 900 * resources;
        var violence = 620 - 360 * courts;
        var fraud = 110 + 270 * resources;
        var corruption = 140 - 100 * courts;
        var reporting = .30 + .33 * courts;
        var recording = .70 + .24 * courts;
        // Size estimated courts against the same case pipeline as PublicSafetyModel.
        // Leave authored pilot capacities unchanged. A normal budget staffs 87.5%
        // of nominal slots and non-police cases consume another 10% of slots.
        var clearance = .25 + .005 * (nation.Country.Opening?.GovernmentSupport ?? 50);
        var recorded = (property + violence + fraud + corruption) * reporting * recording;
        var referrals = recorded * clearance * .55;
        var capacity = referrals * (.98 + .24 * courts + .10 * resources) / (.875 - .10);
        return new(property, violence, fraud, corruption, reporting, recording, 55 + 95 * resources, capacity);
    }

    private CountryDefinition Politics(CountryDefinition country)
    {
        var representative = country.Regime is "Liberal democracy" or "Electoral democracy" or "Electoral autocracy"
            or "Parliamentary democracy" or "Federal democracy";
        var law = country.ExecutiveElectionLaw ?? (representative ? EstimatedPresidency(country) : null);
        return country with { ModeledPolitics = representative, ExecutiveElectionLaw = law };
    }

    private ExecutiveElectionLaw? EstimatedPresidency(CountryDefinition country)
    {
        if (country.Leadership is not { Opening.Title: "President", ChangesWithCabinet: false, Appointments: null } leadership ||
            country.ElectionLaw?.FormsGovernment == true || country.ParliamentaryProfile is not null ||
            country.Id is "ARE" or "BOL" or "BWA" or "DMA" or "FSM" or "GUY" or "IDN" or "MHL" or "MDA" or "NRU" or
                "SUR" or "TUR" or "ZAF")
            return null;

        const int termYears = 5;
        const string estimate = "Scenario estimate";
        var opening = leadership.Opening;
        if (opening.InOfficeSince <= DateOnly.MinValue.AddDays(50) || opening.InOfficeSince > _world.Start ||
            !Uri.TryCreate(opening.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps)
            return null;
        var election = opening.InOfficeSince.AddDays(-50);
        while (election <= _world.Start) election = election.AddYears(termYears);
        if (election.Month == 2 && election.Day == 29) election = election.AddDays(-1);
        var inauguration = election.AddDays(50);
        if (inauguration.Month == 2 && inauguration.Day == 29) inauguration = inauguration.AddDays(1);
        return new(opening.Title, termYears, 2, opening.InOfficeSince.AddDays(-50), election, inauguration,
            election.DayOfWeek, 1, new(opening.Holder, opening.InOfficeSince, 1), estimate, estimate, estimate,
            opening.Source, ProjectByAnniversary: true,
            RunoffDelayDays: country.Id is "HND" or "KOR" or "MEX" or "PAN" or "PHL" or "TWN" or "VEN" ? null : 21,
            Estimated: true);
    }
}
