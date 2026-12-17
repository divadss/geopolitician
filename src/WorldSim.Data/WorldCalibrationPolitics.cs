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
        return new(property, violence, fraud, corruption, reporting, recording, 55 + 95 * resources, capacity,
            IntentionalHomicideRate(nation.Country.Id));
    }

    // WDI VC.IHR.PSRC.P5 (UNODC), m2-institutions-safety. Equal weight for each
    // available year to damp annual noise in small populations. Missing is unknown.
    private static double? IntentionalHomicideRate(string country) => country switch
    {
        // 1999 and 2000
        "BRN" => (1.25230306360291 + 1.22540009313041) / 2,
        "DMA" => (10.1641510392844 + 2.91923924625243) / 2,
        "KNA" => (13.4526131701083 + 6.63020056356705) / 2,
        "LCA" => (10.2104631721356 + 14.500428708327) / 2,
        "PSX" => (1.76687000941022 + 1.33257503468264) / 2,
        "VCT" => (12.3493816488189 + 17.614161786076) / 2,
        // 1999 only
        "LIE" => 3.05558101873071,
        // 2000 only
        "ZAF" => 46.13683,
        "SWZ" => 12.29099,
        "NAM" => 20.89465,
        "ZMB" => 7.95597,
        "BRA" => 26.07485,
        "ATG" => 6.67449807774455,
        "BHS" => 22.8511433291645,
        "BLZ" => 17.026648781764,
        "GRD" => 13.9598514671804,
        "KIR" => 3.38550776974033,
        "TON" => .973923206155195,
        _ => null
    };

    private CountryDefinition Politics(CountryDefinition country)
    {
        var representative = country.Regime is "Liberal democracy" or "Electoral democracy" or "Electoral autocracy"
            or "Parliamentary democracy" or "Federal democracy";
        var law = country.ExecutiveElectionLaw ?? (representative ? EstimatedPresidency(country) : null);
        if (country.Id == "BRA" && law != null) law = law with { RunoffDelayDays = 21 };
        if (country.Id == "CHE" && country.ElectionLaw is { } election)
            country = country with
            {
                ElectionLaw = election with
                { PollingMonth = 10, PollingWeekday = DayOfWeek.Sunday, PollingWeek = 3, PollingStartDay = 1 }
            };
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
        // The short transitional term precedes the first six-year term under the 1999 constitution.
        if (country.Id == "VEN")
            return new(opening.Title, 6, 2, new(1998, 12, 6), new(2000, 7, 30), new(2000, 8, 19),
                DayOfWeek.Sunday, 5, new(opening.Holder, opening.InOfficeSince, 0, "VE8", "Fifth Republic Movement"),
                estimate, estimate, estimate, opening.Source, ProjectByAnniversary: true, Estimated: true);
        // The incumbent may have taken office long before the most recent vote.
        // Store the mandate and the poll separately from original accession.
        (DateOnly Previous, DateOnly Mandate, DateOnly Poll, DateOnly Swearing, int Terms)? dates = country.Id switch
        {
            "UGA" => (new(1996, 5, 9), new(1996, 5, 12), new(2001, 3, 12), new(2001, 5, 12), 1),
            "KEN" => (new(1997, 12, 29), new(1998, 1, 5), new(2002, 12, 27), new(2002, 12, 30), 2),
            "TZA" => (new(1995, 10, 29), new(1995, 11, 23), new(2000, 10, 29), new(2000, 11, 9), 1),
            "MWI" => (new(1999, 6, 15), new(1999, 6, 21), new(2004, 5, 20), new(2004, 5, 24), 2),
            "ZMB" => (new(1996, 11, 18), new(1996, 11, 21), new(2001, 12, 27), new(2002, 1, 2), 2),
            _ => null
        };
        if (dates is { } vote)
            return new(opening.Title, termYears, 2, vote.Previous, vote.Poll, vote.Swearing,
                vote.Poll.DayOfWeek, 1, new(opening.Holder, vote.Mandate, vote.Terms), estimate, estimate, estimate,
                opening.Source, ProjectByAnniversary: true,
                RunoffDelayDays: country.Id == "UGA" ? 21 : null, Estimated: true);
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
