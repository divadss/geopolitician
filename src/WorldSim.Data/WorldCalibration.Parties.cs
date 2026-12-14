using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    // The opening return reports two electoral alliances. Allocate their seats once to the
    // main constituent groups active in 2000, retaining the original keys for old snapshots.
    private static CountryDefinition PartyGroups(CountryDefinition country)
    {
        if (country.Id != "ITA" || country.Assembly is not { } chamber ||
            chamber.Opening.Seats.GetValueOrDefault("IT670") != 285 ||
            chamber.Opening.Seats.GetValueOrDefault("IT660") != 246) return country;
        var parties = chamber.Parties.ToDictionary();
        var seats = chamber.Opening.Seats.ToDictionary();
        var estimates = country.PoliticalBaseline?.Parties.ToDictionary() ?? new();
        seats.Remove("IT670");
        seats.Remove("IT660");
        void Add(string id, string name, int count, int family, double market, double progress, double welfare,
            double openness, double devolution, double liberties, double secularism)
        {
            parties[id] = new(name, family, Platform: new(new(2000, 1, 1), new(2001, 1, 1), market, progress));
            seats[id] = count;
            estimates[id] = new(market, progress, welfare, openness, devolution, liberties, secularism, Inferred: true);
        }
        Add("IT-DS", "Democratici di Sinistra", 170, 30, 47, 70, 77, 73, 55, 80, 78);
        Add("IT-PPI", "Partito Popolare Italiano", 82, 50, 55, 50, 68, 70, 58, 73, 42);
        Add("IT-VERDI", "Federazione dei Verdi", 33, 10, 42, 79, 74, 73, 64, 85, 82);
        Add("IT-FI", "Forza Italia", 123, 60, 82, 44, 44, 60, 58, 61, 43);
        Add("IT-AN", "Alleanza Nazionale", 93, 60, 63, 28, 52, 43, 29, 47, 32);
        Add("IT-CCD", "Centro Cristiano Democratico", 30, 50, 67, 33, 54, 60, 56, 61, 25);
        estimates["IT47"] = new(70, 30, 42, 43, 92, 48, 47, 10.07, true);
        return country with
        {
            Assembly = chamber with
            {
                Parties = parties,
                Opening = chamber.Opening with { Seats = seats, Estimated = true, Cabinet = ["IT-DS", "IT-PPI", "IT-VERDI"] }
            },
            PoliticalBaseline = new(estimates, country.PoliticalBaseline?.Turnout)
        };
    }
}
